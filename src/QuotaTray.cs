using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static partial class QuotaTray
{
    private const string AppVersion = "1.0.3";
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    private sealed class Limit
    {
        public int Remaining; public bool Exhausted;
        public DateTimeOffset Resets;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public Guid Guid;
    }

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out Rectangle rect);

    private static string CodexExecutable()
    {
        var desktopBins = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"OpenAI\Codex\bin");
        if (!Directory.Exists(desktopBins)) return "codex.exe";
        return new DirectoryInfo(desktopBins).EnumerateDirectories()
            .Select(directory => new FileInfo(Path.Combine(directory.FullName, "codex.exe")))
            .Where(file => file.Exists)
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file => file.FullName)
            .FirstOrDefault() ?? "codex.exe";
    }

    private static Dictionary<int, Limit> ReadLimits()
    {
        var options = new ProcessStartInfo(CodexExecutable(), "app-server --stdio")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (var server = Process.Start(options))
        using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
        {
            server.BeginErrorReadLine();
            var timeout = Task.Delay(Timeout.Infinite, deadline.Token);
            try
            {
                server.StandardInput.WriteLine("{\"method\":\"initialize\",\"id\":1,\"params\":{\"clientInfo\":{\"name\":\"codex-quota-tray\",\"version\":\"1.1\"}}}");
                ReadRpcResult(server.StandardOutput, 1, timeout);
                server.StandardInput.WriteLine("{\"method\":\"initialized\"}");
                server.StandardInput.WriteLine("{\"method\":\"account/rateLimits/read\",\"id\":2}");
                var result = ReadRpcResult(server.StandardOutput, 2, timeout);
                var windows = Child(Child(result, "rateLimitsByLimitId"), "codex") ?? Child(result, "rateLimits");
                if (windows == null || (windows.ContainsKey("limitId") && Field(windows,"limitId")!="codex")) throw new InvalidDataException("Missing Codex rate limits");
                var limits = new Dictionary<int, Limit>();
                ReadWindow(Child(windows, "primary"), limits);
                ReadWindow(Child(windows, "secondary"), limits);
                return limits;
            }
            finally
            {
                deadline.Cancel();
                try { server.StandardInput.Close(); }
                catch (IOException) { }
                if (!server.WaitForExit(1000))
                {
                    try { server.Kill(); }
                    catch (InvalidOperationException) { }
                }
            }
        }
    }

    private static Dictionary<string, object> ReadRpcResult(StreamReader output, int id, Task timeout)
    {
        while (true)
        {
            var pendingLine = output.ReadLineAsync();
            if (Task.WhenAny(pendingLine, timeout).GetAwaiter().GetResult() != pendingLine)
                throw new TimeoutException("Codex rate-limit request timed out");
            string line = pendingLine.GetAwaiter().GetResult();
            if (line == null) throw new IOException("Codex app server closed before replying");
            var reply = Json.DeserializeObject(line) as Dictionary<string, object>;
            object responseId;
            if (reply == null || !reply.TryGetValue("id", out responseId) || !Equals(responseId, id)) continue;
            var result = Child(reply, "result");
            if (result != null) return result;
            var error = Child(reply, "error");
            object code;
            throw new InvalidDataException(error != null && error.TryGetValue("code", out code)
                ? "Codex app-server error " + code
                : "Invalid Codex app-server response");
        }
    }

    private static Dictionary<string, object> Child(Dictionary<string, object> parent, string key)
    {
        object value;
        return parent != null && parent.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
    }

    private static void ReadWindow(Dictionary<string, object> window, Dictionary<int, Limit> limits)
    {
        object duration, used, reset;
        if (window == null || !window.TryGetValue("windowDurationMins", out duration) ||
            !window.TryGetValue("usedPercent", out used) || used == null ||
            !window.TryGetValue("resetsAt", out reset) || reset == null) return;
        int minutes = Convert.ToInt32(duration);
        long epoch = Convert.ToInt64(reset);
        if ((minutes != 300 && minutes != 10080) || epoch <= 0 || epoch > 253402300799L) return;
        double percent = Convert.ToDouble(used);
        if(double.IsNaN(percent)||percent<0||percent>100)return; limits[minutes] = new Limit
        {
            Exhausted = percent == 100, Remaining = (int)Math.Floor(Math.Max(0, Math.Min(100, 100 - percent))),
            Resets = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(epoch)
        };
    }

    private static string Details(Dictionary<int, Limit> limits, int minutes, string label)
    {
        Limit limit;
        if (!limits.TryGetValue(minutes, out limit)) return label + " --";
        return label + " " + limit.Remaining + "% · " + DisplayTime(limit.Resets);
    }

    private static Icon MakeIcon(string value, Color color)
    {
        using (var bitmap = new Bitmap(32, 32))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var family = new FontFamily("Segoe UI"))
        using (var glyphs = new GraphicsPath())
        using (var placement = new Matrix())
        using (var ink = new SolidBrush(color))
        {
            glyphs.AddString(value, family, (int)FontStyle.Bold, 32, PointF.Empty, StringFormat.GenericTypographic);
            var bounds = glyphs.GetBounds();
            float scaleX = Math.Min(1f, 28f / bounds.Width);
            float scaleY = 23f / Math.Max(bounds.Height, 23f);
            placement.Translate((32f - bounds.Width * scaleX) / 2f, (32f - bounds.Height * scaleY) / 2f);
            placement.Scale(scaleX, scaleY);
            placement.Translate(-bounds.X, -bounds.Y);
            glyphs.Transform(placement);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.FillPath(ink, glyphs);
            IntPtr handle = bitmap.GetHicon();
            try { return (Icon)Icon.FromHandle(handle).Clone(); }
            finally { DestroyIcon(handle); }
        }
    }

    private sealed class QuotaIcon : IDisposable
    {
        // WinForms registers these identifiers with the shell but does not expose them.
        private static readonly FieldInfo TrayWindow = typeof(NotifyIcon).GetField("window", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo TrayId = typeof(NotifyIcon).GetField("id", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly NotifyIcon tray = new NotifyIcon();
        private int lastWindow;
        private string lastValue;

        public QuotaIcon(ContextMenuStrip menu)
        {
            tray.ContextMenuStrip = menu;
        }

        public int? Left()
        {
            if (TrayWindow == null || TrayId == null) return null;
            var window = TrayWindow.GetValue(tray) as NativeWindow;
            if (window == null || window.Handle == IntPtr.Zero) return null;
            var identifier = new NotifyIconIdentifier
            {
                Size = (uint)Marshal.SizeOf(typeof(NotifyIconIdentifier)),
                Window = window.Handle,
                Id = (uint)(int)TrayId.GetValue(tray)
            };
            Rectangle rect;
            return Shell_NotifyIconGetRect(ref identifier, out rect) == 0 ? (int?)rect.X : null;
        }

        public void Update(Dictionary<int, Limit> limits, int minutes, string status)
        {
            bool shortWindow = minutes == 300;
            Limit limit;
            string value = limits.TryGetValue(minutes, out limit) && limit.Resets > DateTimeOffset.UtcNow
                ? limit.Remaining.ToString("D2", CultureInfo.InvariantCulture)
                : "--";
            string hint = TrayScheduleHint();
            string tooltip = "Codex " + Details(limits, minutes, shortWindow ? "5 小时" : "每周") + "\n" + status + (hint.Length > 0 ? " · " + hint : "");
            if(tooltip.Length>63)tooltip=tooltip.Substring(0,62)+"…";
            if(tray.Text!=tooltip)tray.Text=tooltip;
            if (value == lastValue && minutes == lastWindow) return;
            var previous = tray.Icon;
            tray.Icon = MakeIcon(value, shortWindow ? Color.FromArgb(163, 220, 255) : Color.FromArgb(232, 205, 255));
            tray.Visible = true;
            lastValue = value;
            lastWindow = minutes;
            if (previous != null) previous.Dispose();
        }

        public void Dispose()
        {
            var icon = tray.Icon;
            tray.Dispose();
            if (icon != null) icon.Dispose();
        }
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,int flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
    static bool perMonitor;
    static void EnableDpi(){
        try{perMonitor=SetThreadDpiAwarenessContext(new IntPtr(-4))!=IntPtr.Zero;}
        catch(EntryPointNotFoundException){}
        if(!perMonitor)SetProcessDPIAware();
    }
    // Keep the compact 600 x 696 layout at 100–125%, scale up on denser displays.
    static float LayoutScale(float dpi){return Math.Max(1f,dpi/120f);}
    static float MonitorScale(Rectangle area){
        uint dpi,vertical;
        var center=new Point(area.Left+area.Width/2,area.Top+area.Height/2);
        if(perMonitor&&GetDpiForMonitor(MonitorFromPoint(center,2),0,out dpi,out vertical)==0)return LayoutScale(dpi);
        using(var g=Graphics.FromHwnd(IntPtr.Zero))return LayoutScale(g.DpiX);
    }
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--check"))
        {
            var report = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "quota-check.txt");
            try
            {
                var limits = ReadLimits();
                File.WriteAllLines(report, new[] { DateTimeOffset.Now.ToString("O"), Details(limits, 300, "5h"), Details(limits, 10080, "7d") });
            }
            catch (Exception error)
            {
                File.WriteAllText(report, error.GetType().Name + ": " + error.Message);
                Environment.ExitCode = 1;
            }
            return;
        }
        string launchThread=null,launchUntil=null;
        for(int i=0;i+2<args.Length;i++)if(args[i]=="--schedule"){launchThread=args[i+1];launchUntil=args[i+2];break;}
        bool first;
        using (var instance = new Mutex(true, @"Local\CodexQuotaNumberTray", out first))
        {
            if (!first) return;
            EnableDpi(); Application.EnableVisualStyles(); Application.ThreadException += delegate {
                if(schedules.Count>0)StopSchedule("发生错误，已停止续作");
                else EndWatch("发生错误，已停止续作");
            };
            using (var menu = new ContextMenuStrip())
            using (var firstIcon = new QuotaIcon(menu))
            using (var secondIcon = new QuotaIcon(menu))
            using (var layoutTimer = new System.Windows.Forms.Timer { Interval = 700 })
            using (var timer = new System.Windows.Forms.Timer { Interval = 120000 })
            {
                var limits = new Dictionary<int, Limit>();
                string status = "正在查询";
                DateTimeOffset? lastSuccess = null;
                bool querying = false, scanning = false;
                DateTimeOffset lastAttempt=DateTimeOffset.MinValue;
                Func<bool> updateIcons = delegate
                {
                    int? firstX = firstIcon.Left(), secondX = secondIcon.Left();
                    bool firstIsRight = firstX.HasValue && secondX.HasValue && firstX > secondX;
                    firstIcon.Update(limits, firstIsRight ? 10080 : 300, status);
                    secondIcon.Update(limits, firstIsRight ? 300 : 10080, status);
                    return firstX.HasValue && secondX.HasValue && firstX != secondX;
                };
                EventHandler refresh = async delegate
                {
                    if (querying || scanning) return;
                    querying = true;
                    lastAttempt=DateTimeOffset.UtcNow;
                    timer.Stop();timer.Start();
                    var selected=armed;
                    try
                    {
                        limits = await Task.Run((Func<Dictionary<int, Limit>>)ReadLimits);
                        await TickResume(selected,limits); lastSuccess = DateTimeOffset.Now;
                        status = "更新 " + lastSuccess.Value.ToString("HH:mm");
                        UpdateQuotaMenu(limits);
                    }
                    catch (Exception error)
                    {
                        if (!(error is IOException || error is InvalidDataException || error is TimeoutException || error is Win32Exception ||
                              error is InvalidOperationException || error is ArgumentException || error is FormatException ||
                              error is OverflowException || error is UnauthorizedAccessException)) throw;
                        status = lastSuccess.HasValue ? "查询失败 · 上次 " + lastSuccess.Value.ToString("HH:mm") : "查询失败";
                        if(!lastSuccess.HasValue)UpdateQuotaMenu(null);
                        else{
                            UpdateQuotaMenu(limits);
                            quotaLine.Text+=" · 上次";
                            weekLine.Text+=" · 上次";
                        }
                    }
                    finally { querying = false; }
                    updateIcons();
                };
                StyleMenu(menu);menu.Items.Add("刷新额度", null, refresh);
                AddResume(menu,refresh);
                menu.Items.Add("退出", null, delegate { Application.ExitThread(); });
                TrayIconsChanged = delegate { updateIcons(); };
                menu.Opening+=delegate{
                    if(DateTimeOffset.UtcNow-lastAttempt>TimeSpan.FromSeconds(60))refresh(null,EventArgs.Empty);
                };
                timer.Tick += refresh;
                var poll=new System.Windows.Forms.Timer{Interval=5000};
                poll.Tick+=async delegate{
                    if(schedules.Count==0)return;
                    if(scanning||querying||editing)return;
                    scanning=true;
                    try{await PollSchedule(ReadLimits,SendOnce);}
                    catch(Exception){StopSchedule("续作异常，已停止");}
                    finally{scanning=false;}
                };
                PollingChanged=running=>poll.Enabled=running;
                int layoutAttempts = 0;
                layoutTimer.Tick += delegate
                {
                    if (updateIcons() || ++layoutAttempts == 10) layoutTimer.Stop();
                };
                updateIcons();
                EventHandler start = null;
                start = delegate
                {
                    Application.Idle -= start;
                    timer.Start();
                    refresh(null, EventArgs.Empty);
                };
                Application.Idle += start;
                layoutTimer.Start();
                if(launchThread!=null){
                    try{
                        if(!TryStartScheduleForThread(Active(),launchThread,launchUntil))stateLabel.Text="未能启动命令行指定的续作";
                    }catch(Exception){stateLabel.Text="命令行续作读取会话失败";}
                }
                Application.Run();PollingChanged=null;TrayIconsChanged=null;poll.Dispose();
            }
        }
    }
}
