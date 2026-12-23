using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal static class QuickFolders
    {
        [DllImport("shell32.dll")]static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
        internal static string Known(string id)
        {Guid g=new Guid(id);IntPtr p;int hr=SHGetKnownFolderPath(ref g,0x4000,IntPtr.Zero,out p);if(hr<0)Marshal.ThrowExceptionForHR(hr);try{return Marshal.PtrToStringUni(p);}finally{Marshal.FreeCoTaskMem(p);}}
        internal static string Resolve(string key)
        {
            string saved;if(ActionStore.Read().QuickFolders.TryGetValue(key,out saved)&&!string.IsNullOrWhiteSpace(saved))return Environment.ExpandEnvironmentVariables(saved);
            if(key=="desktop")return Known("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");
            if(key=="documents")return Known("FDD39AD0-238F-46AF-ADB4-6C85480369C7");
            if(key=="downloads")return Known("374DE290-123F-4565-9164-39C4925E467B");
            // Never open KakaoTalk databases or scan documents. Only these conventional
            // directory names are tested on demand; custom locations use the chooser.
            if(key!="kakao")throw new ArgumentException("등록되지 않은 바로가기입니다: "+key);
            string docs=Known("FDD39AD0-238F-46AF-ADB4-6C85480369C7");
            string[] candidates={Path.Combine(docs,"카카오톡 받은 파일"),Path.Combine(docs,"KakaoTalk Downloads"),Path.Combine(Known("374DE290-123F-4565-9164-39C4925E467B"),"KakaoTalk")};
            return candidates.FirstOrDefault(Directory.Exists)??candidates[0];
        }
    }
    internal sealed class QuickFile
    {
        internal string PathName,Name,Extension;
        public override string ToString(){return Name;}
    }
    internal sealed class QuickRead
    {
        internal string Folder,Error;
        internal bool Limited;
        internal List<QuickFile> Files=new List<QuickFile>();
    }
    internal sealed class QuickDropWindow:Form,IMessageFilter
    {
        readonly ExplorerForm owner;
        readonly Label heading=new Label(),caption=new Label(),message=new Label();
        internal readonly ExplorerHost Files=new ExplorerHost();
        readonly System.Windows.Forms.Timer fade=new System.Windows.Forms.Timer(),poll=new System.Windows.Forms.Timer(),settle=new System.Windows.Forms.Timer{Interval=30};
        readonly ToolTip tips=new ToolTip();
        readonly Font headingFont;
        readonly ChromeButton detailButton,iconButton;
        CancellationTokenSource readCancel;
        int generation,menuDepth;
        string key,folder,dragName;
        bool dragging,closing,detached;
        DragChip chip;
        Stopwatch dragClock,loadClock;
        ShellDragHook dragHook;
        internal double OpenToItemsMs,OpenToShownMs,TriggerMs,OleEnteredMs=-1,HiddenMs=-1,PreviewMs=-1;
        internal int ReadStarts;
        // A reopen must not treat the previous folder's Shell view as ready. Until the
        // current ticket's navigation completes on the requested path, the list is
        // covered and drag, keys and the item count stay off.
        int pendingTicket=-1,failBase,completeBase;
        bool awaiting=true,navigateIssued,expectRows;
        Stopwatch rowWait;
        string requestedPath;
        readonly Panel cover=new Panel{Dock=DockStyle.Fill,AccessibleName="Quick Drop 폴더 확인 중"};
        readonly Label coverText=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Text="폴더 확인 중…"};
        internal bool IsDragging {get{return dragging;}}
        internal bool Interactive {get{return !awaiting&&Files.CanInteract;}}
        internal bool Covered {get{return cover.Visible;}}
        internal string FolderPath {get{return Interactive?Files.LocationPath:folder;}}
        internal string ReadError {get{return message.Text;}}
        string operationNotice="";
        internal void OperationNotice(string text){operationNotice=text;message.Text=text;tips.SetToolTip(message,text);}
        internal bool Loading {get;private set;}
        internal event EventHandler Ready;
        internal QuickDropWindow(ExplorerForm form)
        {
            owner=form;Font=form.Font;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;KeyPreview=true;
            AccessibleName="Quick Drop 파일 탐색";AccessibleRole=AccessibleRole.Window;Padding=new Padding(5);Size=new Size(700,520);MinimumSize=new Size(420,320);
            var content=new Panel {Dock=DockStyle.Fill,Padding=new Padding(10,8,10,8)};Controls.Add(content);
            headingFont=new Font(Font,FontStyle.Bold);heading.Dock=DockStyle.Top;heading.Height=30;heading.Font=headingFont;heading.AccessibleName="Quick Drop 위치";
            OwnedWindowFrame.EnableDrag(this,heading);
            var close=new ChromeButton("×","close"){IconOnly=true,Dock=DockStyle.Right,Width=32,AccessibleName="Quick Drop 닫기"};close.Click+=delegate{Dismiss();};heading.Controls.Add(close);
            caption.Dock=DockStyle.Top;caption.Height=28;caption.AutoEllipsis=true;caption.AccessibleName="Quick Drop 현재 경로";caption.Cursor=Cursors.Hand;caption.Click+=delegate{EditFolder();};
            var toolbar=new FlowLayoutPanel {Dock=DockStyle.Top,Height=36,WrapContents=false,Margin=Padding.Empty};
            var back=new ChromeButton("","arrow_back"){Width=32,AccessibleName="Quick Drop 뒤로"};back.Click+=delegate{if(Interactive)Files.Travel(0x4000);};
            var up=new ChromeButton("","arrow_upward"){Width=32,AccessibleName="Quick Drop 상위 폴더"};up.Click+=delegate{if(Interactive)Files.Travel(0x2000);};
            detailButton=new ChromeButton("자세히","view_list"){Width=102,AccessibleName="Quick Drop 자세히"};detailButton.Click+=delegate{SetView(4);};
            iconButton=new ChromeButton("아이콘","grid_view"){Width=102,AccessibleName="Quick Drop 아이콘"};iconButton.Click+=delegate{SetView(1);};
            var retry=new ChromeButton("","refresh"){Width=32,AccessibleName="Quick Drop 새로 고침"};retry.Click+=delegate{if(Interactive)Files.RefreshView();else LoadFolder(folder);};
            toolbar.Controls.AddRange(new Control[]{back,up,detailButton,iconButton,retry});
            var footer=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=38,WrapContents=false};
            var open=new ChromeButton("폴더 열기","folder_open"){Width=125,Height=32,AccessibleName="Quick Drop 폴더 전체 탐색"};open.Click+=delegate{string path=FolderPath;if(!string.IsNullOrEmpty(path)){Dismiss();owner.NavigateAddress(path);}};
            var choose=new ChromeButton("경로 수정…",null){Width=118,Height=32,AccessibleName="Quick Drop 다른 폴더 선택"};choose.Click+=delegate{ChooseFolder();};
            var pin=new ChromeButton("고정",null){Width=72,Height=32,AccessibleName="Quick Drop 바깥 클릭 닫기 전환"};pin.Click+=delegate{detached=!detached;pin.Active=detached;pin.Text=detached?"고정됨":"고정";pin.Invalidate();};
            footer.Controls.AddRange(new Control[]{open,choose,pin});
            message.Dock=DockStyle.Bottom;message.Height=34;message.Padding=new Padding(0,6,0,0);message.AutoEllipsis=true;message.AccessibleName="Quick Drop 읽기 상태";
            Files.Dock=DockStyle.Fill;Files.AccessibleName="Quick Drop Windows 파일 목록";
            Files.QueryContinueDrag+=delegate(object s,QueryContinueDragEventArgs e){EnterOle();if(closing)e.Action=DragAction.Cancel;};
            Files.GiveFeedback+=delegate{EnterOle();if(chip!=null)chip.Follow();};
            Files.StateChanged+=delegate{
                if(awaiting){TryReady();return;}
                // After this ticket is ready, in-view navigation (back, up, double-click) follows the Shell.
                if(Files.CanInteract){folder=Files.LocationPath;caption.Text=folder;tips.SetToolTip(caption,folder+"\r\n클릭: 다른 폴더 탐색");message.Text=Files.ItemCount(false)+"개 항목 · Enter / 더블클릭 열기 · Windows 우클릭";AttachDrag();if(Ready!=null)Ready(this,EventArgs.Empty);}
                else if(!Files.IsBusy&&Files.FailedCount>failBase){failBase=Files.FailedCount;message.Text="폴더를 열 수 없습니다 · 경로 수정 또는 새로 고침";}
            };
            var listFrame=new Panel{Dock=DockStyle.Fill,Padding=new Padding(0,0,0,10),AccessibleName="Quick Drop 목록 경계"};listFrame.Controls.Add(Files);
            cover.Controls.Add(coverText);listFrame.Controls.Add(cover);cover.BringToFront();
            content.Controls.Add(listFrame);content.Controls.Add(message);content.Controls.Add(footer);content.Controls.Add(toolbar);content.Controls.Add(caption);content.Controls.Add(heading);
            fade.Interval=15;fade.Tick+=delegate{if(!dragging){fade.Stop();return;}double elapsed=dragClock.Elapsed.TotalMilliseconds-OleEnteredMs;Opacity=Math.Max(0,1-elapsed/60);if(elapsed>=60){fade.Stop();Hide();HiddenMs=dragClock.Elapsed.TotalMilliseconds;}};
            settle.Tick+=delegate{settle.Stop();if(awaiting)TryReady();};poll.Interval=250;poll.Tick+=delegate{if(Visible&&!dragging&&awaiting)TryReady();if(Visible&&!dragging&&Interactive)GuardReady();if(Visible&&!dragging&&Interactive){Files.ApplyTheme();message.Text=operationNotice.Length>0?operationNotice:Files.ItemCount(false)+"개 항목 · Enter / 더블클릭 열기 · Windows 우클릭";AttachDrag();uint mode=Files.GetViewMode();detailButton.Active=mode==4;iconButton.Active=mode==1;detailButton.Invalidate();iconButton.Invalidate();}};poll.Start();
            Deactivate+=delegate{if(!dragging&&!detached&&menuDepth==0)Dismiss();};
            Application.AddMessageFilter(this);ApplyPalette();
        }
        protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.Style|=0x40000;return cp;}}
        protected override void OnLayout(LayoutEventArgs e){base.OnLayout(e);RoundedSurface.ClipChildren(this,10*DeviceDpi/96f,5*DeviceDpi/96f);}
        protected override void OnShown(EventArgs e){base.OnShown(e);OwnedWindowFrame.Round(this);}
        protected override void OnResizeEnd(EventArgs e){base.OnResizeEnd(e);WindowPlacementPolicy.RestoreVisible(this,Bounds);}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;using(var p=Palette.Round(new RectangleF(.75f,.75f,Width-1.5f,Height-1.5f),Tokens.RadiusPane*DeviceDpi/96f))using(var pen=new Pen(Palette.PanelActiveEdge,Tokens.QuickDropRing))e.Graphics.DrawPath(pen,p);}
        protected override void WndProc(ref Message m){if(m.Msg==0x211)menuDepth++;if(m.Msg==0x212)menuDepth=Math.Max(0,menuDepth-1);if(m.Msg==0x83){m.Result=IntPtr.Zero;return;}if(m.Msg==0x84&&!dragging){int hit=OwnedWindowFrame.Hit(this,m.LParam);if(hit!=0){m.Result=new IntPtr(hit);return;}}base.WndProc(ref m);}
        internal static bool BeyondThreshold(Point from,Point to,int dpi){double x=(to.X-from.X)*96.0/dpi,y=(to.Y-from.Y)*96.0/dpi;return x*x+y*y>36;}
        internal void ApplyPalette(){BackColor=Palette.Background;foreach(Control c in Controls)ThemeChild(c);Files.RefreshPaletteNow();OwnedWindowFrame.Round(this);Invalidate();}
        void ThemeChild(Control c){c.BackColor=c is ExplorerHost||c==cover||c==coverText?Palette.Surface:Palette.RaisedBackground;c.ForeColor=c==caption||c==message||c==coverText?Palette.Muted:Palette.Text;foreach(Control child in c.Controls)ThemeChild(child);c.Invalidate();}
        internal void Open(string source,string title,Control anchor,string overrideFolder=null,Stopwatch clickClock=null)
        {
            var opening=clickClock??Stopwatch.StartNew();if(dragging)return;operationNotice="";key=source;heading.Text=title+" · Quick Drop";Opacity=1;closing=false;
            Rectangle area=Screen.FromControl(owner).WorkingArea;Point at=anchor.PointToScreen(new Point(anchor.Width+12,0));
            Width=Math.Min(740,Math.Max(420,owner.ClientSize.Width-240));Height=Math.Min(550,Math.Max(320,owner.ClientSize.Height-100));
            Location=new Point(Math.Max(area.Left+8,Math.Min(area.Right-Width-8,at.X)),Math.Max(area.Top+8,Math.Min(area.Bottom-Height-8,at.Y)));
            Show(owner);BringToFront();Files.InitializeBrowser();ApplyPalette();OpenToShownMs=opening.Elapsed.TotalMilliseconds;LoadFolder(overrideFolder);
        }
        internal async void LoadFolder(string overrideFolder)
        {
            CancelRead();readCancel=new CancellationTokenSource();var token=readCancel.Token;int ticket=++generation;ReadStarts++;Loading=true;loadClock=Stopwatch.StartNew();message.Text="폴더 확인 중…";
            pendingTicket=ticket;Cover("폴더 확인 중…");caption.Text=overrideFolder!=null?Environment.ExpandEnvironmentVariables(overrideFolder):"경로 확인 중…";tips.SetToolTip(caption,caption.Text);
            try{
                string source=key;var resolved=await Task.Run(()=>{
                    string found=overrideFolder??QuickFolders.Resolve(source);bool any=false;
                    // NavigationComplete precedes the Shell's first enumeration; knowing the folder has entries
                    // lets the ready step wait briefly for rows instead of announcing "0개 항목".
                    try{string full=Environment.ExpandEnvironmentVariables(found);any=Directory.Exists(full)&&Directory.EnumerateFileSystemEntries(full).Any();}catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(NotSupportedException){}catch(System.Security.SecurityException){}
                    return Tuple.Create(found,any);});string path=resolved.Item1;
                if(token.IsCancellationRequested||ticket!=generation||IsDisposed||!Visible)return;
                folder=Environment.ExpandEnvironmentVariables(path);requestedPath=NormalizePath(folder);caption.Text=folder;tips.SetToolTip(caption,folder);
                // Reopening the folder the Shell already shows needs no second enumeration;
                // a same-folder BrowseToIDList completes before the view refills its rows.
                expectRows=resolved.Item2;if(Files.CanInteract&&ShowsRequested()){navigateIssued=true;TryReady();return;}
                failBase=Files.FailedCount;completeBase=Files.CompleteCount;navigateIssued=true;Files.Navigate(folder);
            }catch(Exception ex){if(ticket==generation&&!IsDisposed){Loading=false;Cover("경로를 확인하지 못했습니다");message.Text="경로 오류 · 경로 수정: "+ex.Message;}}
        }
        int Rows(){try{return Files.ItemCount(false);}catch(COMException){return 0;}catch(InvalidOperationException){return 0;}}
        void Cover(string text){awaiting=true;navigateIssued=false;expectRows=false;rowWait=null;settle.Stop();requestedPath=null;coverText.Text=text;cover.Visible=true;cover.BringToFront();}
        void TryReady()
        {
            if(!awaiting||!navigateIssued||pendingTicket!=generation||IsDisposed)return;
            if(Files.CanInteract)
            {
                if(!ShowsRequested())return;
                if(expectRows&&Rows()==0){if(rowWait==null)rowWait=Stopwatch.StartNew();if(rowWait.ElapsedMilliseconds<2000){settle.Start();return;}}
                MarkReady();return;
            }
            if(!Files.IsBusy&&Files.FailedCount>failBase){failBase=Files.FailedCount;awaiting=false;Loading=false;cover.Visible=false;message.Text="폴더를 열 수 없습니다 · 경로 수정 또는 새로 고침";}
        }
        void MarkReady()
        {
            settle.Stop();awaiting=false;Loading=false;cover.Visible=false;folder=Files.LocationPath;caption.Text=folder;tips.SetToolTip(caption,folder+"\r\n클릭: 다른 폴더 탐색");
            OpenToItemsMs=loadClock==null?0:loadClock.Elapsed.TotalMilliseconds;message.Text=operationNotice.Length>0?operationNotice:Files.ItemCount(false)+"개 항목 · Enter / 더블클릭 열기 · Windows 우클릭";AttachDrag();if(Ready!=null)Ready(this,EventArgs.Empty);
        }
        // Both the host's completed location and the live view's own folder must be the request.
        // A Shell that reports another spelling of the request (junction, short name) is accepted
        // only after this ticket's own navigation completed, and only when the live view agrees.
        bool ShowsRequested()
        {
            if(requestedPath==null)return false;
            string location=NormalizePath(Files.LocationPath);
            if(!IsFileSystemPath(requestedPath))return navigateIssued&&Files.CompleteCount>completeBase&&ViewMatches(location,true);
            if(!ViewMatches(location,false))return false;
            return location==requestedPath||navigateIssued&&Files.CompleteCount>completeBase;
        }
        // The live Shell view can briefly still be the previous folder's view after the host
        // records a new location. A file-system view must report its own folder to count.
        bool ViewMatches(string location,bool allowUnknown)
        {
            string shown=ViewFolder();if(shown==null)return allowUnknown||Rows()==0;
            return NormalizePath(shown)==location;
        }
        // Called from the poll after ready: if the view drifts away from the recorded location, cover again.
        void GuardReady()
        {
            string location=NormalizePath(Files.LocationPath);if(!IsFileSystemPath(location.ToUpperInvariant()))return;
            string shown=ViewFolder();if(shown==null||NormalizePath(shown)==location)return;
            Cover("폴더 확인 중…");requestedPath=location;navigateIssued=true;pendingTicket=generation;completeBase=Files.CompleteCount;Loading=true;
        }
        static bool IsFileSystemPath(string path){return !path.StartsWith("SHELL:",StringComparison.Ordinal)&&!path.StartsWith("::",StringComparison.Ordinal);}
        internal static string NormalizePath(string path)
        {
            if(string.IsNullOrWhiteSpace(path))return "";
            string value=Environment.ExpandEnvironmentVariables(path.Trim());
            try{if(IsFileSystemPath(value.ToUpperInvariant()))value=Path.GetFullPath(value);}catch(ArgumentException){}catch(NotSupportedException){}catch(PathTooLongException){}
            value=value.TrimEnd('\\','/');return value.ToUpperInvariant();
        }
        [ComImport,Guid("1AC3D9F0-175C-11d1-95BE-00609797EA4F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPersistFolder2{[PreserveSig]int GetClassID(out Guid id);[PreserveSig]int Initialize(IntPtr pidl);[PreserveSig]int GetCurFolder(out IntPtr pidl);}
        string ViewFolder()
        {
            object view=null,persist=null;IntPtr pidl=IntPtr.Zero;
            try{view=Files.View(typeof(IFolderView).GUID);Guid iid=typeof(IPersistFolder2).GUID;if(((IFolderView)view).GetFolder(ref iid,out persist)<0||persist==null)return null;if(((IPersistFolder2)persist).GetCurFolder(out pidl)<0||pidl==IntPtr.Zero)return null;return Native.PathFromPidl(pidl);}
            catch(COMException){return null;}catch(InvalidOperationException){return null;}catch(InvalidCastException){return null;}
            finally{if(pidl!=IntPtr.Zero)Marshal.FreeCoTaskMem(pidl);Native.Release(persist);Native.Release(view);}
        }
        internal void SetView(uint mode){if(Interactive){Files.SetViewMode(mode);Files.ApplyTheme();}}
        void EditFolder(){bool pinned=detached;detached=true;try{string path=owner.PromptSidebarText("Quick Drop 폴더 탐색",FolderPath??"");if(!string.IsNullOrWhiteSpace(path))LoadFolder(path);}finally{detached=pinned;}}
        void ChooseFolder(){string source=key;Dismiss();using(var chooser=new FolderBrowserDialog{Description="바로가기의 실제 폴더를 지정하세요.",ShowNewFolderButton=false})if(chooser.ShowDialog(owner)==DialogResult.OK){try{string path=chooser.SelectedPath;if(source.StartsWith("custom:",StringComparison.Ordinal))owner.UpdateCustomSidebarPath(source.Substring(7),path);else ActionStore.Patch(s=>s.QuickFolders[source]=path);owner.OpenQuickDrop(source,path);}catch(Exception ex){owner.ActionNotice("폴더 설정 저장 실패 · "+ex.Message);}}}
        void CancelRead(){generation++;Loading=false;if(readCancel!=null){readCancel.Cancel();readCancel.Dispose();readCancel=null;}}
        internal void Dismiss(){if(dragging)return;CancelRead();Cover("폴더 확인 중…");Hide();}
        void AttachDrag(){if(Files.ListWindow==IntPtr.Zero)return;IntPtr parent=GetParent(Files.ListWindow);if(dragHook!=null&&dragHook.Handle==parent)return;if(dragHook!=null)dragHook.Detach();dragHook=new ShellDragHook(this,parent);}
        [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr h);
        [StructLayout(LayoutKind.Sequential)]struct NotifyHeader{public IntPtr window;public UIntPtr id;public int code;}
        sealed class ShellDragHook:NativeWindow{
            readonly QuickDropWindow owner;internal ShellDragHook(QuickDropWindow form,IntPtr handle){owner=form;AssignHandle(handle);}
            internal void Detach(){if(Handle!=IntPtr.Zero)ReleaseHandle();}
            protected override void WndProc(ref Message m){bool begin=false;if(m.Msg==0x4e){var n=(NotifyHeader)Marshal.PtrToStructure(m.LParam,typeof(NotifyHeader));begin=n.window==owner.Files.ListWindow&&(n.code==-109||n.code==-111);}
                if(begin){owner.StartSelectionDrag();m.Result=IntPtr.Zero;return;}base.WndProc(ref m);if(m.Msg==0x82)ReleaseHandle();}
        }
        internal void StartSelectionDrag(){if(dragging||!Interactive)return;DragPaths(Files.SelectedPaths());}
        internal void EnterOle(){if(!dragging||OleEnteredMs>=0)return;OleEnteredMs=dragClock.Elapsed.TotalMilliseconds;chip=new DragChip(Font);chip.Text=Path.GetFileName(dragName)+" · 끌어 놓기";chip.Show(owner);chip.Follow();PreviewMs=dragClock.Elapsed.TotalMilliseconds;fade.Start();}
        internal DragDropEffects LastDragAllowed;
        internal void StartFileDrag(QuickFile file){if(dragging||!File.Exists(file.PathName))return;DragPaths(new[]{file.PathName});}
        void DragPaths(string[] paths){if(paths.Length==0)return;string here=NormalizePath(Files.LocationPath);if(here.Length>0&&Directory.Exists(Files.LocationPath)&&paths.Any(p=>NormalizePath(Path.GetDirectoryName(p)??"")!=here)){OperationNotice("목록이 아직 바뀌는 중입니다 · 잠시 뒤 다시 끌어 놓으세요");return;}if(!AppFileCommands.Unsupported(Files,"Quick Drop 원본 드래그는 복사 전용입니다. 이동 되돌리기의 대상이 아닙니다."))return;dragName=paths.Length==1?paths[0]:paths.Length+"개 항목";dragging=true;dragClock=Stopwatch.StartNew();TriggerMs=0;OleEnteredMs=HiddenMs=PreviewMs=-1;var data=new DataObject(DataFormats.FileDrop,paths);data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes(1)));LastDragAllowed=DragDropEffects.Copy;try{Files.DoDragDrop(data,LastDragAllowed);}catch(Exception ex){owner.ActionNotice("드래그를 완료하지 못했습니다 · "+ex.Message);}finally{EndDrag();GC.KeepAlive(data);}}
        internal void EndDrag(){fade.Stop();if(chip!=null){chip.Close();chip.Dispose();chip=null;}dragging=false;Hide();Opacity=1;if(closing)Dispose();}
        internal void BeginProbeDrag(string file){if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))throw new InvalidOperationException();dragName=file;dragging=true;dragClock=Stopwatch.StartNew();TriggerMs=0;OleEnteredMs=HiddenMs=PreviewMs=-1;}
        internal void CloseSafely(){if(dragging){closing=true;Hide();}else Dispose();}
        public bool PreFilterMessage(ref Message m){if(!Visible||dragging)return false;if(owner.MenuTheme!=null&&owner.MenuTheme.PopupWindowCount>0)return false;if(awaiting&&m.Msg>=0x100&&m.Msg<=0x109&&Native.IsChild(Files.Handle,m.HWnd)){if(m.Msg==0x100&&(Keys)m.WParam.ToInt32()==Keys.Escape)Dismiss();return true;}if((m.Msg==0x100||m.Msg==0x104)&&Native.IsChild(Files.Handle,m.HWnd)&&Interactive){Keys keys=(Keys)m.WParam.ToInt32()|Control.ModifierKeys;if(WindowShortcut(keys)||AppFileCommands.Key(Files,m.HWnd,keys))return true;if(!AppFileCommands.TextEditor(m.HWnd)&&(keys==Keys.Apps||keys==(Keys.Shift|Keys.F10))){Files.ShowFileMenu(Point.Empty,true);return true;}if(!AppFileCommands.TextEditor(m.HWnd)&&(keys==Keys.Delete||keys==(Keys.Shift|Keys.Delete)||keys==Keys.F2)&&!AppFileCommands.Unsupported(Files,"Windows 파일 삭제·이름 변경은 이동 되돌리기의 대상이 아닙니다."))return true;if((Keys)m.WParam.ToInt32()==Keys.Escape){Dismiss();return true;}if((Keys)m.WParam.ToInt32()==Keys.Up&&(Control.ModifierKeys&Keys.Alt)!=0){Files.Travel(0x2000);return true;}MSG msg=new MSG{hwnd=m.HWnd,message=(uint)m.Msg,wParam=m.WParam,lParam=m.LParam};return Files.Translate(ref msg)==0;}if(m.Msg==0x100&&m.WParam.ToInt32()==27&&menuDepth==0){Dismiss();return true;}if(!detached&&menuDepth==0&&(m.Msg==0x201||m.Msg==0x204||m.Msg==0x207)&&m.HWnd!=Handle&&!Native.IsChild(Handle,m.HWnd)){var name=new System.Text.StringBuilder(64);GetClassName(m.HWnd,name,64);if(name.ToString()!="#32768")Dismiss();}return false;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder name,int count);
        protected override bool ProcessCmdKey(ref Message msg,Keys keys){if(WindowShortcut(keys))return true;if(Interactive&&AppFileCommands.Key(Files,msg.HWnd,keys))return true;if(keys==Keys.Escape&&menuDepth==0&&(owner.MenuTheme==null||owner.MenuTheme.PopupWindowCount==0)){Dismiss();return true;}return base.ProcessCmdKey(ref msg,keys);}
        bool WindowShortcut(Keys keys){if(keys==(Keys.Control|Keys.W)){if(AppFileCommands.Busy==0)HostFileMenu.AfterMenu(Dismiss);else OperationNotice("파일 작업이 끝난 뒤 닫으세요.");return true;}if(keys==(Keys.Control|Keys.N)){string path=FolderPath;HostFileMenu.AfterMenu(delegate{owner.OpenSeparateWindow(path);});return true;}return false;}
        internal static QuickRead ReadFolder(string path,CancellationToken cancel){var result=new QuickRead{Folder=path};try{foreach(string file in Directory.EnumerateFiles(path)){cancel.ThrowIfCancellationRequested();if(result.Files.Count==400){result.Limited=true;break;}result.Files.Add(new QuickFile{PathName=file,Name=Path.GetFileNameWithoutExtension(file),Extension=Path.GetExtension(file)});}result.Files=result.Files.OrderBy(f=>f.Name,StringComparer.CurrentCultureIgnoreCase).ToList();}catch(OperationCanceledException){throw;}catch(Exception ex){if(!(ex is IOException)&&!(ex is UnauthorizedAccessException)&&!(ex is ArgumentException)&&!(ex is NotSupportedException))throw;result.Error="폴더를 읽을 수 없습니다 · 경로 수정: "+ex.Message;}return result;}
        protected override void Dispose(bool disposing){if(disposing){CancelRead();Application.RemoveMessageFilter(this);fade.Dispose();poll.Dispose();settle.Dispose();tips.Dispose();if(dragHook!=null)dragHook.Detach();if(chip!=null)chip.Dispose();headingFont.Dispose();}base.Dispose(disposing);}
    }
    internal sealed class DragChip:Form
    {
        internal DragChip(Font font){FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;BackColor=Palette.Address;ForeColor=Palette.Text;Size=new Size(250,34);Font=font;Opacity=.93;}
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var cp=base.CreateParams;cp.ExStyle|=0x080800A0;return cp;}}
        internal void Follow(){Point p=Cursor.Position;Location=new Point(p.X+18,p.Y+22);Invalidate();}
        protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}base.WndProc(ref m);}
        protected override void OnPaint(PaintEventArgs e){TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(10,0,Width-20,Height),ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);}
    }
}
