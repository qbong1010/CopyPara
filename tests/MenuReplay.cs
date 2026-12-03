using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static class MenuReplay
    {
        delegate bool EnumProc(IntPtr h,IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint id,EnumProc callback,IntPtr data);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint msg,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr process,uint flags);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
        [DllImport("user32.dll")]static extern bool GetKeyboardState(byte[] state);
        [DllImport("user32.dll")]static extern bool SetKeyboardState(byte[] state);
        static readonly List<string> log=new List<string>();
        static string output;
        static int errors;
        static IntPtr lastMenuWindow;
        static byte[] originalKeys;
        static string Value(string[] a,string k) {int n=Array.IndexOf(a,k);return n>=0&&n+1<a.Length?a[n+1]:null;}
        static void Log(string s) {log.Add(DateTime.Now.ToString("HH:mm:ss.fff")+" "+s);File.WriteAllLines(output,log.ToArray());}
        static IEnumerable<Control> Children(Control c) {foreach(Control child in c.Controls) {yield return child;foreach(var nested in Children(child))yield return nested;}}
        static void Click(Control c,Point p) {PostMessage(c.Handle,0x200,IntPtr.Zero,new IntPtr((p.Y<<16)|(p.X&65535)));PostMessage(c.Handle,0x201,new IntPtr(1),new IntPtr((p.Y<<16)|(p.X&65535)));PostMessage(c.Handle,0x202,IntPtr.Zero,new IntPtr((p.Y<<16)|(p.X&65535)));}
        static ContextMenuStrip Menu()
        {
            ContextMenuStrip menu=null;
            EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p) {var c=Control.FromHandle(h) as ContextMenuStrip;if(c!=null&&c.Visible)menu=c;return true;},IntPtr.Zero);
            if(menu!=null)lastMenuWindow=menu.Handle;return menu;
        }
        [STAThread] static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);
            output=Path.GetFullPath(Value(args,"--out"));Directory.CreateDirectory(Path.GetDirectoryName(output));
            if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_",StringComparison.Ordinal))return 2;
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(Path.GetTempPath(),"MenuReplay",Guid.NewGuid().ToString("N"),"panels.json"));
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException+=delegate(object s,System.Threading.ThreadExceptionEventArgs e){errors++;Log("EXCEPTION "+e.Exception);};
            var assembly=Assembly.LoadFrom(Path.GetFullPath(Value(args,"--app"))); if(args.Contains("--light"))assembly.GetType("ProjectExplorer.Palette").GetMethod("SetTheme",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{"light"});
            bool dropSmoke=args.Contains("--drop-target-smoke");var type=assembly.GetType(dropSmoke?"ProjectExplorer.DropTarget":"ProjectExplorer.ExplorerForm",true);
            if(args.Contains("--namespace-path-check"))
            {
                var flags=BindingFlags.NonPublic|BindingFlags.Static;
                bool demo=(bool)type.GetMethod("IsDemo",flags).Invoke(null,new object[]{"shell:AppsFolder"});
                string display=(string)type.GetMethod("ShortName",flags).Invoke(null,new object[]{"::{4234D49B-0245-4DF3-B780-3893943456E1}"});
                if(demo||string.IsNullOrEmpty(display))return 3;Log("NAMESPACE_PARSING_NAME_GUARDS PASS");
            }
            string fixture=Path.GetFullPath(Value(args,"--fixture")??Path.Combine(Path.GetTempPath(),"MenuReplay",Guid.NewGuid().ToString("N")));Directory.CreateDirectory(fixture);if(Value(args,"--fixture")==null)File.WriteAllText(Path.Combine(fixture,"temporary.txt"),"Disposable menu test.");
            if(args.Contains("--restored-key-smoke"))
            {
                for(int i=0;i<240;i++)File.WriteAllText(Path.Combine(fixture,i.ToString("D3")+"_name.txt"),"Disposable restored key fixture.");
                string settings=Environment.GetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS");Directory.CreateDirectory(Path.GetDirectoryName(settings));
                var saved=new{Version=2,Theme="dark",ActiveId="restore",Projects=new[]{new{Id="restore",Name="Restore key test",Count=1,ActivePane=0,Selected=new[]{0,-1,-1,-1},Tabs=new object[]{new object[]{new{Path=fixture,View=4,HasViewState=true,History=new[]{fixture},HistoryIndex=0,Selection=new[]{Path.Combine(fixture,"017_name.txt")},ScrollX=0,ScrollY=17}},new object[0],new object[0],new object[0]}}}};
                File.WriteAllText(settings,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(saved));
            }
            var form=dropSmoke?(Form)Activator.CreateInstance(type):(Form)Activator.CreateInstance(type,new object[]{fixture,true});
            if(dropSmoke){form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;}
            form.Location=new Point(30,30);
            if(args.Contains("--capture-only"))form.Size=new Size(1280,860);
            form.Shown+=async delegate
            {
                try
                {
                    await Task.Delay(700);Log("DESKTOP "+IsolatedRunner.CurrentDesktopName());
                    if(args.Contains("--release-hwnd-smoke"))
                    {
                        var flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;var tracked=new List<Tuple<Control,IntPtr,IntPtr>>();
                        for(int project=0;project<3;project++)
                        {
                            if(project>0)type.GetMethod("CreateProject",flags).Invoke(form,new object[]{"Native release "+project,fixture,Color.SteelBlue.ToArgb()});
                            type.GetMethod("SetPaneCount",flags).Invoke(form,new object[]{4,true});
                            for(int paneIndex=0;paneIndex<4;paneIndex++)
                            {
                                type.GetMethod("SetActivePane",flags).Invoke(form,new object[]{paneIndex,false});object host=null;var wait=Stopwatch.StartNew();
                                while(wait.ElapsedMilliseconds<10000){host=type.GetProperty("ActiveHost").GetValue(form,null);if(host!=null&&(int)host.GetType().GetField("CompleteCount").GetValue(host)>0&&(IntPtr)host.GetType().GetProperty("ListWindow",flags).GetValue(host,null)!=IntPtr.Zero)break;await Task.Delay(40);}
                                if(host==null||(int)host.GetType().GetField("CompleteCount").GetValue(host)==0)throw new TimeoutException("Native release setup");
                                tracked.Add(Tuple.Create((Control)host,(IntPtr)host.GetType().GetMethod("ViewWindow").Invoke(host,null),(IntPtr)host.GetType().GetProperty("ListWindow",flags).GetValue(host,null)));
                            }
                        }
                        var readiness=Stopwatch.StartNew();while(readiness.ElapsedMilliseconds<10000&&tracked.Any(t=>!(bool)t.Item1.GetType().GetProperty("CanInteract",flags).GetValue(t.Item1,null)))await Task.Delay(40);
                        Log("RECLAIM_GUARDS mouse="+Control.MouseButtons+" otherVisible="+Application.OpenForms.Cast<Form>().Count(f=>f!=form&&f.Visible)+" busy="+tracked.Count(t=>(bool)t.Item1.GetType().GetProperty("IsBusy",flags).GetValue(t.Item1,null))+" edit="+tracked.Count(t=>(bool)t.Item1.GetType().GetProperty("HasEditWindow",flags).GetValue(t.Item1,null)));
                        // A non-input private desktop can inherit a pressed button.
                        // Neutralize only this test thread's virtual mouse keys, not
                        // the person's pointer or global physical input state.
                        var beforeSweep=new byte[256];GetKeyboardState(beforeSweep);var sweepKeys=(byte[])beforeSweep.Clone();foreach(int vk in new[]{1,2,4,5,6})sweepKeys[vk]=0;SetKeyboardState(sweepKeys);int released;
                        try{type.GetMethod("AdvanceWorkspaceClock",flags).Invoke(form,new object[]{1200.0});released=(int)type.GetMethod("SweepWorkspaces",flags).Invoke(form,null);}finally{SetKeyboardState(beforeSweep);}
                        bool gone=tracked.Take(8).All(t=>t.Item1.IsDisposed&&!Native.IsWindow(t.Item2)&&!Native.IsWindow(t.Item3));bool current=tracked.Skip(8).All(t=>!t.Item1.IsDisposed&&Native.IsWindow(t.Item2)&&Native.IsWindow(t.Item3));
                        int live=(int)assembly.GetType("ProjectExplorer.ExplorerHost").GetField("LiveComBrowsers",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);Log("NATIVE_RELEASE released="+released+" oldViewAndListHwndDestroyed="+gone+" currentProtected="+current+" liveCom="+live);if(released!=8||!gone||!current||live!=4)throw new Exception("Real native view HWND release check failed");Log("NATIVE_RELEASE_HANDLES PASS");return;
                    }
                    if(args.Contains("--restored-key-smoke"))
                    {
                        object host=type.GetProperty("ActiveHost").GetValue(form,null);host.GetType().GetMethod("FocusView").Invoke(host,null);IntPtr list=(IntPtr)host.GetType().GetProperty("ListWindow",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(host,null);
                        PostMessage(list,0x100,new IntPtr((int)Keys.F2),new IntPtr(1));PostMessage(list,0x101,new IntPtr((int)Keys.F2),new IntPtr(unchecked((int)0xC0000001)));await Task.Delay(250);
                        IntPtr edit=Native.FindWindowEx(list,IntPtr.Zero,"Edit",null);if(edit==IntPtr.Zero)throw new Exception("Restored F2 did not enter native rename");var name=new System.Text.StringBuilder(512);Native.GetWindowText(edit,name,512);Log("RESTORED_F2_EDIT "+name);if(!name.ToString().StartsWith("017_name",StringComparison.Ordinal))throw new Exception("Restored F2 targeted a different file");PostMessage(edit,0x100,new IntPtr((int)Keys.Escape),new IntPtr(1));PostMessage(edit,0x101,new IntPtr((int)Keys.Escape),new IntPtr(unchecked((int)0xC0000001)));await Task.Delay(100);Log("RESTORED_SELECTION_F2_TARGET PASS");return;
                    }
                    if(dropSmoke)
                    {
                        if(form.FormBorderStyle!=FormBorderStyle.None)throw new Exception("Drop target retained a classic caption");
                        var max=Children(form).OfType<Button>().First(b=>b.AccessibleName=="최대화 또는 이전 크기");Size size=form.Size;
                        Click(max,new Point(15,12));await Task.Delay(100);if(form.WindowState!=FormWindowState.Maximized)throw new Exception("Drop maximize failed");
                        Click(max,new Point(15,12));await Task.Delay(100);if(form.WindowState!=FormWindowState.Normal||form.Size!=size)throw new Exception("Drop restore failed");
                        using(var bitmap=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(bitmap)){IntPtr dc=g.GetHdc();try{PrintWindow(form.Handle,dc,0);}finally{g.ReleaseHdc(dc);}bitmap.Save(Value(args,"--capture-png"));}
                        Log("DROP_DARK_UI_AND_MAXIMIZE_RESTORE PASS");return;
                    }
                    if(args.Contains("--capture-only"))
                    {
                        object host=type.GetProperty("ActiveHost").GetValue(form,null);
                        host.GetType().GetMethod("SelectIndex").Invoke(host,new object[]{1,false});host.GetType().GetMethod("FocusView").Invoke(host,null);
                        IntPtr list=IntPtr.Zero;
                        Native.EnumChildWindows(((Control)host).Handle,delegate(IntPtr h,IntPtr data){var text=new System.Text.StringBuilder(128);Native.GetClassName(h,text,128);if(text.ToString()=="SysListView32")list=h;return true;},IntPtr.Zero);
                        Native.SendMessage(list,0x101E,IntPtr.Zero,new IntPtr(720));
                        await Task.Delay(600);
                        using(var bitmap=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(bitmap)){IntPtr dc=g.GetHdc();try{PrintWindow(form.Handle,dc,0);}finally{g.ReleaseHdc(dc);}bitmap.Save(Value(args,"--capture-png"));}
                        Log("CAPTURE "+fixture);return;
                    }
                    if(args.Contains("--editor-smoke"))
                    {
                        object pane=type.GetMethod("Pane",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,new object[]{0});
                        var configure=(Control)pane.GetType().GetField("Configure",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(pane);
                        Click(configure,new Point(12,12));await Task.Delay(150);
                        var editor=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Text=="패널 이름과 색");
                        if(editor==null||editor.FormBorderStyle!=FormBorderStyle.None)throw new Exception("Panel editor did not open");
                        if(args.Contains("--light")&&!Children(editor).Any(c=>c is Panel&&c.BackColor==Color.White))throw new Exception("Panel editor did not use light palette");
                        using(var bitmap=new Bitmap(editor.Width,editor.Height))using(var g=Graphics.FromImage(bitmap)){IntPtr dc=g.GetHdc();try{PrintWindow(editor.Handle,dc,0);}finally{g.ReleaseHdc(dc);}bitmap.Save(Value(args,"--capture-png"));}
                        var save=Children(editor).OfType<Button>().First(b=>b.Text=="저장");Click(save,new Point(25,15));await Task.Delay(100);
                        if(!editor.IsDisposed)throw new Exception("Editor save did not close");Log("LIGHT_PANEL_EDITOR_ACTUAL_CLICK_CAPTURE_SAVE PASS");return;
                    }
                    using(var p=Process.GetCurrentProcess())Log("BEFORE handles="+p.HandleCount+" GDI="+GetGuiResources(p.Handle,0)+" USER="+GetGuiResources(p.Handle,1));
                    int rounds=args.Contains("--single")?1:6;
                    int first=Value(args,"--target")==null?1:int.Parse(Value(args,"--target"));int last=Value(args,"--target")==null?4:first;
                    for(int round=0;round<rounds&&errors==0;round++)for(int target=first;target<=last&&errors==0;target++)
                    {
                        var button=Children(form).OfType<Button>().First(b=>(b.AccessibleName??"").StartsWith("분할"));
                        Click(button,new Point(button.Width/2,button.Height/2));await Task.Delay(100);
                        var menu=Menu();if(menu==null)throw new Exception("Mouse click did not open layout menu");
                        IntPtr hwnd=menu.Handle;Rectangle r=menu.Items[target-1].Bounds;
                        Log("CLICK round="+round+" target="+target+" menu="+hwnd);
                        Click(menu,new Point(r.Left+Math.Max(15,r.Width/2),r.Top+r.Height/2));
                        var settled=Stopwatch.StartNew();int count;
                        do{await Task.Delay(40);count=(int)type.GetProperty("PaneCount",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form,null);}while(count!=target&&errors==0&&settled.ElapsedMilliseconds<8000);
                        Log("RESULT count="+count+" waitMs="+settled.ElapsedMilliseconds+" disposed="+menu.IsDisposed+" visible="+(!menu.IsDisposed&&menu.Visible));
                        if(count!=target)throw new Exception("Wrong panel count after real menu mouse-up");
                        if(round==0&&target==4)using(var p=Process.GetCurrentProcess())Log("WARM handles="+p.HandleCount+" GDI="+GetGuiResources(p.Handle,0)+" USER="+GetGuiResources(p.Handle,1));
                    }
                    if(!args.Contains("--single")&&errors==0)
                    {
                        var button=Children(form).OfType<Button>().First(b=>(b.AccessibleName??"").StartsWith("분할"));
                        Click(button,new Point(20,15));await Task.Delay(100);var menu=Menu();
                        PostMessage(menu.Handle,0x100,new IntPtr((int)Keys.Escape),IntPtr.Zero);PostMessage(menu.Handle,0x101,new IntPtr((int)Keys.Escape),IntPtr.Zero);await Task.Delay(100);Log("ESC closed="+(!menu.Visible));if(menu.Visible)throw new Exception("Escape did not close menu");
                        Click(button,new Point(20,15));await Task.Delay(100);menu=Menu();
                        PostMessage(menu.Handle,0x100,new IntPtr((int)Keys.Home),IntPtr.Zero);PostMessage(menu.Handle,0x100,new IntPtr((int)Keys.Down),IntPtr.Zero);PostMessage(menu.Handle,0x100,new IntPtr((int)Keys.Enter),IntPtr.Zero);await Task.Delay(200);int keyboard=(int)type.GetProperty("PaneCount",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form,null);Log("KEYBOARD count="+keyboard);if(keyboard!=2)throw new Exception("Keyboard menu selection did not apply");
                        Click(button,new Point(20,15));await Task.Delay(100);menu=Menu();Click(form,new Point(8,8));await Task.Delay(100);Log("OUTSIDE closed="+(!menu.Visible));if(menu.Visible)throw new Exception("Outside click did not close menu");
                        using(var p=Process.GetCurrentProcess())Log("AFTER handles="+p.HandleCount+" GDI="+GetGuiResources(p.Handle,0)+" USER="+GetGuiResources(p.Handle,1));
                        Click(button,new Point(20,15));await Task.Delay(100);Log("CLOSE_WITH_OPEN_MENU");
                        originalKeys=new byte[256];GetKeyboardState(originalKeys);var keys=(byte[])originalKeys.Clone();keys[(int)Keys.Menu]=0x80;SetKeyboardState(keys);
                        menu=Menu();PostMessage(menu.Handle,0x104,new IntPtr((int)Keys.F4),new IntPtr(0x203E0001));PostMessage(menu.Handle,0x105,new IntPtr((int)Keys.F4),new IntPtr(unchecked((int)0xE03E0001)));Log("ALT_F4_CLOSE_POSTED thread-local key state only");await Task.Delay(300);
                        if(!form.IsDisposed)throw new Exception("Alt+F4 did not close the owner with menu open");
                    }
                }
                catch(Exception ex){errors++;Log("FAIL "+ex);}
                finally{form.Close();}
            };
            Application.Run(form);if(originalKeys!=null)SetKeyboardState(originalKeys);if(lastMenuWindow!=IntPtr.Zero){bool alive=Native.IsWindow(lastMenuWindow);Log("MENU_HWND_AFTER_CLOSE alive="+alive);if(alive)errors++;}Log("DONE errors="+errors);return errors==0?0:1;
        }
    }
}
