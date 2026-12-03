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
    internal static class FeedbackUiReplay
    {
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
        static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        static readonly List<object> records=new List<object>();static Form form;static string output;static int failures;
        static string Arg(string[] a,string f){int i=Array.IndexOf(a,f);return i<0?null:a[i+1];}
        static object Call(object target,string name,params object[] args){return target.GetType().GetMethod(name,Flags,null,args.Select(x=>x.GetType()).ToArray(),null).Invoke(target,args);}
        static T Field<T>(object target,string name){return (T)target.GetType().GetField(name,Flags).GetValue(target);}
        static object Overlay(){return form.GetType().GetProperty("ProductOverlay",Flags).GetValue(form,null);}
        static void Check(string name,bool ok,object detail){records.Add(new{name=name,passed=ok,detail=detail});if(!ok)failures++;}
        static async Task Key(Control target,Keys key){target.Focus();PostMessage(target.Handle,0x100,new IntPtr((int)key),new IntPtr(1));PostMessage(target.Handle,0x101,new IntPtr((int)key),IntPtr.Zero);await Task.Delay(100);}
        static void Capture(string label){using(var bmp=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(bmp)){IntPtr dc=g.GetHdc();try{Native.PrintWindow(form.Handle,dc,0);}finally{g.ReleaseHdc(dc);}bmp.Save(Path.Combine(output,"261202_피드백_"+label+".png"));}}
        [StructLayout(LayoutKind.Sequential)]struct ComboInfo{public int Size;public RECT Item,Button;public int State;public IntPtr Combo,Edit,List;}
        [DllImport("user32.dll")]static extern bool GetComboBoxInfo(IntPtr combo,ref ComboInfo info);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out RECT rect);
        [DllImport("user32.dll")]static extern bool EnumThreadWindows(uint thread,Native.EnumWindowProc callback,IntPtr data);
        [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
        static void CapturePopup(ComboBox models,string name){var info=new ComboInfo{Size=Marshal.SizeOf(typeof(ComboInfo))};RECT r;if(!GetComboBoxInfo(models.Handle,ref info)||!GetWindowRect(info.List,out r))throw new Exception("Owned model popup unavailable");using(var b=new Bitmap(r.Right-r.Left,r.Bottom-r.Top))using(var g=Graphics.FromImage(b)){var dc=g.GetHdc();try{Native.PrintWindow(info.List,dc,0);}finally{g.ReleaseHdc(dc);}b.Save(Path.Combine(output,"261202_피드백_"+name+".png"));}}
        static async Task Mouse(Control c,Point p){IntPtr at=new IntPtr((p.Y<<16)|(p.X&65535));Native.SendMessage(c.Handle,0x200,IntPtr.Zero,at);Native.SendMessage(c.Handle,0x201,new IntPtr(1),at);Native.SendMessage(c.Handle,0x202,IntPtr.Zero,at);await Task.Delay(100);}
        static System.Collections.Generic.IEnumerable<Control> Children(Control c){foreach(Control child in c.Controls){yield return child;foreach(var d in Children(child))yield return d;}}
        static async Task ResourceMenu(){var button=Children(form).OfType<Button>().First(b=>b.AccessibleName=="프로젝트 만들기, 이름과 색, 제거 및 복원");await Mouse(button,new Point(28,15));ContextMenuStrip menu=null;EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){var candidate=Control.FromHandle(h) as ContextMenuStrip;if(candidate!=null&&candidate.Visible)menu=candidate;return true;},IntPtr.Zero);if(menu==null)throw new Exception("Actual project menu did not open");var item=menu.Items.Cast<ToolStripItem>().First(i=>i.Text=="리소스 모니터…");await Mouse(menu,new Point(item.Bounds.Left+45,item.Bounds.Top+item.Height/2));var monitor=(Form)form.GetType().GetProperty("ResourceMonitor",Flags).GetValue(form,null);Check("resource_actual_menu",monitor!=null&&monitor.Visible,"actual project menu down/up");var rows=Field<TextBox>(monitor,"rows");var definitions=Field<Label>(monitor,"definitions");var details=Field<CheckBox>(monitor,"details");Check("resource_default_concise",!rows.Text.Contains("HWND")&&!details.Checked,"handle detail hidden by default");Check("resource_definitions_always_visible",definitions.Visible&&definitions.Bottom<=rows.Parent.Top&&definitions.Text.Contains("\uC2DC\uC2A4\uD15C \uC804\uCCB4 \uBB3C\uB9AC")&&definitions.Text.Contains("\uD0ED \uCE90\uC2DC \uD569\uACC4 \uB300\uBE44"),definitions.Text);foreach(string theme in new[]{"light","dark"}){Call(form,"SetAppTheme",theme);using(var b=new Bitmap(monitor.Width,monitor.Height))using(var g=Graphics.FromImage(b)){var dc=g.GetHdc();try{Native.PrintWindow(monitor.Handle,dc,0);}finally{g.ReleaseHdc(dc);}b.Save(Path.Combine(output,"261202_\uD53C\uB4DC\uBC31_\uB9AC\uC18C\uC2A4_\uAC04\uACB0\uD55C\uC815\uC758_"+theme+".png"));}}await Key(details,Keys.Space);Check("resource_explicit_details",details.Checked&&rows.Text.Contains("HWND 0x"),"actual Space enables optional native handle detail");await Key(monitor,Keys.Escape);Check("resource_actual_escape",monitor.IsDisposed,"owned resource timer/window closed");}
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            output=Path.GetFullPath(Arg(args,"--out"));Directory.CreateDirectory(output);string fixture=Path.Combine(Path.GetTempPath(),"FeedbackUiReplay",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(fixture);File.WriteAllText(Path.Combine(fixture,"합성.txt"),"Synthetic fixture only.");
            string settings=Path.Combine(output,"261202_synthetic_settings.json");Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",settings);File.WriteAllText(settings,new JavaScriptSerializer().Serialize(new{Version=3,Projects=new[]{new{Name="합성 · 구독 CLI UI",Count=1,Tabs=new object[]{new[]{new{Path=fixture}},new object[0],new object[0],new object[0]},Management=new{Roots=new[]{fixture},AiProvider="ollama"}}}}));
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);var assembly=Assembly.LoadFrom(Path.GetFullPath(Arg(args,"--app")));form=(Form)Activator.CreateInstance(assembly.GetType("ProjectExplorer.ExplorerForm"),new object[]{fixture,true});form.Location=new Point(30,30);form.Size=new Size(1280,860);
            form.Shown+=async delegate
            {
                try
                {
                    await Task.Delay(600);Call(form,"OpenAssistant");object overlay=Overlay();var provider=Field<ComboBox>(overlay,"ProviderBox");var consent=Field<CheckBox>(overlay,"Confirm");
                    foreach(string name in new[]{"codex","claude"})
                    {
                        await Key(provider,Keys.Down);Check("provider_real_key_"+name,provider.SelectedIndex==(name=="codex"?1:2),"posted down/up to native WinForms combo");
                        await (Task)Call(overlay,"Connect");var state=Field<Label>(overlay,"State");var models=Field<ComboBox>(overlay,"ModelsBox");Check("normal_ui_auth_diagnosis_"+name,models.Items.Count>=4&&state.Text.Contains("구독 로그인 확인"),state.Text);
                        foreach(string theme in new[]{"light","dark"}){Call(form,"SetAppTheme",theme);provider.Focus();((ScrollableControl)provider.Parent).AutoScrollPosition=Point.Empty;await Task.Delay(100);Capture(name+"_실제연결확인_"+theme);}
                        await Key(models,Keys.Down);string firstModel=Field<string>(models.SelectedItem,"Id");consent.Checked=true;await Key(models,Keys.Down);string pickedModel=Field<string>(models.SelectedItem,"Id");Check("model_real_key_and_consent_"+name,firstModel.Length>0&&pickedModel!=firstModel&&!consent.Checked,"public ID selected with native down/up; no generation");
                        foreach(string theme in new[]{"light","dark"}){Call(form,"SetAppTheme",theme);models.Focus();((ScrollableControl)models.Parent).AutoScrollPosition=Point.Empty;models.DroppedDown=true;await Task.Delay(100);CapturePopup(models,name+"_모델목록_"+theme);models.DroppedDown=false;Check("model_popup_"+name+theme,models.Items.Count>=4,"actual owned ComboLBox PNG");}
                        await (Task)Call(overlay,"Inspect");await Key(consent,Keys.Space);Check("cloud_consent_real_space_"+name,consent.Checked&&consent.Text.Contains("클라우드"),"no execute call; zero subscription generation");
                        provider.Focus();((ScrollableControl)provider.Parent).AutoScrollPosition=Point.Empty;
                        foreach(string theme in new[]{"light","dark"}){Call(form,"SetAppTheme",theme);Capture(name+"_실제로그인UI_"+theme);form.Size=new Size(790,620);await Task.Delay(100);Capture(name+"_실제로그인UI_"+theme+"_좁은폭");Check("narrow_ui_"+name+theme,form.ClientRectangle.Contains(((Control)overlay).Bounds),((Control)overlay).Bounds.ToString());form.Size=new Size(1280,860);}
                    }
                    await Key(provider,Keys.Up);Check("provider_change_resets_consent",provider.SelectedIndex==1&&!consent.Checked&&Field<TextBox>(overlay,"Preview").Text=="","explicit new preview required");await Key(provider,Keys.Up);Check("ollama_returns_loopback_ui",provider.SelectedIndex==0&&Field<TextBox>(overlay,"EndpointBox").Visible,"existing loopback path preserved");
                    await Key(provider,Keys.Escape);Check("provider_escape_closes",Overlay()==null,"posted Escape");
                    await ResourceMenu();
                }
                catch(Exception ex){Check("exception",false,ex.ToString());}
                finally{File.WriteAllText(Path.Combine(output,"261202_feedback_ui_results.json"),new JavaScriptSerializer().Serialize(new{desktop=IsolatedRunner.CurrentDesktopName(),failures=failures,records=records}));form.Close();}
            };
            Application.Run(form);return failures==0?0:1;
        }
    }
}
