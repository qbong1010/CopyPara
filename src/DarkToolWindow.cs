using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal class DarkToolWindow:Form
    {
        [DllImport("user32.dll")]static extern bool ReleaseCapture();
        readonly Label captionText=new Label {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(12,0,0,0),ForeColor=Palette.Muted};
        readonly ChromeButton minimize=new ChromeButton("−",null){Radius=0,Dock=DockStyle.Right,Width=35,AccessibleName="최소화",BackColor=Palette.Background};
        readonly ChromeButton maximize=new ChromeButton("□",null){Radius=0,Dock=DockStyle.Right,Width=35,AccessibleName="최대화 또는 이전 크기",BackColor=Palette.Background};
        Rectangle restoreBounds;
        internal readonly Panel Content=new Panel {Dock=DockStyle.Fill,BackColor=Palette.Surface};
        internal DarkToolWindow()
        {
            FormBorderStyle=FormBorderStyle.None;Padding=new Padding(1);BackColor=Palette.Line;ForeColor=Palette.Text;Font=UiFonts.Create(Tokens.FontBody);AutoScaleMode=AutoScaleMode.Dpi;
            var caption=new Panel {Dock=DockStyle.Top,Height=Tokens.ToolCaptionHeight,BackColor=Palette.Background};
            var close=new ChromeButton("×",null){Radius=0,Dock=DockStyle.Right,Width=35,AccessibleName="닫기",BackColor=Palette.Background};close.Click+=delegate{DialogResult=DialogResult.Cancel;Close();};
            minimize.Click+=delegate{WindowState=FormWindowState.Minimized;};maximize.Click+=delegate{ToggleMaximize();};
            OwnedWindowFrame.EnableDrag(this,captionText);
            caption.Controls.Add(captionText);caption.Controls.Add(minimize);caption.Controls.Add(maximize);caption.Controls.Add(close);Controls.Add(Content);Controls.Add(caption);
        }
        void ToggleMaximize(){if(WindowState==FormWindowState.Maximized){WindowState=FormWindowState.Normal;if(!restoreBounds.IsEmpty)WindowPlacementPolicy.RestoreVisible(this,restoreBounds);}else{restoreBounds=Bounds;WindowState=FormWindowState.Maximized;}}
        internal void ApplyWindowPalette(){BackColor=Palette.Line;Content.BackColor=Palette.Surface;ThemeToolContent(Content);foreach(Control c in Controls){if(c==Content)continue;c.BackColor=Palette.Background;foreach(Control child in c.Controls){child.BackColor=Palette.Background;child.ForeColor=child==captionText?Palette.Muted:Palette.Text;child.Invalidate();}}OwnedWindowFrame.Round(this);}
        void ThemeToolContent(Control c){if(!(c is PanelDot)){c.BackColor=c is TextBoxBase||c is ComboBox?Palette.Address:Palette.Surface;c.ForeColor=Palette.Text;}foreach(Control child in c.Controls)ThemeToolContent(child);c.Invalidate();}
        protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.Style|=0xC0000;if(MaximizeBox)cp.Style|=0x10000;if(MinimizeBox)cp.Style|=0x20000;return cp;}}
        protected override void OnShown(EventArgs e){minimize.Visible=MinimizeBox;maximize.Visible=MaximizeBox;Padding=new Padding(5);if(MinimumSize.IsEmpty)MinimumSize=Size;OwnedWindowFrame.Round(this);WindowPlacementPolicy.RestoreVisible(this,Bounds);base.OnShown(e);}
        protected override void OnResizeEnd(EventArgs e){base.OnResizeEnd(e);WindowPlacementPolicy.RestoreVisible(this,Bounds);}
        protected override void OnTextChanged(EventArgs e){base.OnTextChanged(e);if(captionText!=null)captionText.Text=Text;}
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x24){base.WndProc(ref m);WindowPlacementPolicy.ApplyMaxInfo(m.HWnd,m.LParam);return;}
            if(m.Msg==0x83){m.Result=IntPtr.Zero;return;}
            if(m.Msg==0x84&&WindowState==FormWindowState.Normal)
            {
                int value=m.LParam.ToInt32();Point p=PointToClient(new Point((short)value,(short)(value>>16)));int edge=Math.Max(5,(int)(5*DeviceDpi/96F));bool l=p.X<edge,r=p.X>=Width-edge,t=p.Y<edge,b=p.Y>=Height-edge;
                int hit=t?(l?13:r?14:12):b?(l?16:r?17:15):l?10:r?11:0;if(hit!=0){m.Result=new IntPtr(hit);return;}
            }
            base.WndProc(ref m);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys){if(keys==Keys.Escape){DialogResult=DialogResult.Cancel;Close();return true;}return base.ProcessCmdKey(ref msg,keys);}
    }
}
