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
    internal static class SubscriptionUiReplay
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
        static void Capture(string label){using(var bmp=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(bmp)){IntPtr dc=g.GetHdc();try{Native.PrintWindow(form.Handle,dc,0);}finally{g.ReleaseHdc(dc);}bmp.Save(Path.Combine(output,"261202_구독CLI_"+label+".png"));}}
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            output=Path.GetFullPath(Arg(args,"--out"));Directory.CreateDirectory(output);string fixture=Path.Combine(Path.GetTempPath(),"SubscriptionUiReplay",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(fixture);File.WriteAllText(Path.Combine(fixture,"합성.txt"),"Synthetic fixture only.");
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
                        await (Task)Call(overlay,"Inspect");await Key(consent,Keys.Space);Check("cloud_consent_real_space_"+name,consent.Checked&&consent.Text.Contains("클라우드"),"no execute call; zero subscription generation");
                        provider.Focus();((ScrollableControl)provider.Parent).AutoScrollPosition=Point.Empty;
                        foreach(string theme in new[]{"light","dark"}){Call(form,"SetAppTheme",theme);Capture(name+"_실제로그인UI_"+theme);form.Size=new Size(790,620);await Task.Delay(100);Capture(name+"_실제로그인UI_"+theme+"_좁은폭");Check("narrow_ui_"+name+theme,form.ClientRectangle.Contains(((Control)overlay).Bounds),((Control)overlay).Bounds.ToString());form.Size=new Size(1280,860);}
                    }
                    await Key(provider,Keys.Up);Check("provider_change_resets_consent",provider.SelectedIndex==1&&!consent.Checked&&Field<TextBox>(overlay,"Preview").Text=="","explicit new preview required");await Key(provider,Keys.Up);Check("ollama_returns_loopback_ui",provider.SelectedIndex==0&&Field<TextBox>(overlay,"EndpointBox").Visible,"existing loopback path preserved");
                    await Key(provider,Keys.Escape);Check("provider_escape_closes",Overlay()==null,"posted Escape");
                }
                catch(Exception ex){Check("exception",false,ex.ToString());}
                finally{File.WriteAllText(Path.Combine(output,"261202_subscription_ui_results.json"),new JavaScriptSerializer().Serialize(new{desktop=IsolatedRunner.CurrentDesktopName(),failures=failures,records=records}));form.Close();}
            };
            Application.Run(form);return failures==0?0:1;
        }
    }
}
