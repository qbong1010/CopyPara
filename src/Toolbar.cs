using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // Toggle buttons grouped side by side (split count, list/tile view). No frame: only the pressed one
    // and the hovered one get a plate (ChromeButton), so the group reads as icons.
    internal sealed class SegmentedGroup : Panel
    {
        internal SegmentedGroup(params ChromeButton[] segments)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Anchor = AnchorStyles.Left; Margin = Padding.Empty;
            Size = new Size(segments.Length * Tokens.SegmentWidth + Tokens.Space4, Tokens.SegmentHeight);
            for (int i = 0; i < segments.Length; i++)
            {
                var b = segments[i]; b.IconOnly = true; b.Dock = DockStyle.None; b.Margin = Padding.Empty;
                b.SetBounds(Tokens.Space2 + i * Tokens.SegmentWidth, Tokens.Space2, Tokens.SegmentWidth, Tokens.SegmentHeight - Tokens.Space4);
                Controls.Add(b);
            }
        }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Parent == null ? Palette.Background : Parent.BackColor); }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            // DPI scaling moves the children proportionally; only the canvas colour needs keeping.
            foreach (Control c in Controls) c.BackColor = Palette.Background;
        }
        internal void Repaint() { foreach (Control c in Controls) { c.BackColor = Palette.Background; c.Invalidate(); } Invalidate(); }
    }

    // "파일 검색…" field: magnifier and a borderless text box on a quiet fill; the accent outline shows only while typing.
    internal sealed class SearchField : Panel
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int message, IntPtr wp, string text);
        internal readonly TextBox Input = new TextBox { BorderStyle = BorderStyle.None, AccessibleName = "파일 검색 · 활성 패널 현재 폴더 이름 필터" };
        internal bool Collapsed { get; private set; }
        internal SearchField()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Controls.Add(Input); Margin = new Padding(Tokens.Space4, 0, Tokens.Space4, 0); Height = Tokens.ControlHeight;
            Anchor = AnchorStyles.Left | AnchorStyles.Right; Cursor = Cursors.IBeam;
            AccessibleName = "파일 검색 (Ctrl+F)"; AccessibleRole = AccessibleRole.Grouping;
            Input.HandleCreated += delegate { SendMessage(Input.Handle, 0x1501, new IntPtr(1), "파일 검색…"); };
            Input.GotFocus += delegate { Invalidate(); }; Input.LostFocus += delegate { Invalidate(); };
        }
        internal void SetCollapsed(bool collapsed)
        {
            Collapsed = collapsed; Input.Visible = !collapsed; Cursor = collapsed ? Cursors.Hand : Cursors.IBeam; TabStop = collapsed; Arrange(); Invalidate();
        }
        void Arrange()
        {
            float s = DeviceDpi / 96f; int left = (int)Math.Round((Tokens.SearchPadding.Left + Tokens.IconSize + Tokens.Space4) * s);
            Input.SetBounds(left, Math.Max(0, (Height - Input.PreferredHeight) / 2), Math.Max(1, Width - left - (int)Math.Round(Tokens.SearchPadding.Right * s)), Input.PreferredHeight);
        }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Arrange(); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); if (!Collapsed) Input.Focus(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Color canvas = Parent == null ? Palette.Background : Parent.BackColor;
            e.Graphics.Clear(canvas); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float s = DeviceDpi / 96f;
            using (var path = Palette.Round(new RectangleF(.5f, .5f, Width - 1, Height - 1), Tokens.RadiusControl * s))
            {
                using (var fill = new SolidBrush(Palette.Address)) e.Graphics.FillPath(fill, path);
                if (Input.Focused || SystemInformation.HighContrast) using (var pen = new Pen(Input.Focused ? Palette.ProjectAccent : Palette.CardLine, Tokens.Hairline)) e.Graphics.DrawPath(pen, path);
            }
            int icon = (int)Math.Round(Tokens.IconSize * s);
            int x = Collapsed ? (Width - icon) / 2 : (int)Math.Round(Tokens.SearchPadding.Left * s);
            Palette.DrawGlyph(e.Graphics, "search", new Rectangle(x, (Height - icon) / 2, icon, icon), Palette.Muted);
        }
    }

    public sealed partial class ExplorerForm
    {
        SearchField searchBox; TextBox searchText; SegmentedGroup splitGroup, viewGroup;
        ChromeButton moreButton;
        bool toolbarCompact, searchOpen, toolbarArranging;

        // Main-area chrome sits on the canvas colour; cards and framed controls sit on the surface colour.
        bool OnCanvas(Control c)
        {
            if (c == mainGrid || c == navBar || projectIndex != null && c == projectIndex.Parent) return true;
            var parent = c.Parent;
            return parent != null && (parent is SegmentedGroup || parent == mainGrid || parent == navBar || projectIndex != null && parent == projectIndex.Parent);
        }

        ChromeButton ToolButton(string glyph, string hint, EventHandler action)
        {
            var b = MakeButton("", glyph, action, hint); b.BackColor = Palette.Background; return b;
        }

        void InitializeToolbar(TableLayoutPanel nav)
        {
            foreach (Control old in System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Cast<Control>(nav.Controls))) if (old != addressBox) { tips.SetToolTip(old, null); old.Dispose(); }
            nav.Controls.Clear(); nav.ColumnStyles.Clear(); nav.ColumnCount = 8; nav.Padding = Tokens.NavPadding;

            split4Button = MakeButton("", "split4", delegate { SetPaneCount(4); }, "4분할 보기");
            split2Button = MakeButton("", "split2", delegate { SetPaneCount(2); }, "2분할 보기");
            splitGroup = new SegmentedGroup(split4Button, split2Button) { AccessibleName = "분할 배치 전환", AccessibleRole = AccessibleRole.ToolBar };
            splitGroup.Margin = new Padding(0, 0, Tokens.Space8, 0);

            details = MakeButton("", "view_list", delegate { SetView(4); }, "자세히"); details.AccessibleName = "자세히";
            icons = MakeButton("", "view_tiles", delegate { SetView(1); }, "아이콘"); icons.AccessibleName = "아이콘";
            viewGroup = new SegmentedGroup(details, icons) { AccessibleName = "목록·타일 보기 전환", AccessibleRole = AccessibleRole.ToolBar };
            viewGroup.Margin = new Padding(Tokens.Space4, 0, Tokens.Space4, 0);

            scopeBadge = new TargetBadge { Dock = DockStyle.Left, Width = Tokens.ScopeChipWidth, TextAlign = ContentAlignment.MiddleLeft, Font = UiFonts.Create(Tokens.FontChip, FontStyle.Bold), AccessibleName = "탐색 도구 대상 패널" };
            addressBox.Controls.Add(scopeBadge);
            addressEdit = MakeButton("", "edit", delegate { EditAddress(); }, "전체 경로 입력 (Ctrl+L / Alt+D)"); addressEdit.Dock = DockStyle.Right; addressEdit.Width = Tokens.AddressEditWidth; addressEdit.AccessibleName = "전체 경로 편집"; addressBox.Controls.Add(addressEdit);

            searchBox = new SearchField(); searchText = searchBox.Input; tips.SetToolTip(searchBox, "활성 패널 현재 폴더에서 이름으로 거르기 (Ctrl+F, Esc로 해제)");
            moreButton = ToolButton("more_horiz", "더 보기 · 분할 배치, 새로 고침(F5), 테마, 프로젝트 관리", delegate { ShowMoreMenu(); }); moreButton.IconOnly = true;
            moreButton.Margin = new Padding(Tokens.Space4, 0, 0, 0); moreButton.Dock = DockStyle.None; moreButton.Anchor = AnchorStyles.Left | AnchorStyles.Right; moreButton.Height = Tokens.ControlHeight;

            var back = ToolButton("arrow_back", "뒤로 (Alt+←)", delegate { Travel(0x4000); });
            var forward = ToolButton("arrow_forward", "앞으로 (Alt+→)", delegate { Travel(0x8000); });
            var up = ToolButton("arrow_upward", "상위 폴더 (Alt+↑)", delegate { Travel(0x2000); });
            for (int i = 0; i < 8; i++) nav.ColumnStyles.Add(new ColumnStyle(i == 4 ? SizeType.Percent : SizeType.Absolute, i == 4 ? 100 : Tokens.ToolButton));
            Control[] row = { splitGroup, back, forward, up, addressBox, searchBox, viewGroup, moreButton };
            for (int i = 0; i < row.Length; i++) nav.Controls.Add(row[i], i, 0);

            searchText.TextChanged += delegate { QueueFilter(); };
            searchText.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { ClearSearch(); if (ActiveHost != null) FocusWhenReady(ActiveHost); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Enter) { ApplyFilterNow(); if (ActiveHost != null) FocusWhenReady(ActiveHost); e.SuppressKeyPress = true; }
            };
            searchText.LostFocus += delegate { if (!formResourcesDisposed && !IsDisposed && searchText.TextLength == 0 && searchOpen) { searchOpen = false; BeginInvoke((MethodInvoker)ArrangeToolbar); } };
            searchBox.Click += delegate { if (searchBox.Collapsed) FocusSearch(); };
            searchBox.KeyDown += delegate(object s, KeyEventArgs e) { if (searchBox.Collapsed && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) { FocusSearch(); e.SuppressKeyPress = true; } };
            nav.SizeChanged += delegate { ArrangeToolbar(); };
            ArrangeToolbar();
        }

        // Wide windows show the search field. Narrow ones keep the address bar usable by folding it to an icon; the "패널 N" chip needs extra room (the accent ring shows the target).
        void ArrangeToolbar()
        {
            if (navBar == null || searchBox == null || toolbarArranging || formResourcesDisposed || IsDisposed) return;
            toolbarArranging = true;
            try
            {
                float s = DeviceDpi / 96f;
                toolbarCompact = navBar.Width > 0 && navBar.Width < Tokens.ToolbarCompactWidth * s;
                int group = 2 * Tokens.SegmentWidth + Tokens.Space4;
                float[] widths = {
                    group + (toolbarCompact ? Tokens.Space4 : Tokens.Space8), Tokens.ToolButton, Tokens.ToolButton, Tokens.ToolButton, 0,
                    toolbarCompact && !searchOpen ? Tokens.ToolButton + Tokens.Space4 : toolbarCompact ? Tokens.SearchWidth - Tokens.ToolButton : Tokens.SearchWidth,
                    group + (toolbarCompact ? Tokens.Space4 : Tokens.Space8), Tokens.ToolButton + Tokens.Space4 };
                var side = new Padding(toolbarCompact ? Tokens.Space2 : Tokens.Space4, 0, toolbarCompact ? Tokens.Space2 : Tokens.Space4, 0);
                splitGroup.Margin = new Padding(0, 0, toolbarCompact ? Tokens.Space4 : Tokens.Space8, 0);
                viewGroup.Margin = searchBox.Margin = side;
                navBar.SuspendLayout();
                for (int i = 0; i < widths.Length; i++) if (i != 4) navBar.ColumnStyles[i].Width = widths[i] * s;
                searchBox.SetCollapsed(toolbarCompact && !searchOpen);
                // Clicking the path or an empty spot still opens the editor when the pencil is hidden.
                addressEdit.Visible = !toolbarCompact;
                navBar.ResumeLayout(true);
                // The chip yields to the parent folders: it shows only when the address bar has room to spare.
                scopeBadge.Visible = addressBox.Width >= Tokens.ScopeChipMinAddress * s;
                splitGroup.Repaint(); viewGroup.Repaint(); lastPath = "";
            }
            finally { toolbarArranging = false; }
        }

        internal void FocusSearch()
        {
            if (searchBox == null) return;
            if (searchBox.Collapsed) { searchOpen = true; ArrangeToolbar(); }
            searchText.Focus(); searchText.SelectAll();
        }

        void ShowMoreMenu()
        {
            var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer() };
            string[] names = { "1개 · 단일", "2개 · 좌우", "3개 · 1 + 2", "4개 · 2 × 2" };
            for (int i = 1; i <= 4; i++)
            {
                int count = i; var item = new ToolStripMenuItem("분할 " + names[i - 1]) { Checked = i == paneCount };
                item.Click += delegate { if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) SetPaneCount(count); }); };
                menu.Items.Add(item);
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("새 탭 (Ctrl+T)", null, delegate { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) NewTab(); }); });
            menu.Items.Add("경로 입력 (Ctrl+L)", null, delegate { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) EditAddress(); }); });
            menu.Items.Add("새로 고침 (F5)", null, delegate { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) RefreshView(); }); });
            menu.Items.Add(new ToolStripSeparator());
            AddThemeItems(menu);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("프로젝트 관리 (Alt+I)", null, delegate { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) OpenManagement(); }); });
            menu.Items.Add("AI 도우미 (Ctrl+K)", null, delegate { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) OpenAssistant(); }); });
            CloseSidebarMenu(menu); menu.Show(moreButton, new Point(moreButton.Width - menu.PreferredSize.Width, moreButton.Height));
        }
    }
}
