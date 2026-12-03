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
    internal static class ManagementContactReplay
    {
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessage(IntPtr h,uint msg,IntPtr w,string l);
        static readonly BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
        static readonly List<object> checks=new List<object>();static int errors;static Form form;static string output;
        static string Arg(string[] a,string flag){int i=Array.IndexOf(a,flag);return i<0?null:a[i+1];}
        static IEnumerable<Control> Children(Control root){foreach(Control child in root.Controls){yield return child;foreach(var next in Children(child))yield return next;}}
        static object Call(string method,params object[] args){return form.GetType().GetMethod(method,Flags,null,args.Select(a=>a.GetType()).ToArray(),null).Invoke(form,args);}
        static void Check(string name,bool pass,object detail){checks.Add(new{name=name,passed=pass,detail=detail});if(!pass)errors++;}
        static async Task Click(Button button){PostMessage(button.Handle,0x201,new IntPtr(1),new IntPtr((button.Height/2<<16)|20));PostMessage(button.Handle,0x202,IntPtr.Zero,new IntPtr((button.Height/2<<16)|20));await Task.Delay(100);}
        static void Capture(string name){using(var bitmap=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(bitmap)){IntPtr dc=g.GetHdc();try{Native.PrintWindow(form.Handle,dc,0);}finally{g.ReleaseHdc(dc);}bitmap.Save(Path.Combine(output,"261202_3단계_"+name+".png"));}}
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            output=Path.GetFullPath(Arg(args,"--out"));Directory.CreateDirectory(output);string fixture=Path.Combine(Path.GetTempPath(),"Stage3ContactReplay",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(fixture);File.WriteAllText(Path.Combine(fixture,"합성.txt"),"Synthetic contact UI only.");
            string settings=Path.Combine(output,"261202_합성연락처_settings.json");Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",settings);
            var state=new{Version=3,ActiveId="synthetic-contact",Projects=new[]{new{Id="synthetic-contact",Name="합성 · 연락처와 접근성 검증",Count=1,ActivePane=0,Tabs=new object[]{new[]{new{Path=fixture}},new object[0],new object[0],new object[0]},Management=new{Start="2026-11-01",End="2027-01-31",Amount=1234.125,Currency="KRW",Roots=new[]{fixture},Contacts=new[]{new{Role="합성 검토 담당",Name="시험 담당자",Email="fixture@example.invalid",Phone="000-0000-0000"}}}}}};
            File.WriteAllText(settings,new JavaScriptSerializer().Serialize(state));Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            var assembly=Assembly.LoadFrom(Path.GetFullPath(Arg(args,"--app")));form=(Form)Activator.CreateInstance(assembly.GetType("ProjectExplorer.ExplorerForm"),new object[]{fixture,true});form.Location=new Point(30,30);form.Size=new Size(1280,860);
            form.Shown+=async delegate
            {
                try
                {
                    await Task.Delay(500);Call("OpenManagement");var overlay=(Control)form.GetType().GetProperty("ProductOverlay",Flags).GetValue(form,null);
                    var combo=Children(overlay).OfType<ComboBox>().First(c=>c.AccessibleName=="연락처 선택");combo.SelectedIndex=1;
                    var name=Children(overlay).OfType<TextBox>().First(t=>t.AccessibleName=="이름");Check("contact_existing_read",name.Text=="시험 담당자",name.Text);
                    SendMessage(name.Handle,0xC,IntPtr.Zero,"합성 검토자 v2");var update=Children(overlay).OfType<Button>().First(b=>b.Text=="이 연락처를 편집 목록에 반영");var flow=Children(overlay).OfType<FlowLayoutPanel>().First();flow.ScrollControlIntoView(update);await Click(update);
                    var save=Children(overlay).OfType<Button>().First(b=>b.Text=="연락처·관리 변경 저장");flow.ScrollControlIntoView(save);await Click(save);
                    string saved=File.ReadAllText(settings);Check("contact_real_input_click_atomic_save",saved.Contains("합성 검토자 v2")&&File.Exists(settings+".bak"),"WM_SETTEXT and posted mouse down/up; synthetic JSON only");
                    combo.SelectedIndex=1;Check("contact_copies_accessible",Children(overlay).OfType<Button>().Count(b=>new[]{"역할·이름 복사","메일 복사","전화 복사"}.Contains(b.AccessibleName))==3,"Buttons inspected; clipboard not changed");
                    foreach(string theme in new[]{"light","dark"}){Call("SetAppTheme",theme);flow.ScrollControlIntoView(save);await Task.Delay(180);Capture(theme+"_연락처_명시적복사");}
                    var index=Children(form).First(c=>c.GetType().Name=="ProjectIndex");var info=index.AccessibilityObject.GetChild(index.AccessibilityObject.GetChildCount()-1);Check("management_info_accessible_button",info.Role==AccessibleRole.PushButton&&info.Name.Contains("Alt+I"),info.Name);
                    Check("llm_panel_header_accessible_button",Children(form).OfType<Button>().Any(b=>(b.AccessibleName??"").Contains("AI 도우미")),"native WinForms button");
                    await Click(Children(overlay).OfType<Button>().First(b=>b.Text=="×"));Check("management_contact_close_mouse",form.GetType().GetProperty("ProductOverlay",Flags).GetValue(form,null)==null,"posted mouse close");
                }
                catch(Exception ex){Check("exception",false,ex.ToString());}
                finally{File.WriteAllText(Path.Combine(output,"261202_contact_replay.json"),new JavaScriptSerializer().Serialize(new{desktop=IsolatedRunner.CurrentDesktopName(),errors=errors,checks=checks}));form.Close();}
            };
            Application.Run(form);return errors==0?0:1;
        }
    }
}
