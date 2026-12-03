using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static class ManagedFailureReplay
    {
        [ThreadStatic]static bool logging;
        static readonly List<string> failures=new List<string>();static string output;
        static void Log(Exception exception){if(logging||output==null)return;logging=true;try{lock(failures){failures.Add(exception.ToString());if(failures.Count>24)failures.RemoveAt(0);File.WriteAllText(Path.Combine(output,"261202_first_chance.txt"),string.Join("\r\n-----\r\n",failures));}}catch{}finally{logging=false;}}
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            string app=Environment.GetEnvironmentVariable("PROJECT_EXPLORER_DIAG_APP");if(string.IsNullOrEmpty(app))return 3;var assembly=Assembly.LoadFrom(app);const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
            if(args.Contains("--settings-readback"))return (int)assembly.GetType("ProjectExplorer.Program").GetMethod("Main",flags).Invoke(null,new object[]{args});
            int at=Array.IndexOf(args,"--out");output=Path.GetFullPath(args[at+1]);Directory.CreateDirectory(output);Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(output,"settings","workspaces.json"));
            AppDomain.CurrentDomain.FirstChanceException+=delegate(object sender,System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e){Log(e.Exception);};
            AppDomain.CurrentDomain.UnhandledException+=delegate(object sender,UnhandledExceptionEventArgs e){try{File.WriteAllText(Path.Combine(output,"261202_unhandled.txt"),e.ExceptionObject.ToString());}catch{}};
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);assembly.GetType("ProjectExplorer.Palette").GetMethod("LoadPreference",flags).Invoke(null,null);return (int)assembly.GetType("ProjectExplorer.Probe").GetMethod("Run",flags).Invoke(null,new object[]{args});
        }
    }
}
