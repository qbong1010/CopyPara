using System;using System.Drawing;using System.Linq;using System.Windows.Forms;
namespace ProjectExplorer{
// "패널 N" chip at the left of the address bar (Onlook .address .pane-label): the tool target.
internal sealed class TargetBadge:Label{
 const TextFormatFlags Flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
 internal int PreferredChipWidth{get{float s=DeviceDpi/96f;return TextRenderer.MeasureText(Text,Font,Size.Empty,Flags).Width+(int)Math.Round((Tokens.PaneChipPadding.Horizontal+Tokens.Space8)*s);}}
 protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(Palette.Address);float s=DeviceDpi/96f;var pad=Tokens.PaneChipPadding;Size text=TextRenderer.MeasureText(e.Graphics,Text,Font,Size.Empty,Flags);int w=Math.Min(Width-(int)Math.Round(Tokens.Space8*s),text.Width+(int)Math.Round(pad.Horizontal*s)),h=text.Height+(int)Math.Round(pad.Vertical*s);var chip=new Rectangle(0,(Height-h)/2,Math.Max(1,w),h);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;using(var path=Palette.Round(chip,Tokens.RadiusBadge*s))using(var b=new SolidBrush(Palette.ChipFill))e.Graphics.FillPath(b,path);TextRenderer.DrawText(e.Graphics,Text,Font,chip,Palette.ChipInk,Flags|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}
}
public sealed partial class ExplorerForm{
 TableLayoutPanel navigationShell;bool sidebarCollapsed;ChromeButton sidebarToggle;
 internal bool SidebarCollapsed{get{return sidebarCollapsed;}}
 void InitializeSidebar(){
  sidebarToggle=MakeButton("탐색 위치 접기","chevron_left",delegate{ToggleSidebar();},"탐색 위치 접기");sidebarToggle.Dock=DockStyle.Left;sidebarToggle.Width=Tokens.SidebarToggleWidth;sidebarToggle.Height=Tokens.ToolButton;ApplySidebar();
 }
 internal void ToggleSidebar(){bool previous=sidebarCollapsed;sidebarCollapsed=!sidebarCollapsed;ApplySidebar();foreach(var pane in panes)if(pane.Opened&&pane.ActiveHost!=null)pane.ActiveHost.RefreshPaletteNow();if(!SavePaneSettings()){sidebarCollapsed=previous;ApplySidebar();foreach(var pane in panes)if(pane.Opened&&pane.ActiveHost!=null)pane.ActiveHost.RefreshPaletteNow();}if(IsHandleCreated)Native.RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x585);}
 void ApplySidebar(){if(navigationShell==null||sidebarToggle==null)return;navigationShell.SuspendLayout();try{navigationShell.ColumnStyles[0].Width=(sidebarCollapsed?Tokens.SidebarCollapsedWidth:Tokens.SidebarWidth)*DeviceDpi/96f;places.Padding=sidebarCollapsed?Tokens.SidebarCollapsedPadding:Tokens.SidebarPadding;foreach(Control c in places.Controls){var b=c as ChromeButton;if(b==null){c.Visible=!sidebarCollapsed;continue;}int indent=sidebarCollapsed||!b.SidebarItem?0:Tokens.SidebarIndent;b.Margin=new Padding(indent,Tokens.PlaceGap,0,Tokens.PlaceGap);b.Width=sidebarCollapsed?Tokens.PlaceCollapsedWidth:Tokens.PlaceWidth-indent;b.IconOnly=sidebarCollapsed;if(string.IsNullOrEmpty(b.Glyph))b.Glyph="push_pin";string path=b.Tag as string;if(path!=null&&path.Length==3&&path[1]==':'&&path[2]=='\\')b.DriveBadge=path.Substring(0,1);tips.SetToolTip(b,b.AccessibleName+(path==null?"":"\r\n"+path));b.Invalidate();}sidebarToggle.IconOnly=true;sidebarToggle.Text="";sidebarToggle.Glyph=sidebarCollapsed?"chevron_right":"chevron_left";sidebarToggle.AccessibleName=sidebarCollapsed?"탐색 위치 펼치기":"탐색 위치 접기";tips.SetToolTip(sidebarToggle,sidebarToggle.AccessibleName);}finally{navigationShell.ResumeLayout();}ApplyDriveUsage();places.Invalidate();lastPath="";}
}
}
