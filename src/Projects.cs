using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ProjectExplorer
{
    public sealed class TabSnapshot
    {
        public string Path="";
        public bool HasViewState;
        public uint View=4;
        public string[] History=new string[0], Selection=new string[0];
        public int HistoryIndex=-1, ScrollX, ScrollY;
    }
    public sealed class ProjectState
    {
        public string Id=Guid.NewGuid().ToString("N"), Name="내 프로젝트";
        public int Color=unchecked((int)0xFF000000)|Tokens.ProjectDefault, Count=1, ActivePane;
        public string[] Names;
        public int[] Colors, Selected;
        public double[] Ratios;
        public TabSnapshot[][] Tabs;
        public ProjectManagement Management = new ProjectManagement();
    }
    public sealed class ProjectSettings
    {
        public int Version=3;
        public string Theme="dark", ActiveId;
        public ProjectState[] Projects, Removed;
        public bool SidebarCollapsed;
        public bool SystemAccent;
    }
    internal sealed class ProjectRuntime
    {
        internal ProjectState State;
        internal readonly List<ExplorerPane> Panes=new List<ExplorerPane>();
        internal double LastUsed;
        internal string ReclaimStatus="열기 전";
    }
    public sealed partial class ExplorerForm
    {
        readonly List<ProjectRuntime> projects=new List<ProjectRuntime>();
        readonly List<ProjectState> removedProjects=new List<ProjectState>();
        readonly Dictionary<TabPage,TabSnapshot> tabStates=new Dictionary<TabPage,TabSnapshot>();
        ProjectRuntime currentProject;
        ProjectIndex projectIndex;
        readonly Stopwatch lifetime=Stopwatch.StartNew();
        double? injectedNow;
        double Now {get{return injectedNow.HasValue?injectedNow.Value:lifetime.Elapsed.TotalSeconds;}}
        double lastSweep;
        bool changingProject,settingsReadOnly,projectStarted;
        string v2SettingsText;
        int inputEpoch;
        readonly Dictionary<ExplorerHost,int> focusRequests=new Dictionary<ExplorerHost,int>();
        internal void NoteInput(){inputEpoch++;}
        void FocusWhenReady(ExplorerHost host)
        {
            if(host==null)return;
            if(host.CanInteract){host.FocusView();return;}
            panes[activePane].Strip.Focus();
            focusRequests[host]=inputEpoch;
        }
        internal int ProjectCount {get{return projects.Count;}}
        internal string ProjectName {get{return currentProject.State.Name;}}
        internal string CurrentProjectId {get{return currentProject.State.Id;}}
        internal int LiveBrowserCount {get{return projects.Sum(p=>p.Panes.Sum(pane=>pane.Tabs.TabPages.Cast<TabPage>().Count(t=>t.Tag is ExplorerHost)));}}
        internal int LiveNativeWindows {get{int count=0;foreach(var p in projects)foreach(var pane in p.Panes)foreach(TabPage page in pane.Tabs.TabPages){var h=page.Tag as ExplorerHost;if(h==null||!h.IsHandleCreated)continue;Native.EnumChildWindows(h.Handle,delegate(IntPtr child,IntPtr data){count++;return true;},IntPtr.Zero);}return count;}}
        internal string LifecycleStatus {get{return "현재 프로젝트 보호 · 비활성 20분 해제 · "+(Visible&&WindowState!=FormWindowState.Minimized?"앱 표시":"앱 숨김/최소화")+" · "+string.Join(" / ",projects.Select(p=>p.State.Name+": "+p.ReclaimStatus));}}
        static string SafeName(string name,string fallback,int limit)
        {name=(name??"").Trim();return name.Length==0?fallback:name.Substring(0,Math.Min(limit,name.Length));}
        ProjectRuntime MakeProject(ProjectState state)
        {
            if(projects.Count>=32) throw new InvalidDataException("프로젝트는 최대 32개까지 열 수 있습니다.");
            state.Name=SafeName(state.Name,"내 프로젝트",64);if(string.IsNullOrEmpty(state.Id)||projects.Any(p=>p.State.Id==state.Id))state.Id=Guid.NewGuid().ToString("N");
            state.Count=Math.Max(1,Math.Min(4,state.Count));state.ActivePane=Math.Max(0,Math.Min(state.Count-1,state.ActivePane));
            if(state.Management==null)state.Management=new ProjectManagement();
            state.Management.Normalize();
            var project=new ProjectRuntime {State=state,LastUsed=Now};projects.Add(project);
            for(int i=0;i<4;i++)
            {
                var pane=CreatePane(i,project);project.Panes.Add(pane);
                if(state.Names!=null&&i<state.Names.Length)pane.PaneName=SafeName(state.Names[i],pane.PaneName,32);
                if(state.Colors!=null&&i<state.Colors.Length)pane.PaneColor=Color.FromArgb(255,Color.FromArgb(state.Colors[i]));
                if(state.Tabs!=null&&i<state.Tabs.Length&&state.Tabs[i]!=null)
                    foreach(var tab in state.Tabs[i].Take(128)) if(tab!=null)AddDormantTab(pane,tab);
                if(state.Selected!=null&&i<state.Selected.Length&&pane.Tabs.TabCount>0)pane.Tabs.SelectedIndex=Math.Max(0,Math.Min(pane.Tabs.TabCount-1,state.Selected[i]));
                pane.ShowWaiting(PanePath(pane));
            }
            return project;
        }
        void LoadProjects()
        {
            changingProject=true;
            try
            {
                if(File.Exists(SettingsReadPath))
                {
                    var text=File.ReadAllText(SettingsReadPath);
                    var version=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(text);
                    object raw;bool hasVersion=version!=null&&version.TryGetValue("Version",out raw);if(version!=null&&version.ContainsKey("Projects")&&!hasVersion)throw new InvalidDataException("워크스페이스 설정의 버전이 누락되었습니다.");int value=hasVersion?Convert.ToInt32(version["Version"]):1;
                    if(value==1&&version!=null&&version.ContainsKey("Projects"))throw new InvalidDataException("설정 버전과 프로젝트 형식이 일치하지 않습니다.");
                    if(value==2||value==3)
                    {
                        if(value==2)v2SettingsText=text;
                        var saved=new JavaScriptSerializer().Deserialize<ProjectSettings>(text);
                        if(saved.Projects==null||saved.Projects.Length==0||saved.Projects.Length>32)throw new InvalidDataException("프로젝트 목록을 확인하세요.");
                        foreach(var state in saved.Projects) {if(state==null)throw new InvalidDataException("빈 프로젝트 설정입니다.");MakeProject(state);}
                        if(saved.Removed!=null)removedProjects.AddRange(saved.Removed.Where(p=>p!=null).Take(16));
                        currentProject=projects.FirstOrDefault(p=>p.State.Id==saved.ActiveId)??projects[0];Palette.SetTheme(saved.Theme);Palette.UseSystemAccent=saved.SystemAccent;sidebarCollapsed=saved.SidebarCollapsed;
                    }
                    else if(value==1)
                    {
                        currentProject=MakeProject(new ProjectState());panes.AddRange(currentProject.Panes);
                        LoadLegacy(new JavaScriptSerializer().Deserialize<SavedPanels>(text));
                        legacySettingsText=text;
                        currentProject.State.Names=panes.Select(p=>p.PaneName).ToArray();currentProject.State.Colors=panes.Select(p=>p.PaneColor.ToArgb()).ToArray();currentProject.State.Ratios=ratios.ToArray();
                    }
                    else throw new InvalidDataException("이 버전에서 지원하지 않는 설정입니다.");
                }
            }
            catch(Exception ex)
            {
                foreach(var p in projects)foreach(var pane in p.Panes){foreach(TabPage tab in pane.Tabs.TabPages)tabStates.Remove(tab);pane.Dispose();}projects.Clear();panes.Clear();currentProject=null;
                // Preserve unknown/corrupt source until the person can inspect it. Never overwrite it on close.
                settingsReadOnly=true;settingsError="설정 원본을 보존했습니다. 임시 기본값으로 실행합니다. "+ex.Message;
            }
            finally
            {
                if(currentProject==null)currentProject=MakeProject(new ProjectState());
                panes.Clear();panes.AddRange(currentProject.Panes);savedCount=paneCount=currentProject.State.Count;activePane=currentProject.State.ActivePane;
                LoadRatios(currentProject.State.Ratios);changingProject=false;
            }
        }
        void LoadRatios(double[] saved)
        {for(int i=0;i<3;i++)ratios[i]=saved!=null&&i<saved.Length&&!double.IsNaN(saved[i])&&!double.IsInfinity(saved[i])?Math.Max(.15,Math.Min(.85,saved[i])):.5;}
        string PanePath(ExplorerPane p)
        {
            TabSnapshot s;var t=p.Tabs.SelectedTab;
            var host=t==null?null:t.Tag as ExplorerHost;
            return host!=null&&!string.IsNullOrEmpty(host.LocationPath)?host.LocationPath:t!=null&&tabStates.TryGetValue(t,out s)?s.Path:"";
        }
        string CurrentPath(){string path=PanePath(panes[activePane]);return string.IsNullOrWhiteSpace(path)?initialPath??Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments):path;}
        TabPage AddDormantTab(ExplorerPane pane,TabSnapshot state)
        {
            state.Path=state.Path??"";
            var page=new TabPage(DisplayName(state.Path)) {BackColor=Palette.Surface,Padding=Padding.Empty};page.Disposed+=delegate{idleReleasedTabs.Remove(page);};tabStates.Add(page,state);pane.Tabs.TabPages.Add(page);if(!pane.Opened)pane.ShowWaiting(state.Path);return page;
        }
        void CaptureProject(ProjectRuntime project)
        {
            if(project==null)return;
            var s=project.State;
            if(project==currentProject){CaptureRatios();s.Count=paneCount;s.ActivePane=activePane;s.Ratios=ratios.ToArray();}
            s.Names=project.Panes.Select(p=>p.PaneName).ToArray();s.Colors=project.Panes.Select(p=>p.PaneColor.ToArgb()).ToArray();s.Selected=project.Panes.Select(p=>p.Tabs.SelectedIndex).ToArray();
            s.Tabs=project.Panes.Select(p=>p.Tabs.TabPages.Cast<TabPage>().Select(t=>{
                TabSnapshot state;if(!tabStates.TryGetValue(t,out state))state=new TabSnapshot();
                var host=t.Tag as ExplorerHost;if(host!=null&&!host.IsBusy)state=host.Snapshot(state);tabStates[t]=state;return state;
            }).ToArray()).ToArray();
        }
        void StartProjects()
        {
            if(projectStarted)return;projectStarted=true;
            for(int i=0;i<paneCount;i++)if(currentProject.State.Tabs==null&&panes[i].Tabs.TabCount==0&&!string.IsNullOrEmpty(initialPath))AddDormantTab(panes[i],new TabSnapshot{Path=initialPath});
            SetPaneCount(savedCount,false);if(panes[activePane].Tabs.TabCount>0)EnsurePane(activePane);RefreshProjects();
        }
        internal string CreateProject(string name,string path,int color)
        {
            CaptureProject(currentProject);
            var state=new ProjectState{Name=SafeName(name,"새 프로젝트",64),Color=color,Tabs=new[]{new[]{new TabSnapshot{Path=path??CurrentPath()}},new TabSnapshot[0],new TabSnapshot[0],new TabSnapshot[0]}};
            var p=MakeProject(state);SwitchProject(p.State.Id);SavePaneSettings();return p.State.Id;
        }
        internal void RenameProject(string name,int color){currentProject.State.Name=SafeName(name,currentProject.State.Name,64);currentProject.State.Color=color;RefreshProjects();UpdateState();SavePaneSettings();}
        internal void SwitchProject(string id)
        {
            var next=projects.FirstOrDefault(p=>p.State.Id==id);if(next==null||next==currentProject)return;
            CloseProductOverlay(false);
            CaptureProject(currentProject);currentProject.LastUsed=Now;currentProject.ReclaimStatus="비활성 · 유예 중";
            changingProject=true;workspace.SuspendLayout();
            try
            {
                foreach(var p in panes) {p.Visible=false;if(p.Parent!=null)p.Parent.Controls.Remove(p);}
                foreach(var s in splits.ToArray())s.Dispose();splits.Clear();rootSplit=leftSplit=rightSplit=null;workspace.Controls.Clear();
                currentProject=next;panes.Clear();panes.AddRange(next.Panes);activePane=next.State.ActivePane;LoadRatios(next.State.Ratios);
                foreach(var pane in panes)pane.ShowWaiting(PanePath(pane));
                SetPaneCount(next.State.Count,false);notice="";lastPath="";selectionKey="";metadataVersion++;address.Visible=false;crumbs.Visible=true;
            }
            finally{workspace.ResumeLayout(true);changingProject=false;}
            EnsurePane(activePane);RefreshProjects();UpdateState();SavePaneSettings();
        }
        void RefreshProjects(){PaintPaneHeaders();if(projectIndex!=null)projectIndex.Invalidate();Text=currentProject.State.Name+" — CopyPara";}
        internal void EnsurePane(int index)
        {
            if(changingProject||index<0||index>=paneCount)return;
            var pane=panes[index];pane.ShowFiles();
            if(pane.Tabs.TabCount==0)AddDormantTab(pane,new TabSnapshot{Path=CurrentPath()});
            EnsureTab(pane,pane.Tabs.SelectedTab);currentProject.ReclaimStatus="활성 · 보호";
        }
        ExplorerHost EnsureTab(ExplorerPane owner,TabPage page)
        {
            if(page==null||changingProject)return null;
            var host=page.Tag as ExplorerHost;if(host!=null){host.ApplyTheme();host.Visible=true;host.Scrollbars.Update();return host;}
            idleReleasedTabs.Remove(page);
            TabSnapshot state;if(!tabStates.TryGetValue(page,out state)){state=new TabSnapshot{Path=CurrentPath()};tabStates[page]=state;}
            host=new ExplorerHost {Dock=DockStyle.Fill};page.Tag=host;page.Controls.Add(host);
            host.Disposed+=delegate{focusRequests.Remove(host);};
            if(state.HasViewState||state.History!=null&&state.History.Length>0||state.Selection!=null&&state.Selection.Length>0)host.RestoreSnapshot=state;
            host.StateChanged+=delegate {
                if(IsDisposed||Disposing||page.IsDisposed||page.Tag!=host)return;
                if(!string.IsNullOrEmpty(host.LocationPath))page.Text=DisplayName(host.LocationPath);
                owner.Strip.Invalidate();
                int ticket;
                if(!host.IsBusy&&host.CompleteCount>0&&focusRequests.TryGetValue(host,out ticket))
                {
                    focusRequests.Remove(host);
                    BeginInvoke((MethodInvoker)delegate{if(!background&&(!Visible||WindowState==FormWindowState.Minimized||Native.GetForegroundWindow()!=Handle))return;if(!IsDisposed&&!host.IsDisposed&&ticket==inputEpoch&&currentProject.Panes.Contains(owner)&&owner==panes[activePane]&&page==owner.Tabs.SelectedTab&&!address.Visible)host.FocusView();});
                }
                if(currentProject.Panes.Contains(owner)&&owner==panes[activePane]&&page==owner.Tabs.SelectedTab)UpdateState();
            };
            host.Navigate(state.Path);return host;
        }
        internal void AdvanceWorkspaceClock(double seconds){if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))throw new InvalidOperationException("격리 시험에서만 시간을 주입할 수 있습니다.");injectedNow=Now+seconds;}
        internal void SetInactiveAgeForProbe(double seconds){AdvanceWorkspaceClock(0);foreach(var p in projects)if(p!=currentProject)p.LastUsed=Now-seconds;}
        internal int SweepWorkspaces()
        {
            int released=0;
            foreach(var project in projects)
            {
                if(project==currentProject||Now-project.LastUsed<1200)continue;
                var hosts=project.Panes.SelectMany(p=>p.Tabs.TabPages.Cast<TabPage>()).Select(t=>t.Tag as ExplorerHost).Where(h=>h!=null).ToArray();
                if(hosts.Length==0){project.ReclaimStatus="뷰 해제 · 상태 보존";continue;}
                if(Control.MouseButtons!=MouseButtons.None||Application.OpenForms.Cast<Form>().Any(f=>f!=this&&f.Visible&&!(f is ResourceMonitorWindow))||hosts.Any(h=>h.IsBusy||h.HasEditWindow)) {project.ReclaimStatus="작업/탐색 중 · 해제 유예";continue;}
                CaptureProject(project);
                foreach(var pane in project.Panes)
                {
                    foreach(TabPage page in pane.Tabs.TabPages)
                    {
                        var host=page.Tag as ExplorerHost;if(host==null)continue;
                        idleReleasedTabs.Add(page);page.Tag=null;page.Controls.Remove(host);host.Dispose();released++;
                    }
                    pane.ShowWaiting(PanePath(pane));
                }
                project.ReclaimStatus="뷰 해제 · 상태 보존";
            }
            if(released>0)SavePaneSettings();return released;
        }
        void WorkspaceTick(){if(Now-lastSweep<15)return;lastSweep=Now;SweepWorkspaces();}
        void DisposeProjects(){changingProject=true;foreach(var p in projects)foreach(var pane in p.Panes)pane.Dispose();tabStates.Clear();focusRequests.Clear();}
        void InitializeProjectIndex(Control shell)
        {
            var top=new Panel {Dock=DockStyle.Top,Height=Tokens.ProjectBarHeight,Padding=Tokens.ProjectBarPadding,BackColor=Palette.Background};
            projectIndex=new ProjectIndex(this) {Dock=DockStyle.Fill};
            var actions=MakeButton("프로젝트 ▾",null,delegate{ShowProjectMenu();},"프로젝트 만들기, 이름과 색, 제거 및 복원");actions.Dock=DockStyle.Right;actions.Width=Tokens.ProjectMenuWidth;
            top.Controls.Add(projectIndex);top.Controls.Add(actions);
            var grid=(TableLayoutPanel)shell;var main=grid.GetControlFromPosition(1,0);grid.Controls.Remove(main);
            var body=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};body.Controls.Add(main);body.Controls.Add(top);grid.Controls.Add(body,1,0);
            InitializeProductOverlays();
        }
        void ShowProjectMenu()
        {
            var menu=new ContextMenuStrip {Renderer=new DarkMenuRenderer()};
            menu.Items.Add("새 프로젝트…",null,delegate{BeginInvoke((MethodInvoker)delegate{EditProject(true);});});
            menu.Items.Add("프로젝트 이름과 색…",null,delegate{BeginInvoke((MethodInvoker)delegate{EditProject(false);});});
            menu.Items.Add("리소스 모니터…",null,delegate{BeginInvoke((MethodInvoker)delegate{OpenResourceMonitor();});});
            menu.Items.Add(new ToolStripSeparator());
            foreach(var p in projects){string id=p.State.Id;var item=new ToolStripMenuItem(p.State.Name){Checked=p==currentProject};item.Click+=delegate{BeginInvoke((MethodInvoker)delegate{SwitchProject(id);});};menu.Items.Add(item);}
            menu.Items.Add(new ToolStripSeparator());
            var remove=menu.Items.Add("워크스페이스 제거… (파일 유지)");remove.Enabled=projects.Count>1;remove.Click+=delegate{BeginInvoke((MethodInvoker)delegate{RemoveProject();});};
            if(removedProjects.Count>0){var restore=new ToolStripMenuItem("제거한 워크스페이스 복원");foreach(var state in removedProjects.ToArray()){var saved=state;restore.DropDownItems.Add(saved.Name,null,delegate{BeginInvoke((MethodInvoker)delegate{if(projects.Count>=32)return;removedProjects.Remove(saved);var p=MakeProject(saved);SwitchProject(p.State.Id);SavePaneSettings();});});}menu.Items.Add(restore);}
            menu.Closed+=delegate{BeginInvoke((MethodInvoker)delegate{menu.Dispose();});};menu.Show(projectIndex,new Point(Math.Max(0,projectIndex.Width-120),projectIndex.Height));
        }
        void RemoveProject()
        {
            if(ShellCallLifetime.Depth>0){ShellCallLifetime.WhenIdle(delegate{if(!IsDisposed)RemoveProject();});return;}
            if(projects.Count<2)return;
            using(var dialog=new DarkToolWindow {Text="워크스페이스 제거",ClientSize=new Size(410,160),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false})
            {
                var label=new Label {Text="이 워크스페이스의 화면 구성을 목록에서 제거합니다.\r\n폴더와 파일은 삭제하지 않습니다. 메뉴에서 복원할 수 있습니다.",Dock=DockStyle.Top,Height=80,Padding=new Padding(16),ForeColor=Palette.Text};
                var remove=new ChromeButton("화면 구성 제거",null){Left=220,Top=96,Width=166,DialogResult=DialogResult.OK};var cancel=new ChromeButton("취소",null){Left=120,Top=96,Width=90,DialogResult=DialogResult.Cancel};dialog.Content.Controls.AddRange(new Control[]{label,remove,cancel});dialog.CancelButton=cancel;
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            }
            var old=currentProject;CaptureProject(old);SwitchProject(projects.First(p=>p!=old).State.Id);projects.Remove(old);removedProjects.Insert(0,old.State);if(removedProjects.Count>16)removedProjects.RemoveAt(16);
            foreach(var pane in old.Panes){foreach(TabPage tab in pane.Tabs.TabPages)tabStates.Remove(tab);pane.Dispose();}RefreshProjects();SavePaneSettings();
        }
        void EditProject(bool create)
        {
            using(var dialog=new DarkToolWindow {Text=create?"새 프로젝트":"프로젝트 이름과 색",ClientSize=new Size(410,230),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false})
            {
                var name=new TextBox {Text=create?"새 프로젝트":ProjectName,MaxLength=64,Left=18,Top=20,Width=370,AccessibleName="프로젝트 이름",BackColor=Palette.Background,ForeColor=Palette.Text};
                var path=new TextBox {Text=CurrentPath(),Left=18,Top=68,Width=370,AccessibleName="처음 열 폴더 경로",BackColor=Palette.Background,ForeColor=Palette.Text,Visible=create};
                Color selected=create?Palette.NewProjectColor:Color.FromArgb(currentProject.State.Color);
                var color=new ChromeButton("색 선택…",null){Left=18,Top=112,Width=140};var swatch=new PanelDot {Left=170,Top=112,Width=24,Height=34,BackColor=selected};
                color.Click+=delegate{using(var picker=new ColorDialog{Color=selected,FullOpen=true})if(picker.ShowDialog(dialog)==DialogResult.OK){selected=picker.Color;swatch.BackColor=selected;swatch.Invalidate();}};
                var save=new ChromeButton(create?"만들기":"저장",null){Left=290,Top=172,Width=98,DialogResult=DialogResult.OK};dialog.Content.Controls.AddRange(new Control[]{name,path,color,swatch,save});dialog.AcceptButton=save;
                if(dialog.ShowDialog(this)==DialogResult.OK){if(create){if(projects.Count>=32){notice="프로젝트는 최대 32개입니다.";return;}CreateProject(name.Text,path.Text,selected.ToArgb());}else RenameProject(name.Text,selected.ToArgb());}
            }
        }
        internal string[] ProjectIds {get{return projects.Select(p=>p.State.Id).ToArray();}}
        internal ProjectState[] ProjectStates {get{return projects.Select(p=>p.State).ToArray();}}
    }
}
