using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ProjectExplorer
{
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed partial class ExplorerHost : Panel, IExplorerBrowserEvents
    {
        IExplorerBrowser browser;
        uint cookie;
        bool initialized;
        bool stopping;
        internal bool ClosingOwner{get{var form=FindForm();var owner=form as ExplorerForm??(form==null?null:form.Owner as ExplorerForm);return owner!=null&&(owner.NativeClosePending||owner.UiResourcesDisposed||owner.Disposing||owner.IsDisposed);}}
        readonly ShellDarkView dark = new ShellDarkView();
        readonly ScrollOverlay scroll;
        public ExplorerHost() { dark.ConfigureColumns=SetColumnProfile;dark.ResolveName=FullItemName;scroll=new ScrollOverlay(this,delegate{return ListWindow;},delegate{dark.ViewportMoved();ApplyTheme();});dark.FilePainted+=delegate{if(FirstFilePaintMs<0&&navigationTime!=null)FirstFilePaintMs=navigationTime.Elapsed.TotalMilliseconds;};dark.NamesPainted+=delegate{if(FirstNamePaintMs<0&&navigationTime!=null){FirstNamePaintMs=navigationTime.Elapsed.TotalMilliseconds;scroll.SyncFirstPaint();}}; }
        internal int PaintedNameRows{get{return dark.PaintedNameRows;}}
        internal int OverlayRowsPainted{get{return dark.OverlayRowsPainted;}}
        internal double FirstNamePaintMs=-1;
        internal ScrollOverlay Scrollbars {get{return scroll;}}
        internal string ThemeStatus { get { return dark.Status; } }
        internal string ThemeDiagnostics { get { return dark.Diagnostics; } }
        internal IntPtr ListWindow { get { return dark.ListWindow; } }
        IntPtr metricsList;
        int themedListMode=-1;
        HostFileMenu fileMenu;
        HostDropHistory dropHistory;
        internal string DropHistoryStatus{get{return dropHistory==null?"not attached":dropHistory.Status;}}
        internal HostDropHistory DropHistory{get{return dropHistory;}}
        internal void ShowFileMenu(Point screen,bool keyboard){if(fileMenu==null)fileMenu=new HostFileMenu(this);fileMenu.Attach();fileMenu.Show(screen,keyboard);}

        // Both answer conservatively: an unreadable view still blocks undo.
        internal bool MayHaveSelection(){try{return ItemCount(true)>0;}catch(Exception){return true;}}
        internal bool WatchRename(){try{if(fileMenu==null)fileMenu=new HostFileMenu(this);fileMenu.Attach();return fileMenu.Watching;}catch(Exception){return false;}}
        internal void SetPaneActive(bool active){dark.SetPaneActive(active);}
        internal void RefreshPaletteNow(){if(!initialized||stopping||Disposing||IsDisposed)return;BackColor=Palette.Surface;ApplyTheme();dark.RefreshPaletteNow(Visible);scroll.Update();if(IsHandleCreated&&Visible)Native.RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x585);}
        internal void ApplyTheme() { if (initialized&&!stopping&&!Disposing&&!IsDisposed&&!ClosingOwner) try {
            dark.Attach(ViewWindow());
            if(fileMenu==null)fileMenu=new HostFileMenu(this);fileMenu.Attach();
            if(dropHistory==null)dropHistory=new HostDropHistory(this);dropHistory.Attach();
            int mode=ListWindow==IntPtr.Zero?-1:Native.SendMessage(ListWindow,0x108F,IntPtr.Zero,IntPtr.Zero).ToInt32();
            if(mode!=themedListMode){themedListMode=mode;dark.ClearItems();dark.RefreshPaletteNow(Visible);}
            if(mode!=1){if(metricsList!=IntPtr.Zero)dark.DetailsRowMetrics(false);metricsList=IntPtr.Zero;}
            if(ListWindow!=IntPtr.Zero&&metricsList!=ListWindow&&mode==1){metricsList=ListWindow;dark.DetailsRowMetrics(true);}
        } catch(COMException) { /* Current view can be unavailable between Shell navigation callbacks. */ } }
        void QueueTheme() { if(!stopping&&!Disposing&&!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { if(!stopping&&!Disposing&&!IsDisposed && initialized) ApplyTheme(); }); }
        public readonly string InstanceId = Guid.NewGuid().ToString("N");
        public string LocationPath = "";
        public int PendingCount, CompleteCount, FailedCount, ViewCount, NavigateRequests;
        public int LastNavigationHr { get; private set; }
        public double LastParseMs { get; private set; }
        public double LastBrowseMs { get; private set; }
        public event EventHandler StateChanged;

        public void InitializeBrowser()
        {
            using(ShellCallLifetime.Enter()){
            if(stopping||Disposing||IsDisposed)throw new ObjectDisposedException("ExplorerHost");
            if (browser != null) return;
            // Each live tab owns exactly one COM browser and its native travel log.
            browser = (IExplorerBrowser)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("71F96385-DDD6-48D3-A0C1-AE06E8B055FB")));
            try
            {
                // Documented Vista list-view compatibility keeps the Shell implementation,
                // including verbs, drag data, travel log and keyboard handling.
                var options = browser as IFolderViewOptions;
                if (options != null) Native.Check(options.SetFolderViewOptions(1, 1));
                Native.Check(browser.SetOptions(0x40 | 0x80)); // no border; do not persist Explorer view settings
                RECT rect = new RECT(Math.Max(1, Width), Math.Max(1, Height));
                FOLDERSETTINGS settings = new FOLDERSETTINGS { ViewMode = 4, Flags = 0 };
                Native.Check(browser.Initialize(Handle, ref rect, ref settings));
                initialized = true;
                LiveComBrowsers++;
                Native.Check(browser.Advise(this, out cookie));
            }
            catch { DisposeBrowser(); throw; }
            }
        }

        public int Navigate(string path)
        {
            if(IsDisposed)return unchecked((int)0x80004005);
            BeginNavigation(path);return 0;
        }

        public int Travel(uint flags)
        {
            return GuardedTravel(flags);
        }

        public object View(Guid iid)
        {
            if (browser == null) throw new InvalidOperationException("Browser not initialized.");
            object view;
            Native.Check(browser.GetCurrentView(ref iid, out view));
            return view;
        }

        public int ItemCount(bool selected)
        {
            object view = View(typeof(IFolderView).GUID);
            try { int count; Native.Check(((IFolderView)view).ItemCount(selected ? 1u : 2u, out count)); return count; }
            finally { Native.Release(view); }
        }

        public void SetViewMode(uint mode)
        {
            object view = View(typeof(IFolderView).GUID);
            try { Native.Check(((IFolderView)view).SetCurrentViewMode(mode));dark.ClearItems();QueueTheme(); }
            finally { Native.Release(view); }
        }

        public uint GetViewMode()
        {
            object view = View(typeof(IFolderView).GUID);
            try { uint mode; Native.Check(((IFolderView)view).GetCurrentViewMode(out mode)); return mode; }
            finally { Native.Release(view); }
        }

        public void RefreshView()
        {
            object view = View(typeof(IShellView).GUID);
            try { dark.ClearItems();Native.Check(((IShellView)view).Refresh()); }
            finally { Native.Release(view); }
        }

        public void SelectIndex(int index, bool edit)
        {
            object view = View(typeof(IFolderView).GUID);
            try { Native.Check(((IFolderView)view).SelectItem(index, edit ? 0x17u : 0x15u)); }
            finally { Native.Release(view); }
        }

        public int SelectedIndex()
        {
            object view = View(typeof(IFolderView).GUID);
            try { int index; Native.Check(((IFolderView)view).GetSelectionMarkedItem(out index)); return index; }
            finally { Native.Release(view); }
        }

        public string[] SelectedPaths()
        {
            if(CompleteCount==0||ItemCount(true)==0)return new string[0];
            object view = null, data = null;
            var medium = new System.Runtime.InteropServices.ComTypes.STGMEDIUM();
            bool acquired = false;
            try
            {
                view = View(typeof(IShellView).GUID);
                Guid iid = typeof(System.Runtime.InteropServices.ComTypes.IDataObject).GUID;
                Native.Check(((IShellView)view).GetItemObject(1, ref iid, out data));
                var format = new System.Runtime.InteropServices.ComTypes.FORMATETC { cfFormat = 15, dwAspect = System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL };
                ((System.Runtime.InteropServices.ComTypes.IDataObject)data).GetData(ref format, out medium);
                acquired = true;
                uint count = Native.DragQueryFile(medium.unionmember, 0xFFFFFFFF, null, 0);
                string[] paths = new string[count];
                for (uint i = 0; i < count; i++)
                {
                    uint length = Native.DragQueryFile(medium.unionmember, i, null, 0);
                    var path = new System.Text.StringBuilder((int)length + 1);
                    Native.DragQueryFile(medium.unionmember, i, path, (uint)path.Capacity);
                    paths[i] = path.ToString();
                }
                return paths;
            }
            finally { if (acquired) Native.ReleaseStgMedium(ref medium); Native.Release(data); Native.Release(view); }
        }

        public IntPtr ViewWindow()
        {
            object view = View(typeof(IShellView).GUID);
            try { IntPtr hwnd; Native.Check(((IShellView)view).GetWindow(out hwnd)); return hwnd; }
            finally { Native.Release(view); }
        }

        public int Translate(ref MSG message)
        {
            object view = null;
            try { view = View(typeof(IShellView).GUID); return ((IShellView)view).TranslateAccelerator(ref message); }
            catch (COMException ex) { return ex.ErrorCode; }
            finally { Native.Release(view); }
        }

        public void FocusView()
        {
            if(!CanInteract)return;
            object view = null;
            try { view = View(typeof(IShellView).GUID); Native.Check(((IShellView)view).UIActivate(2)); if(ListWindow!=IntPtr.Zero&&Native.IsWindow(ListWindow))Native.SetFocus(ListWindow); }
            finally { Native.Release(view); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (initialized&&!stopping&&!Disposing) {browser.SetRect(IntPtr.Zero,new RECT(Width,Height));dark.ViewportMoved();QueueTheme();}
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing&&!stopping) {stopping=true; navigationGeneration++; IsBusy=false;if(fileMenu!=null)fileMenu.Dispose();scroll.Dispose();try{DisposeBrowser();}finally{if(dropHistory!=null){dropHistory.Dispose();dropHistory=null;}} }
            base.Dispose(disposing);
        }

        void DisposeBrowser()
        {
            if(stopping)dark.Dispose();
            if (browser == null) return;
            bool wasInitialized=initialized;initialized=false;
            try
            {
                if (cookie != 0) { browser.Unadvise(cookie); cookie = 0; }
                if (wasInitialized) {try{browser.Destroy();}finally{LiveComBrowsers--;} }
            }
            finally { Native.Release(browser); browser = null; }
        }

        void Changed() { if (StateChanged != null) StateChanged(this, EventArgs.Empty); }
        public int OnNavigationPending(IntPtr pidl) { dark.ClearItems(); PendingCount++; IsBusy=true; return 0; }
        public int OnViewCreated(object view)
        {
            if(stopping||Disposing||IsDisposed)return 0;
            ViewCount++;
            // Documented Explorer theme only. Undocumented DarkMode_Explorer / ordinal APIs are avoided.
            IntPtr hwnd;
            if (((IShellView)view).GetWindow(out hwnd) >= 0)
                Native.SetWindowTheme(hwnd,"Explorer",null);
            return 0;
        }
        public int OnNavigationComplete(IntPtr pidl)
        {
            if(stopping||Disposing||IsDisposed)return 0;
            string path=Native.PathFromPidl(pidl);if(RejectNavigationResult(path))return 0;int stamp=navigationGeneration;
            // Let ExplorerBrowser publish its new current view after this callback.
            // Keep the loading guard until that view has its columns and row metrics.
            if(!IsDisposed&&IsHandleCreated)BeginInvoke((MethodInvoker)delegate{
                if(IsDisposed||!initialized||stamp!=navigationGeneration)return;
                ApplyTheme();if(stamp!=navigationGeneration)return;
                LocationPath=path;CompleteCount++;NavigationCompleted();if(dropHistory==null)dropHistory=new HostDropHistory(this);dropHistory.Attach();QueueTheme();Changed();
            });return 0;
        }
        public int OnNavigationFailed(IntPtr pidl) { if(RejectNavigationResult(Native.PathFromPidl(pidl)))return 0;FailedCount++;TravelFailed();LastNavigationHr=unchecked((int)0x80004005);ShowLoadMessage("폴더를 열지 못했습니다.\r\n접근 권한과 연결을 확인한 뒤 다시 시도하세요.",true); Changed(); return 0; }
    }

    // WinForms must give the native shell view an opportunity to process accelerators.
    internal sealed class ShellMessageFilter : IMessageFilter
    {
        readonly ExplorerForm form;
        public ShellMessageFilter(ExplorerForm owner) { form = owner; }
        public bool PreFilterMessage(ref Message m)
        {
            if(form.UiResourcesDisposed||form.Disposing||form.IsDisposed)return false;
            if((m.Msg==0x100||m.Msg==0x104)&&form.MenuTheme!=null&&form.MenuTheme.PopupWindowCount>0){Keys menuKey=(Keys)m.WParam.ToInt32()|Control.ModifierKeys;if(menuKey==(Keys.Control|Keys.W)||menuKey==(Keys.Control|Keys.N))return form.HandleShortcut(menuKey);if(menuKey==(Keys.Control|Keys.Z)&&HostFileMenu.CurrentHost!=null){var target=HostFileMenu.CurrentHost;HostFileMenu.AfterMenu(delegate{AppFileCommands.Undo(target);});return true;}}
            if(m.Msg==0x201||m.Msg==0x204||m.Msg==0x100||m.Msg==0x104)form.NoteInput();
            if (m.Msg == 0x201 || m.Msg == 0x204 || m.Msg == 7 || m.Msg == 0x100 || m.Msg == 0x104) form.ActivateFromWindow(m.HWnd);
            ExplorerHost host = form.ActiveHost;
            if (host == null || (m.Msg != 0x100 && m.Msg != 0x104) || !Native.IsChild(host.Handle, m.HWnd)) return false;
            Keys key=(Keys)m.WParam.ToInt32()|Control.ModifierKeys;
            if(AppFileCommands.Key(host,m.HWnd,key))return true;
            if(!AppFileCommands.TextEditor(m.HWnd)&&(key==Keys.Apps||key==(Keys.Shift|Keys.F10))){host.ShowFileMenu(Point.Empty,true);return true;}
            // Only a key that can change files blocks the journal. Rename is judged
            // when the label edit is committed; the key blocks only if unobservable.
            if(!AppFileCommands.TextEditor(m.HWnd)&&(((key==Keys.Delete||key==(Keys.Shift|Keys.Delete))&&host.MayHaveSelection())||(key==Keys.F2&&!host.WatchRename()))){
                var files=key!=Keys.F2&&host.CanInteract?AppFileCommands.DeletionSnapshot(host):null;string barrier;
                if(!AppFileCommands.Unsupported(host,"Windows 파일 삭제·이름 변경은 이동 되돌리기의 대상이 아닙니다.",out barrier))return true;
                if(files!=null){try{AppFileCommands.WithdrawCancelledDelete(host,barrier,files,HostFileMenu.DeleteSelection(host,key!=Keys.Delete));}catch(Exception ex){AppFileCommands.Notice(host,"삭제를 실행하지 못했습니다 · "+ex.Message);}return true;}
            }
            if (form.HandleShortcut((Keys)m.WParam.ToInt32() | Control.ModifierKeys)) return true;
            // A loading/retry button has no current IShellView yet. Keep managed
            // keys in WinForms and suppress file verbs on the covered old view.
            if(!host.CanInteract)return Control.FromHandle(m.HWnd)==null;
            // Alt+Up is a browser navigation command; raw DefView does not guarantee it.
            if ((Keys)m.WParam.ToInt32() == Keys.Up && (Control.ModifierKeys & Keys.Alt) != 0)
            { host.Travel(0x2000); return true; }
            MSG message = new MSG { hwnd = m.HWnd, message = (uint)m.Msg, wParam = m.WParam, lParam = m.LParam };
            return host.Translate(ref message) == 0;
        }
    }
}
