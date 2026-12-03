using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // Covers the native nonclient bars, without deleting their ranges or styles.
    // All movement goes to the original list view (32-bit pixel LVM_SCROLL).
    internal sealed class ScrollOverlay : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] internal struct INFO {public uint size,mask;public int min,max;public uint page;public int pos,track;}
        [StructLayout(LayoutKind.Sequential)] struct BAR {public uint size;public RECT rect;public int button,top,bottom,reserved;[MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public uint[] state;}
        [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr h,int bar,ref INFO info);
        [DllImport("user32.dll")] static extern bool GetScrollBarInfo(IntPtr h,int id,ref BAR info);
        [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr h);
        [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint command);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]static extern bool UpdateWindow(IntPtr h);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
        readonly Control owner;
        readonly Func<IntPtr> target;
        readonly ScrollableControl managed;
        readonly Action moved;
        readonly Action<bool,int> nativeMove;
        readonly bool coverDisabled;
        readonly Timer timer=new Timer {Interval=60};
        internal readonly LineBar Horizontal,Vertical;
        readonly Panel corner=new Panel {BackColor=Palette.Surface,TabStop=false};
        IntPtr lastTarget;
        int oldX,oldY;
        bool updating,disposed;
        internal ScrollOverlay(Control host,Func<IntPtr> view,Action onMoved,ScrollableControl scrollable=null,Action<bool,int> move=null,bool maskDisabled=false)
        {
            owner=host;target=view;moved=onMoved;managed=scrollable;nativeMove=move;coverDisabled=maskDisabled;
            Horizontal=new LineBar(this,false);Vertical=new LineBar(this,true);
            owner.Controls.Add(Horizontal);owner.Controls.Add(Vertical);owner.Controls.Add(corner);
            timer.Tick+=delegate {Update();};timer.Start();
            owner.SizeChanged+=delegate{Update();};owner.VisibleChanged+=delegate{if(disposed)return;timer.Enabled=owner.Visible;Update();};
        }
        internal INFO Read(bool vertical)
        {
            var s=new INFO {size=(uint)Marshal.SizeOf(typeof(INFO)),mask=0x17};
            IntPtr h=target();if(h!=IntPtr.Zero&&Native.IsWindow(h))GetScrollInfo(h,vertical?1:0,ref s);return s;
        }
        internal void Update(){UpdateCore(true);}
        internal void SyncFirstPaint(){UpdateCore(false);}
        void UpdateCore(bool notifyMoved)
        {
            if(disposed||updating||owner.IsDisposed)return;updating=true;
            try
            {
                IntPtr h=target();
                if(!owner.Visible||!owner.IsHandleCreated||h==IntPtr.Zero||!Native.IsWindow(h)||SystemInformation.HighContrast)
                {Horizontal.Visible=Vertical.Visible=corner.Visible=false;return;}
                UpdateBar(Horizontal,h);UpdateBar(Vertical,h);
                bool cornerWasVisible=corner.Visible;corner.Visible=Horizontal.Visible&&Vertical.Visible;
                corner.BackColor=managed==null?Palette.Surface:managed.BackColor;
                if(corner.Visible){Rectangle bounds=new Rectangle(Vertical.Left,Horizontal.Top,Vertical.Width,Horizontal.Height);if(!cornerWasVisible||corner.Bounds!=bounds||h!=lastTarget){corner.Bounds=bounds;corner.BringToFront();}}
                int x=Read(false).pos,y=Read(true).pos;
                if(h!=lastTarget||x!=oldX||y!=oldY){lastTarget=h;oldX=x;oldY=y;if(notifyMoved&&moved!=null)moved();}
            }
            finally{updating=false;}
        }
        void UpdateBar(LineBar control,IntPtr h)
        {
            var b=new BAR {size=(uint)Marshal.SizeOf(typeof(BAR)),state=new uint[6]};
            bool ok=GetScrollBarInfo(h,control.IsVertical?-5:-6,ref b);
            var s=Read(control.IsVertical);
            bool canMove=(b.state[0]&1)==0&&s.max-s.min+1>(int)s.page;
            bool visible=ok&&(b.state[0]&0x18000)==0&&(coverDisabled||canMove);
            Rectangle bounds=owner.RectangleToClient(Rectangle.FromLTRB(b.rect.Left,b.rect.Top,b.rect.Right,b.rect.Bottom));
            bounds=Rectangle.Intersect(owner.ClientRectangle,bounds);
            visible=visible&&bounds.Width>0&&bounds.Height>0;
            bool changed=control.Visible!=visible||control.Bounds!=bounds||h!=lastTarget||control.ThemeVersion!=Palette.Version;control.Visible=visible;if(!visible)return;
            control.CanMove=canMove;control.Enabled=canMove;
            control.BackColor=managed==null?Palette.Surface:managed.BackColor;
            if(control.Bounds!=bounds)control.Bounds=bounds;
            var old=control.Snapshot;bool paint=changed||old.pos!=s.pos||old.min!=s.min||old.max!=s.max||old.page!=s.page||control.ThemeVersion!=Palette.Version;
            bool covered=false;if(control.IsHandleCreated){IntPtr prior=GetWindow(control.Handle,3);for(int i=0;prior!=IntPtr.Zero&&i<12;i++,prior=GetWindow(prior,3)){if(IsWindowVisible(prior)&&prior!=Horizontal.Handle&&prior!=Vertical.Handle&&prior!=corner.Handle){covered=true;break;}}}
            control.Snapshot=s;control.ThemeVersion=Palette.Version;if(changed||covered){control.BringToFront();SetWindowPos(control.Handle,IntPtr.Zero,0,0,0,0,0x13);}if(paint||covered)control.Invalidate();
        }
        internal void Move(bool vertical,int desired,bool focus=true)
        {
            IntPtr h=target();if(h==IntPtr.Zero||!Native.IsWindow(h))return;
            if(managed==null){if(focus)SetFocus(h);UpdateWindow(h);}
            var s=Read(vertical);int max=Math.Max(s.min,s.max-(int)s.page+1);desired=Math.Max(s.min,Math.Min(max,desired));
            if(nativeMove!=null){nativeMove(vertical,desired);Update();return;}
            if(managed!=null)
            {
                Point p=managed.AutoScrollPosition;managed.AutoScrollPosition=new Point(vertical?-p.X:desired,vertical?desired:-p.Y);
            }
            else
            {
                long delta=(long)desired-s.pos;
                if(vertical&&Native.SendMessage(h,0x108F,IntPtr.Zero,IntPtr.Zero).ToInt32()==1)
                {
                    int top=Native.SendMessage(h,0x1027,IntPtr.Zero,IntPtr.Zero).ToInt32();
                    IntPtr mem=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RECT)));
                    try {Marshal.StructureToPtr(new RECT(),mem,false);Native.SendMessage(h,0x100E,new IntPtr(top),mem);var r=(RECT)Marshal.PtrToStructure(mem,typeof(RECT));delta*=Math.Max(1,r.Bottom-r.Top);}
                    finally{Marshal.FreeHGlobal(mem);}
                }
                int pixels=(int)Math.Max(int.MinValue,Math.Min(int.MaxValue,delta));
                Native.SendMessage(h,0x1014,new IntPtr(vertical?0:pixels),new IntPtr(vertical?pixels:0));
                UpdateWindow(h);
            }
            Update();
        }
        void FocusTarget(){IntPtr h=target();if(managed==null&&h!=IntPtr.Zero&&Native.IsWindow(h))SetFocus(h);}
        public void Dispose(){if(disposed)return;disposed=true;timer.Stop();timer.Dispose();Horizontal.Dispose();Vertical.Dispose();corner.Dispose();}
        internal sealed class LineBar:Control
        {
            readonly ScrollOverlay parent;
            internal readonly bool IsVertical;
            internal INFO Snapshot {get;set;}
            internal int ThemeVersion=-1;
            internal bool CanMove;
            bool hot,dragging;
            int grab;
            internal LineBar(ScrollOverlay p,bool vertical)
            {
                parent=p;IsVertical=vertical;TabStop=false;Visible=false;Cursor=Cursors.Default;BackColor=Palette.Surface;
                AccessibleName=vertical?"세로 스크롤":"가로 스크롤";AccessibleRole=AccessibleRole.ScrollBar;
                SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            }
            int Length {get{return IsVertical?Height:Width;}}
            internal Rectangle Thumb
            {
                get
                {
                    int span=Math.Max(1,Length-8);long total=Math.Max(1,(long)Snapshot.max-Snapshot.min+1);
                    int size=Math.Min(span,Math.Max(24,(int)(span*Math.Min(1.0,(double)Snapshot.page/total))));
                    long range=Math.Max(1,total-Snapshot.page);int position=4+(int)((span-size)*(double)(Snapshot.pos-Snapshot.min)/range);
                    return IsVertical?new Rectangle(0,position,Width,size):new Rectangle(position,0,size,Height);
                }
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(BackColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                if(!CanMove)return;
                Rectangle r=Thumb;float scale=DeviceDpi/96F;float thick=(hot||dragging?7:4)*scale;
                RectangleF rail=IsVertical?new RectangleF((Width-thick)/2,r.Top,thick,r.Height):new RectangleF(r.Left,(Height-thick)/2,r.Width,thick);
                Color ink=Palette.ScrollInk;int alpha=Palette.ScrollAlpha(hot||dragging);
                using(var path=Round(rail,thick/2))using(var brush=new SolidBrush(Color.FromArgb(alpha,ink)))e.Graphics.FillPath(brush,path);
            }
            static GraphicsPath Round(RectangleF r,float radius)
            {
                var p=new GraphicsPath();float d=Math.Min(radius*2,Math.Min(r.Width,r.Height));
                if(d<=0)return p;p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
            }
            protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
            protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();base.OnMouseLeave(e);}
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
                parent.FocusTarget();
                parent.Update();Rectangle thumb=Thumb;int point=IsVertical?e.Y:e.X;
                if(thumb.Contains(e.Location)){dragging=true;grab=point-(IsVertical?thumb.Top:thumb.Left);Capture=true;}
                else parent.Move(IsVertical,Snapshot.pos+(point<(IsVertical?thumb.Top:thumb.Left)?-1:1)*(int)Math.Max(1,Snapshot.page));
                Invalidate();
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);if(!dragging)return;
                Rectangle thumb=Thumb;int size=IsVertical?thumb.Height:thumb.Width;int span=Math.Max(1,Length-8-size);
                double at=Math.Max(0,Math.Min(1,(double)((IsVertical?e.Y:e.X)-grab-4)/span));
                long range=Math.Max(0,(long)Snapshot.max-Snapshot.min+1-Snapshot.page);
                parent.Move(IsVertical,Snapshot.min+(int)Math.Round(at*range));
            }
            protected override void OnMouseUp(MouseEventArgs e){dragging=false;Capture=false;Invalidate();base.OnMouseUp(e);}
            protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)dragging=false;base.OnMouseCaptureChanged(e);}
            protected override void OnMouseWheel(MouseEventArgs e)
            {var s=parent.Read(true);parent.Move(true,s.pos-e.Delta/120*Math.Max(1,SystemInformation.MouseWheelScrollLines));base.OnMouseWheel(e);}
            protected override AccessibleObject CreateAccessibilityInstance(){return new BarAccessibility(this);}
            sealed class BarAccessibility:ControlAccessibleObject
            {
                readonly LineBar bar;
                internal BarAccessibility(LineBar c):base(c){bar=c;}
                public override string Value{get{return bar.Snapshot.pos.ToString();}}
                public override string DefaultAction{get{return "다음 페이지";}}
                public override void DoDefaultAction(){bar.parent.Move(bar.IsVertical,bar.Snapshot.pos+(int)Math.Max(1,bar.Snapshot.page));}
            }
        }
    }
}
