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
        Ink=Color.FromArgb(241,236,246), Sub=Color.FromArgb(202,196,212), PanelColor=Color.FromArgb(52,48,62),
        LilacSoft=Color.FromArgb(78,63,111), OnLilac=Color.FromArgb(48,29,89),
        HoverColor=Color.FromArgb(72,61,96), TrackColor=Color.FromArgb(78,70,95),
        Muted=Color.FromArgb(150,143,164), CheckOutline=Color.FromArgb(126,117,149),
        ErrorColor=Color.FromArgb(255,180,171);
    static GraphicsPath Round(RectangleF r,float radius){
        var path=new GraphicsPath();float d=2*radius;
        path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);path.CloseFigure();return path;
    }
    static void Pill(Graphics g,Color color,float x,float y,float w,float h,float r){
        using(var path=Round(new RectangleF(x,y,w,h),r))
        using(var brush=new SolidBrush(color))g.FillPath(brush,path);
    }
    static void Ring(Graphics g,Color color,float x,float y,float w,float h,float r,float width){
        using(var path=Round(new RectangleF(x,y,w,h),r))
        using(var pen=new Pen(color,width)){pen.Alignment=PenAlignment.Inset;g.DrawPath(pen,path);}
    }
    static void LabelAt(Graphics g,string text,float size,Color color,float x,float top,float w,float h,bool bold=false,bool right=false){
        using(var f=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))
        using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=right?StringAlignment.Far:StringAlignment.Near,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
            g.DrawString(text,f,brush,new RectangleF(x,top,w,h),fmt);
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
    sealed class ProjectPicker:Control {
        readonly float s; readonly List<string> items=new List<string>();
        int selected=-1; bool over;
        public event EventHandler SelectedIndexChanged;
        public ProjectPicker(float scale){
            s=scale;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            TabStop=true;BackColor=Surface;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.ComboBox;AccessibleName="项目";
        }
        public IList<string> Items{get{return items;}}
        public int SelectedIndex{
            get{return selected;}
            set{
                int next=value<0||value>=items.Count?-1:value;
                if(next==selected)return;
                selected=next;Invalidate();
                var changed=SelectedIndexChanged;if(changed!=null)changed(this,EventArgs.Empty);
            }
        }
        public string SelectedItem{get{return selected>=0&&selected<items.Count?items[selected]:null;}}
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
        protected override bool IsInputKey(Keys keyData){
            if(keyData==Keys.Down||keyData==Keys.Up)return true;
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Down||e.KeyCode==Keys.Up||e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space){
                e.Handled=true;OnClick(EventArgs.Empty);
            }
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            Pill(g,over||Focused?Color.FromArgb(63,58,76):PanelColor,0,0,Width,Height,14*s);
            if(Focused)Ring(g,Lilac,0.8f,0.8f,Width-1.6f,Height-1.6f,14*s,1.6f*s);
            using(var f=new Font("Microsoft YaHei UI",11.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,"项目",f,new Rectangle((int)(16*s),(int)(4*s),(int)(Width-56*s),(int)(18*s)),Focused?Lilac:Sub,
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            using(var f=new Font("Microsoft YaHei UI",15f*s,FontStyle.Regular,GraphicsUnit.Pixel)){
                string text=SelectedItem??"没有可用项目";
                TextRenderer.DrawText(g,text,f,new Rectangle((int)(16*s),(int)(22*s),(int)(Width-54*s),(int)(26*s)),SelectedItem==null?Muted:Ink,
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            }
            float cx=Width-27*s, cy=Height/2f-3*s;
            using(var p=new Pen(Lilac,2.2f*s))
            using(var path=new GraphicsPath()){
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                path.AddLines(new[]{new PointF(cx,cy),new PointF(cx+6*s,cy+6*s),new PointF(cx+12*s,cy)});
                g.DrawPath(p,path);
            }
        }
    }
    sealed class ChoiceChip:RadioButton {
        readonly float s; bool over;
        public ChoiceChip(string label,float scale){
            s=scale;Text=label;Appearance=Appearance.Button;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
            AutoSize=false;TabStop=true;BackColor=Surface;ForeColor=Ink;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnCheckedChanged(EventArgs e){Invalidate();base.OnCheckedChanged(e);}
        protected override void OnEnabledChanged(EventArgs e){Invalidate();base.OnEnabledChanged(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            Color fill=Checked?LilacSoft:(over?Color.FromArgb(63,58,76):PanelColor);
            Color ink=Checked?Lilac:(over?Ink:Sub);
            if(!Enabled){fill=Color.FromArgb(45,42,54);ink=Muted;}
            Pill(g,fill,0,0,Width,Height,Height/2f);
            if(Focused&&ShowFocusCues)Ring(g,Lilac,2*s,2*s,Width-4*s,Height-4*s,Height/2f-2*s,1.8f*s);
            using(var f=new Font("Microsoft YaHei UI",14.5f*s,Checked?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,Text,f,ClientRectangle,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
        }
    }
    sealed class CheckChip:CheckBox {
        readonly float s; bool over;
        public CheckChip(string label,float scale){
            s=scale;Text=label;AutoSize=false;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;BackColor=Surface;ForeColor=Ink;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnCheckedChanged(EventArgs e){Invalidate();base.OnCheckedChanged(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            float side=22*s, x=1*s, y=(Height-side)/2f;
            if(Checked){
                using(var path=Round(new RectangleF(x,y,side,side),6*s))using(var brush=new SolidBrush(Lilac))g.FillPath(brush,path);
                using(var pen=new Pen(OnLilac,2.5f*s)){
                    pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                    g.DrawLines(pen,new[]{new PointF(x+5.2f*s,y+11.2f*s),new PointF(x+9.4f*s,y+15.4f*s),new PointF(x+16.8f*s,y+7.2f*s)});
                }
            }else Ring(g,over?Lilac:CheckOutline,x,y,side,side,6*s,1.9f*s);
            using(var f=new Font("Microsoft YaHei UI",14.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,Text,f,new Rectangle((int)(x+side+10*s),0,Math.Max(1,Width-(int)(x+side+10*s)),Height),Enabled?Ink:Muted,
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            if(Focused&&ShowFocusCues)Ring(g,Lilac,1*s,1*s,Width-2*s,Height-2*s,12*s,1.6f*s);
        }
    }
    sealed class Stepper:Control {
        readonly float s; readonly int min,max; int value;
        bool overMinus,overPlus,downMinus,downPlus;
        public event EventHandler ValueChanged;
        public Stepper(int minimum,int maximum,int initial,float scale){
            s=scale;min=minimum;max=maximum;value=Math.Min(max,Math.Max(min,initial));
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            TabStop=true;BackColor=Surface;ForeColor=Ink;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.SpinButton;
        }
        public int Value{
            get{return value;}
            set{
                int next=Math.Max(min,Math.Min(max,value));if(next==this.value)return;
                this.value=next;Invalidate();var changed=ValueChanged;if(changed!=null)changed(this,EventArgs.Empty);
            }
        }
        float D{get{return 36*s;}}
        protected override void OnMouseMove(MouseEventArgs e){
            bool m=e.X<D, p=e.X>Width-D;
            if(m!=overMinus||p!=overPlus){overMinus=m;overPlus=p;Invalidate();}
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e){overMinus=false;overPlus=false;downMinus=false;downPlus=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left){
                Focus();
                if(e.X<D){downMinus=true;if(value>min)Value=value-1;}
                else if(e.X>Width-D){downPlus=true;if(value<max)Value=value+1;}
                Invalidate();
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e){downMinus=false;downPlus=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture){downMinus=false;downPlus=false;}base.OnMouseCaptureChanged(e);}
        protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
        protected override bool IsInputKey(Keys keyData){
            Keys key=keyData&Keys.KeyCode;
            if(key==Keys.Left||key==Keys.Right||key==Keys.Up||key==Keys.Down)return true;
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Down){Value=value-1;e.Handled=true;}
            else if(e.KeyCode==Keys.Right||e.KeyCode==Keys.Up){Value=value+1;e.Handled=true;}
            else if(e.KeyCode==Keys.Home){Value=min;e.Handled=true;}
            else if(e.KeyCode==Keys.End){Value=max;e.Handled=true;}
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            float d=D, cy=Height/2f;
            Pill(g,overMinus?(downMinus?LilacSoft:HoverColor):PanelColor,0,cy-d/2,d,d,d/2);
            Pill(g,overPlus?(downPlus?LilacSoft:HoverColor):PanelColor,Width-d,cy-d/2,d,d,d/2);
            using(var p=new Pen(Lilac,2.2f*s)){
                p.StartCap=p.EndCap=LineCap.Round;
                p.Color=value>min?Lilac:Muted;
                g.DrawLine(p,d/2-7*s,cy,d/2+7*s,cy);
                p.Color=value<max?Lilac:Muted;
                g.DrawLine(p,Width-d/2-7*s,cy,Width-d/2+7*s,cy);
                g.DrawLine(p,Width-d/2,cy-7*s,Width-d/2,cy+7*s);
            }
            using(var f=new Font("Microsoft YaHei UI",16.5f*s,FontStyle.Bold,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,value.ToString(CultureInfo.InvariantCulture),f,
                    new Rectangle((int)(d+2*s),0,Math.Max(1,Width-(int)(2*d+4*s)),Height),Lilac,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            if(Focused&&ShowFocusCues)Ring(g,Lilac,1*s,1*s,Width-2*s,Height-2*s,12*s,1.6f*s);
        }
    }
    sealed class ValueSlider:Control {
        readonly float s; readonly int min,max; int value; bool dragging;
        public event EventHandler ValueChanged;
        public ValueSlider(int minimum,int maximum,int initial,float scale){
            s=scale;min=minimum;max=maximum;value=Math.Min(max,Math.Max(min,initial));
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            TabStop=true;BackColor=Surface;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.Slider;
        }
        public int Value{
            get{return value;}
            set{
                int next=Math.Max(min,Math.Min(max,value));if(next==this.value)return;
                this.value=next;Invalidate();var changed=ValueChanged;if(changed!=null)changed(this,EventArgs.Empty);
            }
        }
        float Pad{get{return 12*s;}}
        void SetFromX(int x){
            float usable=Width-2*Pad;
            if(usable<=0)return;
            Value=min+(int)Math.Round((x-Pad)/usable*(max-min));
        }
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left){dragging=true;Capture=true;Focus();SetFromX(e.X);}
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e){if(dragging)SetFromX(e.X);base.OnMouseMove(e);}
        protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;base.OnMouseUp(e);}
        protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)dragging=false;base.OnMouseCaptureChanged(e);}
        protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
        protected override bool IsInputKey(Keys keyData){
            Keys key=keyData&Keys.KeyCode;
            if(key==Keys.Left||key==Keys.Right||key==Keys.Up||key==Keys.Down||key==Keys.PageUp||key==Keys.PageDown)return true;
            return base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Down){Value=value-1;e.Handled=true;}
            else if(e.KeyCode==Keys.Right||e.KeyCode==Keys.Up){Value=value+1;e.Handled=true;}
            else if(e.KeyCode==Keys.PageDown){Value=value-10;e.Handled=true;}
            else if(e.KeyCode==Keys.PageUp){Value=value+10;e.Handled=true;}
            else if(e.KeyCode==Keys.Home){Value=min;e.Handled=true;}
            else if(e.KeyCode==Keys.End){Value=max;e.Handled=true;}
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            float cy=Height/2f, left=Pad, right=Width-Pad, trackH=12*s;
            Pill(g,TrackColor,left,cy-trackH/2,Math.Max(trackH,right-left),trackH,trackH/2);
            float center=left+(right-left)*(value-min)/Math.Max(1,max-min);
            if(value>min)Pill(g,Lilac,left,cy-trackH/2,Math.Max(trackH,center-left),trackH,trackH/2);
            float tw=16*s, th=40*s;
            Pill(g,Surface,center-tw/2,cy-th/2,tw,th,tw/2);
            Pill(g,Lilac,center-3*s,cy-18*s,6*s,36*s,3*s);
            if(Focused&&ShowFocusCues)Ring(g,Lilac,1*s,1*s,Width-2*s,Height-2*s,20*s,1.5f*s);
        }
    }
    sealed class TimeField:Control {
        readonly float s; readonly TextBox input; DateTime value; bool valid;
        public event EventHandler ValueChanged;
        public TimeField(DateTime initial,float scale){
            s=scale;value=initial;valid=true;BackColor=Surface;TabStop=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            input=new TextBox{BorderStyle=BorderStyle.None,BackColor=PanelColor,ForeColor=Ink,Font=new Font("Microsoft YaHei UI",15f*s,FontStyle.Regular,GraphicsUnit.Pixel),AutoSize=false,TextAlign=HorizontalAlignment.Left,Text=initial.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture)};
            input.AccessibleName="截止时间（本机时间）";Controls.Add(input);
            input.TextChanged+=delegate{
                DateTime parsed;
                bool ok=DateTime.TryParseExact(input.Text.Trim(),"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out parsed);
                valid=ok;if(ok)value=parsed;Invalidate();
                var changed=ValueChanged;if(changed!=null)changed(this,EventArgs.Empty);
            };
            input.GotFocus+=delegate{Invalidate();};input.LostFocus+=delegate{Invalidate();};
            Cursor=Cursors.IBeam;
        }
        public bool Valid{get{return valid;}}
        public DateTime Value{get{return value;}}
        public void SetValue(DateTime next){value=next;input.Text=next.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);}
        public void SetText(string text){input.Text=text;}
        public void FocusInput(){input.Focus();input.SelectAll();}
        void PositionInput(){input.SetBounds((int)(16*s),(int)(23*s),Math.Max(1,Width-(int)(56*s)),Math.Max(1,(int)(24*s)));}
        protected override void OnResize(EventArgs e){base.OnResize(e);if(input!=null)PositionInput();}
        protected override void OnMouseDown(MouseEventArgs e){input.Focus();base.OnMouseDown(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            Pill(g,PanelColor,0,0,Width,Height,14*s);
            if(input.Focused)Ring(g,Lilac,0.8f,0.8f,Width-1.6f,Height-1.6f,14*s,1.6f*s);
            using(var f=new Font("Microsoft YaHei UI",11.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,"截止时间（本机时间）",f,new Rectangle((int)(16*s),(int)(4*s),(int)(Width-56*s),(int)(18*s)),input.Focused?Lilac:Sub,
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            float cx=Width-28*s, cy=Height/2f+2*s;
            using(var p=new Pen(Sub,1.8f*s)){
                p.StartCap=p.EndCap=LineCap.Round;
                g.DrawEllipse(p,cx-7*s,cy-7*s,14*s,14*s);
                g.DrawLine(p,cx,cy-3*s,cx,cy);
                g.DrawLine(p,cx,cy,cx+4*s,cy+2*s);
            }
        }
    }
    sealed class LinkButton:Control {
        readonly float s; bool over;
        public LinkButton(string label,float scale){
            s=scale;Text=label;TabStop=true;BackColor=Surface;ForeColor=Lilac;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            AccessibleRole=AccessibleRole.Link;
            using(var f=new Font("Microsoft YaHei UI",11.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
                PreferredWidth=TextRenderer.MeasureText(label,f,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.NoPadding).Width+(int)(12*s);
        }
        public int PreferredWidth{get;private set;}
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space){e.Handled=true;OnClick(EventArgs.Empty);}
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(Focused&&ShowFocusCues)Ring(g,Lilac,1*s,1*s,Width-2*s,Height-2*s,9*s,1.4f*s);
            Color ink=over?Color.FromArgb(227,217,255):Lilac;
            using(var f=new Font("Microsoft YaHei UI",11.5f*s,FontStyle.Regular,GraphicsUnit.Pixel)){
                TextRenderer.DrawText(g,Text,f,ClientRectangle,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
                if(over){
                    int tw=TextRenderer.MeasureText(g,Text,f,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.NoPadding).Width;
                    using(var p=new Pen(ink,1.2f*s))g.DrawLine(p,(Width-tw)/2f,Height-4*s,(Width+tw)/2f,Height-4*s);
                }
            }
        }
    }
    sealed class CloseChip:Control {
        readonly float s; bool over,down;
        public CloseChip(float scale){
            s=scale;TabStop=false;BackColor=Surface;Cursor=Cursors.Hand;AccessibleName="关闭";AccessibleRole=AccessibleRole.PushButton;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;down=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left)down=true;Invalidate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){
            if(down&&e.Button==MouseButtons.Left&&ClientRectangle.Contains(e.Location))OnClick(EventArgs.Empty);
            down=false;Invalidate();base.OnMouseUp(e);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(over||down)Pill(g,down?LilacSoft:HoverColor,0,0,Width,Height,Height/2f);
            float cx=Width/2f, cy=Height/2f, r=6.5f*s;
            using(var p=new Pen(over?Ink:Sub,2f*s)){
                p.StartCap=p.EndCap=LineCap.Round;
                g.DrawLine(p,cx-r,cy-r,cx+r,cy+r);g.DrawLine(p,cx+r,cy-r,cx-r,cy+r);
            }
        }
    }
    sealed class SessionList:ListBox {
        const int GWL_STYLE=-16, WS_VSCROLL=0x00200000;
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd,int nIndex);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd,int nIndex,int dwNewLong);
        readonly float s; readonly int itemHeight; readonly ListScroll scroll; readonly HashSet<int> checks=new HashSet<int>(); List<Watch> rows; int hot=-1;
        public event EventHandler CheckedChanged;
        public SessionList(float scale){
            s=scale;DrawMode=DrawMode.OwnerDrawFixed;BorderStyle=BorderStyle.None;BackColor=PanelColor;ForeColor=Ink;
            HorizontalScrollbar=false;IntegralHeight=false;SelectionMode=SelectionMode.One;
            itemHeight=Math.Max(1,(int)Math.Round(52*s));ItemHeight=itemHeight;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            scroll=new ListScroll(this,scale);Controls.Add(scroll);
        }
        public List<Watch> Rows{get{return rows;}set{rows=value;}}
        public int CheckedCount{get{return checks.Count;}}
        public List<int> CheckedIndices{
            get{List<int> list=new List<int>();for(int i=0;i<Items.Count;i++)if(checks.Contains(i))list.Add(i);return list;}
        }
        public bool IsRowChecked(int index){return checks.Contains(index);}
        public void SetItemChecked(int index,bool value){
            if(index<0||index>=Items.Count)return;
            bool changed=value?checks.Add(index):checks.Remove(index);
            if(!changed)return;Invalidate();
            var handler=CheckedChanged;if(handler!=null)handler(this,EventArgs.Empty);
        }
        public void SetItems(IEnumerable<string> values){
            BeginUpdate();
            try{Items.Clear();checks.Clear();SelectedIndex=-1;TopIndex=0;foreach(string value in values)Items.Add(value);}
            finally{EndUpdate();}
            RefreshScroll();
        }
        void Toggle(int index){
            if(index<0||index>=Items.Count)return;
            SetItemChecked(index,!checks.Contains(index));
        }
        public int VisibleRows{get{return Math.Max(1,ClientSize.Height/Math.Max(1,ItemHeight));}}
        public int MaxTop{get{return Math.Max(0,Items.Count-VisibleRows);}}
        public void RefreshScroll(){if(scroll!=null)scroll.Sync();Invalidate();}
        protected override void OnHandleCreated(EventArgs e){
            base.OnHandleCreated(e);
            int style=GetWindowLong(Handle,GWL_STYLE);
            SetWindowLong(Handle,GWL_STYLE,style&~WS_VSCROLL);
            if(ItemHeight!=itemHeight)ItemHeight=itemHeight;
        }
        protected override void OnFontChanged(EventArgs e){base.OnFontChanged(e);if(itemHeight>0&&ItemHeight!=itemHeight)ItemHeight=itemHeight;}
        protected override void OnResize(EventArgs e){
            base.OnResize(e);
            if(scroll!=null){
                int w=(int)Math.Round(15*s), pad=(int)Math.Round(4*s);
                scroll.SetBounds(Width-w-pad,(int)Math.Round(6*s),w,Math.Max(1,Height-(int)Math.Round(12*s)));
            }
        }
        protected override void OnDrawItem(DrawItemEventArgs e){
            if(e.Index<0||e.Index>=Items.Count)return;
            var g=e.Graphics;var b=e.Bounds;g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var brush=new SolidBrush(PanelColor))g.FillRectangle(brush,b);
            if(e.Index==hot&&b.Width>12*s&&b.Height>6*s){
                using(var path=Round(new RectangleF(b.X+6*s,b.Y+3*s,b.Width-12*s,b.Height-6*s),12*s))
                using(var brush=new SolidBrush(Color.FromArgb(60,54,74)))g.FillPath(brush,path);
            }
            float side=22*s, boxX=b.X+14*s, boxY=b.Y+(b.Height-side)/2f;
            if(IsRowChecked(e.Index)){
                using(var path=Round(new RectangleF(boxX,boxY,side,side),6*s))using(var brush=new SolidBrush(Lilac))g.FillPath(brush,path);
                using(var pen=new Pen(OnLilac,2.4f*s)){
                    pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                    g.DrawLines(pen,new[]{new PointF(boxX+5.2f*s,boxY+11.2f*s),new PointF(boxX+9.4f*s,boxY+15.4f*s),new PointF(boxX+16.8f*s,boxY+7.2f*s)});
                }
            }else Ring(g,CheckOutline,boxX,boxY,side,side,6*s,1.9f*s);
            Watch w=rows!=null&&e.Index<rows.Count?rows[e.Index]:null;
            string title="", suffix="";
            if(w!=null){string clean=(w.Label??"").Replace("&&","&");int cut=clean.LastIndexOf(" · ",StringComparison.Ordinal);if(cut>0){title=clean.Substring(0,cut);suffix=clean.Substring(cut+3);}else title=clean;}
            if(title.Length==0)title=(Items[e.Index] as string)??"";
            float textX=boxX+side+12*s, contentRight=b.Right-24*s;
            float limitX=contentRight;
            using(var f=new Font("Microsoft YaHei UI",11.5f*s,FontStyle.Regular,GraphicsUnit.Pixel)){
                string status=w!=null&&w.Turn!=null?"运行":"空闲";
                Color bg=w!=null&&w.Turn!=null?Color.FromArgb(66,52,36):Color.FromArgb(40,58,48);
                Color fg=w!=null&&w.Turn!=null?Color.FromArgb(244,203,152):Color.FromArgb(157,211,173);
                int tw=TextRenderer.MeasureText(g,status,f,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.NoPadding).Width;
                float bw=tw+18*s, bh=24*s, bx=contentRight-bw, by=b.Y+(b.Height-bh)/2f;
                Pill(g,bg,bx,by,bw,bh,bh/2f);
                TextRenderer.DrawText(g,status,f,new Rectangle((int)bx,(int)by,(int)bw+1,(int)bh),fg,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
                limitX=bx-8*s;
            }
            float avail=Math.Max(8*s,limitX-textX);
            if(suffix.Length>0){
                using(var f=new Font("Microsoft YaHei UI",14.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g,title,f,new Rectangle((int)textX,(int)(b.Y+6*s),(int)avail,(int)(22*s)),Ink,
                        TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
                using(var f=new Font("Microsoft YaHei UI",11f*s,FontStyle.Regular,GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g,suffix,f,new Rectangle((int)textX,(int)(b.Y+27*s),(int)avail,(int)(17*s)),Muted,
                        TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            }else{
                using(var f=new Font("Microsoft YaHei UI",14.5f*s,FontStyle.Regular,GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g,title,f,new Rectangle((int)textX,b.Y,(int)avail,b.Height),Ink,
                        TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            }
            if(scroll!=null)scroll.Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e){
            int idx=IndexFromPoint(e.Location);
            if(idx!=hot){hot=idx;Invalidate();}
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e){if(hot!=-1){hot=-1;Invalidate();}base.OnMouseLeave(e);}
        protected override void OnMouseClick(MouseEventArgs e){
            if(e.Button==MouseButtons.Left){int index=IndexFromPoint(e.Location);if(index>=0)Toggle(index);}
            base.OnMouseClick(e);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Space){Toggle(SelectedIndex);e.Handled=true;e.SuppressKeyPress=true;}
            base.OnKeyDown(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e){
            if(MaxTop>0){
                int lines=SystemInformation.MouseWheelScrollLines;if(lines<=0)lines=3;
                int steps=e.Delta/120;if(steps==0)steps=e.Delta>0?1:-1;
                TopIndex=Math.Max(0,Math.Min(MaxTop,TopIndex-steps*lines));
                if(scroll!=null)scroll.Invalidate();Invalidate();
            }
            var handled=e as HandledMouseEventArgs;if(handled!=null)handled.Handled=true;
        }
        protected override void OnKeyUp(KeyEventArgs e){base.OnKeyUp(e);if(scroll!=null)scroll.Invalidate();}
        protected override void OnSelectedIndexChanged(EventArgs e){
            base.OnSelectedIndexChanged(e);
            if(SelectedIndex>=0){
                int visible=VisibleRows;
                if(SelectedIndex<TopIndex)TopIndex=SelectedIndex;
                else if(SelectedIndex>=TopIndex+visible)TopIndex=SelectedIndex-visible+1;
            }
            if(scroll!=null)scroll.Invalidate();
        }
    }
    sealed class ListScroll:Control {
        readonly SessionList owner; readonly float s; bool dragging,over; float grab;
        public ListScroll(SessionList list,float scale){
            owner=list;s=scale;BackColor=PanelColor;TabStop=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            Visible=false;
        }
        public void Sync(){
            bool need=owner.MaxTop>0;
            if(Visible!=need){Visible=need;if(need)BringToFront();}
            if(need)Invalidate();
        }
        float ThumbHeight(){
            int total=Math.Max(1,owner.Items.Count);
            return Math.Min(Height,Math.Max(26*s,Height*(float)owner.VisibleRows/total));
        }
        float ThumbTop(){
            if(owner.MaxTop<=0)return 0;
            return (Height-ThumbHeight())*owner.TopIndex/(float)owner.MaxTop;
        }
        void SetFromY(float y){
            float range=Height-ThumbHeight();if(range<=0)return;
            int top=(int)Math.Round(Math.Max(0,Math.Min(range,y))/range*owner.MaxTop);
            if(owner.TopIndex!=top){owner.TopIndex=top;owner.Invalidate();}
            Invalidate();
        }
        protected override void OnMouseEnter(EventArgs e){over=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left&&owner.MaxTop>0){
                float h=ThumbHeight(), y=ThumbTop();
                if(e.Y>=y&&e.Y<=y+h)grab=e.Y-y;
                else{grab=h/2;SetFromY(e.Y-grab);}
                dragging=true;Capture=true;Invalidate();
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e){if(dragging)SetFromY(e.Y-grab);base.OnMouseMove(e);}
        protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)dragging=false;base.OnMouseCaptureChanged(e);}
        protected override void OnMouseWheel(MouseEventArgs e){
            if(owner.MaxTop>0){
                int steps=e.Delta/120;if(steps==0)steps=e.Delta>0?1:-1;
                owner.TopIndex=Math.Max(0,Math.Min(owner.MaxTop,owner.TopIndex-steps*3));
                owner.Invalidate();Invalidate();
            }
            var handled=e as HandledMouseEventArgs;if(handled!=null)handled.Handled=true;
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            float w=6*s;
            Pill(g,over||dragging?Lilac:Color.FromArgb(111,102,136),(Width-w)/2f,ThumbTop(),w,ThumbHeight(),w/2f);
        }
    }
    sealed class ProjectPopup:Form {
        readonly IList<string> items; readonly float s; readonly int rowHeight=44,pad=8;
        int hot,top,chosen=-1;
        public int ChosenIndex{get{return chosen;}}
        public ProjectPopup(IList<string> list,int current,int width,float scale){
            items=list;s=scale;Text="选择项目";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual;BackColor=Surface;ForeColor=Ink;KeyPreview=true;
            DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
            int rows=Math.Min(Math.Max(1,items.Count),8);
            ClientSize=new Size(width,(int)Math.Round((rows*rowHeight+2*pad)*s));
            using(var path=Round(new RectangleF(0,0,Width,Height),16*s))Region=new Region(path);
            hot=Math.Max(0,Math.Min(Math.Max(0,items.Count-1),current));top=Math.Max(0,Math.Min(hot-Math.Min(VisibleCount,items.Count)+1,Math.Max(0,items.Count-VisibleCount)));
        }
        int VisibleCount{get{return Math.Max(1,(int)((Height/s-2*pad)/rowHeight));}}
        int MaxTop{get{return Math.Max(0,items.Count-VisibleCount);}}
        int At(Point p){
            int row=(int)Math.Floor((p.Y/s-pad)/rowHeight);
            if(row<0||row>=VisibleCount)return -1;
            int index=top+row;
            return index>=0&&index<items.Count?index:-1;
        }
        void EnsureHotVisible(){
            if(hot<top)top=hot;
            if(hot>=top+VisibleCount)top=hot-VisibleCount+1;
            top=Math.Max(0,Math.Min(MaxTop,top));
        }
        public void Choose(int index){if(index<0||index>=items.Count)return;chosen=index;Close();}
        protected override void OnShown(EventArgs e){base.OnShown(e);Focus();}
        protected override void OnDeactivate(EventArgs e){base.OnDeactivate(e);if(!IsDisposed)Close();}
        protected override bool ProcessCmdKey(ref Message m,Keys keyData){
            Keys key=keyData&Keys.KeyCode;
            if(key==Keys.Down||key==Keys.Up){
                if(items.Count>0){hot=Math.Max(0,Math.Min(items.Count-1,hot+(key==Keys.Down?1:-1)));EnsureHotVisible();Invalidate();}
                return true;
            }
            if(key==Keys.Home||key==Keys.End){
                if(items.Count>0){hot=key==Keys.Home?0:items.Count-1;EnsureHotVisible();Invalidate();}
                return true;
            }
            if(key==Keys.PageDown||key==Keys.PageUp){
                if(items.Count>0){hot=Math.Max(0,Math.Min(items.Count-1,hot+(key==Keys.PageDown?VisibleCount:-VisibleCount)));EnsureHotVisible();Invalidate();}
                return true;
            }
            if(key==Keys.Enter){if(hot>=0)Choose(hot);return true;}
            if(key==Keys.Escape){Close();return true;}
            return base.ProcessCmdKey(ref m,keyData);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            int index=At(e.Location);
            if(index>=0&&index!=hot){hot=index;Invalidate();}
            base.OnMouseMove(e);
        }
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left){int index=At(e.Location);if(index>=0)Choose(index);}
            base.OnMouseDown(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e){
            if(MaxTop>0){
                int steps=e.Delta/120;if(steps==0)steps=e.Delta>0?1:-1;
                top=Math.Max(0,Math.Min(MaxTop,top-steps));Invalidate();
            }
            var handled=e as HandledMouseEventArgs;if(handled!=null)handled.Handled=true;
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var g=e.Graphics;g.ScaleTransform(s,s);g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float w=Width/s;
            using(var pen=new Pen(Color.FromArgb(94,86,116),1.2f))using(var path=Round(new RectangleF(0.6f,0.6f,w-1.2f,Height/s-1.2f),16))
                g.DrawPath(pen,path);
            for(int row=0;row<VisibleCount;row++){
                int index=top+row;if(index>=items.Count)break;
                float y=pad+row*rowHeight;
                if(index==hot)Pill(g,HoverColor,8,y,w-16,rowHeight,12);
                LabelAt(g,items[index],13.5f,index==hot||index==chosen?Ink:Sub,24,y,w-72,rowHeight);
                if(index==chosen){
                    float cx=w-30,cy=y+rowHeight/2f;
                    using(var pen=new Pen(Lilac,2.2f)){
                        pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                        g.DrawLines(pen,new[]{new PointF(cx-5,cy),new PointF(cx-1,cy+4),new PointF(cx+6,cy-4)});
                    }
                }
            }
            if(MaxTop>0){
                float trackH=Height/s-2*pad,thumbH=Math.Max(24f,trackH*VisibleCount/items.Count);
                float thumbY=pad+(trackH-thumbH)*top/MaxTop;
                Pill(g,Color.FromArgb(111,102,136),w-9,thumbY,4,thumbH,2);
            }
        }
    }
    sealed class ScheduleForm:Form {
        readonly float s;
        readonly List<Watch> all;
        readonly List<Watch> rows=new List<Watch>();
        public readonly ProjectPicker project;
        public readonly SessionList chats;
        public readonly TimeField end;
        public readonly ChoiceChip timed,limited;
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
        public int CountLimit{get{return Timed||!cap.Checked?0:count.Value;}}
        public List<Watch> Selected{get{return chats.CheckedIndices.Cast<int>().Select(i=>rows[i]).ToList();}}
        public DateTimeOffset Until{get{return new DateTimeOffset(end.Value);}}
        public int Reserve{get{return reserve.Value;}}
        public ProjectPopup ProjectMenu{get{return projectMenu;}}
        public ScheduleForm(List<Watch> list,Rectangle area){
            all=list;Text="按项目选择对话";BackColor=Surface;ForeColor=Ink;Font=new Font("Microsoft YaHei UI",10);
            FormBorderStyle=FormBorderStyle.None;MaximizeBox=MinimizeBox=false;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;KeyPreview=true;DoubleBuffered=true;
            using(var g=CreateGraphics())s=g.DpiX/96f;
            Func<int,int> px=n=>(int)Math.Round(n*s);
            int avail=(int)Math.Floor((area.Height-24)/s),listH=156;
            if(avail<696){int fit=(avail-540)/52;if(fit<1)fit=1;if(fit>3)fit=3;listH=52*fit;}
            int height=540+listH;
            ClientSize=new Size(px(600),px(height));
            using(var path=Round(new RectangleF(0,0,Width,Height),28*s))Region=new Region(path);
            stopTop=listTop+listH+18;tilesTop=stopTop+26;optTop=stopTop+80;reserveTop=optTop+86;footerTop=height-68;
            project=new ProjectPicker(s);chats=new SessionList(s);chats.Rows=rows;
            end=new TimeField(DateTime.Today.AddHours(7).AddDays(DateTime.Now.Hour<7?0:1),s);
            timed=new ChoiceChip("① 持续到指定时间",s);limited=new ChoiceChip("② 达到额度或次数就停",s){Checked=true};
            cap=new CheckChip("每会话上限（次）",s){Checked=true};
            count=new Stepper(1,99,1,s);
            reserve=new ValueSlider(0,100,floor,s){AccessibleName="本次保留 5 小时额度"};
            oneHour=new LinkButton("1 小时后",s);morning=new LinkButton("明早 07:00",s);threeDays=new LinkButton("3 天后",s);
            start=new Chip("开始续作",true);cancel=new Chip("取消",false){DialogResult=DialogResult.Cancel};
            close=new CloseChip(s);
            emptyLabel=new Label{Text="这个项目没有可用会话",ForeColor=Sub,BackColor=PanelColor,TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Microsoft YaHei UI",13f*s,FontStyle.Regular,GraphicsUnit.Pixel),AutoSize=false,TabStop=false};
            Action<Control,int,int,int,int> put=(c,x,top,w,h)=>{c.SetBounds(px(x),px(top),px(w),px(h));Controls.Add(c);};
            put(close,536,24,36,36);
            put(project,28,92,544,54);
            put(chats,28,listTop,544,listH);
            put(emptyLabel,28,listTop,544,listH);
            put(timed,28,tilesTop,266,46);put(limited,306,tilesTop,266,46);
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
            project.TabIndex=0;chats.TabIndex=1;timed.TabIndex=2;limited.TabIndex=3;end.TabIndex=4;cap.TabIndex=5;count.TabIndex=6;
            oneHour.TabIndex=7;morning.TabIndex=8;threeDays.TabIndex=9;reserve.TabIndex=10;cancel.TabIndex=11;start.TabIndex=12;close.TabStop=false;emptyLabel.TabStop=false;
            CancelButton=cancel;ActiveControl=project;
            timed.CheckedChanged+=delegate{UpdateMode();};
            limited.CheckedChanged+=delegate{UpdateMode();};
            cap.CheckedChanged+=delegate{UpdateMode();};
            project.SelectedIndexChanged+=delegate{LoadSessions();};
            chats.CheckedChanged+=delegate{
                int selectedCount=chats.CheckedCount;
                start.Enabled=selectedCount>0;
                hintError=false;SetHint(selectedCount==0?"请勾选要续作的会话":"已选 "+selectedCount+" 个会话");
            };
            reserve.ValueChanged+=delegate{Invalidate();};
            end.ValueChanged+=delegate{if(hintError)SetHint(DefaultHint());};
            oneHour.Click+=delegate{end.SetValue(DateTime.Now.AddHours(1));};
            morning.Click+=delegate{DateTime now=DateTime.Now;DateTime target=now.Date.AddHours(7);if(now.Hour>=7)target=target.AddDays(1);end.SetValue(target);};
            threeDays.Click+=delegate{end.SetValue(DateTime.Now.AddDays(3));};
            project.Click+=delegate{ShowProjectMenu();};
            close.Click+=delegate{DialogResult=DialogResult.Cancel;};
            start.Click+=delegate{
                if(Selected.Count==0)return;
                if(Timed){
                    if(!end.Valid){SetHint("时间格式应为 yyyy-MM-dd HH:mm",true);end.FocusInput();return;}
                    if(Until<=DateTimeOffset.Now){SetHint("请选择未来的截止时间",true);return;}
                }
                DialogResult=DialogResult.OK;
            };
            UpdateMode();
            foreach(var path in all.Select(a=>a.Project).Distinct(StringComparer.OrdinalIgnoreCase))project.Items.Add(path);
            if(project.Items.Count>0)project.SelectedIndex=0;else LoadSessions();
            Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        }
        protected override void OnShown(EventArgs e){base.OnShown(e);project.Focus();}
        string DefaultHint(){
            if(project.SelectedItem==null)return "没有可用的本地会话";
            if(rows.Count==0)return "这个项目没有可用会话";
            int n=chats.CheckedCount;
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
            if(selected!=null)foreach(var a in all.Where(x=>String.Equals(x.Project,selected,StringComparison.OrdinalIgnoreCase))){
                rows.Add(a);labels.Add((a.Turn==null?"空闲   ":"运行   ")+a.Label.Replace("&&","&"));
            }
            chats.SetItems(labels);
            chats.RefreshScroll();
            emptyLabel.Text=selected==null?"没有可用的本地会话":"这个项目没有可用会话";
            emptyLabel.Visible=rows.Count==0;if(emptyLabel.Visible)emptyLabel.BringToFront();
            start.Enabled=false;hintError=false;SetHint(DefaultHint());Invalidate();
        }
        void UpdateMode(){
            bool isTimed=timed.Checked;
            end.Visible=isTimed;oneHour.Visible=isTimed;morning.Visible=isTimed;threeDays.Visible=isTimed;
            cap.Visible=!isTimed;count.Visible=!isTimed&&cap.Checked;
            hintError=false;SetHint(DefaultHint());Invalidate();
        }
        public void ShowProjectMenu(){
            if(projectMenu!=null||project.Items.Count==0)return;
            ProjectPopup popup=new ProjectPopup(project.Items,project.SelectedIndex,project.Width,s);
            projectMenu=popup;
            Rectangle area=Screen.FromControl(this).WorkingArea;
            Point at=project.PointToScreen(new Point(0,project.Height+4));
            int x=Math.Max(area.Left,Math.Min(at.X,area.Right-popup.Width));
            int y=at.Y;
            if(y+popup.Height>area.Bottom)y=project.PointToScreen(Point.Empty).Y-popup.Height-4;
            y=Math.Max(area.Top,Math.Min(y,area.Bottom-popup.Height));
            popup.Location=new Point(x,y);
            popup.FormClosed+=delegate{
                if(projectMenu==popup)projectMenu=null;
                int chosen=popup.ChosenIndex;
                if(chosen>=0)project.SelectedIndex=chosen;
                try{popup.Dispose();}catch(Exception){}
                if(!IsDisposed)try{Activate();project.Focus();}catch(Exception){}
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
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Pill(g,LilacSoft,28,24,48,48,24);
            using(var p=new Pen(Lilac,2.6f)){
                p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
                g.DrawArc(p,41,37,22,22,-65,285);
                g.DrawLines(p,new[]{new Point(38,41),new Point(44,41),new Point(44,35)});
                g.DrawLines(p,new[]{new Point(52,42),new Point(52,49),new Point(56,52)});
            }
            LabelAt(g,"按项目选择对话",21,Ink,88,20,430,33,true);
            LabelAt(g,"选一个项目，再勾选要续作的会话",13,Sub,88,51,430,24);
            LabelAt(g,"会话",15.5f,Ink,28,listTop-29,120,24,true);
            LabelAt(g,"空闲时直接发送 · 运行中等本轮结束",12,Sub,250,listTop-29,322,24,false,true);
            LabelAt(g,"停止条件",15.5f,Ink,28,stopTop,160,24,true);
            if(Timed)LabelAt(g,"到点停止发起，不中断当前轮。",12.5f,Sub,28,optTop+56,300,20);
            else LabelAt(g,"取消勾选则不限次数，只按额度停止。",12.5f,Sub,28,optTop+56,544,20);
            LabelAt(g,"本次保留 5 小时额度",15.5f,Ink,28,reserveTop,300,28,true);
            LabelAt(g,reserve.Value+"%",24,Lilac,352,reserveTop-4,220,38,true,true);
            LabelAt(g,"剩余 ≤ "+reserve.Value+"% 停止发起下一轮，已开始的不受影响。",12.5f,Sub,28,reserveTop+74,544,20);
            LabelAt(g,hintText,12.5f,hintError?ErrorColor:chats.CheckedCount>0?Lilac:Sub,28,footerTop,296,44);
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
