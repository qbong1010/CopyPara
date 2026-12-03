using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ProjectExplorer
{
    // Before/after capture set for the WinForms UI round. Private desktop only;
    // PrintWindow never activates the window or touches the person's screen.
    internal static partial class Probe
    {
        static string uiRoundPrefix="";
        static void UiShot(IntPtr window,int width,int height,string name)
        {
            if(window==IntPtr.Zero||width<1||height<1){Check("ui_round_capture_"+name,false,"no window");return;}
            string file=Path.Combine(output,DateTime.Today.ToString("yyMMdd")+"_"+uiRoundPrefix+name+".png");
            using(var bitmap=new Bitmap(width,height))using(var g=Graphics.FromImage(bitmap))
            {
                IntPtr dc=g.GetHdc();bool ok;try{ok=Native.PrintWindow(window,dc,2);}finally{g.ReleaseHdc(dc);}
                if(ok)bitmap.Save(file,ImageFormat.Png);Check("ui_round_capture_"+name,ok,file);
            }
        }
        [StructLayout(LayoutKind.Sequential)] struct UiRect{public int Left,Top,Right,Bottom;}
        [DllImport("user32.dll",EntryPoint="GetClientRect")] static extern bool UiGetClientRect(IntPtr window,out UiRect rect);
        static Size[] UiShellBounds()
        {
            var sizes=new List<Size>();
            for(int i=0;i<form.PaneCount;i++){var h=form.Pane(i).ActiveHost;UiRect r=new UiRect();if(h!=null&&h.ListWindow!=IntPtr.Zero)UiGetClientRect(h.ListWindow,out r);sizes.Add(new Size(r.Right-r.Left,r.Bottom-r.Top));}
            return sizes.ToArray();
        }
        static ContextMenuStrip UiVisibleMenu()
        {
            ContextMenuStrip menu=null;
            EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){var c=Control.FromHandle(h) as ContextMenuStrip;if(c!=null&&c.Visible)menu=c;return true;},IntPtr.Zero);
            return menu;
        }
        // DWM readback through reflection so this probe also compiles on the main baseline.
        static void UiDwm(string name,IntPtr window,int corner)
        {
            var win=typeof(Probe).Assembly.GetType("ProjectExplorer.Win11");if(win==null){Pending("ui_round_dwm_"+name,"baseline build without Win11 helper");return;}
            bool supported=(bool)win.GetProperty("CornersSupported",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null,null);
            win.GetMethod("ApplyFrame",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{window,corner,(Color?)null});
            int hr=(int)win.GetProperty("LastResult",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null,null);
            Check("ui_round_dwm_"+name,!supported||hr==0,new{supported,corner,hr,highContrast=SystemInformation.HighContrast});
        }
        static async Task UiMenu(string method,string name)
        {
            typeof(ExplorerForm).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,null);await Task.Delay(250);
            var menu=UiVisibleMenu();if(menu==null){Check("ui_round_menu_"+name,false,"menu not visible");return;}
            UiShot(menu.Handle,menu.Width,menu.Height,name);UiDwm(name,menu.Handle,3);menu.Close();await Task.Delay(120);
        }
        // Synthetic demo project (fictional names only). --ui-round-root puts it under a neutral
        // path such as C:\Projects so screenshots never show the temp or user profile path.
        static string[] uiPanes={"01_기획","02_작업 자료","03_검토","04_산출물"};
        static string UiFixture(string demoRoot)
        {
            string folder=Path.Combine(demoRoot??root,"Sample");Directory.CreateDirectory(folder);
            var files=new[]{
                new[]{"프로젝트 개요_v2.docx","일정표_2027 상반기.xlsx","요구사항 정리_최종.md","킥오프 회의 메모.txt","참고 링크 모음.txt"},
                new[]{"화면 시안_A안.png","화면 시안_B안.png","아이콘 후보 정리.pdf","데이터 샘플_1000행.csv","작업 노트.md","색상 팔레트 비교.xlsx"},
                new[]{"1차 검토 의견_반영본.docx","사용성 테스트 결과 요약.pdf","버그 목록_정리.xlsx","검토 회의록_0315.md","개선 제안 모음.txt"},
                new[]{"최종 보고서_v1.pdf","발표 자료_최종.pptx","배포 체크리스트.md","릴리스 노트_1.0.txt","산출물 목록.xlsx"}};
            for(int p=0;p<uiPanes.Length;p++)
            {
                string pane=Path.Combine(folder,uiPanes[p]);Directory.CreateDirectory(pane);
                foreach(string d in new[]{"참고 자료","이전 버전"})Directory.CreateDirectory(Path.Combine(pane,d));
                for(int i=0;i<files[p].Length;i++){string f=Path.Combine(pane,files[p][i]);File.WriteAllText(f,"Synthetic demo file "+i);File.SetLastWriteTime(f,new DateTime(2027,3,10+i,9+i,15,0));}
                for(int i=0;i<8;i++){string f=Path.Combine(pane,"작업 기록 "+(i+1).ToString("D2")+".txt");File.WriteAllText(f,"Synthetic.");File.SetLastWriteTime(f,new DateTime(2027,3,1+i,14,0,0));}
            }
            return folder;
        }
        static async Task UiRoundCapture(string[] args)
        {
            uiRoundPrefix=(Value(args,"--ui-round-label")??"after")+"_";
            form.Location=new Point(30,30);form.Size=new Size(1280,860);
            string folder=UiFixture(Value(args,"--ui-round-root"));var host=await Add(folder);form.SetPaneCount(4);await OpenPanes(4);
            for(int i=0;i<4;i++){var h=form.Pane(i).ActiveHost;string target=Path.Combine(folder,uiPanes[i]);if(h!=null&&!SamePath(h.LocationPath,target))await Go(h,target);if(h!=null){await Until(()=>h.ItemCount(false)>=15,4000);h.SelectIndex(i+3,false);}}
            form.SetActivePane(0,true);await Task.Delay(400);
            // Shell list client bounds per pane (the pane header height feeds straight into these),
            // and the rule that a focus change never resizes a Shell client.
            var bounds=UiShellBounds();form.SetActivePane(1,true);await Task.Delay(300);var refocused=UiShellBounds();form.SetActivePane(0,true);await Task.Delay(300);
            Check("ui_round_shell_bounds",bounds.All(b=>b.Width>0&&b.Height>0),new{panes=bounds.Select(b=>b.Width+"x"+b.Height).ToArray(),header=form.Pane(0).Header.Parent.Height,dpi=form.DeviceDpi});
            Check("ui_round_shell_bounds_focus_stable",bounds.SequenceEqual(refocused),new{before=bounds.Select(b=>b.Width+"x"+b.Height).ToArray(),after=refocused.Select(b=>b.Width+"x"+b.Height).ToArray()});
            var icons=typeof(Probe).Assembly.GetType("ProjectExplorer.UiIcons");var uiFonts=typeof(Probe).Assembly.GetType("ProjectExplorer.UiFonts");
            if(icons!=null)Check("ui_round_icon_font",true,icons.GetProperty("FontFamilyName",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null,null));
            Check("ui_round_ui_font",uiFonts==null||form.Font.Name==(string)uiFonts.GetProperty("Family",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null,null),form.Font.Name);
            foreach(string theme in new[]{"dark","light"})
            {
                form.SetAppTheme(theme);await Task.Delay(500);form.Refresh();
                var crumbHost=typeof(ExplorerForm).GetField("crumbs",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form) as Control;var crumbButtons=crumbHost.Controls.OfType<ChromeButton>().Where(b=>b.AccessibleName!="상위 폴더 목록").ToArray();
                Check("ui_round_crumb_colors_after_theme_"+theme,crumbButtons.Length>0&&crumbButtons.Last().ForeColor==Palette.ProjectAccent&&crumbButtons.Take(crumbButtons.Length-1).All(b=>b.ForeColor==Palette.Muted),crumbButtons.Select(b=>b.Text+"="+b.ForeColor.Name).ToArray());
                UiShot(form.Handle,form.Width,form.Height,theme+"_메인4분할");UiDwm(theme+"_main",form.Handle,2);
                await UiMenu("ShowThemeMenu",theme+"_메뉴_테마");
                await UiMenu("ShowLayoutMenu",theme+"_메뉴_분할");
                form.SetPaneCount(2);await Task.Delay(200);form.SetActivePane(0,true);var extra=form.AddTab(Path.Combine(folder,uiPanes[1]));await Until(()=>extra.CompleteCount>0,6000);await Task.Delay(400);form.Refresh();
                UiShot(form.Handle,form.Width,form.Height,theme+"_탭_사이드바");
                form.CloseTab(form.Tabs.SelectedTab);form.SetPaneCount(4);await Task.Delay(300);
                form.OpenQuickDrop("downloads",Path.Combine(folder,uiPanes[1]));var quick=form.QuickDrop;await Until(()=>quick!=null&&!quick.Loading&&quick.Visible,8000);await Task.Delay(500);quick.Refresh();
                UiShot(quick.Handle,quick.Width,quick.Height,theme+"_QuickDrop");UiDwm(theme+"_quickdrop",quick.Handle,2);quick.Dismiss();await Task.Delay(200);
                form.OpenManagement();await Task.Delay(600);form.Refresh();
                UiShot(form.Handle,form.Width,form.Height,theme+"_관리드로어");form.CloseProductOverlay(false);await Task.Delay(250);
            }
            // Synthetic 150% (no desktop DPI change): same approach as the design probe.
            form.AutoScaleMode=AutoScaleMode.None;var fonts=Descendants(form).Concat(new Control[]{form}).ToDictionary(c=>c,c=>c.Font);
            form.Scale(new SizeF(1.5F,1.5F));foreach(var entry in fonts)entry.Key.Font=new Font(entry.Value.FontFamily,entry.Value.SizeInPoints*1.5F,entry.Value.Style);
            form.Size=new Size(1800,1200);
            foreach(string theme in new[]{"dark","light"}){form.SetAppTheme(theme);await Task.Delay(500);form.Refresh();UiShot(form.Handle,form.Width,form.Height,theme+"_배율150_메인4분할");}
            Pending("ui_round_physical_dpi","150% set is WinForms control scaling on the private desktop; monitor DPI was not changed.");
        }
    }
}
