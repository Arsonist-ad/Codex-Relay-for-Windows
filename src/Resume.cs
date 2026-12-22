using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Globalization;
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
    public string FileName,ThreadId,Turn,Label,StopReason,PreviousReply;
    public bool AutoTurn;
    public long Offset;
    public DateTimeOffset Until=DateTimeOffset.UtcNow.AddDays(8);
    public Ticket Gate=new Ticket();
        public bool Failed,Loop,Queued,ExpectText,Timed,Unlimited;
    public volatile bool Cancelled;
    public DateTimeOffset WaitUntil;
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
 static readonly ToolStripMenuItem versionLabel=new ToolStripMenuItem("版本 v"+AppVersion){Enabled=false};
 static readonly ToolStripMenuItem quotaLine=new ToolStripMenuItem("5 小时额度：查询中…"){Enabled=false};
 static readonly ToolStripMenuItem weekLine=new ToolStripMenuItem("每周额度：查询中…"){Enabled=false};
 static readonly ToolStripMenuItem stopWatch=new ToolStripMenuItem("取消本次续作"){Enabled=false};
 static string DisplayTime(DateTimeOffset time){
    var local=time.ToLocalTime();
    int days=(local.Date-DateTime.Today).Days;
    return days==0?"今天 "+local.ToString("HH:mm"):days==1?"明天 "+local.ToString("HH:mm"):local.ToString("MM/dd HH:mm");
 }
 static void UpdateQuotaMenu(Dictionary<int,Limit> limits){
    Limit h,w;
    quotaLine.Text=limits!=null&&limits.TryGetValue(300,out h)
        ?"5 小时 "+h.Remaining+"% · "+DisplayTime(h.Resets)+" 重置":"5 小时额度 --";
    weekLine.Text=limits!=null&&limits.TryGetValue(10080,out w)
        ?"每周 "+w.Remaining+"% · "+DisplayTime(w.Resets)+" 重置":"每周额度 --";
 }
 static void EndWatch(string msg){
     armed=null;stateLabel.Text=msg;RefreshMenuState();
 }
 const string Sent="已提交一次，请查看原会话";
 const string StopMarker="[RELAY_STOP]";
 const string PlanPrompt="遵循原有指令和权限边界，先核对本会话已获授权的完整规划、任务清单、验收标准和实际进度，避免重复操作。"+
    "子任务或阶段完成后，继续执行规划中下一项可推进的工作，包括未完成的验收。没有明确规划时仅继续原任务，不扩大范围。";
 const string ResumePrompt=PlanPrompt+
    "仅当授权范围内的工作和验收全部完成、用户已取消，或确实没有可继续的工作且需要用户决定、补充信息或授权时，说明原因并在回复末尾单独一行写 "+StopMarker+"。仅完成一个专项时不要写此标记。";
 const string RecoveryPrompt="请从额度耗尽前的进度恢复。"+PlanPrompt+"若整体已完成、已取消或确实受阻，请停止并说明原因。";
 static bool RequestsStop(string reply){
    int newline=reply.LastIndexOf('\n');
    if(reply.Substring(newline+1).Trim()==StopMarker)return true;
    // A closing clause can refer to a subtask. Only accept unambiguous standalone replies.
    string text=reply.TrimEnd('。','！','!','.',' ','\r','\n','*').TrimStart('*');
    return text=="整体规划已完成"||text=="全部规划已完成"||text=="项目整体已完成"||
        text=="已停止续作"||text=="停止续作";
 }
 static string SendOnce(Watch a){
    try{
        var exe=CodexExecutable();
        if(a.Cancelled||!Path.IsPathRooted(exe)||!Valid(a.ThreadId)||DateTimeOffset.UtcNow>=a.Until || (a.Loop ? (a.Queued||a.Turn!=null||a.Left<1||new FileInfo(a.FileName).Length!=a.Offset) : (!Observe(a)||!a.Failed)))return "状态已变，不发送";
        var args="queue --thread "+a.ThreadId+" --message=\""+(a.Loop?ResumePrompt:RecoveryPrompt)+"\"";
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
 static async Task TickResume(Watch a,Dictionary<int,Limit> limits){
    if(editing||a==null||a!=armed)return;
    try{
        if(DateTimeOffset.UtcNow>a.Until || !await Task.Run(()=>Observe(a))){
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
                (w.Remaining<=a.Gate.Floor && w.Remaining>0?"周额度保护 · 暂停":"等待重置 · "+DisplayTime(a.Gate.Due.Value));
            return;
        }
        recoveryBusy=true;EndWatch("正在提交一次续作…");
        try{stateLabel.Text=await Task.Run(()=>SendOnce(a));}
        finally{recoveryBusy=false;RefreshMenuState();}
    }catch(Exception){if(a==armed)EndWatch("日志读取异常，已取消");}
 }
 static bool Interrupted(Watch a,string reason){
    a.StopReason=reason;
    return false;
 }
 static bool ObserveLoop(Watch a){
    a.StopReason="未确认续作回执";
    using(var f=OpenLog(a.FileName)){
        foreach(var line in Tail(f,a.Offset)){
            if(!line.Contains("event_msg")&&!line.Contains("response_item"))continue;
            var evt=Parse(line);var p=Child(evt,"payload");var kind=Field(p,"type");
            if(Field(evt,"type")=="response_item"){
                if(Field(p,"role")=="user" && !a.ExpectText)return Interrupted(a,"检测到新消息");
                continue;
            }
            if(Field(evt,"type")!="event_msg")continue;
            if(kind=="error" && a.Timed && Field(p,"codex_error_info")=="usage_limit_exceeded" && a.Turn!=null){
                a.Failed=true;continue;
            }
            if(kind=="turn_aborted")return Interrupted(a,"本轮已取消");
            if(kind=="shutdown_complete")return Interrupted(a,"会话已关闭");
            if(kind=="user_message")return Interrupted(a,"检测到新消息");
            if(kind=="error")return Interrupted(a,"本轮执行出错");
            if(kind=="task_started"){
                var id=Field(p,"turn_id");
                if(!a.Queued)return Interrupted(a,"检测到其他回合");
                if(a.Turn!=null||!Valid(id)||id==a.Previous)return false;
                a.Turn=id;a.Queued=false;a.ExpectText=true;a.AutoTurn=true;
            }
            if(kind=="item_completed" && Field(Child(p,"item"),"type")=="UserMessage"){
                object parts;
                if(!a.ExpectText||Field(p,"turn_id")!=a.Turn||Field(p,"thread_id")!=a.ThreadId||
                    !Child(p,"item").TryGetValue("content",out parts))return false;
                var list=parts as object[];
                if(list==null||list.Length!=1)return false;
                if(Field(list[0] as Map,"text")!=ResumePrompt)return Interrupted(a,"检测到其他消息");
                a.ExpectText=false;
            }
            if(kind=="task_complete"){
                object err;
                if(a.Turn==null||a.ExpectText||Field(p,"turn_id")!=a.Turn)return false;
                if(p.TryGetValue("error",out err)&&err!=null){
                    if(Field(err as Map,"codex_error_info")!="usage_limit_exceeded")return Interrupted(a,"本轮执行出错");
                    if(!a.Timed)return Interrupted(a,"额度已耗尽");
                    a.Failed=true;
                }else if(!a.Failed){
                    var reply=(Field(p,"last_agent_message")??"").Trim();
                    if(reply.Length==0)return false;
                    if(RequestsStop(reply))return Interrupted(a,"会话已要求结束续作");
                    if(a.AutoTurn){
                        if(reply.Length>=12&&reply==a.PreviousReply)return Interrupted(a,"连续两轮回复相同，结束续作");
                        a.PreviousReply=reply;
                    }
                }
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
    if(!a.Timed&&!a.Unlimited)a.Left--;
    a.Queued=true;a.AckBy=DateTimeOffset.UtcNow.AddMinutes(5);
 }
 sealed class ScheduleRun {
    public string Project;
    public List<Watch> Watches=new List<Watch>();
    public int StoppedCount;
    public string LastStop;
    public string Status="准备续作";
    public List<Watch> Ready=new List<Watch>();
 }
 static readonly List<ScheduleRun> schedules=new List<ScheduleRun>();
 static DateTimeOffset nextCheck;
 static bool recoveryBusy;
 static string FinalStatus(Watch a,DateTimeOffset now){
    if(a.Left!=0)return null;
    if(a.Queued||a.ExpectText)return now>=a.AckBy?"末条回执未确认，已停止":"等待末条回执";
    return a.Turn!=null?"等待最后一轮完成":"最后一轮已完成";
 }
 static bool CanRepeat(Watch a,Dictionary<int,Limit> limits,DateTimeOffset now){
    if(!a.Timed || a.Cancelled || now>=a.Until || a.Turn!=null || a.Queued || a.ExpectText)return false;
    Limit h,w;
    if(!limits.TryGetValue(300,out h)||!limits.TryGetValue(10080,out w)||h.Resets<=now||w.Resets<=now)return false;
    if(w.Remaining<=0 || h.Remaining<=a.ShortFloor){
        var due=w.Remaining<=0?w.Resets:h.Resets;
        if(due>a.WaitUntil)a.WaitUntil=due;
        return false;
    }
    // A quota error alone does not establish that a new quota window has started.
    if(now<a.WaitUntil || (a.Failed && a.WaitUntil==DateTimeOffset.MinValue))return false;
    a.Failed=false;a.WaitUntil=DateTimeOffset.MinValue;
    return true;
 }
 static string ProjectLeaf(string path){
    if(string.IsNullOrEmpty(path))return "未分类";
    string trimmed=path.TrimEnd('\\','/');
    int cut=trimmed.LastIndexOfAny(new[]{'\\','/',':'});
    string leaf=cut>=0&&cut<trimmed.Length-1?trimmed.Substring(cut+1):trimmed;
    return leaf.Length>18?"…"+leaf.Substring(leaf.Length-17):leaf;
 }
 static void ClearMenuItems(ToolStripItemCollection items){
    while(items.Count>0){ToolStripItem item=items[0];items.RemoveAt(0);item.Dispose();}
 }
 static void UpdateScheduleStatus(){
    if(schedules.Count==0)return;
    int total=0;foreach(var run in schedules)total+=run.Watches.Count;
    stateLabel.Text="续作中 · "+schedules.Count+" 个项目 · "+total+" 个会话";
    DateTimeOffset earliest;int waiting=WaitingWatches(out earliest);
    if(waiting>0)stateLabel.Text+=earliest<DateTimeOffset.MaxValue?" · 等额度至 "+DisplayTime(earliest):" · 等额度";
    NotifyTrayIcons();
 }
 static int WaitingWatches(out DateTimeOffset earliest){
    earliest=DateTimeOffset.MaxValue;
    int waiting=0;var now=DateTimeOffset.UtcNow;
    foreach(var run in schedules)foreach(var a in run.Watches){
        if(a.WaitUntil>now||a.Failed){
            waiting++;
            if(a.WaitUntil>now&&a.WaitUntil<earliest)earliest=a.WaitUntil;
        }
    }
    return waiting;
 }
 static Action TrayIconsChanged;
 static void NotifyTrayIcons(){var handler=TrayIconsChanged;if(handler!=null)try{handler();}catch(Exception){}}
 static string TrayScheduleHint(){
    if(schedules.Count>0){
        DateTimeOffset earliest;int waiting=WaitingWatches(out earliest);
        if(waiting==0)return "续作 "+schedules.Count+" 个项目";
        return "等额度 "+waiting+" 个会话";
    }
    return armed!=null?"监测中":"";
 }
 static string RunStatus(ScheduleRun run,DateTimeOffset now){
    var list=run.Watches;
    if(list.Count==0)return "";
    var first=list[0];
    string final=list.Count==1?FinalStatus(first,now):null;
    if(final!=null)return final;
    int waiting=0;DateTimeOffset? due=null;
    foreach(var a in list){
        if(a.WaitUntil>now||a.Failed){
            waiting++;
            if(a.WaitUntil>now&&(!due.HasValue||a.WaitUntil<due.Value))due=a.WaitUntil;
        }
    }
    string mode=first.Timed?"截止 "+DisplayTime(first.Until):
        first.Unlimited?"按额度停止":list.Count==1?"还可发 "+first.Left+" 次":"按次数或额度停止";
    string text=list.Count+" 个会话 · "+mode;
    if(waiting>0){
        text+=" · 等额度";
        if(due.HasValue)text+="至 "+DisplayTime(due.Value);
        if(waiting>1)text+="（"+waiting+" 个）";
    }
    if(run.StoppedCount>0)text+=" · 已停 "+run.StoppedCount+"（"+run.LastStop+"）";
    return text;
 }
 static void DeferMenuAction(Action action){
    System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=1};
    timer.Tick+=delegate{timer.Stop();timer.Dispose();action();};
    timer.Start();
 }
 static void BuildProjectMenu(){
    ClearMenuItems(stopWatch.DropDownItems);
    if(schedules.Count==0)return;
    foreach(var run in schedules.ToArray()){
        var target=run;
        var item=new ToolStripMenuItem("停止「"+ProjectLeaf(run.Project)+"」  ·  "+run.Status){ToolTipText=run.Project+"  —  点击停止此项目的后续发送"};
        item.Click+=delegate{DeferMenuAction(delegate{StopRun(target,"已停止「"+ProjectLeaf(target.Project)+"」的续作");});};
        stopWatch.DropDownItems.Add(item);
    }
    stopWatch.DropDownItems.Add(new ToolStripSeparator());
    var all=new ToolStripMenuItem("停止全部续作（"+schedules.Count+" 个项目）");
    all.Click+=delegate{DeferMenuAction(delegate{StopSchedule("已停止全部续作");});};
    stopWatch.DropDownItems.Add(all);
 }
 static void RefreshMenuState(){
    bool running=schedules.Count>0;
    choose.Enabled=armed==null&&!recoveryBusy;
    stopWatch.Available=running||armed!=null;
    setting.Enabled=!running;
    if(running){
        stopWatch.Enabled=true;
        stopWatch.Text="当前续作项目（"+schedules.Count+"）";
        BuildProjectMenu();
        UpdateScheduleStatus();
    }else{
        ClearMenuItems(stopWatch.DropDownItems);
        stopWatch.Text="取消重置后恢复";
        stopWatch.Enabled=armed!=null;
    }
    if(PollingChanged!=null)PollingChanged(running);
    NotifyTrayIcons();
 }
 static Action<bool> PollingChanged;
 static void StopRun(ScheduleRun run,string message){
    if(run==null||!schedules.Remove(run))return;
    foreach(var a in run.Watches)a.Cancelled=true;
    stateLabel.Text=message;
    RefreshMenuState();
 }
 static void StopSchedule(string message){
    if(schedules.Count==0)return;
    foreach(var run in schedules)foreach(var a in run.Watches)a.Cancelled=true;
    schedules.Clear();nextCheck=DateTimeOffset.MinValue;
    stateLabel.Text=message;
    RefreshMenuState();
 }
 static void StartSchedule(List<Watch> selected,DateTimeOffset until,int reserve,bool timed,int count){
    if(armed!=null||selected==null||selected.Count==0||until<=DateTimeOffset.Now||
       selected.Any(a=>!String.Equals(a.Project,selected[0].Project,StringComparison.OrdinalIgnoreCase))||
       schedules.Any(r=>String.Equals(r.Project,selected[0].Project,StringComparison.OrdinalIgnoreCase)))return;
    foreach(var a in selected){
        a.Loop=true;a.Timed=timed;a.ShortFloor=reserve;a.Until=until;
        a.Unlimited=count==0;a.Left=Math.Max(1,count);a.Cancelled=false;
    }
    ScheduleRun run=new ScheduleRun{Project=selected[0].Project,Watches=selected};
    run.Status=RunStatus(run,DateTimeOffset.UtcNow);
    schedules.Add(run);nextCheck=DateTimeOffset.MinValue;
    RefreshMenuState();
 }
 static bool TryStartScheduleForThread(List<Watch> sessions,string threadId,string untilText){
    if(sessions==null||string.IsNullOrEmpty(threadId)||string.IsNullOrEmpty(untilText))return false;
    Watch target=sessions.FirstOrDefault(a=>String.Equals(a.ThreadId,threadId,StringComparison.OrdinalIgnoreCase));
    if(target==null)return false;
    DateTimeOffset until;
    if(!DateTimeOffset.TryParseExact(untilText,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out until))return false;
    int before=schedules.Count;
    StartSchedule(new List<Watch>{target},until,floor,true,0);
    return schedules.Count==before+1;
 }
 static async Task PollSchedule(Func<Dictionary<int,Limit>> read,Func<Watch,string> send){
    if(schedules.Count==0)return;
    DateTimeOffset now=DateTimeOffset.UtcNow;
    foreach(ScheduleRun run in schedules.ToArray()){
        if(run.Watches.Count==0){StopRun(run,run.LastStop??"提交未确认，全部停止");continue;}
        if(now>=run.Watches[0].Until){StopRun(run,"已到截止时间，全部停止");continue;}
        var list=run.Watches;
        var ready=new List<Watch>();
        foreach(var a in list.ToArray()){
            bool ok=false;
            try{
                if(now<a.WaitUntil&&new FileInfo(a.FileName).Length==a.Offset)continue;
                ok=await Task.Run(()=>ObserveLoop(a));
            }catch(Exception){a.StopReason="无法读取会话日志";}
            if(!schedules.Contains(run))break;
            if(!ok||((a.Queued||a.ExpectText)&&DateTimeOffset.UtcNow>=a.AckBy)){
                run.LastStop=ok?"等待回执超时":a.StopReason;
                list.Remove(a);run.StoppedCount++;continue;
            }
            if(a.Turn!=null||a.Queued||a.ExpectText)continue;
            if(a.Left==0){list.Remove(a);continue;}
            if(now>=a.WaitUntil)ready.Add(a);
        }
        if(!schedules.Contains(run))continue;
        if(list.Count==0){
            StopRun(run,run.StoppedCount>0?run.LastStop:"最后一轮已完成");
            continue;
        }
        run.Ready=ready;
    }
    if(schedules.Count==0)return;
    now=DateTimeOffset.UtcNow;
    var readyAll=new List<Watch>();
    foreach(var run in schedules)readyAll.AddRange(run.Ready);
    if(readyAll.Count>0&&now>=nextCheck){
        nextCheck=now.AddSeconds(30);
        Dictionary<int,Limit> snapshot;
        try{snapshot=await Task.Run(read);}
        catch(Exception){stateLabel.Text="额度查询失败，稍后复查";return;}
        foreach(ScheduleRun run in schedules.ToArray()){
            if(!schedules.Contains(run))continue;
            var list=run.Watches;
            foreach(var a in run.Ready.ToArray()){
                if(!schedules.Contains(run)||!list.Contains(a))continue;
                if(DateTimeOffset.UtcNow>=list[0].Until){StopRun(run,"已到截止时间，全部停止");break;}
                if(a.Timed){
                    if(!CanRepeat(a,snapshot,DateTimeOffset.UtcNow))continue;
                }else{
                    var reason=Block(a,snapshot,DateTimeOffset.UtcNow);
                    if(reason!=null){StopRun(run,reason);break;}
                }
                var result=await Task.Run(()=>send(a));
                if(!schedules.Contains(run))break;
                if(result==Sent)MarkSent(a);
                else{run.LastStop=result;list.Remove(a);run.StoppedCount++;}
            }
            if(schedules.Contains(run)&&run.Watches.Count==0)StopRun(run,run.LastStop??"提交未确认，全部停止");
        }
        if(readyAll.All(a=>a.Queued))nextCheck=DateTimeOffset.MinValue;
    }
    foreach(ScheduleRun run in schedules.ToArray()){
        if(run.Watches.Count==0){StopRun(run,run.LastStop??"提交未确认，全部停止");continue;}
        if(DateTimeOffset.UtcNow>=run.Watches[0].Until){StopRun(run,"已到截止时间，全部停止");continue;}
        run.Status=RunStatus(run,DateTimeOffset.UtcNow);
    }
    UpdateScheduleStatus();
 }
 static readonly ToolStripMenuItem choose=new ToolStripMenuItem("按项目选择对话");
 static bool ArmRecovery(Watch target,int reserve){
    if(target==null||target.Turn==null||target.Loop||target.Failed||target.Cancelled||
       armed!=null||recoveryBusy||schedules.Count>0)return false;
    target.ShortFloor=reserve;
    armed=target;
    stateLabel.Text="等待额度耗尽 · "+target.Label;
    RefreshMenuState();
    return true;
 }
 static void AddResume(ContextMenuStrip menu,EventHandler refresh){
    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add(quotaLine);menu.Items.Add(weekLine);
    menu.Items.Add(new ToolStripSeparator());
    Caption();menu.Items.Add(setting);
    setting.Click+=delegate{Configure(null);};
    menu.Items.Add(stateLabel);
    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add(choose);menu.Items.Add(stopWatch);
    menu.Items.Add(new ToolStripSeparator());menu.Items.Add(versionLabel);
    StyleMenu(stopWatch.DropDown);
    stopWatch.DropDownOpening+=delegate{if(schedules.Count>0)BuildProjectMenu();};
    stopWatch.Click+=delegate{
        if(schedules.Count==0)EndWatch("已取消后续发送");
    };
    choose.Click+=delegate{
        if(armed!=null||recoveryBusy)return;
        editing=true;
        try{
            var busy=new HashSet<string>(schedules.Select(r=>r.Project),StringComparer.OrdinalIgnoreCase);
            var available=Active().Where(a=>!busy.Contains(a.Project)).ToList();
            if(available.Count==0){stateLabel.Text=schedules.Count>0?"没有其他项目可续作":"没有可用的本地会话";return;}
            var area=Screen.FromRectangle(menu.Bounds).WorkingArea;
            ShowSchedule(available,area);
        }
        catch(Exception){stateLabel.Text="无法打开续作窗口，请检查会话";}
        finally{editing=false;}
        if(armed!=null)refresh(null,EventArgs.Empty);
    };
    RefreshMenuState();
 }
}
