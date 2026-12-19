using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

internal static partial class QuotaTray {
    static readonly string Preference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexQuotaTray","five-hour-floor.txt");
    static int ReadFloor(){
        try{
            if(!File.Exists(Preference))return 30;
            int value;
            if(int.TryParse(File.ReadAllText(Preference),out value)&&value>=0&&value<=100)return value;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return 100;
    }
    static int floor=ReadFloor();
    static readonly ToolStripMenuItem setting=new ToolStripMenuItem();
    static readonly Color Lilac=Color.FromArgb(206,189,255),Surface=Color.FromArgb(32,30,38),
        Ink=Color.FromArgb(241,236,246), Sub=Color.FromArgb(202,196,212), PanelColor=Color.FromArgb(52,48,62);
    static GraphicsPath Round(RectangleF r,float radius){
        var path=new GraphicsPath();float d=2*radius;
        path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);path.CloseFigure();return path;
    }
    static void Pill(Graphics g,Color color,float x,float y,float w,float h,float r){
        using(var path=Round(new RectangleF(x,y,w,h),r))
        using(var brush=new SolidBrush(color))g.FillPath(brush,path);
    }
    sealed class MenuSkin:ToolStripProfessionalRenderer {
        public MenuSkin(){RoundedEdges=false;}
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Surface);}
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            if(e.Item.Selected&&e.Item.Enabled){
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                Pill(e.Graphics,Color.FromArgb(72,61,96),4,1,e.Item.Width-8,e.Item.Height-2,12);
            }
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            e.TextColor=e.Item==setting?Lilac:e.Item.Enabled?Ink:Sub;
            TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,e.TextRectangle,e.TextColor,e.TextFormat);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){e.ArrowColor=Lilac;base.OnRenderArrow(e);}
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            using(var p=new Pen(PanelColor))e.Graphics.DrawLine(p,12,3,e.Item.Width-12,3);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){}
    }
    static void StyleMenu(ToolStrip menu){
        menu.Renderer=new MenuSkin();menu.BackColor=Surface;menu.ForeColor=Ink;
        menu.Font=new Font("Microsoft YaHei UI",10);menu.Padding=new Padding(5,7,5,7);
        var drop=menu as ToolStripDropDownMenu;
        if(drop!=null){
            drop.ShowImageMargin=false;
            drop.Opened+=delegate{
                var owner=drop.OwnerItem==null?null:drop.OwnerItem.Owner;
                var area=Screen.FromRectangle((owner??drop).Bounds).WorkingArea;
                // WinForms considers the adjacent monitor usable for cascading menus.
                if(owner!=null && !area.Contains(drop.Bounds)){
                    int x=owner.Left-area.Left>=area.Right-owner.Right?owner.Left-drop.Width:owner.Right;
                    drop.Location=new Point(Math.Max(area.Left,Math.Min(x,area.Right-drop.Width)),
                        Math.Max(area.Top,Math.Min(drop.Top,area.Bottom-drop.Height)));
                }
                var direction=drop.Left-area.Left>=area.Right-drop.Right
                    ?ToolStripDropDownDirection.Left:ToolStripDropDownDirection.Right;
                foreach(ToolStripItem item in drop.Items){
                    var child=item as ToolStripMenuItem;
                    if(child!=null && child.HasDropDownItems)child.DropDownDirection=direction;
                }
            };
        }
        menu.ItemAdded+=delegate(object sender,ToolStripItemEventArgs e){
            if(e.Item is ToolStripMenuItem)e.Item.Padding=new Padding(10,8,12,8);
        };
        menu.SizeChanged+=delegate{
            if(menu.Width<40||menu.Height<40)return;
            using(var p=Round(new RectangleF(0,0,menu.Width,menu.Height),16)){
                var old=menu.Region;menu.Region=new Region(p);if(old!=null)old.Dispose();
            }
        };
    }
    sealed class Chip:Button {
        bool over;
        public bool Primary;
        public Chip(string label,bool main){
            Primary=main;Text=label;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            Cursor=Cursors.Hand;BackColor=Surface;UseVisualStyleBackColor=false;DoubleBuffered=true;
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Surface);g.SmoothingMode=SmoothingMode.AntiAlias;
            Pill(g,Primary?(over?Color.FromArgb(227,217,255):Lilac):(over?Color.FromArgb(72,64,88):PanelColor),0,0,Width,Height,Height/2f);
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,Primary?Color.FromArgb(48,29,89):Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            if(Focused&&ShowFocusCues)using(var path=Round(new RectangleF(4,4,Width-8,Height-8),Height/2f-4))
                using(var pen=new Pen(Primary?Surface:Lilac,2))g.DrawPath(pen,path);
        }
    }
    sealed class Sheet:Form {
        public int Count {get;set;} public int Value {get;set;}
        readonly Watch task;
        readonly float s;
        readonly int y;
        bool sliding; Chip thirty,zero,plus,minus;
        int Px(int n){return (int)Math.Round(n*s);}
        public Sheet(Watch watch){
            Count=1;task=watch; Value=floor; y=task==null?108:190;
            FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterScreen;BackColor=Surface;DoubleBuffered=true;
            Text=task==null?"5 小时额度保护":"确认自动续作";KeyPreview=true;
            using(var g=CreateGraphics())s=g.DpiX/96f;
            ClientSize=new Size(Px(460),Px(y+334));
            using(var path=Round(new RectangleF(0,0,Width,Height),28*s))Region=new Region(path);
            var cancel=new Chip("取消",false){DialogResult=DialogResult.Cancel};
            var ok=new Chip(task==null?"保存设置":task.Loop?"开始续作":"确认恢复",true){DialogResult=DialogResult.OK};
            Font=new Font("Microsoft YaHei UI",10.5f);
            cancel.SetBounds(Px(196),Px(y+266),Px(96),Px(44));
            ok.SetBounds(Px(304),Px(y+266),Px(128),Px(44));
            Controls.Add(cancel);Controls.Add(ok); cancel.CreateControl();ok.CreateControl();CancelButton=cancel;ActiveControl=cancel;
            thirty=AddChip("留 30%",28,86,98);zero=AddChip("留 0%",136,86,88);
            thirty.Click+=delegate{Change(30);}; zero.Click+=delegate{Change(0);};
            if(task!=null&&task.Loop){
                minus=AddChip("−",282,141,42);plus=AddChip("+",390,141,42);
                minus.Click+=delegate{Count=Math.Max(1,Count-1);Invalidate();};
                plus.Click+=delegate{Count=Math.Min(99,Count+1);Invalidate();};
            }
            Change(Value);
            AccessibleDescription="左右方向键调整5 小时额度保留百分比，Esc 取消";
        }
        Chip AddChip(string label,int x,int row,int w){
            var chip=new Chip(label,false);chip.SetBounds(Px(x),Px(y+row),Px(w),Px(38));Controls.Add(chip);return chip;
        }
        void LabelAt(Graphics g,string text,float size,Color color,int x,int top,int w,int h,bool bold=false,bool right=false){
            using(var f=new Font("Microsoft YaHei UI",size, bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var brush=new SolidBrush(color))
            using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=right?StringAlignment.Far:StringAlignment.Near,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
                g.DrawString(text,f,brush,new RectangleF(x,top,w,h),fmt);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(s,s);g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Pill(g,Color.FromArgb(78,63,111),28,26,48,48,24);
            using(var p=new Pen(Lilac,2.6f)){
                p.StartCap=p.EndCap=LineCap.Round;g.DrawArc(p,41,39,22,22,-65,285);
                g.DrawLines(p,new[]{new Point(38,43),new Point(44,43),new Point(44,37)});
                g.DrawLines(p,new[]{new Point(52,44),new Point(52,51),new Point(56,54)});
            }
            LabelAt(g,task==null?"5 小时额度保护":task.Loop?"连续发送「继续」":"额度恢复后继续",21,Ink,88,22,345,33,true);
            LabelAt(g,task==null?"保存为下次默认值，也应用到当前监测":!task.Loop?"仅在额度耗尽并重置后恢复一次":task.Turn==null?"确认后立即检查额度并发送第一条":"等本轮结束后发送第一条",13,Sub,88,54,355,24);
            if(task!=null){
                Pill(g,PanelColor,28,97,404,76,18);
                string title=task.Label.Replace("&&","&");int cut=title.LastIndexOf(" · ");
                LabelAt(g,cut>0?title.Substring(0,cut):title,16,Ink,44,106,370,28,true);
                LabelAt(g,task.ThreadId,13,Sub,44,133,373,24);
            }
            LabelAt(g,"5 小时保留额度",16,Ink,28,y,240,32,true);
            LabelAt(g,Value+"%",24,Lilac,298,y-4,134,38,true,true);
            float thumb=40+3.8f*Value;
            Pill(g,Color.FromArgb(78,70,95),40,y+51,380,12,6);
            if(Value>0)Pill(g,Lilac,40,y+51,Math.Max(12,thumb-40),12,6);
            Pill(g,Surface,thumb-8,y+36,16,42,8);
            Pill(g,Lilac,thumb-3,y+38,6,38,3);
            if(task!=null&&task.Loop){
                LabelAt(g,"最多发送次数",16,Ink,28,y+144,240,32,true);
                LabelAt(g,Count.ToString(),18,Lilac,321,y+144,50,30,true,true);
            }else LabelAt(g,"不额外保留周额度",14,Sub,28,y+143,400,30);
            LabelAt(g,"剩余 ≤ "+Value+"% 就停止发起下一轮，已开始的任务不受影响。",13,Sub,28,y+193,410,23);
            LabelAt(g,task==null?"不会更改已授权的发送次数。":armed!=null?"确认后将替换原来的监测任务。":task.Loop?"首条计入次数。请保持对话打开，手动插话会停止续作。":"请保持原会话和托盘打开。",13,Sub,28,y+217,410,23);
        }
        void Change(int n){
            Value=Math.Min(100,Math.Max(0,n));AccessibleName=Text+" "+Value+"%";
            thirty.Primary=Value==30;zero.Primary=Value==0;Invalidate(true);
        }
        protected override bool ProcessCmdKey(ref Message m,Keys keys){
            if(keys==Keys.Left||keys==Keys.Right){Change(Value+(keys==Keys.Right?1:-1));return true;}
            return base.ProcessCmdKey(ref m,keys);
        }
        Point drag;
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button!=MouseButtons.Left)return;
            drag=e.Location;sliding=Math.Abs(e.Y/s-y-57)<=24;
            Capture=sliding||e.Y/s<90;if(sliding)OnMouseMove(e);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(!Capture||e.Button!=MouseButtons.Left)return;
            if(sliding)Change((int)Math.Round((e.X/s-40)/3.8));
            else Location=new Point(Left+e.X-drag.X,Top+e.Y-drag.Y);
        }
        protected override void OnMouseUp(MouseEventArgs e){Capture=false;sliding=false;}
    }
    sealed class ScheduleForm:Form {
        readonly ComboBox project=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
        readonly CheckedListBox chats=new CheckedListBox{CheckOnClick=true,HorizontalScrollbar=true,
            IntegralHeight=false,BackColor=PanelColor,ForeColor=Ink,BorderStyle=BorderStyle.None};
        readonly DateTimePicker end=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd HH:mm",ShowUpDown=true};
        readonly NumericUpDown reserve=new NumericUpDown{Minimum=0,Maximum=100,Value=floor};
        readonly RadioButton timed=new RadioButton{Text="① 持续到指定时间",ForeColor=Lilac};
        readonly RadioButton limited=new RadioButton{Text="② 达到额度或次数就停",ForeColor=Lilac,Checked=true};
        readonly CheckBox cap=new CheckBox{Text="每会话上限（次）",Checked=true};
        readonly NumericUpDown count=new NumericUpDown{Minimum=1,Maximum=99,Value=1};
        readonly Chip start=new Chip("开始续作",true);
        public bool Timed {get{return timed.Checked;}}
        public int CountLimit {get{return Timed||!cap.Checked?0:(int)count.Value;}}
        readonly Label hint=new Label{ForeColor=Lilac};
        readonly List<Watch> rows=new List<Watch>();
        public List<Watch> Selected {get{return chats.CheckedIndices.Cast<int>().Select(i=>rows[i]).ToList();}}
        public DateTimeOffset Until {get{return new DateTimeOffset(end.Value.Date.AddHours(end.Value.Hour).AddMinutes(end.Value.Minute));}}
        public int Reserve {get{return (int)reserve.Value;}}
        public ScheduleForm(List<Watch> all,Rectangle area){
            Text="按项目选择对话";BackColor=Surface;ForeColor=Ink;
            Font=new Font("Microsoft YaHei UI",10);FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;

            float scale;
            using(var g=CreateGraphics())scale=g.DpiX/96f;
            Func<int,int> px=n=>(int)Math.Round(n*scale);
            int height=Math.Min(628,(int)((area.Height-84)/scale));
            height=Math.Max(510,height);
            ClientSize=new Size(px(560),px(height));
            Action<Control,int,int,int,int> put=(c,x,top,w,h)=>{c.SetBounds(px(x),px(top),px(w),px(h));Controls.Add(c);};
            put(new Label{Text="选择一个项目",ForeColor=Lilac},22,14,490,24);
            put(project,22,40,516,32);
            put(new Label{Text="勾选会话 · 空闲时直接发，运行中等本轮结束"},22,79,516,26);
            put(chats,22,107,516,height-438);
            int y=height-320;
            put(timed,22,y,248,32);put(limited,288,y,250,32);
            put(end,22,y+40,244,32);
            end.Value=DateTime.Today.AddHours(7).AddDays(DateTime.Now.Hour<7?0:1);
            put(cap,288,y+38,192,32);put(count,480,y+40,58,32);
            put(new Label{Text="本次保留 5 小时额度（%）"},22,y+93,238,28);
            put(reserve,288,y+90,250,32);
            var description=new Label{ForeColor=Sub};
            put(description,22,y+133,516,76);
            put(hint,22,y+215,516,28);
            var cancel=new Chip("取消",false){DialogResult=DialogResult.Cancel};
            put(cancel,246,y+246,110,40);put(start,374,y+246,164,40);
            CancelButton=cancel;
            EventHandler update=delegate{
                end.Enabled=Timed;cap.Enabled=!Timed;count.Enabled=!Timed&&cap.Checked;
                description.Text=Timed
                    ?"每轮完成后发送「继续」，不限次数。达到保留额度或周额度耗尽时等重置，到点停止发送，不中断当前轮。时间按本机时区。"
                    :"每轮完成后发送「继续」。达到保留额度、周额度耗尽或次数用完即停止。取消勾选可不限次数，保留设为 0% 可用至耗尽。";
            };
            timed.CheckedChanged+=update;cap.CheckedChanged+=update;update(null,EventArgs.Empty);
            project.SelectedIndexChanged+=delegate{
                rows.Clear();chats.Items.Clear();
                foreach(var a in all.Where(a=>String.Equals(a.Project,project.SelectedItem as string,StringComparison.OrdinalIgnoreCase))){
                    rows.Add(a);chats.Items.Add((a.Turn==null?"空闲   ":"运行   ")+a.Label.Replace("&&","&"));
                }
                hint.Text="请勾选要续作的会话";start.Enabled=false;
            };
            chats.ItemCheck+=delegate(object sender,ItemCheckEventArgs e){
                int selectedCount=chats.CheckedItems.Count+(e.NewValue==CheckState.Checked?1:-1);
                start.Enabled=selectedCount>0;hint.Text="已选 "+selectedCount+" 个会话";
            };
            start.Click+=delegate{
                if(Timed && Until<=DateTimeOffset.Now){hint.Text="请选择未来的截止时间";return;}
                if(Selected.Count>0)DialogResult=DialogResult.OK;
            };
            start.Enabled=false;hint.Text="没有可用的本地会话";
            foreach(var path in all.Select(a=>a.Project).Distinct(StringComparer.OrdinalIgnoreCase))project.Items.Add(path);
            if(project.Items.Count>0)project.SelectedIndex=0;

            Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        }
    }
    static void ShowSchedule(List<Watch> all,Rectangle area){
        using(var dialog=new ScheduleForm(all,area)){
            if(dialog.ShowDialog()==DialogResult.OK)StartSchedule(dialog.Selected,dialog.Timed?dialog.Until:DateTimeOffset.Now.AddDays(8),dialog.Reserve,dialog.Timed,dialog.CountLimit);
        }
    }
    static void Caption(){setting.Text="5 小时额度保护    "+floor+"%";}
    static bool editing; static bool Configure(Watch a){editing=true;try{return Edit(a);}finally{editing=false;}} static bool Edit(Watch a){
        using(var sheet=new Sheet(a)){
            if(sheet.ShowDialog()!=DialogResult.OK)return false;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(Preference));
                File.WriteAllText(Preference,sheet.Value.ToString());
                floor=sheet.Value;Caption();
                if(armed!=null)armed.ShortFloor=floor;
                if(a!=null){a.ShortFloor=floor;a.Left=sheet.Count;}
                return true;
            }catch(Exception){stateLabel.Text="设置未保存，请检查文件权限";return false;}
        }
    }
}
