using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal enum FolderState { Present, Gone, Unreachable, Unknown }

    internal sealed class FolderVerdict
    {
        internal FolderState State;
        internal string Ancestor;
    }

    // 열어 둔 폴더가 앱 밖에서 지워지거나 이름이 바뀌었는지 UI 스레드 밖에서 확인한다.
    // 끊긴 공유 경로의 존재 확인은 수십 초가 걸릴 수 있으므로 호출한 쪽은 결과를 기다리는 동안 계속 움직인다.
    internal static class FolderGuard
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFileAttributesW(string path);
        internal static int TestDelayMs = 0;
        internal static string TestUnreachablePrefix = "";
        const int CheckTimeoutMs = 10000, SlotWaitMs = 3000;
        static readonly SemaphoreSlim slots = new SemaphoreSlim(4);

        // 드라이브 글자 경로와 UNC 경로만 파일 시스템 위치로 본다. shell:, ::{GUID} 같은 가상 위치는 대상이 아니다.
        internal static bool IsFileSystemPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 3) return false;
            if (path.StartsWith("\\\\?\\") || path.StartsWith("\\\\.\\")) return false;
            if (path.StartsWith("\\\\")) return path.Length > 2 && path[2] != '\\';
            return char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\';
        }

        // "없음"으로 볼 수 있는 오류는 이것뿐이다. 권한 없음·공유 위반 같은 오류는 폴더가 있다는 뜻이다.
        static bool IsMissing(int error) { return error == 2 || error == 3 || error == 267 || error == 123 || error == 161; }
        static bool IsNetworkDown(int error)
        {
            switch (error)
            {
                case 21: case 53: case 55: case 59: case 64: case 65: case 67: case 1167: case 1203: case 1222: case 1231: case 1232: case 1233: case 1326: case 2250: return true;
                default: return false;
            }
        }
        // 1 = 폴더가 있음, 0 = 없음, -1 = 연결 문제, 2 = 있지만 확인할 수 없음(권한 등)
        static int Probe(string path)
        {
            uint attributes = GetFileAttributesW(path);
            if (attributes != 0xFFFFFFFF) return (attributes & 0x10) != 0 ? 1 : 0;
            int error = Marshal.GetLastWin32Error();
            if (IsMissing(error)) return 0;
            if (IsNetworkDown(error)) return -1;
            return 2;
        }
        static string Parent(string path)
        {
            try { return Path.GetDirectoryName(path.TrimEnd('\\')); } catch (ArgumentException) { return null; }
        }
        static FolderVerdict Evaluate(string path)
        {
            if (TestDelayMs > 0) Thread.Sleep(TestDelayMs);
            if (!string.IsNullOrEmpty(TestUnreachablePrefix) && path.StartsWith(TestUnreachablePrefix, StringComparison.OrdinalIgnoreCase)) return new FolderVerdict { State = FolderState.Unreachable };
            int own = Probe(path);
            if (own == 1) return new FolderVerdict { State = FolderState.Present };
            if (own == -1) return new FolderVerdict { State = FolderState.Unreachable };
            if (own == 2) return new FolderVerdict { State = FolderState.Present };
            // 폴더가 없다. 남아 있는 가장 가까운 상위 폴더를 찾는다. 루트(드라이브·공유)까지 닿지 않으면 연결 문제로 본다.
            string current = path;
            while (true)
            {
                string parent = Parent(current);
                if (string.IsNullOrEmpty(parent) || parent.Length < 3) return new FolderVerdict { State = FolderState.Unreachable };
                if (parent.Length == 2 && parent[1] == ':') parent += "\\";
                int state = Probe(parent);
                if (state == 1) return new FolderVerdict { State = FolderState.Gone, Ancestor = parent };
                if (state == -1) return new FolderVerdict { State = FolderState.Unreachable };
                current = parent;
            }
        }

        internal static async Task<FolderVerdict> Check(string path)
        {
            if (!IsFileSystemPath(path)) return new FolderVerdict { State = FolderState.Present };
            if (!await slots.WaitAsync(SlotWaitMs)) return new FolderVerdict { State = FolderState.Unknown };
            Task<FolderVerdict> work;
            try { work = Task.Run(delegate { return Evaluate(path); }); }
            catch { slots.Release(); throw; }
            var released = work.ContinueWith(delegate(Task<FolderVerdict> t) { slots.Release(); var ignored = t.Exception; }, TaskScheduler.Default);
            Task done = await Task.WhenAny(work, Task.Delay(CheckTimeoutMs));
            if (done != work) return new FolderVerdict { State = FolderState.Unreachable };
            return await work;
        }

        // 시험용: present | gone:<가까운 상위 폴더> | unreachable | unknown
        internal static async Task<string> Describe(string path)
        {
            var verdict = await Check(path);
            switch (verdict.State)
            {
                case FolderState.Present: return "present";
                case FolderState.Gone: return "gone:" + verdict.Ancestor;
                case FolderState.Unreachable: return "unreachable";
                default: return "unknown";
            }
        }
    }

    public sealed partial class ExplorerHost
    {
        internal const string VanishText = "폴더가 없어져 상위 폴더로 이동했습니다";
        internal static bool VanishPolling = true;
        internal string PendingNotice, VanishAt;
        static readonly Stopwatch Clock = Stopwatch.StartNew();
        int guardStamp;
        string announcePath;
        bool vanishChecking, refreshOnOpen;
        long nextVanishCheck;

        // 열려 있던 파일 시스템 폴더면 그 경로. 가상 위치·아직 열린 적 없는 경로·불러오는 중이면 null(기존 동작 유지).
        string VanishCandidate()
        {
            if (!initialized || stopping || Disposing || IsDisposed || ClosingOwner || CompleteCount == 0 || RestoreSnapshot != null) return null;
            bool healthy = CanInteract;
            bool failedAfterOpen = !IsBusy && !string.IsNullOrEmpty(LoadStatus) && string.Equals((LocationPath ?? "").TrimEnd('\\'), (requestedPath ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            if (!healthy && !failedAfterOpen) return null;
            return FolderGuard.IsFileSystemPath(LocationPath) ? LocationPath : null;
        }

        bool GuardStale(int stamp, int generation, int pending, int complete)
        {
            return stopping || Disposing || IsDisposed || ClosingOwner || stamp != guardStamp || generation != navigationGeneration || pending != PendingCount || complete != CompleteCount;
        }

        // 폴더를 확인한 뒤 proceed(그대로 진행)·상위 폴더로 이동·연결 오류 판 중 하나를 한다.
        // 확인이 끝났을 때 사용자가 이미 다른 곳으로 이동했거나 탭이 닫혔으면 결과를 버린다.
        async void VerifyThen(string path, string target, Action proceed)
        {
            int stamp = ++guardStamp, generation = navigationGeneration, pending = PendingCount, complete = CompleteCount;
            FolderVerdict own = null, next = null;
            try
            {
                own = await FolderGuard.Check(path);
                if (own.State == FolderState.Present && !string.IsNullOrEmpty(target) && !string.Equals(target, path, StringComparison.OrdinalIgnoreCase)) next = await FolderGuard.Check(target);
            }
            catch (Exception) { own = null; }
            if (GuardStale(stamp, generation, pending, complete)) return;
            try
            {
                if (own != null && own.State == FolderState.Gone) { MoveToAncestor(own.Ancestor); return; }
                if (own != null && own.State == FolderState.Unreachable) { ShowUnreachable(path); return; }
                if (next != null && next.State == FolderState.Gone) { MoveToAncestor(next.Ancestor); return; }
                if (proceed != null) proceed();
            }
            catch (Exception ex) { AppFileCommands.Notice(this, "폴더를 새로 고치지 못했습니다 · " + ex.Message); }
        }

        void MoveToAncestor(string ancestor)
        {
            announcePath = ancestor;
            BeginNavigation(ancestor);
        }

        // 루트까지 닿지 않는다: 옮기지 않고 기존 오류 판을 유지한다. 다시 연결되면 F5(다시 시도)가 그 폴더를 연다.
        void ShowUnreachable(string path)
        {
            requestedPath = path;
            ShowLoadMessage("폴더에 연결할 수 없습니다.\r\n" + path + "\r\n연결이 돌아오면 F5 또는 '다시 시도'로 이 폴더를 다시 엽니다.", true);
            Changed();
        }

        void AnnounceVanished()
        {
            VanishAt = LocationPath;
            var owner = AppFileCommands.Owner(this);
            if (owner == null) { AppFileCommands.Notice(this, VanishText); return; }
            if (owner.ActiveHost == this) owner.ActionNotice(VanishText); else PendingNotice = VanishText;
        }
        void CheckAnnounce()
        {
            RefreshAfterReopen();
            string expected = announcePath;
            announcePath = null;
            if (expected != null && string.Equals(expected.TrimEnd('\\'), (LocationPath ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) AnnounceVanished();
        }

        // F5: 폴더가 사라졌으면 Windows 오류 상자를 띄우기 전에 상위 폴더로 옮긴다.
        internal void RefreshOrRetry()
        {
            string path = VanishCandidate();
            if (path == null) { if (!CanInteract) RetryNavigation(); else RefreshView(); return; }
            VerifyThen(path, null, delegate { if (!CanInteract) RetryNavigation(); else RefreshView(); });
        }

        // 연결 오류 판에서 같은 폴더를 다시 열면 Shell이 예전 뷰(0개)를 그대로 쓰므로, 열린 직후 한 번 새로 고친다.
        void MarkReopen() { if (CompleteCount > 0 && string.Equals((LocationPath ?? "").TrimEnd('\\'), (requestedPath ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) refreshOnOpen = true; }
        void RefreshAfterReopen()
        {
            if (!refreshOnOpen) return;
            refreshOnOpen = false;
            if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { try { if (CanInteract) RefreshView(); } catch (COMException) { } });
        }

        internal int GuardedTravel(uint flags)
        {
            string path = VanishCandidate();
            if (path == null) return StartNativeTravel(flags);
            VerifyThen(path, TravelTarget(flags), delegate
            {
                int hr = StartNativeTravel(flags);
                if (hr < 0) AppFileCommands.Notice(this, "이동할 기록이 없거나 위치를 열 수 없습니다. (0x" + hr.ToString("X8") + ")");
            });
            return 0;
        }

        string TravelTarget(uint flags)
        {
            if (flags != 0x4000 && flags != 0x8000) return null;
            int next = travelIndex + (flags == 0x4000 ? -1 : 1);
            return next >= 0 && next < travelPaths.Count ? travelPaths[next] : null;
        }

        // 주기 확인: 키를 누르지 않아도 열린 폴더가 사라진 것을 알아챈다. 활성이 아닌 패널·탭도 대상이다.
        internal void WatchVanish()
        {
            if (!VanishPolling || vanishChecking || Clock.ElapsedMilliseconds < nextVanishCheck) return;
            string path = VanishCandidate();
            if (path == null || !CanInteract || ShellCallLifetime.Depth > 0) return;
            vanishChecking = true;
            nextVanishCheck = Clock.ElapsedMilliseconds + (FolderParser.Network(path) ? 20000 : 1500);
            WatchVanishAsync(path);
        }
        async void WatchVanishAsync(string path)
        {
            try { await VerifyQuietly(path); }
            finally { vanishChecking = false; }
        }
        async Task VerifyQuietly(string path)
        {
            // 주기 확인은 사용자가 시작한 확인(F5·이동)을 무효로 만들지 않도록 번호를 올리지 않는다.
            int stamp = guardStamp, generation = navigationGeneration, pending = PendingCount, complete = CompleteCount;
            FolderVerdict verdict;
            try { verdict = await FolderGuard.Check(path); } catch (Exception) { return; }
            if (GuardStale(stamp, generation, pending, complete)) return;
            // 연결 문제는 조용히 둔다. 사용자가 F5를 누르면 오류 판이 안내한다.
            if (verdict.State == FolderState.Gone) MoveToAncestor(verdict.Ancestor);
        }
    }

}
