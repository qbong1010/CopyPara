using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    public sealed partial class ExplorerForm : Form
    {
        public TabControl Tabs { get { return panes[activePane].Tabs; } }
        readonly TextBox address = new TextBox();
        readonly FlowLayoutPanel crumbs = new FlowLayoutPanel();
        readonly Label title = new Label(), subtitle = new Label(), selection = new Label(), metadata = new Label(), status = new Label();
        readonly Panel sidebar = new Panel(), addressBox = new Panel(),addressContent=new Panel{Dock=DockStyle.Fill}, empty = new Panel();
        readonly FlowLayoutPanel places = new FlowLayoutPanel();
        readonly GlyphView selectionIcon = new GlyphView();
        readonly ChromeButton details, icons;
        TabStrip strip { get { return panes[activePane].Strip; } }
        readonly ToolTip tips = new ToolTip();
        readonly bool background;
        readonly Timer timer = new Timer();
        readonly List<ChromeButton> locationButtons = new List<ChromeButton>();
        readonly ShellMessageFilter filter;
        readonly ScrollOverlay sidebarScroll;
        readonly DarkShellMenus shellMenus;
        internal DarkShellMenus MenuTheme {get{return shellMenus;}}
        internal ScrollOverlay SidebarScrollbars {get{return sidebarScroll;}}
        readonly string initialPath;
        string lastPath = "", selectionKey = "", notice = "";
        string[] crumbPaths = new string[0];
        int metadataVersion;
        bool updating;
        bool formResourcesDisposed;
        internal bool UiResourcesDisposed{get{return formResourcesDisposed;}}
        bool nativeClosePending,nativeCloseDispose;
        internal bool NativeClosePending{get{return nativeClosePending;}}
        int U(int value) { return Tokens.Scale(value, Font); }
        public ExplorerHost ActiveHost { get { return Tabs.SelectedTab == null ? null : Tabs.SelectedTab.Tag as ExplorerHost; } }
        internal string SelectionText { get { return selection.Text; } }
        internal string MetadataText { get { return metadata.Text; } }
        protected override bool ShowWithoutActivation { get { return background; } }
        protected override CreateParams CreateParams { get { CreateParams cp = base.CreateParams; cp.Style|=0x000F0000; if (background) cp.ExStyle |= 0x08000000; return cp; } }

        public ExplorerForm(string initial, bool unattended)
        {
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(ShellCallLifetime.Depth>0){e.Cancel=true;DeferNativeClose(false);}};
            background = unattended; initialPath = initial;
            InitializePanes();
            notice=settingsError;
            Text = "CopyPara";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = UiFonts.Create(Tokens.FontBody); BackColor = Palette.Background; ForeColor = Palette.Text;
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(Tokens.WindowWidth, Tokens.WindowHeight); MinimumSize = new Size(Tokens.WindowMinWidth, Tokens.WindowMinHeight);
            StartPosition = FormStartPosition.CenterScreen;
            if (background) { ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Location = new Point(-28000, -28000); }

            var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty };navigationShell=shell;
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Tokens.SidebarWidth)); shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            sidebar.Dock = DockStyle.Fill; sidebar.Margin=Padding.Empty; sidebar.BackColor = Palette.Background;
            // Onlook .sidebar border-right: one hairline; the padding keeps children off it.
            sidebar.Padding = new Padding(0, 0, (int)Tokens.Hairline, 0); sidebar.Paint += delegate(object sender, PaintEventArgs e) { using (var pen = new Pen(Palette.Line)) e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height); };
            var brand = Label("", Tokens.FontBrand, Palette.Text); brand.SetBounds(22, 25, 178, 26);
            var edition = Label("", Tokens.FontCaption, Palette.Muted); edition.SetBounds(23, 57, 178, 20);
            places.Dock = DockStyle.Fill; places.FlowDirection = FlowDirection.TopDown; places.WrapContents = false; places.AutoScroll = true; places.Padding = Tokens.SidebarPadding;
            var placeArea = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 12) }; placeArea.Controls.Add(places);
            var sideFoot = Label("", Tokens.FontCaption, Palette.Muted); sideFoot.Dock = DockStyle.Bottom; sideFoot.Height = 54; sideFoot.Padding = new Padding(22, 8, 10, 0);
            sidebar.Controls.Add(placeArea); sidebar.Controls.Add(brand); sidebar.Controls.Add(edition); sidebar.Controls.Add(sideFoot);
            brand.Visible=edition.Visible=sideFoot.Visible=false;
            brand.BringToFront(); edition.BringToFront(); sideFoot.BringToFront();
            InitializeSidebarPlaces(initial);

            var main = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, BackColor = Palette.Surface, Margin = Padding.Empty };
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int h in new[] { 0, 52, 0 }) main.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); main.RowStyles.Add(new RowStyle(SizeType.Absolute, 0)); main.RowStyles.Add(new RowStyle(SizeType.Absolute, Tokens.StatusHeight));
            var layoutBar = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22, 7, 12, 3), Margin = Padding.Empty };
            layoutButton = MakeButton("분할  1 ▾", "grid_view", delegate { ShowLayoutMenu(); }); layoutButton.Dock = DockStyle.None; layoutButton.Width = 126;
            layoutBar.Controls.Add(layoutButton); main.Controls.Add(layoutBar, 0, 0);

            var nav = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Padding = new Padding(18, 12, 18, 10), Margin = Padding.Empty };
            nav.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int i = 0; i < 3; i++) nav.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
            nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); nav.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36));
            nav.Controls.Add(MakeButton("", "arrow_back", delegate { Travel(0x4000); }, "뒤로 (Alt+←)"), 0, 0);
            nav.Controls.Add(MakeButton("", "arrow_forward", delegate { Travel(0x8000); }, "앞으로 (Alt+→)"), 1, 0);
            nav.Controls.Add(MakeButton("", "arrow_upward", delegate { Travel(0x2000); }, "상위 폴더 (Alt+↑)"), 2, 0);
            addressBox.Dock = DockStyle.Fill; addressBox.BackColor = Palette.Background; addressBox.Margin = Tokens.AddressMargin; addressBox.Padding = Tokens.AddressPadding;
            address.BorderStyle = BorderStyle.None; address.Dock = DockStyle.Fill; address.BackColor = Palette.Background; address.ForeColor = Palette.Text; address.Visible = false; address.AccessibleName = "폴더 경로";
            address.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { if(addressPane==activePane&&addressProject==CurrentProjectId)NavigateAddress(address.Text); FinishEdit();FocusWhenReady(ActiveHost);e.SuppressKeyPress = true; }
                if (e.KeyCode == Keys.Escape) { FinishEdit();FocusWhenReady(ActiveHost);e.SuppressKeyPress = true; }
            };
            address.LostFocus += delegate { if (!IsDisposed) FinishEdit(); };
            crumbs.Dock = DockStyle.Fill; crumbs.WrapContents = false; crumbs.Padding = Padding.Empty; crumbs.Margin = Padding.Empty; crumbs.BackColor = Palette.Background;
            crumbs.Click += delegate { EditAddress(); }; addressBox.Click += delegate { EditAddress(); };
            addressContent.Controls.Add(crumbs);addressContent.Controls.Add(address);addressContent.Click+=delegate{EditAddress();};addressBox.Controls.Add(addressContent); tips.SetToolTip(addressBox, "경로 조각 클릭: 해당 위치로 이동 · 빈 곳 클릭 / Ctrl+L: 경로 입력");
            addressBox.SizeChanged+=delegate {lastPath="";addressBox.Invalidate();};
            // Onlook .address: Address fill, 1px Line border, RadiusControl corners.
            addressBox.Paint+=delegate(object sender,PaintEventArgs e){e.Graphics.Clear(addressBox.Parent!=null?addressBox.Parent.BackColor:Palette.Background);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;float s=DeviceDpi/96f;using(var path=Palette.Round(new RectangleF(.5f,.5f,addressBox.Width-1,addressBox.Height-1),Tokens.RadiusControl*s)){using(var b=new SolidBrush(Palette.Address))e.Graphics.FillPath(b,path);using(var pen=new Pen(Palette.Line))e.Graphics.DrawPath(pen,path);}};
            crumbs.SizeChanged+=delegate {lastPath="";if(!formResourcesDisposed&&!Disposing&&!IsDisposed&&IsHandleCreated&&panes[activePane]!=null&&!address.Visible&&!updating)BuildCrumbs(CurrentPath());};
            nav.Controls.Add(addressBox, 3, 0); nav.Controls.Add(MakeButton("", "refresh", delegate { RefreshView(); }, "새로 고침 (F5)"), 4, 0); main.Controls.Add(nav, 0, 1);

            var heading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(23, 8, 23, 12), Margin = Padding.Empty };
            heading.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
            var headings = new Panel { Dock = DockStyle.Fill }; title.Font = UiFonts.Title(Tokens.FontTitle, FontStyle.Bold); title.ForeColor = Palette.Text; title.Dock = DockStyle.Top; title.Height = 33; title.AutoEllipsis = true;
            subtitle.ForeColor = Palette.Muted; subtitle.Dock = DockStyle.Bottom; subtitle.Height = 22; subtitle.AutoEllipsis = true;
            headings.Controls.Add(title); headings.Controls.Add(subtitle); heading.Controls.Add(headings, 0, 0);
            var views = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 9, 0, 0), WrapContents = false };
            icons = MakeButton("아이콘", "grid_view", delegate { SetView(1); }); icons.Dock = DockStyle.None; icons.Width = 94;
            details = MakeButton("자세히", "view_list", delegate { SetView(4); }); details.Dock = DockStyle.None; details.Width = 94;
            views.Controls.Add(icons); views.Controls.Add(details); heading.Controls.Add(views, 1, 0); main.Controls.Add(heading, 0, 2);

            var fileCard = new Panel { Dock = DockStyle.Fill, BackColor = Palette.Surface, Margin = new Padding(12, 0, 12, 0), Padding = new Padding(0) };
            empty.Dock = DockStyle.Fill; empty.BackColor = Palette.Surface;
            var emptyText = Label("열린 탭이 없습니다\r\n왼쪽에서 위치를 선택하거나 Ctrl+T로 탭을 여세요.", Tokens.FontEmpty, Palette.Muted); emptyText.Dock = DockStyle.Fill; emptyText.TextAlign = ContentAlignment.MiddleCenter; empty.Controls.Add(emptyText);
            workspace.Dock = DockStyle.Fill; fileCard.Controls.Add(workspace); main.Controls.Add(fileCard, 0, 3); SetPaneCount(savedCount, false);
            var info = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(23, 14, 23, 10), Margin = Padding.Empty };
            info.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            info.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42)); info.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            selectionIcon.Dock = DockStyle.Fill; selectionIcon.TabStop = false; selectionIcon.Margin = Padding.Empty; info.Controls.Add(selectionIcon, 0, 0);
            var infoText = new Panel { Dock = DockStyle.Fill }; selection.Dock = DockStyle.Top; selection.Height = 25; selection.AutoEllipsis = true; selection.Font = new Font(Font, FontStyle.Bold);
            metadata.Dock = DockStyle.Bottom; metadata.Height = 23; metadata.ForeColor = Palette.Muted; metadata.AutoEllipsis = true;
            infoText.Controls.Add(selection); infoText.Controls.Add(metadata); info.Controls.Add(infoText, 1, 0); main.Controls.Add(info, 0, 4);
            status.Dock = DockStyle.Fill; status.Padding = Tokens.StatusPadding; status.ForeColor = Palette.Muted; status.BackColor = Palette.Background; status.Font = UiFonts.Create(Tokens.FontCaption); status.AutoEllipsis = true; status.Margin = Padding.Empty; status.Paint += delegate(object sender, PaintEventArgs e) { using (var pen = new Pen(Palette.Line)) e.Graphics.DrawLine(pen, 0, 0, status.Width, 0); }; main.Controls.Add(status, 0, 5);
            shell.Controls.Add(sidebar, 0, 0); shell.Controls.Add(main, 1, 0); Controls.Add(shell);
            nav.Controls.Clear();nav.ColumnStyles.Clear();nav.ColumnCount=8;nav.Padding=Tokens.NavPadding;
            foreach(int width in new[]{Tokens.NavTargetWidth,Tokens.ToolButton,Tokens.ToolButton,Tokens.ToolButton})nav.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,width));
            nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));foreach(int width in new[]{Tokens.ToolButton,Tokens.ViewToolColumn,Tokens.ViewToolColumn})nav.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,width));
            var targetTools=new Panel {Dock=DockStyle.Fill,Margin=Padding.Empty};
            main.RowStyles[1].Height=Tokens.NavHeight;
            paneGrid=new PaneGrid(this){Size=new Size(Tokens.PaneGridSize,Tokens.PaneGridSize),Location=new Point(2,(Tokens.NavHeight-Tokens.NavPadding.Vertical-Tokens.PaneGridSize)/2),Anchor=AnchorStyles.Left|AnchorStyles.Top};
            layoutButton.Width=Tokens.LayoutButtonWidth;layoutButton.Dock=DockStyle.Right;layoutButton.AccessibleName="분할 배치 변경";tips.SetToolTip(layoutButton,"분할 배치 변경 (1–4개)");
            targetTools.Controls.Add(paneGrid);targetTools.Controls.Add(layoutButton);nav.Controls.Add(targetTools,0,0);
            scopeBadge=new TargetBadge {Dock=DockStyle.Left,Width=Tokens.ScopeChipWidth,TextAlign=ContentAlignment.MiddleLeft,Font=UiFonts.Create(Tokens.FontChip,FontStyle.Bold),AccessibleName="탐색 도구 대상 패널"};
            addressBox.Controls.Add(scopeBadge);
            addressEdit=MakeButton("","edit",delegate{EditAddress();},"전체 경로 입력 (Ctrl+L / Alt+D)");addressEdit.Dock=DockStyle.Right;addressEdit.Width=Tokens.AddressEditWidth;addressEdit.AccessibleName="전체 경로 편집";addressBox.Controls.Add(addressEdit);
            InitializeSidebar();
            nav.Controls.Add(MakeButton("","arrow_back",delegate{Travel(0x4000);},"뒤로 (Alt+←)"),1,0);
            nav.Controls.Add(MakeButton("","arrow_forward",delegate{Travel(0x8000);},"앞으로 (Alt+→)"),2,0);
            nav.Controls.Add(MakeButton("","arrow_upward",delegate{Travel(0x2000);},"상위 폴더 (Alt+↑)"),3,0);
            nav.Controls.Add(addressBox,4,0);nav.Controls.Add(MakeButton("","refresh",delegate{RefreshView();},"새로 고침 (F5)"),5,0);
            details.Text=icons.Text="";details.Width=icons.Width=Tokens.ViewToolWidth;details.AccessibleName="자세히";icons.AccessibleName="아이콘";nav.Controls.Add(details,6,0);nav.Controls.Add(icons,7,0);tips.SetToolTip(details,"자세히");tips.SetToolTip(icons,"아이콘");
            InitializeProjectIndex(shell);
            InitializeCaption();
            InitializeThemeChoice(nav);
            InitializeSelectionActions();
            shellMenus=new DarkShellMenus();Disposed+=delegate{shellMenus.Dispose();};
            sidebarScroll=new ScrollOverlay(sidebar,delegate{return places.IsHandleCreated?places.Handle:IntPtr.Zero;},null,places);
            filter = new ShellMessageFilter(this); Application.AddMessageFilter(filter);
            timer.Interval = 400; timer.Tick += delegate { if(formResourcesDisposed||Disposing||IsDisposed)return;foreach (var p in panes.Take(paneCount)) { var h = p.Opened?p.ActiveHost:null; if (h != null && !h.IsBusy) { h.ApplyTheme(); } } WorkspaceTick(); UpdateState(); }; timer.Start();
            Shown += delegate { try { StartProjects(); } catch (Exception ex) { Error(ex); } UpdateState(); };
            FormClosed += delegate { SavePaneSettings(); };
            Resize += delegate { if (!formResourcesDisposed&&!Disposing&&!IsDisposed&&IsHandleCreated) { strip.Reveal(); strip.Invalidate(); } };
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing&&ShellCallLifetime.Depth>0){DeferNativeClose(true);return;}
            // Direct Dispose does not imply FormClosed. Stop thread callbacks
            // before native children start pumping their destruction messages.
            if(disposing&&!formResourcesDisposed){FinishSplitWrite();formResourcesDisposed=true;timer.Stop();if(filter!=null)Application.RemoveMessageFilter(filter);timer.Dispose();tips.Dispose();if(sidebarScroll!=null)sidebarScroll.Dispose();dockGeneration++;if(quickDrop!=null&&!quickDrop.IsDisposed)quickDrop.CloseSafely();CloseProductOverlay(false);DisposeProjects();}
            base.Dispose(disposing);
        }
        void DeferNativeClose(bool dispose)
        {
            nativeCloseDispose|=dispose;if(nativeClosePending)return;nativeClosePending=true;timer.Stop();ShellCallLifetime.WhenIdle(FinishNativeClose);
        }
        void FinishNativeClose()
        {
            if(IsDisposed)return;if(ShellCallLifetime.Depth>0||AppFileCommands.Busy>0||quickDrop!=null&&quickDrop.IsDragging){ShellCallLifetime.WhenIdle(FinishNativeClose);return;}
            bool dispose=nativeCloseDispose;nativeCloseDispose=false;nativeClosePending=false;if(dispose)Dispose();else Close();if(!IsDisposed&&!formResourcesDisposed)timer.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if(SystemInformation.HighContrast) return;
            // Documented Windows 11 DWM attributes. Unsupported versions retain the system frame.
            try { ApplyDwmTheme(); }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }
        protected override void OnShown(EventArgs e){if(!background&&WindowState==FormWindowState.Normal){WindowPlacementPolicy.RestoreVisible(this,Bounds);RememberNormalBounds();}base.OnShown(e);}
        static Label Label(string text, float size, Color ink) { return new Label { Text = text, Font = UiFonts.Create(size), ForeColor = ink, AutoEllipsis = true }; }
        ChromeButton MakeButton(string text, string glyph, EventHandler action, string hint = null)
        {
            var button = new ChromeButton(text, glyph) { Dock = DockStyle.Fill, Margin = new Padding(1, 0, 1, 0), Font = Font, AccessibleName = hint ?? text };
            button.Click += action; if (hint != null) tips.SetToolTip(button, hint); return button;
        }
        void Section(string text)
        { var label = Label(text, Tokens.FontCaption, Palette.Muted); label.Width = Tokens.PlaceWidth; label.Height = 33; label.Padding = new Padding(9, 13, 0, 0); label.Margin = new Padding(0, 7, 0, 4); places.Controls.Add(label); }
        void Place(string name, string glyph, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            var button = MakeButton(name, glyph, delegate { OpenPlace(path); }); button.Dock = DockStyle.None; button.Width = Tokens.PlaceWidth; button.Height = Tokens.PlaceHeight; button.Margin = new Padding(0, Tokens.PlaceGap, 0, Tokens.PlaceGap); button.BackColor = Palette.Background; button.Tag = path;
            tips.SetToolTip(button, path == "demo:" ? "앱이 만든 새 임시 데모 폴더" : path); locationButtons.Add(button); places.Controls.Add(button);
        }
        void PinCurrent(){AddSidebarFolder("work",CurrentPath(),null);}
        internal void OpenPlace(string path) { NavigateAddress(path == "demo:" ? Program.CreateDemo() : path); }
        internal void NewTab() { try { AddTab(CurrentPath()); } catch (Exception ex) { Error(ex); } }
        public ExplorerHost AddTab(string path)
        {
            var owner=panes[activePane];owner.ShowFiles();
            var page=AddDormantTab(owner,new TabSnapshot{Path=path});Tabs.SelectedTab=page;
            return EnsureTab(owner,page);
        }
        internal static string ShortName(string path)
        { if (string.IsNullOrEmpty(path)) return "새 탭"; try { string name = Path.GetFileName(path.TrimEnd('\\')); return string.IsNullOrEmpty(name) ? path : name; } catch(ArgumentException) { return "Windows 보기"; } }
        static bool IsDemo(string path) { if(string.IsNullOrEmpty(path))return false;try{return string.Equals(ShortName(Path.GetDirectoryName(path.TrimEnd('\\'))),"ProjectExplorerTrial",StringComparison.OrdinalIgnoreCase);}catch(ArgumentException){return false;} }
        static string DisplayName(string path) { return IsDemo(path) ? "임시 데모 프로젝트" : ShortName(path); }
        internal void NavigateAddress(string path)
        {
            try { notice = ""; if (ActiveHost == null) { if(Tabs.SelectedTab!=null){tabStates[Tabs.SelectedTab].Path=path;EnsurePane(activePane);}else AddTab(path); } else Native.Check(ActiveHost.Navigate(path)); }
            catch (Exception ex) { Error(ex); }
        }
        void Error(Exception ex) { notice = "이동 실패 · 경로와 접근 권한을 확인하세요.  " + ex.Message; status.Text = notice; tips.SetToolTip(status, notice); }
        internal void Travel(uint flags) { notice = ""; if (ActiveHost != null) { int hr = ActiveHost.Travel(flags); if (hr < 0) notice = "이동할 기록이 없거나 위치를 열 수 없습니다. (0x" + hr.ToString("X8") + ")"; } UpdateState(); }
        internal void RefreshView() { if (ActiveHost != null) try { if(!ActiveHost.CanInteract)ActiveHost.RetryNavigation();else ActiveHost.RefreshView(); selectionKey = ""; } catch (Exception ex) { Error(ex); } }
        internal void SetView(uint mode) { if (ActiveHost != null && ActiveHost.CanInteract) try { ActiveHost.SetViewMode(mode); UpdateState(); } catch (Exception ex) { Error(ex); } }
        public void CloseTab(TabPage page) { if (formResourcesDisposed||Disposing||IsDisposed||page == null||page.IsDisposed) return;if(ShellCallLifetime.Depth>0){ShellCallLifetime.WhenIdle(delegate{if(!IsDisposed)CloseTab(page);});return;} var owner=page.Parent as TabControl;if(owner!=null)owner.TabPages.Remove(page);tabStates.Remove(page); page.Dispose(); selectionKey = ""; UpdateState(); }
        public void CloseAllTabs() {if(ShellCallLifetime.Depth>0){ShellCallLifetime.WhenIdle(delegate{if(!IsDisposed)CloseAllTabs();});return;}bool before=changingProject;changingProject=true;try{ foreach (var p in panes) while (p.Tabs.TabCount > 0) { var page = p.Tabs.TabPages[0]; p.Tabs.TabPages.Remove(page);tabStates.Remove(page);page.Dispose(); }}finally{changingProject=before;} UpdateState(); }
        int addressPane;string addressProject;ChromeButton addressEdit;
        internal void EditAddress() { addressPane=activePane;addressProject=CurrentProjectId;address.Text = CurrentPath(); crumbs.Visible = false; address.Visible = true;address.BringToFront();address.Focus(); address.SelectAll(); }
        void FinishEdit() { address.Visible = false; crumbs.Visible = true; lastPath = ""; UpdateState(); }
        internal void ClickCrumb(int index) { if (index >= 0 && index < crumbPaths.Length) NavigateAddress(crumbPaths[index]); }
        Label scopeBadge;
        void BuildCrumbs(string path)
        {
            crumbs.SuspendLayout(); foreach (Control c in crumbs.Controls.Cast<Control>().ToArray()) c.Dispose(); crumbs.Controls.Clear();
            var paths = new List<string>();
            try
            {
                string root = Path.GetPathRoot(path);
                if (!string.IsNullOrEmpty(root))
                { paths.Add(root); string current = root; foreach (string part in path.Substring(root.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries)) { current = Path.Combine(current, part); paths.Add(current); } }
            }
            catch (ArgumentException) { }
            if (paths.Count == 0 && path.Length > 0) paths.Add(path);
            crumbPaths = paths.ToArray();
            // Reserve the current folder first; remove wide parents before they can push it out of the viewport.
            int available=Math.Max(0,crumbs.ClientSize.Width-U(Tokens.Space4));
            var widths=paths.Select((p,i)=>CrumbWidth(i==0?p.TrimEnd('\\'):DisplayName(p))).ToArray();
            var visible=Enumerable.Range(0,paths.Count).Where(i=>paths.Count<=3||i==0||i>=paths.Count-2).ToList();
            while(visible.Count>1&&visible.Sum(i=>widths[i])+(visible.Count<paths.Count?U(Tokens.CrumbOverflowWidth):0)>available)
                visible.Remove(visible.Where(i=>i!=paths.Count-1).OrderByDescending(i=>widths[i]).First());
            int used=0;
            if(visible.Count<paths.Count){int width=Math.Min(U(Tokens.CrumbOverflowWidth),Math.Max(1,available-U(Tokens.Space20*2)));var overflow=new ChromeButton("…","more_horiz"){IconOnly=true,Width=width,Height=U(Tokens.CrumbHeight),Margin=Padding.Empty,AccessibleName="상위 폴더 목록",BackColor=Palette.Address};overflow.Click+=delegate{ShowAncestorMenu(overflow);};crumbs.Controls.Add(overflow);used+=width;}
            foreach (int i in visible)
            {
                int index = i; string text = i == 0 ? paths[i].TrimEnd('\\') : DisplayName(paths[i]); if (text.Length == 2 && text[1] == ':') text += "\\";
                var b = new ChromeButton(text, null) { Chevron = i != paths.Count - 1, ForeColor = Palette.Muted, Width = CrumbWidth(text), Height = U(Tokens.CrumbHeight), Margin = Padding.Empty, BackColor = Palette.Address, Font = Font, AccessibleName = paths[i] };
                if(i==paths.Count-1)b.Width=Math.Max(1,Math.Min(b.Width,available-used));used+=b.Width;
                if(i==paths.Count-1){b.ForeColor=Palette.ProjectAccent;}
                b.Click += delegate { if(index==crumbPaths.Length-1)EditAddress();else ClickCrumb(index); }; tips.SetToolTip(b,panes[activePane].PaneName+" · "+paths[i]+(i==paths.Count-1?" · 클릭하여 전체 경로 입력":" · 이 폴더로 이동")); crumbs.Controls.Add(b);
            }
            crumbs.ResumeLayout(); tips.SetToolTip(crumbs, path + "\r\nCtrl+L: 전체 경로 입력");
        }
        // ThemeControl paints every child with Text; crumbs keep Muted parents and an accent current folder.
        void RecolorCrumbs(){if(crumbs==null||crumbPaths==null)return;string current=crumbPaths.Length>0?crumbPaths[crumbPaths.Length-1]:null;foreach(var b in crumbs.Controls.OfType<ChromeButton>())if(b.Chevron||b.AccessibleName==current)b.ForeColor=b.AccessibleName==current?Palette.ProjectAccent:Palette.Muted;}
        int CrumbWidth(string text){return Math.Min(U(Tokens.CrumbMaxWidth),Math.Max(U(Tokens.CrumbMinWidth),TextRenderer.MeasureText(text+"   ›",Font).Width+U(Tokens.CrumbTextPad)));}
        ContextMenuStrip ancestorMenu;internal ContextMenuStrip AncestorMenu{get{return ancestorMenu;}}
        void ShowAncestorMenu(Control anchor){if(ancestorMenu!=null)ancestorMenu.Close();var menu=new ContextMenuStrip{Renderer=new DarkMenuRenderer()};ancestorMenu=menu;foreach(string path in crumbPaths){string target=path;var item=menu.Items.Add(path);item.AccessibleName="폴더로 이동 · "+path;item.Click+=delegate{if(SameAddress(target,CurrentPath()))EditAddress();else NavigateAddress(target);};}menu.Closed+=delegate{if(ReferenceEquals(ancestorMenu,menu))ancestorMenu=null;if(!IsDisposed&&IsHandleCreated)BeginInvoke((MethodInvoker)delegate{menu.Dispose();});else menu.Dispose();};menu.Show(anchor,new Point(0,anchor.Height));}
        static bool SameAddress(string a,string b){return string.Equals(a.TrimEnd('\\'),b.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);}
        internal bool HandleShortcut(Keys key)
        {
            if(key==(Keys.Control|Keys.W)){bool quick=quickDrop!=null&&(quickDrop.ContainsFocus||HostFileMenu.CurrentHost==quickDrop.Files);HostFileMenu.AfterMenu(delegate{if(quick)quickDrop.Dismiss();else Close();});return true;}
            if(key==(Keys.Control|Keys.N)){string path=quickDrop!=null&&(quickDrop.ContainsFocus||HostFileMenu.CurrentHost==quickDrop.Files)?quickDrop.FolderPath:CurrentPath();HostFileMenu.AfterMenu(delegate{OpenSeparateWindow(path);});return true;}
            if(key==(Keys.Control|Keys.Z)&&!AppFileCommands.TextEditor(FocusWindow())){if(ActiveHost!=null)AppFileCommands.Undo(ActiveHost);else ActionNotice("되돌릴 파일 보기가 없습니다.");return true;}
            if(key==(Keys.Control|Keys.K)){OpenAssistant();return true;}
            if(key==(Keys.Alt|Keys.I)){OpenManagement();return true;}
            if(productOverlay!=null){if(key==Keys.Escape){CloseProductOverlay(true);return true;}if(key==Keys.F6||key==Keys.F2||key==(Keys.Control|Keys.T)||key==(Keys.Control|Keys.W)||key==(Keys.Control|Keys.F4)||key==(Keys.Control|Keys.Tab)||key==(Keys.Control|Keys.Shift|Keys.Tab)||key==(Keys.Control|Keys.L)||key==(Keys.Alt|Keys.D)||key==(Keys.Alt|Keys.Left)||key==(Keys.Alt|Keys.Right)||key==(Keys.Alt|Keys.Up)||key==Keys.F5)return true;}
            if(key==Keys.F2)HideActionDock();
            if(key==Keys.F8&&DockVisible){actionDock.Controls.OfType<ChromeButton>().First().Focus();return true;}
            if(key==Keys.Escape&&quickDrop!=null&&quickDrop.Visible){quickDrop.Dismiss();return true;}
            if(key==(Keys.Alt|Keys.F4)){Close();return true;}
            if(key==(Keys.Alt|Keys.Space)){ShowWindowMenu(PointToScreen(new Point(8,Caption.Bottom)));return true;}
            if (key == (Keys.Control | Keys.L) || key == (Keys.Alt | Keys.D)) { EditAddress(); return true; }
            if (key == (Keys.Control | Keys.T)) { NewTab(); return true; }
            if (key == (Keys.Control | Keys.F4)) { CloseTab(Tabs.SelectedTab); return true; }
            if (key == (Keys.Control | Keys.Tab) || key == (Keys.Control | Keys.Shift | Keys.Tab)) { if (Tabs.TabCount > 0) Tabs.SelectedIndex = (Tabs.SelectedIndex + Tabs.TabCount + ((key & Keys.Shift) != 0 ? -1 : 1)) % Tabs.TabCount; return true; }
            if (key == (Keys.Alt | Keys.Left)) { Travel(0x4000); return true; }
            if (key == (Keys.Alt | Keys.Right)) { Travel(0x8000); return true; }
            if (key == (Keys.Alt | Keys.Up)) { Travel(0x2000); return true; }
            if (key == Keys.F5) { RefreshView(); return true; }
            if (key == Keys.F6) { SetActivePane((activePane + 1) % paneCount, true); return true; }
            if (key == (Keys.Control|Keys.Alt|Keys.Right)||key==(Keys.Control|Keys.Alt|Keys.Left)){int i=Array.IndexOf(ProjectIds,CurrentProjectId);SwitchProject(ProjectIds[(i+ProjectCount+((key&Keys.Right)==Keys.Right?1:-1))%ProjectCount]);return true;}
            return false;
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) { return SidebarShortcut(Control.FromHandle(msg.HWnd),keyData) || HandleShortcut(keyData) || base.ProcessCmdKey(ref msg, keyData); }
        internal void UpdateState()
        {
            if (updating || IsDisposed || Disposing || formResourcesDisposed) return; updating = true;
            try
            {
                ExplorerHost host = ActiveHost; string path = PanePath(panes[activePane]);
                empty.Visible = host == null; if (empty.Visible) empty.BringToFront();
                if (!address.Visible && lastPath != path) { BuildCrumbs(path); lastPath = path; address.Text = path; }
                title.Text = host == null ? "작업할 위치를 열어 보세요" : IsDemo(path) ? "임시 데모 프로젝트" : ShortName(path);
                subtitle.Text = host == null ? "바로가기 · 드라이브 · 새 탭" : IsDemo(path) ? "앱이 만든 임시 파일로 탐색 기능을 확인하세요" : "Windows 파일 보기";
                foreach (var b in locationButtons) { bool active = string.Equals(b.Tag as string, path, StringComparison.OrdinalIgnoreCase); if (b.Active != active) { b.Active = active; b.Invalidate(); } }
                details.Enabled = icons.Enabled = host != null && host.CanInteract; int count = 0;
                bool oldDetails=details.Active,oldIcons=icons.Active;
                if (host != null && !host.IsBusy && host.CompleteCount > 0) try { count = host.ItemCount(true); uint mode = host.GetViewMode(); details.Active = mode == 4; icons.Active = mode == 1; } catch (System.Runtime.InteropServices.COMException) { }
                if(oldDetails!=details.Active)details.Invalidate();if(oldIcons!=icons.Active)icons.Invalidate(); string selectedPath = "";
                if (count == 1) try { selectedPath = host.SelectedPaths().FirstOrDefault() ?? ""; } catch (System.Runtime.InteropServices.COMException) { }
                string key = path + "|" + count + "|" + selectedPath;
                if (selectionKey != key)
                {
                    selectionKey = key; int version = ++metadataVersion;
                    selectionIcon.Glyph = count == 1 ? "description" : "folder"; selectionIcon.Invalidate();
                    if (count == 0) { selection.Text = host == null ? "선택한 항목 없음" : DisplayName(path); metadata.Text = host == null ? "새 탭  Ctrl+T   ·   경로 입력  Ctrl+L" : "폴더  ·  항목을 선택하면 정보를 표시합니다"; }
                    else if (count > 1) { selection.Text = count + "개 항목 선택"; metadata.Text = "여러 항목  ·  크기 합계는 계산하지 않습니다"; }
                    else
                    { selection.Text = ShortName(selectedPath); string extension = Path.GetExtension(selectedPath); metadata.Text = (string.IsNullOrEmpty(extension) ? "항목" : extension.ToUpperInvariant() + " 항목") + "  ·  메타데이터 확인 중"; LoadMetadata(selectedPath, version); }
                    tips.SetToolTip(selection, selectedPath.Length == 0 ? path : selectedPath);
                }
                string loading=host!=null&&!string.IsNullOrEmpty(host.LoadStatus)?host.LoadStatus.Replace("\r\n"," · "):"";
                status.Text = notice.Length > 0 ? notice :loading.Length>0?loading:count==0?"항목을 선택하면 정보를 표시합니다.":selection.Text+"  ·  "+metadata.Text;
                tips.SetToolTip(status,status.Text);
                tips.SetToolTip(layoutButton,"분할 배치 변경 (1–4개)");
                UpdateActionDock(host);
            }
            finally { updating = false; }
        }
        async void LoadMetadata(string path, int version)
        {
            // Never walk a directory or request remote metadata. A local stat runs off the UI thread.
            if (string.IsNullOrEmpty(path)) { metadata.Text = "항목 정보 없음"; return; }
            if (path.StartsWith("\\\\") || (path.Length >= 3 && Native.GetDriveType(Path.GetPathRoot(path)) == 4)) { metadata.Text = "네트워크 항목  ·  추가 메타데이터 조회 생략"; return; }
            string text = await Task.Run(delegate
            {
                try
                {
                    FileAttributes attributes = File.GetAttributes(path); bool folder = (attributes & FileAttributes.Directory) != 0;
                    if (folder) return "파일 폴더  ·  수정 " + Directory.GetLastWriteTime(path).ToString("yyyy.MM.dd HH:mm") + "  ·  크기 집계 없음";
                    var f = new FileInfo(path); string ext = f.Extension;
                    return (ext.Length == 0 ? "파일" : ext.TrimStart('.').ToUpperInvariant() + " 파일") + "  ·  " + FormatBytes(f.Length) + "  ·  수정 " + f.LastWriteTime.ToString("yyyy.MM.dd HH:mm");
                }
                catch (Exception ex) { if (!(ex is IOException) && !(ex is UnauthorizedAccessException) && !(ex is ArgumentException)) throw; return "메타데이터를 읽을 수 없습니다"; }
            });
            if (!formResourcesDisposed&&!Disposing&&!IsDisposed && version == metadataVersion) { metadata.Text = text; selectionIcon.Glyph = text.StartsWith("파일 폴더") ? "folder" : "description"; selectionIcon.Invalidate(); }
        }
        static string FormatBytes(long bytes) { return bytes < 1024 ? bytes + " B" : bytes < 1048576 ? (bytes / 1024.0).ToString("0.#") + " KB" : (bytes / 1048576.0).ToString("0.#") + " MB"; }
    }
}
