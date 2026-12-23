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
    // --borderless-smoke: the outer window edge must never show the classic sizing
    // frame, and Shell rows with an overlay (shortcut .lnk/.url) must use the app's
    // own row drawing in both themes. Private desktop only; synthetic files only.
    internal static partial class Probe
    {
        [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
        [DllImport("gdi32.dll",EntryPoint="BitBlt")] static extern bool EdgeBlt(IntPtr destination,int x,int y,int width,int height,IntPtr source,int sx,int sy,uint rop);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct EdgeItem{public uint mask;public int item,subItem;public uint state,stateMask;public IntPtr text;public int max,image;public IntPtr param;}
        [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr EdgeItemMessage(IntPtr window,uint message,IntPtr wParam,ref EdgeItem item);
        static string edgePrefix="";
        // Native list background (COLORREF) the dark theme sets: Tokens.Dark.Surface, not a copied literal.
        static int DarkListColor{get{int c=Tokens.Dark.Surface;return (c&0xFF)<<16|c&0xFF00|c>>16&0xFF;}}
        // Read what the window DC really holds, including anything DefWindowProc
        // painted as a non-client frame. PrintWindow(…,2) would re-render and hide it.
        static Bitmap EdgeShot(IntPtr window,int width,int height)
        {
            var bitmap=new Bitmap(width,height);
            using(var g=Graphics.FromImage(bitmap)){IntPtr target=g.GetHdc(),source=GetWindowDC(window);try{EdgeBlt(target,0,0,width,height,source,0,0,0x00CC0020);}finally{ReleaseDC(window,source);g.ReleaseHdc(target);}}
            return bitmap;
        }
        static void EdgeSave(Bitmap bitmap,string name){bitmap.Save(Path.Combine(output,DateTime.Today.ToString("yyMMdd")+"_"+edgePrefix+name+".png"),ImageFormat.Png);}
        static void EdgeCapture(string name)
        {
            using(var bitmap=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(bitmap))
            {IntPtr dc=g.GetHdc();bool ok;try{ok=Native.PrintWindow(form.Handle,dc,2);}finally{g.ReleaseHdc(dc);}if(ok)EdgeSave(bitmap,name);Check("borderless_capture_"+name,ok,name);}
        }
        // Light pixels inside the outer band. Dark theme: anything brighter than the
        // lightest dark surface is frame residue (the classic frame is 105..255 grey).
        static object EdgeBand(Bitmap b,int band,out int light)
        {
            light=0;int total=0;var samples=new List<string>();
            for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++)
            {
                if(x>=band&&y>=band&&x<b.Width-band&&y<b.Height-band)continue;total++;
                Color c=b.GetPixel(x,y);if(Math.Max(c.R,Math.Max(c.G,c.B))>96){light++;if(samples.Count<6)samples.Add(x+","+y+"="+ColorTranslator.ToHtml(c));}
            }
            return new{band=band,total=total,light=light,samples=samples,size=b.Width+"x"+b.Height};
        }
        static async Task EdgeFrameCheck(string state)
        {
            // Everything that makes DefWindowProc draw a frame: an RDW_FRAME redraw
            // (the theme switch sends one), activation changes and an explicit WM_NCPAINT.
            Native.RedrawWindow(form.Handle,IntPtr.Zero,IntPtr.Zero,0x585);
            Native.SendMessage(form.Handle,0x86,IntPtr.Zero,IntPtr.Zero);Native.SendMessage(form.Handle,0x86,new IntPtr(1),IntPtr.Zero);
            Native.SendMessage(form.Handle,0x85,new IntPtr(1),IntPtr.Zero);
            await Task.Delay(250);
            using(var shot=EdgeShot(form.Handle,form.Width,form.Height))
            {
                int light;object band=EdgeBand(shot,6,out light);
                EdgeSave(shot,"창가장자리_"+state+"_"+Palette.ThemeName);
                Check("borderless_window_edge_"+state+"_"+Palette.ThemeName,!Palette.IsDark||light==0,band);
            }
        }
        static void MakeShortcut(string file,string target)
        {
            Type type=Type.GetTypeFromProgID("WScript.Shell");object shell=Activator.CreateInstance(type);
            try{object link=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});try{link.GetType().InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{target});link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);}finally{Marshal.FinalReleaseComObject(link);}}
            finally{Marshal.FinalReleaseComObject(shell);}
        }
        static readonly string[] edgePanes={"01_기획","02_작업 자료","03_바탕 화면","04_산출물"};
        static string EdgeFixture(string demoRoot)
        {
            string folder=Path.Combine(demoRoot??root,"Sample");Directory.CreateDirectory(folder);
            var files=new[]{
                new[]{"프로젝트 개요_v2.docx","일정표_2027 상반기.xlsx","요구사항 정리_최종.md","킥오프 회의 메모.txt","참고 링크 모음.txt"},
                new[]{"화면 시안_A안.png","화면 시안_B안.png","아이콘 후보 정리.pdf","데이터 샘플_1000행.csv","작업 노트.md","색상 팔레트 비교.xlsx"},
                new[]{"검토 의견_반영본.docx","사용성 테스트 결과 요약.pdf","직원 목록_합성.csv","회의 자료_0315.html"},
                new[]{"최종 보고서_v1.pdf","발표 자료_최종.pptx","배포 체크리스트.md","릴리스 노트_1.0.txt","산출물 목록.xlsx"}};
            for(int p=0;p<edgePanes.Length;p++)
            {
                string pane=Path.Combine(folder,edgePanes[p]);Directory.CreateDirectory(pane);
                foreach(string d in new[]{"참고 자료","이전 버전"})Directory.CreateDirectory(Path.Combine(pane,d));
                for(int i=0;i<files[p].Length;i++){string f=Path.Combine(pane,files[p][i]);File.WriteAllText(f,"Synthetic demo file "+i);File.SetLastWriteTime(f,new DateTime(2027,3,10+i,9+i,15,0));}
                for(int i=0;i<6;i++){string f=Path.Combine(pane,"작업 기록 "+(i+1).ToString("D2")+".txt");File.WriteAllText(f,"Synthetic.");File.SetLastWriteTime(f,new DateTime(2027,3,1+i,14,0,0));}
            }
            // Pane 3 mimics a desktop: shortcuts carry the Shell link overlay.
            string desk=Path.Combine(folder,edgePanes[2]);
            MakeShortcut(Path.Combine(desk,"합성 도우미.lnk"),Path.Combine(desk,"검토 의견_반영본.docx"));
            MakeShortcut(Path.Combine(desk,"참고 자료 바로 가기.lnk"),Path.Combine(desk,"참고 자료"));
            MakeShortcut(Path.Combine(desk,"메모장.lnk"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"notepad.exe"));
            File.WriteAllText(Path.Combine(desk,"사내 포털 (예시).url"),"[InternetShortcut]\r\nURL=https://example.com/\r\n");
            foreach(string f in Directory.GetFiles(desk))if(f.EndsWith(".lnk")||f.EndsWith(".url"))File.SetLastWriteTime(f,new DateTime(2027,3,7,9,7,0));
            return folder;
        }
        static string EdgeText(IntPtr list,int index)
        {
            IntPtr buffer=Marshal.AllocHGlobal(1024);
            try{var item=new EdgeItem{subItem=0,text=buffer,max=512};EdgeItemMessage(list,0x1073,new IntPtr(index),ref item);return Marshal.PtrToStringUni(buffer);}
            finally{Marshal.FreeHGlobal(buffer);}
        }
        static uint EdgeState(IntPtr list,int index){return (uint)Native.SendMessage(list,0x102C,new IntPtr(index),new IntPtr(0xF04)).ToInt64();}
        static UiRect EdgeRowRect(IntPtr list,int index)
        {
            IntPtr memory=Marshal.AllocHGlobal(16);
            try{Marshal.WriteInt32(memory,0,0);Native.SendMessage(list,0x100E,new IntPtr(index),memory);return (UiRect)Marshal.PtrToStructure(memory,typeof(UiRect));}finally{Marshal.FreeHGlobal(memory);}
        }
        // Overlay rows (shortcuts) must take the app's own row drawing (same date format, columns and
        // backdrop as every other row): every visible row is painted by it, and none is light in dark mode.
        static async Task EdgeRows(ExplorerHost host,string state)
        {
            IntPtr list=host.ListWindow;int count=Native.SendMessage(list,0x1004,IntPtr.Zero,IntPtr.Zero).ToInt32();
            UiRect client;UiGetClientRect(list,out client);UiRect head;UiGetClientRect(Native.SendMessage(list,0x101F,IntPtr.Zero,IntPtr.Zero),out head);
            Native.RedrawWindow(list,IntPtr.Zero,IntPtr.Zero,0x101);await Task.Delay(250);
            var visible=Enumerable.Range(0,count).Where(i=>{var r=EdgeRowRect(list,i);return r.Bottom>head.Bottom&&r.Top<client.Bottom;}).ToArray();
            var overlayVisible=visible.Where(i=>(EdgeState(list,i)&0xF00)!=0).Select(i=>EdgeText(list,i)).ToArray();
            var custom=typeof(ExplorerHost).GetProperty("OverlayRowsPainted",BindingFlags.Instance|BindingFlags.NonPublic);
            Check("borderless_overlay_rows_custom_drawn_"+state+"_"+Palette.ThemeName,overlayVisible.Length>=2&&host.PaintedNameRows>=visible.Length,new{visible=visible.Length,painted=host.PaintedNameRows,overlayVisible=overlayVisible,overlayPainted=custom==null?(object)"n/a (before build)":custom.GetValue(host,null)});
            using(var shot=new Bitmap(Math.Max(1,client.Right),Math.Max(1,client.Bottom)))
            {
                using(var g=Graphics.FromImage(shot)){IntPtr dc=g.GetHdc();try{Native.PrintWindow(list,dc,2);}finally{g.ReleaseHdc(dc);}}
                var rows=new List<object>();int overlay=0,bad=0;
                for(int i=0;i<count;i++)
                {
                    string text=EdgeText(list,i);uint st=EdgeState(list,i);if((st&0xF00)==0)continue;overlay++;
                    UiRect r=EdgeRowRect(list,i);if(r.Bottom<=head.Bottom||r.Top>=client.Bottom)continue;
                    int light=0,total=0;
                    for(int y=Math.Max(0,r.Top+3);y<Math.Min(shot.Height,r.Bottom-3);y++)for(int x=Math.Max(0,r.Left+40);x<Math.Min(shot.Width,r.Right-4);x+=2){total++;Color c=shot.GetPixel(x,y);if(Math.Min(c.R,Math.Min(c.G,c.B))>200)light++;}
                    double share=total==0?0:light/(double)total;bool ok=!Palette.IsDark||share<.08;if(!ok)bad++;
                    rows.Add(new{index=i,name=text,state="0x"+st.ToString("X"),lightShare=Math.Round(share,3)});
                }
                EdgeSave(shot,"바로가기행_"+state+"_"+Palette.ThemeName);
                Check("borderless_overlay_rows_present_"+state+"_"+Palette.ThemeName,overlay>=2,new{overlay=overlay,count=count});
                Check("borderless_overlay_rows_dark_"+state+"_"+Palette.ThemeName,bad==0,rows);
            }
        }
        static async Task BorderlessSmoke(string[] args)
        {
            edgePrefix=(Value(args,"--capture-label")??"after")+"_";
            form.WindowState=FormWindowState.Normal;form.Location=new Point(30,30);form.Size=new Size(1180,754);
            string folder=EdgeFixture(Value(args,"--capture-root"));await Add(folder);form.SetPaneCount(4);await OpenPanes(4);
            for(int i=0;i<4;i++){var h=form.Pane(i).ActiveHost;string target=Path.Combine(folder,edgePanes[i]);if(h!=null&&!SamePath(h.LocationPath,target))await Go(h,target);if(h!=null)await Until(()=>h.ItemCount(false)>=8,4000);}
            var desk=form.Pane(2).ActiveHost;await Until(()=>desk.ItemCount(false)>=12,4000);
            form.Pane(0).ActiveHost.SelectIndex(3,false);form.SetActivePane(0,true);await Task.Delay(500);
            foreach(string theme in new[]{"dark","light"})
            {
                form.SetAppTheme(theme);await Task.Delay(600);form.Refresh();
                EdgeCapture(theme+"_4분할_1180");
                await EdgeFrameCheck("normal");
                await EdgeRows(desk,"normal");
            }
            form.SetAppTheme("dark");form.WindowState=FormWindowState.Maximized;await Task.Delay(600);form.Refresh();
            await EdgeFrameCheck("maximized");
            form.WindowState=FormWindowState.Normal;await Task.Delay(400);
            await EdgeFrameCheck("restored");
        }
    }
}
