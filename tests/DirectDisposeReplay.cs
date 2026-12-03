using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static class DirectDisposeReplay
    {
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            string output=Path.GetFullPath(args[Array.IndexOf(args,"--out")+1]);Directory.CreateDirectory(output);var results=new List<object>();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);int index=0;
            foreach(string flag in new[]{"--old","--new"}){string app=Path.GetFullPath(args[Array.IndexOf(args,flag)+1]);var assembly=Assembly.LoadFrom(app);Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(output,"settings"+(index++),"workspaces.json"));Type type=assembly.GetType("ProjectExplorer.ExplorerForm");var form=(Form)Activator.CreateInstance(type,new object[]{null,true});var timer=(Timer)type.GetField("timer",Flags).GetValue(form);int closed=0;form.FormClosed+=delegate{closed++;};bool before=timer.Enabled;form.Dispose();bool after=timer.Enabled;results.Add(new{app=app,formClosedEvents=closed,timerBefore=before,timerAfterDispose=after,disposed=form.IsDisposed,uiResources=type.GetProperty("UiResourcesDisposed",Flags)==null?null:type.GetProperty("UiResourcesDisposed",Flags).GetValue(form,null)});if(after){timer.Stop();timer.Dispose();Application.RemoveMessageFilter((IMessageFilter)type.GetField("filter",Flags).GetValue(form));((IDisposable)type.GetField("sidebarScroll",Flags).GetValue(form)).Dispose();((IDisposable)type.GetField("tips",Flags).GetValue(form)).Dispose();}}
            File.WriteAllText(Path.Combine(output,"261202_direct_dispose.json"),new JavaScriptSerializer().Serialize(new{desktop=IsolatedRunner.CurrentDesktopName(),records=results}));return 0;
        }
    }
}
