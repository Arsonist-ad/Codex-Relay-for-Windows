using System;
using System.IO;
using System.Text;
using System.Linq;
internal static partial class QuotaTray {
 static void Assert(bool ok,string name){if(!ok){Console.WriteLine("FAIL "+name);Environment.ExitCode=1;return;}Console.WriteLine("PASS "+name);}
 static void Test(){
  string id=Guid.NewGuid().ToString(),turn=Guid.NewGuid().ToString();
  var path=Path.Combine(Path.GetTempPath(),"rollout-"+id+".jsonl");
  string head=Json.Serialize(new{type="session_meta",payload=new{id=id,source="vscode",thread_source="user"}})+"\n"+
              Json.Serialize(new{type="event_msg",payload=new{type="task_started",turn_id=turn}})+"\n";
  string fail=Json.Serialize(new{type="event_msg",payload=new{type="task_complete",turn_id=turn,error=new{codex_error_info="usage_limit_exceeded"}}})+"\n";
  try{
    File.WriteAllText(path,head);
    var watch=Candidate(path);
    Assert(watch!=null && Observe(watch) && Observe(watch) && watch.Offset>0 && !watch.Failed,"running");
    File.AppendAllText(path,fail);
    Assert(Observe(watch)&&watch.Failed && Observe(watch),"confirmed error");
    Assert(Candidate(path)!=null,"idle selectable after quota failure");
    File.AppendAllText(path,head);
    Assert(!Observe(watch),"new activity cancels");
    foreach(var alt in new[]{fail.Replace(turn,id),fail.Replace("usage_limit_exceeded","network"),fail.Replace("task_complete","turn_aborted"),fail.Replace("task_complete","user_message"),"{\"type\":\"event_msg\",\"payload\":{\"type\":\"task_complete\"}}\n"}){
      File.WriteAllText(path,head);watch=Candidate(path);File.AppendAllText(path,alt);
      Assert(!Observe(watch),"ignore unrelated/aborted/success");
    }
    File.WriteAllText(path,head);watch=Candidate(path);File.AppendAllText(path,fail.Trim());
    try{Observe(watch);Assert(false,"truncated");}catch(InvalidDataException){Assert(true,"truncated");}
    var done=Json.Serialize(new{type="event_msg",payload=new{type="task_complete",turn_id=turn,last_agent_message="done"}})+"\n";
    var ack=Json.Serialize(new{type="event_msg",payload=new{type="item_completed",thread_id=id,turn_id=turn,item=new{type="UserMessage",content=new[]{new{type="text",text="继续"}}}}})+"\n";
    File.WriteAllText(path,head);
    var loop=Candidate(path);loop.Left=3;loop.ShortFloor=30;
    Assert(loop.Turn==turn && ObserveLoop(loop),"wait running");
    File.AppendAllText(path,done);
    Assert(ObserveLoop(loop)&&loop.Turn==null,"completion opens one slot");
    Assert(Candidate(path).Turn==null,"idle selectable");
    for(int i=0;i<3;i++){
        MarkSent(loop);
        Assert(loop.Queued && ObserveLoop(loop) && loop.Queued,"do not resend before receipt");
        var next=Guid.NewGuid().ToString();
        File.AppendAllText(path,(head+ack+done).Replace(turn,next));
        Assert(ObserveLoop(loop)&&!loop.Queued&&!loop.ExpectText&&loop.Turn==null,"ack and complete");
    }
    var now=DateTimeOffset.UtcNow;
    var limits=new System.Collections.Generic.Dictionary<int,Limit>{
      {300,new Limit{Remaining=31,Resets=now.AddHours(1)}},{10080,new Limit{Remaining=1,Resets=now.AddDays(1)}}};
    Assert(loop.Left==0&&Block(loop,limits,now)!=null,"count cap");
    loop.Left=1;
    Assert(Block(loop,limits,now)==null,"one percent weekly permitted");
    limits[300].Remaining=30;
    Assert(Block(loop,limits,now)!=null,"stop at 30");
    loop.ShortFloor=0;limits[300].Remaining=0;
    Assert(Block(loop,limits,now)!=null,"stop at zero");
    limits[300].Remaining=1;
    Assert(Block(loop,limits,now)==null,"one percent five hour allowed");
    MarkSent(loop);File.AppendAllText(path,head+ack.Replace("继续","不同内容"));
    Assert(!ObserveLoop(loop),"different user message stops");
    File.WriteAllText(path,head);loop=Candidate(path);File.AppendAllText(path,fail);
    Assert(!ObserveLoop(loop),"failure stops repeat");
    File.WriteAllText(path,head);loop=Candidate(path);File.AppendAllText(path,fail.Replace("task_complete","turn_aborted"));
    Assert(!ObserveLoop(loop),"abort stops repeat");
  }finally{File.Delete(path);}
  if(Environment.GetEnvironmentVariable("RELAY_CHECK_LOCAL")=="1")Console.WriteLine("Sessions (read only): "+Active().Count);
  var t=DateTimeOffset.UtcNow;
  var custom=new Ticket{Floor=20};
  custom.Ready(t,0,80,t.AddMinutes(2),t.AddDays(1));
  Assert(!custom.Ready(t.AddMinutes(3),99,20,t.AddHours(4),t.AddDays(1)),"custom 20 boundary");
  Assert(custom.Ready(t.AddMinutes(3),99,21,t.AddHours(4),t.AddDays(1)),"above 20");
  using(var sheet=new Sheet(new Watch{Loop=true,Label="项目示例 · 123456789abc",ThreadId="12345678-1234-4321-8421-123456789abc"})){
    sheet.Count=3;sheet.CreateControl();foreach(System.Windows.Forms.Control c in sheet.Controls){var handle=c.Handle;Assert(sheet.ClientRectangle.Contains(c.Bounds),"button bounds");}
    using(var b=new System.Drawing.Bitmap(sheet.Width,sheet.Height)){
        sheet.DrawToBitmap(b,sheet.ClientRectangle);b.Save("dialog.png",System.Drawing.Imaging.ImageFormat.Png);
    }
  }
  var never=new Ticket{Floor=100};never.Ready(t,0,50,t.AddMinutes(1),t.AddDays(1));Assert(!never.Ready(t.AddMinutes(2),100,100,t.AddHours(4),t.AddDays(1)),"100 blocks");var weekly=new Ticket();
  Assert(!weekly.Ready(t,0,0,t.AddMinutes(2),t.AddDays(2)) && weekly.Due==t.AddDays(2),"wait for weekly reset");
  Assert(!weekly.Ready(t.AddDays(1),80,90,t.AddDays(1.1),t.AddDays(8)),"both windows protected");
  using(var menu=new System.Windows.Forms.ContextMenuStrip()){
    StyleMenu(menu);AddResume(menu,delegate{});
    Assert(menu.Items.Count==7 && !stopWatch.Enabled && armed==null,"menu defaults off");
  }
  var a=new Ticket{Floor=10};
  Assert(!a.Ready(t,100,100,t.AddHours(5),t.AddDays(7)),"no prior limit");
  Assert(!a.Ready(t,0,70,t.AddMinutes(3),t.AddDays(2)),"record exhaustion");
  Assert(!a.Ready(t.AddMinutes(2),80,70,t.AddHours(5),t.AddDays(2)),"too early");
  Assert(!a.Ready(t.AddMinutes(4),90,10,t.AddHours(5),t.AddDays(2)),"weekly floor");
  Assert(!a.Ready(t.AddMinutes(4),90,70,t.AddMinutes(3),t.AddDays(2)),"stale snapshot");
  Assert(a.Ready(t.AddMinutes(4),90,70,t.AddHours(5),t.AddDays(2)),"fresh reset");
  Assert(!a.Ready(t.AddMinutes(5),90,70,t.AddHours(5),t.AddDays(2)),"at most once");
 }
}
class Runner {[STAThread] static void Main(){try{typeof(QuotaTray).GetMethod("Test",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).Invoke(null,null);}catch(Exception e){Console.WriteLine(e.GetBaseException());Environment.ExitCode=2;}}}
