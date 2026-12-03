using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal sealed class WindowProfileLease:IDisposable
    {
        Mutex mutex;bool held;
        internal static WindowProfileLease Acquire(){var lease=new WindowProfileLease();string name;using(var sha=System.Security.Cryptography.SHA256.Create())name=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(ExplorerForm.SettingsPath).ToUpperInvariant()))).Replace("-","");lease.mutex=new Mutex(false,"Local\\ProjectExplorerWindow_"+name);try{lease.held=lease.mutex.WaitOne(0);}catch(AbandonedMutexException){lease.held=true;}if(!lease.held){string root=FileMoveHistory.Root;string folder=WindowCommands.MakeProfile(root,null);Environment.SetEnvironmentVariable("PROJECT_EXPLORER_WINDOW_ROOT",root);Environment.SetEnvironmentVariable("PROJECT_EXPLORER_SETTINGS",Path.Combine(folder,"workspaces.json"));}return lease;}
        public void Dispose(){if(held)mutex.ReleaseMutex();if(mutex!=null)mutex.Dispose();}
    }
    internal static class WindowCommands
    {
        internal static string MakeProfile(string root,string path)
        {
            string folder=Path.Combine(root,"windows",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
            foreach(string file in new[]{"sidebar.json","actions.json"}){string source=Path.Combine(Path.GetDirectoryName(ExplorerForm.SettingsPath),file);if(File.Exists(source))File.Copy(source,Path.Combine(folder,file));}
            // A new window starts at the requested folder, with independent UI
            // settings. Shared file-operation history lives only at root.
            File.WriteAllText(Path.Combine(folder,"window-origin.txt"),"별도 창 설정 · "+DateTime.Now.ToString("s")+"\r\n"+(path??""));return folder;
        }
        internal static string Quote(string value){var b=new System.Text.StringBuilder("\"");int n=0;foreach(char c in value){if(c=='\\'){n++;continue;}if(c=='\"'){b.Append('\\',n*2+1);b.Append(c);n=0;continue;}b.Append('\\',n);n=0;b.Append(c);}b.Append('\\',n*2);b.Append('"');return b.ToString();}
        internal static Process Open(ExplorerHost host,ExplorerForm owner,string path)
        {
            if(string.IsNullOrWhiteSpace(path)||!Directory.Exists(path)){path=QuickFolders.Known("FDD39AD0-238F-46AF-ADB4-6C85480369C7");if(!Directory.Exists(path))path=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);if(!Directory.Exists(path))path=Path.GetTempPath();}string root=FileMoveHistory.Root;string folder=MakeProfile(root,path);
            var start=new ProcessStartInfo(typeof(Program).Assembly.Location,Quote(path)){UseShellExecute=false};start.EnvironmentVariables["PROJECT_EXPLORER_SETTINGS"]=Path.Combine(folder,"workspaces.json");start.EnvironmentVariables["PROJECT_EXPLORER_WINDOW_ROOT"]=root;start.EnvironmentVariables["PROJECT_EXPLORER_NEW_WINDOW_THEME"]=Palette.ThemeName;
            return Process.Start(start);
        }
    }
    public sealed partial class ExplorerForm
    {
        internal Process LastNewWindow;
        internal void OpenSeparateWindow(string path){try{LastNewWindow=WindowCommands.Open(ActiveHost,this,path);ActionNotice("새 창을 열었습니다. 창별 화면 설정은 따로 저장됩니다.");}catch(Exception ex){ActionNotice("새 창 열기 실패 · "+ex.Message);}}
    }
}
