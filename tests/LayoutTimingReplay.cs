using System;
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
    internal static class LayoutTimingReplay
    {
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
        delegate bool EnumProc(IntPtr h,IntPtr p);
        [DllImport("user32.dll")]static extern bool EnumThreadWindows(uint id,EnumProc callback,IntPtr p);
        [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
        [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
        static readonly BindingFlags instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static Form form;static Type type;static string output;static int errors;
        static readonly List<object> rows=new List<object>();static readonly List<double> gaps=new List<double>();static Stopwatch total=Stopwatch.StartNew();static double previous;
        static object Call(string name,params object[] args){return type.GetMethod(name,instance).Invoke(form,args);}
        static int Count{get{return (int)type.GetProperty("PaneCount",instance).GetValue(form,null);}}
        static object Host(int i){var p=Call("Pane",i);return p.GetType().GetProperty("ActiveHost",instance).GetValue(p,null);}
        static T Property<T>(object h,string name){return (T)h.GetType().GetProperty(name,instance).GetValue(h,null);}
        static int Completed(object h){return (int)h.GetType().GetField("CompleteCount").GetValue(h);}
        static IEnumerable<Control> Children(Control c){foreach(Control x in c.Controls){yield return x;foreach(var v in Children(x))yield return v;}}
        static async Task Wait(Func<bool> fn,int ms){var w=Stopwatch.StartNew();while(w.ElapsedMilliseconds<ms){if(fn())return;await Task.Delay(8);}throw new TimeoutException("Layout timing condition");}
        static void Click(Control c,Point p){PostMessage(c.Handle,0x201,new IntPtr(1),new IntPtr((p.Y<<16)|p.X));PostMessage(c.Handle,0x202,IntPtr.Zero,new IntPtr((p.Y<<16)|p.X));}
        sealed class PaintHook:NativeWindow,IDisposable
        {
            internal double First=-1;internal Stopwatch Watch;
            internal PaintHook(IntPtr h){AssignHandle(h);}
            protected override void WndProc(ref Message m){bool paint=m.Msg==15&&Watch!=null&&IsWindowVisible(Handle);base.WndProc(ref m);if(paint&&First<0)First=Watch.Elapsed.TotalMilliseconds;}
            public void Dispose(){ReleaseHandle();}
        }
        static async Task Replay(int next,int cycle,PaintHook[] hooks,PaintHook outer)
        {
            var button=Children(form).OfType<Button>().First(b=>(b.AccessibleName??"").StartsWith("분할"));Click(button,new Point(25,15));await Task.Delay(80);ContextMenuStrip menu=null;
            EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){var c=Control.FromHandle(h) as ContextMenuStrip;if(c!=null&&c.Visible)menu=c;return true;},IntPtr.Zero);if(menu==null)throw new Exception("Layout menu mouse open failed");
            var r=menu.Items[next-1].Bounds;var watch=Stopwatch.StartNew();foreach(var h in hooks){h.First=-1;h.Watch=watch;}outer.First=-1;outer.Watch=watch;
            int before=Count;Click(menu,new Point(r.Left+35,r.Top+r.Height/2));await Wait(()=>Count==next,8000);double applied=watch.Elapsed.TotalMilliseconds;
            await Wait(()=>hooks.Take(next).All(h=>h.First>=0),4000);
            bool same=Enumerable.Range(0,4).All(i=>Property<IntPtr>(Host(i),"ListWindow")==hooks[i].Handle);
            rows.Add(new{cycle=cycle,from=before,to=next,inputToLayoutMs=applied,firstUiPaintMs=outer.First,firstFilePaintMs=hooks.Take(next).Min(h=>h.First),allVisibleFilePaintMs=hooks.Take(next).Max(h=>h.First),sameNativeListHwnd=same,navigationCounts=Enumerable.Range(0,4).Select(i=>Completed(Host(i))).ToArray()});
            foreach(var h in hooks)h.Watch=null;outer.Watch=null;await Task.Delay(120);
        }
        static string Value(string[] a,string k){int n=Array.IndexOf(a,k);return n<0?null:a[n+1];}
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            output=Path.GetFullPath(Value(args,"--out"));Directory.CreateDirectory(Path.GetDirectoryName(output));string root=Path.Combine(Path.GetTempPath(),"LayoutTiming",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
            for(int i=0;i<240;i++)File.WriteAllText(Path.Combine(root,i.ToString("D3")+"_한글_분할_타이밍_임시자료.txt"),"Disposable layout fixture.");Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(root,"panels.json"));
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);var assembly=Assembly.LoadFrom(Path.GetFullPath(Value(args,"--app")));type=assembly.GetType("ProjectExplorer.ExplorerForm");form=(Form)Activator.CreateInstance(type,new object[]{root,false});form.Size=new Size(1280,860);form.Location=new Point(30,30);
            Application.ThreadException+=delegate(object s,System.Threading.ThreadExceptionEventArgs e){errors++;rows.Add(new{error=e.Exception.ToString()});form.Close();};
            form.Shown+=async delegate
            {
                var timer=new Timer{Interval=20};previous=total.Elapsed.TotalMilliseconds;timer.Tick+=delegate{double now=total.Elapsed.TotalMilliseconds;gaps.Add(now-previous);previous=now;};timer.Start();
                var hooks=new List<PaintHook>();PaintHook outer=null;
                try
                {
                    await Wait(()=>Host(0)!=null&&Completed(Host(0))>0,12000);Call("SetPaneCount",4,true);
                    for(int i=0;i<4;i++){int n=i;Call("SetActivePane",i,false);await Wait(()=>Host(n)!=null&&Completed(Host(n))>0&&Property<IntPtr>(Host(n),"ListWindow")!=IntPtr.Zero,12000);hooks.Add(new PaintHook(Property<IntPtr>(Host(i),"ListWindow")));}
                    outer=new PaintHook(form.Handle);await Task.Delay(400);
                    for(int cycle=1;cycle<=6;cycle++)foreach(int n in new[]{3,2,4})await Replay(n,cycle,hooks.ToArray(),outer);
                }
                catch(Exception ex){errors++;rows.Add(new{error=ex.ToString()});}
                finally{foreach(var h in hooks)h.Dispose();if(outer!=null)outer.Dispose();timer.Stop();timer.Dispose();File.WriteAllText(output,new JavaScriptSerializer().Serialize(new{app=assembly.Location,desktop=IsolatedRunner.CurrentDesktopName(),size="1280x860",items=240,osCache="warm, no flush",rows=rows,heartbeatMs=gaps,errors=errors,clock="Stopwatch; mouse message submission through native WM_PAINT completion; no compositor timestamp"}));form.Close();}
            };
            Application.Run(form);return errors==0?0:1;
        }
    }
}
