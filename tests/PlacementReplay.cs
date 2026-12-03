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
    internal static class PlacementReplay
    {
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int command);
        static string output;static int errors,bad;static Form form;static bool expectedBug,osFrame;
        static readonly List<object> records=new List<object>();
        static string Value(string[] a,string key){int n=Array.IndexOf(a,key);return n>=0&&n+1<a.Length?a[n+1]:null;}
        static IEnumerable<Control> Children(Control c){foreach(Control child in c.Controls){yield return child;foreach(var nested in Children(child))yield return nested;}}
        static void Save(){File.WriteAllText(output,new JavaScriptSerializer().Serialize(new{desktop=IsolatedRunner.CurrentDesktopName(),expectedBug=expectedBug,osFrame=osFrame,badGeometry=bad,exceptions=errors,records=records}));}
        static void Check(string name,bool passed,object detail){records.Add(new{name=name,passed=passed,detail=detail});Save();}
        static Rectangle Rect(WindowSnapshot.RECT r){return Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);}
        static void Sample(string name,Screen target,bool normalSize=false,Size size=new Size())
        {
            WindowSnapshot.ExactWindow=form.Handle;
            var data=WindowSnapshot.Read(Process.GetCurrentProcess().Id);var r=Rect((WindowSnapshot.RECT)data["extendedFrame"]);if(r.Width<1)r=Rect((WindowSnapshot.RECT)data["rect"]);
            Rectangle work=target==null?Screen.FromRectangle(r).WorkingArea:target.WorkingArea;int tolerance=osFrame?12:2;
            bool inside=r.Left>=work.Left-tolerance&&r.Top>=work.Top-tolerance&&r.Right<=work.Right+tolerance&&r.Bottom<=work.Bottom+tolerance;
            bool visible=(bool)data["visible"]&&!(bool)data["iconic"]&&(uint)data["cloaked"]==0;
            bool sized=!normalSize||Math.Abs(form.Width-size.Width)<=2&&Math.Abs(form.Height-size.Height)<=2;
            if(!inside||!visible||!sized)bad++;Check(name,inside&&visible&&sized,new{work=work,inside=inside,visible=visible,sizeCorrect=sized,snapshot=data});
        }
        static async Task Click(Button b){Point p=new Point(b.Width/2,b.Height/2);PostMessage(b.Handle,0x201,new IntPtr(1),new IntPtr((p.Y<<16)|p.X));PostMessage(b.Handle,0x202,IntPtr.Zero,new IntPtr((p.Y<<16)|p.X));await Task.Delay(200);}
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);
            if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            output=Path.GetFullPath(Value(args,"--out"));Directory.CreateDirectory(Path.GetDirectoryName(output));expectedBug=args.Contains("--expect-bug");osFrame=args.Contains("--os-frame");
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(Path.GetTempPath(),"PlacementReplay",Guid.NewGuid().ToString("N"),"panels.json"));
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException+=delegate(object s,System.Threading.ThreadExceptionEventArgs e){errors++;Check("UI_EXCEPTION",false,e.Exception.ToString());};
            var assembly=Assembly.LoadFrom(Path.GetFullPath(Value(args,"--app")));Type type=assembly.GetType("ProjectExplorer.ExplorerForm",true);
            string root=Path.Combine(Path.GetTempPath(),"PlacementReplay",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);File.WriteAllText(Path.Combine(root,"임시_창_복원_검증.txt"),"Disposable placement fixture.");
            // Same normal constructor as Program.Main; no offscreen/background probe flag.
            form=(Form)Activator.CreateInstance(type,new object[]{root,false});
            form.Shown+=async delegate
            {
                var pulse=new Timer{Interval=30};int heartbeats=0;pulse.Tick+=delegate{heartbeats++;};pulse.Start();
                try
                {
                    WindowSnapshot.ExactWindow=form.Handle;await Task.Delay(800);Sample("normal_start_no_geometry_override",null);int before=heartbeats;await Task.Delay(240);Check("startup_message_pump_alive",heartbeats-before>=3,new{ticks=heartbeats-before});
                    foreach(Screen screen in Screen.AllScreens)
                    {
                        if(form.WindowState!=FormWindowState.Normal){form.WindowState=FormWindowState.Normal;await Task.Delay(120);}
                        Rectangle w=screen.WorkingArea;Size size=new Size(Math.Min(1180,w.Width-32),Math.Min(754,w.Height-32));form.StartPosition=FormStartPosition.Manual;form.Bounds=new Rectangle(w.Left+(w.Width-size.Width)/2,w.Top+(w.Height-size.Height)/2,size.Width,size.Height);await Task.Delay(120);Sample("normal_on_"+screen.DeviceName,screen,true,size);
                        if(osFrame)SendMessage(form.Handle,0x112,new IntPtr(0xF030),IntPtr.Zero);else await Click(Children(form).OfType<Button>().First(b=>b.AccessibleName=="최대화 또는 이전 크기"));
                        await Task.Delay(100);Sample("caption_or_os_maximize_"+screen.DeviceName,screen);
                        SendMessage(form.Handle,0x112,new IntPtr(0xF020),IntPtr.Zero);await Task.Delay(100);Check("max_to_minimized_"+screen.DeviceName,WindowSnapshot.Read(Process.GetCurrentProcess().Id)["iconic"].Equals(true),form.WindowState.ToString());
                        SendMessage(form.Handle,0x112,new IntPtr(0xF120),IntPtr.Zero);await Task.Delay(160);Sample("taskbar_sc_restore_max_"+screen.DeviceName,screen);
                        if(form.WindowState==FormWindowState.Maximized)
                        {if(osFrame)SendMessage(form.Handle,0x112,new IntPtr(0xF120),IntPtr.Zero);else await Click(Children(form).OfType<Button>().First(b=>b.AccessibleName=="최대화 또는 이전 크기"));}
                        await Task.Delay(100);Sample("restore_normal_"+screen.DeviceName,screen,true,size);
                        SendMessage(form.Handle,0x112,new IntPtr(0xF020),IntPtr.Zero);await Task.Delay(80);ShowWindow(form.Handle,9);await Task.Delay(160);Sample("taskbar_show_restore_normal_"+screen.DeviceName,screen,true,size);
                        SendMessage(form.Handle,0x112,new IntPtr(0xF030),IntPtr.Zero);await Task.Delay(100);Sample("system_maximize_"+screen.DeviceName,screen);
                        ShowWindow(form.Handle,6);await Task.Delay(80);ShowWindow(form.Handle,9);await Task.Delay(140);Sample("taskbar_show_restore_max_"+screen.DeviceName,screen);
                    }
                }
                catch(Exception ex){errors++;Check("HARNESS_EXCEPTION",false,ex.ToString());}
                finally{pulse.Stop();pulse.Dispose();form.Close();}
            };
            Application.Run(form);Save();return errors==0&&(expectedBug?bad>0:bad==0)?0:1;
        }
    }
}
