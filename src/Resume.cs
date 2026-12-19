using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal static partial class QuotaTray {
 sealed class Ticket {
    public DateTimeOffset? Due;
    public int Floor=0; bool spent;
    public bool Ready(DateTimeOffset now,int h,int w,DateTimeOffset hr,DateTimeOffset wr){
        if(spent || hr<=now || wr<=now || h<0 || w<0 || h>100 || w>100)return false;
        if(h==0 || w==0){
            var next=w==0?wr:hr;
            if(!Due.HasValue || next>Due.Value)Due=next;
            return false;
        }
        if(!Due.HasValue || now<Due.Value || w<=Floor)return false;
        spent=true;
        return true;
    }
 }
 static string Field(Map m,string key){
    object value;return m!=null && m.TryGetValue(key,out value)?value as string:null;
 }
 static readonly string Home=Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
 sealed class Watch {
    public string FileName,ThreadId,Turn,Label;
    public long Offset;
    public DateTimeOffset Until=DateTimeOffset.UtcNow.AddDays(8);
    public Ticket Gate=new Ticket();
        public bool Failed,Loop,Queued,ExpectText,Sending;
    public string Project,Previous;
    public int ShortFloor,Left=1;
    public DateTimeOffset AckBy;
 }
 static FileStream OpenLog(string path){
    return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
 }
 static string[] Tail(FileStream f,long offset){
    long n=f.Length-offset;
    if(n<0 || n>4194304)throw new InvalidDataException();
    if(n==0){f.Position=offset;return new string[0];}
    f.Position=offset;
    var bytes=new BinaryReader(f).ReadBytes((int)n);
    if(bytes.Length!=n || bytes[n-1]!=10)throw new InvalidDataException();
    return Encoding.UTF8.GetString(bytes).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
 }
 static Map Parse(string line){
    return new JavaScriptSerializer{MaxJsonLength=4194304}.DeserializeObject(line) as Map;
 }
 static bool Valid(string s){Guid g;return Guid.TryParseExact(s,"D",out g) && g!=Guid.Empty;}
 static Watch Candidate(string path){
    using(var f=OpenLog(path)){
        var first=new StreamReader(f).ReadLine(); var meta=Child(Parse(first),"payload");
        string id=Field(meta,"id");
        if(Field(meta,"session_id")!=null && Field(meta,"session_id")!=id)return null; if(!Valid(id)||!path.EndsWith(id+".jsonl",StringComparison.OrdinalIgnoreCase)
            || Field(meta,"thread_source")!="user" || Field(meta,"source")!="vscode")return null;
        long start=Math.Max(0,f.Length-4194304);
        var lines=Tail(f,start);
        for(int i=lines.Length-1;i>=(start==0?0:1);i--){
            string line=lines[i];
            if(!line.Contains("task_started")&&!line.Contains("task_complete")&&!line.Contains("turn_aborted"))continue;
            var evt=Parse(line);
            if(Field(evt,"type")!="event_msg")continue;
            var p=Child(evt,"payload");string kind=Field(p,"type");
                        if(kind=="task_complete"||kind=="turn_aborted"){
                return new Watch{Project=Field(meta,"cwd")??"未分类",ThreadId=id,FileName=path,Offset=f.Position,Previous=Field(p,"turn_id")};
            }
            if(kind!="task_started")continue;
            string turn=Field(p,"turn_id");
            if(!Valid(turn))return null;
            return new Watch{Project=Field(meta,"cwd")??"未分类",FileName=path,ThreadId=id,Turn=turn,Offset=f.Position};
        }
        return null;
    }
 }
 static List<Watch> Active(){
    var names=new Dictionary<string,string>();
    try{
        foreach(string line in File.ReadLines(Path.Combine(Home,"session_index.jsonl"))){
            var item=Parse(line);var key=Field(item,"id");
            if(Valid(key))names[key]=Field(item,"thread_name");
        }
    }catch(Exception){}
    var result=new List<Watch>();
    foreach(var file in new DirectoryInfo(Path.Combine(Home,"sessions")).EnumerateFiles("rollout-*.jsonl",SearchOption.AllDirectories)
        .OrderByDescending(x=>x.LastWriteTimeUtc)){
        try{
            var a=Candidate(file.FullName);if(a==null)continue;
            string title;names.TryGetValue(a.ThreadId,out title);
            title=(title??"未命名").Replace("&","&&").Replace("\r"," ").Replace("\n"," ");
            a.Label=title.Substring(0,Math.Min(30,title.Length))+" · "+a.ThreadId.Substring(24);
            result.Add(a);
        }catch(Exception){}
    }
    return result;
 }
 // Read only new log entries. Any later activity after the failure cancels the ticket.
 static bool Observe(Watch a){
    using(var f=OpenLog(a.FileName)){
        foreach(string line in Tail(f,a.Offset)){
            if(a.Failed)return false;
            if(!line.Contains("event_msg"))continue;
            var evt=Parse(line);
            if(Field(evt,"type")!="event_msg")continue;
            var p=Child(evt,"payload");var kind=Field(p,"type");
            if(kind=="task_started"||kind=="turn_aborted"||kind=="user_message"||kind=="shutdown_complete")return false;
            if(kind=="task_complete"){
                if(Field(p,"turn_id")!=a.Turn || Field(Child(p,"error"),"codex_error_info")!="usage_limit_exceeded")return false;
                a.Failed=true;
            }
        }
        a.Offset=f.Position;
        return true;
    }
 }
 static Watch armed;
 static readonly ToolStripMenuItem stateLabel=new ToolStripMenuItem("自动续作 · 未开启"){Enabled=false};
 static readonly ToolStripMenuItem stopWatch=new ToolStripMenuItem("取消本次续作"){Enabled=false};
 static void EndWatch(string msg){
    armed=null;stopWatch.Enabled=false;stateLabel.Text=msg;
 }
 const string Sent="已提交一次，请查看原会话"; static string SendOnce(Watch a){
    try{
        var exe=CodexExecutable();
        if(!Path.IsPathRooted(exe)||!Valid(a.ThreadId)||DateTimeOffset.UtcNow>=a.Until || (a.Loop ? (a.Queued||a.Turn!=null||a.Left<1||new FileInfo(a.FileName).Length!=a.Offset) : (!Observe(a)||!a.Failed)))return "状态已变，不发送";
        var args=a.Loop?"queue --thread "+a.ThreadId+" --message=继续":"queue --thread "+a.ThreadId+" --message=\"请继续刚才因额度耗尽而中断的任务。先检查已有进度，避免重复操作，保留原有权限边界。如任务已完成或被取消，请停止。\"";
        using(var proc=Process.Start(new ProcessStartInfo(exe,args){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,
            RedirectStandardOutput=true,RedirectStandardError=true})){
            proc.BeginOutputReadLine();proc.BeginErrorReadLine();
            if(!proc.WaitForExit(15000)){
                try{proc.Kill();}catch(Exception){}
                return "发送状态未知，不重试";
            }
            return proc.ExitCode==0?"已提交一次，请查看原会话":"提交失败，不重试";
        }
    }catch(Exception){return "发送未确认，不重试";}
 }
 static async Task TickResume(Watch a,Dictionary<int,Limit> limits,long before){
    if(editing||a==null||a!=armed)return;
    try{
        if(a.Loop){await TickLoop(a,limits,before);return;} if(DateTimeOffset.UtcNow>a.Until || !await Task.Run(()=>Observe(a))){
            if(a==armed)EndWatch("任务结束或变更，已取消");
            return;
        }
        if(editing||armed!=a||!a.Failed)return;
        Limit h,w;
        if(!limits.TryGetValue(300,out h)||!limits.TryGetValue(10080,out w)){
            stateLabel.Text="额度不完整，暂停";return;
        }
        if(h.Remaining>0 && h.Remaining<=a.ShortFloor){EndWatch("已达到 5h 保留额度");return;} if((h.Remaining==0&&!h.Exhausted)||(w.Remaining==0&&!w.Exhausted)){stateLabel.Text="额度不足 1%，暂不发送";return;} if(!a.Gate.Ready(DateTimeOffset.UtcNow,h.Remaining,w.Remaining,h.Resets,w.Resets)){
            stateLabel.Text=!a.Gate.Due.HasValue?"未确认耗尽时间，不发送":
                (w.Remaining<=a.Gate.Floor && w.Remaining>0?"周额度保护 · 暂停":"等待重置 · "+a.Gate.Due.Value.ToLocalTime().ToString("MM-dd HH:mm"));
            return;
        }
        EndWatch("正在提交一次续作…");
        recovery.Enabled=choose.Enabled=false;
        try{stateLabel.Text=await Task.Run(()=>SendOnce(a));}
        finally{recovery.Enabled=choose.Enabled=true;}
    }catch(Exception){if(a==armed)EndWatch("日志读取异常，已取消");}
 }
 static bool ObserveLoop(Watch a){
    using(var f=OpenLog(a.FileName)){
        foreach(var line in Tail(f,a.Offset)){
            if(!line.Contains("event_msg")&&!line.Contains("response_item"))continue;
            var evt=Parse(line);var p=Child(evt,"payload");var kind=Field(p,"type");
            if(Field(evt,"type")=="response_item"){
                if(Field(p,"role")=="user" && !a.ExpectText)return false;
                continue;
            }
            if(Field(evt,"type")!="event_msg")continue;
            if(kind=="turn_aborted"||kind=="shutdown_complete"||kind=="user_message"||kind=="error")return false;
            if(kind=="task_started"){
                var id=Field(p,"turn_id");
                if(!a.Queued||a.Turn!=null||!Valid(id)||id==a.Previous)return false;
                a.Turn=id;a.Queued=false;a.ExpectText=true;
            }
            if(kind=="item_completed" && Field(Child(p,"item"),"type")=="UserMessage"){
                object parts;
                if(!a.ExpectText||Field(p,"turn_id")!=a.Turn||Field(p,"thread_id")!=a.ThreadId||
                    !Child(p,"item").TryGetValue("content",out parts))return false;
                var list=parts as object[];
                if(list==null||list.Length!=1||Field(list[0] as Map,"text")!="继续")return false;
                a.ExpectText=false;
            }
            if(kind=="task_complete"){
                object err;
                if(a.Turn==null||a.ExpectText||Field(p,"turn_id")!=a.Turn||
                    (p.TryGetValue("error",out err)&&err!=null)||string.IsNullOrWhiteSpace(Field(p,"last_agent_message")))return false;
                a.Previous=a.Turn;a.Turn=null;
            }
        }
        a.Offset=f.Position;
        return true;
    }
 }
 static string Block(Watch a, Dictionary<int,Limit> limits,DateTimeOffset now){
    Limit h,w;
    if(a.Left<=0||now>=a.Until)return "次数用完或授权到期";
    if(!limits.TryGetValue(300,out h)||!limits.TryGetValue(10080,out w)||h.Resets<=now||w.Resets<=now)return "额度未知，已停止";
    if(w.Remaining<=0)return "周额度不可用，已停止";
    if(h.Remaining<=a.ShortFloor)return "5h 剩余 ≤ "+a.ShortFloor+"%，已停止";
    return null;
 }
 static void MarkSent(Watch a){
    a.Left--;a.Queued=true;a.AckBy=DateTimeOffset.UtcNow.AddMinutes(5);
 }
 static async Task TickLoop(Watch a,Dictionary<int,Limit> limits,long before){
    if(a.Sending)return;
    if(!await Task.Run(()=>ObserveLoop(a)) || DateTimeOffset.UtcNow>=a.Until||
       ((a.Queued||a.ExpectText)&&DateTimeOffset.UtcNow>a.AckBy)){
        if(armed==a)EndWatch("任务变更或未确认，已停止");return;
    }
    if(editing||a!=armed)return;
    var reason=Block(a,limits,DateTimeOffset.UtcNow);
    if(reason!=null){EndWatch(reason);return;}
    stateLabel.Text=(a.Queued||a.ExpectText?"等待回执":a.Turn!=null?"等待完成":"复核额度")+" · 还可发 "+a.Left+" 次";
    if(a.Turn!=null||a.Queued||a.ExpectText||before!=a.Offset)return;
    a.Sending=true;choose.Enabled=setting.Enabled=stopWatch.Enabled=recovery.Enabled=false;
    stateLabel.Text="正在提交「继续」…";
    string result;
    try{result=await Task.Run(()=>SendOnce(a));}
    finally{a.Sending=false;choose.Enabled=setting.Enabled=recovery.Enabled=true;stopWatch.Enabled=armed!=null;}
    if(a!=armed)return;
    if(result!=Sent){EndWatch(result);return;}
    MarkSent(a);
    if(a.Left==0)EndWatch("已提交最后一条，次数已用完");
    else stateLabel.Text="等待回执 · 还可发 "+a.Left+" 次";
 }
 static readonly ToolStripMenuItem choose=new ToolStripMenuItem("按项目选择对话");
 static readonly ToolStripMenuItem recovery=new ToolStripMenuItem("仅耗尽后恢复一次");
 static void Fill(ToolStripMenuItem root,bool loop,EventHandler refresh){
    StyleMenu(root.DropDown);
    root.DropDownItems.Add("读取中…");
    root.DropDownOpening+=delegate{
        while(root.DropDownItems.Count>0){var old=root.DropDownItems[0];root.DropDownItems.RemoveAt(0);old.Dispose();}
        try{
            foreach(var group in Active().Where(x=>loop||x.Turn!=null).GroupBy(x=>x.Project,StringComparer.OrdinalIgnoreCase)){
                var project=new ToolStripMenuItem(group.Key.Replace("&","&&")+"   ("+group.Count()+")");
                StyleMenu(project.DropDown);
                root.DropDownItems.Add(project);
                foreach(var item in group){
                    var a=item;a.Loop=loop;
                    project.DropDownItems.Add((a.Turn==null?"空闲   ":"运行   ")+a.Label,null,delegate{
                        if(!Configure(a))return;
                        armed=a;stopWatch.Enabled=true;stateLabel.Text="监测中 · "+a.Label;refresh(null,EventArgs.Empty);
                    });
                }
            }
            if(root.DropDownItems.Count==0)root.DropDownItems.Add("没有符合条件的本地会话").Enabled=false;
        }catch(Exception){root.DropDownItems.Add("暂时无法读取会话").Enabled=false;}
    };
 }
 static void AddResume(ContextMenuStrip menu,EventHandler refresh){
    menu.Items.Add(new ToolStripSeparator());Caption();menu.Items.Add(setting);
    setting.Click+=delegate{Configure(null);};
    menu.Items.Add(stateLabel);menu.Items.Add(choose);menu.Items.Add(recovery);menu.Items.Add(stopWatch);
    menu.Items.Add(new ToolStripSeparator());
    stopWatch.Click+=delegate{EndWatch("已取消后续发送");};
    Fill(choose,true,refresh);Fill(recovery,false,refresh);
 }
}
