using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ProjectExplorer
{
    public sealed partial class ExplorerForm
    {
        readonly List<ExplorerPane> panes = new List<ExplorerPane>();
        readonly Panel workspace = new Panel { BackColor = Palette.Background };
        readonly List<SplitContainer> splits = new List<SplitContainer>();
        SplitContainer rootSplit,leftSplit,rightSplit;
        readonly double[] ratios = { .5, .5, .5 };
        int activePane, paneCount = 1, savedCount = 1;
        bool arranging;
        ChromeButton layoutButton;
        PaneGrid paneGrid;
        ContextMenuStrip layoutMenu;
        string settingsError = "";
        bool legacyMigration;
        string legacySettingsText;
        internal int PaneCount { get { return paneCount; } }
        internal int ActivePaneIndex { get { return activePane; } }
        internal ExplorerPane Pane(int i) { return panes[i]; }
        [DllImport("user32.dll", EntryPoint="GetFocus")] static extern IntPtr FocusWindow();
        internal static string SettingsPath
        {
            get { return Environment.GetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProjectExplorer", "workspaces.json"); }
        }
        internal static string SettingsReadPath
        {
            get
            {
                WaitForSplitWrites();
                string primary=SettingsPath;
                if(!File.Exists(primary)&&string.Equals(Path.GetFileName(primary),"workspaces.json",StringComparison.OrdinalIgnoreCase))
                {string legacy=Path.Combine(Path.GetDirectoryName(primary),"panels.json");if(File.Exists(legacy))return legacy;}
                return primary;
            }
        }
        public sealed class SavedPanels
        {
            public int Version = 1, Count = 1;
            public string[] Names;
            public int[] Colors;
            public double[] Ratios;
            public string Theme="dark";
        }
        void InitializePanes()
        {
            LoadProjects();
        }
        ExplorerPane CreatePane(int i, ProjectRuntime project)
        {
            Color[] colors = Palette.PaneColors;
            int index = i;
            var p = new ExplorerPane { PaneName = "패널 " + (i+1), PaneColor = colors[i], Position=i+1 };
            p.Header.Click += delegate { if(project==currentProject) SetActivePane(index, true); };
            p.Configure.Click += delegate { if(project==currentProject) { SetActivePane(index, false); EditPane(index); } };
            p.Assistant.Click += delegate { if(project==currentProject){SetActivePane(index,false);OpenAssistant();} };
            p.Strip.MouseDown += delegate { if(project==currentProject) SetActivePane(index, false); };
            p.Strip.Enter += delegate { if(project==currentProject) SetActivePane(index, false); };
            p.Strip.AddRequested += delegate { if(project==currentProject) { SetActivePane(index, false); NewTab(); } };
            p.Strip.CloseRequested += delegate { if(project==currentProject) { SetActivePane(index, false); CloseTab(p.Strip.ClosePage); } };
            p.OpenRequested += delegate { if(project==currentProject) SetActivePane(index,true); };
            p.Tabs.SelectedIndexChanged += delegate { if(!changingProject && project==currentProject && p.Opened) { EnsureTab(p,p.Tabs.SelectedTab); if (activePane == index) { selectionKey = ""; UpdateState(); } } };
            return p;
        }
        void LoadLegacy(SavedPanels s)
        {
            if(s==null || s.Version!=1) throw new InvalidDataException("지원하지 않는 설정 버전입니다.");
            Palette.SetTheme(s.Theme);
            savedCount = Math.Max(1, Math.Min(4, s.Count));
            for (int i = 0; i < 4; i++)
            {
                if (s.Names != null && i < s.Names.Length && !string.IsNullOrWhiteSpace(s.Names[i])) panes[i].PaneName = s.Names[i].Substring(0, Math.Min(32, s.Names[i].Length));
                if (s.Colors != null && i < s.Colors.Length) panes[i].PaneColor = Color.FromArgb(255, Color.FromArgb(s.Colors[i]));
            }
            if (s.Ratios != null) for(int i=0;i<Math.Min(3,s.Ratios.Length);i++) if(!double.IsNaN(s.Ratios[i])) ratios[i] = Math.Max(.15, Math.Min(.85, s.Ratios[i]));
            currentProject.State.Count=savedCount;
            if(savedCount==3)ratios[2]=ratios[1];
            legacyMigration=true;
        }
        // The process owns one UI STA. Only it schedules writes or reads settings.
        // Workers receive immutable strings and never touch controls or migration state.
        static Task<string> splitWriteTail;
        Task<string> pendingSplitWrite;
        long splitWriteSequence, reportedSplitWrite;

        static void WaitForSplitWrites()
        {
            if (splitWriteTail != null) splitWriteTail.GetAwaiter().GetResult();
        }

        string CaptureSettingsJson()
        {
            CaptureRatios();
            CaptureProject(currentProject);
            var state = new ProjectSettings {
                ActiveId = currentProject.State.Id, Projects = projects.Select(p => p.State).ToArray(),
                Removed = removedProjects.ToArray(), Theme = Palette.ThemeName, SidebarCollapsed = sidebarCollapsed,
                SystemAccent = Palette.UseSystemAccent
            };
            return new JavaScriptSerializer().Serialize(state);
        }

        static string WriteSettingsFile(string path, string json)
        {
            string temp = path + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp, json, new System.Text.UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
        }

        bool ShowSaveResult(string error)
        {
            if (error == null)
            {
                if (notice == settingsError) notice = "";
                settingsError = "";
                return true;
            }
            settingsError = "패널 설정을 저장하지 못했습니다. " + error;
            notice = settingsError;
            if (status != null) status.Text = notice;
            return false;
        }

        void FinishSplitWrite()
        {
            if (pendingSplitWrite == null) return;
            ShowSaveResult(pendingSplitWrite.GetAwaiter().GetResult());
            reportedSplitWrite = splitWriteSequence;
            pendingSplitWrite = null;
        }

        async void SaveSplitRatio()
        {
            if (settingsReadOnly || legacyMigration || v2SettingsText != null)
            {
                SavePaneSettings();
                return;
            }
            string path = SettingsPath;
            string json;
            try { json = CaptureSettingsJson(); }
            catch (Exception ex) { FinishSplitWrite(); ShowSaveResult(ex.Message); return; }
            long sequence = ++splitWriteSequence;
            var previous = splitWriteTail;
            var write = previous == null || previous.IsCompleted
                ? Task.Run(() => WriteSettingsFile(path, json))
                : previous.ContinueWith(done => WriteSettingsFile(path, json), TaskScheduler.Default);
            splitWriteTail = pendingSplitWrite = write;
            string error = await write;
            if (pendingSplitWrite == write) pendingSplitWrite = null;
            // An earlier failed write is visible even while its successor runs.
            // A callback that runs after a newer result must not replace it.
            if (sequence > reportedSplitWrite)
            {
                reportedSplitWrite = sequence;
                ShowSaveResult(error);
            }
        }

        internal bool SavePaneSettings()
        {
            WaitForSplitWrites();
            FinishSplitWrite();
            if (settingsReadOnly) { notice = settingsError; return false; }
            try
            {
                string json = CaptureSettingsJson();
                string path = SettingsPath;
                if (v2SettingsText != null || legacyMigration)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    if (v2SettingsText != null && !File.Exists(path + ".v2.bak"))
                        File.WriteAllText(path + ".v2.bak", v2SettingsText, new System.Text.UTF8Encoding(false));
                    if (legacyMigration && !File.Exists(path + ".v1.bak") && !string.IsNullOrEmpty(legacySettingsText))
                        File.WriteAllText(path + ".v1.bak", legacySettingsText, new System.Text.UTF8Encoding(false));
                }
                if (!ShowSaveResult(WriteSettingsFile(path, json))) return false;
                legacyMigration = false;
                v2SettingsText = null;
                return true;
            }
            catch (Exception ex) { return ShowSaveResult(ex.Message); }
        }
        internal void SetPaneIdentity(int index, string name, Color color)
        { panes[index].PaneName = string.IsNullOrWhiteSpace(name) ? "패널 " + (index+1) : name.Trim().Substring(0,Math.Min(32,name.Trim().Length)); panes[index].PaneColor = color; PaintPaneHeaders(); SavePaneSettings(); }
        void PaintPaneHeaders()
        {
            bool projectChanged=currentProject!=null&&Palette.ProjectColor.ToArgb()!=currentProject.State.Color;
            if(currentProject!=null)Palette.ProjectColor=Color.FromArgb(currentProject.State.Color);
            if(layoutButton!=null){layoutButton.Glyph="expand_more";layoutButton.IconOnly=true;layoutButton.Text="";}
            if(paneGrid!=null)paneGrid.Invalidate();
            addressBox.BackColor=addressContent.BackColor=address.BackColor=crumbs.BackColor=Palette.Address;addressBox.Invalidate();
            if(scopeBadge!=null){scopeBadge.Text="패널 "+(activePane+1);scopeBadge.Width=((TargetBadge)scopeBadge).PreferredChipWidth;scopeBadge.AccessibleName="뒤로·위로·주소 이동을 패널 "+(activePane+1)+"에 적용";scopeBadge.BackColor=Palette.Address;scopeBadge.ForeColor=Palette.Muted;tips.SetToolTip(scopeBadge,scopeBadge.AccessibleName+" · "+panes[activePane].PaneName);scopeBadge.Invalidate();}
            lastPath="";
            for (int i=0;i<4;i++)
            {
                var p=panes[i]; bool active=i==activePane;
                // A focus change must not resize the Shell client or refit its columns.
                p.Padding = new Padding(Math.Max((int)Tokens.PaneClipInset,(int)Math.Round(Tokens.PaneClipInset*DeviceDpi/96f)));
                p.ActiveFrame=active;p.BackColor=Palette.Surface;p.Invalidate();
                Color head=Palette.HeaderSurface;
                p.Header.Parent.BackColor=head;
                p.Strip.BackColor=head;p.Configure.BackColor=head;
                p.Strip.PaneActive=active;p.Strip.PaneTint=p.PaneColor;p.Strip.Invalidate();
                p.Header.Text = p.Position.ToString("D2");
                tips.SetToolTip(p.Header,p.PaneName);tips.SetToolTip(p.Configure,p.PaneName+" · 이름과 색 설정");
                p.Header.Active = active; p.Header.Invalidate();
                p.Header.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : Palette.Text;
                Color c=p.PaneColor;p.ColorMark.BackColor = Palette.PaneMark(c);
                p.Header.AccessibleName = p.PaneName + (active ? ", 활성 탐색 패널" : ", 탐색 패널");
                foreach(TabPage page in p.Tabs.TabPages){var host=page.Tag as ExplorerHost;if(host!=null){host.SetPaneActive(active);if(projectChanged&&p.Opened)host.ApplyTheme();}}
            }
        }
        internal void ActivateFromWindow(IntPtr hwnd, bool open=true)
        {
            for(int i=0;i<paneCount;i++) if(panes[i].IsHandleCreated && (hwnd==panes[i].Handle || Native.IsChild(panes[i].Handle,hwnd))) { if(open||panes[i].Opened&&panes[i].ActiveHost!=null)SetActivePane(i,false); return; }
        }
        internal void SetActivePane(int index, bool focus)
        {
            if(index<0 || index>=paneCount) return;
            if(index==activePane && panes[index].Opened && panes[index].ActiveHost!=null && !focus)return;
            if(activePane!=index) { activePane=index; lastPath=""; selectionKey=""; address.Visible=false; crumbs.Visible=true; }
            EnsurePane(index); PaintPaneHeaders(); UpdateState();
            if(focus)FocusWhenReady(ActiveHost);
        }
        internal void SetPaneCount(int count, bool populate = true)
        {
            count=Math.Max(1,Math.Min(4,count));
            CaptureRatios();
            bool focused = panes.Any(p=>p.ContainsFocus);
            arranging=true; workspace.SuspendLayout();
            try
            {
                paneCount=count; if(activePane>=count) activePane=0;
                // Keep the same native parent chain for the common 1/2/4 layouts.
                // The third pane alone moves to the right bottom for the 1 + 2 layout.
                if(rootSplit==null)
                {
                    leftSplit=Split(panes[0],panes[2],Orientation.Horizontal,1);
                    rightSplit=Split(panes[1],panes[3],Orientation.Horizontal,2);
                    rootSplit=Split(leftSplit,rightSplit,Orientation.Vertical,0);workspace.Controls.Add(rootSplit);
                }
                Control parent=count==3?(Control)rightSplit.Panel2:leftSplit.Panel2;
                if(panes[2].Parent!=parent){parent.Controls.Add(panes[2]);panes[2].Dock=DockStyle.Fill;}
                if(count!=3&&panes[3].Parent!=rightSplit.Panel2){rightSplit.Panel2.Controls.Add(panes[3]);panes[3].Dock=DockStyle.Fill;}
                if(count==3){panes[3].Visible=false;panes[2].BringToFront();}
                rootSplit.Panel2Collapsed=count==1;leftSplit.Panel2Collapsed=count!=4;rightSplit.Panel2Collapsed=count<3;
                for(int i=0;i<4;i++){panes[i].Dock=DockStyle.Fill;panes[i].Visible=i<count;}
                PaintPaneHeaders();
            }
            finally { workspace.ResumeLayout(true); arranging=false; }
            ApplyRatios();
            if(populate)
            {
                for(int i=0;i<count;i++) if(panes[i].Tabs.TabCount==0) AddDormantTab(panes[i],new TabSnapshot { Path=CurrentPath() });
                EnsurePane(activePane); PaintPaneHeaders(); SavePaneSettings();
            }
            if(focused && ActiveHost!=null && !ActiveHost.IsBusy && ActiveHost.CompleteCount>0) ActiveHost.FocusView();
            lastPath=""; selectionKey=""; UpdateState();
        }
        SplitContainer Split(Control a,Control b,Orientation orientation,int slot)
        {
            var s=new SplitContainer { Dock=DockStyle.Fill, Orientation=orientation, SplitterWidth=Math.Max(Tokens.PaneGap,(int)Math.Round(Tokens.PaneGap*DeviceDpi/96f)), BackColor=Palette.Background, Panel1MinSize=0, Panel2MinSize=0, Tag=slot, Size=new Size(600,400) };
            a.Dock=b.Dock=DockStyle.Fill; s.Panel1.Controls.Add(a); s.Panel2.Controls.Add(b); splits.Add(s);
            bool dragging=false;
            s.SplitterMoving+=delegate { dragging=true; };
            s.SplitterMoved+=delegate { if(arranging || !dragging) return; dragging=false;
                if (paneCount == 4 && s.Orientation == Orientation.Vertical) SaveSplitRatio();
                else SavePaneSettings(); };
            s.SizeChanged+=delegate { ApplyRatio(s); }; return s;
        }
        void CaptureRatios()
        {
            if(arranging) return;
            foreach(var s in splits) { int span=(s.Orientation==Orientation.Vertical?s.Width:s.Height)-s.SplitterWidth; if(span>30 && !s.IsDisposed&&!s.Panel1Collapsed&&!s.Panel2Collapsed) ratios[(int)s.Tag]=Math.Max(.15,Math.Min(.85,(double)s.SplitterDistance/span)); }
        }
        void ApplyRatio(SplitContainer s)
        {
            if(s.IsDisposed) return; int span=(s.Orientation==Orientation.Vertical?s.Width:s.Height)-s.SplitterWidth;
            if(span<2) return;
            bool before=arranging; arranging=true;
            try { int min=Math.Min(s.Orientation==Orientation.Vertical?Tokens.PaneMinWidth:Tokens.PaneMinHeight,span/2); s.SplitterDistance=Math.Max(min,Math.Min(span-min,(int)(span*ratios[(int)s.Tag]))); }
            catch(InvalidOperationException) { } finally { arranging=before; }
        }
        void ApplyRatios() { foreach(var s in splits.AsEnumerable().Reverse()) ApplyRatio(s); }
        void ShowLayoutMenu()
        {
            if(layoutMenu==null)
            {
                layoutMenu=new ContextMenuStrip {Renderer=new DarkMenuRenderer()};
                string[] names={"1개 · 단일", "2개 · 좌우", "3개 · 1 + 2", "4개 · 2 × 2"};
                for(int i=1;i<=4;i++)
                {
                    int count=i; var item=layoutMenu.Items.Add(names[i-1]);
                    // Finish ToolStrip's mouse-up/close/reparent sequence before rebuilding panes.
                    item.Click+=delegate { if(!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { if(!IsDisposed) SetPaneCount(count); }); };
                }
                // Closed runs inside ToolStripDropDown.SetVisibleCore: disposing there
                // makes its subsequent ReparentToDropDownOwnerWindow access a disposed Handle.
                Disposed+=delegate { layoutMenu.Dispose(); layoutMenu=null; };
            }
            for(int i=0;i<4;i++) ((ToolStripMenuItem)layoutMenu.Items[i]).Checked=i+1==paneCount;
            layoutMenu.Show(layoutButton,new Point(0,layoutButton.Height));
        }
        void EditPane(int index)
        {
            using(var dialog=new DarkToolWindow { Text="패널 이름과 색", StartPosition=FormStartPosition.CenterParent, ClientSize=new Size(340,189), MinimizeBox=false, MaximizeBox=false, ShowInTaskbar=false, Font=Font })
            {
                var name=new TextBox { Text=panes[index].PaneName, MaxLength=32, Left=18,Top=18,Width=300,AccessibleName="패널 이름",BackColor=Palette.Background,ForeColor=Palette.Text,BorderStyle=BorderStyle.None };
                Color selected=panes[index].PaneColor;
                var color=new ChromeButton("색 선택…",null) {Left=18,Top=57,Width=145,ForeColor=Palette.Text};
                var swatch=new PanelDot {Left=171,Top=57,Width=24,Height=34,BackColor=selected,AccessibleName="선택한 패널 색"};
                color.Click+=delegate { using(var picker=new ColorDialog { Color=selected, FullOpen=true }) if(picker.ShowDialog(dialog)==DialogResult.OK) { selected=picker.Color; swatch.BackColor=selected; swatch.Invalidate(); } };
                var save=new ChromeButton("저장",null) {Left=229,Top=110,Width=90,DialogResult=DialogResult.OK};
                dialog.Content.Controls.AddRange(new Control[]{name,color,swatch,save}); dialog.AcceptButton=save;
                if(dialog.ShowDialog(this)==DialogResult.OK) SetPaneIdentity(index,name.Text,selected);
            }
        }
    }
    internal sealed class ExplorerPane : Panel
    {
        internal readonly Font BoldFont=UiFonts.Create(Tokens.FontBody,FontStyle.Bold);
        internal readonly TabControl Tabs=new ViewPages { Dock=DockStyle.Fill, BackColor=Palette.Surface };
        internal readonly TabStrip Strip;
        internal readonly PaneChip Header=new PaneChip { Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleLeft, Cursor=Cursors.Hand };
        internal readonly Panel ColorMark=new PaneColorLine { Dock=DockStyle.Left, Width=14 };
        internal readonly Button Configure=new ChromeButton("…","more_horiz") { IconOnly=true, Dock=DockStyle.Right, Width=Tokens.PaneConfigureWidth, AccessibleName="패널 이름과 색 설정" };
        internal readonly Button Assistant=new ChromeButton("✨",null) { Dock=DockStyle.Right, Width=Tokens.PaneAssistantWidth, AccessibleName="이 패널의 AI 도우미, Ctrl+K" };
        internal bool Opened;
        internal bool ActiveFrame;
        internal int Position {get;set;}
        internal readonly Panel Waiting = new Panel { Dock=DockStyle.Fill };
        readonly Button waitingText = new WaitingButton { Dock=DockStyle.Fill,AccessibleName="대기 패널 열기",Padding=new Padding(20),Cursor=Cursors.Hand };
        readonly Panel head=new PaneHead { Dock=DockStyle.Top, Height=Tokens.PaneHeaderHeight, BackColor=Palette.Background,Padding=Tokens.PaneHeaderPadding };
        internal event EventHandler OpenRequested;
        internal string PaneName;
        internal Color PaneColor { get; set; }
        internal ExplorerHost ActiveHost {get {return Tabs.SelectedTab==null?null:Tabs.SelectedTab.Tag as ExplorerHost;}}
        internal ExplorerPane()
        {
            Strip=new TabStrip(Tabs) { Dock=DockStyle.Fill, Height=Tokens.PaneHeaderHeight };
            var header=head;
            Configure.AccessibleName="패널 이름과 색 설정";
            Header.Dock=DockStyle.Left;Header.Width=Tokens.PaneChipColumn;ColorMark.Visible=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            header.Controls.Add(Strip); header.Controls.Add(Header); header.Controls.Add(Configure);header.Controls.Add(Assistant);
            Waiting.Controls.Add(waitingText);waitingText.Click+=delegate { if(OpenRequested!=null) OpenRequested(this,EventArgs.Empty); };
            Controls.Add(Tabs); Controls.Add(Waiting); Controls.Add(header);
            SizeChanged+=delegate { Header.Width=(int)Math.Round(Tokens.PaneChipColumn*DeviceDpi/96f); };
            Layout+=delegate {RoundedSurface.ClipChildren(this,Tokens.RadiusPane*DeviceDpi/96f,Tokens.PaneClipInset*DeviceDpi/96f);};
        }
        internal void ShowWaiting(string path)
        { Opened=false;foreach(TabPage page in Tabs.TabPages){var host=page.Tag as ExplorerHost;if(host!=null)host.Visible=false;}waitingText.Text="패널 열기\r\n\r\n"+path;waitingText.AccessibleDescription=path;waitingText.ForeColor=Palette.Text;Waiting.BackColor=Palette.Surface;Waiting.Visible=true;Waiting.BringToFront(); }
        internal void ShowFiles(){Opened=true;Waiting.Visible=false;Tabs.Visible=true;if(ActiveHost!=null)ActiveHost.Visible=true;}
        protected override void OnPaint(PaintEventArgs e){float s=DeviceDpi/96f;e.Graphics.Clear(Palette.Background);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;float o=Tokens.ShadowOffset*s;using(var shadow=Palette.Round(new RectangleF(s,s+o,Width-2*s,Height-2*s),Tokens.RadiusPane*s))using(var b=new SolidBrush(Palette.Shadow))e.Graphics.FillPath(b,shadow);using(var card=Palette.Round(new RectangleF(s,s,Width-2*s,Height-2*s-o),Tokens.RadiusPane*s)){using(var b=new SolidBrush(Palette.Surface))e.Graphics.FillPath(b,card);using(var pen=new Pen(ActiveFrame?Palette.ProjectAccent:Palette.PanelEdge,(ActiveFrame?Tokens.ActiveRing:Tokens.Hairline)*s))e.Graphics.DrawPath(pen,card);}}
        protected override void Dispose(bool disposing) { base.Dispose(disposing); if(disposing) BoldFont.Dispose(); }
    }
    // Pane header strip: panel colour with a hairline under it (Onlook .pane-header border-bottom).
    // PaneHeaderPadding keeps one px at the bottom so the docked children never cover the line.
    internal sealed class PaneHead:Panel
    {
        internal PaneHead(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);}
        protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(BackColor);using(var pen=new Pen(Palette.Line))e.Graphics.DrawLine(pen,0,Height-1,Width,Height-1);}
    }
    // Pane number chip "01" (Onlook .pane-label): accent 13% on the panel for the active pane,
    // a quiet Address chip for the others so only one pane carries the accent.
    internal sealed class PaneChip:Label
    {
        internal bool Active;Font chipFont;
        protected override void Dispose(bool disposing){if(disposing&&chipFont!=null)chipFont.Dispose();base.Dispose(disposing);}
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent!=null?Parent.BackColor:Palette.Surface);Font font=UiFonts.Relative(ref chipFont,Font,Tokens.FontChip,FontStyle.Bold);
            var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
            Size text=TextRenderer.MeasureText(e.Graphics,Text,font,Size.Empty,flags);float s=DeviceDpi/96f;
            var pad=Tokens.PaneChipPadding;int w=text.Width+(int)Math.Round(pad.Horizontal*s),h=text.Height+(int)Math.Round(pad.Vertical*s);
            var chip=new Rectangle(0,(Height-h)/2,Math.Min(Width-1,w),h);
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var path=Palette.Round(chip,Tokens.RadiusBadge*s))using(var b=new SolidBrush(Active?Palette.ChipFill:Palette.Address))e.Graphics.FillPath(b,path);
            TextRenderer.DrawText(e.Graphics,Text,font,chip,Active?Palette.ChipInk:Palette.Muted,flags|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
    }
    internal sealed class PanelDot:Panel
    {
        protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(Parent.BackColor);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;using(var b=new SolidBrush(BackColor))e.Graphics.FillEllipse(b,(Width-6)/2,(Height-6)/2,6,6);}
    }
    internal sealed class PaneColorLine:Panel
    {
        protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(Parent.BackColor);using(var b=new SolidBrush(BackColor))e.Graphics.FillRectangle(b,4,9,3,Math.Max(1,Height-18));}
    }
    internal sealed class WaitingButton:Button
    {
        bool hover;
        readonly ToolTip pathTip=new ToolTip();
        internal WaitingButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);}
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnTextChanged(EventArgs e){base.OnTextChanged(e);pathTip.SetToolTip(this,Text+"\r\nEnter / Space · 다음 패널 F6");}
        protected override void OnPaint(PaintEventArgs e){Color bg=Palette.Surface;e.Graphics.Clear(bg);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;string[] lines=Text.Split(new[]{"\r\n\r\n"},StringSplitOptions.None);int y=Math.Max(10,Height/2-36);int bw=Tokens.WaitingButtonWidth,bh=Tokens.ControlHeight,kw=Tokens.WaitingKeyWidth,kh=Tokens.WaitingKeyHeight;var action=new Rectangle(Math.Max(Tokens.Space8,(Width-bw)/2),y,Math.Min(bw,Width-2*Tokens.Space8),bh);using(var path=Palette.Round(action,Tokens.RadiusControl))using(var b=new SolidBrush(hover?Palette.ProjectTint:Palette.Address))e.Graphics.FillPath(b,path);TextRenderer.DrawText(e.Graphics,"패널 열기",Font,new Rectangle(action.Left+Tokens.Space10,y,Math.Max(1,action.Width-kw-Tokens.Space8-Tokens.Space10-5),bh),Palette.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);var key=new Rectangle(action.Right-kw-Tokens.Space8,y+(bh-kh)/2,kw,kh);using(var path=Palette.Round(key,Tokens.RadiusBadge))using(var pen=new Pen(Palette.Line))e.Graphics.DrawPath(pen,path);TextRenderer.DrawText(e.Graphics,"Enter",Font,key,Palette.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);if(lines.Length>1)TextRenderer.DrawText(e.Graphics,lines[1],Font,new Rectangle(18,y+44,Math.Max(1,Width-36),28),Palette.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.PathEllipsis);if(Focused)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(action,3,3),Palette.Text,bg);}
        protected override void Dispose(bool disposing){if(disposing)pathTip.Dispose();base.Dispose(disposing);}
    }
}
