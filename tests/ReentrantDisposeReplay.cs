using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static class ReentrantDisposeReplay
    {
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static Assembly assembly;static Form form;static Control host;static bool requested,deferred,browseOnly;static int observedDepth;static string childClass="",failure="",output;static CreateHook hook;
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder name,int count);
        [ComVisible(true),ClassInterface(ClassInterfaceType.None)]sealed class BrowseSink:IExplorerBrowserEvents
        {
            public int OnNavigationPending(IntPtr pidl){if(!requested){int depth=(int)assembly.GetType("ProjectExplorer.ShellCallLifetime").GetProperty("Depth",Flags).GetValue(null,null);if(depth>0){requested=true;observedDepth=depth;childClass="IExplorerBrowserEvents.OnNavigationPending";form.Dispose();deferred=!form.IsDisposed;}}return 0;}
            public int OnViewCreated(object view){return 0;}public int OnNavigationComplete(IntPtr pidl){return 0;}public int OnNavigationFailed(IntPtr pidl){return 0;}
        }
        static BrowseSink browseSink;
        sealed class CreateHook:NativeWindow
        {
            internal CreateHook(IntPtr window){AssignHandle(window);}
            internal void Detach(){if(Handle!=IntPtr.Zero)ReleaseHandle();}
            protected override void WndProc(ref Message message){base.WndProc(ref message);if(message.Msg==0x210&&(message.WParam.ToInt64()&65535)==1&&!requested){int depth=(int)assembly.GetType("ProjectExplorer.ShellCallLifetime").GetProperty("Depth",Flags).GetValue(null,null);int requests=(int)host.GetType().GetField("NavigateRequests",Flags).GetValue(host);if(depth>0&&(!browseOnly||requests>0)){requested=true;observedDepth=depth;var name=new System.Text.StringBuilder(128);GetClassName(message.LParam,name,128);childClass=name.ToString();form.Dispose();deferred=!form.IsDisposed;}}if(message.Msg==0x82)Detach();}
        }
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            browseOnly=args.Contains("--during-browse");string app=Path.GetFullPath(args[Array.IndexOf(args,"--app")+1]);output=Path.GetFullPath(args[Array.IndexOf(args,"--out")+1]);Directory.CreateDirectory(output);string fixture=Path.Combine(output,"fixture");Directory.CreateDirectory(fixture);File.WriteAllText(Path.Combine(fixture,"synthetic.txt"),"Synthetic only");Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(output,"settings","workspaces.json"));assembly=Assembly.LoadFrom(app);Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);form=(Form)Activator.CreateInstance(assembly.GetType("ProjectExplorer.ExplorerForm"),new object[]{null,true});form.Location=new Point(20,20);
            var timeout=new Timer{Interval=10000};timeout.Tick+=delegate{failure="Native parent-create reentry was not observed before timeout";timeout.Stop();form.Close();};
            Application.ThreadException+=delegate(object sender,System.Threading.ThreadExceptionEventArgs e){failure=e.Exception.ToString();form.Close();};
            form.Shown+=delegate{host=(Control)Activator.CreateInstance(assembly.GetType("ProjectExplorer.ExplorerHost"));host.Dock=DockStyle.Fill;form.Controls.Add(host);host.BringToFront();hook=new CreateHook(host.Handle);timeout.Start();if(browseOnly){host.GetType().GetMethod("InitializeBrowser",Flags).Invoke(host,null);var browser=(IExplorerBrowser)host.GetType().GetField("browser",Flags).GetValue(host);browseSink=new BrowseSink();uint cookie;Native.Check(browser.Advise(browseSink,out cookie));}host.GetType().GetMethod("Navigate",Flags).Invoke(host,new object[]{fixture});};
            Application.Run(form);timeout.Stop();timeout.Dispose();if(hook!=null)hook.Detach();int browsers=(int)assembly.GetType("ProjectExplorer.ExplorerHost").GetField("LiveComBrowsers",Flags).GetValue(null);bool passed=requested&&observedDepth>0&&deferred&&form.IsDisposed&&browsers==0&&failure.Length==0;string hash;using(var sha=System.Security.Cryptography.SHA256.Create())using(var stream=File.OpenRead(app))hash=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");File.WriteAllText(Path.Combine(output,"261202_reentrant_dispose.json"),new JavaScriptSerializer().Serialize(new{app=app,sha256=hash,passed=passed,requested=requested,depth=observedDepth,childClass=childClass,deferred=deferred,formDisposed=form.IsDisposed,liveCom=browsers,failure=failure,desktop=IsolatedRunner.CurrentDesktopName(),level=browseOnly?"actual COM OnNavigationPending callback during BrowseToIDList; reentrant Form.Dispose":"actual native child-create during ExplorerBrowser Initialize; reentrant Form.Dispose"}));return passed?0:1;
        }
    }
}
