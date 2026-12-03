using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // UI round 1 benchmark (adapted from the 4-pane split study's PerformanceReplay).
    // Loads one app EXE into a private-desktop process and records:
    //   start memory, folder first name paint, 4-pane splitter drop -> next UI
    //   message, and theme switch -> next UI message. Run A/B/B/A for ABBA.
    internal static class UiRoundBench
    {
        const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wp,IntPtr lp);
        static object Field(object o,string key){return o.GetType().GetField(key,Flags).GetValue(o);}
        static object Read(object o,string key){return o.GetType().GetProperty(key,Flags).GetValue(o,null);}
        static object Call(object o,string key,params object[] args){return o.GetType().GetMethod(key,Flags).Invoke(o,args);}
        static async Task Until(Func<bool> test){var t=Stopwatch.StartNew();while(!test()){if(t.ElapsedMilliseconds>10000)throw new TimeoutException();await Task.Delay(5);}}
        static readonly List<object> records=new List<object>();
        static string fixture,output,label;static Form form;
        static void Record(object row){records.Add(row);File.WriteAllText(output,new JavaScriptSerializer().Serialize(records));}
        // Time until a message posted right now is dispatched (everything queued ahead of it runs first).
        static Task<double> NextMessage(Stopwatch clock){var done=new TaskCompletionSource<double>();form.BeginInvoke((MethodInvoker)delegate{done.TrySetResult(clock.Elapsed.TotalMilliseconds);});return done.Task;}
        static async Task FirstPaint(int i,string folder)
        {
            Call(form,"CloseAllTabs");await Task.Delay(80);
            var watch=Stopwatch.StartNew();object host=Call(form,"AddTab",folder);object dark=Field(host,"dark");double paint=-1;string prefix=Path.GetFileName(folder)+"_";
            Action observer=delegate{if(paint>=0)return;object first=((IDictionary)Field(dark,"items"))[0];if(first!=null&&((string)Field(first,"Text")).StartsWith(prefix))paint=watch.Elapsed.TotalMilliseconds;};
            EventInfo ev=dark.GetType().GetEvent("NamesPainted",Flags);ev.GetAddMethod(true).Invoke(dark,new object[]{observer});
            try{await Until(()=>(string)Field(host,"LocationPath")==folder&&paint>=0);Record(new{label,kind="folder_first_paint",i,ms=paint});}
            finally{ev.GetRemoveMethod(true).Invoke(dark,new object[]{observer});}
        }
        static double Mouse(SplitContainer s,int msg,int x,int y){var w=Stopwatch.StartNew();SendMessage(s.Handle,msg,new IntPtr(msg==0x202?0:1),new IntPtr((y<<16)|x));return w.Elapsed.TotalMilliseconds;}
        static async Task SplitDrops()
        {
            Call(form,"SetPaneCount",4,true);
            for(int i=0;i<4;i++){Call(form,"SetActivePane",i,false);await Until(()=>Read(form,"ActiveHost")!=null&&(int)Field(Read(form,"ActiveHost"),"CompleteCount")>0);}
            await Task.Delay(400);var split=(SplitContainer)Field(form,"rootSplit");
            for(int i=0;i<20;i++)
            {
                await Task.Delay(150);int start=split.SplitterDistance,x=start+3,y=40,sign=i%2==0?1:-1;
                Mouse(split,0x201,x,y);for(int k=1;k<=5;k++){Mouse(split,0x200,x+sign*k*9,y);await Task.Delay(12);}
                var clock=Stopwatch.StartNew();double release=Mouse(split,0x202,x+sign*45,y);double next=await NextMessage(clock);
                Record(new{label,kind="split4_drop",i,release,next,moved=split.SplitterDistance-start});
            }
        }
        static async Task ThemeSwitch()
        {
            for(int i=0;i<12;i++)
            {
                await Task.Delay(200);string theme=i%2==0?"light":"dark";var clock=Stopwatch.StartNew();
                Call(form,"SetAppTheme",theme);double sync=clock.Elapsed.TotalMilliseconds;double next=await NextMessage(clock);
                Record(new{label,kind="theme_switch",i,theme,sync,next});
            }
        }
        static async Task Exercise()
        {
            string a=Path.Combine(fixture,"A");
            await Task.Delay(1500);GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            using(var p=Process.GetCurrentProcess()){p.Refresh();Record(new{label,kind="start_memory",privateMiB=p.PrivateMemorySize64/1048576.0,workingSetMiB=p.WorkingSet64/1048576.0,gdi=GetGuiResources(p.Handle,0),user=GetGuiResources(p.Handle,1)});}
            Call(form,"SetPaneCount",1,true);
            for(int i=0;i<15;i++)await FirstPaint(i,i%2==0?a:Path.Combine(fixture,"B"));
            await SplitDrops();await ThemeSwitch();
        }
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int flags);
        [STAThread] static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);
            if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            output=Path.GetFullPath(args[1]);fixture=Path.GetFullPath(args[2]);label=args[3];
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(Path.GetTempPath(),"ProjectExplorerUiBench",Guid.NewGuid().ToString("N"),"workspaces.json"));
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var type=Assembly.LoadFrom(Path.GetFullPath(args[0])).GetType("ProjectExplorer.ExplorerForm");
            form=(Form)Activator.CreateInstance(type,new object[]{Path.Combine(fixture,"A"),false});
            form.Size=new Size(1280,860);form.Location=new Point(25,25);int status=0;
            form.Shown+=async delegate{try{await Exercise();}catch(Exception e){Record(new{label,error=e.ToString()});status=1;}finally{form.Close();}};
            Application.Run(form);return status;
        }
    }
}
