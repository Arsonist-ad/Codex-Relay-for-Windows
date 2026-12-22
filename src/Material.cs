using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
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
        Ink=Color.FromArgb(241,236,246), Sub=Color.FromArgb(217,211,230), PanelColor=Color.FromArgb(52,48,62),
        LilacSoft=Color.FromArgb(78,63,111), OnLilac=Color.FromArgb(48,29,89),
        HoverColor=Color.FromArgb(72,61,96), TrackColor=Color.FromArgb(78,70,95),
        Muted=Color.FromArgb(179,172,195), CheckOutline=Color.FromArgb(126,117,149),
        ErrorColor=Color.FromArgb(255,180,171);
    static GraphicsPath Round(RectangleF r,float radius){
        var path=new GraphicsPath();float d=2*radius;
        path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);path.CloseFigure();return path;
    }
    static Color ReserveColor(int value){return value<=5?Color.FromArgb(255,184,125):Lilac;}
    static void Pill(Graphics g,Color color,float x,float y,float w,float h,float r){
        using(var path=Round(new RectangleF(x,y,w,h),r))
        using(var brush=new SolidBrush(color))g.FillPath(brush,path);
    }
    static void Ring(Graphics g,Color color,float x,float y,float w,float h,float r,float width){
        using(var path=Round(new RectangleF(x,y,w,h),r))
        using(var pen=new Pen(color,width)){pen.Alignment=PenAlignment.Inset;g.DrawPath(pen,path);}
    }
    static Font UiFont(float size,float scale,FontStyle style=FontStyle.Regular){
        return new Font("Microsoft YaHei UI",(float)Math.Round(size*scale,MidpointRounding.AwayFromZero),style,GraphicsUnit.Pixel);
    }
    // Shapes use logical units. GDI text needs a font and a rectangle in device pixels.
    static void LabelAt(Graphics g,string text,float size,Color color,float x,float top,float w,float h,bool bold=false,bool right=false){
        float scale;
        using(var matrix=g.Transform)scale=matrix.Elements[0];
        var bounds=Rectangle.FromLTRB((int)Math.Round(x*scale),(int)Math.Round(top*scale),
            (int)Math.Round((x+w)*scale),(int)Math.Round((top+h)*scale));
        var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|
            TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
        if(right)flags|=TextFormatFlags.Right;
        var state=g.Save();
        try{
            g.ResetTransform();
            using(var font=UiFont(Math.Max(13,size),scale,bold?FontStyle.Bold:FontStyle.Regular))
                TextRenderer.DrawText(g,text,font,bounds,color,flags);
        }finally{g.Restore(state);}
    }
    interface IScaleControl { void SetScale(float scale); }
    abstract class DpiForm:Form {
        protected float s;
        Size original;
        float initial;
        readonly Dictionary<Control,Rectangle> layout=new Dictionary<Control,Rectangle>();
        Font owned;
        protected void CaptureLayout(){
            initial=s;original=ClientSize;
            foreach(Control c in Controls)layout[c]=c.Bounds;
            Font=owned=UiFont(14,s);
        }
        public void ApplyScale(float scale){
            if(initial==0||scale==s)return;
            SuspendLayout();
            try{
                s=scale;
                float ratio=s/initial;
                Func<int,int> px=v=>(int)Math.Round(v*ratio);
                ClientSize=new Size(px(original.Width),px(original.Height));
                using(var path=Round(ClientRectangle,28*s))Region=new Region(path);
                var old=owned;Font=owned=UiFont(14,s);old.Dispose();
                foreach(var pair in layout){
                    var control=pair.Key;var b=pair.Value;
                    var scalable=control as IScaleControl;
                    if(scalable!=null)scalable.SetScale(s);
                    control.SetBounds(px(b.X),px(b.Y),px(b.Width),px(b.Height));
                }
            }finally{ResumeLayout();Invalidate(true);}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x02E0&&initial!=0){
                var at=new Point(Marshal.ReadInt32(m.LParam),Marshal.ReadInt32(m.LParam,4));
                ApplyScale(LayoutScale(m.WParam.ToInt32()&65535));
                Location=at;
                return;
            }
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing){
            base.Dispose(disposing);
            if(disposing&&owned!=null){owned.Dispose();owned=null;}
        }
    }
    sealed class MenuSkin:ToolStripProfessionalRenderer {
        public MenuSkin(){RoundedEdges=false;}
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Surface);}
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            if(e.Item.Selected&&e.Item.Enabled){
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                var item=e.Item;
                int edge=Math.Max(5,item.Height/6);
                int width=Math.Min(item.Width,e.ToolStrip.ClientSize.Width-item.Bounds.Left);
                if(width>2*edge)Pill(e.Graphics,HoverColor,edge,2,width-2*edge,item.Height-4,Math.Min(12,(item.Height-4)/2f));
            }
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            var item=e.Item;
            bool info=item==quotaLine||item==weekLine||item==stateLabel;
            Color color=item.Enabled?(item==setting?Lilac:Ink):info?Sub:Muted;
            int left=Math.Max(14,item.Height*2/5);
            int right=item is ToolStripDropDownItem&&((ToolStripDropDownItem)item).HasDropDownItems?item.Height:left;
            int width=Math.Min(item.Width,e.ToolStrip.ClientSize.Width-item.Bounds.Left);
            var text=new Rectangle(left,0,Math.Max(0,width-left-right),item.Height);
            var flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix;
            if(item==versionLabel){
                using(var small=UiFont(13,e.TextFont.Size/14f))
                    TextRenderer.DrawText(e.Graphics,e.Text,small,text,Muted,flags);
                return;
            }
            if(item==quotaLine||item==weekLine){
                int pos=e.Text.IndexOf('%');
                if(pos>0){
                    string main=e.Text.Substring(0,pos+1);
                    using(var strong=new Font(e.TextFont,FontStyle.Bold)){
                        TextRenderer.DrawText(e.Graphics,main,strong,text,Ink,flags);
                        int offset=TextRenderer.MeasureText(e.Graphics,main,strong,Size.Empty,flags).Width;
                        text.X+=offset;text.Width=Math.Max(0,text.Width-offset);
                    }
                    TextRenderer.DrawText(e.Graphics,e.Text.Substring(pos+1),e.TextFont,text,Sub,flags);
                    return;
                }
            }
            TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,text,color,TextFormatFlags.SingleLine|
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){e.ArrowColor=Lilac;base.OnRenderArrow(e);}
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
            using(var p=new Pen(PanelColor))e.Graphics.DrawLine(p,12,3,e.Item.Width-12,3);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){}
    }
    static void StyleMenu(ToolStrip menu){
        menu.Renderer=new MenuSkin();menu.BackColor=Surface;menu.ForeColor=Ink;
        var menuFont=UiFont(14,MonitorScale(Screen.FromPoint(Cursor.Position).WorkingArea));menu.Font=menuFont;
        menu.Disposed+=delegate{menuFont.Dispose();};menu.Padding=new Padding(0,8,0,8);
        var drop=menu as ToolStripDropDownMenu;
        if(drop!=null){
            drop.ShowImageMargin=false;
            drop.Opening+=delegate{
                var owner=drop.OwnerItem==null?null:drop.OwnerItem.Owner;
                var screen=owner==null?Screen.FromPoint(Cursor.Position):Screen.FromRectangle(owner.Bounds);
                float scale=MonitorScale(screen.WorkingArea);
                if(menuFont.Size!=(float)Math.Round(14*scale,MidpointRounding.AwayFromZero)){
                    var old=menuFont;
                    menu.Font=menuFont=UiFont(14,scale);
                    old.Dispose();
                }
            };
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
            if(e.Item is ToolStripMenuItem)e.Item.Padding=new Padding(16,e.Item==versionLabel?3:8,16,e.Item==versionLabel?3:8);
        };
        menu.SizeChanged+=delegate{
            if(menu.Width<40||menu.Height<40)return;
            using(var p=Round(new RectangleF(0,0,menu.Width,menu.Height),16)){
                var old=menu.Region;menu.Region=new Region(p);if(old!=null)old.Dispose();
            }
        };
    }
    sealed class Chip:Button {
        bool over,down;
        public bool Primary;
        public Chip(string label,bool main){
            Primary=main;Text=label;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            Cursor=Cursors.Hand;BackColor=Surface;UseVisualStyleBackColor=false;DoubleBuffered=true;
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;down=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left)down=true;Invalidate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnEnabledChanged(EventArgs e){
            if(!Enabled){over=false;down=false;}Cursor=Enabled?Cursors.Hand:Cursors.Default;Invalidate();base.OnEnabledChanged(e);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Surface);g.SmoothingMode=SmoothingMode.AntiAlias;
            Color fill=!Enabled?PanelColor:Primary?(over?(down?Color.FromArgb(214,201,255):Color.FromArgb(227,217,255)):Lilac):
                (over?(down?Color.FromArgb(64,55,83):HoverColor):PanelColor);
            Color ink=!Enabled?Muted:(Primary?OnLilac:Ink);
            Pill(g,fill,0,0,Width,Height,Height/2f);
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            if(Focused&&ShowFocusCues)using(var path=Round(new RectangleF(4,4,Width-8,Height-8),Height/2f-4))
                using(var pen=new Pen(Primary?Surface:Lilac,2))g.DrawPath(pen,path);
        }
    }
    sealed class Sheet:DpiForm {
        public int Count {get;set;} public int Value {get;set;}
        readonly Watch task;
        readonly int y;
        bool sliding; Chip thirty,zero,plus,minus;
        int Px(int n){return (int)Math.Round(n*s);}
        public Sheet(Watch watch){
            Count=1;task=watch; Value=floor; y=task==null?108:190;
            FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterScreen;BackColor=Surface;DoubleBuffered=true;
            Text=task==null?"5 小时额度保护":"确认自动续作";KeyPreview=true;
            s=MonitorScale(Screen.FromPoint(Cursor.Position).WorkingArea);
            ClientSize=new Size(Px(460),Px(y+334));
            using(var path=Round(new RectangleF(0,0,Width,Height),28*s))Region=new Region(path);
            var cancel=new Chip("取消",false){DialogResult=DialogResult.Cancel};
            var ok=new Chip(task==null?"保存设置":task.Loop?"开始续作":"确认恢复",true){DialogResult=DialogResult.OK};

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
            CaptureLayout();
            Change(Value);
            AccessibleDescription="左右方向键调整5 小时额度保留百分比，Esc 取消";
        }
        Chip AddChip(string label,int x,int row,int w){
            var chip=new Chip(label,false);chip.SetBounds(Px(x),Px(y+row),Px(w),Px(38));Controls.Add(chip);return chip;
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(s,s);g.SmoothingMode=SmoothingMode.AntiAlias;
            Pill(g,Color.FromArgb(78,63,111),28,26,48,48,24);
            using(var p=new Pen(Lilac,2.6f)){
                p.StartCap=p.EndCap=LineCap.Round;g.DrawArc(p,41,39,22,22,-65,285);
                g.DrawLines(p,new[]{new Point(38,43),new Point(44,43),new Point(44,37)});
                g.DrawLines(p,new[]{new Point(52,44),new Point(52,51),new Point(56,54)});
            }
            LabelAt(g,task==null?"5 小时额度保护":task.Loop?"连续发送续作指令":"额度恢复后继续",21,Ink,88,22,345,33,true);
            LabelAt(g,task==null?"保存为下次默认值，也应用到当前监测":!task.Loop?"仅在额度耗尽并重置后恢复一次":task.Turn==null?"确认后立即检查额度并发送第一条":"等本轮结束后发送第一条",13,Sub,88,54,355,24);
            if(task!=null){
                Pill(g,PanelColor,28,97,404,76,18);
                string title=task.Label.Replace("&&","&");int cut=title.LastIndexOf(" · ");
                LabelAt(g,cut>0?title.Substring(0,cut):title,16,Ink,44,106,370,28,true);
                LabelAt(g,task.ThreadId,13,Sub,44,133,373,24);
            }
            LabelAt(g,"5 小时保留额度",16,Ink,28,y,240,32,true);
            LabelAt(g,Value+"%",24,ReserveColor(Value),298,y-4,134,38,true,true);
            float thumb=40+3.8f*Value;
            Pill(g,Color.FromArgb(78,70,95),40,y+51,380,12,6);
            if(Value>0)Pill(g,ReserveColor(Value),40,y+51,Math.Max(12,thumb-40),12,6);
            Pill(g,Surface,thumb-8,y+36,16,42,8);
            Pill(g,ReserveColor(Value),thumb-3,y+38,6,38,3);
            if(task!=null&&task.Loop){
                LabelAt(g,"最多发送次数",16,Ink,28,y+144,240,32,true);
                LabelAt(g,Count.ToString(),18,Lilac,321,y+144,50,30,true,true);
            }else LabelAt(g,"不额外保留周额度",14,Sub,28,y+143,400,30);
            LabelAt(g,"剩余 ≤ "+Value+"% 时不再发送，不中断当前轮。",13,Sub,28,y+193,410,23);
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
    sealed class ScheduleForm:DpiForm {
        readonly List<Watch> all;
        readonly List<Watch> rows=new List<Watch>();
        public readonly ProjectPicker project;
        public readonly SessionList chats;
        public readonly TimeField end;
        public readonly ChoiceChip timed,limited,recover;
        public readonly CheckChip cap;
        public readonly Stepper count;
        public readonly ValueSlider reserve;
        public readonly LinkButton oneHour,morning,threeDays;
        public readonly Chip start,cancel;
        public readonly CloseChip close;
        public readonly Label emptyLabel;
        ProjectPopup projectMenu;
        string hintText=""; bool hintError;
        readonly int listTop=190,stopTop,tilesTop,optTop,reserveTop,footerTop;
        Point drag; bool dragging;
        public bool Timed{get{return timed.Checked;}}
        public bool Recovering{get{return recover.Checked;}}
        public int CountLimit{get{return Timed||Recovering||!cap.Checked?0:count.Value;}}
        public List<Watch> Selected{get{return chats.CheckedIndices.Cast<int>().Select(i=>rows[i]).ToList();}}
        public DateTimeOffset Until{get{return new DateTimeOffset(end.Value);}}
        public int Reserve{get{return reserve.Value;}}
        public ProjectPopup ProjectMenu{get{return projectMenu;}}
        public ScheduleForm(List<Watch> list,Rectangle area){
            all=list;Text="按项目选择对话";BackColor=Surface;ForeColor=Ink;
            FormBorderStyle=FormBorderStyle.None;MaximizeBox=MinimizeBox=false;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;KeyPreview=true;DoubleBuffered=true;
            s=MonitorScale(area);
            Func<int,int> px=n=>(int)Math.Round(n*s);
            int avail=(int)Math.Floor((area.Height-24)/s),listH=156;
            if(avail<696){int fit=(avail-540)/52;if(fit<1)fit=1;if(fit>3)fit=3;listH=52*fit;}
            int height=540+listH;
            ClientSize=new Size(px(600),px(height));
            using(var path=Round(new RectangleF(0,0,Width,Height),28*s))Region=new Region(path);
            stopTop=listTop+listH+18;tilesTop=stopTop+26;optTop=stopTop+80;reserveTop=optTop+86;footerTop=height-68;
            project=new ProjectPicker(s);chats=new SessionList(s);chats.Rows=rows;
            end=new TimeField(DateTime.Today.AddHours(7).AddDays(DateTime.Now.Hour<7?0:1),s);
            timed=new ChoiceChip("定时",s,-1);
            limited=new ChoiceChip("限额 / 限次",s){Checked=true};
            recover=new ChoiceChip("耗尽恢复",s,1){Enabled=schedules.Count==0};
            cap=new CheckChip("每会话上限（次）",s){Checked=true};
            count=new Stepper(1,99,1,s);
            reserve=new ValueSlider(0,100,floor,s){AccessibleName="本次保留 5 小时额度"};
            oneHour=new LinkButton("1 小时后",s);morning=new LinkButton("明早 07:00",s);threeDays=new LinkButton("3 天后",s);
            start=new Chip("开始续作",true);cancel=new Chip("取消",false){DialogResult=DialogResult.Cancel};
            close=new CloseChip(s);
            emptyLabel=new Label{Text="这个项目没有可用会话",ForeColor=Sub,BackColor=PanelColor,TextAlign=ContentAlignment.MiddleCenter,AutoSize=false,TabStop=false};
            Action<Control,int,int,int,int> put=(c,x,top,w,h)=>{c.SetBounds(px(x),px(top),px(w),px(h));Controls.Add(c);};
            put(close,536,24,36,36);
            put(project,28,92,544,54);
            put(chats,28,listTop,544,listH);
            put(emptyLabel,28,listTop,544,listH);
            put(timed,28,tilesTop,180,46);put(limited,210,tilesTop,180,46);put(recover,392,tilesTop,180,46);
            put(end,28,optTop,544,52);
            put(cap,32,optTop+6,250,40);
            put(count,432,optTop+4,140,44);
            int linkRight=px(572);
            foreach(var link in new[]{threeDays,morning,oneHour}){
                link.SetBounds(linkRight-link.PreferredWidth,px(optTop+53),link.PreferredWidth,px(26));
                linkRight=link.Left-Math.Max(1,px(4));Controls.Add(link);
            }
            put(reserve,28,reserveTop+30,544,42);
            put(cancel,336,footerTop,96,44);put(start,444,footerTop,128,44);
            chats.ItemHeight=Math.Max(1,px(52));
            project.TabIndex=0;chats.TabIndex=1;timed.TabIndex=2;limited.TabIndex=3;recover.TabIndex=4;end.TabIndex=5;cap.TabIndex=6;count.TabIndex=7;
            oneHour.TabIndex=8;morning.TabIndex=9;threeDays.TabIndex=10;reserve.TabIndex=11;cancel.TabIndex=12;start.TabIndex=13;close.TabStop=false;emptyLabel.TabStop=false;
            CancelButton=cancel;ActiveControl=project;
            timed.CheckedChanged+=delegate{UpdateMode();};
            limited.CheckedChanged+=delegate{UpdateMode();};
            recover.CheckedChanged+=delegate{UpdateMode();};
            cap.CheckedChanged+=delegate{UpdateMode();};
            project.SelectedIndexChanged+=delegate{LoadSessions();};
            chats.CheckedChanged+=delegate{
                int selectedCount=chats.CheckedCount;
                start.Enabled=selectedCount>0;
                SetHint(DefaultHint());
            };
            reserve.ValueChanged+=delegate{Invalidate();};
            end.ValueChanged+=delegate{if(hintError)SetHint(DefaultHint());};
            oneHour.Click+=delegate{end.SetValue(DateTime.Now.AddHours(1));};
            morning.Click+=delegate{end.SetValue(DateTime.Today.AddDays(1).AddHours(7));};
            threeDays.Click+=delegate{end.SetValue(DateTime.Now.AddDays(3));};
            project.Click+=delegate{ShowProjectMenu();};
            end.DropDownRequested+=delegate{ShowDeadlineMenu();};
            close.Click+=delegate{DialogResult=DialogResult.Cancel;};
            start.Click+=delegate{
                if(Selected.Count==0)return;
                if(Recovering&&(!recover.Enabled||Selected.Count!=1||Selected[0].Turn==null))return;
                if(Timed){
                    if(!end.Valid){SetHint("时间格式应为 yyyy-MM-dd HH:mm",true);end.FocusInput();return;}
                    if(Until<=DateTimeOffset.Now){SetHint("请选择未来的截止时间",true);return;}
                }
                DialogResult=DialogResult.OK;
            };
            UpdateMode();
            foreach(var path in all.Select(a=>a.Project).Distinct(StringComparer.OrdinalIgnoreCase))project.Items.Add(path);
            if(project.Items.Count>0)project.SelectedIndex=0;else LoadSessions();
            CaptureLayout();
            Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        }
        protected override void OnShown(EventArgs e){base.OnShown(e);project.Focus();}
        string DefaultHint(){
            if(project.SelectedItem==null)return "没有可用的本地会话";
            if(rows.Count==0)return Recovering?"请选择有运行中会话的项目":"这个项目没有可用会话";
            int n=chats.CheckedCount;
            if(Recovering&&n==0)return "请选择一个运行中的会话";
            return n==0?"请勾选要续作的会话":"已选 "+n+" 个会话";
        }
        void SetHint(string text,bool error){
            if(hintText==text&&hintError==error)return;
            hintText=text;hintError=error;Invalidate();
        }
        void SetHint(string text){SetHint(text,false);}
        void LoadSessions(){
            rows.Clear();
            string selected=project.SelectedItem;
            List<string> labels=new List<string>();
            if(selected!=null)foreach(var a in all.Where(x=>String.Equals(x.Project,selected,StringComparison.OrdinalIgnoreCase)).OrderByDescending(x=>x.Turn!=null)){
                if(Recovering&&a.Turn==null)continue;
                rows.Add(a);labels.Add((a.Turn==null?"空闲   ":"运行   ")+a.Label.Replace("&&","&"));
            }
            chats.SetItems(labels);
            chats.RefreshScroll();
            emptyLabel.Text=selected==null?"没有可用的本地会话":Recovering?"这个项目没有正在运行的会话":"这个项目没有可用会话";
            emptyLabel.Visible=rows.Count==0;if(emptyLabel.Visible)emptyLabel.BringToFront();
            start.Enabled=false;hintError=false;SetHint(DefaultHint());Invalidate();
        }
        void UpdateMode(){
            bool isTimed=timed.Checked;
            end.Visible=isTimed;oneHour.Visible=isTimed;morning.Visible=isTimed;threeDays.Visible=isTimed;
            cap.Visible=limited.Checked;count.Visible=limited.Checked&&cap.Checked;
            start.Text=Recovering?"开始监测":"开始续作";
            if(chats.SingleCheck!=Recovering){
                var previous=Selected;
                chats.SingleCheck=Recovering;
                LoadSessions();
                if(Recovering&&previous.Count==1&&previous[0].Turn!=null)
                    chats.SetItemChecked(rows.IndexOf(previous[0]),true);
            }
            hintError=false;SetHint(DefaultHint());Invalidate();
        }
        public void ShowProjectMenu(){
            if(projectMenu!=null||project.Items.Count==0)return;
            ShowPicker(project,new ProjectPopup(project.Items,project.SelectedIndex,project.Width,s),
                index=>project.SelectedIndex=index);
        }
        public void ShowDeadlineMenu(){
            if(!Timed||projectMenu!=null)return;
            DateTime now=DateTime.Now;
            now=now.Date.AddHours(now.Hour).AddMinutes(now.Minute);
            var labels=new[]{"30 分钟后","1 小时后","2 小时后","4 小时后","8 小时后","明早 07:00","3 天后"};
            var values=new[]{now.AddMinutes(30),now.AddHours(1),now.AddHours(2),now.AddHours(4),
                now.AddHours(8),now.Date.AddDays(1).AddHours(7),now.AddDays(3)};
            var popup=new ProjectPopup(labels,end.Valid?Array.IndexOf(values,end.Value):-1,end.Width,s){
                Text="选择截止时间",Details=values.Select(v=>DisplayTime(new DateTimeOffset(v))).ToList()
            };
            ShowPicker(end,popup,index=>end.SetValue(values[index]));
        }
        void ShowPicker(Control anchor,ProjectPopup popup,Action<int> select){
            projectMenu=popup;
            Rectangle area=Screen.FromControl(this).WorkingArea;
            Point at=anchor.PointToScreen(new Point(0,anchor.Height+4));
            int x=Math.Max(area.Left,Math.Min(at.X,area.Right-popup.Width));
            int y=at.Y;
            if(y+popup.Height>area.Bottom)y=anchor.PointToScreen(Point.Empty).Y-popup.Height-4;
            y=Math.Max(area.Top,Math.Min(y,area.Bottom-popup.Height));
            popup.Location=new Point(x,y);
            popup.FormClosed+=delegate{
                if(projectMenu==popup)projectMenu=null;
                int chosen=popup.ChosenIndex;
                if(chosen>=0)select(chosen);
                try{popup.Dispose();}catch(Exception){}
                if(!IsDisposed)try{Activate();if(anchor==end)end.FocusInput();else project.Focus();}catch(Exception){}
            };
            popup.Show(this);
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            if(projectMenu!=null){ProjectPopup popup=projectMenu;projectMenu=null;try{popup.Close();}catch(Exception){}}
            base.OnFormClosing(e);
        }
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left){drag=e.Location;dragging=true;Capture=true;}
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(dragging&&e.Button==MouseButtons.Left)Location=new Point(Left+e.X-drag.X,Top+e.Y-drag.Y);
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;base.OnMouseUp(e);}
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(s,s);g.SmoothingMode=SmoothingMode.AntiAlias;
            Pill(g,LilacSoft,28,24,48,48,24);
            using(var p=new Pen(Lilac,2.6f)){
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                g.DrawArc(p,41,37,22,22,-65,285);
                g.DrawLines(p,new[]{new Point(38,41),new Point(44,41),new Point(44,35)});
                g.DrawLines(p,new[]{new Point(52,42),new Point(52,49),new Point(56,52)});
            }
            LabelAt(g,"按项目选择对话",21,Ink,88,20,430,33,true);
            LabelAt(g,Recovering?"先选项目，再选择要监测的会话":"选一个项目，再勾选要续作的会话",13,Sub,88,51,430,24);
            LabelAt(g,"会话",16,Ink,28,listTop-29,120,24,true);
            LabelAt(g,Recovering?"仅可选一个运行中的会话":"空闲时直接发送 · 运行中等本轮结束",12,Sub,250,listTop-29,322,24,false,true);
            LabelAt(g,"续作模式",16,Ink,28,stopTop,160,24,true);
            if(!recover.Enabled)LabelAt(g,"停止其他续作后可用耗尽恢复",12,Sub,200,stopTop,372,24,false,true);
            if(Timed)LabelAt(g,"到点停止发送，当前轮继续。",12.5f,Sub,28,optTop+56,300,20);
            else if(Recovering){
                Pill(g,PanelColor,28,optTop,544,72,16);
                LabelAt(g,"仅在任务因额度耗尽而中断时生效",15,Ink,44,optTop+9,510,25,true);
                LabelAt(g,"额度重置后续作一次。正常结束或手动取消时不发送。",13,Sub,44,optTop+36,510,25);
            }
            else LabelAt(g,"取消勾选则不限次数，只按额度停止。",12.5f,Sub,28,optTop+56,544,20);
            LabelAt(g,"本次保留 5 小时额度",16,Ink,28,reserveTop,300,28,true);
            LabelAt(g,reserve.Value+"%",24,ReserveColor(reserve.Value),352,reserveTop-4,220,38,true,true);
            LabelAt(g,Recovering?"恢复时剩余额度须高于 "+reserve.Value+"%。":Timed?"达到保留值后等额度重置，截止前可自动继续。":"剩余 ≤ "+reserve.Value+"% 停止发起下一轮，已开始的不受影响。",12.5f,Sub,28,reserveTop+74,544,20);
            LabelAt(g,hintText,12.5f,hintError?ErrorColor:chats.CheckedCount>0?Lilac:Sub,28,footerTop,296,44);
        }
    }
    static void ShowSchedule(List<Watch> all,Rectangle area){
        using(var dialog=new ScheduleForm(all,area)){
            if(dialog.ShowDialog()!=DialogResult.OK)return;
            if(dialog.Recovering){
                if(!ArmRecovery(dialog.Selected.Single(),dialog.Reserve))stateLabel.Text="会话状态已变，未开启监测";
                return;
            }
            StartSchedule(dialog.Selected,dialog.Timed?dialog.Until:DateTimeOffset.Now.AddDays(8),dialog.Reserve,dialog.Timed,dialog.CountLimit);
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
