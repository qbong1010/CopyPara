using System;
using System.Collections.Generic;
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
    internal static class UndoCapabilityReplay
    {
        const BindingFlags F=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetProp(IntPtr h,string name);
        [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr h);
        [StructLayout(LayoutKind.Sequential)]struct InvokeInfo{public int Size,Mask;public IntPtr Owner,Verb,Parameters,Directory;public int Show,Hotkey;public IntPtr Icon;}
        static readonly List<object> rows=new List<object>();static string output;static Form form;
        static string Arg(string[] a,string key){return a[Array.IndexOf(a,key)+1];}
        static object Prop(object o,string n){return o.GetType().GetProperty(n,F).GetValue(o,null);}
        static object Call(object o,string n,params object[] a){return o.GetType().GetMethod(n,F).Invoke(o,a);}
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated-clipboard"))return ClipboardIsolation.Run(args);if(args.Contains("--isolated"))return IsolatedRunner.Run(args);
            if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            output=Path.GetFullPath(Arg(args,"--out"));Directory.CreateDirectory(output);bool privateClipboard=ClipboardIsolation.StationName().StartsWith("ProjectExplorerClipboard_");
            if(privateClipboard){string marker="Synthetic private clipboard "+Guid.NewGuid().ToString("N");Clipboard.SetText(marker);rows.Add(new{clipboardRoundtrip=Clipboard.GetText()==marker,station=ClipboardIsolation.StationName(),desktop=IsolatedRunner.CurrentDesktopName()});}
            string fixture=Path.Combine(output,"fixture");Directory.CreateDirectory(fixture);File.WriteAllText(Path.Combine(fixture,"synthetic.txt"),"Synthetic only.");Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(output,"settings.json"));
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);var assembly=Assembly.LoadFrom(Path.GetFullPath(Arg(args,"--app")));form=(Form)Activator.CreateInstance(assembly.GetType("ProjectExplorer.ExplorerForm"),new object[]{fixture,true});form.Location=new Point(30,30);
            int exit=0;form.Shown+=async delegate{try{
                object host=null;for(int i=0;i<200;i++){host=Prop(form,"ActiveHost");if(host!=null&&(bool)Prop(host,"CanInteract"))break;await Task.Delay(40);}if(host==null||!(bool)Prop(host,"CanInteract"))throw new Exception("Native browser not ready");Call(host,"SelectIndex",0,false);
                object view=Call(host,"View",typeof(IShellView).GUID);try{
                    foreach(uint flag in new[]{0u,1u})foreach(string id in new[]{"00000122-0000-0000-C000-000000000046","000214E4-0000-0000-C000-000000000046"}){object result=null;Guid iid=new Guid(id);int hr=((IShellView)view).GetItemObject(flag,ref iid,out result);rows.Add(new{flag=flag,iid=id,hr=hr,com=result!=null&&Marshal.IsComObject(result)});if(result!=null)Native.Release(result);}
                    IntPtr list=(IntPtr)Prop(host,"ListWindow"),viewWindow=(IntPtr)Call(host,"ViewWindow");rows.Add(new{listTarget=GetProp(list,"OleDropTargetInterface").ToInt64(),parentTarget=GetProp(GetParent(list),"OleDropTargetInterface").ToInt64(),viewTarget=GetProp(viewWindow,"OleDropTargetInterface").ToInt64(),list=list.ToInt64(),parent=GetParent(list).ToInt64(),view=viewWindow.ToInt64()});
                    object context;Guid menuId=typeof(IContextMenu).GUID;Native.Check(((IShellView)view).GetItemObject(1,ref menuId,out context));IntPtr menu=Native.CreatePopupMenu();try{var cm=(IContextMenu)context;int max=cm.QueryContextMenu(menu,0,1,0x7ffd,0);int cut=-1;for(int i=0;i<(max&65535);i++){IntPtr text=Marshal.AllocCoTaskMem(1024);try{Marshal.WriteInt16(text,0);int hr=cm.GetCommandString(new UIntPtr((uint)i),4,IntPtr.Zero,text,512);string verb=hr>=0?Marshal.PtrToStringUni(text):"";if(verb=="cut")cut=i;if(verb=="cut"||verb=="copy"||verb=="paste"||verb=="undo")rows.Add(new{command=i,verb=verb});}finally{Marshal.FreeCoTaskMem(text);}}
                        if(privateClipboard&&cut>=0){var invoke=new InvokeInfo{Size=Marshal.SizeOf(typeof(InvokeInfo)),Owner=form.Handle,Verb=new IntPtr(cut),Show=1};IntPtr p=Marshal.AllocCoTaskMem(invoke.Size);try{Marshal.StructureToPtr(invoke,p,false);Native.Check(cm.InvokeCommand(p));await Task.Delay(100);rows.Add(new{nativeCutFiles=Clipboard.ContainsFileDropList()?Clipboard.GetFileDropList().Cast<string>().ToArray():new string[0],station=ClipboardIsolation.StationName()});}finally{Marshal.FreeCoTaskMem(p);}}
                    }finally{Native.DestroyMenu(menu);Native.Release(context);}
                }finally{Native.Release(view);}
            }catch(Exception ex){exit=1;rows.Add(new{exception=ex.ToString()});}finally{File.WriteAllText(Path.Combine(output,"261202_undo_capabilities.json"),new JavaScriptSerializer().Serialize(new{privateClipboard=privateClipboard,rows=rows}));form.Close();}};Application.Run(form);return exit;
        }
    }
}
