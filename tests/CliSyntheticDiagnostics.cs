using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
namespace ProjectExplorer
{
    internal static class CliSyntheticDiagnostics
    {
        const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
        static string app;
        static T Launch<T>(string provider){object launch=Activator.CreateInstance(typeof(T),true);typeof(T).GetField("Executable",Flags).SetValue(launch,app);typeof(T).GetField("Prefix",Flags).SetValue(launch,new[]{"--cli-fake",provider,""});return (T)launch;}
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            app=Path.GetFullPath(args[Array.IndexOf(args,"--app")+1]);string output=Path.GetFullPath(args[Array.IndexOf(args,"--out")+1]);var assembly=Assembly.LoadFrom(app);Type cli=assembly.GetType("ProjectExplorer.SubscriptionCli");var field=cli.GetField("ProbeLauncher",Flags);var factory=typeof(CliSyntheticDiagnostics).GetMethod("Launch",Flags).MakeGenericMethod(field.FieldType.GetGenericArguments()[1]);field.SetValue(null,Delegate.CreateDelegate(field.FieldType,factory));string raw=output+".synthetic.raw.json";
            try{int exit=(int)assembly.GetType("ProjectExplorer.SubscriptionProbe").GetMethod("Diagnostics",Flags).Invoke(null,new object[]{raw});if(exit!=0)return exit;var serializer=new JavaScriptSerializer();using(var stream=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var writer=new StreamWriter(stream,new System.Text.UTF8Encoding(false)))writer.Write(serializer.Serialize(new{synthetic=true,accountAccess=false,serviceAccess=false,desktop=IsolatedRunner.CurrentDesktopName(),data=serializer.DeserializeObject(File.ReadAllText(raw))}));return 0;}finally{field.SetValue(null,null);}
        }
    }
}
