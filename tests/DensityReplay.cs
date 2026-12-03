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
    internal static class DensityReplay
    {
        [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
        [DllImport("user32.dll")]static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
        [DllImport("user32.dll")]static extern uint GetGuiResources(IntPtr p,uint f);
        [DllImport("user32.dll")]static extern int MapWindowPoints(IntPtr from,IntPtr to,ref RECT r,uint n);
        [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr h);
        [DllImport("comctl32.dll")]static extern IntPtr ImageList_Create(int width,int height,uint flags,int initial,int grow);
        [DllImport("comctl32.dll")]static extern bool ImageList_Destroy(IntPtr images);
        [StructLayout(LayoutKind.Sequential)]struct Hdr{public IntPtr hwnd;public UIntPtr id;public int code;}
        [StructLayout(LayoutKind.Sequential)]struct TipInfo{public Hdr hdr;public uint flags;public IntPtr text;public int max,item,sub;public IntPtr parameter;}
        static readonly BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        sealed class PaintProfile:NativeWindow,IDisposable
        {
            internal double paintMs,preMs,postMs,itemMs;internal int paints,pre,post,items;
            internal PaintProfile(IntPtr window){AssignHandle(window);}
            protected override void WndProc(ref Message m){uint stage=0;if(m.Msg==0x4E&&m.LParam!=IntPtr.Zero&&Marshal.ReadInt32(m.LParam,16)==-12)stage=(uint)Marshal.ReadInt32(m.LParam,24);long start=Stopwatch.GetTimestamp();base.WndProc(ref m);double ms=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;if(m.Msg==15){paints++;paintMs+=ms;}if(stage==1){pre++;preMs+=ms;}if(stage==2){post++;postMs+=ms;}if(m.Msg==0x104B){items++;itemMs+=ms;}}
            public void Dispose(){ReleaseHandle();}
        }
        static Form form;static Type type;static string folder;static readonly List<object> records=new List<object>();static int failures;
        static object Call(string name,params object[] args){return type.GetMethod(name,flags).Invoke(form,args);}
        static T Prop<T>(object o,string name){return (T)o.GetType().GetProperty(name,flags).GetValue(o,null);}
        static object Pane(int i){return Call("Pane",i);}static object Host(int i){return Prop<object>(Pane(i),"ActiveHost");}
        static T Field<T>(object o,string name){return (T)o.GetType().GetField(name,flags).GetValue(o);}
        static IEnumerable<Control> All(Control c){foreach(Control n in c.Controls){yield return n;foreach(var child in All(n))yield return child;}}
        static string Arg(string[] a,string k){int i=Array.IndexOf(a,k);return i>=0&&i+1<a.Length?a[i+1]:null;}
        static void Check(string name,bool pass,object data){records.Add(new{name=name,pass=pass,data=data});if(!pass)failures++;}
        static async Task Wait(Func<bool> ready){var sw=Stopwatch.StartNew();while(!ready()&&sw.ElapsedMilliseconds<15000)await Task.Delay(20);if(!ready())throw new TimeoutException();}
        static async Task Ready(int i){Call("SetActivePane",i,false);await Wait(()=>Host(i)!=null&&Field<int>(Host(i),"CompleteCount")>0&&Prop<IntPtr>(Host(i),"ListWindow")!=IntPtr.Zero);await Task.Delay(160);}
        static RECT Rect(IntPtr h,uint message,int i,int kind){IntPtr p=Marshal.AllocHGlobal(16);try{Marshal.StructureToPtr(new RECT{Left=kind},p,false);SendMessage(h,message,new IntPtr(i),p);return (RECT)Marshal.PtrToStructure(p,typeof(RECT));}finally{Marshal.FreeHGlobal(p);}}
        static object Metrics(int i){IntPtr list=Prop<IntPtr>(Host(i),"ListWindow"),header=SendMessage(list,0x101F,IntPtr.Zero,IntPtr.Zero);int count=SendMessage(header,0x1200,IntPtr.Zero,IntPtr.Zero).ToInt32();var widths=new List<int>();for(int n=0;n<count;n++)widths.Add(SendMessage(list,0x101D,new IntPtr(n),IntPtr.Zero).ToInt32());RECT r0=Rect(list,0x100E,0,0),r1=Rect(list,0x100E,1,0),col=Rect(header,0x1207,0,0);MapWindowPoints(header,list,ref col,2);return new{pane=i,width=((Control)Host(i)).Width,widths=widths,rowHeight=r1.Top-r0.Top,rowRect=r0,nameColumn=col,firstPaint=Prop<double>(Host(i),"FirstFilePaintMs")};}
        static void Capture(string name){using(var bitmap=new Bitmap(form.Width,form.Height))using(var g=Graphics.FromImage(bitmap)){IntPtr dc=g.GetHdc();try{PrintWindow(form.Handle,dc,0);}finally{g.ReleaseHdc(dc);}bitmap.Save(Path.Combine(folder,"261201_"+name+".png"));}}
        static object Resources(){using(var p=Process.GetCurrentProcess()){p.Refresh();return new{privateMiB=p.PrivateMemorySize64/1048576.0,workingSetMiB=p.WorkingSet64/1048576.0,handles=p.HandleCount,gdi=GetGuiResources(p.Handle,0),user=GetGuiResources(p.Handle,1),cpuMs=p.TotalProcessorTime.TotalMilliseconds};}}
        static async Task Click(Control c,Point p){PostMessage(c.Handle,0x200,IntPtr.Zero,new IntPtr((p.Y<<16)|(p.X&65535)));PostMessage(c.Handle,0x201,new IntPtr(1),new IntPtr((p.Y<<16)|(p.X&65535)));PostMessage(c.Handle,0x202,IntPtr.Zero,new IntPtr((p.Y<<16)|(p.X&65535)));await Task.Delay(45);}
        static async Task ClickNative(IntPtr h,Point p){PostMessage(h,0x200,IntPtr.Zero,new IntPtr((p.Y<<16)|(p.X&65535)));PostMessage(h,0x201,new IntPtr(1),new IntPtr((p.Y<<16)|(p.X&65535)));PostMessage(h,0x202,IntPtr.Zero,new IntPtr((p.Y<<16)|(p.X&65535)));await Task.Delay(80);}
        static async Task DragHorizontal(object host)
        {
            object bars=Prop<object>(host,"Scrollbars");Control bar=Field<Control>(bars,"Horizontal");
            await Wait(()=>{bars.GetType().GetMethod("Update",flags).Invoke(bars,null);return bar.Visible;});
            Rectangle thumb=Prop<Rectangle>(bar,"Thumb");Point start=new Point(thumb.Left+thumb.Width/2,bar.Height/2);int end=4+(int)((bar.Width-8-thumb.Width)*.55)+thumb.Width/2;
            SendMessage(bar.Handle,0x201,new IntPtr(1),new IntPtr((start.Y<<16)|start.X));SendMessage(bar.Handle,0x200,new IntPtr(1),new IntPtr((start.Y<<16)|end));SendMessage(bar.Handle,0x202,IntPtr.Zero,new IntPtr((start.Y<<16)|end));await Task.Delay(300);
            object range=bars.GetType().GetMethod("Read",flags).Invoke(bars,new object[]{false});Check("actual_horizontal_thumb_drag",Field<int>(range,"pos")>20,Field<int>(range,"pos"));
        }
        [STAThread]static int Main(string[] args)
        {
            if(args.Contains("--isolated"))return IsolatedRunner.Run(args);
            if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 3;
            folder=Path.GetFullPath(Arg(args,"--out"));Directory.CreateDirectory(folder);Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(folder,"settings.json"));
            string fixture=Path.GetFullPath(Arg(args,"--fixture"));Directory.CreateDirectory(fixture);
            string[] names={"배수관로_종단면도_실시설계_검토의견반영_20261201_v2.dwg","배수관로_종단면도_실시설계_검토의견반영_20261201_v12.dwg","배수관로_종단면도_실시설계_검토의견반영_20261201_최종.dwg","현장조사_영문Mixed_검토의견_반영자료_최종.tar.gz","Design_Drainage_Review_Comments_Updated_v12.xlsx","한글_설계보고서_검토자료_보완사항_정리_v2.hwpx"};
            for(int i=0;i<180;i++){string p=Path.Combine(fixture,i.ToString("D3")+"_"+names[i%names.Length]);if(!File.Exists(p))File.WriteAllText(p,"Disposable native GUI fixture.");}
            var assembly=Assembly.LoadFrom(Path.GetFullPath(Arg(args,"--app")));type=assembly.GetType("ProjectExplorer.ExplorerForm");form=(Form)Activator.CreateInstance(type,new object[]{fixture,true});form.Location=new Point(30,30);form.Size=new Size(1280,860);
            form.Shown+=async delegate
            {
                try
                {
                    await Wait(()=>Host(0)!=null&&Field<int>(Host(0),"CompleteCount")>0);Call("RenameProject","하천정비 실시설계 검토",Color.FromArgb(60,132,160).ToArgb());Call("SetAppTheme",args.Contains("--light")?"light":"dark");Call("SetPaneCount",4,true);
                    bool firstPaintProbe=Host(0).GetType().GetProperty("PaintedNameRows",flags)!=null;
                    if(firstPaintProbe){await Wait(()=>Prop<int>(Host(0),"PaintedNameRows")>0);Check("first_frame_has_names",Prop<int>(Host(0),"PaintedNameRows")>0,new{nativeFirstPaint=Prop<double>(Host(0),"FirstFilePaintMs"),firstNamePaint=Field<double>(Host(0),"FirstNamePaintMs"),rows=Prop<int>(Host(0),"PaintedNameRows")});Capture("대기_첫파일paint");}
                    await Task.Delay(350);Capture("4분할_대기");
                    Control waitingGrid=All(form).FirstOrDefault(c=>c.GetType().Name=="PaneGrid");
                    if(waitingGrid!=null){await Click(waitingGrid,new Point(50,waitingGrid.Height/4));await Wait(()=>Host(1)!=null&&!Prop<bool>(Host(1),"IsBusy")&&Prop<int>(Host(1),"PaintedNameRows")>0);Check("grid_opens_waiting_panel",Prop<int>(form,"ActivePaneIndex")==1,Prop<int>(Host(1),"PaintedNameRows"));Capture("대기_그리드로_패널2");}
                    for(int i=0;i<4;i++){await Ready(i);if(firstPaintProbe){await Wait(()=>Prop<int>(Host(i),"PaintedNameRows")>0);Check("opened_frame_has_names_"+i,true,new{pane=i,nativeFirstPaint=Prop<double>(Host(i),"FirstFilePaintMs"),firstNamePaint=Field<double>(Host(i),"FirstNamePaintMs"),rows=Prop<int>(Host(i),"PaintedNameRows")});}}Call("SetActivePane",0,true);Host(0).GetType().GetMethod("SelectIndex").Invoke(Host(0),new object[]{1,false});await Task.Delay(350);
                    for(int i=0;i<4;i++)records.Add(new{metrics=Metrics(i)});Capture("4분할_기본");records.Add(new{resources="fourViews",value=Resources()});var idleCpu=Process.GetCurrentProcess().TotalProcessorTime;var idleWatch=Stopwatch.StartNew();await Task.Delay(1200);records.Add(new{idleMs=idleWatch.Elapsed.TotalMilliseconds,cpuMs=(Process.GetCurrentProcess().TotalProcessorTime-idleCpu).TotalMilliseconds,resources=Resources()});
                    Control grid=All(form).FirstOrDefault(c=>c.GetType().Name=="PaneGrid");
                    if(grid!=null)
                    {
                        var draw=assembly.GetType("ProjectExplorer.ShellDarkView");var middle=draw.GetMethod("MiddleName",BindingFlags.Static|BindingFlags.NonPublic);foreach(string name in names){string fitted=(string)middle.Invoke(null,new object[]{name,SystemFonts.MessageBoxFont,230});Check("middle_suffix",fitted.EndsWith(name.EndsWith(".tar.gz")?".tar.gz":name.Substring(name.LastIndexOf('_'))),new{original=name,display=fitted,width=230});}
                        IntPtr nativeList=Prop<IntPtr>(Host(0),"ListWindow"),text=Marshal.AllocHGlobal(2048),info=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TipInfo)));
                        try{Marshal.StructureToPtr(new TipInfo{hdr=new Hdr{hwnd=nativeList,code=-158},text=text,max=1024,item=1},info,false);SendMessage(GetParent(nativeList),0x4E,IntPtr.Zero,info);string tooltip=Marshal.PtrToStringUni(text);Check("full_name_native_infotip",tooltip.Contains("_v12.dwg"),tooltip);}finally{Marshal.FreeHGlobal(info);Marshal.FreeHGlobal(text);}
                        grid.Focus();PostMessage(grid.Handle,0x100,new IntPtr((int)Keys.Right),new IntPtr(1));PostMessage(grid.Handle,0x100,new IntPtr((int)Keys.Enter),new IntPtr(1));await Task.Delay(100);Check("grid_keyboard",Prop<int>(form,"ActivePaneIndex")==1,Prop<int>(form,"ActivePaneIndex"));
                    }
                    for(int round=0;round<2;round++)for(int i=0;i<4;i++){if(grid!=null)await Click(grid,new Point(i%2==0?15:50,i/2==0?grid.Height/4:3*grid.Height/4));else await Click(Field<Control>(Pane(i),"Header"),new Point(25,15));Check("focus_click_"+i,Prop<int>(form,"ActivePaneIndex")==i,new{index=i});}
                    Call("SetActivePane",3,true);await Task.Delay(160);Capture("하단패널_포커스");
                    for(int i=0;i<4;i++){IntPtr focusList=Prop<IntPtr>(Host(Prop<int>(form,"ActivePaneIndex")),"ListWindow");PostMessage(focusList,0x100,new IntPtr((int)Keys.F6),new IntPtr(1));await Task.Delay(100);Check("F6_cycle",Prop<int>(form,"ActivePaneIndex")==i,Prop<int>(form,"ActivePaneIndex"));}
                    var up=All(form).OfType<Button>().First(b=>(b.AccessibleName??"").StartsWith("상위 폴더"));var back=All(form).OfType<Button>().First(b=>(b.AccessibleName??"").StartsWith("뒤로"));int other=Field<int>(Host(0),"NavigateRequests");await Click(up,new Point(15,15));await Wait(()=>Field<string>(Host(3),"LocationPath")==Path.GetDirectoryName(fixture));Check("lower_pane_up_scope",Field<int>(Host(0),"NavigateRequests")==other,Field<string>(Host(3),"LocationPath"));await Click(back,new Point(15,15));await Wait(()=>Field<string>(Host(3),"LocationPath")==fixture);
                    Call("SetAppTheme",args.Contains("--light")?"dark":"light");await Task.Delay(150);Check("theme_keeps_active",Prop<int>(form,"ActivePaneIndex")==3,3);Call("SetAppTheme",args.Contains("--light")?"light":"dark");
                    form.Size=new Size(840,700);await Task.Delay(300);Capture("좁은폭_긴이름");records.Add(new{narrow=Metrics(3)});
                    IntPtr list=Prop<IntPtr>(Host(3),"ListWindow");SendMessage(list,0x101E,IntPtr.Zero,new IntPtr(780));await DragHorizontal(Host(3));Capture("overflow_가로스크롤");records.Add(new{scrolled=Metrics(3)});
                    form.Size=new Size(1280,860);await Task.Delay(350);Capture("overflow_리사이즈복원");records.Add(new{restored=Metrics(3)});
                    Call("SetPaneCount",1,true);await Ready(0);await Task.Delay(250);Capture("넓은폭_전체열");records.Add(new{wide=Metrics(0)});
                    if(grid!=null){IntPtr wideList=Prop<IntPtr>(Host(0),"ListWindow"),header=SendMessage(wideList,0x101F,IntPtr.Zero,IntPtr.Zero);RECT edge=Rect(header,0x1207,2,0);int initial=SendMessage(wideList,0x101D,new IntPtr(2),IntPtr.Zero).ToInt32();int x=edge.Right-1;PostMessage(header,0x201,new IntPtr(1),new IntPtr((8<<16)|x));PostMessage(header,0x200,new IntPtr(1),new IntPtr((8<<16)|(x+42)));PostMessage(header,0x202,IntPtr.Zero,new IntPtr((8<<16)|(x+42)));await Task.Delay(150);int manual=SendMessage(wideList,0x101D,new IntPtr(2),IntPtr.Zero).ToInt32();await ClickNative(header,new Point(50,8));form.Size=new Size(840,700);await Task.Delay(200);form.Size=new Size(1280,860);await Task.Delay(250);int restored=SendMessage(wideList,0x101D,new IntPtr(2),IntPtr.Zero).ToInt32();Check("native_manual_width_restore",manual>=initial+20&&restored==manual,new{before=initial,manual=manual,restored=restored});Capture("수동열폭_정렬_복원");}
                    list=Prop<IntPtr>(Host(0),"ListWindow");Host(0).GetType().GetMethod("SelectIndex").Invoke(Host(0),new object[]{1,false});Host(0).GetType().GetMethod("FocusView").Invoke(Host(0),null);PostMessage(list,0x100,new IntPtr((int)Keys.F2),new IntPtr(1));await Task.Delay(180);IntPtr edit=Native.FindWindowEx(list,IntPtr.Zero,"Edit",null);Check("native_F2",edit!=IntPtr.Zero,new{edit=edit.ToInt64()});if(edit!=IntPtr.Zero){if(firstPaintProbe){IntPtr plain=Field<IntPtr>(Field<object>(Host(0),"dark"),"paintFont");Check("native_F2_ui_font",SendMessage(edit,0x31,IntPtr.Zero,IntPtr.Zero)==plain,new{expected=plain.ToInt64(),actual=SendMessage(edit,0x31,IntPtr.Zero,IntPtr.Zero).ToInt64()});Capture("네이티브_F2_편집");}PostMessage(edit,0x100,new IntPtr((int)Keys.Escape),new IntPtr(1));await Task.Delay(80);}
                    Call("SetPaneCount",4,true);for(int i=0;i<4;i++)await Ready(i);Call("SetActivePane",3,true);list=Prop<IntPtr>(Host(3),"ListWindow");
                    IntPtr rowState=IntPtr.Zero,oldState=IntPtr.Zero;
                    if(args.Contains("--state-rows")){object draw=Field<object>(Host(3),"dark");draw.GetType().GetMethod("DetailsRowMetrics",flags).Invoke(draw,new object[]{false});rowState=ImageList_Create(1,28,0x20,1,1);oldState=SendMessage(list,0x1003,new IntPtr(2),rowState);await Task.Delay(200);records.Add(new{stateRows=Metrics(3),originalStateList=oldState.ToInt64()});Capture("state_row_probe");}
                    PaintProfile listProfile=null,parentProfile=null;int nameLookups=0;Func<int,string> originalResolver=null;object profileDraw=null;
                    if(args.Contains("--profile-render")){listProfile=new PaintProfile(list);parentProfile=new PaintProfile(GetParent(list));profileDraw=Field<object>(Host(3),"dark");originalResolver=Field<Func<int,string>>(profileDraw,"ResolveName");profileDraw.GetType().GetField("ResolveName",flags).SetValue(profileDraw,(Func<int,string>)delegate(int index){nameLookups++;return originalResolver(index);});}
                    var cpu=Process.GetCurrentProcess().TotalProcessorTime;var watch=Stopwatch.StartNew();var latencies=new List<double>();
                    object directBars=Prop<object>(Host(3),"Scrollbars");
                    for(int i=0;i<180;i++){var frame=Stopwatch.StartNew();if(args.Contains("--direct-wheel")){object range=directBars.GetType().GetMethod("Read",flags).Invoke(directBars,new object[]{true});directBars.GetType().GetMethod("Move",flags).Invoke(directBars,new object[]{true,Field<int>(range,"pos")+(i%2==0?-3:3),false});}else SendMessage(list,0x20A,new IntPtr(unchecked((int)((i%2==0?120:-120)<<16))),IntPtr.Zero);SendMessage(list,0x200,IntPtr.Zero,new IntPtr(((35+i%7*30)<<16)|80));latencies.Add(frame.Elapsed.TotalMilliseconds);await Task.Delay(16);}
                    records.Add(new{interaction="180 wheel+hover messages",elapsedMs=watch.Elapsed.TotalMilliseconds,cpuMs=(Process.GetCurrentProcess().TotalProcessorTime-cpu).TotalMilliseconds,latencyMs=latencies,resources=Resources()});
                    if(listProfile!=null){records.Add(new{profile=new{listPaintCount=listProfile.paints,listPaintMs=listProfile.paintMs,parentPreCount=parentProfile.pre,parentPreMs=parentProfile.preMs,parentPostCount=parentProfile.post,parentPostMs=parentProfile.postMs,itemCalls=listProfile.items,itemMs=listProfile.itemMs,nameLookups=nameLookups,cacheCount=((System.Collections.IDictionary)Field<object>(profileDraw,"nameCache")).Count,lastFit=Field<string>(profileDraw,"fitTrace")}});listProfile.Dispose();parentProfile.Dispose();profileDraw.GetType().GetField("ResolveName",flags).SetValue(profileDraw,originalResolver);}
                    if(rowState!=IntPtr.Zero){SendMessage(list,0x1003,new IntPtr(2),oldState);ImageList_Destroy(rowState);Field<object>(Host(3),"dark").GetType().GetMethod("DetailsRowMetrics",flags).Invoke(Field<object>(Host(3),"dark"),new object[]{true});}
                    var ids=new List<string>();ids.Add(Prop<string>(form,"CurrentProjectId"));var paints=new Dictionary<string,long>();paints[ids[0]]=Prop<long>(Host(3),"FilePaintCount");for(int i=0;i<2;i++){string id=(string)Call("CreateProject","전환 검토 "+i,fixture,Color.FromArgb(142,110,154).ToArgb());ids.Add(id);await Ready(0);paints[id]=Prop<long>(Host(0),"FilePaintCount");}
                    var switches=new List<double>();var reactions=new List<double>();for(int i=0;i<30;i++){string id=ids[i%3];long before=paints[id];var w=Stopwatch.StartNew();Call("SwitchProject",id);reactions.Add(w.Elapsed.TotalMilliseconds);await Wait(()=>Host(Prop<int>(form,"ActivePaneIndex"))!=null&&!Prop<bool>(Host(Prop<int>(form,"ActivePaneIndex")),"IsBusy")&&Prop<long>(Host(Prop<int>(form,"ActivePaneIndex")),"FilePaintCount")>before);switches.Add(w.Elapsed.TotalMilliseconds);paints[id]=Prop<long>(Host(Prop<int>(form,"ActivePaneIndex")),"FilePaintCount");}
                    records.Add(new{switchesMs=switches,reactionMs=reactions,resources=Resources()});
                }
                catch(Exception ex){failures++;records.Add(new{error=ex.ToString()});}
                finally{File.WriteAllText(Path.Combine(folder,"261201_density_results.json"),new JavaScriptSerializer().Serialize(new{app=assembly.Location,theme=args.Contains("--light")?"light":"dark",cache="new process; OS cache not flushed",desktop=IsolatedRunner.CurrentDesktopName(),failures=failures,records=records}));form.Close();}
            };
            Application.Run(form);return failures==0?0:1;
        }
    }
}
