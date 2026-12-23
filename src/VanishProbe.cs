using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // 열어 둔 폴더가 앱 밖에서 지워지거나 이름이 바뀐 경우. 격리 private desktop, 합성 폴더만 쓴다.
    // 이 probe는 수정 전 코드에서도 컴파일되도록 새 멤버는 리플렉션으로만 건드린다.
    internal static partial class Probe
    {
        delegate bool VxEnumProc(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumWindows(VxEnumProc f, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out UiRect r);

        static volatile bool vxWatch;
        static int vxDialogs;
        static string vxDialogTitle = "", vxDialogShot = "";

        static List<IntPtr> VxDialogWindows(uint pid)
        {
            var list = new List<IntPtr>();
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                if (!IsWindowVisible(h)) return true;
                uint windowPid; Native.GetWindowThreadProcessId(h, out windowPid);
                if (windowPid != pid) return true;
                var cls = new StringBuilder(64); GetClassName(h, cls, 64);
                if (cls.ToString() == "#32770") list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        // F5가 Windows 오류 상자를 띄우면 UI 스레드가 상자가 닫힐 때까지 멈춘다. 별도 스레드가 상자를 기록하고 닫는다.
        static volatile bool vxAutoClose = true;
        static void VxWatchStart(string shotName)
        {
            vxDialogs = 0; vxDialogTitle = ""; vxDialogShot = ""; vxWatch = true; vxAutoClose = true;
            uint pid = (uint)Process.GetCurrentProcess().Id;
            var thread = new Thread(delegate()
            {
                var seen = new HashSet<IntPtr>();
                while (vxWatch)
                {
                    foreach (var h in VxDialogWindows(pid))
                    {
                        if (seen.Add(h))
                        {
                            vxDialogs++;
                            var title = new StringBuilder(256); GetWindowText(h, title, 256); vxDialogTitle = title.ToString();
                            try
                            {
                                UiRect r; GetWindowRect(h, out r); int w = Math.Max(1, r.Right - r.Left), hh = Math.Max(1, r.Bottom - r.Top);
                                string file = Path.Combine(output, DateTime.Today.ToString("yyMMdd") + "_" + uiRoundPrefix + shotName + ".png");
                                using (var bm = new Bitmap(w, hh)) using (var g = Graphics.FromImage(bm))
                                { IntPtr dc = g.GetHdc(); try { Native.PrintWindow(h, dc, 2); } finally { g.ReleaseHdc(dc); } bm.Save(file, ImageFormat.Png); vxDialogShot = file; }
                            }
                            catch (Exception) { }
                        }
                        if (vxAutoClose) { Thread.Sleep(200); PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
                    }
                    Thread.Sleep(60);
                }
            }) { IsBackground = true };
            thread.Start();
        }
        static void VxWatchStop() { vxWatch = false; }

        static void VxSet(string type, string field, object value)
        {
            var t = typeof(Probe).Assembly.GetType("ProjectExplorer." + type);
            var f = t == null ? null : t.GetField(field, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (f != null) f.SetValue(null, value);
        }
        static string VxStatus() { var c = (Control)typeof(ExplorerForm).GetField("status", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form); return c.Text; }
        static bool VxNotice(string text) { return text.Contains("없어져") && text.Contains("상위 폴더"); }
        static void VxKey(Keys key) { form.BeginInvoke((MethodInvoker)delegate { form.HandleShortcut(key); }); }
        static string[] VxTree(string tag)
        {
            string top = Path.Combine(root, "van_" + tag), mid = Path.Combine(top, "mid"), leaf = Path.Combine(mid, "leaf");
            Directory.CreateDirectory(leaf);
            File.WriteAllText(Path.Combine(leaf, "a.txt"), "x"); File.WriteAllText(Path.Combine(mid, "m.txt"), "x"); File.WriteAllText(Path.Combine(top, "t.txt"), "x");
            return new[] { top, mid, leaf };
        }
        static async Task<bool> VxAt(ExplorerHost h, string path, int ms)
        { return await Until(delegate { return h.CanInteract && SamePath(h.LocationPath, path); }, ms); }
        static string VxState(ExplorerHost h)
        { return "folder=" + h.LocationPath + " usable=" + h.CanInteract + " busy=" + h.IsBusy + " load=" + (h.LoadStatus ?? "").Replace("\r\n", " | ") + " status='" + VxStatus() + "' dialogs=" + vxDialogs + (vxDialogTitle.Length > 0 ? "(" + vxDialogTitle + ")" : ""); }
        static async Task<string> VxDescribe(string path)
        {
            var t = typeof(Probe).Assembly.GetType("ProjectExplorer.FolderGuard");
            var m = t == null ? null : t.GetMethod("Describe", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null) return "missing-api";
            return await (Task<string>)m.Invoke(null, new object[] { path });
        }

        // action: "f5" | "up" | "back" | "forward" | "none"(주기 확인만)
        static async Task VxDeleteAndAct(string label, ExplorerHost host, string expectFolder, Action vanish, string action, int wait)
        {
            VxWatchStart("오류상자_" + label);
            vanish();
            if (action != "none") await Task.Delay(250);
            if (action == "f5") VxKey(Keys.F5);
            else if (action == "up") VxKey(Keys.Alt | Keys.Up);
            else if (action == "back") VxKey(Keys.Alt | Keys.Left);
            else if (action == "forward") VxKey(Keys.Alt | Keys.Right);
            bool landed = await VxAt(host, expectFolder, wait);
            await Task.Delay(500);
            VxWatchStop();
            bool notice = VxNotice(VxStatus());
            Check("vanish_" + label + "_moved_to_nearest_ancestor", landed && SamePath(host.LocationPath, expectFolder), VxState(host));
            Check("vanish_" + label + "_no_windows_error_box", vxDialogs == 0, "dialogs=" + vxDialogs + " title=" + vxDialogTitle);
            Check("vanish_" + label + "_notice_shown", notice, VxState(host));
            Check("vanish_" + label + "_panel_usable", host.CanInteract && host.ItemCount(false) >= 1, "items=" + SafeCount(host) + " " + VxState(host));
        }
        static int SafeCount(ExplorerHost h) { try { return h.ItemCount(false); } catch (Exception) { return -1; } }

        static async Task VanishSmoke(string[] args)
        {
            form.Location = new Point(30, 30); form.Size = new Size(1180, 754);
            string tag = Value(args, "--vanish-tag"); uiRoundPrefix = string.IsNullOrEmpty(tag) ? "" : tag + "_";
            VxSet("ExplorerHost", "VanishPolling", false);
            VxSet("FolderGuard", "TestDelayMs", 0);
            VxSet("FolderGuard", "TestUnreachablePrefix", "");

            // 1) F5 — 다크/라이트 두 테마, 전후 캡처.
            foreach (string theme in new[] { "dark", "light" })
            {
                form.SetAppTheme(theme); await Task.Delay(300);
                var t = VxTree("f5_" + theme); var host = await Add(t[2]); await Task.Delay(400);
                form.Refresh(); UiShot(form.Handle, form.Width, form.Height, "F5_" + theme + "_1_삭제전");
                await VxDeleteAndAct("f5_" + theme, host, t[1], delegate { Directory.Delete(t[2], true); }, "f5", 9000);
                form.Refresh(); UiShot(form.Handle, form.Width, form.Height, "F5_" + theme + "_2_삭제후F5");
                if (theme == "dark")
                {
                    // 같은 폴더를 다시 만들어 열면 열린다 (수정 전: 0x800700AA류 실패가 남는지도 함께 본다).
                    Directory.CreateDirectory(t[2]); File.WriteAllText(Path.Combine(t[2], "a.txt"), "x");
                    int before = host.CompleteCount; host.Navigate(t[2]);
                    bool reopened = await VxAt(host, t[2], 7000);
                    Check("vanish_f5_recreated_folder_opens", reopened && string.IsNullOrEmpty(host.LoadStatus), VxState(host));
                    Check("vanish_notice_cleared_after_next_navigation", !VxNotice(VxStatus()), VxState(host));
                }
                form.CloseTab(host.Parent as TabPage);
            }
            form.SetAppTheme("dark"); await Task.Delay(200);

            // 1b) 파일 검색 필터가 켜진 채 폴더가 사라지면 상위 폴더가 필터에 걸러지지 않고, 안내도 상태 줄에 보인다.
            foreach (string how in new[] { "f5", "poll" })
            {
                var t = VxTree("filter_" + how); var host = await Add(t[2]); await Task.Delay(400);
                form.SearchQuery = "a"; form.ApplyFilterNow(); await Task.Delay(500);
                bool filtered = form.SearchQuery == "a";
                if (how == "poll") VxSet("ExplorerHost", "VanishPolling", true);
                await VxDeleteAndAct("filter_" + how, host, t[1], delegate { Directory.Delete(t[2], true); }, how == "f5" ? "f5" : "none", 9000);
                VxSet("ExplorerHost", "VanishPolling", false);
                await Task.Delay(400);
                Check("vanish_filter_" + how + "_search_box_cleared", filtered && form.SearchQuery == "", "query='" + form.SearchQuery + "' " + VxState(host));
                Check("vanish_filter_" + how + "_ancestor_shown_unfiltered", host.ItemCount(false) >= 1, "items=" + SafeCount(host) + " " + VxState(host));
                form.SearchQuery = ""; form.CloseTab(host.Parent as TabPage);
            }

            // 2) Alt+↑ — 지운 뒤 패널이 계속 쓸 수 있어야 하고, 같은 폴더를 다시 만들어 열면 열려야 한다.
            {
                var t = VxTree("up"); var host = await Add(t[2]); await Task.Delay(400);
                await VxDeleteAndAct("alt_up", host, t[1], delegate { Directory.Delete(t[2], true); }, "up", 9000);
                Directory.CreateDirectory(t[2]); File.WriteAllText(Path.Combine(t[2], "a.txt"), "x");
                host.Navigate(t[2]);
                bool reopened = await VxAt(host, t[2], 7000);
                Check("vanish_alt_up_recreated_folder_opens", reopened && string.IsNullOrEmpty(host.LoadStatus), VxState(host) + " hr=0x" + host.LastNavigationHr.ToString("X8"));
                form.CloseTab(host.Parent as TabPage);
                // 부모까지 함께 사라진 경우: 수정 전에는 Shell의 상위 이동이 끝나지 않아 뷰가 usable=False로 남는다.
                var m = VxTree("up_multi"); host = await Add(m[2]); await Task.Delay(400);
                await VxDeleteAndAct("alt_up_multi", host, m[0], delegate { Directory.Delete(m[1], true); }, "up", 9000);
                Directory.CreateDirectory(m[2]); File.WriteAllText(Path.Combine(m[2], "a.txt"), "x");
                host.Navigate(m[2]);
                reopened = await VxAt(host, m[2], 7000);
                Check("vanish_alt_up_multi_recreated_folder_opens", reopened && string.IsNullOrEmpty(host.LoadStatus), VxState(host) + " hr=0x" + host.LastNavigationHr.ToString("X8"));
                form.CloseTab(host.Parent as TabPage);
            }

            // 3) 뒤로 — 현재 폴더가 사라진 경우, 가려던 폴더가 사라진 경우.
            {
                var t = VxTree("back"); var host = await Add(t[1]); await Go(host, t[2]); await Task.Delay(300);
                await VxDeleteAndAct("back_current_gone", host, t[1], delegate { Directory.Delete(t[2], true); }, "back", 9000);
                form.CloseTab(host.Parent as TabPage);
                var u = VxTree("back2"); string other = Path.Combine(u[0], "other"); Directory.CreateDirectory(other); File.WriteAllText(Path.Combine(other, "o.txt"), "x");
                host = await Add(u[2]); await Go(host, other); await Task.Delay(300);
                await VxDeleteAndAct("back_target_gone", host, u[1], delegate { Directory.Delete(u[2], true); }, "back", 9000);
                form.CloseTab(host.Parent as TabPage);
            }

            // 4) 이름 변경 / 여러 단계 상위까지 함께 삭제.
            {
                var t = VxTree("rename"); var host = await Add(t[2]); await Task.Delay(400);
                string renamed = t[2] + "_renamed"; bool movedOk = true; string why = "";
                await VxDeleteAndAct("rename", host, t[1], delegate { try { Directory.Move(t[2], renamed); } catch (Exception ex) { movedOk = false; why = ex.Message; } }, "f5", 9000);
                Check("vanish_rename_fixture_renamed", movedOk, why);
                form.CloseTab(host.Parent as TabPage);
                var m = VxTree("multi"); host = await Add(m[2]); await Task.Delay(400);
                await VxDeleteAndAct("multi_level", host, m[0], delegate { Directory.Delete(m[1], true); }, "f5", 9000);
                form.CloseTab(host.Parent as TabPage);
            }

            // 5) 주기 확인: 키를 누르지 않아도 알아챈다. 활성이 아닌 탭·패널도.
            {
                VxSet("ExplorerHost", "VanishPolling", true);
                var t = VxTree("poll"); var host = await Add(t[2]); await Task.Delay(400);
                await VxDeleteAndAct("passive_active_tab", host, t[1], delegate { Directory.Delete(t[2], true); }, "none", 12000);
                form.CloseTab(host.Parent as TabPage);

                var a = VxTree("tab_a"); var b = VxTree("tab_b");
                var hostA = await Add(a[2]); var hostB = await Add(b[2]); await Task.Delay(400);
                form.UpdateState(); string beforeStatus = VxStatus();
                Directory.Delete(a[2], true);
                bool moved = await VxAt(hostA, a[1], 12000);
                await Task.Delay(700);
                Check("vanish_inactive_tab_moved", moved, VxState(hostA));
                Check("vanish_inactive_tab_active_tab_untouched", hostB.CanInteract && SamePath(hostB.LocationPath, b[2]) && !VxNotice(VxStatus()), VxState(hostB));
                form.Tabs.SelectedTab = hostA.Parent as TabPage; await Task.Delay(900);
                Check("vanish_inactive_tab_notice_on_activation", VxNotice(VxStatus()), VxState(hostA));
                form.CloseTab(hostA.Parent as TabPage); form.CloseTab(hostB.Parent as TabPage);

                form.SetPaneCount(2); form.SetActivePane(1, false);
                var p = VxTree("pane"); var hostP = await Add(p[2]); form.SetActivePane(0, false); await Task.Delay(500);
                var hostActive = form.ActiveHost;
                Directory.Delete(p[2], true);
                bool paneMoved = await VxAt(hostP, p[1], 12000);
                Check("vanish_inactive_pane_moved", paneMoved, VxState(hostP));
                Check("vanish_inactive_pane_active_pane_untouched", hostActive == null || !VxNotice(VxStatus()), "status='" + VxStatus() + "'");
                form.SetActivePane(1, false); await Task.Delay(900);
                Check("vanish_inactive_pane_notice_on_activation", VxNotice(VxStatus()), "status='" + VxStatus() + "'");
                form.SetActivePane(0, false); form.SetPaneCount(1);
                VxSet("ExplorerHost", "VanishPolling", false);
            }

            // 6) 확인 도중 다른 곳으로 이동했거나 탭을 닫았으면 결과를 버린다.
            {
                VxSet("FolderGuard", "TestDelayMs", 1800);
                var t = VxTree("late"); string other = Path.Combine(t[0], "other"); Directory.CreateDirectory(other); File.WriteAllText(Path.Combine(other, "o.txt"), "x");
                var host = await Add(t[2]); await Task.Delay(400);
                VxWatchStart("오류상자_late");
                Directory.Delete(t[2], true); await Task.Delay(250); VxKey(Keys.F5); await Task.Delay(300);
                // 막힌 UI는 한 번에 1초 넘게 멈춘다(검사 지연 1.8초). 타이머 해상도(약 15.6ms)가 틱 수를 29~40으로 흔들므로 틱 수가 아니라 가장 긴 멈춤으로 본다.
                int ticks = 0; long worstGap = 0, lastTick = 0; var pulse = Stopwatch.StartNew(); while (pulse.ElapsedMilliseconds < 900) { await Task.Delay(15); ticks++; long now = pulse.ElapsedMilliseconds; worstGap = Math.Max(worstGap, now - lastTick); lastTick = now; }
                Check("vanish_ui_not_blocked_during_check", ticks > 10 && worstGap < 300, "ticks=" + ticks + " worstGapMs=" + worstGap + " in 900ms dialogs=" + vxDialogs);
                host.Navigate(other); bool there = await VxAt(host, other, 7000); await Task.Delay(2600);
                VxWatchStop();
                Check("vanish_late_result_discarded_after_navigation", there && SamePath(host.LocationPath, other) && host.CanInteract && !VxNotice(VxStatus()), VxState(host));
                form.CloseTab(host.Parent as TabPage);

                var u = VxTree("late2"); var host2 = await Add(u[2]); var keep = await Add(u[1]); await Task.Delay(400);
                var page2 = host2.Parent as TabPage; form.Tabs.SelectedTab = page2; await Task.Delay(200);
                VxWatchStart("오류상자_late2");
                Directory.Delete(u[2], true); await Task.Delay(250); VxKey(Keys.F5); await Task.Delay(300);
                form.CloseTab(page2); await Task.Delay(2800);
                VxWatchStop();
                Check("vanish_late_result_discarded_after_tab_closed", !host2.IsHandleCreated || host2.IsDisposed, "disposed=" + host2.IsDisposed);
                Check("vanish_late_tab_closed_other_tab_untouched", keep.CanInteract && SamePath(keep.LocationPath, u[1]), VxState(keep));
                form.CloseTab(keep.Parent as TabPage);
                VxSet("FolderGuard", "TestDelayMs", 0);
            }

            // 7) 루트에 닿지 않으면 옮기지 않고 오류 판을 유지한다. 다시 연결되면 F5로 그 폴더가 열린다.
            {
                var t = VxTree("net"); var host = await Add(t[2]); await Task.Delay(400);
                VxSet("FolderGuard", "TestUnreachablePrefix", t[0]);
                VxWatchStart("오류상자_net");
                Directory.Delete(t[2], true); await Task.Delay(250); VxKey(Keys.F5);
                await Until(delegate { return !host.CanInteract && !string.IsNullOrEmpty(host.LoadStatus); }, 9000); await Task.Delay(500);
                VxWatchStop();
                Check("vanish_unreachable_root_keeps_error_panel", SamePath(host.LocationPath, t[2]) && !host.CanInteract && !string.IsNullOrEmpty(host.LoadStatus) && vxDialogs == 0, VxState(host));
                Check("vanish_unreachable_root_no_move_notice", !VxNotice(VxStatus()), "status='" + VxStatus() + "'");
                form.Refresh(); UiShot(form.Handle, form.Width, form.Height, "연결끊김_오류판유지");
                Directory.CreateDirectory(t[2]); File.WriteAllText(Path.Combine(t[2], "a.txt"), "x");
                VxSet("FolderGuard", "TestUnreachablePrefix", "");
                VxKey(Keys.F5);
                bool back = await VxAt(host, t[2], 9000);
                await Until(delegate { return host.ItemCount(false) >= 1; }, 4000);
                Check("vanish_reconnected_f5_opens_same_folder", back && string.IsNullOrEmpty(host.LoadStatus) && host.ItemCount(false) >= 1, "items=" + SafeCount(host) + " " + VxState(host));
                form.CloseTab(host.Parent as TabPage);
                // 진짜 닿지 않는 위치: 없는 드라이브, 없는 공유.
                string unused = "Z";
                foreach (char c in "ZYXWVUTSRQPONM") { if (!Directory.Exists(c + ":\\")) { unused = c.ToString(); break; } }
                string d1 = await VxDescribe(unused + ":\\a\\b\\c"), d2 = await VxDescribe("\\\\localhost\\copypara_no_such_share$\\a\\b");
                Check("vanish_guard_missing_drive_is_unreachable", d1 == "unreachable", d1);
                Check("vanish_guard_missing_share_is_unreachable", d2 == "unreachable" || d2 == "unknown", d2);
            }

            // 8) 가상 위치와 정상 폴더, 권한이 없는 폴더는 건드리지 않는다.
            {
                var t = VxTree("virt"); var host = await Add(t[2]); await Task.Delay(400);
                foreach (string virt in new[] { "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", "shell:Desktop" })
                {
                    int before = host.CompleteCount; host.Navigate(virt);
                    bool open = await Until(delegate { return host.CompleteCount > before && host.CanInteract; }, 9000);
                    string at = host.LocationPath; VxKey(Keys.F5); await Task.Delay(1800);
                    Check("vanish_virtual_" + (virt.StartsWith("::") ? "thispc" : "desktop") + "_f5_untouched", open && host.CanInteract && SamePath(host.LocationPath, at) && !VxNotice(VxStatus()), VxState(host));
                }
                await Go(host, t[2]); VxKey(Keys.F5); await Task.Delay(1500);
                Check("vanish_normal_folder_f5_untouched", host.CanInteract && SamePath(host.LocationPath, t[2]) && !VxNotice(VxStatus()) && host.ItemCount(false) >= 1, VxState(host));
                // 권한이 없는 폴더는 "없어짐"이 아니다: 열어 둔 폴더에 읽기 거부를 걸고 F5를 눌러도 그대로 있어야 한다.
                string locked = Path.Combine(t[0], "locked"); Directory.CreateDirectory(locked); File.WriteAllText(Path.Combine(locked, "l.txt"), "x");
                await Go(host, locked); await Task.Delay(300);
                var me = System.Security.Principal.WindowsIdentity.GetCurrent().User;
                var rule = new System.Security.AccessControl.FileSystemAccessRule(me, System.Security.AccessControl.FileSystemRights.ListDirectory | System.Security.AccessControl.FileSystemRights.ReadData, System.Security.AccessControl.AccessControlType.Deny);
                var info = new DirectoryInfo(locked); var acl = info.GetAccessControl(); acl.AddAccessRule(rule); info.SetAccessControl(acl);
                string deniedState = "";
                try
                {
                    deniedState = await VxDescribe(locked);
                    VxWatchStart("오류상자_denied"); VxKey(Keys.F5); await Task.Delay(2000); VxWatchStop();
                    Check("vanish_permission_denied_folder_not_treated_as_gone", deniedState == "present" && SamePath(host.LocationPath, locked) && !VxNotice(VxStatus()), "describe=" + deniedState + " " + VxState(host));
                }
                finally { acl = info.GetAccessControl(); acl.RemoveAccessRule(rule); info.SetAccessControl(acl); }
                Check("vanish_guard_local_nested_missing", (await VxDescribe(Path.Combine(t[2], "nope", "deeper"))) == "gone:" + t[2], await VxDescribe(Path.Combine(t[2], "nope", "deeper")));
                form.CloseTab(host.Parent as TabPage);
            }

            // 9) 막힌 브라우저(0x800700AA): 부모까지 사라진 폴더에서 호스트의 상위 이동. 수정 전에는 Windows 오류 상자가
            //    닫히지 않은 채 Shell 이동이 '진행 중'으로 남아, 다시 만든 폴더 열기가 ERROR_BUSY로 실패한다.
            {
                VxSet("ExplorerHost", "VanishPolling", false);
                var t = VxTree("busy"); var host = await Add(t[2]); await Task.Delay(400);
                Directory.Delete(t[1], true); await Task.Delay(300);
                VxWatchStart("오류상자_busy"); vxAutoClose = false;
                host.Travel(0x2000); await Task.Delay(3000);
                Check("vanish_host_travel_no_error_box", vxDialogs == 0, "dialogs=" + vxDialogs + " " + vxDialogTitle);
                Check("vanish_host_travel_moved_and_usable", host.CanInteract && SamePath(host.LocationPath, t[0]), VxState(host));
                Directory.CreateDirectory(t[2]); File.WriteAllText(Path.Combine(t[2], "a.txt"), "x");
                host.Navigate(t[2]);
                bool opened = await VxAt(host, t[2], 6000);
                Check("vanish_recreated_folder_opens_without_0x800700AA", opened && string.IsNullOrEmpty(host.LoadStatus) && !(host.LoadStatus ?? "").Contains("800700AA"), VxState(host) + " hr=0x" + host.LastNavigationHr.ToString("X8"));
                bool busyStuck = !opened;
                vxAutoClose = true; await Task.Delay(1500);
                host.Navigate(t[2]); bool afterClose = await VxAt(host, t[2], 7000);
                Check("vanish_diag_navigation_after_dialog_dismissed", afterClose, "stuckWhileDialogOpen=" + busyStuck + " " + VxState(host));
                VxWatchStop();
                form.CloseTab(host.Parent as TabPage);
            }
        }
    }
}
