using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ComData=System.Runtime.InteropServices.ComTypes.IDataObject;

namespace ProjectExplorer
{
    [ComImport,Guid("00000122-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IProbeDropTarget
    {
        [PreserveSig]int DragEnter(ComData data,uint keys,POINT point,ref uint effect);
        [PreserveSig]int DragOver(uint keys,POINT point,ref uint effect);
        [PreserveSig]int DragLeave();
        [PreserveSig]int Drop(ComData data,uint keys,POINT point,ref uint effect);
    }
    [ComImport,Guid("000214E6-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IProbeShellFolder
    {
        [PreserveSig]int ParseDisplayName(IntPtr hwnd,IntPtr context,[MarshalAs(UnmanagedType.LPWStr)]string name,ref uint eaten,out IntPtr pidl,ref uint attributes);
        [PreserveSig]int EnumObjects(IntPtr hwnd,uint flags,out IntPtr enumerator);
        [PreserveSig]int BindToObject(IntPtr pidl,IntPtr context,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out object result);
        [PreserveSig]int BindToStorage(IntPtr pidl,IntPtr context,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out object result);
        [PreserveSig]int CompareIDs(IntPtr parameter,IntPtr first,IntPtr second);
        [PreserveSig]int CreateViewObject(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out object result);
    }
    [ComVisible(true),Guid("00000121-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IProbeDropSource
    {
        [PreserveSig]int QueryContinueDrag([MarshalAs(UnmanagedType.Bool)]bool escape,uint keys);
        [PreserveSig]int GiveFeedback(uint effect);
    }
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    internal sealed class TimedProbeSource:IProbeDropSource
    {
        internal Action Enter,Observe;
        internal Action<string> Trace;
        internal bool Seen;
        public int QueryContinueDrag(bool escape,uint keys)
        {
            if(!Seen)
            {
                Seen=true;if(Trace!=null)Trace("query_enter");Enter();if(Trace!=null)Trace("enter_done");var clock=Stopwatch.StartNew();
                // Deliberately pump within a real OLE callback on the private desktop.
                // This measures production UI fade without synthesizing user input.
                while(clock.ElapsedMilliseconds<130){Application.DoEvents();Thread.Sleep(1);}if(Trace!=null)Trace("pump_done");if(Observe!=null)Observe();if(Trace!=null)Trace("observe_done");
            }
            return 0x40101;
        }
        public int GiveFeedback(uint effect){return 0x40102;}
    }
    internal sealed class RecordingOutput:IOutputAdapter
    {
        internal int Calls;
        internal PrintRequest Last;
        internal string FailExtension;
        public PrintOutcome Submit(PrintRequest r){Calls++;Last=r;bool fail=r.File.EndsWith("fail.pdf")||Path.GetExtension(r.File)==FailExtension;return new PrintOutcome {Accepted=!fail,Message=fail?"의도된 부분 실패 · 실제 큐 없음":"테스트 더블 완료 · 실제 큐 없음"};}
    }
    internal static partial class Probe
    {
        [DllImport("ole32.dll")]static extern int DoDragDrop(ComData data,IProbeDropSource source,uint allowed,out uint effect);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetProp(IntPtr hwnd,string key);
        static async Task ActionsResource(string stage)
        {
            await Task.Delay(1800);
            using(var p=Process.GetCurrentProcess())
            {
                var cpu=p.TotalProcessorTime;var watch=Stopwatch.StartNew();await Task.Delay(3000);p.Refresh();double core=(p.TotalProcessorTime-cpu).TotalMilliseconds/watch.Elapsed.TotalMilliseconds*100;
                result.Performance.Add(new System.Collections.Generic.Dictionary<string,object>{{"kind","workspace_resource"},{"stage",stage},{"settleMs",1800},{"privateMiB",p.PrivateMemorySize64/1048576.0},{"workingSetMiB",p.WorkingSet64/1048576.0},{"cpuOneCorePct",core},{"cpuMachinePct",core/Environment.ProcessorCount},{"logicalProcessors",Environment.ProcessorCount},{"sampleMs",watch.Elapsed.TotalMilliseconds},{"handles",p.HandleCount},{"gdi",GetGuiResources(p.Handle,0)},{"user",GetGuiResources(p.Handle,1)},{"liveHosts",form.LiveBrowserCount},{"liveCom",ExplorerHost.LiveComBrowsers},{"nativeHwnd",form.LiveNativeWindows},{"lifecycle",form.LifecycleStatus}});
            }
        }
        static void CaptureActions(Form popup,string suffix)
        {
            form.Refresh();if(popup!=null){popup.Refresh();foreach(Control child in Descendants(popup))child.Refresh();}
            using(var bitmap=new Bitmap(form.Width,form.Height))
            {
                using(var g=Graphics.FromImage(bitmap))
                {
                    IntPtr hdc=g.GetHdc();try{Native.PrintWindow(form.Handle,hdc,0);}finally{g.ReleaseHdc(hdc);}
                    if(popup!=null&&popup.Visible)using(var part=new Bitmap(popup.Width,popup.Height))
                    {using(var pg=Graphics.FromImage(part)){IntPtr dc=pg.GetHdc();try{Native.PrintWindow(popup.Handle,dc,0);}finally{pg.ReleaseHdc(dc);}}if(popup is DragChip)part.Save(Path.Combine(output,DateTime.Today.ToString("yyMMdd")+"_2단계_드래그_고스트_원본.png"));g.DrawImageUnscaled(part,popup.Left-form.Left,popup.Top-form.Top);}
                }
                bitmap.Save(Path.Combine(output,DateTime.Today.ToString("yyMMdd")+"_2단계_"+suffix+".png"));
            }
        }
        static async Task ActionsSmoke()
        {
            form.Location=new Point(30,30);form.Size=new Size(1280,860);
            Check("actions_initial_lazy",form.QuickDrop==null&&!form.DockVisible&&form.LiveBrowserCount==0,new {views=form.LiveBrowserCount,quickCreated=form.QuickDrop!=null});
            string folder=Path.Combine(root,"QuickDrop"),target=Path.Combine(root,"NativeTarget");Directory.CreateDirectory(folder);Directory.CreateDirectory(target);
            for(int i=0;i<96;i++)File.WriteAllText(Path.Combine(folder,i.ToString("D3")+"_한글_긴_받은파일_설계검토_20261202_v1.txt"),"Disposable exact content "+i);
            Directory.CreateDirectory(Path.Combine(folder,"폴더만"));
            var host=await Add(folder);form.SetPaneCount(4);await OpenPanes(4);form.SetActivePane(0,true);await Go(form.ActiveHost,folder);host=form.ActiveHost;
            form.Hide();await ActionsResource("actions_4_views_before_hidden");form.Show();await Task.Delay(100);
            var windows=Enumerable.Range(0,4).Select(i=>form.Pane(i).ActiveHost.ViewWindow()).ToArray();var bounds=Enumerable.Range(0,4).Select(i=>form.Pane(i).ActiveHost.Bounds).ToArray();
            ActionStore.Patch(s=>s.QuickFolders["downloads"]=folder);
            foreach(string theme in new[]{"light","dark"})
            {
                form.SetAppTheme(theme);
                var shortcut=Descendants(form).OfType<Button>().First(b=>b.AccessibleName=="다운로드 Quick Drop");await Mouse(shortcut,new Point(60,16));
                Check("quick_real_click_"+theme,await Until(()=>form.QuickDrop!=null&&form.QuickDrop.Visible&&!form.QuickDrop.Loading&&form.QuickDrop.Files.ItemCount(false)==97,8000),form.QuickDrop==null?"null":form.QuickDrop.ReadError);
                if(form.QuickDrop==null)throw new Exception("Quick Drop missing");
                result.Performance.Add(new System.Collections.Generic.Dictionary<string,object>{{"kind","quick_open"},{"theme",theme},{"items",97},{"openToShownMs",form.QuickDrop.OpenToShownMs},{"openToItemsMs",form.QuickDrop.OpenToItemsMs},{"note","Click handler entry including lazy constructor to Show return; separately LoadFolder to list population. Neither measures compositor presentation."}});
                CaptureActions(form.QuickDrop,theme+"_팝오버_4분할");
                Check("quick_no_layout_or_views_"+theme,Enumerable.Range(0,4).All(i=>form.Pane(i).ActiveHost.ViewWindow()==windows[i]&&form.Pane(i).ActiveHost.Bounds==bounds[i]),form.LiveBrowserCount);
                var escape=Message.Create(form.QuickDrop.Files.Handle,0x100,new IntPtr(27),IntPtr.Zero);Check("quick_escape_"+theme,form.QuickDrop.PreFilterMessage(ref escape)&&!form.QuickDrop.Visible,"Escape message");
                await Mouse(shortcut,new Point(60,16));await Until(()=>!form.QuickDrop.Loading,8000);
                var click=Message.Create(form.Handle,0x201,new IntPtr(1),IntPtr.Zero);form.QuickDrop.PreFilterMessage(ref click);Check("quick_outside_click_"+theme,!form.QuickDrop.Visible,"Outside managed/native message");
            }
            foreach(int dpi in new[]{96,144,192})
            {int six=6*dpi/96;Check("quick_threshold_"+dpi,!QuickDropWindow.BeyondThreshold(Point.Empty,new Point(six,0),dpi)&&QuickDropWindow.BeyondThreshold(Point.Empty,new Point(six+1,0),dpi),new{dpi=dpi,boundary=six,trigger=six+1});}
            form.OpenQuickDrop("downloads",folder);await Until(()=>!form.QuickDrop.Loading,6000);var openFolder=Descendants(form.QuickDrop).OfType<Button>().First(b=>b.AccessibleName=="Quick Drop 폴더 전체 탐색");await Mouse(openFolder,new Point(50,15));Check("quick_full_folder_real_button",!form.QuickDrop.Visible&&await Until(()=>form.ActiveHost.CanInteract&&form.ActiveHost.LocationPath==folder,6000),form.ActiveHost.LocationPath);
            using(var cancel=new CancellationTokenSource())
            {var missing=await Task.Run(()=>QuickDropWindow.ReadFolder(Path.Combine(root,"missing"),cancel.Token));Check("quick_missing_recovery",missing.Error!=null,missing.Error);}
            string denied=Path.Combine(root,"DeniedQuickDrop");Directory.CreateDirectory(denied);var access=Directory.GetAccessControl(denied);
            try
            {
                var blocked=Directory.GetAccessControl(denied);blocked.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User,System.Security.AccessControl.FileSystemRights.ListDirectory,System.Security.AccessControl.AccessControlType.Deny));Directory.SetAccessControl(denied,blocked);
                var deniedRead=await Task.Run(()=>QuickDropWindow.ReadFolder(denied,CancellationToken.None));Check("quick_permission_recovery",deniedRead.Error!=null,deniedRead.Error??"Unexpected enumeration permission");
            }
            finally{Directory.SetAccessControl(denied,access);}
            string large=Path.Combine(root,"QuickLarge");Directory.CreateDirectory(large);for(int i=0;i<405;i++)File.WriteAllText(Path.Combine(large,i+".txt"),"fixture");
            var limited=QuickDropWindow.ReadFolder(large,CancellationToken.None);Check("quick_bounded_400",limited.Files.Count==400&&limited.Limited,limited.Files.Count);
            form.OpenQuickDrop("downloads",large);form.QuickDrop.Dismiss();form.OpenQuickDrop("downloads",folder);await Until(()=>!form.QuickDrop.Loading,8000);Check("quick_stale_open_close",form.QuickDrop.Files.ItemCount(false)==97&&form.QuickDrop.FolderPath==folder,form.QuickDrop.Files.ItemCount(false));
            // The large folder's Shell navigation has really started before the close; the reopen must wait for its own folder.
            form.QuickDrop.Dismiss();form.OpenQuickDrop("downloads",large);await Until(()=>form.QuickDrop.Files.IsBusy||form.QuickDrop.Files.LocationPath==large,4000);form.QuickDrop.Dismiss();form.OpenQuickDrop("downloads",folder);
            bool coveredAtOpen=form.QuickDrop.Covered&&!form.QuickDrop.Interactive&&form.QuickDrop.Loading;form.QuickDrop.StartSelectionDrag();bool noEarlyDrag=!form.QuickDrop.IsDragging;
            await Until(()=>!form.QuickDrop.Loading,8000);Check("quick_stale_started_navigation",coveredAtOpen&&noEarlyDrag&&!form.QuickDrop.Covered&&form.QuickDrop.Interactive&&form.QuickDrop.Files.ItemCount(false)==97&&QuickDropWindow.NormalizePath(form.QuickDrop.FolderPath)==QuickDropWindow.NormalizePath(folder),new{coveredAtOpen=coveredAtOpen,noEarlyDrag=noEarlyDrag,items=form.QuickDrop.Files.ItemCount(false),path=form.QuickDrop.FolderPath});
            foreach(string theme in new[]{"light","dark"})
            {
                // Evidence frame: the large folder fully shown, closed, then another folder opened; captured at 0 s.
                form.SetAppTheme(theme);form.QuickDrop.Dismiss();form.OpenQuickDrop("downloads",large);await Until(()=>form.QuickDrop.Files.CanInteract&&form.QuickDrop.Files.LocationPath==large&&form.QuickDrop.Files.ItemCount(false)>=400,8000);
                form.QuickDrop.Dismiss();form.OpenQuickDrop("downloads",folder);bool coveredNow=form.QuickDrop.Covered&&!form.QuickDrop.Interactive;form.QuickDrop.StartSelectionDrag();bool idle=!form.QuickDrop.IsDragging;CaptureActions(form.QuickDrop,theme+"_큰폴더_닫고_재열기_0초");
                await Until(()=>!form.QuickDrop.Loading,8000);Check("quick_reopen_after_large_"+theme,coveredNow&&idle&&form.QuickDrop.Interactive&&form.QuickDrop.Files.ItemCount(false)==97&&form.QuickDrop.FolderPath==folder,new{coveredNow=coveredNow,items=form.QuickDrop.Files.ItemCount(false),path=form.QuickDrop.FolderPath});
            }
            Check("quick_path_normalize",QuickDropWindow.NormalizePath(folder+"\\")==QuickDropWindow.NormalizePath(folder.ToLowerInvariant())&&QuickDropWindow.NormalizePath("%TEMP%")==QuickDropWindow.NormalizePath(Path.GetTempPath()),QuickDropWindow.NormalizePath(folder));
            var popup=form.QuickDrop;string source=Directory.GetFiles(popup.FolderPath).First();
            var data=new DataObject(DataFormats.FileDrop,new[]{source});data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes(1)));
            IntPtr dragSourceHwnd=popup.Files.Handle;
            popup.BeginProbeDrag(source);var probeSource=new TimedProbeSource {Trace=t=>File.AppendAllText(Path.Combine(output,"261202_ole_trace.txt"),t+"\r\n"),Enter=popup.EnterOle,Observe=delegate{Check("quick_drag_alive_while_hidden",!popup.Visible&&!popup.IsDisposed&&popup.IsDragging&&popup.Files.Handle==dragSourceHwnd&&Native.IsWindow(dragSourceHwnd),"Source HWND remains alive in actual OLE callback");var chip=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f is DragChip);Check("quick_ghost_non_hittest",chip!=null&&Native.SendMessage(chip.Handle,0x84,IntPtr.Zero,IntPtr.Zero).ToInt32()==-1,"HTTRANSPARENT, layered no-activate overlay");CaptureActions(chip,"드래그_고스트_닫힘");}};
            uint dragEffect;int dragHr;
            IntPtr wakeHandle=popup.Files.Handle;var wake=Task.Run(async delegate{await Task.Delay(200);File.AppendAllText(Path.Combine(output,"261202_ole_trace.txt"),"background_post\r\n");PostMessage(wakeHandle,0x100,new IntPtr(27),new IntPtr(1));});
            File.AppendAllText(Path.Combine(output,"261202_ole_trace.txt"),"before_native\r\n");dragHr=DoDragDrop((ComData)data,probeSource,1,out dragEffect);await wake;
            Check("quick_actual_ole_cancel",dragHr==0x40101&&probeSource.Seen&&File.Exists(source),new{hr=dragHr,effect=dragEffect});
            Check("quick_drag_fade_within_150",popup.HiddenMs>=popup.OleEnteredMs&&popup.HiddenMs-popup.OleEnteredMs<=150,new{triggerMs=popup.TriggerMs,oleMs=popup.OleEnteredMs,previewMs=popup.PreviewMs,hiddenMs=popup.HiddenMs,deltaMs=popup.HiddenMs-popup.OleEnteredMs});
            result.Performance.Add(new System.Collections.Generic.Dictionary<string,object>{{"kind","quick_drag"},{"triggerMs",popup.TriggerMs},{"oleEnteredMs",popup.OleEnteredMs},{"previewMs",popup.PreviewMs},{"hiddenMs",popup.HiddenMs},{"note","Real OLE QueryContinueDrag with isolated callback pumping; no physical pointer or compositor timestamp. Native target tested separately."}});
            popup.EndDrag();form.OpenQuickDrop("downloads",folder);await Until(()=>!popup.Loading&&popup.Files.ItemCount(false)==97,8000);Check("quick_reopen_after_cancel",popup.Visible&&popup.Files.ItemCount(false)==97&&!popup.IsDragging,popup.Files.ItemCount(false));popup.Dismiss();
            form.SetActivePane(0,true);await Go(form.ActiveHost,target);await Until(()=>form.ActiveHost.CanInteract,6000);var targetHost=form.ActiveHost;
            object view=null,folderView=null,nativeFolder=null,dropObject=null;
            try
            {
                view=targetHost.View(typeof(IShellView).GUID);folderView=targetHost.View(typeof(IFolderView).GUID);Guid folderId=typeof(IProbeShellFolder).GUID;Native.Check(((IFolderView)folderView).GetFolder(ref folderId,out nativeFolder));
                Guid iid=typeof(IProbeDropTarget).GUID;Native.Check(((IProbeShellFolder)nativeFolder).CreateViewObject(targetHost.ViewWindow(),ref iid,out dropObject));
                var drop=(IProbeDropTarget)dropObject;
                Point pt=targetHost.PointToScreen(new Point(35,80));POINT point=new POINT {X=pt.X,Y=pt.Y};uint effect=1;
                int enter=drop.DragEnter((ComData)data,8,point,ref effect);drop.DragLeave();await Task.Delay(80);Check("quick_native_cancel_no_copy",enter>=0&&!File.Exists(Path.Combine(target,Path.GetFileName(source))),new{hr=enter,effect=effect});
                effect=1;Native.Check(drop.DragEnter((ComData)data,9,point,ref effect));Native.Check(drop.DragOver(9,point,ref effect));int hr=drop.Drop((ComData)data,8,point,ref effect);string dest=Path.Combine(target,Path.GetFileName(source));bool copied=await Until(()=>File.Exists(dest),6000);
                Check("quick_native_cf_hdrop_copy",hr>=0&&effect==1&&copied&&File.Exists(source)&&File.ReadAllText(source)==File.ReadAllText(dest)&&targetHost==host,new{hr=hr,effect=effect,name=Path.GetFileName(source),copied=copied,sourceRemains=File.Exists(source),targetPane=form.ActivePaneIndex,sameExplorerHost=targetHost==host});
            }
            finally{Native.Release(dropObject);Native.Release(nativeFolder);Native.Release(folderView);Native.Release(view);}
            Pending("quick_pointer_routing_acceptance","OLE callback and native ExplorerView IDropTarget CF_HDROP copy/cancel were exercised separately. Physical cursor path through the faded HWND is not injected because user input/cursor changes are prohibited; compositor timing and actual 150% monitor DPI remain unmeasured. Copy only; move/link modifiers deliberately unsupported.");
            form.SetActivePane(0,true);host=form.ActiveHost;await Go(host,folder);await Until(()=>host.ItemCount(false)==97,4000);
            // Select a real file by index after discovering its Shell order.
            for(int i=0;i<host.ItemCount(false);i++){host.SelectIndex(i,false);if(host.SelectedPaths().Any(File.Exists))break;}
            form.UpdateState();Check("dock_file_visible",await Until(()=>form.DockVisible,4000),form.DockSnapshot==null?"none":form.DockSnapshot.Summary);
            foreach(string theme in new[]{"light","dark"}){form.SetAppTheme(theme);await Task.Delay(150);CaptureActions(null,theme+"_선택액션바");}
            var scope=form.DockSnapshot;Check("dock_snapshot_scope",scope!=null&&scope.ProjectId==form.CurrentProjectId&&scope.ProjectPath==folder&&scope.Files.All(File.Exists),scope==null?"none":scope.Summary);
            string firstSelected=scope.Files[0];for(int i=0;i<host.ItemCount(false);i++){host.SelectIndex(i,false);if(host.SelectedPaths().Any(p=>File.Exists(p)&&p!=firstSelected))break;}form.UpdateState();await Until(()=>form.DockVisible&&form.DockSnapshot.Files[0]!=firstSelected,3000);Check("dock_same_count_new_file",form.DockVisible&&form.DockSnapshot.Files[0]!=firstSelected,new{dock=form.DockSnapshot==null?"none":form.DockSnapshot.Files[0],actual=host.SelectedPaths()});
            for(int i=0;i<host.ItemCount(false);i++){host.SelectIndex(i,false);if(host.SelectedPaths().Any(Directory.Exists))break;}form.UpdateState();await Task.Delay(100);Check("dock_folder_only_hidden",!form.DockVisible,host.SelectedPaths());
            object clearView=host.View(typeof(IFolderView).GUID);try{((IFolderView)clearView).SelectItem(-1,4);}finally{Native.Release(clearView);}form.UpdateState();await Task.Delay(80);Check("dock_none_hidden",!form.DockVisible&&host.ItemCount(true)==0,host.ItemCount(true));
            for(int i=0;i<host.ItemCount(false);i++){host.SelectIndex(i,false);if(host.SelectedPaths().Any(File.Exists))break;}form.UpdateState();await Until(()=>form.DockVisible,3000);
            form.SetActivePane(2,false);form.UpdateState();await Task.Delay(100);Check("dock_panel_scope_change",!form.DockVisible||form.DockSnapshot.PaneName==form.Pane(2).PaneName,form.DockVisible);
            form.SetActivePane(0,true);form.UpdateState();await Until(()=>form.DockVisible,3000);form.HandleShortcut(Keys.F2);Check("dock_f2_immediate_hide",!form.DockVisible,"F2 pre-translation");
            host.SelectIndex(host.SelectedIndex(),true);await Until(()=>host.HasEditWindow,2000);form.UpdateState();Check("dock_inline_f2_hidden",!form.DockVisible,host.HasEditWindow);IntPtr edit=FindEdit(host.ViewWindow());if(edit!=IntPtr.Zero){Native.SendMessage(edit,0x100,new IntPtr(27),IntPtr.Zero);Native.SendMessage(edit,0x101,new IntPtr(27),IntPtr.Zero);}await Task.Delay(120);
            FileScope captured=scope;string[] originals=captured.Files.ToArray();string drafts=Path.Combine(root,"Drafts");string first=DraftWriter.Create(captured,drafts,"start","","","");string second=DraftWriter.Create(captured,drafts,"start","","","");string mail=DraftWriter.Create(captured,drafts,"mail","","","");
            string originalProject=form.CurrentProjectId;string projectB=form.CreateProject("분리된 검증 프로젝트",target,Color.SteelBlue.ToArgb());await Task.Delay(100);form.SwitchProject(projectB);await ReadyPane(0);Check("dock_project_switch_snapshot",!form.DockVisible&&captured.ProjectId==originalProject&&captured.Files.SequenceEqual(originals),captured.Summary);await RemoveViaMenu();form.SwitchProject(originalProject);await ReadyPane(0);
            using(var rtf=new RichTextBox()){rtf.LoadFile(first);Check("draft_rtf_editable_snapshot",rtf.Text.Contains(captured.ProjectName)&&rtf.Text.Contains("발주처: ")&&rtf.Text.Contains(originals[0]),rtf.Text);}
            Check("draft_collision_and_eml",first!=second&&File.Exists(first)&&File.Exists(second)&&File.ReadAllText(mail).StartsWith("X-Unsent: 1")&&File.ReadAllText(mail).Contains("Content-Transfer-Encoding: base64"),new{first=Path.GetFileName(first),second=Path.GetFileName(second),mail=Path.GetFileName(mail)});
            string binary=Path.Combine(root,"첨부_한글_긴_이름_설계 검토_v7.bin"),empty=Path.Combine(root,"빈_첨부.txt");byte[] block=Enumerable.Range(0,65536).Select(i=>(byte)(i%251)).ToArray();using(var payload=new FileStream(binary,FileMode.CreateNew,FileAccess.Write))for(int i=0;i<128;i++)payload.Write(block,0,block.Length);File.WriteAllBytes(empty,new byte[0]);
            var attachmentScope=new FileScope(captured.ProjectId,captured.ProjectName,captured.ProjectPath,captured.PaneName,new[]{originals[0],binary,empty});var mimeClock=Stopwatch.StartNew();string largeMail=await Task.Run(()=>DraftWriter.Create(attachmentScope,drafts,"mail","","",""));
            File.WriteAllText(Path.Combine(output,"261202_mime_manifest.json"),new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new{eml=largeMail,attachments=attachmentScope.Files}));
            Check("draft_mime_streaming_generated",new FileInfo(largeMail).Length>new FileInfo(binary).Length,new{sourceBytes=new FileInfo(binary).Length,emlBytes=new FileInfo(largeMail).Length,ms=mimeClock.Elapsed.TotalMilliseconds,note="Byte and Korean MIME filename verification uses tests/verify-eml.py independently."});
            int completedDrafts=Directory.GetFiles(drafts).Length;bool missingFailed=false,lockedFailed=false,cancelled=false;
            try{DraftWriter.Create(new FileScope(captured.ProjectId,captured.ProjectName,captured.ProjectPath,captured.PaneName,new[]{Path.Combine(root,"lost_attachment.bin")}),drafts,"mail","","","");}catch(IOException){missingFailed=true;}
            using(var locked=new FileStream(binary,FileMode.Open,FileAccess.Read,FileShare.None))try{DraftWriter.Create(attachmentScope,drafts,"mail","","","");}catch(IOException){lockedFailed=true;}
            using(var cancelDraft=new CancellationTokenSource()){cancelDraft.CancelAfter(5);try{await Task.Run(()=>DraftWriter.Create(attachmentScope,drafts,"mail","","","",cancelDraft.Token));}catch(OperationCanceledException){cancelled=true;}}
            Check("draft_missing_locked_cancel_cleanup",missingFailed&&lockedFailed&&cancelled&&Directory.GetFiles(drafts).Length==completedDrafts&&!Directory.GetFiles(drafts,"*.tmp").Any(),new{missingFailed,lockedFailed,cancelled,files=Directory.GetFiles(drafts).Length});
            foreach(string ext in new[]{".pdf",".xlsx",".hwpx",".dwg"})File.WriteAllText(Path.Combine(root,"혼합인쇄"+ext),"No real print fixture");
            var mixed=new FileScope(captured.ProjectId,captured.ProjectName,captured.ProjectPath,captured.PaneName,new[]{".pdf",".xlsx",".hwpx",".dwg"}.Select(e=>Path.Combine(root,"혼합인쇄"+e)));
            foreach(string theme in new[]{"light","dark"})
            {
                form.SetAppTheme(theme);using(var dialog=new PrintConfirmation(mixed)){dialog.Show(form);await Until(()=>dialog.Rows.Rows.Count==4,6000);CaptureActions(dialog,theme+"_혼합인쇄확인");Check("print_unchecked_no_submission_"+theme,dialog.Rows.Rows.Cast<DataGridViewRow>().All(r=>Equals(r.Cells["Confirm"].Value,false)),dialog.Rows.Rows.Count);dialog.Close();}
                using(var draft=new DraftDialog(captured)){draft.Show(form);await Task.Delay(150);CaptureActions(draft,theme+"_워크플로우초안");draft.Close();}
            }
            var uiAdapter=new RecordingOutput {FailExtension=".xlsx"};
            using(var confirmation=new PrintConfirmation(mixed,uiAdapter))
            {
                confirmation.Show(form);await Until(()=>confirmation.Rows.Rows.Count==4,6000);var grid=confirmation.Rows;
                Check("print_unsupported_disabled",grid.Rows[2].ReadOnly&&grid.Rows[3].ReadOnly&&Equals(grid.Rows[2].Cells["Confirm"].Tag,"unavailable"),"HWPX/DWG confirmation and all options are disabled");
                var choice=Descendants(confirmation).OfType<ComboBox>().First(c=>c.AccessibleName=="출력 프린터 선택");if(choice.Items.Count>0)choice.SelectedIndex=0;
                for(int i=0;i<2;i++){Rectangle r=grid.GetCellDisplayRectangle(0,i,true);await Mouse(grid,new Point(r.Left+r.Width/2,r.Top+r.Height/2));}
                grid.EndEdit();var submitButton=Descendants(confirmation).OfType<Button>().First(b=>b.AccessibleName=="확인 체크한 파일 실제 인쇄");await Mouse(submitButton,new Point(65,15));await Until(()=>uiAdapter.Calls==2&&grid.Enabled,5000);
                Check("print_real_ui_double_partial",uiAdapter.Calls==2&&grid.Rows[0].ReadOnly&&grid.Rows[1].ReadOnly&&Convert.ToString(grid.Rows[0].Cells["Result"].Value).Contains("완료")&&Convert.ToString(grid.Rows[1].Cells["Result"].Value).Contains("실패"),new{calls=uiAdapter.Calls,pdf=grid.Rows[0].Cells["Result"].Value,xlsx=grid.Rows[1].Cells["Result"].Value});
                await Mouse(submitButton,new Point(65,15));Check("print_real_ui_no_duplicate",uiAdapter.Calls==2,"Second mouse click cannot resubmit completed rows");CaptureActions(confirmation,"혼합인쇄_실제체크_더블_부분실패");confirmation.Close();
            }
            var profile=new OutputProfile {Paper="A3",Color="컬러",Sides="양면 짧은쪽",Fit="축소만",Printer="격리 테스트 프린터"};var batch=new PrintBatch();var adapter=new RecordingOutput();var request=new PrintRequest(Path.Combine(root,"ok.pdf"),profile);profile.Paper="A4";
            var ok=batch.Submit(request,adapter);var repeated=batch.Submit(request,adapter);var fail=batch.Submit(new PrintRequest(Path.Combine(root,"fail.pdf"),profile),adapter);
            Check("print_options_snapshot_partial_duplicate",ok.Accepted&&!repeated.Accepted&&!fail.Accepted&&adapter.Calls==2&&request.Profile.Paper=="A3",new{calls=adapter.Calls,tokens=WindowsOutputAdapter.SettingsTokens(request.Profile),repeat=repeated.Message});
            Check("print_supported_constraint_clear",WindowsOutputAdapter.Support("a.dwg").StartsWith("미지원")&&WindowsOutputAdapter.Support("a.hwpx").StartsWith("미지원")&&WindowsOutputAdapter.ValidatePrinter(new OutputProfile {Printer="nonexistent_fixture_printer"})!=null,new{dwg=WindowsOutputAdapter.Support("a.dwg"),hwpx=WindowsOutputAdapter.Support("a.hwpx"),pdf=WindowsOutputAdapter.Support("a.pdf"),xlsx=WindowsOutputAdapter.Support("a.xlsx")});
            string workspace=File.ReadAllText(ExplorerForm.SettingsPath);ActionStore.Patch(s=>s.Profiles[".pdf"]=request.Profile);await Task.WhenAll(Task.Run(()=>ActionStore.Patch(s=>s.QuickFolders["desktop"]=folder)),Task.Run(()=>ActionStore.Patch(s=>s.Profiles[".xlsx"]=profile)));
            var saved=ActionStore.Read();Check("actions_settings_concurrent_preserve",saved.Profiles.ContainsKey(".pdf")&&saved.Profiles.ContainsKey(".xlsx")&&saved.QuickFolders["desktop"]==folder&&File.ReadAllText(ExplorerForm.SettingsPath)==workspace,saved.Profiles.Count);
            string actionText=File.ReadAllText(ActionStore.PathName);File.WriteAllText(ActionStore.PathName,"{\"Version\":99}");bool rejected=false;try{ActionStore.Patch(s=>s.PdfEngine="changed");}catch(InvalidDataException){rejected=true;}Check("actions_unknown_version_preserved",rejected&&File.ReadAllText(ActionStore.PathName)=="{\"Version\":99}","Separate versioned actions store");File.WriteAllText(ActionStore.PathName,actionText);
            Pending("print_real_device_unverified","No physical/shared/virtual print job was submitted. SumatraPDF CLI tokens and batch failures were verified via isolated doubles; installed printer names/capabilities are queried only. Excel COM export and hardware queue/output remain unverified; HWPX/DWG are deliberately unavailable.");
            form.Size=new Size(800,620);form.SetActivePane(0,true);host=form.ActiveHost;for(int i=0;i<host.ItemCount(false);i++){host.SelectIndex(i,false);if(host.SelectedPaths().Any(File.Exists))break;}form.UpdateState();await Until(()=>form.DockVisible,4000);CaptureActions(null,"좁은폭_파일선택_액션바");Check("dock_narrow_file_visible",form.DockVisible&&form.DockSnapshot.Files.All(File.Exists),form.DockVisible);form.Size=new Size(1280,860);await Task.Delay(180);
            await OpenPanes(4);form.SetActivePane(0,true);var restoreWindows=Enumerable.Range(0,4).Select(i=>form.Pane(i).ActiveHost.ViewWindow()).ToArray();form.Hide();await ActionsResource("actions_4_views_after_hidden");form.Show();await Task.Delay(200);Check("actions_restore_views",Enumerable.Range(0,4).All(i=>form.Pane(i).ActiveHost.ViewWindow()==restoreWindows[i]),form.LiveBrowserCount);
            for(int i=0;i<12;i++){form.OpenQuickDrop("downloads",folder);await Until(()=>!popup.Loading,6000);popup.Dismiss();}form.Hide();await ActionsResource("actions_4_views_12_popovers_hidden");form.Show();
            // Restore-open policy (local panes only, focus kept) runs here: the workspace smoke is near the 180 s isolated limit.
            string restoreFolder=Path.Combine(root,"복원_로컬1");Directory.CreateDirectory(restoreFolder);for(int i=0;i<40;i++)File.WriteAllText(Path.Combine(restoreFolder,i.ToString("D2")+"_복원.txt"),"Disposable restore fixture.");
            await RestoreLocalOnly(form.CreateProject("복원 · 로컬만 자동 열기",restoreFolder,Color.SeaGreen.ToArgb()),restoreFolder);
        }
    }
}
