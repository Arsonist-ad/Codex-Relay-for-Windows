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
      Assert(LayoutScale(120)==1f&&LayoutScale(144)>1f,"compact scale at 125 percent");
      Console.WriteLine("Layout "+MonitorScale(area)+" "+area+" "+dialog.Bounds);
      var size=dialog.Size;
      foreach(float zoom in new[]{LayoutScale(96),LayoutScale(120),LayoutScale(144),LayoutScale(192),MonitorScale(area)}){
        dialog.ApplyScale(zoom);Application.DoEvents();
        Assert(dialog.Controls.Cast<Control>().Where(c=>c.Visible).All(c=>dialog.ClientRectangle.Contains(c.Bounds)),"controls fit at "+zoom);
      }
      Assert(dialog.Size==size&&dialog.chats.ItemHeight==(int)Math.Round(52*MonitorScale(area)),"DPI round trip");
      Assert(area.Contains(dialog.Bounds)&&area.Contains(dialog.project.RectangleToScreen(dialog.project.ClientRectangle)),"picker stays on screen");
      dialog.ShowProjectMenu();Application.DoEvents();
      var projectMenu=dialog.ProjectMenu;
      Assert(projectMenu!=null&&projectMenu.Visible&&area.Contains(projectMenu.Bounds),"project list stays on screen");
      if(projectMenu!=null)using(var b=new System.Drawing.Bitmap(projectMenu.Width,projectMenu.Height)){
        projectMenu.DrawToBitmap(b,projectMenu.ClientRectangle);b.Save("project-popup.png",System.Drawing.Imaging.ImageFormat.Png);
      }
      if(projectMenu!=null)projectMenu.Choose(0);
      Application.DoEvents();
      Assert(dialog.ProjectMenu==null&&dialog.project.SelectedIndex==0,"project list closes after choosing");
      dialog.timed.Checked=true;
      var oldEnd=dialog.end.Value;
      dialog.ShowDeadlineMenu();Application.DoEvents();
      Assert(dialog.ProjectMenu.Visible&&area.Contains(dialog.ProjectMenu.Bounds),"deadline menu on same display");
      dialog.ProjectMenu.Close();Application.DoEvents();
      Assert(dialog.end.Value==oldEnd,"cancel keeps deadline");
      dialog.ShowDeadlineMenu();Application.DoEvents();
      using(var b=new System.Drawing.Bitmap(dialog.ProjectMenu.Width,dialog.ProjectMenu.Height)){
        dialog.ProjectMenu.DrawToBitmap(b,dialog.ProjectMenu.ClientRectangle);
        b.Save("deadline-popup.png",System.Drawing.Imaging.ImageFormat.Png);
      }
      dialog.ProjectMenu.Choose(5);Application.DoEvents();
      Assert(dialog.end.Valid&&dialog.end.Value==DateTime.Today.AddDays(1).AddHours(7),"tomorrow preset");
      dialog.end.SetText("bad");dialog.ShowDeadlineMenu();Application.DoEvents();
      dialog.ProjectMenu.Choose(2);Application.DoEvents();
      Assert(dialog.end.Valid&&Math.Abs((dialog.end.Value-DateTime.Now).TotalMinutes-120)<1.1,"relative preset repairs invalid entry");
      dialog.Close();Application.DoEvents();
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
  if(Environment.GetEnvironmentVariable("RELAY_TEST_SCREENS")=="1"){EnableDpi();Application.EnableVisualStyles();TestScreens();}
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
    var ack=Json.Serialize(new{type="event_msg",payload=new{type="item_completed",thread_id=id,turn_id=turn,item=new{type="UserMessage",content=new[]{new{type="text",text=ResumePrompt}}}}})+"\n";
    Assert(!ResumePrompt.Contains("忽略")&&ResumePrompt.Contains("原有指令")&&ResumePrompt.Contains("权限边界")&&RecoveryPrompt.Contains("避免重复操作"),"continuation prompt guidance");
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
    MarkSent(loop);File.AppendAllText(path,head+ack.Replace(ResumePrompt,"不同内容"));
    Assert(!ObserveLoop(loop)&&loop.StopReason=="检测到其他消息","different user message stops");
    File.WriteAllText(path,head);loop=Candidate(path);File.AppendAllText(path,fail);
    Assert(!ObserveLoop(loop),"failure stops repeat");
    File.WriteAllText(path,head);loop=Candidate(path);File.AppendAllText(path,fail.Replace("task_complete","turn_aborted"));
    Assert(!ObserveLoop(loop)&&loop.StopReason=="本轮已取消","abort stops repeat");
    Assert(DisplayTime(DateTimeOffset.Now).StartsWith("今天")&&DisplayTime(DateTimeOffset.Now.AddDays(1)).StartsWith("明天"),"relative dates");
    File.WriteAllText(path,head+done);
    limits[300].Remaining=80;
    bool polling=false;
    PollingChanged=active=>polling=active;
    int sent=0;
    Action tick=delegate{
        var task=PollSchedule(()=>limits,a1=>{sent++;return Sent;});
        while(!task.IsCompleted){Application.DoEvents();System.Threading.Thread.Sleep(5);}
        task.GetAwaiter().GetResult();
    };
    const string pending="示例模块已完成并提交。整体验收仍待验证。本次未重复操作，已停止。";
    Assert(ResumePrompt.Contains("完整规划")&&ResumePrompt.Contains("验收")&&ResumePrompt.Contains("授权")&&RecoveryPrompt.Contains("完整规划"),"plan-aware instructions");
    foreach(bool byTime in new[]{true,false}){
        File.WriteAllText(path,head+done);
        var target=Candidate(path);
        StartSchedule(new System.Collections.Generic.List<Watch>{target},now.AddHours(2),0,byTime,5);
        int before=sent;
        tick();
        File.AppendAllText(path,(head+ack+done.Replace("done",pending)).Replace(turn,Guid.NewGuid().ToString()));
        tick();tick();
        Assert(sent==before+2&&schedules.Count==1&&target.Queued,"pending acceptance proceeds exactly once "+byTime);
        File.AppendAllText(path,(head+ack+done.Replace("done","验收通过。\\n[RELAY_STOP]")).Replace(turn,Guid.NewGuid().ToString()));
        tick();tick();
        Assert(sent==before+2&&schedules.Count==0,"stop after plan acceptance "+byTime);
        StopSchedule("cleanup");
    }
    foreach(var reply in new[]{"整体规划已完成。","已停止续作。","需要新的授权。\\n[RELAY_STOP]","处理完毕。\\n[RELAY_STOP]"}){
        foreach(bool byTime in new[]{true,false}){
            File.WriteAllText(path,head+done);
            var target=Candidate(path);
            StartSchedule(new System.Collections.Generic.List<Watch>{target},now.AddHours(2),0,byTime,5);
            int before=sent;
            tick();
            File.AppendAllText(path,(head+ack+done.Replace("done",reply)).Replace(turn,Guid.NewGuid().ToString()));
            tick();tick();
            Assert(sent==before+1&&schedules.Count==0&&!polling&&stateLabel.Text.Contains("结束续作"),"stop after explicit completion "+byTime);
            StopSchedule("cleanup");
        }
    }
    File.WriteAllText(path,head+done);
    var repeating=Candidate(path);
    StartSchedule(new System.Collections.Generic.List<Watch>{repeating},now.AddHours(2),0,true,0);
    tick();
    int firstSend=sent;
    for(int n=0;n<2;n++){
        File.AppendAllText(path,(head+ack+done.Replace("done","目前没有其他修改，等待后续安排。")).Replace(turn,Guid.NewGuid().ToString()));
        tick();
    }
    Assert(sent==firstSend+1&&schedules.Count==0&&stateLabel.Text.Contains("回复相同"),"identical replies stop the loop");
    foreach(var progress in new[]{pending,"示例子任务已完成。未重复操作，已停止。","任务已完成。","本阶段结束，无需重复操作。","构建已完成，接下来跑测试。","后台服务已停止。","任务尚未完成。","示例 [RELAY_STOP] 不是本轮结果。"}){
        File.WriteAllText(path,head);
        var ongoing=Candidate(path);
        File.AppendAllText(path,done.Replace("done",progress));
        Assert(ObserveLoop(ongoing)&&ongoing.Turn==null,"progress is not a final stop");
    }
    File.WriteAllText(path,head+done);
    sent=0;
    var selected=Candidate(path);
    var group=new System.Collections.Generic.List<Watch>{selected};
    StartSchedule(group,now.AddHours(2),30,false,2);
    Assert(polling,"start polling only with schedules");
    tick();tick();
    Assert(sent==1&&selected.Left==1,"bounded sends once before receipt");
    File.AppendAllText(path,(head+ack+done).Replace(turn,Guid.NewGuid().ToString()));
    tick();tick();
    Assert(sent==2&&schedules.Count==1&&selected.Left==0,"bounded waits for final receipt");
    File.AppendAllText(path,(head+ack+done).Replace(turn,Guid.NewGuid().ToString()));
    tick();
    Assert(!polling,"stop polling when idle");
    PollingChanged=null;
    Assert(sent==2&&schedules.Count==0&&stateLabel.Text=="最后一轮已完成","bounded completes exactly twice");
    selected=Candidate(path);
    StartSchedule(new System.Collections.Generic.List<Watch>{selected},now.AddHours(2),30,false,0);
    limits[300].Remaining=30;tick();
    Assert(schedules.Count==0&&sent==2,"quota only stops at floor");
    selected=Candidate(path);
    StartSchedule(new System.Collections.Generic.List<Watch>{selected},now.AddHours(2),30,true,0);
    limits[300].Remaining=0;tick();
    Assert(schedules.Count==1&&sent==2&&selected.WaitUntil>now,"timed pauses at exhaustion");
    Assert(schedules[0].Status.Contains("等额度至")&&stateLabel.Text.Contains("等额度至")&&TrayScheduleHint().Contains("等额度 1 个会话"),"waiting shows reset time in menu and tray hint");
    selected.WaitUntil=now.AddSeconds(-1);nextCheck=DateTimeOffset.MinValue;
    limits[300].Remaining=85;tick();
    Assert(sent==3&&selected.Queued,"timed resumes after reset");
    File.AppendAllText(path,(head+ack+done).Replace(turn,Guid.NewGuid().ToString()));
    tick();
    Assert(sent==4&&selected.Queued,"timed continues without count");
    selected.Until=now.AddSeconds(-1);tick();
    Assert(schedules.Count==0&&selected.Cancelled&&sent==4,"deadline ends all sends");
    File.WriteAllText(path,head+done);
    selected=Candidate(path);
    StartSchedule(new System.Collections.Generic.List<Watch>{selected},now.AddHours(2),0,true,0);
    StopSchedule("取消");tick();
    Assert(schedules.Count==0&&selected.Cancelled&&sent==4,"manual stop");
    StartSchedule(new System.Collections.Generic.List<Watch>{Candidate(path),new Watch{Project="another"}},now.AddHours(2),0,true,0);
    Assert(schedules.Count==0,"reject mixed projects");
    var timeout=Candidate(path);
    StartSchedule(new System.Collections.Generic.List<Watch>{timeout},now.AddHours(2),0,false,1);
    MarkSent(timeout);timeout.AckBy=now.AddSeconds(-1);tick();
    Assert(schedules.Count==0&&stateLabel.Text.Contains("回执超时")&&sent==4,"report timeout without resending");
    var id2=Guid.NewGuid().ToString();var turn2=Guid.NewGuid().ToString();
    var path2=Path.Combine(Path.GetTempPath(),"rollout-"+id2+".jsonl");
    try{
      string head2=Json.Serialize(new{type="session_meta",payload=new{id=id2,source="vscode",thread_source="user"}})+"\n"+
                   Json.Serialize(new{type="event_msg",payload=new{type="task_started",turn_id=turn2}})+"\n";
      string done2=Json.Serialize(new{type="event_msg",payload=new{type="task_complete",turn_id=turn2,last_agent_message="done"}})+"\n";
      File.WriteAllText(path2,head2+done2);
      var first=Candidate(path);first.Project="D:\\One";
      var other=Candidate(path2);other.Project="D:\\Second";
      int multiSent=0,multiReads=0;
      Action tickMulti=delegate{
        var task=PollSchedule(()=>{multiReads++;return limits;},a1=>{multiSent++;return Sent;});
        while(!task.IsCompleted){Application.DoEvents();System.Threading.Thread.Sleep(5);}
        task.GetAwaiter().GetResult();
      };
      StartSchedule(new System.Collections.Generic.List<Watch>{first},DateTimeOffset.UtcNow.AddHours(2),30,false,1);
      Assert(schedules.Count==1&&schedules[0].Project=="D:\\One","first project scheduled");
      StartSchedule(new System.Collections.Generic.List<Watch>{other},DateTimeOffset.UtcNow.AddHours(2),30,false,1);
      Assert(schedules.Count==2&&schedules[1].Project=="D:\\Second","second project starts while first runs");
      Assert(choose.Enabled&&stopWatch.Enabled&&stopWatch.Text=="当前续作项目（2）"&&stopWatch.DropDownItems.Count==4,"multi-project menu states");
      Assert(stateLabel.Text=="续作中 · 2 个项目 · 2 个会话","multi-project status summary");
      var duplicate=Candidate(path);duplicate.Project="D:\\One";
      StartSchedule(new System.Collections.Generic.List<Watch>{duplicate},DateTimeOffset.UtcNow.AddHours(2),30,false,1);
      Assert(schedules.Count==2,"reject duplicate active project");
      tickMulti();
      Assert(multiSent==2&&multiReads==1&&first.Queued&&other.Queued,"both projects send independently with one shared quota read");
      Assert(stopWatch.DropDownItems.Count==4,"multi-project stop menu");
      var stoppedRun=schedules[0];var keptRun=schedules[1];
      Assert(stopWatch.DropDownItems[0].Text.Contains("One")&&stopWatch.DropDownItems[1].Text.Contains("Second"),"project menu lists both projects");
      stopWatch.DropDownItems[0].PerformClick();
      for(int wait=0;wait<20&&schedules.Count>1;wait++){Application.DoEvents();System.Threading.Thread.Sleep(15);}
      Assert(schedules.Count==1&&schedules[0]==keptRun&&stoppedRun.Watches.All(w=>w.Cancelled)&&!other.Cancelled,"stop one project keeps the other");
      Assert(stopWatch.Text=="当前续作项目（1）"&&stopWatch.DropDownItems.Count==3&&stopWatch.DropDownItems[0].Text.Contains("Second"),"remaining project stays in submenu");
      stopWatch.DropDownItems[2].PerformClick();
      for(int wait=0;wait<20&&schedules.Count>0;wait++){Application.DoEvents();System.Threading.Thread.Sleep(15);}
      Assert(schedules.Count==0&&other.Cancelled,"stop all clears remaining projects");
      File.WriteAllText(path,head+done);
      File.WriteAllText(path2,head2+done2);
      var completed=Candidate(path);var continuing=Candidate(path2);
      completed.Project=continuing.Project="same";
      StartSchedule(new System.Collections.Generic.List<Watch>{completed,continuing},now.AddHours(2),0,true,0);
      tickMulti();
      int beforeStop=multiSent;
      File.AppendAllText(path,(head+ack+done.Replace("done","[RELAY_STOP]")).Replace(turn,Guid.NewGuid().ToString()));
      File.AppendAllText(path2,(head+ack+done.Replace("done","构建已完成，接下来跑测试。")).Replace(turn,Guid.NewGuid().ToString()).Replace(id,id2));
      tickMulti();tickMulti();
      Assert(multiSent==beforeStop+1&&schedules.Count==1&&schedules[0].Watches.Single()==continuing&&continuing.Queued,"stop one completed chat without affecting its sibling");
      StopSchedule("test cleanup");
    }finally{File.Delete(path2);}
    var launched=new System.Collections.Generic.List<Watch>{new Watch{Project="D:\\Launch",Label="Launch",ThreadId="launch-thread"}};
    Assert(!TryStartScheduleForThread(launched,"missing","2026-12-21 08:00")&&schedules.Count==0,"launch requires existing session");
    Assert(!TryStartScheduleForThread(launched,"launch-thread","bad-time")&&schedules.Count==0,"launch validates deadline");
    var launchUntil=DateTimeOffset.Now.AddHours(8);
    Assert(TryStartScheduleForThread(launched,"launch-thread",launchUntil.ToString("yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture))&&schedules.Count==1&&schedules[0].Watches[0]==launched[0]&&launched[0].Timed&&launched[0].Unlimited,"launch starts timed schedule");
    StopSchedule("test cleanup");
  }finally{File.Delete(path);}
  if(Environment.GetEnvironmentVariable("RELAY_CHECK_LOCAL")=="1")Console.WriteLine("Sessions (read only): "+Active().Count);
  using(var single=new ScheduleForm(new System.Collections.Generic.List<Watch>{
      new Watch{Project="Sample",Label="任务 A",Turn="one"},
      new Watch{Project="Sample",Label="任务 B",Turn="two"}},Screen.PrimaryScreen.WorkingArea)){
    single.chats.SetItemChecked(0,true);
    single.recover.Checked=true;
    Assert(single.Selected.Single().Turn=="one","preserve one eligible selection");
    single.chats.SetItemChecked(1,true);
    Assert(single.Selected.Single().Turn=="two","only one recovery target");
    single.timed.Checked=true;
    Assert(single.Selected.Count==0,"avoid carrying a recovery into a loop");
  }
  using(var form=new ScheduleForm(new System.Collections.Generic.List<Watch>{
      new Watch{Project="D:\\Demo",Label="测试对话 · 123456789abc"},
      new Watch{Project="D:\\Demo",Label="整理发布说明 · a1b2c3d4e5f6",Turn="running"},
      new Watch{Project="D:\\Demo",Label="检查夜间构建 · 998877665544"},
      new Watch{Project="D:\\Demo",Label="更新依赖版本 · 0f1e2d3c4b5a"},
      new Watch{Project="D:\\Other",Label="其他会话 · 112233445566"}},Screen.FromPoint(Cursor.Position).WorkingArea)){
    Assert(form.Controls.OfType<ChoiceChip>().Count()==3,"three modes in picker");
    Assert(!form.Timed&&form.CountLimit==1,"bounded default");
    form.Controls.OfType<RadioButton>().First(r=>r.Text=="定时").Checked=true;
    Assert(form.Timed && form.CountLimit==0,"deadline disables count");
    form.Controls.OfType<RadioButton>().First(r=>r.Text=="限额 / 限次").Checked=true;
    form.Controls.OfType<CheckBox>().Single().Checked=false;
    Assert(!form.Timed&&form.CountLimit==0,"quota only");
    var pick=form.Controls.OfType<ProjectPicker>().Single();
    var chats=form.Controls.OfType<SessionList>().Single();
    Assert(form.Selected.Count==0 && chats.Items.Count==4,"no default selection");
    Assert(chats.Rows[0].Turn!=null&&chats.Rows[1].Turn==null,"active first");
    Assert(ReserveColor(0)!=Lilac&&ReserveColor(30)==Lilac,"low reserve tint");
    chats.SetItemChecked(0,true);
    Assert(form.Selected.Count==1 && form.Selected[0].Project=="D:\\Demo","only selected project");
    pick.SelectedIndex=1;
    Assert(form.Selected.Count==0 && chats.Items.Count==1,"switch clears selection");
    pick.SelectedIndex=0;
    chats.SetItemChecked(1,true);
    form.recover.Checked=true;
    Assert(form.Recovering&&chats.Items.Count==1&&form.Selected.Count==0&&!form.start.Enabled,"recovery filters idle and clears previous checks");
    chats.SetItemChecked(0,true);
    Assert(form.Selected.Single().Turn=="running"&&form.start.Enabled&&form.CountLimit==0,"recovery accepts active turn only");
    pick.SelectedIndex=1;
    Assert(chats.Items.Count==0&&!form.start.Enabled,"no recovery on idle project");
    form.limited.Checked=true;
    pick.SelectedIndex=0;
    Assert(chats.Items.Count==4&&form.Selected.Count==0&&!chats.SingleCheck,"return to normal selection");
    var end=form.Controls.OfType<TimeField>().Single();
    end.SetValue(DateTime.Now.AddHours(2));
    Assert(form.Until>DateTimeOffset.Now.AddHours(1),"deadline value");
    end.SetText("bad");
    Assert(!end.Valid,"reject invalid deadline");
    end.SetValue(DateTime.Now.AddHours(2));
    Assert(end.Valid && form.Until>DateTimeOffset.Now.AddHours(1),"deadline recovers");
    if(Environment.GetEnvironmentVariable("RELAY_TEST_SCREENS")=="1"){
      form.Controls.OfType<CheckBox>().Single().Checked=true;
      form.Show();Application.DoEvents();
      chats.SetItemChecked(0,true);Application.DoEvents();
      Assert(form.Controls.Cast<Control>().Where(c=>c.Visible).All(c=>form.ClientRectangle.Contains(c.Bounds)),"schedule controls fit");
      Assert(!end.Visible && form.count.Visible,"bounded controls visible");
      Assert(Screen.FromPoint(Cursor.Position).WorkingArea.Contains(form.Bounds),"schedule on invoking screen");
      Console.WriteLine("form "+form.Bounds+" client "+form.ClientRectangle);
      using(var b=new System.Drawing.Bitmap(form.Width,form.Height)){
        form.DrawToBitmap(b,form.ClientRectangle);b.Save("schedule.png",System.Drawing.Imaging.ImageFormat.Png);
      }
      form.timed.Checked=true;System.Threading.Thread.Sleep(200);Application.DoEvents();
      Assert(end.Visible && !form.cap.Visible && !form.count.Visible,"timed controls visible");
      using(var b=new System.Drawing.Bitmap(form.Width,form.Height)){
        form.DrawToBitmap(b,form.ClientRectangle);b.Save("schedule-timed.png",System.Drawing.Imaging.ImageFormat.Png);
      }
      chats.SelectedIndex=chats.Items.Count-1;Application.DoEvents();
      Assert(chats.TopIndex>0,"list scrolls selected session into view");
      form.recover.Checked=true;chats.SetItemChecked(0,true);System.Threading.Thread.Sleep(200);Application.DoEvents();
      Assert(form.recover.Visible&&!end.Visible&&!form.cap.Visible&&!form.count.Visible&&form.start.Text=="开始监测","recovery mode layout");
      using(var b=new System.Drawing.Bitmap(form.Width,form.Height)){
        form.DrawToBitmap(b,form.ClientRectangle);b.Save("schedule-recovery.png",System.Drawing.Imaging.ImageFormat.Png);
      }
    }
  }
  var t=DateTimeOffset.UtcNow;
  var custom=new Ticket{Floor=20};
  custom.Ready(t,0,80,t.AddMinutes(2),t.AddDays(1));
  Assert(!custom.Ready(t.AddMinutes(3),99,20,t.AddHours(4),t.AddDays(1)),"custom 20 boundary");
  Assert(custom.Ready(t.AddMinutes(3),99,21,t.AddHours(4),t.AddDays(1)),"above 20");
  if(Environment.GetEnvironmentVariable("RELAY_TEST_SCREENS")=="1"){
    using(var settings=new Sheet(null)){
      settings.Show();Application.DoEvents();
      using(var b=new System.Drawing.Bitmap(settings.Width,settings.Height)){
        settings.DrawToBitmap(b,settings.ClientRectangle);b.Save("settings-preview.png",System.Drawing.Imaging.ImageFormat.Png);
      }
    }
  }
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
    Assert(!stopWatch.Available && !stopWatch.Enabled && armed==null,"menu defaults off");
    Assert(versionLabel.Text=="版本 v1.0.3","version shown in menu");
    UpdateQuotaMenu(new System.Collections.Generic.Dictionary<int,Limit>{
      {300,new Limit{Remaining=30,Resets=DateTimeOffset.Now.AddHours(2)}},
      {10080,new Limit{Remaining=70,Resets=DateTimeOffset.Now.AddDays(3)}}});
    Assert(quotaLine.Text.StartsWith("5 小时 ")&&quotaLine.Text.Contains("重置")&&weekLine.Text.StartsWith("每周 ")&&weekLine.Text.Contains("重置"),"quota reset times appear in menu");
    Assert(!menu.Items.Cast<ToolStripItem>().Any(item=>item.Text=="仅耗尽后恢复一次"),"no separate recovery menu");
    if(Environment.GetEnvironmentVariable("RELAY_TEST_SCREENS")=="1"){
      stateLabel.Text="自动续作 · 未开启";
      menu.Items.Insert(0,new ToolStripMenuItem("刷新额度"));
      menu.Items.Add("退出");
      menu.Show(new System.Drawing.Point(100,120));choose.Select();Application.DoEvents();
      using(var b=new System.Drawing.Bitmap(menu.Width,menu.Height)){
        menu.DrawToBitmap(b,menu.ClientRectangle);b.Save("menu-check.png",System.Drawing.Imaging.ImageFormat.Png);
      }
      menu.Close();
    }
    var recovering=new Watch{Turn="running",Label="示例"};
    Assert(!ArmRecovery(new Watch(),20),"reject idle recovery");
    Assert(ArmRecovery(recovering,20)&&recovering.ShortFloor==20&&!choose.Enabled&&stopWatch.Available,"arm recovery with local floor");
    Assert(!ArmRecovery(new Watch{Turn="other"},30),"exclusive recovery");
    stopWatch.PerformClick();
    Assert(armed==null&&!stopWatch.Available&&choose.Enabled,"cancel recovery hides stop");
    var stub=new System.Collections.Generic.List<Watch>{new Watch{Project="Direct",Label="直接停止"}};
    StartSchedule(stub,DateTimeOffset.UtcNow.AddHours(2),30,false,1);
    Assert(!ArmRecovery(new Watch{Turn="other"},30)&&stopWatch.Available,"running schedules exclude recovery");
    Assert(stopWatch.Enabled&&stopWatch.Text=="当前续作项目（1）"&&stopWatch.DropDownItems.Count==3,"single project listed in submenu");
    Assert(stateLabel.Text=="续作中 · 1 个项目 · 1 个会话"&&stopWatch.DropDownItems[0].Text.Contains("Direct"),"submenu shows project status");
    if(Environment.GetEnvironmentVariable("RELAY_TEST_SCREENS")=="1"){
      menu.Show(new System.Drawing.Point(100,120));stopWatch.Select();stopWatch.ShowDropDown();Application.DoEvents();
      foreach(ToolStrip strip in new ToolStrip[]{menu,stopWatch.DropDown}){
        using(var b=new System.Drawing.Bitmap(strip.Width,strip.Height)){
          strip.DrawToBitmap(b,strip.ClientRectangle);
          b.Save(strip==menu?"active-menu.png":"active-submenu.png",System.Drawing.Imaging.ImageFormat.Png);
        }
      }
      menu.Close();
    }
    stopWatch.DropDownItems[0].PerformClick();
    for(int wait=0;wait<20&&schedules.Count>0;wait++){Application.DoEvents();System.Threading.Thread.Sleep(15);}
    Assert(schedules.Count==0&&stub[0].Cancelled,"project item stops its schedule");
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
