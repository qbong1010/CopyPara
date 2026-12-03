using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed class GlyphView : Control
    {
        public string Glyph = "folder";
        public GlyphView() { SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e) { int size = Tokens.Scale(29, Font); Palette.DrawGlyph(e.Graphics, Glyph, new Rectangle(0, (Height - size) / 2, size, size), Palette.Accent); }
    }

    // Only the surrounding chrome is drawn here; the file view stays Windows Shell.
    internal sealed class ChromeButton : Button
    {
        public string Glyph;
        public bool Active;
        internal bool IconOnly;internal string DriveBadge;
        // Address segment with a trailing chevron, and the sidebar section-title style.
        internal bool Chevron, SectionTitle; Font sectionFont;
        protected override void Dispose(bool disposing) { if (disposing && sectionFont != null) sectionFont.Dispose(); base.Dispose(disposing); }
        // Hover/pressed fill radius. Window caption buttons pass 0 (square, like the OS).
        internal float Radius=Tokens.RadiusControl;
        bool hover;
        int U(int value) { return Tokens.Scale(value, Font); }
        public ChromeButton(string text, string glyph)
        {
            Text = text; Glyph = glyph; FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0; ForeColor = Palette.Text; BackColor = Palette.Surface;
            Cursor = Cursors.Hand; Height = Tokens.ControlHeight; TabStop = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Color plate = Active ? Palette.Selected : hover ? Palette.Hover : BackColor;
            e.Graphics.Clear(Radius > 0 ? BackColor : plate);
            if (Radius > 0 && plate != BackColor)
            {
                var smoothing = e.Graphics.SmoothingMode; e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Palette.Round(new RectangleF(0, 0, Width, Height), U((int)Tokens.RadiusControl))) using (var brush = new SolidBrush(plate)) e.Graphics.FillPath(brush, path);
                e.Graphics.SmoothingMode = smoothing;
            }
            Color ink = Enabled ? (Active ? Palette.Accent : ForeColor) : Palette.Muted;
            int inset = U(Tokens.Space10);
            // Sidebar section title (Onlook .section-toggle): bold muted label, small chevron after it.
            if (SectionTitle)
            {
                Font label = UiFonts.Relative(ref sectionFont, Font, Tokens.FontSection, FontStyle.Bold); Color quiet = hover ? Palette.Text : Palette.Muted;
                int textWidth = Math.Min(Math.Max(0, Width - inset - U(Tokens.IconSmall + Tokens.Space8)), TextRenderer.MeasureText(Text, label, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width);
                TextRenderer.DrawText(e.Graphics, Text, label, new Rectangle(inset, 0, textWidth, Height), quiet, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int chevron = U(Tokens.CrumbChevron);
                if (!string.IsNullOrEmpty(Glyph)) Palette.DrawGlyph(e.Graphics, Glyph, new Rectangle(inset + textWidth + U(Tokens.Space4), (Height - chevron) / 2, chevron, chevron), quiet);
                if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(3, 3, Width - 6, Height - 6), ink, BackColor);
                return;
            }
            if (!string.IsNullOrEmpty(Glyph))
            {
                int icon=U(Tokens.IconSize);int gx=IconOnly?(Width-icon)/2:U(Tokens.Space10);var glyphBounds=new Rectangle(gx,(Height-icon)/2,icon,icon);
                // Icons sit one step quieter than labels (Onlook: muted icon, text colour label).
                Color glyphInk=Active||!Enabled||hover?ink:Palette.QuietIcon(ink);
                if(!string.IsNullOrEmpty(DriveBadge)&&IconOnly)
                {
                    // Collapsed sidebar: the drive letter is the only label, so it gets its own
                    // plate in the lower-right corner, clear of a slightly smaller drive glyph.
                    int small=U(Tokens.IconSmall),badge=U(Tokens.DriveBadge);
                    var drive=new Rectangle(gx,glyphBounds.Top,small,small);Palette.DrawGlyph(e.Graphics,Glyph,drive,glyphInk);
                    var badgeBox=new Rectangle(gx+icon-badge+U(Tokens.Space2),glyphBounds.Bottom-badge+U(Tokens.Space2),badge,badge);
                    var smoothing=e.Graphics.SmoothingMode;e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                    using(var path=Palette.Round(badgeBox,Tokens.RadiusThumb))using(var fill=new SolidBrush(Active?Palette.ChipFill:Palette.Address))e.Graphics.FillPath(fill,path);
                    e.Graphics.SmoothingMode=smoothing;
                    using(var letter=new Font(Font.FontFamily,Tokens.FontChip*Font.SizeInPoints/Tokens.FontBody,FontStyle.Bold))TextRenderer.DrawText(e.Graphics,DriveBadge,letter,badgeBox,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
                }
                else Palette.DrawGlyph(e.Graphics,Glyph,glyphBounds,glyphInk);
                inset = U(Tokens.IconTextInset);
            }
            // Address segment: label, then a small muted chevron (Onlook .address ChevronRight 12).
            if (Chevron && !IconOnly && !string.IsNullOrEmpty(Text))
            {
                int chevron = U(Tokens.CrumbChevron), right = Width - chevron - U(Tokens.Space4);
                TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(inset, 0, Math.Max(0, right - inset - U(Tokens.Space2)), Height), hover ? Palette.Text : ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                Palette.DrawGlyph(e.Graphics, "chevron_right", new Rectangle(right, (Height - chevron) / 2, chevron, chevron), Palette.Muted);
                if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(3, 3, Width - 6, Height - 6), ink, BackColor);
                return;
            }
            // Window caption buttons: the OS caption glyphs when a Segoe icon font exists.
            string caption = Radius == 0 && string.IsNullOrEmpty(Glyph) ? UiIcons.CaptionGlyph(Text) : null;
            if (caption != null) { int box = U(Tokens.Space10 + Tokens.Space2); Palette.DrawGlyph(e.Graphics, caption, new Rectangle((Width - box) / 2, (Height - box) / 2, box, box), ink); }
            else if (!IconOnly&&!string.IsNullOrEmpty(Text))
                TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(inset, 0, Math.Max(0, Width - inset - U(Tokens.Space8)), Height), ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(3, 3, Width - 6, Height - 6), ink, BackColor);
        }
    }

    // Keep TabControl's real pages and selection semantics, with our accessible tab strip above.
    internal sealed class ViewPages : TabControl
    {
        public override Rectangle DisplayRectangle { get { return ClientRectangle; } }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x14&&m.WParam!=IntPtr.Zero){using(var g=Graphics.FromHdc(m.WParam))g.Clear(Palette.Surface);m.Result=new IntPtr(1);return;}
            if (m.Msg == 0x1328) { m.Result = IntPtr.Zero; return; } // TCM_ADJUSTRECT
            base.WndProc(ref m);
        }
    }

    internal sealed class TabStrip : Control
    {
        readonly TabControl pages;
        readonly ToolTip tabTips=new ToolTip();
        int hovered=-2;
        int first;
        internal bool PaneActive;
        internal Color PaneTint;
        int U(int value) { return Tokens.Scale(value, Font); }
        public event EventHandler AddRequested;
        public event EventHandler CloseRequested;
        public TabPage ClosePage;
        int Reserved {get{return Width>=U(Tokens.TabScrollMinStrip)&&pages.TabCount>1?U(Tokens.TabScrollZone):U(Tokens.TabAddZone);}}
        int TabArea {get{return Math.Max(1,Width-Reserved);}}
        int TabWidth { get { return pages.TabCount<=1?TabArea:Math.Min(TabArea,Math.Max(U(Tokens.TabMinWidth), Math.Min(U(Tokens.TabMaxWidth), TabArea / Math.Max(1, Math.Min(4, pages.TabCount))))); } }
        int Capacity { get { return Math.Max(1, TabArea / TabWidth); } }
        public TabStrip(TabControl tabs)
        {
            pages = tabs; Height = 48; Dock = DockStyle.Fill; TabStop = true;
            AccessibleName = "열린 탭, Ctrl+Tab으로 전환"; AccessibleRole = AccessibleRole.PageTabList;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            pages.SelectedIndexChanged += delegate { Reveal(); Invalidate(); };
            pages.ControlAdded += delegate { Reveal(); Invalidate(); };
            pages.ControlRemoved += delegate { Reveal(); Invalidate(); };
        }
        public void Reveal()
        {
            int selected = pages.SelectedIndex;
            if (selected < first) first = Math.Max(0, selected);
            if (selected >= first + Capacity) first = selected - Capacity + 1;
            first = Math.Max(0, Math.Min(first, Math.Max(0, pages.TabCount - Capacity)));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);int index=first+e.X/TabWidth;int key=e.X>=Width-U(Tokens.TabAddZone)?-1:index;
            if(hovered!=key){hovered=key;tabTips.SetToolTip(this,key==-1?"새 탭 (Ctrl+T)":index>=0&&index<pages.TabCount?pages.TabPages[index].Text+(pages.TabCount==1?"\r\n닫기: Ctrl+F4 / 가운데 클릭":"\r\n닫기: × / Ctrl+F4"):"");}
        }
        protected override void Dispose(bool disposing){if(disposing){tabTips.Dispose();if(titleFont!=null)titleFont.Dispose();}base.Dispose(disposing);}
        Font titleFont;
        Font TitleFont { get { return UiFonts.Relative(ref titleFont, Font, Tokens.FontBody, FontStyle.Bold); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            int add=U(Tokens.IconAdd);
            if(pages.TabCount==1)
            {
                // Single tab: the folder name is the pane title (Onlook strong), bold only on the active pane.
                TextRenderer.DrawText(e.Graphics,pages.TabPages[0].Text,PaneActive&&TitleFont!=null?TitleFont:Font,new Rectangle(U(4),0,Math.Max(1,TabArea-U(8)),Height),PaneActive?Palette.Text:Palette.InactiveText,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
                Palette.DrawGlyph(e.Graphics,"add",new Rectangle(Width-U(32),(Height-add)/2,add,add),Palette.Muted);
                if(Focused)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(2,3,Math.Max(1,TabArea-3),Height-6),Palette.Text,BackColor);
                return;
            }
            int w = TabWidth, pill = Math.Min(Height - U(Tokens.Space4), U(Tokens.PaneTitleHeight));
            var smoothing = e.Graphics.SmoothingMode; e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            for (int n = 0; n < Capacity && n + first < pages.TabCount; n++)
            {
                int index = n + first; bool selected = index == pages.SelectedIndex;
                // Onlook .pane-title: the current tab is an Address pill, the others plain muted text.
                Rectangle rect = new Rectangle(n * w + U(Tokens.Space2), (Height - pill) / 2, w - U(Tokens.Space4), pill);
                if (selected)
                {
                    using (var path = Palette.Round(rect, U((int)Tokens.RadiusItem))) using (var brush = new SolidBrush(Palette.Address)) e.Graphics.FillPath(brush, path);
                    if (PaneActive) using (var underline = new Pen(Palette.ProjectAccent, Math.Max(2, U(2)))) e.Graphics.DrawLine(underline, rect.Left + U(Tokens.Space8), rect.Bottom - 1, rect.Right - U(Tokens.Space8), rect.Bottom - 1);
                }
                bool compact = w < U(Tokens.TabCompactWidth); int inset = compact ? U(Tokens.Space6 + 1) : U(Tokens.Space10);
                TextRenderer.DrawText(e.Graphics, pages.TabPages[index].Text, selected && TitleFont != null ? TitleFont : Font, new Rectangle(rect.Left + inset, rect.Top, Math.Max(1, w - inset - U(Tokens.TabCloseZone)), rect.Height), selected ? Palette.Text : Palette.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                Palette.DrawGlyph(e.Graphics, "close", new Rectangle(rect.Right - U(22), rect.Top + (rect.Height - U(Tokens.IconSmall - 2)) / 2, U(Tokens.IconSmall - 2), U(Tokens.IconSmall - 2)), Palette.Muted);
            }
            e.Graphics.SmoothingMode = smoothing;
            Palette.DrawGlyph(e.Graphics, "add", new Rectangle(Width - U(35), (Height - add) / 2, add, add), Palette.Accent);
            if (pages.TabCount > Capacity&&Reserved>U(Tokens.TabAddZone))
            {
                Palette.DrawGlyph(e.Graphics, "chevron_left", new Rectangle(Width - U(112), (Height - add) / 2, add, add), Palette.Muted);
                Palette.DrawGlyph(e.Graphics, "chevron_right", new Rectangle(Width - U(78), (Height - add) / 2, add, add), Palette.Muted);
            }
        }        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Middle) return;
            if (e.X >= Width - U(Tokens.TabAddZone)) { if (AddRequested != null) AddRequested(this, EventArgs.Empty); return; }
            if (pages.TabCount > Capacity && Reserved>U(Tokens.TabAddZone)&&e.X >= Width - U(Tokens.TabScrollZone))
            { first = Math.Max(0, Math.Min(pages.TabCount - Capacity, first + (e.X < Width - U(84) ? -1 : 1))); Invalidate(); return; }
            int n = e.X / TabWidth, index = first + n;
            if (n >= Capacity || index >= pages.TabCount) return;
            if (e.Button == MouseButtons.Middle || pages.TabCount>1&&e.X % TabWidth > TabWidth - U(Tokens.TabCloseZone))
            { ClosePage = pages.TabPages[index]; if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); }
            else pages.SelectedIndex = index;
        }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (pages.TabCount > 0 && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right))
            { pages.SelectedIndex = (pages.SelectedIndex + pages.TabCount + (e.KeyCode == Keys.Left ? -1 : 1)) % pages.TabCount; e.Handled = true; }
            if (e.KeyCode == Keys.Delete && pages.SelectedTab != null)
            { ClosePage = pages.SelectedTab; if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new StripAccessibility(this); }
        sealed class StripAccessibility : ControlAccessibleObject
        {
            readonly TabStrip owner;
            public StripAccessibility(TabStrip control) : base(control) { owner = control; }
            public override int GetChildCount() { return owner.pages.TabCount + 1; }
            public override AccessibleObject GetChild(int index) { return index < 0 || index > owner.pages.TabCount ? null : new TabAccessibility(owner, index); }
        }
        sealed class TabAccessibility : AccessibleObject
        {
            readonly TabStrip owner; readonly int index;
            public TabAccessibility(TabStrip control, int child) { owner = control; index = child; }
            bool IsAdd { get { return index == owner.pages.TabCount; } }
            public override string Name { get { return IsAdd ? "새 탭 (Ctrl+T)" : owner.pages.TabPages[index].Text + " (닫기: Ctrl+F4)"; } }
            public override AccessibleRole Role { get { return IsAdd ? AccessibleRole.PushButton : AccessibleRole.PageTab; } }
            public override AccessibleObject Parent { get { return owner.AccessibilityObject; } }
            public override AccessibleStates State { get { return AccessibleStates.Focusable | (IsAdd ? 0 : AccessibleStates.Selectable) | (!IsAdd && index == owner.pages.SelectedIndex ? AccessibleStates.Selected : 0); } }
            public override string DefaultAction { get { return IsAdd ? "추가" : "선택"; } }
            public override Rectangle Bounds
            {
                get
                {
                    if (IsAdd) return owner.RectangleToScreen(new Rectangle(owner.Width - owner.U(Tokens.TabAddZone), 0, owner.U(Tokens.TabAddZone), owner.Height));
                    if (index < owner.first || index >= owner.first + owner.Capacity) return Rectangle.Empty;
                    return owner.RectangleToScreen(new Rectangle((index - owner.first) * owner.TabWidth, 0, owner.TabWidth, owner.Height));
                }
            }
            public override void DoDefaultAction() { if (IsAdd) { if (owner.AddRequested != null) owner.AddRequested(owner, EventArgs.Empty); } else owner.pages.SelectedIndex = index; }
            public override int GetChildCount(){return IsAdd||owner.pages.TabCount==1?0:1;}
            public override AccessibleObject GetChild(int child){return !IsAdd&&owner.pages.TabCount>1&&child==0?new CloseAccess(owner,index,this):null;}
        }
        sealed class CloseAccess:AccessibleObject
        {
            readonly TabStrip owner;readonly int index;readonly AccessibleObject parent;
            public CloseAccess(TabStrip strip,int i,AccessibleObject p){owner=strip;index=i;parent=p;}
            public override string Name {get{return owner.pages.TabPages[index].Text+" 탭 닫기 (Ctrl+F4)";}}
            public override AccessibleRole Role {get{return AccessibleRole.PushButton;}}
            public override AccessibleObject Parent {get{return parent;}}
            public override string DefaultAction {get{return "닫기";}}
            public override Rectangle Bounds {get{return index<owner.first||index>=owner.first+owner.Capacity?Rectangle.Empty:owner.RectangleToScreen(new Rectangle((index-owner.first+1)*owner.TabWidth-owner.U(Tokens.TabCloseZone),0,owner.U(Tokens.TabCloseZone),owner.Height));}}
            public override void DoDefaultAction(){owner.ClosePage=owner.pages.TabPages[index];if(owner.CloseRequested!=null)owner.CloseRequested(owner,EventArgs.Empty);}
        }
    }
}
