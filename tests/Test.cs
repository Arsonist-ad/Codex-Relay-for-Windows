using System.Windows.Forms;
using System;
using System.IO;
using System.Text;
using System.Linq;
internal static partial class QuotaTray {
 static void Assert(bool ok,string name){if(!ok){Console.WriteLine("FAIL "+name);Environment.ExitCode=1;return;}Console.WriteLine("PASS "+name);}
 static void TestScreens(){
  foreach(var screen in Screen.AllScreens){
   var area=screen.WorkingArea;
   using(var dialog=new ScheduleForm(new System.Collections.Generic.List<Watch>{
        new Watch{Project=new string('W',120),Label="会话示例"}},area)){
     dialog.Show();Application.DoEvents();
     var projectBox=dialog.Controls.OfType<ComboBox>().Single();
     projectBox.DroppedDown=true;Application.DoEvents();
     Assert(area.Contains(dialog.Bounds)&&area.Contains(projectBox.RectangleToScreen(projectBox.ClientRectangle)),"picker stays on screen");
     projectBox.DroppedDown=false;dialog.Close();
   }
   foreach(bool right in new[]{true,false}){
    using(var menu=new ContextMenuStrip()){
     StyleMenu(menu);
     var root=new ToolStripMenuItem("按项目选择对话");
     menu.Items.Add(root); StyleMenu(root.DropDown);
     var project=new ToolStripMenuItem(@"D:\Projects\Example (2)");
     if(right)project.Text=new string('W',32);
     root.DropDownItems.Add(project);StyleMenu(project.DropDown);
     project.DropDownItems.Add("空闲   "+new string('测',30)+" · 123456789abc");
     menu.Show(new System.Drawing.Point(right?area.Right-12:area.Left+12,area.Bottom-10),
       right?ToolStripDropDownDirection.AboveLeft:ToolStripDropDownDirection.AboveRight);
     root.ShowDropDown();project.ShowDropDown();Application.DoEvents();
     Console.WriteLine("screen {0} menu {1} project {2} chat {3}",area,menu.Bounds,root.DropDown.Bounds,project.DropDown.Bounds);
     Assert(project.DropDown.Visible && area.Contains(root.DropDown.Bounds) && area.Contains(project.DropDown.Bounds),"same screen");
     menu.Close();
    }
   }
  }
 }
 static void Test(){
  if(Environment.GetEnvironmentVariable("RELAY_TEST_SCREENS")=="1"){SetProcessDPIAware();Application.EnableVisualStyles();TestScreens();}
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
    Assert(FinalStatus(loop,now)=="最后一轮已完成","final completion");
    loop.Queued=true;loop.AckBy=now.AddMinutes(1);
    Assert(FinalStatus(loop,now).Contains("等待"),"final receipt pending");
    Assert(FinalStatus(loop,now.AddMinutes(2)).Contains("未确认"),"final receipt timeout");
    loop.Queued=false;
    var timed=Candidate(path);timed.Timed=true;timed.Loop=true;timed.ShortFloor=30;timed.Until=now.AddHours(6);
    Assert(CanRepeat(timed,limits,now),"timed ready");
    MarkSent(timed);
    Assert(timed.Left==1 && !CanRepeat(timed,limits,now),"timed waits for ack");
    var nextId=Guid.NewGuid().ToString();
    File.AppendAllText(path,(head+ack+fail).Replace(turn,nextId));
    Assert(ObserveLoop(timed)&&timed.Failed && !CanRepeat(timed,limits,now),"quota fault waits for reset");
    limits[300].Remaining=0;
    Assert(!CanRepeat(timed,limits,now),"exhaustion pauses");
    limits[300].Remaining=90;limits[300].Resets=now.AddHours(5);
    Assert(!CanRepeat(timed,limits,now.AddMinutes(1)) && CanRepeat(timed,limits,now.AddHours(1)),"resume after refresh");
    Assert(!CanRepeat(timed,limits,timed.Until),"deadline stops");
    limits[10080].Remaining=0;
    Assert(!CanRepeat(timed,limits,now.AddHours(2)),"weekly pause");
    limits[10080].Remaining=1;
    limits[300].Remaining=31;
    loop.Offset=new FileInfo(path).Length;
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
    File.WriteAllText(path,head+done);
    limits[300].Remaining=80;
    int sent=0;
    Action tick=delegate{
        var task=PollSchedule(()=>limits,a1=>{sent++;return Sent;});
        while(!task.IsCompleted){Application.DoEvents();System.Threading.Thread.Sleep(5);}
        task.GetAwaiter().GetResult();
    };
    var selected=Candidate(path);
    var group=new System.Collections.Generic.List<Watch>{selected};
    StartSchedule(group,now.AddHours(2),30,false,2);
    tick();tick();
    Assert(sent==1&&selected.Left==1,"bounded sends once before receipt");
    File.AppendAllText(path,(head+ack+done).Replace(turn,Guid.NewGuid().ToString()));
    tick();tick();
    Assert(sent==2&&schedule!=null&&selected.Left==0,"bounded waits for final receipt");
    File.AppendAllText(path,(head+ack+done).Replace(turn,Guid.NewGuid().ToString()));
    tick();
    Assert(sent==2&&schedule==null&&stateLabel.Text=="最后一轮已完成","bounded completes exactly twice");
    selected=Candidate(path);
    StartSchedule(new System.Collections.Generic.List<Watch>{selected},now.AddHours(2),30,false,0);
    limits[300].Remaining=30;tick();
    Assert(schedule==null&&sent==2,"quota only stops at floor");
    selected=Candidate(path);
    StartSchedule(new System.Collections.Generic.List<Watch>{selected},now.AddHours(2),30,true,0);
    limits[300].Remaining=0;tick();
    Assert(schedule!=null&&sent==2&&selected.WaitUntil>now,"timed pauses at exhaustion");
    selected.WaitUntil=now.AddSeconds(-1);nextCheck=DateTimeOffset.MinValue;
    limits[300].Remaining=85;tick();
    Assert(sent==3&&selected.Queued,"timed resumes after reset");
    File.AppendAllText(path,(head+ack+done).Replace(turn,Guid.NewGuid().ToString()));
    tick();
    Assert(sent==4&&selected.Queued,"timed continues without count");
    selected.Until=now.AddSeconds(-1);tick();
    Assert(schedule==null&&selected.Cancelled&&sent==4,"deadline ends all sends");
    File.WriteAllText(path,head+done);
    selected=Candidate(path);
    StartSchedule(new System.Collections.Generic.List<Watch>{selected},now.AddHours(2),0,true,0);
    StopSchedule("取消");tick();
    Assert(schedule==null&&selected.Cancelled&&sent==4,"manual stop");
    StartSchedule(new System.Collections.Generic.List<Watch>{Candidate(path),new Watch{Project="another"}},now.AddHours(2),0,true,0);
    Assert(schedule==null,"reject mixed projects");
  }finally{File.Delete(path);}
  if(Environment.GetEnvironmentVariable("RELAY_CHECK_LOCAL")=="1")Console.WriteLine("Sessions (read only): "+Active().Count);
  using(var form=new ScheduleForm(new System.Collections.Generic.List<Watch>{
      new Watch{Project="D:\\Demo",Label="测试对话"},new Watch{Project="D:\\Other",Label="其他会话"}},Screen.FromPoint(Cursor.Position).WorkingArea)){
    Assert(!form.Timed&&form.CountLimit==1,"bounded default");
    form.Controls.OfType<RadioButton>().First(r=>r.Text.StartsWith("①")).Checked=true;
    Assert(form.Timed && form.CountLimit==0,"deadline disables count");
    form.Controls.OfType<RadioButton>().First(r=>r.Text.StartsWith("②")).Checked=true;
    form.Controls.OfType<CheckBox>().Single().Checked=false;
    Assert(!form.Timed&&form.CountLimit==0,"quota only");
    var pick=form.Controls.OfType<ComboBox>().Single();
    var chats=form.Controls.OfType<CheckedListBox>().Single();
    Assert(form.Selected.Count==0 && chats.Items.Count==1,"no default selection");
    chats.SetItemChecked(0,true);
    Assert(form.Selected.Count==1 && form.Selected[0].Project=="D:\\Demo","only selected project");
    pick.SelectedIndex=1;
    Assert(form.Selected.Count==0,"switch clears selection");
    if(Environment.GetEnvironmentVariable("RELAY_TEST_SCREENS")=="1"){
      pick.SelectedIndex=0;
      form.Controls.OfType<CheckBox>().Single().Checked=true;
      form.Show();Application.DoEvents();
      chats.SetItemChecked(0,true);Application.DoEvents();
      Assert(form.Controls.Cast<Control>().All(c=>form.ClientRectangle.Contains(c.Bounds)),"schedule controls fit");
      Assert(Screen.FromPoint(Cursor.Position).WorkingArea.Contains(form.Bounds),"schedule on invoking screen");
      Console.WriteLine("form "+form.Bounds+" client "+form.ClientRectangle);
      using(var b=new System.Drawing.Bitmap(form.Width,form.Height)){
        form.DrawToBitmap(b,form.ClientRectangle);b.Save("schedule.png",System.Drawing.Imaging.ImageFormat.Png);
      }
    }
  }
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
