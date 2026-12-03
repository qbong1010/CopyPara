using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static class ResourceReplay
    {
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            int at=Array.IndexOf(args,"--app");return ResourceBench.Run(args,Assembly.LoadFrom(Path.GetFullPath(args[at+1])));
        }
    }
}
