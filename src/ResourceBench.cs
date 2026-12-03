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
    internal static class ResourceBench
    {
        [DllImport("user32.dll")]static extern uint GetGuiResources(IntPtr process,uint flags);
        static readonly BindingFlags Instance=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
        static Form form;static Type type;static string output,root;static int errors;static readonly List<object> rows=new List<object>();static Assembly target;
        static string Value(string[] a,string k){int n=Array.IndexOf(a,k);return n>=0&&n+1<a.Length?a[n+1]:null;}
        static object Call(string method,params object[] args){return type.GetMethod(method,Instance).Invoke(form,args);}
        static TabControl Tabs(int index){var pane=Call("Pane",index);return (TabControl)pane.GetType().GetField("Tabs",Instance).GetValue(pane);}
        static object Host(int index){var tabs=Tabs(index);return tabs.SelectedTab==null?null:tabs.SelectedTab.Tag;}
        static string Theme{get{var p=type.GetProperty("CurrentTheme",Instance);return p==null?"dark":(string)p.GetValue(form,null);}}
        static void Save(){File.WriteAllText(output,new JavaScriptSerializer().Serialize(new{binary=target.Location,nativeEntry=Assembly.GetExecutingAssembly()==target,desktop=IsolatedRunner.CurrentDesktopName(),items=240,network=false,logicalProcessors=Environment.ProcessorCount,errors=errors,rows=rows}));}
        static async Task Ready()
        {
            var watch=Stopwatch.StartNew();while(watch.ElapsedMilliseconds<10000)
            {bool ready=true;for(int i=0;i<4;i++){var h=Host(i);if(h!=null&&(int)h.GetType().GetField("CompleteCount").GetValue(h)==0)ready=false;}if(ready)return;await Task.Delay(80);}throw new TimeoutException("Fixture navigation");
        }
        static async Task Measure(string name,int cycle,int wait)
        {
            await Task.Delay(wait);using(var p=Process.GetCurrentProcess())
            {
                TimeSpan cpu=p.TotalProcessorTime;var watch=Stopwatch.StartNew();await Task.Delay(3000);p.Refresh();double core=(p.TotalProcessorTime-cpu).TotalMilliseconds/watch.Elapsed.TotalMilliseconds*100;
                int tabs=Enumerable.Range(0,4).Sum(i=>Tabs(i).TabCount);
                rows.Add(new{stage=name,cycle=cycle,theme=Theme,tabs=tabs,waitMs=wait,sampleMs=watch.Elapsed.TotalMilliseconds,privateMiB=p.PrivateMemorySize64/1048576.0,workingSetMiB=p.WorkingSet64/1048576.0,cpuOneCorePct=core,cpuMachinePct=core/Environment.ProcessorCount,handles=p.HandleCount,gdi=GetGuiResources(p.Handle,0),user=GetGuiResources(p.Handle,1),time=DateTimeOffset.Now.ToString("o")});Save();
            }
        }
        internal static int Run(string[] args,Assembly app)
        {
            if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            target=app;output=Path.GetFullPath(Value(args,"--out"));Directory.CreateDirectory(Path.GetDirectoryName(output));root=Path.Combine(Path.GetTempPath(),"ProjectExplorerResources",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(root,"settings.json"));
            for(int i=0;i<240;i++)File.WriteAllText(Path.Combine(root,i.ToString("D3")+"_한글_검토자료_리소스_측정_임시파일.txt"),"Disposable local benchmark fixture.");
            type=app.GetType("ProjectExplorer.ExplorerForm",true);form=(Form)Activator.CreateInstance(type,new object[]{root,false});form.Size=new Size(1280,860);
            Application.ThreadException+=delegate(object s,System.Threading.ThreadExceptionEventArgs e){errors++;rows.Add(new{error=e.Exception.ToString()});Save();form.Close();};
            form.Shown+=async delegate
            {
                try
                {
                    for(int cycle=1;cycle<=2;cycle++)
                    {
                        if(cycle>1){Call("CloseAllTabs");Call("SetPaneCount",1,false);Call("SetActivePane",0,false);Call("AddTab",root);}
                        await Ready();await Measure("1_panel_1_tab",cycle,1000);
                        Call("SetPaneCount",4,true);await Ready();await Measure("4_panels_4_tabs",cycle,1000);
                        int[] counts={3,3,2,2};for(int i=0;i<4;i++){Call("SetActivePane",i,false);while(Tabs(i).TabCount<counts[i]){Call("AddTab",root);await Ready();}}
                        await Measure("4_panels_10_tabs",cycle,1000);Call("CloseAllTabs");await Measure("closed_5s",cycle,5000);await Measure("closed_15s_more",cycle,15000);
                    }
                    Call("SetPaneCount",4,true);await Ready();var themeMethod=type.GetMethod("SetAppTheme",Instance);
                    for(int i=0;i<20;i++){Call("SetPaneCount",i%4+1,true);if(themeMethod!=null)themeMethod.Invoke(form,new object[]{i%2==0?"light":"dark"});await Task.Delay(40);if(i==9||i==19)await Measure("layout_theme_cycles_"+(i+1),0,1000);}
                    Call("CloseAllTabs");await Measure("final_closed_15s",0,15000);
                }
                catch(Exception ex){errors++;rows.Add(new{error=ex.ToString()});}
                finally{Save();form.Close();}
            };
            Application.Run(form);return errors==0?0:1;
        }
    }
}
