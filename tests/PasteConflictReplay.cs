using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace ProjectExplorer
{
    // Name-conflict paste replay on a private desktop with synthetic folders only.
    // The system clipboard is never touched: the payload is injected in memory.
    internal static class PasteConflictReplay
    {
        const BindingFlags F=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr window,uint message,IntPtr wp,IntPtr lp);
        [DllImport("user32.dll")]static extern bool GetKeyboardState(byte[] keys);
        [DllImport("user32.dll")]static extern bool SetKeyboardState(byte[] keys);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out RECT rect);
        static Assembly assembly;static Form form;static string app,output,fixture,capDir,tag;static int failures;static bool light;static readonly List<object> rows=new List<object>();
        static Type Type(string name){return assembly.GetType("ProjectExplorer."+name);}
        static object Call(object o,string name,params object[] args){return o.GetType().GetMethod(name,F).Invoke(o,args);}
        static object Prop(object o,string name){return o.GetType().GetProperty(name,F).GetValue(o,null);}
        static object Field(object o,string name){return o.GetType().GetField(name,F).GetValue(o);}
        static string Arg(string[] args,string key){return args[Array.IndexOf(args,key)+1];}
        static void Check(string name,bool passed,object detail){rows.Add(new{name=name,passed=passed,detail=detail});if(!passed)failures++;Save();}
        static void Save(){File.WriteAllText(Path.Combine(output,"261223_paste_conflict"+tag+".json"),new JavaScriptSerializer().Serialize(new{app=app,desktop=IsolatedRunner.CurrentDesktopName(),physicalInput=false,systemClipboardChanged=false,failures=failures,records=rows}),new UTF8Encoding(false));}
        static async Task Wait(Func<bool> ready,int ms=12000){var watch=Stopwatch.StartNew();while(watch.ElapsedMilliseconds<ms){try{if(ready())return;}catch{}await Task.Delay(40);}throw new TimeoutException("condition timeout");}
        static int Busy{get{return (int)Type("AppFileCommands").GetField("Busy",F).GetValue(null);}}
        static IntPtr List(object host){return (IntPtr)Prop(host,"ListWindow");}
        static string Notice{get{return ((Label)Field(form,"status")).Text;}}
        static async Task KeyNoWait(object host,Keys key,Keys modifiers){await Task.Delay(250);Call(host,"ApplyTheme");await Wait(()=>(bool)Prop(host,"CanInteract")&&Native.IsWindow(List(host)));var before=new byte[256];GetKeyboardState(before);var state=(byte[])before.Clone();if((modifiers&Keys.Control)!=0)state[(int)Keys.ControlKey]=128;SetKeyboardState(state);try{IntPtr window=List(host);if(!PostMessage(window,0x100,new IntPtr((int)key),new IntPtr(1)))throw new Exception("Key target HWND invalid");PostMessage(window,0x101,new IntPtr((int)key),new IntPtr(unchecked((int)0xc0000001)));await Task.Delay(500);}finally{SetKeyboardState(before);}}
        static async Task KeyWait(object host,Keys key,Keys modifiers=Keys.Control){await KeyNoWait(host,key,modifiers);await Wait(()=>Busy==0,15000);await Task.Delay(150);}
        static void Payload(string[] paths,bool move){var data=new DataObject(DataFormats.FileDrop,paths);data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes(move?2:1)));Type("AppFileCommands").GetField("IsolatedClipboard",F).SetValue(null,data);}
        static string W(string path,string text){Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,text,new UTF8Encoding(false));return path;}
        static string R(string path){return File.ReadAllText(path,Encoding.UTF8);}
        static bool Has(string path){return File.Exists(path)||Directory.Exists(path);}
        static string Names(string folder){return string.Join("|",Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase));}
        static void ResetHistory(){string path=(string)Type("FileMoveHistory").GetProperty("PathName",F).GetValue(null,null);if(File.Exists(path))File.Delete(path);}
        static void Shot(Control c,string name){var r=new Rectangle(0,0,c.Width,c.Height);using(var bitmap=new Bitmap(r.Width,r.Height)){if(c is Form){RECT w;GetWindowRect(c.Handle,out w);using(var b2=new Bitmap(w.Right-w.Left,w.Bottom-w.Top)){using(var g=Graphics.FromImage(b2)){IntPtr dc=g.GetHdc();try{Native.PrintWindow(c.Handle,dc,0);}finally{g.ReleaseHdc(dc);}}b2.Save(Path.Combine(capDir,"261223_"+name+".png"));}return;}c.DrawToBitmap(bitmap,r);bitmap.Save(Path.Combine(capDir,"261223_"+name+".png"));}}
        static void ShotStatus(string name){Shot((Label)Field(form,"status"),name+"_status_"+(light?"light":"dark"));}
        static void ShotWindow(string name){Application.DoEvents();Shot(form,name+"_window_"+(light?"light":"dark"));}
        static Form Dialog(){return Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Name=="PasteConflictDialog"&&f.Visible);}
        static IEnumerable<Control> All(Control root){foreach(Control c in root.Controls){yield return c;foreach(var n in All(c))yield return n;}}
        static Control Find(Form d,string name){return All(d).FirstOrDefault(c=>c.Name==name);}
        // Press Ctrl+V; the real conflict dialog must appear; click the named button.
        static async Task<string> PasteChoose(object host,string button,string shot=null,Action during=null)
        {
            await KeyNoWait(host,Keys.V,Keys.Control);await Wait(()=>Dialog()!=null,8000);var d=Dialog();string head=((Label)Find(d,"paste-conflict-head")).Text;
            if(shot!=null){await Task.Delay(300);Shot(d,shot+"_dialog_"+(light?"light":"dark"));}if(during!=null)during();
            var b=(Button)Find(d,button);if(!b.Enabled)throw new Exception("button disabled: "+button);b.PerformClick();await Wait(()=>Busy==0,15000);await Task.Delay(900);return head;
        }
        static async Task<bool> PasteNoDialog(object host){await KeyNoWait(host,Keys.V,Keys.Control);await Wait(()=>Busy==0,15000);await Task.Delay(900);return Dialog()==null;}
        static async Task Undo(object host){await KeyWait(host,Keys.Z);}
        static void Nav(object host,string folder){Directory.CreateDirectory(folder);Call(form,"NavigateAddress",folder);}
        static async Task NavWait(object host,string folder){Nav(host,folder);await Wait(()=>(bool)Prop(host,"CanInteract")&&(string)Field(host,"LocationPath")==folder);Call(host,"FocusView");}
        static int seq;
        static string Fresh(){return Path.Combine(fixture,"c"+(++seq).ToString("00"));}
        static async Task Before()
        {
            object host=Prop(form,"ActiveHost");await Wait(()=>(bool)Prop(host,"CanInteract"));
            string t=Fresh(),s=Fresh();W(Path.Combine(t,"same.txt"),"A");await NavWait(host,t);ResetHistory();
            Payload(new[]{Path.Combine(t,"same.txt")},false);await PasteNoDialog(host);Check("before_same_folder_copy_made",Names(t).Contains("복사본"),Names(t)+" | "+Notice);ShotStatus("before_samefolder_copy");ShotWindow("before_samefolder_copy");
            string d=Fresh();W(Path.Combine(s,"1.txt"),"n1");W(Path.Combine(s,"2.txt"),"n2");W(Path.Combine(s,"3.txt"),"n3");W(Path.Combine(d,"2.txt"),"old2");await NavWait(host,d);
            Payload(new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")},false);await PasteNoDialog(host);Check("before_partial_conflict_copy",true,Names(d)+" | "+Notice);ShotStatus("before_conflict_copy");ShotWindow("before_conflict_copy");
        }
        static bool Everywhere(string[] needles,params string[] folders){var all=folders.SelectMany(f=>Directory.GetFiles(f,"*",SearchOption.AllDirectories)).Select(R).ToList();return needles.All(n=>all.Contains(n));}
        static bool OtherThreadCanLock(){var locked=Type("FileMoveHistory").GetMethod("Locked",F).MakeGenericMethod(typeof(int));Func<int> action=()=>7;try{return Task.Run(()=>(int)locked.Invoke(null,new object[]{action})).Result==7;}catch(Exception){return false;}}
        // Review round: same name from two sources, lock-free dialog, honest failure wording.
        static async Task Review(object host)
        {
            foreach(bool move in new[]{true,false})foreach(bool destHas in new[]{true,false})foreach(string button in new[]{"paste-overwrite","paste-keepboth"})
            {
                string a=Fresh(),b=Fresh(),t=Fresh();string A=W(Path.Combine(a,"x.txt"),"A"),B=W(Path.Combine(b,"x.txt"),"B");if(destHas)W(Path.Combine(t,"x.txt"),"old");else Directory.CreateDirectory(t);await NavWait(host,t);ResetHistory();
                Payload(new[]{A,B},move);string id0=(move?"move":"copy")+"_"+(destHas?"dest_has_x":"dest_no_x")+"_"+button.Substring(6);
                if(!destHas&&button=="paste-overwrite")
                {
                    // Nothing exists to overwrite yet: only the first item may take x.txt, so overwrite is not offered.
                    await KeyNoWait(host,Keys.V,Keys.Control);await Wait(()=>Dialog()!=null,8000);var dlg=Dialog();bool off=!Find(dlg,"paste-overwrite").Enabled;((Button)Find(dlg,"paste-skip")).PerformClick();await Wait(()=>Busy==0,15000);await Task.Delay(900);
                    Check("same_name_two_sources_"+id0,off&&Everywhere(new[]{"A","B"},a,b,t)&&Names(t)=="x.txt"&&Notice.Contains("건너뜀 1개")&&(move?File.Exists(B)&&!File.Exists(A):File.Exists(A)&&File.Exists(B)),Names(t)+" | "+Notice);continue;
                }
                await PasteChoose(host,button);string id=(move?"move":"copy")+"_"+(destHas?"dest_has_x":"dest_no_x")+"_"+button.Substring(6);
                bool preserved=Everywhere(new[]{"A","B"},a,b,t);
                if(button=="paste-overwrite")
                {
                    string got=File.Exists(Path.Combine(t,"x.txt"))?R(Path.Combine(t,"x.txt")):"";
                    Check("same_name_two_sources_"+id,preserved&&Names(t)=="x.txt"&&(got=="A"||got=="B")&&Notice.Contains("건너뜀 1개")&&(move?(got=="A"?File.Exists(B)&&R(B)=="B"&&!File.Exists(A):File.Exists(A)&&R(A)=="A"&&!File.Exists(B)):File.Exists(A)&&File.Exists(B)),Names(t)+" | "+Notice);
                }
                else
                {
                    var names=Directory.GetFiles(t).Select(Path.GetFileName).OrderBy(x=>x).ToArray();var contents=Directory.GetFiles(t).Select(R).OrderBy(x=>x).ToArray();
                    bool shape=destHas?(names.Length==3&&R(Path.Combine(t,"x.txt"))=="old"&&contents.Contains("A")&&contents.Contains("B")):(names.Length==2&&names.Contains("x.txt")&&contents.Contains("A")&&contents.Contains("B"));
                    Check("same_name_two_sources_"+id,preserved&&shape,string.Join("|",names)+" | "+Notice);
                }
            }
        }
        // The question must not hold the cross-window lock, and the world may change while it is open.
        static async Task Dialogs(object host)
        {
            Func<string[]> mk=delegate(){string sd=Fresh(),td=Fresh();W(Path.Combine(sd,"1.txt"),"n1");W(Path.Combine(sd,"2.txt"),"n2");W(Path.Combine(sd,"3.txt"),"n3");W(Path.Combine(td,"2.txt"),"old2");return new[]{sd,td};};
            var p=mk();string s=p[0],t=p[1];await NavWait(host,t);bool lockFree=false;ResetHistory();
            Payload(new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")},false);
            await PasteChoose(host,"paste-keepboth",null,delegate(){lockFree=OtherThreadCanLock();W(Path.Combine(t,"1.txt"),"late-created");File.Delete(Path.Combine(s,"3.txt"));});
            Check("dialog_does_not_hold_cross_window_lock",lockFree,"");
            Check("dialog_new_name_not_overwritten_missing_source_skipped",R(Path.Combine(t,"1.txt"))=="late-created"&&R(Path.Combine(s,"1.txt"))=="n1"&&R(Path.Combine(t,"2 (2).txt"))=="n2"&&!File.Exists(Path.Combine(t,"3.txt"))&&Notice.Contains("건너뜀 2개"),Names(t)+" | "+Notice);
            p=mk();s=p[0];t=p[1];await NavWait(host,t);
            Payload(new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt")},true);
            await PasteChoose(host,"paste-overwrite",null,delegate(){W(Path.Combine(t,"2.txt"),"changed-while-asking-longer");});
            Check("dialog_dest_changed_overwrite_skipped_source_kept",R(Path.Combine(t,"2.txt"))=="changed-while-asking-longer"&&R(Path.Combine(s,"2.txt"))=="n2"&&R(Path.Combine(t,"1.txt"))=="n1"&&Notice.Contains("건너뜀 1개"),Names(t)+" | "+Notice);
            p=mk();s=p[0];t=p[1];await NavWait(host,t);
            Payload(new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt")},false);
            await PasteChoose(host,"paste-overwrite",null,delegate(){W(Path.Combine(s,"2.txt"),"source-edited-while-asking");});
            Check("dialog_source_changed_overwrite_skipped",R(Path.Combine(t,"2.txt"))=="old2"&&R(Path.Combine(s,"2.txt"))=="source-edited-while-asking"&&R(Path.Combine(t,"1.txt"))=="n1",Names(t)+" | "+Notice);
            p=mk();s=p[0];t=p[1];await NavWait(host,t);
            Payload(new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt")},false);
            await PasteChoose(host,"paste-skip",null,delegate(){W(Path.Combine(t,"1.txt"),"late2");});
            Check("dialog_late_name_on_plain_item_kept",R(Path.Combine(t,"1.txt"))=="late2"&&R(Path.Combine(t,"2.txt"))=="old2",Names(t)+" | "+Notice);
            // The Windows lock really is released again afterwards.
            Check("lock_free_after_paste",OtherThreadCanLock(),"");
        }
        static async Task Wording(object host)
        {
            string s=Fresh(),t=Fresh();W(Path.Combine(s,"ok.txt"),"ok");string locked=W(Path.Combine(s,"locked.txt"),"locked");await NavWait(host,t);
            using(var hold=new FileStream(locked,FileMode.Open,FileAccess.Read,FileShare.None))
            {
                Payload(new[]{Path.Combine(s,"ok.txt"),locked},false);await PasteNoDialog(host);
            }
            Check("confirmed_failure_says_source_kept",R(Path.Combine(t,"ok.txt"))=="ok"&&File.Exists(locked)&&Notice.Contains("실패 1개")&&Notice.Contains("원본은 그대로"),Names(t)+" | "+Notice);
            var rowType=Type("PasteRow");var summary=Type("FilePaste").GetMethod("Summary",F);var list=(System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(rowType));
            Func<string,bool,bool,object> row=delegate(string n,bool done,bool unverified){var r=Activator.CreateInstance(rowType,true);rowType.GetField("Name",F).SetValue(r,n);rowType.GetField("Done",F).SetValue(r,done);rowType.GetField("Unverified",F).SetValue(r,unverified);return r;};
            list.Add(row("a",true,false));list.Add(row("b",false,true));
            string text=(string)summary.Invoke(null,new object[]{list,true,false,false});
            Check("unverified_item_is_not_called_source_kept",text.Contains("확인하지 못")&&!text.Contains("원본은 그대로")&&!text.Contains("실패"),text);
        }
        // Is the white strip at the right edge of the list a capture artefact or real? Compare PrintWindow with a real screen grab.
        static void Screen(string name){try{ScreenCore(name);}catch(Exception ex){rows.Add(new{name="screen_grab_unavailable",passed=true,detail=ex.Message});}}
        static void ScreenCore(string name){var b=form.Bounds;using(var bmp=new Bitmap(b.Width,b.Height))using(var g=Graphics.FromImage(bmp)){g.CopyFromScreen(b.Location,Point.Empty,b.Size);bmp.Save(Path.Combine(capDir,"261223_bar_"+name+".png"));}}
        static async Task Bar(string tagName,bool paste)
        {
            object host=Prop(form,"ActiveHost");await Wait(()=>(bool)Prop(host,"CanInteract"));Call(host,"ApplyTheme");
            string t=Fresh();W(Path.Combine(t,"a.txt"),"1");W(Path.Combine(t,"b.txt"),"2");await NavWait(host,t);await Task.Delay(900);
            Shot(form,"bar_"+tagName+"_print_2items");Screen(tagName+"_screen_2items");
            if(paste){Payload(new[]{Path.Combine(t,"a.txt")},false);await PasteNoDialog(host);}else{for(int i=0;i<4;i++)W(Path.Combine(t,"n"+i+".txt"),"x");Call(host,"RefreshView");await Task.Delay(1200);}
            Form f=form;f.Activate();await Task.Delay(600);
            Shot(form,"bar_"+tagName+"_print_more");Screen(tagName+"_screen_more");
            Check("bar_capture",true,Names(t));
        }
        static async Task Run()
        {
            object host=Prop(form,"ActiveHost");await Wait(()=>(bool)Prop(host,"CanInteract"));Call(host,"ApplyTheme");await Task.Delay(300);
            string s,t;ResetHistory();
            // ---- same folder copy ----
            t=Fresh();W(Path.Combine(t,"a.txt"),"alpha");W(Path.Combine(t,"b.txt"),"beta");W(Path.Combine(t,"c.txt"),"gamma");W(Path.Combine(t,"dir","in.txt"),"nested");W(Path.Combine(t,"x"),"noext");await NavWait(host,t);
            Payload(new[]{Path.Combine(t,"a.txt")},false);bool nd=await PasteNoDialog(host);Check("same_copy_one_no_dialog",nd&&R(Path.Combine(t,"a - 복사본.txt"))=="alpha"&&R(Path.Combine(t,"a.txt"))=="alpha"&&Notice.Contains("복사 1개 완료"),Names(t)+" | "+Notice);ShotStatus("after_samefolder_copy");ShotWindow("after_samefolder_copy");
            await PasteNoDialog(host);Check("same_copy_second_gets_number",R(Path.Combine(t,"a - 복사본 (2).txt"))=="alpha"&&R(Path.Combine(t,"a - 복사본.txt"))=="alpha",Names(t));
            Payload(new[]{Path.Combine(t,"b.txt"),Path.Combine(t,"c.txt"),Path.Combine(t,"x")},false);await PasteNoDialog(host);Check("same_copy_many",R(Path.Combine(t,"b - 복사본.txt"))=="beta"&&R(Path.Combine(t,"c - 복사본.txt"))=="gamma"&&R(Path.Combine(t,"x - 복사본"))=="noext"&&Notice.Contains("복사 3개 완료"),Names(t)+" | "+Notice);
            Payload(new[]{Path.Combine(t,"dir")},false);await PasteNoDialog(host);Check("same_copy_folder",R(Path.Combine(t,"dir - 복사본","in.txt"))=="nested"&&R(Path.Combine(t,"dir","in.txt"))=="nested",Names(t));
            string before=Names(t);await Undo(host);Check("undo_after_copy_only_removes_nothing",Names(t)==before&&Notice.Contains("지원하지 않습니다"),Notice);
            // ---- same folder cut ----
            ResetHistory();Payload(new[]{Path.Combine(t,"a.txt"),Path.Combine(t,"dir")},true);before=Names(t);await PasteNoDialog(host);Check("same_cut_changes_nothing",Names(t)==before&&R(Path.Combine(t,"a.txt"))=="alpha"&&R(Path.Combine(t,"dir","in.txt"))=="nested"&&Notice.Contains("이미 이 폴더에 있어")&&Notice.Contains("아무것도 바꾸지 않았습니다"),Notice);ShotStatus("after_samefolder_cut");
            await Undo(host);Check("same_cut_leaves_no_undo_record",Notice.Contains("기록이 없습니다")&&Names(t)==before,Notice);
            // ---- folder into itself ----
            string self=Path.Combine(t,"dir");await NavWait(host,self);W(Path.Combine(self,"sub","deep.txt"),"deep");Payload(new[]{self},false);before=Names(self);await PasteNoDialog(host);Check("folder_into_itself_refused_safely",Names(self)==before&&Notice.Contains("자기 자신이나 하위 폴더"),Names(self)+" | "+Notice);
            string sub=Path.Combine(self,"sub");await NavWait(host,sub);Payload(new[]{self},true);before=Names(sub);ResetHistory();await PasteNoDialog(host);Check("folder_move_into_own_subfolder_refused",Names(sub)==before&&Directory.Exists(self)&&Notice.Contains("자기 자신이나 하위 폴더"),Notice);
            // ---- partial conflict, copy ----
            Func<string,string> mk=delegate(string tag){string sd=Fresh(),td=Fresh();W(Path.Combine(sd,"1.txt"),"n1");W(Path.Combine(sd,"2.txt"),"n2");W(Path.Combine(sd,"3.txt"),"n3");W(Path.Combine(td,"2.txt"),"old2");W(Path.Combine(td,"keep.txt"),"keep");return sd+"|"+td;};
            string[] p=mk("skip").Split('|');s=p[0];t=p[1];await NavWait(host,t);string[] three={Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")};
            Payload(three,false);string head=await PasteChoose(host,"paste-skip","conflict_skip");Check("copy_partial_skip",R(Path.Combine(t,"1.txt"))=="n1"&&R(Path.Combine(t,"3.txt"))=="n3"&&R(Path.Combine(t,"2.txt"))=="old2"&&Names(t)=="1.txt|2.txt|3.txt|keep.txt"&&Notice.Contains("복사 2개 완료")&&Notice.Contains("건너뜀 1개")&&head.Contains("1개"),Names(t)+" | "+Notice);ShotStatus("after_conflict_skip");ShotWindow("after_conflict_skip");
            Check("copy_partial_skip_sources_intact",three.All(x=>File.Exists(x))&&R(three[1])=="n2","");
            p=mk("over").Split('|');s=p[0];t=p[1];await NavWait(host,t);three=new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")};
            Payload(three,false);await PasteChoose(host,"paste-overwrite","conflict_overwrite");Check("copy_partial_overwrite",R(Path.Combine(t,"2.txt"))=="n2"&&R(Path.Combine(t,"1.txt"))=="n1"&&R(Path.Combine(t,"3.txt"))=="n3"&&R(three[1])=="n2"&&Notice.Contains("복사 3개 완료")&&Notice.Contains("덮어씀 1개")&&Notice.Contains("되돌릴 수 없습니다"),Names(t)+" | "+Notice);ShotStatus("after_conflict_overwrite");
            p=mk("both").Split('|');s=p[0];t=p[1];await NavWait(host,t);three=new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")};
            Payload(three,false);await PasteChoose(host,"paste-keepboth");Check("copy_partial_keep_both",R(Path.Combine(t,"2.txt"))=="old2"&&R(Path.Combine(t,"2 (2).txt"))=="n2"&&R(Path.Combine(t,"1.txt"))=="n1"&&Notice.Contains("둘 다 보관 1개")&&Notice.Contains("복사 3개 완료"),Names(t)+" | "+Notice);
            await PasteChoose(host,"paste-keepboth");Check("copy_keep_both_again_next_number",R(Path.Combine(t,"2 (3).txt"))=="n2"&&R(Path.Combine(t,"2 (2).txt"))=="n2"&&R(Path.Combine(t,"2.txt"))=="old2",Names(t));
            p=mk("cancel").Split('|');s=p[0];t=p[1];await NavWait(host,t);three=new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")};
            Payload(three,false);await PasteChoose(host,"paste-cancel");Check("copy_cancel_changes_nothing",Names(t)=="2.txt|keep.txt"&&R(Path.Combine(t,"2.txt"))=="old2"&&Notice.Contains("취소"),Names(t)+" | "+Notice);
            // ---- everything conflicts ----
            string all=Fresh();W(Path.Combine(all,"1.txt"),"o1");W(Path.Combine(all,"2.txt"),"o2");W(Path.Combine(all,"3.txt"),"o3");await NavWait(host,all);Payload(three,false);await PasteChoose(host,"paste-skip");
            Check("all_conflict_skip_changes_nothing",R(Path.Combine(all,"1.txt"))=="o1"&&R(Path.Combine(all,"3.txt"))=="o3"&&Names(all)=="1.txt|2.txt|3.txt"&&Notice.Contains("건너뜀 3개"),Notice);
            Payload(three,false);await PasteChoose(host,"paste-overwrite");Check("all_conflict_overwrite",R(Path.Combine(all,"1.txt"))=="n1"&&R(Path.Combine(all,"2.txt"))=="n2"&&R(Path.Combine(all,"3.txt"))=="n3"&&Notice.Contains("덮어씀 3개"),Notice);
            // ---- read-only ----
            string ro=Fresh(),rs=Fresh();W(Path.Combine(ro,"r.txt"),"old-ro");File.SetAttributes(Path.Combine(ro,"r.txt"),FileAttributes.ReadOnly);W(Path.Combine(rs,"r.txt"),"new-ro");W(Path.Combine(rs,"w.txt"),"new-w");await NavWait(host,ro);
            Payload(new[]{Path.Combine(rs,"r.txt"),Path.Combine(rs,"w.txt")},false);await PasteChoose(host,"paste-overwrite");Check("overwrite_readonly_is_skipped_not_forced",R(Path.Combine(ro,"r.txt"))=="old-ro"&&(File.GetAttributes(Path.Combine(ro,"r.txt"))&FileAttributes.ReadOnly)!=0&&R(Path.Combine(ro,"w.txt"))=="new-w"&&Notice.Contains("읽기 전용"),Notice);
            string rd=Fresh();await NavWait(host,rd);File.SetAttributes(Path.Combine(rs,"r.txt"),FileAttributes.ReadOnly);Payload(new[]{Path.Combine(rs,"r.txt")},false);await PasteNoDialog(host);Check("copy_readonly_source",R(Path.Combine(rd,"r.txt"))=="new-ro"&&Notice.Contains("복사 1개 완료"),Notice);
            Payload(new[]{Path.Combine(rs,"r.txt")},true);string rm=Fresh();await NavWait(host,rm);ResetHistory();await PasteNoDialog(host);Check("move_readonly_source",R(Path.Combine(rm,"r.txt"))=="new-ro"&&!File.Exists(Path.Combine(rs,"r.txt")),Notice);
            await Undo(host);Check("move_readonly_undo",R(Path.Combine(rs,"r.txt"))=="new-ro"&&!File.Exists(Path.Combine(rm,"r.txt")),Notice);
            foreach(string f in new[]{Path.Combine(rs,"r.txt"),Path.Combine(rd,"r.txt"),Path.Combine(ro,"r.txt")})if(File.Exists(f))File.SetAttributes(f,FileAttributes.Normal);
            // ---- move with conflicts + undo ----
            p=mk("mskip").Split('|');s=p[0];t=p[1];await NavWait(host,t);three=new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")};ResetHistory();
            Payload(three,true);await PasteChoose(host,"paste-skip");Check("move_partial_skip_leaves_skipped_source",R(Path.Combine(t,"1.txt"))=="n1"&&R(Path.Combine(t,"3.txt"))=="n3"&&R(Path.Combine(t,"2.txt"))=="old2"&&!File.Exists(three[0])&&!File.Exists(three[2])&&R(three[1])=="n2"&&Notice.Contains("이동 2개 완료")&&Notice.Contains("건너뜀 1개"),Notice);
            await Undo(host);Check("move_partial_skip_undo_only_moved",R(three[0])=="n1"&&R(three[2])=="n3"&&R(three[1])=="n2"&&R(Path.Combine(t,"2.txt"))=="old2"&&!File.Exists(Path.Combine(t,"1.txt")),Names(t)+" | "+Notice);
            p=mk("mover").Split('|');s=p[0];t=p[1];await NavWait(host,t);three=new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")};ResetHistory();
            Payload(three,true);await PasteChoose(host,"paste-overwrite");Check("move_overwrite",R(Path.Combine(t,"2.txt"))=="n2"&&!File.Exists(three[1])&&R(Path.Combine(t,"1.txt"))=="n1"&&Notice.Contains("덮어씀 1개")&&Notice.Contains("되돌릴 수 없습니다"),Notice);
            await Undo(host);Check("move_overwrite_undo_refused_nothing_lost",R(Path.Combine(t,"2.txt"))=="n2"&&R(Path.Combine(t,"1.txt"))=="n1"&&!File.Exists(three[0])&&Notice.Contains("지원하지 않습니다"),Notice);
            p=mk("mboth").Split('|');s=p[0];t=p[1];await NavWait(host,t);three=new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")};ResetHistory();
            Payload(three,true);await PasteChoose(host,"paste-keepboth");Check("move_keep_both",R(Path.Combine(t,"2.txt"))=="old2"&&R(Path.Combine(t,"2 (2).txt"))=="n2"&&!File.Exists(three[1])&&Notice.Contains("이동 3개 완료"),Names(t)+" | "+Notice);
            await Undo(host);Check("move_keep_both_undo_restores_all_keeps_existing",R(three[1])=="n2"&&R(three[0])=="n1"&&R(Path.Combine(t,"2.txt"))=="old2"&&!File.Exists(Path.Combine(t,"2 (2).txt"))&&Names(t)=="2.txt|keep.txt",Names(t)+" | "+Notice);
            p=mk("mcancel").Split('|');s=p[0];t=p[1];await NavWait(host,t);three=new[]{Path.Combine(s,"1.txt"),Path.Combine(s,"2.txt"),Path.Combine(s,"3.txt")};ResetHistory();
            Payload(three,true);await PasteChoose(host,"paste-cancel");Check("move_cancel_keeps_every_source",three.All(File.Exists)&&Names(t)=="2.txt|keep.txt",Notice);
            await Undo(host);Check("move_cancel_leaves_no_undo_record",Notice.Contains("기록이 없습니다"),Notice);
            // ---- folders ----
            string fs=Fresh(),ft=Fresh();W(Path.Combine(fs,"F","a.txt"),"new-a");W(Path.Combine(ft,"F","b.txt"),"old-b");await NavWait(host,ft);
            Payload(new[]{Path.Combine(fs,"F")},false);await KeyNoWait(host,Keys.V,Keys.Control);await Wait(()=>Dialog()!=null,8000);var dlg=Dialog();bool disabled=!Find(dlg,"paste-overwrite").Enabled;Shot(dlg,"conflict_folder_dialog_"+(light?"light":"dark"));((Button)Find(dlg,"paste-keepboth")).PerformClick();await Wait(()=>Busy==0,15000);await Task.Delay(200);
            Check("folder_conflict_overwrite_disabled_keep_both_works",disabled&&R(Path.Combine(ft,"F","b.txt"))=="old-b"&&!File.Exists(Path.Combine(ft,"F","a.txt"))&&R(Path.Combine(ft,"F (2)","a.txt"))=="new-a",Names(ft)+" | "+Notice);
            Payload(new[]{Path.Combine(fs,"F")},true);await PasteChoose(host,"paste-skip");Check("folder_conflict_move_skip",R(Path.Combine(fs,"F","a.txt"))=="new-a"&&R(Path.Combine(ft,"F","b.txt"))=="old-b"&&Names(ft)=="F|F (2)",Notice);
            string tm=Fresh();W(Path.Combine(tm,"mix"),"i-am-a-file");string tf=Fresh();W(Path.Combine(tf,"mix","q.txt"),"q");await NavWait(host,tm);Payload(new[]{Path.Combine(tf,"mix")},false);await KeyNoWait(host,Keys.V,Keys.Control);await Wait(()=>Dialog()!=null,8000);dlg=Dialog();bool dis2=!Find(dlg,"paste-overwrite").Enabled;((Button)Find(dlg,"paste-cancel")).PerformClick();await Wait(()=>Busy==0,15000);
            Check("file_vs_folder_conflict_overwrite_disabled",dis2&&R(Path.Combine(tm,"mix"))=="i-am-a-file"&&R(Path.Combine(tf,"mix","q.txt"))=="q",Notice);
            // ---- escape = cancel, default = keep both ----
            p=mk("esc").Split('|');s=p[0];t=p[1];await NavWait(host,t);Payload(new[]{Path.Combine(s,"2.txt")},false);await KeyNoWait(host,Keys.V,Keys.Control);await Wait(()=>Dialog()!=null,8000);dlg=Dialog();Check("dialog_default_is_keep_both_not_overwrite",dlg.AcceptButton==Find(dlg,"paste-keepboth")&&dlg.CancelButton==Find(dlg,"paste-cancel"),"");dlg.Close();await Wait(()=>Busy==0,15000);Check("dialog_close_is_cancel",R(Path.Combine(t,"2.txt"))=="old2"&&Names(t)=="2.txt|keep.txt",Notice);
            await Review(host);await Dialogs(host);await Wording(host);
        }
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 2;
            app=Path.GetFullPath(Arg(args,"--app"));output=Path.GetFullPath(Arg(args,"--out"));Directory.CreateDirectory(output);capDir=args.Contains("--cap")?Path.GetFullPath(Arg(args,"--cap")):output;Directory.CreateDirectory(capDir);light=args.Contains("--light");tag=(args.Contains("--before")?"_before":"")+(light?"_light":"_dark");fixture=Path.Combine(output,"fixture"+tag);if(Directory.Exists(fixture))Directory.Delete(fixture,true);Directory.CreateDirectory(fixture);
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(output,"settings"+tag,"workspaces.json"));Environment.SetEnvironmentVariable("PROJECT_EXPLORER_WINDOW_ROOT",null);
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);assembly=Assembly.LoadFrom(app);form=(Form)Activator.CreateInstance(Type("ExplorerForm"),new object[]{fixture,true});form.Location=new Point(15,15);
            bool completed=false;form.Shown+=async delegate{try{if(light)Call(form,"SetAppTheme","light");await Task.Delay(300);if(args.Contains("--bar"))await Bar(Arg(args,"--bartag"),args.Contains("--barpaste"));else if(args.Contains("--before"))await Before();else await Run();completed=true;Call(form,"Close");}catch(Exception ex){Check("exception",false,ex.ToString());if(!form.IsDisposed)form.Close();}};Application.Run(form);
            Check("completed",completed,"");return failures==0&&completed?0:1;
        }
    }
}
