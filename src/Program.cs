using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Contains("--isolated")) return IsolatedRunner.Run(args);
            if((args.Contains("--subscription-smoke")||args.Contains("--subscription-live-smoke")||args.Contains("--feedback-smoke"))&&!IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_"))return 3;
            if(args.Contains("--cli-fake")){try{return SubscriptionProbe.Fake(args);}catch{return 9;}}
            if(args.Length>=3&&args[0]=="--parse-folder"){try{return FolderParser.Helper(args[1],args[2]);}catch(Exception ex){return System.Runtime.InteropServices.Marshal.GetHRForException(ex);}}
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if(args.Contains("--cli-diagnostics")){int at=Array.IndexOf(args,"--cli-diagnostics");return SubscriptionProbe.Diagnostics(args[at+1]);}
            if(args.Contains("--resource-probe"))return ResourceBench.Run(args,System.Reflection.Assembly.GetExecutingAssembly());
            if(args.Contains("--restore-bench"))return RestoreBench.Run(args);
            if(args.Contains("--theme-readback"))
            {
                int at=Array.IndexOf(args,"--theme-readback");Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",args[at+1]);Palette.LoadPreference();File.WriteAllText(args[at+2],Palette.ThemeName);return 0;
            }
            if(args.Contains("--settings-readback"))
            {
                int at=Array.IndexOf(args,"--settings-readback");
                if(at+2>=args.Length) return 2;
                Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",args[at+1]);
                Palette.LoadPreference();
                using(var saved=new ExplorerForm(null,true)) File.WriteAllText(args[at+2],saved.PaneCount+"|"+saved.Pane(3).PaneName+"|"+saved.Pane(3).PaneColor.ToArgb());
                return 0;
            }
            if (args.Contains("--probe")) { Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS", Path.Combine(Path.GetTempPath(), "ProjectExplorerProbeSettings", Guid.NewGuid().ToString("N"), "panels.json"));Palette.LoadPreference(); return Probe.Run(args); }
            Palette.LoadPreference();
            if (args.Contains("--drop-target")) { Application.Run(new DropTarget()); return 0; }
            using(var lease=WindowProfileLease.Acquire()){
            Palette.LoadPreference();string windowTheme=Environment.GetEnvironmentVariable("PROJECT_EXPLORER_NEW_WINDOW_THEME");if(!string.IsNullOrEmpty(windowTheme))Palette.SetTheme(windowTheme);
            string start = args.FirstOrDefault(a => !a.StartsWith("--"));
            string opening=start;
            if(opening==null)opening=File.Exists(ExplorerForm.SettingsReadPath)?Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments):CreateDemo();
            Application.Run(new ExplorerForm(opening, false));
            }
            return 0;
        }

        internal static string CreateDemo()
        {
            string root = Path.Combine(Path.GetTempPath(), "ProjectExplorerTrial", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(Path.Combine(root, "A", "Deep"));
            Directory.CreateDirectory(Path.Combine(root, "B", "Other"));
            Directory.CreateDirectory(Path.Combine(root, "Rename"));
            Directory.CreateDirectory(Path.Combine(root, "PasteTarget"));
            File.WriteAllText(Path.Combine(root, "A", "alpha.txt"), "Temporary file for tab, copy and drag tests.\r\n");
            File.WriteAllText(Path.Combine(root, "A", "beta.txt"), "Temporary selection test file.\r\n");
            File.WriteAllText(Path.Combine(root, "A", "Deep", "deep.txt"), "Temporary history test file.\r\n");
            File.WriteAllText(Path.Combine(root, "B", "Other", "other.txt"), "Temporary independent history test file.\r\n");
            File.WriteAllText(Path.Combine(root, "Rename", "rename-me.txt"), "Temporary F2 rename test file.\r\n");
            File.WriteAllText(Path.Combine(root, "시험안내.txt"), "사전 검증용 임시 자료입니다. A/B 폴더에서 탭과 뒤로가기를 확인하세요. Rename 폴더에서 F2를, PasteTarget 폴더에서 복사 결과를 확인하세요. 공유폴더는 읽기 전용으로만 탐색하세요.", System.Text.Encoding.UTF8);
            return root;
        }
    }

    internal sealed class DropTarget : DarkToolWindow
    {
        public DropTarget()
        {
            var menuTheme=new DarkShellMenus();Disposed+=delegate{menuTheme.Dispose();};
            Text = "CopyPara — 외부 프로세스 드롭 수신 시험"; Width = 600; Height = 280;
            var label = new Label { Dock = DockStyle.Fill, Text = "시험판의 임시 파일을 여기에 드래그하세요.\r\n파일 경로만 표시하며 복사·이동·열기를 하지 않습니다.", TextAlign = ContentAlignment.MiddleCenter, AllowDrop = true };
            label.DragEnter += delegate(object sender, DragEventArgs e) { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            label.DragDrop += delegate(object sender, DragEventArgs e) { string[] files = e.Data.GetData(DataFormats.FileDrop) as string[]; label.Text = files == null ? "FileDrop 없음" : "FileDrop 수신 성공\r\n" + string.Join("\r\n", files); };
            label.BackColor=Palette.Surface;label.ForeColor=Palette.Text;Content.Controls.Add(label);
        }
    }
}
