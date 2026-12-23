using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    public sealed partial class ExplorerForm
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr GetSystemMenu(IntPtr h,bool revert);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr parameters);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint message,IntPtr wp,IntPtr lp);
        internal Panel Caption {get;private set;}
        Rectangle captionRestoreBounds;
        int lastSizeState;
        void InitializeCaption()
        {
#if OS_FRAME_CONTROL
            FormBorderStyle=FormBorderStyle.Sizable;Caption=new Panel{Visible=false,Height=0};return;
#else
            FormBorderStyle=FormBorderStyle.None;Padding=new Padding(5);BackColor=Palette.Background;
            Caption=new Panel {Dock=DockStyle.Top,Height=Tokens.CaptionHeight,BackColor=Palette.Background};
            var label=new Label {Text="CopyPara",Dock=DockStyle.Fill,ForeColor=Palette.Muted,TextAlign=ContentAlignment.MiddleLeft,Padding=Tokens.CaptionTitlePadding,AccessibleName="창 제목"};
            MouseEventHandler move=delegate(object sender,MouseEventArgs e)
            {
                if(e.Button==MouseButtons.Left){if(e.Clicks==2){ToggleMaximize();return;}ReleaseCapture();Native.SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}
                if(e.Button==MouseButtons.Right)ShowWindowMenu(Cursor.Position);
            };
            label.MouseDown+=move;Caption.MouseDown+=move;
            var close=new ChromeButton("×",null){Radius=0,Dock=DockStyle.Right,Width=Tokens.CaptionButtonWidth,AccessibleName="닫기",BackColor=Palette.Background};
            var maximize=new ChromeButton("□",null){Radius=0,Dock=DockStyle.Right,Width=Tokens.CaptionButtonWidth,AccessibleName="최대화 또는 이전 크기",BackColor=Palette.Background};
            var minimize=new ChromeButton("−",null){Radius=0,Dock=DockStyle.Right,Width=Tokens.CaptionButtonWidth,AccessibleName="최소화",BackColor=Palette.Background};
            close.Click+=delegate{Close();};maximize.Click+=delegate{ToggleMaximize();};minimize.Click+=delegate{RememberNormalBounds();WindowState=FormWindowState.Minimized;};
            var logo=new CapybaraLogo{Dock=DockStyle.Left,Width=Tokens.CaptionLogoWidth,AccessibleName="카피바라 옆모습 로고"};logo.MouseDown+=move;
            Caption.Controls.Add(label);Caption.Controls.Add(logo);Caption.Controls.Add(sidebarToggle);Caption.Controls.Add(minimize);Caption.Controls.Add(maximize);Caption.Controls.Add(close);Controls.Add(Caption);
            Resize+=delegate{maximize.Text=WindowState==FormWindowState.Maximized?"▣":"□";RememberNormalBounds();};Move+=delegate{RememberNormalBounds();};
#endif
        }
        void RememberNormalBounds(){if(WindowState==FormWindowState.Normal&&IsHandleCreated&&!WindowPlacementPolicy.IsIconic(Handle)&&!WindowPlacementPolicy.IsZoomed(Handle))captionRestoreBounds=Bounds;}
        void ToggleMaximize()
        {
            if(WindowState==FormWindowState.Maximized){Rectangle restore=captionRestoreBounds;WindowState=FormWindowState.Normal;if(!restore.IsEmpty)WindowPlacementPolicy.RestoreVisible(this,restore);RememberNormalBounds();}
            else{RememberNormalBounds();WindowState=FormWindowState.Maximized;}
        }
        void ShowWindowMenu(Point p)
        {
            int command=TrackPopupMenuEx(GetSystemMenu(Handle,false),0x100,p.X,p.Y,Handle,IntPtr.Zero);
            if(command!=0)PostMessage(Handle,0x112,new IntPtr(command),IntPtr.Zero);
        }
        protected override void WndProc(ref Message m)
        {
            // WM_DWMCOLORIZATIONCOLORCHANGED: only matters when the opt-in system accent is on.
            if(m.Msg==0x320&&Palette.UseSystemAccent&&moreButton!=null){Palette.SystemAccentChanged();BeginInvoke((MethodInvoker)delegate{if(!IsDisposed)ApplyAppTheme();});}
            if(m.Msg==5)
            {
                int next=m.WParam.ToInt32();bool restored=lastSizeState==1&&next==0;lastSizeState=next;
                if(restored){Rectangle restore=captionRestoreBounds;base.WndProc(ref m);if(!restore.IsEmpty&&IsHandleCreated)BeginInvoke((MethodInvoker)delegate{if(!IsDisposed&&WindowState==FormWindowState.Normal){WindowPlacementPolicy.RestoreVisible(this,restore);RememberNormalBounds();}});return;}
            }
            if(m.Msg==0x24&&FormBorderStyle==FormBorderStyle.None){base.WndProc(ref m);WindowPlacementPolicy.ApplyMaxInfo(m.HWnd,m.LParam);return;}
            if(m.Msg==0x112&&(m.WParam.ToInt64()&0xFFF0)==0xF020)RememberNormalBounds();
            if(m.Msg==0x112&&(m.WParam.ToInt64()&0xFFF0)==0xF030&&WindowState==FormWindowState.Normal)captionRestoreBounds=Bounds;
            if(m.Msg==0x112&&(m.WParam.ToInt64()&0xFFF0)==0xF120&&WindowState!=FormWindowState.Normal)
            {Rectangle restore=captionRestoreBounds;base.WndProc(ref m);if(WindowState==FormWindowState.Normal)WindowPlacementPolicy.RestoreVisible(this,restore.IsEmpty?Bounds:restore);RememberNormalBounds();return;}
            if(m.Msg==0x83&&FormBorderStyle==FormBorderStyle.None){m.Result=IntPtr.Zero;return;}
            // WS_THICKFRAME stays for resize and snap, but WM_NCCALCSIZE above makes the client the whole
            // window, so DefWindowProc's frame painting (WM_NCPAINT, WM_NCACTIVATE, the uxtheme
            // WM_NCUAHDRAWCAPTION/FRAME pair) would draw the classic grey 3D sizing frame over the canvas edge.
            if(FormBorderStyle==FormBorderStyle.None)
            {
                if(m.Msg==0x85||m.Msg==0xAE||m.Msg==0xAF){m.Result=IntPtr.Zero;return;}
                if(m.Msg==0x86)m.LParam=new IntPtr(-1); // keep activation, skip the non-client repaint
            }
            if(m.Msg==0x84&&FormBorderStyle==FormBorderStyle.None&&WindowState==FormWindowState.Normal)
            {
                int packed=m.LParam.ToInt32();Point p=PointToClient(new Point((short)(packed&65535),(short)(packed>>16)));
                int grip=Math.Max(5,(int)(5*DeviceDpi/96F));bool left=p.X<grip,right=p.X>=ClientSize.Width-grip,top=p.Y<grip,bottom=p.Y>=ClientSize.Height-grip;
                int hit=top?(left?13:right?14:12):bottom?(left?16:right?17:15):left?10:right?11:0;
                if(hit!=0){m.Result=new IntPtr(hit);return;}
            }
            base.WndProc(ref m);
        }
    }
}
