using System;using System.Drawing;using System.Runtime.InteropServices;using System.Windows.Forms;
namespace ProjectExplorer{
internal static class OwnedWindowFrame{
 [DllImport("user32.dll")]static extern bool ReleaseCapture();
 internal static void Drag(Form form){ReleaseCapture();Native.SendMessage(form.Handle,0xA1,new IntPtr(2),IntPtr.Zero);}
 internal static void EnableDrag(Form form,Control title){bool moving=false;Point start=Point.Empty;Rectangle before=Rectangle.Empty;title.MouseDown+=delegate(object s,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;moving=true;start=title.PointToScreen(e.Location);before=form.Bounds;title.Capture=true;};title.MouseMove+=delegate(object s,MouseEventArgs e){if(!moving)return;Point at=title.PointToScreen(e.Location);var bounds=before;bounds.Offset(at.X-start.X,at.Y-start.Y);WindowPlacementPolicy.RestoreVisible(form,bounds);};title.MouseUp+=delegate{moving=false;title.Capture=false;};title.MouseCaptureChanged+=delegate{if(!title.Capture)moving=false;};}
 internal static void Round(Form form){Win11.ApplyFrame(form.Handle,Win11.CornerRound,null);if(SystemInformation.HighContrast)return;try{int dark=Palette.IsDark?1:0;Native.DwmSetWindowAttribute(form.Handle,20,ref dark,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}}
 internal static int Hit(Form f,IntPtr position){long v=position.ToInt64();var p=f.PointToClient(new Point((short)v,(short)(v>>16)));int edge=Math.Max(5,(int)(5*f.DeviceDpi/96F));bool l=p.X<edge,r=p.X>=f.ClientSize.Width-edge,t=p.Y<edge,b=p.Y>=f.ClientSize.Height-edge;return t?(l?13:r?14:12):b?(l?16:r?17:15):l?10:r?11:0;}
}
}
