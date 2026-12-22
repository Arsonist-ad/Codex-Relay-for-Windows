using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static partial class QuotaTray {
    sealed class ProjectPicker:Control,IScaleControl {
        public void SetScale(float scale){s=scale;}
        float s; readonly List<string> items=new List<string>();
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
            using(var f=UiFont(13,s,FontStyle.Regular))
                TextRenderer.DrawText(g,"项目",f,new Rectangle((int)(16*s),(int)(4*s),(int)(Width-56*s),(int)(18*s)),Focused?Lilac:Sub,
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            using(var f=UiFont(15,s,FontStyle.Regular)){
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
    sealed class ChoiceChip:RadioButton,IScaleControl {
        public void SetScale(float scale){s=scale;}
        float s; bool over;
        readonly int side;
        public ChoiceChip(string label,float scale,int position=0){
            side=position;
            motion.Tick+=Step;s=scale;Text=label;Appearance=Appearance.Button;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
            AutoSize=false;TabStop=true;BackColor=Surface;ForeColor=Ink;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        readonly Timer motion=new Timer{Interval=16};
        Color from,shown; int began;
        bool pressed;
        Color Target{
            get{return !Enabled?Color.FromArgb(45,42,54):pressed?TrackColor:Checked?LilacSoft:over?HoverColor:PanelColor;}
        }
        void Animate(){
            if(!Visible||!IsHandleCreated||!SystemInformation.IsMenuAnimationEnabled){
                motion.Stop();shown=Target;Invalidate();return;
            }
            from=shown.IsEmpty?Target:shown;
            began=Environment.TickCount;
            motion.Start();
        }
        void Step(object sender,EventArgs e){
            double t=Math.Min(1,Math.Max(0,unchecked(Environment.TickCount-began)/170.0));
            if(t>=1)motion.Stop();
            double f=1-Math.Pow(1-t,3);
            Color to=Target;
            shown=Color.FromArgb((int)(from.R+(to.R-from.R)*f),(int)(from.G+(to.G-from.G)*f),(int)(from.B+(to.B-from.B)*f));
            Invalidate();
        }
        protected override void Dispose(bool disposing){if(disposing)motion.Dispose();base.Dispose(disposing);}
        protected override void OnMouseEnter(EventArgs e){over=true;Animate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){over=pressed=false;Animate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){pressed=e.Button==MouseButtons.Left;Animate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){pressed=false;Animate();base.OnMouseUp(e);}
        protected override void OnCheckedChanged(EventArgs e){Animate();base.OnCheckedChanged(e);}
        protected override void OnEnabledChanged(EventArgs e){Animate();base.OnEnabledChanged(e);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(!motion.Enabled)shown=Target;
            Color ink=!Enabled?Muted:Checked?Lilac:over?Ink:Sub;

            using(var brush=new SolidBrush(shown)){
                if(side==0)g.FillRectangle(brush,ClientRectangle);
                else Pill(g,shown,side<0?0:-Height,0,Width+Height,Height,Height/2f);
            }
            if(Focused&&ShowFocusCues)Ring(g,Lilac,2*s,2*s,Width-4*s,Height-4*s,Height/2f-2*s,1.8f*s);
            using(var f=UiFont(15,s,Checked?FontStyle.Bold:FontStyle.Regular)){
                var rect=ClientRectangle;
                if(Checked){
                    int w=TextRenderer.MeasureText(g,Text,f,Size.Empty,TextFormatFlags.NoPadding).Width;
                    float x=(Width-w)/2-20*s,y=Height/2f;
                    using(var pen=new Pen(ink,2*s))g.DrawLines(pen,new[]{new PointF(x,y),new PointF(x+5*s,y+5*s),new PointF(x+14*s,y-5*s)});
                    rect.X+=(int)(11*s);
                }
                TextRenderer.DrawText(g,Text,f,rect,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            }
        }
    }
    sealed class CheckChip:CheckBox,IScaleControl {
        public void SetScale(float scale){s=scale;}
        float s; bool over;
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
            using(var f=UiFont(15,s,FontStyle.Regular))
                TextRenderer.DrawText(g,Text,f,new Rectangle((int)(x+side+10*s),0,Math.Max(1,Width-(int)(x+side+10*s)),Height),Enabled?Ink:Muted,
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            if(Focused&&ShowFocusCues)Ring(g,Lilac,1*s,1*s,Width-2*s,Height-2*s,12*s,1.6f*s);
        }
    }
    sealed class Stepper:Control,IScaleControl {
        public void SetScale(float scale){s=scale;}
        float s; readonly int min,max; int value;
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
            using(var f=UiFont(17,s,FontStyle.Bold))
                TextRenderer.DrawText(g,value.ToString(CultureInfo.InvariantCulture),f,
                    new Rectangle((int)(d+2*s),0,Math.Max(1,Width-(int)(2*d+4*s)),Height),Lilac,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            if(Focused&&ShowFocusCues)Ring(g,Lilac,1*s,1*s,Width-2*s,Height-2*s,12*s,1.6f*s);
        }
    }
    sealed class ValueSlider:Control,IScaleControl {
        public void SetScale(float scale){s=scale;}
        float s; readonly int min,max; int value; bool dragging;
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
            if(value>min)Pill(g,ReserveColor(value),left,cy-trackH/2,Math.Max(trackH,center-left),trackH,trackH/2);
            float tw=16*s, th=40*s;
            Pill(g,Surface,center-tw/2,cy-th/2,tw,th,tw/2);
            Pill(g,ReserveColor(value),center-3*s,cy-18*s,6*s,36*s,3*s);
            if(Focused&&ShowFocusCues)Ring(g,Lilac,1*s,1*s,Width-2*s,Height-2*s,20*s,1.5f*s);
        }
    }
    sealed class TimeField:Control,IScaleControl {
        public void SetScale(float scale){s=scale;var old=input.Font;input.Font=UiFont(15,s);old.Dispose();PositionInput();}
        float s; readonly TextBox input; DateTime value; bool valid;
        public event EventHandler ValueChanged,DropDownRequested;
        public TimeField(DateTime initial,float scale){
            s=scale;value=initial;valid=true;BackColor=Surface;TabStop=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            input=new TextBox{BorderStyle=BorderStyle.None,BackColor=PanelColor,ForeColor=Ink,Font=UiFont(15,s,FontStyle.Regular),AutoSize=false,TextAlign=HorizontalAlignment.Left,Text=initial.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture)};
            input.AccessibleName="截止时间（本机时间）";Controls.Add(input);
            input.TextChanged+=delegate{
                DateTime parsed;
                bool ok=DateTime.TryParseExact(input.Text.Trim(),"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.AllowWhiteSpaces,out parsed);
                valid=ok;if(ok)value=parsed;Invalidate();
                var changed=ValueChanged;if(changed!=null)changed(this,EventArgs.Empty);
            };
            input.GotFocus+=delegate{Invalidate();};input.LostFocus+=delegate{Invalidate();};
            input.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.KeyData==(Keys.Alt|Keys.Down)||e.KeyCode==Keys.F4){
                    e.SuppressKeyPress=true;
                    RequestDropDown();
                }
            };
            Cursor=Cursors.Hand;
        }
        void RequestDropDown(){
            var handler=DropDownRequested;
            if(handler!=null)handler(this,EventArgs.Empty);
        }
        public bool Valid{get{return valid;}}
        public DateTime Value{get{return value;}}
        public void SetValue(DateTime next){input.Text=next.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture);}
        public void SetText(string text){input.Text=text;}
        public void FocusInput(){input.Focus();input.SelectAll();}
        void PositionInput(){input.SetBounds((int)(16*s),(int)(23*s),Math.Max(1,Width-(int)(96*s)),Math.Max(1,(int)(24*s)));}
        protected override void OnResize(EventArgs e){base.OnResize(e);if(input!=null)PositionInput();}
        protected override void OnMouseClick(MouseEventArgs e){base.OnMouseClick(e);if(e.Button==MouseButtons.Left)RequestDropDown();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            Pill(g,PanelColor,0,0,Width,Height,14*s);
            if(input.Focused)Ring(g,Lilac,0.8f,0.8f,Width-1.6f,Height-1.6f,14*s,1.6f*s);
            using(var f=UiFont(13,s,FontStyle.Regular))
                TextRenderer.DrawText(g,"截止时间（本机时间）",f,new Rectangle((int)(16*s),(int)(4*s),(int)(Width-56*s),(int)(18*s)),input.Focused?Lilac:Sub,
                    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            float cx=Width-58*s, cy=Height/2f+2*s;
            using(var p=new Pen(Sub,1.8f*s)){
                p.StartCap=p.EndCap=LineCap.Round;
                p.LineJoin=LineJoin.Round;p.Color=Lilac;
                g.DrawLines(p,new[]{new PointF(cx+24*s,cy-3*s),new PointF(cx+30*s,cy+3*s),new PointF(cx+36*s,cy-3*s)});
                p.Color=Sub;
                g.DrawEllipse(p,cx-7*s,cy-7*s,14*s,14*s);
                g.DrawLine(p,cx,cy-3*s,cx,cy);
                g.DrawLine(p,cx,cy,cx+4*s,cy+2*s);
            }
        }
    }
    sealed class LinkButton:Control,IScaleControl {
        public void SetScale(float scale){s=scale;}
        float s; bool over;
        public LinkButton(string label,float scale){
            s=scale;Text=label;TabStop=true;BackColor=Surface;ForeColor=Lilac;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            AccessibleRole=AccessibleRole.Link;
            using(var f=UiFont(13,s,FontStyle.Regular))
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
            using(var f=UiFont(13,s,FontStyle.Regular)){
                TextRenderer.DrawText(g,Text,f,ClientRectangle,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
                if(over){
                    int tw=TextRenderer.MeasureText(g,Text,f,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.NoPadding).Width;
                    using(var p=new Pen(ink,1.2f*s))g.DrawLine(p,(Width-tw)/2f,Height-4*s,(Width+tw)/2f,Height-4*s);
                }
            }
        }
    }
    sealed class CloseChip:Control,IScaleControl {
        public void SetScale(float scale){s=scale;}
        float s; bool over,down;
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
    sealed class SessionList:ListBox,IScaleControl {
        public void SetScale(float scale){s=scale;itemHeight=(int)Math.Round(52*s);ItemHeight=itemHeight;scroll.SetScale(s);}
        const int GWL_STYLE=-16, WS_VSCROLL=0x00200000;
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd,int nIndex);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd,int nIndex,int dwNewLong);
        float s; int itemHeight; readonly ListScroll scroll; readonly HashSet<int> checks=new HashSet<int>(); List<Watch> rows; int hot=-1;
        public event EventHandler CheckedChanged;
        public SessionList(float scale){
            s=scale;DrawMode=DrawMode.OwnerDrawFixed;BorderStyle=BorderStyle.None;BackColor=PanelColor;ForeColor=Ink;
            HorizontalScrollbar=false;IntegralHeight=false;SelectionMode=SelectionMode.One;
            itemHeight=Math.Max(1,(int)Math.Round(52*s));ItemHeight=itemHeight;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            scroll=new ListScroll(this,scale);Controls.Add(scroll);
        }
        public List<Watch> Rows{get{return rows;}set{rows=value;}}
        public bool SingleCheck{get;set;}
        public int CheckedCount{get{return checks.Count;}}
        public List<int> CheckedIndices{
            get{List<int> list=new List<int>();for(int i=0;i<Items.Count;i++)if(checks.Contains(i))list.Add(i);return list;}
        }
        public bool IsRowChecked(int index){return checks.Contains(index);}
        public void SetItemChecked(int index,bool value){
            if(index<0||index>=Items.Count)return;
            if(value&&SingleCheck&&!checks.Contains(index))checks.Clear();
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
            using(var f=UiFont(13,s,FontStyle.Regular)){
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
                using(var f=UiFont(15,s,FontStyle.Regular))
                    TextRenderer.DrawText(g,title,f,new Rectangle((int)textX,(int)(b.Y+2*s),(int)avail,(int)(26*s)),Ink,
                        TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
                using(var f=UiFont(12,s,FontStyle.Regular))
                    TextRenderer.DrawText(g,suffix,f,new Rectangle((int)textX,(int)(b.Y+25*s),(int)avail,(int)(24*s)),Muted,
                        TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
            }else{
                using(var f=UiFont(15,s,FontStyle.Regular))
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
    sealed class ListScroll:Control,IScaleControl {
        public void SetScale(float scale){s=scale;}
        readonly SessionList owner; float s; bool dragging,over; float grab;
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
        readonly IList<string> items; float s; readonly int rowHeight=44,pad=8;
        int hot,top,chosen=-1;
        public int ChosenIndex{get{return chosen;}}
        public IList<string> Details;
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
            float w=Width/s;
            using(var pen=new Pen(Color.FromArgb(94,86,116),1.2f))using(var path=Round(new RectangleF(0.6f,0.6f,w-1.2f,Height/s-1.2f),16))
                g.DrawPath(pen,path);
            for(int row=0;row<VisibleCount;row++){
                int index=top+row;if(index>=items.Count)break;
                float y=pad+row*rowHeight;
                if(index==hot)Pill(g,HoverColor,8,y,w-16,rowHeight,12);
                LabelAt(g,items[index],15,index==hot||index==chosen?Ink:Sub,24,y,w-72,rowHeight);
                if(Details!=null)LabelAt(g,Details[index],14,Lilac,w-228,y,184,rowHeight,false,true);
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
}

