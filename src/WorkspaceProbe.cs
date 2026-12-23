using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static partial class Probe
    {
        [DllImport("user32.dll")]static extern uint GetGuiResources(IntPtr p,uint flags);
        [DllImport("user32.dll",EntryPoint="GetFocus")]static extern IntPtr ProbeFocusWindow();
        static async Task ReadyPane(int i)
        {
            form.SetActivePane(i,false);
            if(!await Until(()=>form.ActiveHost!=null&&!form.ActiveHost.IsBusy&&form.ActiveHost.CompleteCount>0,12000))throw new TimeoutException("Panel "+i+" "+(form.ActiveHost==null?"null":form.ActiveHost.LoadStatus));
            await Until(()=>form.ActiveHost.ListWindow!=IntPtr.Zero&&form.ActiveHost.ItemCount(false)>0,4000);
        }
        // Restore/switch policy: visible local panes open in the background within 2 s of the
        // active pane, then the probe waits for them to settle so busy-guarded actions work.
        internal static async Task<bool> VisibleOpened(ExplorerForm f,int ms)
        {
            var watch=Stopwatch.StartNew();bool opened=await Until(()=>!f.VisibleOpenPending&&Enumerable.Range(0,f.PaneCount).All(i=>f.Pane(i).ActiveHost!=null),ms);
            result.Performance.Add(new Dictionary<string,object>{{"kind","restore_visible_open"},{"limitMs",ms},{"openedMs",watch.Elapsed.TotalMilliseconds},{"opened",opened},{"panes",f.PaneCount},{"note","From the caller's active-pane-ready point to every visible pane having a host."}});
            await Until(()=>Enumerable.Range(0,f.PaneCount).All(i=>f.Pane(i).ActiveHost==null||!f.Pane(i).ActiveHost.IsBusy),8000);
            return opened;
        }
        static async Task OpenPanes(int count)
        {for(int i=0;i<count;i++)await ReadyPane(i);}
        static async Task<bool> WaitingKey(Control keyboard,Keys key,int pane)
        {
            if(!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))throw new InvalidOperationException("Private input queue required");
            byte[] saved=new byte[256];GetKeyboardState(saved);var bare=(byte[])saved.Clone();foreach(int vk in new[]{16,17,18,160,161,162,163,164,165})bare[vk]=0;SetKeyboardState(bare);
            try{keyboard.Focus();if(!await Until(()=>keyboard.Focused,1000))return false;PostMessage(keyboard.Handle,0x100,new IntPtr((int)key),new IntPtr(1));PostMessage(keyboard.Handle,0x101,new IntPtr((int)key),new IntPtr(0xC0000001));return await Until(()=>form.Pane(pane).ActiveHost!=null,3000);}
            finally{SetKeyboardState(saved);}
        }
        static void ActiveTargetCheck(string stage)
        {
            int active=form.ActivePaneIndex;var marked=Enumerable.Range(0,form.PaneCount).Where(i=>form.Pane(i).ActiveFrame).ToArray();
            string tool=Descendants(form).OfType<Label>().First(b=>b.AccessibleName!=null&&b.AccessibleName.StartsWith("뒤로·위로·주소 이동을 패널 ")).Text;
            Check("workspace_active_target_"+stage,marked.Length==1&&marked[0]==active&&tool=="패널 "+(active+1),new{index=active,marked=marked,tool=tool,header=form.Pane(active).Header.Text});
        }
        static ContextMenuStrip VisibleMenu()
        {ContextMenuStrip menu=null;EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){var c=Control.FromHandle(h) as ContextMenuStrip;if(c!=null&&c.Visible)menu=c;return true;},IntPtr.Zero);return menu;}
        static async Task<ContextMenuStrip> ProjectMenu()
        {
            var button=Descendants(form).OfType<Button>().First(b=>b.AccessibleName=="프로젝트 만들기, 이름과 색, 제거 및 복원");await Mouse(button,new Point(28,15));var menu=VisibleMenu();if(menu==null)throw new Exception("Project menu did not open via mouse");return menu;
        }
        static async Task MenuClick(ContextMenuStrip menu,ToolStripItem item){Rectangle r=item.Bounds;await Mouse(menu,new Point(r.Left+40,r.Top+r.Height/2));}
        static async Task ProjectDialogSave(string title,string name,string folder)
        {
            if(!await Until(()=>Application.OpenForms.Cast<Form>().Any(f=>f!=form&&f.Text==title),3000))throw new Exception("Project dialog "+title);
            var dialog=Application.OpenForms.Cast<Form>().First(f=>f!=form&&f.Text==title);Descendants(dialog).OfType<TextBox>().First(t=>t.AccessibleName=="프로젝트 이름").Text=name;
            if(folder!=null)Descendants(dialog).OfType<TextBox>().First(t=>t.AccessibleName=="처음 열 폴더 경로").Text=folder;
            await Mouse(Descendants(dialog).OfType<Button>().First(b=>b.Text=="저장"||b.Text=="만들기"),new Point(25,15));
        }
        static async Task RemoveViaMenu()
        {
            var menu=await ProjectMenu();await MenuClick(menu,menu.Items.Cast<ToolStripItem>().First(i=>i.Text.StartsWith("워크스페이스 제거")));
            if(!await Until(()=>Application.OpenForms.Cast<Form>().Any(f=>f.Text=="워크스페이스 제거"),2500))throw new Exception("Remove dialog");
            var dialog=Application.OpenForms.Cast<Form>().First(f=>f.Text=="워크스페이스 제거");await Mouse(Descendants(dialog).OfType<Button>().First(b=>b.Text=="화면 구성 제거"),new Point(35,15));
        }
        static async Task ProjectCrud(string folder)
        {
            int count=form.ProjectCount;var menu=await ProjectMenu();await MenuClick(menu,menu.Items[0]);await ProjectDialogSave("새 프로젝트","실제 메뉴 새 프로젝트",folder);await ReadyPane(0);string id=form.CurrentProjectId;
            Check("workspace_create_real_menu",form.ProjectCount==count+1&&form.ProjectName=="실제 메뉴 새 프로젝트",form.ProjectName);
            menu=await ProjectMenu();await MenuClick(menu,menu.Items[1]);await ProjectDialogSave("프로젝트 이름과 색","실제 메뉴 이름 수정",null);Check("workspace_rename_real_menu",form.ProjectName=="실제 메뉴 이름 수정",form.ProjectName);
            await RemoveViaMenu();Check("workspace_remove_keeps_files",form.ProjectCount==count&&Directory.GetFiles(folder).Length==240,form.ProjectCount);
            menu=await ProjectMenu();var restore=menu.Items.OfType<ToolStripMenuItem>().First(i=>i.Text=="제거한 워크스페이스 복원");await MenuClick(menu,restore);await Until(()=>restore.DropDown.Visible,1500);
            if(!restore.DropDown.Visible)throw new Exception("Restore submenu did not open");var item=restore.DropDownItems[0];Rectangle r=item.Bounds;await Mouse(restore.DropDown,new Point(r.Left+40,r.Top+r.Height/2));await Task.Delay(180);Check("workspace_restore_real_submenu",form.ProjectCount==count+1&&form.CurrentProjectId==id,form.ProjectName);await RemoveViaMenu();
        }
        static async Task WorkspaceResource(string stage)
        {
            using(var p=Process.GetCurrentProcess())
            {
                var cpu=p.TotalProcessorTime;var watch=Stopwatch.StartNew();await Task.Delay(1200);p.Refresh();double core=(p.TotalProcessorTime-cpu).TotalMilliseconds/watch.Elapsed.TotalMilliseconds*100;
                result.Performance.Add(new Dictionary<string,object>{{"kind","workspace_resource"},{"stage",stage},{"privateMiB",p.PrivateMemorySize64/1048576.0},{"workingSetMiB",p.WorkingSet64/1048576.0},{"cpuOneCorePct",core},{"cpuMachinePct",core/Environment.ProcessorCount},{"logicalProcessors",Environment.ProcessorCount},{"sampleMs",watch.Elapsed.TotalMilliseconds},{"handles",p.HandleCount},{"gdi",GetGuiResources(p.Handle,0)},{"user",GetGuiResources(p.Handle,1)},{"liveHosts",form.LiveBrowserCount},{"liveCom",ExplorerHost.LiveComBrowsers},{"nativeHwnd",form.LiveNativeWindows},{"lifecycle",form.LifecycleStatus}});
            }
        }
        static async Task SwitchSample(string id,string kind)
        {
            var watch=Stopwatch.StartNew();form.SwitchProject(id);double selected=watch.Elapsed.TotalMilliseconds;
            long paints=form.ActiveHost==null?0:form.ActiveHost.FilePaintCount;
            form.Refresh();await Task.Delay(1);double response=watch.Elapsed.TotalMilliseconds;
            if(!await Until(()=>form.ActiveHost!=null&&!form.ActiveHost.IsBusy&&form.ActiveHost.CompleteCount>0&&form.ActiveHost.ItemCount(false)>0,15000))throw new TimeoutException("Project switch");
            var h=form.ActiveHost;double items=watch.Elapsed.TotalMilliseconds;
            await Until(()=>h.FilePaintCount>paints,2500);
            result.Performance.Add(new Dictionary<string,object>{{"kind",kind},{"selectMs",selected},{"firstUiMs",response},{"firstItemsMs",items},{"firstFilePaintObservedMs",watch.Elapsed.TotalMilliseconds},{"filePaintObserved",h.FilePaintCount>paints},{"parseMs",h.LastParseMs},{"initializeMs",h.LastInitializeMs},{"browseSyncMs",h.LastBrowseMs},{"shellCompleteMs",h.LastCompleteMs},{"nativeFirstPaintMs",h.FirstFilePaintMs},{"liveCom",ExplorerHost.LiveComBrowsers},{"note","First items is IFolderView count and HWND; first paint is NM_CUSTOMDRAW polling upper bound, not compositor time. OS cache stays warm."}});
        }
        static async Task WorkspaceSmoke(string[] args)
        {
            form.Location=new Point(30,30);form.Size=new Size(1280,860);string folder=Path.Combine(root,"워크스페이스_동일로컬_240항목");Directory.CreateDirectory(folder);
            for(int i=0;i<240;i++)File.WriteAllText(Path.Combine(folder,i.ToString("D3")+"_한글_설계자료_긴_파일명_워크스페이스_검증.txt"),"Disposable workspace resource fixture.");
            await WorkspaceResource("initial_0_views");
            form.RenameProject("한강유역 정비사업 검토 자료 — 프로젝트 A",Color.SeaGreen.ToArgb());string a=form.CurrentProjectId;
            await Add(folder);form.SetPaneCount(4);await ReadyPane(0);
            Check("workspace_new_split_lazy",form.LiveBrowserCount==1&&Enumerable.Range(1,3).All(i=>form.Pane(i).ActiveHost==null),form.LiveBrowserCount);
            var hostBeforeLoading=form.ActiveHost;FolderParser.TestDelayMs=200;var loading=form.AddTab(folder);var retry=Descendants(loading).OfType<Button>().First();var message=Message.Create(retry.Handle,0x100,new IntPtr((int)Keys.Space),new IntPtr(1));Check("workspace_loading_managed_key_safe",!new ShellMessageFilter(form).PreFilterMessage(ref message),"Managed key during parse does not call an absent IShellView");form.CloseTab(form.Tabs.SelectedTab);FolderParser.TestDelayMs=0;await Task.Delay(260);Check("workspace_close_during_parse_safe",form.ActiveHost==hostBeforeLoading&&form.LiveBrowserCount==1&&ExplorerHost.LiveComBrowsers==1,form.LiveBrowserCount);
            foreach(string theme in new[]{"light","dark"}){form.SetAppTheme(theme);await Task.Delay(200);CaptureWindow("워크스페이스_"+theme+"_4분할대기_활성인덱스");}
            var open=Descendants(form.Pane(1).Waiting).OfType<Button>().First();await Mouse(open,new Point(open.Width/2,open.Height/2));await ReadyPane(1);Check("workspace_placeholder_real_mouse",form.LiveBrowserCount==2&&form.ActivePaneIndex==1,form.LiveBrowserCount);
            Check("workspace_async_placeholder_focus",await Until(()=>ProbeFocusWindow()==form.ActiveHost.ListWindow,2000),ProbeFocusWindow().ToInt64());
            var keyboard=Descendants(form.Pane(2).Waiting).OfType<Button>().First();Check("workspace_placeholder_space",await WaitingKey(keyboard,Keys.Space,2),form.LiveBrowserCount);await ReadyPane(2);await Until(()=>ProbeFocusWindow()==form.ActiveHost.ListWindow,2000);
            keyboard=Descendants(form.Pane(3).Waiting).OfType<Button>().First();Check("workspace_placeholder_enter",await WaitingKey(keyboard,Keys.Enter,3),form.LiveBrowserCount);
            await OpenPanes(4);form.SetActivePane(2,false);form.SetPaneIdentity(2,"한글이 긴 설계도면 비교 패널",Color.SteelBlue);form.ActiveHost.SelectIndex(17,false);form.ActiveHost.Scrollbars.Move(true,35);string selected=form.ActiveHost.SelectedPaths().First();
            await Go(form.ActiveHost,Path.Combine(root,"A"));await Go(form.ActiveHost,folder);await Until(()=>form.ActiveHost.ItemCount(false)==240,3000);await Task.Delay(180);form.ActiveHost.SelectIndex(17,false);await Task.Delay(180);Check("workspace_selection_fixture_settled",form.ActiveHost.SelectedPaths().Contains(selected,StringComparer.OrdinalIgnoreCase),form.ActiveHost.SelectedPaths());form.SavePaneSettings();
            string b=form.CreateProject("한강유역 정비사업 검토 자료 — 프로젝트 B",folder,Color.SteelBlue.ToArgb());await ReadyPane(0);form.SetPaneCount(4);await OpenPanes(4);
            string c=form.CreateProject("한글 프로젝트 이름이 매우 긴 별도 비교 작업 C",folder,Color.MediumPurple.ToArgb());await ReadyPane(0);form.SetPaneCount(4);await OpenPanes(4);form.SetActivePane(0,false);
            Check("workspace_three_projects_twelve_native",form.LiveBrowserCount==12&&ExplorerHost.LiveComBrowsers==12,new{hosts=form.LiveBrowserCount,com=ExplorerHost.LiveComBrowsers});await WorkspaceResource("3_projects_4_panels_all_open");
            foreach(string theme in new[]{"light","dark"})
            {
                form.SetAppTheme(theme);for(int i=0;i<4;i++){await ReadyPane(i);var h=form.ActiveHost;Native.SendMessage(h.ListWindow,0x101E,IntPtr.Zero,new IntPtr(720));h.Scrollbars.Move(true,0);h.Scrollbars.Move(false,0);h.Scrollbars.Update();await Task.Delay(100);bool bars=h.Scrollbars.Horizontal.Visible&&h.Scrollbars.Vertical.Visible;if(bars){int before=h.Scrollbars.Read(true).pos;await DragBar(h.Scrollbars.Vertical,.5);await Until(()=>h.Scrollbars.Read(true).pos>before,1500);int after=h.Scrollbars.Read(true).pos;await DragBar(h.Scrollbars.Horizontal,.5);Check("workspace_scroll_drag_"+theme+"_"+i,after!=before&&h.Scrollbars.Read(false).pos>0,new{before=before,after=after,x=h.Scrollbars.Read(false).pos});}else Check("workspace_both_bars_"+theme+"_"+i,false,new{h=h.Scrollbars.Horizontal.Visible,v=h.Scrollbars.Vertical.Visible});}
                form.SetActivePane(0,false);await Task.Delay(200);CaptureWindow("워크스페이스_"+theme+"_4분할활성_양방향스크롤");
            }
            await Mouse(form.Pane(3).Header,new Point(30,15));await Task.Delay(250);ActiveTargetCheck("mouse_panel4");
            foreach(string theme in new[]{"light","dark"}){form.SetAppTheme(theme);await Task.Delay(400);ActiveTargetCheck("panel4_theme_"+theme);CaptureWindow("워크스페이스_"+theme+"_패널4_대상일치");}
            string p0=form.Pane(0).ActiveHost.LocationPath;form.NavigateAddress(Path.Combine(root,"A"));await Until(()=>SamePath(form.ActiveHost.LocationPath,Path.Combine(root,"A")),4000);Check("workspace_real_target_panel4",SamePath(form.Pane(3).ActiveHost.LocationPath,Path.Combine(root,"A"))&&SamePath(form.Pane(0).ActiveHost.LocationPath,p0),form.ActivePaneIndex);await Go(form.ActiveHost,folder);
            form.HandleShortcut(Keys.F6);ActiveTargetCheck("f6_panel1");
            foreach(string theme in new[]{"light","dark"}){form.SetAppTheme(theme);form.SwitchProject(a);int expected=theme=="light"?0xFFFFFF:DarkListColor;Check("workspace_cross_project_theme_immediate_"+theme,Native.SendMessage(form.ActiveHost.ListWindow,0x1000,IntPtr.Zero,IntPtr.Zero).ToInt32()==expected,Native.SendMessage(form.ActiveHost.ListWindow,0x1000,IntPtr.Zero,IntPtr.Zero).ToInt32());form.SwitchProject(c);}
            form.Size=new Size(790,620);await Task.Delay(200);CaptureWindow("워크스페이스_좁은폭_긴한글_4분할");form.Size=new Size(1280,860);
            for(int i=0;i<10;i++){await SwitchSample(i%2==0?a:b,"workspace_warm_switch");}
            form.SwitchProject(c);await ReadyPane(0);int oldLive=form.LiveBrowserCount;
            form.SetInactiveAgeForProbe(1199);Check("workspace_19_59_keeps_views",form.SweepWorkspaces()==0&&form.LiveBrowserCount==oldLive,form.LifecycleStatus);
            form.AdvanceWorkspaceClock(1);int freed=form.SweepWorkspaces();Check("workspace_20_00_releases_inactive",freed==8&&form.LiveBrowserCount==4&&ExplorerHost.LiveComBrowsers==4,new{freed=freed,live=form.LiveBrowserCount,com=ExplorerHost.LiveComBrowsers});await WorkspaceResource("expired_inactive_2_projects_active_4_views");
            Check("workspace_selection_saved_before_restore",form.ProjectStates.First(p=>p.Id==a).Tabs[2][0].Selection.Contains(selected,StringComparer.OrdinalIgnoreCase),form.ProjectStates.First(p=>p.Id==a).Tabs[2][0].Selection);
            await SwitchSample(a,"workspace_reactivate_one");bool reentryActive=form.ActivePaneIndex==2&&form.Pane(2).ActiveHost!=null;Check("workspace_reentry_active_then_visible",reentryActive&&await VisibleOpened(form,5000),new{active=form.ActivePaneIndex,live=form.LiveBrowserCount});await Task.Delay(350);
            Check("workspace_selection_restore_safe",form.ActiveHost.SelectedPaths().Contains(selected,StringComparer.OrdinalIgnoreCase),new{expected=selected,actual=form.ActiveHost.SelectedPaths()});
            Check("workspace_history_restore_back",await Travel(form.ActiveHost,0x4000,Path.Combine(root,"A")),form.ActiveHost.LocationPath);await Go(form.ActiveHost,folder);
            form.AdvanceWorkspaceClock(1200);form.SweepWorkspaces();Check("workspace_only_current_visible_after_expiry",form.LiveBrowserCount==4&&ExplorerHost.LiveComBrowsers==4,form.LiveBrowserCount);await WorkspaceResource("expired_only_current_4_native_views");
            for(int i=0;i<4;i++){var watch=Stopwatch.StartNew();await ReadyPane(i);result.Performance.Add(new Dictionary<string,object>{{"kind","workspace_panel_click"},{"panel",i},{"firstItemsMs",watch.Elapsed.TotalMilliseconds},{"liveCom",ExplorerHost.LiveComBrowsers}});}await WorkspaceResource("reactivated_all_4_native_views");
            // True A -> B -> A without pumping messages between requests: stale parse cannot retarget A.
            FolderParser.TestDelayMs=250;form.SwitchProject(b);form.SwitchProject(a);await Task.Delay(500);FolderParser.TestDelayMs=0;Check("workspace_rapid_A_B_A",form.CurrentProjectId==a&&SamePath(form.ActiveHost.LocationPath,folder),form.CurrentProjectId);
            var host=form.ActiveHost;FolderParser.TestDelayMs=200;host.Navigate(Path.Combine(root,"A"));host.Navigate(folder);await Task.Delay(600);FolderParser.TestDelayMs=0;Check("workspace_stale_parse_rejected",SamePath(host.LocationPath,folder),host.LocationPath);
            form.NavigateAddress(Path.Combine(root,"does-not-exist"));await Until(()=>!host.IsBusy,4000);Check("workspace_inaccessible_retry_ui",host.FailedCount>0&&host.LoadStatus.Contains("다시 시도"),host.LoadStatus);form.SwitchProject(c);await ReadyPane(0);Check("workspace_error_does_not_block_switch",form.CurrentProjectId==c,form.ProjectName);
            form.SwitchProject(a);host.Navigate(folder);await Until(()=>!host.IsBusy&&SamePath(host.LocationPath,folder),5000);
            for(int i=0;i<6;i++){form.SwitchProject(c);await ReadyPane(0);form.AdvanceWorkspaceClock(1200);form.SweepWorkspaces();await SwitchSample(a,"workspace_recreate_warm_os_cache");await ReadyPane(0);}
            await ProjectCrud(folder);await ProjectDuplicate(a);form.SwitchProject(a);await ReadyPane(2);await VisibleOpened(form,4000);
            await Add(folder);form.Size=new Size(790,620);await Task.Delay(200);var narrow=form.Pane(2);var strip=narrow.Strip;int reserved=(int)typeof(TabStrip).GetProperty("Reserved",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(strip,null);int tabWidth=(int)typeof(TabStrip).GetProperty("TabWidth",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(strip,null);Check("workspace_narrow_hit_regions_disjoint",tabWidth<=strip.Width-reserved&&reserved==38,new{width=strip.Width,tabWidth=tabWidth,reserved=reserved});int tabsBefore=narrow.Tabs.TabCount;await Mouse(strip,new Point(tabWidth-2,strip.Height/2));Check("workspace_narrow_tab_close_edge",narrow.Tabs.TabCount==tabsBefore-1,narrow.Tabs.TabCount);await ReadyPane(2);form.Size=new Size(1280,860);
            var busy=form.ActiveHost;FolderParser.TestDelayMs=700;busy.Navigate(folder);form.SwitchProject(c);form.SetInactiveAgeForProbe(1200);form.SweepWorkspaces();Check("workspace_inflight_reclaim_deferred",!busy.IsDisposed&&busy.IsBusy,form.LifecycleStatus);FolderParser.TestDelayMs=0;await Until(()=>!busy.IsBusy,3000);form.SweepWorkspaces();Check("workspace_inflight_reclaimed_when_safe",busy.IsDisposed,form.LifecycleStatus);form.SwitchProject(a);await ReadyPane(2);
            form.SwitchProject(c);await ReadyPane(0);form.SetInactiveAgeForProbe(1200);form.SweepWorkspaces();FolderParser.TestDelayMs=180;form.SwitchProject(a);form.SetActivePane(2,true);form.SwitchProject(c);form.SetActivePane(0,true);IntPtr focused=ProbeFocusWindow();await Task.Delay(700);FolderParser.TestDelayMs=0;Check("workspace_background_restore_preserves_focus",ProbeFocusWindow()==focused&&form.CurrentProjectId==c,new{before=focused.ToInt64(),after=ProbeFocusWindow().ToInt64()});form.SwitchProject(a);await ReadyPane(2);
            await Add(folder);
            form.SetActivePane(2,false);form.SetPaneIdentity(2,"재실행 보존 패널",Color.CadetBlue);form.SetAppTheme("light");Check("workspace_settings_save",form.SavePaneSettings(),ExplorerForm.SettingsPath);
            string settings=ExplorerForm.SettingsPath;string original=File.ReadAllText(settings);
            using(var restored=new ExplorerForm(null,true))
            {restored.Show();await Until(()=>restored.Pane(restored.ActivePaneIndex).ActiveHost!=null&&restored.Pane(restored.ActivePaneIndex).ActiveHost.CompleteCount>0,8000);bool relaunchVisible=await VisibleOpened(restored,2000);Check("workspace_relaunch_state_visible_open",restored.ProjectCount==3&&restored.PaneCount==4&&restored.ActivePaneIndex==2&&restored.Pane(2).PaneName=="재실행 보존 패널"&&restored.Pane(2).ActiveHost!=null&&relaunchVisible,new{projects=restored.ProjectCount,count=restored.PaneCount,active=restored.ActivePaneIndex});Check("workspace_hidden_tab_not_created",restored.Tabs.TabCount==2&&restored.Tabs.TabPages[0].Tag==null&&restored.Tabs.SelectedIndex==1&&Enumerable.Range(0,4).All(i=>restored.Pane(i).Tabs.TabPages.Cast<TabPage>().All(t=>t==restored.Pane(i).Tabs.SelectedTab||t.Tag==null)),restored.Tabs.TabCount);restored.Tabs.SelectedIndex=0;await Task.Delay(250);Check("workspace_hidden_tab_created_on_selection",restored.Tabs.TabPages[0].Tag is ExplorerHost,restored.Tabs.SelectedIndex);restored.Close();}
            File.WriteAllText(settings,"{corrupt");using(var broken=new ExplorerForm(null,true)){Check("workspace_corrupt_never_overwritten",!broken.SavePaneSettings()&&File.ReadAllText(settings)=="{corrupt",settings);}File.WriteAllText(settings,original);
            string missingVersion="{\"Projects\":[{\"Name\":\"보존 대상\"}]}";File.WriteAllText(settings,missingVersion);using(var broken=new ExplorerForm(null,true))Check("workspace_missing_version_never_overwritten",!broken.SavePaneSettings()&&File.ReadAllText(settings)==missingVersion,settings);File.WriteAllText(settings,original);
            string legacy=Path.Combine(root,"legacy.json");File.WriteAllText(legacy,"{\"Version\":1,\"Count\":4,\"Names\":[\"기존 이름\"],\"Colors\":[-16744448],\"Ratios\":[0.42,0.45,0.55],\"Theme\":\"light\"}");Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",legacy);
            using(var migrated=new ExplorerForm(null,true)){Check("workspace_legacy_read",migrated.PaneCount==4&&migrated.Pane(0).PaneName=="기존 이름",migrated.PaneCount);Check("workspace_legacy_atomic_backup",migrated.SavePaneSettings()&&File.Exists(legacy+".bak")&&File.ReadAllText(legacy+".bak").Contains("\"Version\":1"),legacy);}
            string profileRoot=Path.Combine(root,"versioned-profile");Directory.CreateDirectory(profileRoot);string oldProfile=Path.Combine(profileRoot,"panels.json"),newProfile=Path.Combine(profileRoot,"workspaces.json");string oldText="{\"Version\":1,\"Count\":4,\"Names\":[\"구버전 보존\"],\"Theme\":\"light\"}";File.WriteAllText(oldProfile,oldText);Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",newProfile);
            using(var migrated=new ExplorerForm(null,true)){Check("workspace_default_profile_isolated_from_legacy",migrated.PaneCount==4&&migrated.Pane(0).PaneName=="구버전 보존"&&migrated.SavePaneSettings()&&File.ReadAllText(oldProfile)==oldText&&File.Exists(newProfile+".v1.bak"),newProfile);}
            File.WriteAllText(oldProfile,"{\"Version\":1,\"Count\":1,\"Names\":[\"구버전 이후 저장\"]}");using(var independent=new ExplorerForm(null,true))Check("workspace_legacy_later_save_cannot_clobber_v2",independent.PaneCount==4&&independent.Pane(0).PaneName=="구버전 보존",independent.Pane(0).PaneName);
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",root);Check("workspace_write_error_safe",!form.SavePaneSettings(),"Disposable path is a directory");Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",settings);
            var history=await Add(Path.Combine(root,"A"));await Go(history,Path.Combine(root,"A","Deep"));await Go(history,folder);Check("workspace_native_back_before_eviction",await Travel(history,0x4000,Path.Combine(root,"A","Deep")),history.LocationPath);var travelState=history.Snapshot(new TabSnapshot());Check("workspace_native_back_saved_index",travelState.HistoryIndex==1&&SamePath(travelState.History[travelState.HistoryIndex],history.LocationPath),new{index=travelState.HistoryIndex,history=travelState.History});history.Navigate(Path.Combine(root,"not-accessible"));await Until(()=>!history.IsBusy,4000);var blockedKey=Message.Create(history.ListWindow,0x100,new IntPtr((int)Keys.F2),new IntPtr(1));Check("workspace_error_overlay_blocks_native_file_keys",new ShellMessageFilter(form).PreFilterMessage(ref blockedKey),history.CanInteract);Check("workspace_back_recovers_failed_parse",await Travel(history,0x4000,Path.Combine(root,"A"))&&!history.IsBusy,history.LocationPath);Check("workspace_forward_after_failed_parse",await Travel(history,0x8000,Path.Combine(root,"A","Deep")),history.LocationPath);form.CloseTab(form.Tabs.SelectedTab);
            form.SavePaneSettings();FolderParser.TestDelayMs=180;using(var hidden=new ExplorerForm(null,false)){hidden.Show();hidden.SetActivePane(hidden.ActivePaneIndex,true);hidden.Hide();form.SetActivePane(2,true);IntPtr beforeHidden=ProbeFocusWindow();await Until(()=>hidden.ActiveHost!=null&&!hidden.ActiveHost.IsBusy&&hidden.ActiveHost.CompleteCount>0,3000);await Task.Delay(160);Check("workspace_hidden_normal_window_never_takes_focus",!hidden.Visible&&ProbeFocusWindow()==beforeHidden,new{before=beforeHidden.ToInt64(),after=ProbeFocusWindow().ToInt64()});hidden.Close();}FolderParser.TestDelayMs=0;form.SavePaneSettings();
            foreach(string share in Values(args,"--share")){var watch=Stopwatch.StartNew();var shared=form.AddTab(share);await Until(()=>!shared.IsBusy&&(shared.CompleteCount>0||shared.FailedCount>0),16000);bool ok=shared.CompleteCount>0;result.Performance.Add(new Dictionary<string,object>{{"kind","workspace_unc_readonly"},{"status",ok?"available":"unavailable"},{"elapsedMs",watch.Elapsed.TotalMilliseconds},{"hr",shared.LastNavigationHr.ToString("X8")},{"parseMs",shared.LastParseMs},{"browseSyncMs",shared.LastBrowseMs},{"shellCompleteMs",shared.LastCompleteMs},{"items",ok?shared.ItemCount(false):0}});if(!ok)Pending("workspace_unc_currently_unavailable","Previously allowed UNC returned 0x"+shared.LastNavigationHr.ToString("X8")+"; successful throughput comparison [확인 필요].");form.CloseTab(form.Tabs.SelectedTab);form.SwitchProject(c);await ReadyPane(0);Check("workspace_unc_failure_ui_responsive",form.CurrentProjectId==c,shared.LastNavigationHr.ToString("X8"));}
            form.SwitchProject(a);form.SetAppTheme("light");await ReadyPane(2);await Task.Delay(200);CaptureWindow("워크스페이스_출시후보_라이트_지연복원");form.SetAppTheme("dark");await Task.Delay(200);CaptureWindow("워크스페이스_출시후보_다크_지연복원");
            foreach(string id in form.ProjectIds){form.SwitchProject(id);form.CloseAllTabs();}await WorkspaceResource("final_all_projects_tabs_closed");Check("workspace_all_com_released",ExplorerHost.LiveComBrowsers==0,ExplorerHost.LiveComBrowsers);
            Pending("workspace_high_contrast_dpi","Global Windows high contrast/DPI settings were not changed. System palette branch exists; real 125/150/200% and screen reader remain [확인 필요].");
        }
        // Restore opens only local fixed-drive folders; UNC and junction/cloud-reparse panes keep
        // the waiting placeholder, the active pane opens first and focus never moves.
        internal static async Task RestoreLocalOnly(string project,string folder)
        {
            string second=Path.Combine(root,"복원_로컬2");Directory.CreateDirectory(second);File.WriteAllText(Path.Combine(second,"복원.txt"),"Disposable restore fixture.");
            string junction=Path.Combine(root,"연결_junction"),unc=@"\\127.0.0.1\copypara-probe-absent\folder";
            using(var mk=Process.Start(new ProcessStartInfo("cmd.exe","/c mklink /J \""+junction+"\" \""+folder+"\"" ){CreateNoWindow=true,UseShellExecute=false}))mk.WaitForExit(5000);
            bool junctionMade=Directory.Exists(junction)&&(File.GetAttributes(junction)&FileAttributes.ReparsePoint)!=0;
            Check("workspace_auto_open_local_only",ExplorerForm.AutoOpenable(folder)&&!ExplorerForm.AutoOpenable(unc)&&(!junctionMade||!ExplorerForm.AutoOpenable(junction))&&!ExplorerForm.AutoOpenable(Path.Combine(root,"missing-folder"))&&!ExplorerForm.AutoOpenable(Directory.GetFiles(folder)[0])&&!ExplorerForm.AutoOpenable("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"),new{junction=junctionMade});
            form.SwitchProject(project);await Until(()=>form.ActiveHost!=null&&form.ActiveHost.CompleteCount>0,8000);await VisibleOpened(form,4000);
            var preset=new WorkspacePreset{Count=4,ActivePane=0,Ratios=new[]{.5,.5,.5},Names=new[]{"로컬","UNC","연결","로컬 2"},Colors=new[]{Color.SeaGreen.ToArgb(),Color.SteelBlue.ToArgb(),Color.Peru.ToArgb(),Color.MediumPurple.ToArgb()},Selected=new[]{0,0,0,0},Paths=new[]{new[]{folder},new[]{unc},new[]{junctionMade?junction:unc},new[]{second}}};
            bool applied=form.ApplyMilestone(project,new ProjectMilestone{Preset=preset},false);
            bool activeOnly=form.Pane(0).ActiveHost!=null&&Enumerable.Range(1,3).All(i=>form.Pane(i).ActiveHost==null);var original=form.Management.Undo;
            // Read synchronously after the apply, before the first scheduler tick can open pane 3.
            Func<int,Button> waitButton=i=>Descendants(form.Pane(i).Waiting).OfType<Button>().First();
            bool quietLocal=form.Pane(3).Waiting.Visible&&form.Pane(3).AutoOpening&&waitButton(3).AccessibleName=="패널 여는 중";
            bool buttonKept=Enumerable.Range(1,2).All(i=>form.Pane(i).Waiting.Visible&&!form.Pane(i).AutoOpening&&waitButton(i).AccessibleName=="대기 패널 열기");
            Check("workspace_restore_auto_target_no_button",applied&&quietLocal,new{visible=form.Pane(3).Waiting.Visible,opening=form.Pane(3).AutoOpening,name=waitButton(3).AccessibleName});
            Check("workspace_restore_non_target_keeps_button",applied&&buttonKept,Enumerable.Range(1,2).Select(i=>waitButton(i).AccessibleName).ToArray());
            await Until(()=>form.ActiveHost!=null&&form.ActiveHost.CanInteract,8000);form.ActiveHost.FocusView();await Until(()=>ProbeFocusWindow()==form.ActiveHost.ListWindow,1000);IntPtr focused=ProbeFocusWindow();
            var watch=Stopwatch.StartNew();bool settled=await Until(()=>!form.VisibleOpenPending,3000);double settledMs=watch.Elapsed.TotalMilliseconds;await Until(()=>form.Pane(3).ActiveHost!=null&&!form.Pane(3).ActiveHost.IsBusy,5000);
            Check("workspace_restore_active_first",applied&&activeOnly,new{applied=applied,live=form.LiveBrowserCount});
            Check("workspace_restore_local_opens_unc_waits",settled&&form.Pane(3).ActiveHost!=null&&form.Pane(3).Opened&&form.Pane(1).ActiveHost==null&&form.Pane(1).Waiting.Visible&&form.Pane(2).ActiveHost==null&&form.Pane(2).Waiting.Visible,new{settledMs=settledMs,p1=form.Pane(1).ActiveHost!=null,p2=form.Pane(2).ActiveHost!=null,p3=form.Pane(3).ActiveHost!=null});
            Check("workspace_restore_open_keeps_focus",ProbeFocusWindow()==focused&&form.ActivePaneIndex==0,new{before=focused.ToInt64(),after=ProbeFocusWindow().ToInt64()});
            foreach(string theme in new[]{"light","dark"}){form.SetAppTheme(theme);await Task.Delay(200);CaptureWindow("워크스페이스_"+theme+"_복원_로컬만자동열기_UNC대기");}
            // A split change cancels the pending reopen: the quiet pane gets its open button back and stays lazy.
            await Until(()=>Enumerable.Range(0,4).All(i=>form.Pane(i).ActiveHost==null||!form.Pane(i).ActiveHost.IsBusy),5000);
            bool reapplied=form.ApplyMilestone(project,new ProjectMilestone{Preset=preset},false);bool quietAgain=form.Pane(3).AutoOpening;
            form.SetPaneCount(4);bool back=!form.VisibleOpenPending&&form.Pane(3).Waiting.Visible&&!form.Pane(3).AutoOpening&&waitButton(3).AccessibleName=="대기 패널 열기";
            await Task.Delay(600);bool lazy=form.Pane(3).ActiveHost==null&&form.Pane(3).Waiting.Visible&&!form.Pane(3).AutoOpening;
            Check("workspace_restore_cancel_restores_button",reapplied&&quietAgain&&back&&lazy,new{reapplied=reapplied,quiet=quietAgain,back=back,lazy=lazy});
            // Enter on a quiet pane opens it at once; the scheduler then skips it and finishes cleanly.
            await Until(()=>form.ActiveHost!=null&&!form.ActiveHost.IsBusy,5000);
            // The slowed active parse holds the scheduler so Enter reaches a pane that is still quiet.
            FolderParser.TestDelayMs=900;bool entered,done;
            try{reapplied=form.ApplyMilestone(project,new ProjectMilestone{Preset=preset},false);quietAgain=form.Pane(3).AutoOpening;entered=quietAgain&&form.Pane(3).ActiveHost==null&&await WaitingKey(waitButton(3),Keys.Enter,3);}
            finally{FolderParser.TestDelayMs=0;}
            done=await Until(()=>!form.VisibleOpenPending,5000);
            Check("workspace_restore_opening_enter_safe",reapplied&&quietAgain&&entered&&done&&form.ActivePaneIndex==3&&form.Pane(3).Opened&&!form.Pane(3).AutoOpening&&form.Pane(1).ActiveHost==null&&!form.Pane(1).AutoOpening,new{reapplied=reapplied,quiet=quietAgain,entered=entered,done=done,active=form.ActivePaneIndex});
            await Until(()=>Enumerable.Range(0,4).All(i=>form.Pane(i).ActiveHost==null||!form.Pane(i).ActiveHost.IsBusy),5000);
            form.ApplyMilestone(project,new ProjectMilestone{Preset=original},true);await Until(()=>form.ActiveHost!=null&&!form.ActiveHost.IsBusy,8000);await VisibleOpened(form,4000);
            try{if(junctionMade)Directory.Delete(junction);}catch{}
        }
        static IEnumerable<string> Values(string[] args,string flag){for(int i=0;i+1<args.Length;i++)if(args[i]==flag)yield return args[i+1];}
    }
}
