using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // Captures the chrome in fixed states on a private desktop with synthetic folders only.
    // Uses APIs that also exist before the design refresh, so one file gives before/after pairs:
    //   csc /main:ProjectExplorer.DesignCapture <app sources> tests\DesignCapture.cs
    //   DesignCapture.exe --isolated --out <folder> --label after
    internal static class DesignCapture
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
        static ExplorerForm form; static string output, label;

        static string Value(string[] args, string key) { int n = Array.IndexOf(args, key); return n >= 0 && n + 1 < args.Length ? args[n + 1] : null; }

        static void Capture(string name)
        {
            using (var bitmap = new Bitmap(form.Width, form.Height)) using (var g = Graphics.FromImage(bitmap))
            {
                IntPtr dc = g.GetHdc(); bool ok; try { ok = PrintWindow(form.Handle, dc, 2); } finally { g.ReleaseHdc(dc); }
                if (ok) bitmap.Save(Path.Combine(output, DateTime.Now.ToString("yyMMdd") + "_CopyPara_" + label + "_" + name + ".png"), ImageFormat.Png);
            }
        }

        static async Task Settle(int count)
        {
            int active = form.ActivePaneIndex;
            for (int i = 0; i < count; i++)
            {
                form.SetActivePane(i, false);
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 6000) { var h = form.Pane(i).ActiveHost; if (h != null && !h.IsBusy && h.CompleteCount > 0) break; await Task.Delay(20); }
            }
            form.SetActivePane(0, true); await Task.Delay(900);
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Contains("--isolated")) return IsolatedRunner.Run(args);
            if (!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_")) return 2;
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            output = Path.GetFullPath(Value(args, "--out")); label = Value(args, "--label") ?? "run"; Directory.CreateDirectory(output);
            string root = Path.Combine(Path.GetTempPath(), "ProjectExplorerDesignCapture", Guid.NewGuid().ToString("N"));
            var folders = new[] { "패널1_검토 자료", "패널2_설계 도면", "패널3_참고 자료", "패널4_납품 목록" }.Select(n => Path.Combine(root, n)).ToArray();
            string[] kinds = { "착수보고서", "현황 조사표", "회의 자료", "검토 의견", "도면 목록", "일정표" };
            foreach (string folder in folders)
            {
                Directory.CreateDirectory(Path.Combine(folder, "보관"));
                for (int i = 0; i < 60; i++) File.WriteAllText(Path.Combine(folder, i.ToString("D3") + "_" + kinds[i % kinds.Length] + "_임시파일.txt"), "Disposable design capture fixture.");
            }
            var settings = new ProjectSettings { Theme = "light", ActiveId = "capture", Projects = new[] { new ProjectState { Id = "capture", Name = "화면 확인 4분할", Count = 4, ActivePane = 0, Selected = new[] { 0, 0, 0, 0 }, Ratios = new[] { .5, .5, .5 }, Tabs = folders.Select(f => new[] { new TabSnapshot { Path = f } }).ToArray() } } };
            string settingsPath = Path.Combine(root, "workspaces.json"); File.WriteAllText(settingsPath, new JavaScriptSerializer().Serialize(settings), new System.Text.UTF8Encoding(false));
            Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS", settingsPath); Palette.LoadPreference();
            form = new ExplorerForm(null, false) { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
            form.Size = new Size(1180, 754);
            int failed = 0;
            form.Shown += async delegate
            {
                try
                {
                    await Task.Delay(1500);
                    foreach (string theme in new[] { "light", "dark" })
                    {
                        form.SetAppTheme(theme); form.Size = new Size(1180, 754);
                        foreach (int count in new[] { 4, 2, 1 })
                        {
                            form.SetPaneCount(count); await Settle(count); Capture(count + "split_" + theme);
                        }
                        form.SetPaneCount(4); await Settle(4);
                        form.ActiveHost.SelectIndex(2, false); await Task.Delay(900); Capture("selected_" + theme);
                        form.Size = form.MinimumSize; await Task.Delay(700); Capture("minwidth_" + theme);
                        form.Size = new Size(1500, 900); await Task.Delay(700); Capture("wide_" + theme);
                        form.Size = new Size(1180, 754); await Task.Delay(700); Capture("restored_" + theme);
                        var search = typeof(ExplorerForm).GetProperty("SearchQuery", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (search != null)
                        {
                            form.SetPaneCount(2); await Settle(2);
                            int before = form.ActiveHost.ItemCount(false);
                            search.SetValue(form, "회의", null); await Task.Delay(900); Capture("search_" + theme);
                            int narrowed = form.ActiveHost.ItemCount(false);
                            search.SetValue(form, "회의 자료_임시", null); await Task.Delay(900); int narrower = form.ActiveHost.ItemCount(false);
                            search.SetValue(form, "일정", null); await Task.Delay(1500); int widened = form.ActiveHost.ItemCount(false);
                            search.SetValue(form, "", null); await Task.Delay(1500); int cleared = form.ActiveHost.ItemCount(false);
                            File.AppendAllText(Path.Combine(output, "search_counts.txt"), theme + " all=" + before + " 회의=" + narrowed + " 회의 자료_임시=" + narrower + " 일정=" + widened + " cleared=" + cleared + "\r\n");
                        }
                    }
                }
                catch (Exception ex) { failed = 1; File.WriteAllText(Path.Combine(output, "error.txt"), ex.ToString()); }
                finally { form.Close(); }
            };
            Application.Run(form);
            try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return failed;
        }
    }
}
