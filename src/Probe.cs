using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed class ProbeResult
    {
        public string Started, Finished, FixtureRoot, Os, Runtime, Architecture;
        public bool ForegroundUnchanged;
        public string DesktopName;
        public bool ProbeBecameForeground;
        public int ForegroundEvents;
        public List<Dictionary<string, object>> Checks = new List<Dictionary<string, object>>();
        public List<Dictionary<string, object>> Memory = new List<Dictionary<string, object>>();
        public List<Dictionary<string, object>> Performance = new List<Dictionary<string, object>>();
    }

    internal static partial class Probe
    {
        static ProbeResult result;
        static ExplorerForm form;
        static string root, output;
        static IntPtr originalForeground;
        static IntPtr foregroundHook;
        static Native.WinEventProc foregroundCallback;
        static string phase = "startup";
        static readonly Stopwatch runClock = Stopwatch.StartNew();
        static double previousHeartbeat;
        static readonly Dictionary<string, List<double>> heartbeats = new Dictionary<string, List<double>>();

        public static int Run(string[] args)
        {
            string outputArg = Value(args, "--out");
            output = Path.GetFullPath(outputArg ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "artifacts"));
            Directory.CreateDirectory(output);
            originalForeground = Native.GetForegroundWindow();
            root = Path.Combine(Path.GetTempPath(), "ProjectExplorerProbe", Guid.NewGuid().ToString("N"));
            result = new ProbeResult { Started = DateTimeOffset.Now.ToString("o"), FixtureRoot = root, Os = Environment.OSVersion.ToString(), Runtime = Environment.Version.ToString(), Architecture = Environment.Is64BitProcess ? "x64" : "x86", DesktopName = IsolatedRunner.CurrentDesktopName() };
            Application.ThreadException+=delegate(object sender,System.Threading.ThreadExceptionEventArgs e) { Check("ui_thread_exception",false,e.Exception.ToString()); result.Finished=DateTimeOffset.Now.ToString("o"); WriteResults(); Environment.Exit(1); };
            uint probePid = (uint)Process.GetCurrentProcess().Id;
            foregroundCallback = delegate(IntPtr hook, uint eventId, IntPtr hwnd, int objectId, int childId, uint thread, uint time)
            {
                uint pid; Native.GetWindowThreadProcessId(hwnd, out pid);
                result.ForegroundEvents++;
                if (pid == probePid) result.ProbeBecameForeground = true;
            };
            foregroundHook = Native.SetWinEventHook(3, 3, IntPtr.Zero, foregroundCallback, 0, 0, 0);
            Directory.CreateDirectory(Path.Combine(root, "A", "Deep"));
            Directory.CreateDirectory(Path.Combine(root, "B", "Other"));
            Directory.CreateDirectory(Path.Combine(root, "Rename"));
            File.WriteAllText(Path.Combine(root, "A", "alpha.txt"), "Disposable ExplorerBrowser probe fixture.");
            File.WriteAllText(Path.Combine(root, "A", "beta.txt"), "Disposable selection fixture.");
            File.WriteAllText(Path.Combine(root, "A", "Deep", "deep.txt"), "Disposable travel-log fixture.");
            File.WriteAllText(Path.Combine(root, "B", "Other", "other.txt"), "Disposable independent travel-log fixture.");
            File.WriteAllText(Path.Combine(root, "Rename", "rename-me.txt"), "Only this generated fixture may be renamed.");
            int exit = 0;
            form = new ExplorerForm(null, true);
            form.Shown += async delegate
            {
                byte[] savedPrivateKeys=null;if(IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_")){savedPrivateKeys=new byte[256];GetKeyboardState(savedPrivateKeys);var neutral=(byte[])savedPrivateKeys.Clone();foreach(int vk in new[]{16,17,18,160,161,162,163,164,165})neutral[vk]=0;SetKeyboardState(neutral);}
                using (var p = Process.GetCurrentProcess())
                    result.Performance.Add(new Dictionary<string, object> { { "kind", "startup_process_to_shown" }, { "milliseconds", (DateTime.Now - p.StartTime).TotalMilliseconds }, { "note", "Includes disposable fixture setup; hidden nonactivated window; OS caches are warm." } });
                var heartbeat = new System.Windows.Forms.Timer { Interval = 50 };
                previousHeartbeat = runClock.Elapsed.TotalMilliseconds;
                heartbeat.Tick += delegate
                {
                    double now = runClock.Elapsed.TotalMilliseconds;
                    if (!heartbeats.ContainsKey(phase)) heartbeats[phase] = new List<double>();
                    heartbeats[phase].Add(now - previousHeartbeat); previousHeartbeat = now;
                };
                heartbeat.Start();
                try { await RunAll(args); }
                catch (Exception ex) { Check("probe_exception", false, ex.ToString()); exit = 1; }
                finally
                {
                    if(savedPrivateKeys!=null)SetKeyboardState(savedPrivateKeys);
                    form.CloseAllTabs();
                    heartbeat.Stop(); heartbeat.Dispose();
                    foreach (var sample in heartbeats)
                        result.Performance.Add(new Dictionary<string, object> { { "kind", "ui_timer_gap" }, { "phase", sample.Key }, { "samples", sample.Value.Count }, { "medianMs", Percentile(sample.Value, 0.5) }, { "p95Ms", Percentile(sample.Value, 0.95) }, { "maxMs", sample.Value.Max() }, { "intervalRequestedMs", 50 } });
                    result.Finished = DateTimeOffset.Now.ToString("o");
                    result.ForegroundUnchanged = Native.GetForegroundWindow() == originalForeground;
                    uint finalPid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out finalPid);
                    if (finalPid == probePid) result.ProbeBecameForeground = true;
                    bool isolated = result.DesktopName.StartsWith("ProjectExplorerProbe_", StringComparison.Ordinal);
                    Check("user_desktop_not_targeted", isolated || (foregroundHook != IntPtr.Zero && !result.ProbeBecameForeground),
                        new { desktop = result.DesktopName, privateDesktop = isolated, hookInstalled = foregroundHook != IntPtr.Zero, ownProcessForeground = result.ProbeBecameForeground, observedForegroundEvents = result.ForegroundEvents, initialFinalHwndSame = result.ForegroundUnchanged, note = "Private desktop is never switched to. No SendKeys, SendInput, cursor movement, or Clipboard writes. Direct --probe without --isolated is diagnostic only." });
                    if (foregroundHook != IntPtr.Zero) Native.UnhookWinEvent(foregroundHook);
                    WriteResults();
                    form.Close();
                }
            };
            Application.Run(form);
            return exit;
        }

        static string Value(string[] args, string flag) { int i = Array.IndexOf(args, flag); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        static void Check(string name, bool ok, object detail)
        { result.Checks.Add(new Dictionary<string, object> { { "name", name }, { "status", ok ? "PASS" : "FAIL" }, { "detail", detail } }); File.AppendAllText(Path.Combine(output,DateTime.Today.ToString("yyMMdd")+"_probe_progress.txt"), DateTime.Now.ToString("HH:mm:ss")+" "+name+" "+(ok?"PASS":"FAIL")+Environment.NewLine); }
        static void Pending(string name, string detail)
        { result.Checks.Add(new Dictionary<string, object> { { "name", name }, { "status", "확인 필요" }, { "detail", detail } }); }
        static void Memory(string stage)
        {
            using (var p = Process.GetCurrentProcess())
            {
                p.Refresh();
                result.Memory.Add(new Dictionary<string, object> { { "stage", stage }, { "tabCount", form.Tabs.TabCount }, { "privateBytes", p.PrivateMemorySize64 }, { "workingSetBytes", p.WorkingSet64 }, { "handles", p.HandleCount }, { "threads", p.Threads.Count }, { "utc", DateTimeOffset.Now.ToString("o") } });
            }
        }
        static async Task<bool> Until(Func<bool> condition, int timeout)
        {
            Stopwatch timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < timeout)
            {
                try { if (condition()) return true; } catch (COMException) { }
                await Task.Delay(60);
            }
            return false;
        }
        static bool SamePath(string a, string b) { return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
        static async Task<bool> At(ExplorerHost host, string path, int count)
        { return await Until(delegate { return host.CompleteCount > count && SamePath(host.LocationPath, path); }, 12000); }
        static async Task<bool> Go(ExplorerHost host, string path)
        { int before = host.CompleteCount; int hr = host.Navigate(path); return hr >= 0 && await At(host, path, before); }
        static async Task<bool> Travel(ExplorerHost host, uint flags, string expected)
        { int before = host.CompleteCount; int hr = host.Travel(flags); return hr >= 0 && await At(host, expected, before); }
        static async Task<ExplorerHost> Add(string path)
        {
            Stopwatch timing = Stopwatch.StartNew();
            ExplorerHost host = form.AddTab(path);
            if (!await Until(delegate { return SamePath(host.LocationPath, path) && host.CompleteCount > 0; }, 12000))
                throw new TimeoutException("Navigation did not complete: " + path + "; failed=" + host.FailedCount + "; hr=0x" + host.LastNavigationHr.ToString("X8"));
            bool network = path.StartsWith("\\\\") || (path.Length >= 3 && path[1] == ':' && Native.GetDriveType(path.Substring(0, 3)) == 4);
            result.Performance.Add(new Dictionary<string, object> { { "kind", "tab_open_to_navigation_complete" }, { "phase", phase }, { "milliseconds", timing.Elapsed.TotalMilliseconds }, { "parseMs", host.LastParseMs }, { "browseSyncMs", host.LastBrowseMs }, { "network", network } });
            return host;
        }

        static async Task RunAll(string[] args)
        {
            await Task.Delay(1);
            Memory("baseline_0");
            if(args.Contains("--feedback-smoke")){feedbackThemeOnly=args.Contains("--feedback-theme-only");await FeedbackSmoke();return;}
            if(args.Contains("--subscription-live-smoke")){await SubscriptionSmoke(true);return;}
            if(args.Contains("--subscription-smoke")){await SubscriptionSmoke(false);return;}
            if(args.Contains("--management-smoke")){await ManagementSmoke();return;}
            if(args.Contains("--actions-smoke")){await ActionsSmoke();return;}
            if(args.Contains("--workspace-smoke")){await WorkspaceSmoke(args);return;}
            if(args.Contains("--taborder-smoke")){await TabOrderSmoke();return;}
            if(args.Contains("--address-smoke")){await AddrSmoke();return;}
            if(args.Contains("--vanish-smoke")){await VanishSmoke(args);return;}
            if(args.Contains("--theme-smoke")){await ThemeSmoke();return;}
            if(args.Contains("--project-tabs-smoke")){await ProjectTabsSmoke();return;}
            if(args.Contains("--ui-round-capture")){await UiRoundCapture(args);return;}
            if(args.Contains("--borderless-smoke")){await BorderlessSmoke(args);return;}
            if(args.Contains("--polish-smoke")){await PolishSmoke(Value(args,"--compare-path"));return;}
            if (args.Contains("--panels-smoke")) { await PanelsSmoke(); return; }
            if (args.Contains("--design-smoke")) { await DesignSmoke(); return; }
            if (args.Contains("--clip-smoke")) { await ClipSmoke(); return; }
            if (args.Contains("--demo-smoke"))
            {
                string demo = Program.CreateDemo();
                ExplorerHost demoHost = await Add(demo);
                bool populated = await Until(delegate { return demoHost.ItemCount(false) == 5; }, 7000);
                Check("double_click_demo_fixture", populated && File.Exists(Path.Combine(demo, "Rename", "rename-me.txt")) && Directory.Exists(Path.Combine(demo, "PasteTarget")), demo);
                CaptureWindow();
                await SidebarPinSmoke();
                return;
            }
            string memoryOnly = Value(args, "--memory-only");
            if (memoryOnly != null)
            {
                int tabs;
                if (!int.TryParse(memoryOnly, out tabs) || tabs < 1 || tabs > 10) throw new ArgumentException("--memory-only must be 1 through 10.");
                for (int i = 0; i < tabs; i++) await Add(Path.Combine(root, "A"));
                using (var p = Process.GetCurrentProcess())
                    result.Performance.Add(new Dictionary<string, object> { { "kind", "startup_process_to_last_initial_navigation" }, { "tabs", tabs }, { "milliseconds", (DateTime.Now - p.StartTime).TotalMilliseconds } });
                await Until(delegate { return form.Tabs.TabPages.Cast<TabPage>().All(page => ((ExplorerHost)page.Tag).ItemCount(false) == 3); }, 7000);
                await Task.Delay(1500);
                Check("memory_views_populated", form.Tabs.TabPages.Cast<TabPage>().All(page => ((ExplorerHost)page.Tag).ItemCount(false) == 3), tabs);
                Memory("cold_tabs_" + tabs);
                form.CloseAllTabs();
                await Task.Delay(1500); Memory("cold_closed_0_natural_1_5s");
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                await Task.Delay(10000); Memory("cold_closed_0_after_gc_10s");
                return;
            }
            ExplorerHost a = await Add(Path.Combine(root, "A"));
            phase = "local";
            using (var p = Process.GetCurrentProcess())
                result.Performance.Add(new Dictionary<string, object> { { "kind", "startup_process_to_first_navigation" }, { "milliseconds", (DateTime.Now - p.StartTime).TotalMilliseconds } });
            Check("native_browser_created", a.ViewCount == 1 && a.FailedCount == 0, new { instance = a.InstanceId, viewHwnd = a.ViewWindow().ToInt64(), completed = a.CompleteCount });
            await Until(delegate { return a.ItemCount(false) == 3; }, 7000);
            await Task.Delay(800);
            Memory("tabs_1");
            ExplorerHost b = await Add(Path.Combine(root, "B"));
            Check("independent_instances", a.InstanceId != b.InstanceId && a.ViewWindow() != b.ViewWindow(), new { a = a.InstanceId, b = b.InstanceId });
            bool historyA = await Go(a, Path.Combine(root, "A", "Deep"));
            bool historyB = await Go(b, Path.Combine(root, "B", "Other"));
            Check("two_independent_paths", historyA && historyB, new { a = a.LocationPath, b = b.LocationPath });
            form.Tabs.SelectedIndex = 0;
            Check("a_back_independent", await Travel(a, 0x4000, Path.Combine(root, "A")) && SamePath(b.LocationPath, Path.Combine(root, "B", "Other")), new { a = a.LocationPath, b = b.LocationPath });
            Check("a_forward", await Travel(a, 0x8000, Path.Combine(root, "A", "Deep")), a.LocationPath);
            form.Tabs.SelectedIndex = 1;
            Check("b_back_independent", await Travel(b, 0x4000, Path.Combine(root, "B")) && SamePath(a.LocationPath, Path.Combine(root, "A", "Deep")), new { a = a.LocationPath, b = b.LocationPath });
            Check("b_forward", await Travel(b, 0x8000, Path.Combine(root, "B", "Other")), b.LocationPath);

            // Selection and HWND identity must survive tab visibility changes without navigation.
            form.Tabs.SelectedIndex = 0;
            await Go(a, Path.Combine(root, "A"));
            await Until(delegate { return a.ItemCount(false) == 3; }, 7000);
            a.SelectIndex(1, false);
            await Task.Delay(200);
            int countBefore = a.ItemCount(true);
            string[] selectedBefore = a.SelectedPaths();
            IntPtr hwndBefore = a.ViewWindow();
            int pendingA = a.PendingCount, completeA = a.CompleteCount, viewsA = a.ViewCount, pendingB = b.PendingCount, viewsB = b.ViewCount;
            var switchTimes = new List<double>();
            for (int i = 0; i < 20; i++)
            {
                Stopwatch timing = Stopwatch.StartNew(); form.Tabs.SelectedIndex = 1; switchTimes.Add(timing.Elapsed.TotalMilliseconds); await Task.Delay(30);
                timing.Restart(); form.Tabs.SelectedIndex = 0; switchTimes.Add(timing.Elapsed.TotalMilliseconds); await Task.Delay(30);
            }
            result.Performance.Add(new Dictionary<string, object> { { "kind", "tab_select_api" }, { "samples", switchTimes.Count }, { "medianMs", Percentile(switchTimes, 0.5) }, { "p95Ms", Percentile(switchTimes, 0.95) }, { "maxMs", switchTimes.Max() }, { "note", "Synchronous TabControl selection call, not visible/composited frame latency." } });
            Check("tab_switch_20_no_navigation", a.PendingCount == pendingA && a.CompleteCount == completeA && a.ViewCount == viewsA && b.PendingCount == pendingB && b.ViewCount == viewsB,
                new { switches = 40, aPendingBefore = pendingA, aPendingAfter = a.PendingCount, aViewsBefore = viewsA, aViewsAfter = a.ViewCount, bPendingBefore = pendingB, bPendingAfter = b.PendingCount, sameHwnd = a.ViewWindow() == hwndBefore });
            string[] selectedAfter = a.SelectedPaths();
            Check("selection_retained", countBefore == 1 && a.ItemCount(true) == 1 && selectedBefore.Length == 1 && selectedBefore.SequenceEqual(selectedAfter) && a.ViewWindow() == hwndBefore,
                new { selectedBefore = selectedBefore, selectedAfter = selectedAfter, countBefore = countBefore, countAfter = a.ItemCount(true) });
            CaptureWindow();
            Check("up_native_browse_flag", await Travel(a, 0x2000, root), a.LocationPath);
            Pending("alt_up_physical_key", "Parent navigation via SBSP_PARENT passed separately. Host routes Alt+Up to this flag; physical key event requires foreground acceptance testing.");

            await Go(a, Path.Combine(root, "Rename"));
            await Until(delegate { return a.ItemCount(false) == 1; }, 7000);
            a.SelectIndex(0, false);
            await Task.Delay(250);
            await CheckContextMenu(a);
            CheckDataObject(a);
            if (result.DesktopName.StartsWith("ProjectExplorerProbe_", StringComparison.Ordinal))
            {
                MSG key = new MSG { hwnd = a.ViewWindow(), message = 0x100, wParam = new IntPtr((int)Keys.F2), lParam = new IntPtr(1) };
                int acceleratorHr = a.Translate(ref key);
                await Task.Delay(250);
                IntPtr edit = FindEdit(a.ViewWindow());
                Check("f2_translate_edit_control_isolated", edit != IntPtr.Zero, new { hresult = "0x" + acceleratorHr.ToString("X8"), editHwnd = edit.ToInt64() });
                if (edit != IntPtr.Zero)
                {
                    var editText = new StringBuilder(512); Native.GetWindowText(edit, editText, editText.Capacity);
                    string renameText = editText.ToString().EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? "renamed.txt" : "renamed";
                    Native.SendMessage(edit, 0xC, IntPtr.Zero, renameText);
                    Native.SendMessage(edit, 0x100, new IntPtr((int)Keys.Enter), IntPtr.Zero);
                    Native.SendMessage(edit, 0x101, new IntPtr((int)Keys.Enter), IntPtr.Zero);
                    bool renamed = await Until(delegate { return File.Exists(Path.Combine(root, "Rename", "renamed.txt")); }, 3000);
                    Check("f2_rename_fixture_isolated", renamed && !File.Exists(Path.Combine(root, "Rename", "rename-me.txt")), "Shell F2 accelerator and edit-HWND messages on a private desktop; hidden extension preserved; generated fixture only.");
                }
            }
            Pending("f2_physical_rename", "Native F2 accelerator and fixture rename are tested only on a private desktop because edit can activate its window. In a visible trial select generated Rename/rename-me.txt, press F2, enter manual-renamed without appending a hidden .txt extension, and press Enter. This final check covers the physical-key WinForms message path.");
            Pending("ctrl_c_clipboard", "Not invoked because Windows clipboard is shared with the user's session. In visible trial select fixture, Ctrl+C, paste into another temporary folder and verify original remains.");
            Pending("right_click_visible_menu", "Native selection IContextMenu was queried and populated without displaying it. Visible right click and third-party handler behavior require acceptance testing.");
            Pending("external_app_drag", "Shell selection IDataObject is queried separately. Run a second process with --drop-target, drag generated fixture there, verify FileDrop received, then test a required real application with a temporary file.");

            form.CloseAllTabs();
            await Task.Delay(500);
            // Warm one view before taking a second series; Shell/CLR caches persist after close.
            await Add(Path.Combine(root, "A"));
            await Task.Delay(800);
            Memory("series2_tabs_1");
            while (form.Tabs.TabCount < 4) await Add(Path.Combine(root, "A"));
            await Task.Delay(1000);
            Memory("tabs_4");
            while (form.Tabs.TabCount < 10) await Add(Path.Combine(root, "A"));
            await Task.Delay(1500);
            Memory("tabs_10");
            IntPtr[] liveViews = form.Tabs.TabPages.Cast<TabPage>().Select(page => ((ExplorerHost)page.Tag).ViewWindow()).ToArray();
            for (int i = 9; i >= 0; i--) { form.Tabs.SelectedIndex = i; await Task.Delay(80); }
            form.CloseAllTabs();
            Check("native_views_destroyed_on_close", liveViews.All(hwnd => !Native.IsWindow(hwnd)), new { viewsBeforeClose = liveViews.Length, liveAfterClose = liveViews.Count(Native.IsWindow) });
            await Task.Delay(1500);
            Memory("closed_0_natural_1_5s");
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            await Task.Delay(1000);
            Memory("closed_0_after_gc");
            for (int round = 1; round <= 2; round++)
            {
                for (int i = 0; i < 10; i++) await Add(Path.Combine(root, "A"));
                IntPtr[] repeatViews = form.Tabs.TabPages.Cast<TabPage>().Select(page => ((ExplorerHost)page.Tag).ViewWindow()).ToArray();
                await Task.Delay(800); Memory("repeat_" + round + "_tabs_10");
                form.CloseAllTabs();
                Check("repeat_" + round + "_native_views_destroyed", repeatViews.All(hwnd => !Native.IsWindow(hwnd)), repeatViews.Length);
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                await Task.Delay(1000); Memory("repeat_" + round + "_closed_0");
            }

            // Caller supplies an existing mapping/UNC; no directory enumeration is saved, no writes occur.
            var shares = new List<string>();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--share") shares.Add(args[i + 1]);
            if (shares.Count == 0) Pending("network_readonly", "Re-run with --share Z:\\ and --share \\\\server\\existing-share, using an already accessible mapping.");
            foreach (string share in shares)
            {
                phase = share.StartsWith("\\\\") ? "network_unc" : "network_mapped";
                ExplorerHost network = null;
                try
                {
                    network = await Add(share);
                    bool listed = await Until(delegate { return network.ItemCount(false) >= 0; }, 12000);
                    form.Tabs.SelectedIndex = 0;
                    int pending = network.PendingCount, views = network.ViewCount;
                    ExplorerHost local = await Add(Path.Combine(root, "A"));
                    for (int i = 0; i < 5; i++) { form.Tabs.SelectedIndex = 0; await Task.Delay(80); form.Tabs.SelectedIndex = 1; await Task.Delay(80); }
                    Check("network_readonly_" + (share.StartsWith("\\\\") ? "unc" : "mapped"), listed && pending == network.PendingCount && views == network.ViewCount,
                        new { path = share, completedPath = network.LocationPath, itemCount = network.ItemCount(false), pendingBefore = pending, pendingAfter = network.PendingCount, viewsBefore = views, viewsAfter = network.ViewCount });
                }
                catch (Exception ex) { Check("network_readonly", false, new { path = share, error = ex.Message }); }
                finally { form.CloseAllTabs(); }
                await Task.Delay(200);
            }
            Memory("end_closed_0");
        }

        static double Percentile(List<double> values, double quantile)
        { var ordered = values.OrderBy(v => v).ToArray(); return ordered[(int)Math.Ceiling((ordered.Length - 1) * quantile)]; }

        static void CaptureWindow(string suffix = "background-window")
        {
            string file = Path.Combine(output, DateTime.Now.ToString("yyMMdd_HHmmss") + "_" + suffix + ".png");
            using (var bitmap = new System.Drawing.Bitmap(form.Width, form.Height))
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                IntPtr dc = graphics.GetHdc(); bool captured;
                try { captured = Native.PrintWindow(form.Handle, dc, 0); }
                finally { graphics.ReleaseHdc(dc); }
                if (captured) bitmap.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                Check("background_window_capture", captured, captured ? file : "PrintWindow returned false; no foreground activation attempted.");
            }
        }

        static IEnumerable<Control> Descendants(Control control)
        { foreach (Control child in control.Controls) { yield return child; foreach (Control nested in Descendants(child)) yield return nested; } }

        static async Task PanelsSmoke()
        {
            form.Location=new System.Drawing.Point(30,30); form.ClientSize=new System.Drawing.Size(1420,920);
            ExplorerHost first=await Add(Path.Combine(root,"A"));
            await Until(delegate {return first.ItemCount(false)==3;},3000);
            first.FocusView(); first.SelectIndex(1,false); await Task.Delay(350);
            Check("native_dark_list_found",first.ListWindow!=IntPtr.Zero,new {theme=first.ThemeStatus,list=first.ListWindow.ToInt64()});
            Check("native_dark_background_color",Native.SendMessage(first.ListWindow,0x1000,IntPtr.Zero,IntPtr.Zero).ToInt32()==DarkListColor,Native.SendMessage(first.ListWindow,0x1000,IntPtr.Zero,IntPtr.Zero).ToInt32());
            CaptureWindow("분할판_1개_자세히_선택");
            Check("theme_diagnostics",true,first.ThemeDiagnostics);
            form.SetView(1); await Task.Delay(250); first.SelectIndex(1,false); await Task.Delay(250); CaptureWindow("분할판_1개_아이콘_선택");
            form.SetView(4);
            for(int count=2;count<=4;count++)
            {
                form.SetPaneCount(count);
                await OpenPanes(count);
                await Until(delegate{return Enumerable.Range(0,count).All(i=>form.Pane(i).ActiveHost!=null && form.Pane(i).ActiveHost.CompleteCount>0);},5000);
                for(int i=0;i<count;i++) { form.SetActivePane(i,false); form.SetPaneIdentity(i,new[]{"검토 자료","설계 도면","참고 자료","비교 작업"}[i],new[]{System.Drawing.Color.SeaGreen,System.Drawing.Color.SteelBlue,System.Drawing.Color.Goldenrod,System.Drawing.Color.MediumPurple}[i]); form.ActiveHost.SelectIndex(1,false); await Task.Delay(80); }
                form.SetActivePane(0,true); await Task.Delay(300); form.UpdateState();
                Check("layout_"+count+"_usable",Enumerable.Range(0,count).All(i=>form.Pane(i).ActiveHost.Width>170 && form.Pane(i).ActiveHost.Height>100),Enumerable.Range(0,count).Select(i=>new {width=form.Pane(i).Width,height=form.Pane(i).Height}).ToArray());
                CaptureWindow("분할판_"+count+"개_선택");
            }
            form.SetActivePane(3,true);
            ExplorerHost last=form.ActiveHost; IntPtr hwnd=last.ViewWindow(); int views=last.ViewCount;
            last.SelectIndex(1,false); await Task.Delay(250);
            var selection=last.SelectedPaths();
            Check("f6_cycles_active_pane",form.HandleShortcut(Keys.F6) && form.ActivePaneIndex==0,form.ActivePaneIndex);
            var route=new ShellMessageFilter(form);
            Message click=Message.Create(form.Pane(2).ActiveHost.ViewWindow(),0x201,new IntPtr(1),IntPtr.Zero); route.PreFilterMessage(ref click);
            Check("native_inactive_panel_click_routes",form.ActivePaneIndex==2,form.ActivePaneIndex);
            Message key=Message.Create(form.Pane(2).ActiveHost.ViewWindow(),0x100,new IntPtr((int)Keys.F6),IntPtr.Zero);
            // A non-input private desktop can inherit a pressed modifier at creation.
            // This fixture posts bare F6, so neutralize only this test thread's key state.
            byte[] savedKeys=new byte[256];bool neutral=IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_");
            if(neutral){GetKeyboardState(savedKeys);var keys=(byte[])savedKeys.Clone();foreach(int vk in new[]{16,17,18,160,161,162,163,164,165})keys[vk]=0;SetKeyboardState(keys);}
            try{Check("native_key_filter_routes_f6",route.PreFilterMessage(ref key) && form.ActivePaneIndex==3,new{pane=form.ActivePaneIndex,child=Native.IsChild(form.Pane(2).ActiveHost.Handle,key.HWnd)});}
            finally{if(neutral)SetKeyboardState(savedKeys);}
            form.SetActivePane(3,true); form.SetPaneCount(1);
            Check("shrink_active_pane_visible",form.ActivePaneIndex==0 && form.PaneCount==1,form.ActivePaneIndex);
            form.SetPaneCount(4); form.SetActivePane(3,true);
            Check("hidden_pane_state_retained",last==form.ActiveHost && hwnd==last.ViewWindow() && views==last.ViewCount && selection.SequenceEqual(last.SelectedPaths()),last.LocationPath);
            int aCount=form.Pane(0).Tabs.TabCount; form.HandleShortcut(Keys.Control|Keys.T); await Until(delegate{return form.ActiveHost.CompleteCount>0;},3000);
            Check("active_pane_tab_target",form.Pane(3).Tabs.TabCount==2 && form.Pane(0).Tabs.TabCount==aCount,form.Pane(3).Tabs.TabCount);
            form.NavigateAddress(Path.Combine(root,"B")); await Until(delegate{return SamePath(form.ActiveHost.LocationPath,Path.Combine(root,"B"));},3000);
            Check("active_pane_address_target",SamePath(form.ActiveHost.LocationPath,Path.Combine(root,"B")) && SamePath(first.LocationPath,Path.Combine(root,"A")),form.ActiveHost.LocationPath);
            await Go(form.ActiveHost,Path.Combine(root,"B","Other"));
            Check("pane_native_history",await Travel(form.ActiveHost,0x4000,Path.Combine(root,"B")),form.ActiveHost.LocationPath);
            form.SetPaneIdentity(3,"보존 이름",System.Drawing.Color.CornflowerBlue); Check("settings_saved",form.SavePaneSettings(),ExplorerForm.SettingsPath);
            var splitter=Descendants(form).OfType<SplitContainer>().First(s=>s.Orientation==Orientation.Vertical);
            splitter.SplitterDistance=(int)(splitter.Width*.42);
            double splitRatio=(double)splitter.SplitterDistance/(splitter.Width-splitter.SplitterWidth);
            form.SavePaneSettings();
            using(var restored=new ExplorerForm(null,true))
            {
                restored.Show(); await Task.Delay(150);
                Check("settings_restored_new_instance",restored.PaneCount==4 && restored.Pane(3).PaneName=="보존 이름" && restored.Pane(3).PaneColor.ToArgb()==System.Drawing.Color.CornflowerBlue.ToArgb(),new {count=restored.PaneCount,name=restored.Pane(3).PaneName});
                var restoredSplitter=Descendants(restored).OfType<SplitContainer>().First(s=>s.Orientation==Orientation.Vertical);
                Check("split_ratio_restored",Math.Abs((double)restoredSplitter.SplitterDistance/(restoredSplitter.Width-restoredSplitter.SplitterWidth)-splitRatio)<.05,new {expected=splitRatio,actual=(double)restoredSplitter.SplitterDistance/(restoredSplitter.Width-restoredSplitter.SplitterWidth),width=restoredSplitter.Width});
            }
            string settings=ExplorerForm.SettingsPath;
            string readback=Path.Combine(root,"settings-readback.txt");
            using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--settings-readback \""+settings+"\" \""+readback+"\"") {UseShellExecute=false,CreateNoWindow=true}))
            {
                Check("settings_restored_separate_process",await Until(delegate{return child.HasExited;},5000) && child.ExitCode==0 && File.Exists(readback) && File.ReadAllText(readback)=="4|보존 이름|"+System.Drawing.Color.CornflowerBlue.ToArgb(),"Separate executable process reads only the disposable test settings");
            }
            File.WriteAllText(settings,"{corrupt");
            using(var recovered=new ExplorerForm(null,true)) Check("corrupt_settings_safe_default",recovered.PaneCount==1,"Malformed disposable JSON falls back to one pane");
            form.SavePaneSettings();
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",root);
            Check("settings_io_error_safe",!form.SavePaneSettings() && form.ActiveHost!=null,"Attempted save to disposable fixture directory; application stayed alive");
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",settings);
            Memory("panels_before_40_layout_changes");
            for(int n=0;n<10;n++) {for(int count=1;count<=4;count++) {form.SetPaneCount(count); await Task.Delay(15);}}
            GC.Collect(); GC.WaitForPendingFinalizers(); await Task.Delay(200); Memory("panels_after_40_layout_changes");
            Check("layout_switch_no_browser_recreation",last.ViewWindow()==hwnd && last.ViewCount==views && Enumerable.Range(0,4).All(i=>form.Pane(i).ActiveHost!=null),new {sameWindow=last.ViewWindow()==hwnd,views=last.ViewCount});
            form.SetActivePane(0,true); first.SelectIndex(1,false); await Task.Delay(250); CaptureWindow("분할판_4개_최종_선택");
        }

        static async Task ListFilterChecks(ExplorerHost host, string folder)
        {
            string[] before = Directory.GetFileSystemEntries(folder).OrderBy(p => p).ToArray(); int all = host.ItemCount(false);
            string wanted = Path.GetFileName(before[0]);
            form.HandleShortcut(Keys.Control | Keys.F);
            var focused = Descendants(form).OfType<SearchField>().First();
            Check("search_ctrl_f_focuses_field", focused.Input.Focused, focused.Input.Focused);
            form.SearchQuery = wanted; form.ApplyFilterNow(); await Task.Delay(250);
            Check("search_filters_current_folder", all > 1 && host.ItemCount(false) == 1 && (form.FilterStatus ?? "").Contains("1 / "), new { all = all, shown = host.ItemCount(false), query = wanted, status = form.FilterStatus });
            Check("search_keeps_files", Directory.GetFileSystemEntries(folder).OrderBy(p => p).SequenceEqual(before), before.Length);
            form.ClearSearch();
            Check("search_clear_restores_items", await Until(delegate { return host.ItemCount(false) == all; }, 3000), new { all = all, shown = host.ItemCount(false) });
        }
        static void ClickButton(string name)
        {
            Button button = Descendants(form).OfType<Button>().First(b => b.AccessibleName == name || b.Text == name);
            button.PerformClick();
        }

        static async Task DesignSmoke()
        {
            form.Location = new System.Drawing.Point(30, 30); // Private desktop only; never shown on the user's desktop.
            string demo = Program.CreateDemo();
            // Generated demonstration material only; no company documents or user settings.
            Directory.Move(Path.Combine(demo, "A"), Path.Combine(demo, "01_검토 자료"));
            Directory.Move(Path.Combine(demo, "B"), Path.Combine(demo, "02_설계 도면"));
            Directory.Move(Path.Combine(demo, "Rename"), Path.Combine(demo, "03_참고 자료"));
            File.WriteAllText(Path.Combine(demo, "프로젝트 안내.txt"), "이 폴더와 모든 파일은 UI 검증용으로 생성한 임시 자료입니다.", Encoding.UTF8);
            File.WriteAllText(Path.Combine(demo, "검토 체크리스트.txt"), "도면 목록 확인\r\n검토 의견 정리\r\n", Encoding.UTF8);
            ExplorerHost host = await Add(demo);
            Check("google_material_icons_embedded", MaterialIcons.FontFamilyName == "Material Icons", MaterialIcons.FontFamilyName);
            using (var bitmap = new System.Drawing.Bitmap(24, 24))
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                MaterialIcons.Draw(graphics, "folder", new System.Drawing.Rectangle(0, 0, 24, 24), System.Drawing.Color.White);
                int pixels = 0;
                for (int y = 0; y < 24; y++) for (int x = 0; x < 24; x++) if (bitmap.GetPixel(x, y).A > 0) pixels++;
                Check("google_material_icons_render_pixels", pixels > 40, pixels);
            }
            await Until(delegate { return host.ItemCount(false) == 7; }, 7000);
            form.AddSidebarFolder("work",host.LocationPath,null);
            form.ClientSize = new System.Drawing.Size(1180, 754);
            await Task.Delay(300); form.UpdateState(); CaptureWindow("디자인판_자세히_100");
            ClickButton("아이콘");
            Check("design_native_icon_mode", await Until(delegate { return host.GetViewMode() == 1; }, 2000), host.GetViewMode());
            await Task.Delay(250); host.SelectIndex(0, false); form.UpdateState(); await Task.Delay(300);
            CaptureWindow("디자인판_아이콘_100");
            ClickButton("자세히");
            Check("design_native_details_mode", await Until(delegate { return host.GetViewMode() == 4; }, 2000), host.GetViewMode());
            int before = host.CompleteCount;
            form.HandleShortcut(Keys.Control | Keys.L);
            var address = Descendants(form).OfType<TextBox>().First(c => c.AccessibleName == "폴더 경로");
            Native.SendMessage(address.Handle, 0xC, IntPtr.Zero, Path.Combine(demo, "01_검토 자료"));
            Native.SendMessage(address.Handle, 0x100, new IntPtr((int)Keys.Enter), IntPtr.Zero);
            Check("design_editable_path", await At(host, Path.Combine(demo, "01_검토 자료"), before), host.LocationPath);
            ClickButton("뒤로 (Alt+←)");
            Check("design_back_button", await Until(delegate { return SamePath(host.LocationPath, demo); }, 3000), host.LocationPath);
            ClickButton("앞으로 (Alt+→)");
            Check("design_forward_button", await Until(delegate { return SamePath(host.LocationPath, Path.Combine(demo, "01_검토 자료")); }, 3000), host.LocationPath);
            ClickButton("상위 폴더 (Alt+↑)");
            Check("design_parent_button", await Until(delegate { return SamePath(host.LocationPath, demo); }, 3000), host.LocationPath);
            before = host.CompleteCount;
            form.NavigateAddress(Path.Combine(demo, "01_검토 자료")); await At(host, Path.Combine(demo, "01_검토 자료"), before);
            ClickButton(demo);
            Check("design_clickable_breadcrumb", await Until(delegate { return SamePath(host.LocationPath, demo); }, 3000), host.LocationPath);
            var strip = Descendants(form).OfType<TabStrip>().First();
            Native.SendMessage(strip.Handle, 0x201, new IntPtr(1), new IntPtr((24 << 16) | (strip.Width - 22)));
            Native.SendMessage(strip.Handle, 0x202, IntPtr.Zero, new IntPtr((24 << 16) | (strip.Width - 22)));
            Check("design_new_tab_click", await Until(delegate { return form.Tabs.TabCount == 2 && form.ActiveHost.CompleteCount > 0; }, 3000), form.Tabs.TabCount);
            before = form.ActiveHost.CompleteCount;
            form.NavigateAddress(Path.Combine(demo, "02_설계 도면"));
            await At(form.ActiveHost, Path.Combine(demo, "02_설계 도면"), before);
            form.HandleShortcut(Keys.Control | Keys.Tab);
            Check("design_cycle_tab_shortcut", form.ActiveHost == host, form.Tabs.SelectedIndex);
            await Task.Delay(250); form.UpdateState(); await Task.Delay(100);
            CaptureWindow("디자인판_탭");
            form.HandleShortcut(Keys.Control | Keys.T);
            Check("design_new_tab_shortcut", await Until(delegate { return form.Tabs.TabCount == 3 && form.ActiveHost.CompleteCount > 0; }, 3000), form.Tabs.TabCount);
            var closeBounds = strip.AccessibilityObject.GetChild(2).Bounds;
            var closePoint = strip.PointToClient(new System.Drawing.Point(closeBounds.Right - 16, closeBounds.Top + 24));
            Native.SendMessage(strip.Handle, 0x201, new IntPtr(1), new IntPtr((closePoint.Y << 16) | closePoint.X));
            Native.SendMessage(strip.Handle, 0x202, IntPtr.Zero, new IntPtr((closePoint.Y << 16) | closePoint.X));
            Check("design_close_tab_click", form.Tabs.TabCount == 2, form.Tabs.TabCount);
            form.Tabs.SelectedIndex = 0;
            form.HandleShortcut(Keys.Control | Keys.F4);
            Check("design_close_tab_shortcut", form.Tabs.TabCount == 1, form.Tabs.TabCount);
            host = form.ActiveHost;
            before = host.CompleteCount;
            form.NavigateAddress(demo); await At(host, demo, before);
            // Refresh left the toolbar for the "..." menu; F5 is the contract that stays.
            Check("design_refresh_f5_shortcut", form.HandleShortcut(Keys.F5), "F5 handled");
            await Task.Delay(700); // Let the native refresh finish before testing a new selection.
            await Until(delegate { return host.ItemCount(false) == 7; }, 2000);
            host.SelectIndex(4, false); form.UpdateState();
            Check("design_selection_metadata", await Until(delegate { return form.MetadataText.Contains("수정"); }, 2000), new { name = form.SelectionText, metadata = form.MetadataText });
            // Toolbar search: a name filter over the current folder that hides rows and never touches files.
            await ListFilterChecks(host, demo);
            form.ClientSize = new System.Drawing.Size(800, 620); await Task.Delay(250); CaptureWindow("디자인판_좁은폭_100");
            Check("design_narrow_layout", form.ActiveHost.Width > 400 && form.ActiveHost.Height > 220, new { hostWidth = host.Width, hostHeight = host.Height });
            await PaneHeaderChecks();
            form.ClientSize = new System.Drawing.Size(1180, 754);
            // Synthetic control scaling exercises layout without changing the desktop's display settings.
            form.AutoScaleMode = AutoScaleMode.None;
            var fonts = Descendants(form).Concat(new[] { form }).ToDictionary(c => c, c => c.Font);
            form.Scale(new System.Drawing.SizeF(1.5F, 1.5F));
            foreach (var entry in fonts) entry.Key.Font = new System.Drawing.Font(entry.Value.FontFamily, entry.Value.SizeInPoints * 1.5F, entry.Value.Style);
            form.ClientSize = new System.Drawing.Size(1280, 900); await Task.Delay(300); CaptureWindow("디자인판_배율150_모의");
            Check("design_scaled_layout", host.Width > 650 && host.Height > 300, new { scale = 1.5, synthetic = true, hostWidth = host.Width, hostHeight = host.Height });
            Pending("physical_monitor_dpi", "150% capture uses WinForms control scaling on the private desktop; actual monitor DPI change and per-monitor movement still require acceptance testing. User display settings were not changed.");
        }

        static Task CheckContextMenu(ExplorerHost host)
        {
            object view = null, menuObject = null; IntPtr menu = IntPtr.Zero;
            try
            {
                view = host.View(typeof(IShellView).GUID);
                Guid iid = typeof(IContextMenu).GUID;
                int hr = ((IShellView)view).GetItemObject(1, ref iid, out menuObject);
                Native.Check(hr);
                menu = Native.CreatePopupMenu();
                int populated = ((IContextMenu)menuObject).QueryContextMenu(menu, 0, 1, 0x7FFF, 0);
                Check("native_context_menu_populates", populated >= 0 && Native.GetMenuItemCount(menu) > 0, new { hresult = "0x" + populated.ToString("X8"), topLevelItems = Native.GetMenuItemCount(menu) });
            }
            catch (Exception ex) { Check("native_context_menu_populates", false, ex.Message); }
            finally { if (menu != IntPtr.Zero) Native.DestroyMenu(menu); Native.Release(menuObject); Native.Release(view); }
            return Task.FromResult(0);
        }

        static void CheckDataObject(ExplorerHost host)
        {
            object view = null, data = null;
            try
            {
                view = host.View(typeof(IShellView).GUID);
                Guid iid = typeof(System.Runtime.InteropServices.ComTypes.IDataObject).GUID;
                Native.Check(((IShellView)view).GetItemObject(1, ref iid, out data));
                var format = new System.Runtime.InteropServices.ComTypes.FORMATETC { cfFormat = 15, dwAspect = System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL };
                int hr = ((System.Runtime.InteropServices.ComTypes.IDataObject)data).QueryGetData(ref format);
                Check("shell_dataobject_filedrop", hr == 0, "CF_HDROP QueryGetData HRESULT=0x" + hr.ToString("X8") + "; no drag was performed.");
            }
            catch (Exception ex) { Check("shell_dataobject_filedrop", false, ex.Message); }
            finally { Native.Release(data); Native.Release(view); }
        }

        static IntPtr FindEdit(IntPtr parent)
        {
            IntPtr found = IntPtr.Zero;
            Native.EnumChildWindows(parent, delegate(IntPtr hwnd, IntPtr parameter)
            {
                var name = new StringBuilder(128); Native.GetClassName(hwnd, name, name.Capacity);
                if (name.ToString() == "Edit") { found = hwnd; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        static void WriteResults()
        {
            string stamp = DateTime.Now.ToString("yyMMdd_HHmmss");
            File.WriteAllText(Path.Combine(output, stamp + "_probe.json"), new JavaScriptSerializer().Serialize(result), new UTF8Encoding(false));
            var text = new StringBuilder();
            text.AppendLine("# Windows ExplorerBrowser background probe");
            text.AppendLine(); text.AppendLine("Started: " + result.Started); text.AppendLine("Finished: " + result.Finished);
            text.AppendLine("Fixture only: `" + root + "`"); text.AppendLine();
            text.AppendLine("| Check | Status | Evidence |"); text.AppendLine("| --- | --- | --- |");
            foreach (var check in result.Checks) text.AppendLine("| " + check["name"] + " | " + check["status"] + " | " + new JavaScriptSerializer().Serialize(check["detail"]).Replace("|", "\\|").Replace("\r", "").Replace("\n", " ") + " |");
            text.AppendLine(); text.AppendLine("| Stage | Tabs | Private MB | Working MB | Handles | Threads |"); text.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: |");
            foreach (var m in result.Memory) text.AppendLine(string.Format("| {0} | {1} | {2:F2} | {3:F2} | {4} | {5} |", m["stage"], m["tabCount"], Convert.ToInt64(m["privateBytes"]) / 1048576.0, Convert.ToInt64(m["workingSetBytes"]) / 1048576.0, m["handles"], m["threads"]));
            text.AppendLine(); text.AppendLine("Performance samples (JSON records):");
            foreach (var sample in result.Performance) text.AppendLine("- `" + new JavaScriptSerializer().Serialize(sample) + "`");
            text.AppendLine(); text.AppendLine("Navigation callbacks and stable view HWNDs rule out host-triggered re-navigation during the observed switches. They do not prove zero SMB I/O or zero shell background refresh.");
            File.WriteAllText(Path.Combine(output, stamp + "_probe.md"), text.ToString(), new UTF8Encoding(false));
        }
    }
}
