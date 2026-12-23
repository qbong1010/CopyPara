using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static partial class Probe
    {
        static async Task ThemeSmoke()
        {
            form.Location=new Point(30,30);form.Size=new Size(1280,860);string folder=Path.Combine(root,"테마_비교_240항목");Directory.CreateDirectory(folder);
            for(int i=0;i<240;i++)File.WriteAllText(Path.Combine(folder,i.ToString("D3")+"_한글_검토의견_긴_파일명_테마_전환_검증.txt"),"Disposable theme fixture.");
            var first=await Add(folder);form.SetPaneCount(4);await OpenPanes(4);await Until(delegate{return Enumerable.Range(0,4).All(i=>form.Pane(i).ActiveHost!=null&&form.Pane(i).ActiveHost.CompleteCount>0);},6000);
            for(int i=0;i<4;i++){var h=form.Pane(i).ActiveHost;await Go(h,folder);await Until(delegate{return h.ItemCount(false)==240;},3000);h.ApplyTheme();await Until(()=>h.PaintedNameRows>0,2500);await Task.Delay(100);Native.SendMessage(h.ListWindow,0x101E,IntPtr.Zero,new IntPtr(720));h.SelectIndex(i+2,false);await Until(()=>{h.Scrollbars.Update();var range=h.Scrollbars.Read(false);return range.max-(int)range.page>20;},2500);h.Scrollbars.Move(false,20);var initial=h.Scrollbars.Read(false);int beforeWidth=Native.SendMessage(h.ListWindow,0x101D,IntPtr.Zero,IntPtr.Zero).ToInt32();bool scrolled=await Until(()=>h.Scrollbars.Read(false).pos==20,2500);Check("theme_prepare_scroll_"+i,scrolled,new{initial=initial,after=h.Scrollbars.Read(false),beforeWidth=beforeWidth,afterWidth=Native.SendMessage(h.ListWindow,0x101D,IntPtr.Zero,IntPtr.Zero).ToInt32(),nativeFont=Native.SendMessage(h.ListWindow,0x31,IntPtr.Zero,IntPtr.Zero).ToInt64(),diagnostic=h.ThemeDiagnostics});}
            form.SetActivePane(0,true);await Task.Delay(300);var hosts=Enumerable.Range(0,4).Select(i=>form.Pane(i).ActiveHost).ToArray();IntPtr[] windows=hosts.Select(h=>h.ViewWindow()).ToArray();int[] pending=hosts.Select(h=>h.PendingCount).ToArray();string[][] selected=hosts.Select(h=>h.SelectedPaths()).ToArray();int[] scroll=hosts.Select(h=>h.Scrollbars.Read(false).pos).ToArray();
            foreach(string theme in new[]{"light","dark","light"})
            {
                Button button=Descendants(form).OfType<Button>().First(b=>b.AccessibleName!=null&&b.AccessibleName.StartsWith("더 보기"));await Mouse(button,new Point(25,15));ContextMenuStrip menu=null;
                EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){var c=Control.FromHandle(h) as ContextMenuStrip;if(c!=null&&c.Visible)menu=c;return true;},IntPtr.Zero);
                if(menu==null)throw new Exception("Theme menu did not open via mouse");Rectangle item=menu.Items.Cast<ToolStripItem>().First(i=>i.Text==(theme=="dark"?"다크 테마":"라이트 테마")).Bounds;await Mouse(menu,new Point(item.Left+40,item.Top+item.Height/2));await Task.Delay(300);
                Check("theme_mouse_choice_"+theme,form.CurrentTheme==theme,form.CurrentTheme);
                Check("theme_shell_state_"+theme,Enumerable.Range(0,4).All(i=>hosts[i].ViewWindow()==windows[i]&&Native.IsWindow(windows[i])&&Native.IsChild(hosts[i].Handle,hosts[i].ListWindow)&&hosts[i].PendingCount==pending[i]&&selected[i].SequenceEqual(hosts[i].SelectedPaths())&&hosts[i].Scrollbars.Read(false).pos==scroll[i]),Enumerable.Range(0,4).Select(i=>new{pane=i,hwndSame=hosts[i].ViewWindow()==windows[i],pendingBefore=pending[i],pendingAfter=hosts[i].PendingCount,selectedBefore=selected[i],selectedAfter=hosts[i].SelectedPaths(),xBefore=scroll[i],xAfter=hosts[i].Scrollbars.Read(false).pos}).ToArray());
                int expected=theme=="dark"?DarkListColor:0xFFFFFF;Check("theme_native_list_color_"+theme,hosts.All(h=>Native.SendMessage(h.ListWindow,0x1000,IntPtr.Zero,IntPtr.Zero).ToInt32()==expected),expected);
                await Task.Delay(300);form.Refresh();CaptureWindow(theme=="light"?"라이트_4분할_실화면":"다크_4분할_실화면");
                var host=form.ActiveHost;Point point=host.PointToScreen(new Point(80,100));PostMessage(host.ListWindow,0x7B,host.ListWindow,new IntPtr((point.Y<<16)|(point.X&65535)));await Task.Delay(450);IntPtr popup=IntPtr.Zero;
                EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){var name=new StringBuilder(64);Native.GetClassName(h,name,64);if(name.ToString()=="#32768")popup=h;return true;},IntPtr.Zero);
                if(popup!=IntPtr.Zero)
                {
                    RECT r;GetWindowRect(popup,out r);using(var bitmap=new Bitmap(r.Right-r.Left,r.Bottom-r.Top))using(var g=Graphics.FromImage(bitmap)){IntPtr dc=g.GetHdc();try{Native.PrintWindow(popup,dc,0);}finally{g.ReleaseHdc(dc);}Color sample=bitmap.GetPixel(Math.Min(100,bitmap.Width-1),30);Check("theme_native_menu_"+theme,theme=="dark"?sample.R<100:sample.R>200,sample.ToString());bitmap.Save(Path.Combine(output,DateTime.Now.ToString("yyMMdd_HHmmss")+"_"+theme+"_실제_우클릭.png"));}
                    PostMessage(host.ListWindow,0x100,new IntPtr((int)Keys.Escape),new IntPtr(1));await Task.Delay(120);
                }
                else Check("theme_native_menu_"+theme,false,"Native popup not found");
            }
            string read=Path.Combine(root,"theme-readback.txt");using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--theme-readback \""+ExplorerForm.SettingsPath+"\" \""+read+"\""){UseShellExecute=false,CreateNoWindow=true}))
            {Check("theme_restored_new_process",await Until(delegate{return child.HasExited;},5000)&&child.ExitCode==0&&File.ReadAllText(read)=="light",File.Exists(read)?File.ReadAllText(read):"no readback");}
            form.SetAppTheme("dark");
        }
    }
}
