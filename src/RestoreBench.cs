using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace ProjectExplorer
{
    // Measurement-only harness: relaunch with a saved 4-pane local workspace and record
    // active-pane first display time, which panes opened, and process resources.
    // It uses only APIs that also exist before the restore-open change, so the same file
    // can be compiled into the previous build for an ABBA comparison.
    internal static class RestoreBench
    {
        [DllImport("user32.dll")]static extern uint GetGuiResources(IntPtr process,uint flags);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
        [DllImport("user32.dll",EntryPoint="GetFocus")]static extern IntPtr FocusWindow();
        static string Value(string[] a,string k){int n=Array.IndexOf(a,k);return n>=0&&n+1<a.Length?a[n+1]:null;}
        static Dictionary<string,object> Sample(string stage,double ms)
        {
            using(var p=Process.GetCurrentProcess())
            {p.Refresh();return new Dictionary<string,object>{{"stage",stage},{"ms",ms},{"privateMiB",p.PrivateMemorySize64/1048576.0},{"workingSetMiB",p.WorkingSet64/1048576.0},{"handles",p.HandleCount},{"gdi",(int)GetGuiResources(p.Handle,0)},{"user",(int)GetGuiResources(p.Handle,1)}};}
        }
        static void Capture(Control target,string file)
        {
            if(file==null||target.Width<1||target.Height<1)return;
            using(var bitmap=new Bitmap(target.Width,target.Height))using(var g=Graphics.FromImage(bitmap))
            {IntPtr dc=g.GetHdc();bool ok;try{ok=PrintWindow(target.Handle,dc,2);}finally{g.ReleaseHdc(dc);}if(ok)bitmap.Save(file,ImageFormat.Png);}
        }
        static object Panes(ExplorerForm form)
        {
            return Enumerable.Range(0,form.PaneCount).Select(i=>{var h=form.Pane(i).ActiveHost;IntPtr list=h==null?IntPtr.Zero:h.ListWindow;return new Dictionary<string,object>{{"pane",i},{"opened",form.Pane(i).Opened},{"host",h!=null},{"complete",h!=null&&h.CompleteCount>0},{"items",h!=null&&list!=IntPtr.Zero?h.ItemCount(false):0},{"listVisible",list!=IntPtr.Zero&&IsWindowVisible(list)},{"waitingVisible",form.Pane(i).Waiting.Visible},{"loadStatus",h==null?null:h.LoadStatus}};}).ToArray();
        }
        internal static int Run(string[] args)
        {
            if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            string output=Path.GetFullPath(Value(args,"--out")),theme=Value(args,"--theme")??"dark",label=Value(args,"--label")??"run",captures=Value(args,"--captures");
            Directory.CreateDirectory(Path.GetDirectoryName(output));if(captures!=null)Directory.CreateDirectory(captures);
            string root=Path.Combine(Path.GetTempPath(),"ProjectExplorerRestoreBench",Guid.NewGuid().ToString("N"));
            var folders=new string[4];
            for(int f=0;f<4;f++){folders[f]=Path.Combine(root,"패널"+(f+1)+"_로컬_240항목");Directory.CreateDirectory(folders[f]);for(int i=0;i<240;i++)File.WriteAllText(Path.Combine(folders[f],i.ToString("D3")+"_한글_복원측정_임시파일.txt"),"Disposable restore benchmark fixture.");}
            var settings=new ProjectSettings{Theme=theme,ActiveId="restorebench",Projects=new[]{new ProjectState{Id="restorebench",Name="복원 측정 4분할",Count=4,ActivePane=0,Selected=new[]{0,0,0,0},Ratios=new[]{.5,.5,.5},Tabs=folders.Select(f=>new[]{new TabSnapshot{Path=f}}).ToArray()}}};
            string settingsPath=Path.Combine(root,"workspaces.json");File.WriteAllText(settingsPath,new JavaScriptSerializer().Serialize(settings),new System.Text.UTF8Encoding(false));
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",settingsPath);Palette.LoadPreference();
            var rows=new List<object>();var result=new Dictionary<string,object>{{"label",label},{"theme",theme},{"binary",typeof(RestoreBench).Assembly.Location},{"desktop",IsolatedRunner.CurrentDesktopName()},{"rows",rows}};
            int errors=0;
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            rows.Add(Sample("before_form",0));
            var watch=Stopwatch.StartNew();
            var form=new ExplorerForm(null,false){Location=new Point(30,30),Size=new Size(1180,754)};
            Application.ThreadException+=delegate(object s,System.Threading.ThreadExceptionEventArgs e){errors++;result["error"]=e.Exception.ToString();};
            var hostAt=new double[]{-1,-1,-1,-1};var completeAt=new double[]{-1,-1,-1,-1};
            form.Shown+=async delegate
            {
                try
                {
                    double shown=watch.Elapsed.TotalMilliseconds;result["shownMs"]=shown;
                    Func<Task> track=async delegate{while(watch.Elapsed.TotalMilliseconds-shown<5000&&!form.IsDisposed){for(int i=0;i<hostAt.Length;i++){var h=form.Pane(i).ActiveHost;if(h!=null&&hostAt[i]<0)hostAt[i]=watch.Elapsed.TotalMilliseconds-shown;if(h!=null&&h.CompleteCount>0&&completeAt[i]<0)completeAt[i]=watch.Elapsed.TotalMilliseconds-shown;}await Task.Delay(10);}};var tracking=track();
                    var poll=Stopwatch.StartNew();
                    while(poll.ElapsedMilliseconds<15000){var h=form.Pane(form.ActivePaneIndex).ActiveHost;if(h!=null&&h.CompleteCount>0&&h.ListWindow!=IntPtr.Zero&&h.ItemCount(false)>0)break;await Task.Delay(10);}
                    var active=form.Pane(form.ActivePaneIndex).ActiveHost;
                    result["activeItemsMs"]=watch.Elapsed.TotalMilliseconds;result["activeItemsFromShownMs"]=watch.Elapsed.TotalMilliseconds-shown;
                    long paints=active==null?0:active.FilePaintCount;var paintWatch=Stopwatch.StartNew();while(active!=null&&active.FirstFilePaintMs<0&&paintWatch.ElapsedMilliseconds<2500)await Task.Delay(10);
                    result["activeNativeFirstPaintMs"]=active==null?-1:active.FirstFilePaintMs;result["activePaintObservedFromShownMs"]=watch.Elapsed.TotalMilliseconds-shown;
                    IntPtr focus=FocusWindow();result["focusIsActiveList"]=active!=null&&focus==active.ListWindow;
                    rows.Add(Sample("active_ready",watch.Elapsed.TotalMilliseconds));result["panesAtActiveReady"]=Panes(form);
                    if(captures!=null){Capture(form,Path.Combine(captures,DateTime.Now.ToString("yyMMdd")+"_CopyPara_restore_"+label+"_"+theme+"_0s.png"));if(active!=null&&active.ListWindow!=IntPtr.Zero)result["activeListRect"]=active.RectangleToScreen(active.ClientRectangle).ToString();}
                    while(watch.Elapsed.TotalMilliseconds-shown<2000)await Task.Delay(20);
                    result["panesAt2s"]=Panes(form);rows.Add(Sample("shown_2s",watch.Elapsed.TotalMilliseconds));
                    if(captures!=null)
                    {
                        Capture(form,Path.Combine(captures,DateTime.Now.ToString("yyMMdd")+"_CopyPara_restore_"+label+"_"+theme+"_2s.png"));
                        // Cross-check the top-level capture with each pane's own list window.
                        for(int i=0;i<form.PaneCount;i++){var h=form.Pane(i).ActiveHost;if(h!=null&&h.ListWindow!=IntPtr.Zero){using(var bitmap=new Bitmap(Math.Max(1,h.Width),Math.Max(1,h.Height)))using(var g=Graphics.FromImage(bitmap)){IntPtr dc=g.GetHdc();try{PrintWindow(h.ListWindow,dc,2);}finally{g.ReleaseHdc(dc);}bitmap.Save(Path.Combine(captures,DateTime.Now.ToString("yyMMdd")+"_CopyPara_restore_"+label+"_"+theme+"_2s_list"+(i+1)+".png"),ImageFormat.Png);}}}
                    }
                    result["focusUnchangedAt2s"]=FocusWindow()==focus;
                    while(watch.Elapsed.TotalMilliseconds-shown<5000)await Task.Delay(50);
                    result["hostFromShownMs"]=hostAt;result["completeFromShownMs"]=completeAt;
                    GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();await Task.Delay(300);
                    rows.Add(Sample("settled_5s",watch.Elapsed.TotalMilliseconds));result["panesSettled"]=Panes(form);result["liveBrowsers"]=form.LiveBrowserCount;
                }
                catch(Exception ex){errors++;result["error"]=ex.ToString();}
                finally{result["errors"]=errors;File.WriteAllText(output,new JavaScriptSerializer().Serialize(result));form.Close();}
            };
            Application.Run(form);
            try{Directory.Delete(root,true);}catch{}
            return errors==0?0:1;
        }
    }
}
