using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace ProjectExplorer
{
    // Cleans text typed or pasted into the address bar (and the new-project folder box).
    // Never executes anything: a file path only selects that file inside its parent folder.
    internal sealed class AddressTarget
    {
        internal string Folder="",File="";
        // True when existence could not be checked without touching a slow network path.
        internal bool Unverified;
    }
    internal static class AddressInput
    {
        internal static string Clean(string text)
        {
            string value=(text??"").Trim();
            while(value.Length>=2&&((value[0]=='"'&&value[value.Length-1]=='"')||(value[0]=='\u201C'&&value[value.Length-1]=='\u201D')||(value[0]=='\''&&value[value.Length-1]=='\'')))value=value.Substring(1,value.Length-2).Trim();
            return value;
        }
        static bool Special(string value){return value.StartsWith("shell:",StringComparison.OrdinalIgnoreCase)||value.StartsWith("::");}
        static bool Unc(string value){return value.StartsWith("\\\\")||value.StartsWith("//");}
        static string Slashes(string value){return value.Replace('/','\\');}
        static string Expand(string value){try{return value.IndexOf('%')>=0?Environment.ExpandEnvironmentVariables(value):value;}catch(Exception){return value;}}
        static bool Remote(string value){try{return Unc(value)||FolderParser.Network(Slashes(value));}catch(Exception){return true;}}
        // Local candidates are checked with the file system; remote ones are never touched here.
        internal static AddressTarget Resolve(string text)
        {
            string raw=Clean(text);var target=new AddressTarget{Folder=raw};
            if(raw.Length==0||Special(raw))return target;
            if(Unc(raw)){target.Folder=Slashes(raw);target.Unverified=true;return target;}
            string expanded=Expand(raw);
            // The literal text wins when it really exists (a folder named "100%" or "%temp%").
            foreach(string candidate in new[]{raw,Slashes(raw),expanded,Slashes(expanded)})
            {
                if(candidate.Length==0||!Path.IsPathRooted(candidate)||Special(candidate))continue;
                if(Remote(candidate)){target.Folder=Slashes(expanded);target.Unverified=true;return target;}
                try
                {
                    if(Directory.Exists(candidate)){target.Folder=Slashes(candidate);return target;}
                    if(System.IO.File.Exists(candidate)){SplitFile(Slashes(candidate),target);return target;}
                }
                catch(Exception){}
            }
            target.Folder=Slashes(expanded);return target;
        }
        static void SplitFile(string path,AddressTarget target)
        {
            string parent=Path.GetDirectoryName(path);
            if(string.IsNullOrEmpty(parent)){target.Folder=path;return;}
            target.Folder=parent;target.File=Path.GetFileName(path);
        }
        // Remote paths: ask the file system off the UI thread and give up quickly.
        internal static async Task<AddressTarget> ResolveRemote(AddressTarget target,int timeoutMs)
        {
            string folder=target.Folder;
            Task<AddressTarget> work=Task.Run(delegate
            {
                var result=new AddressTarget{Folder=folder};
                try{if(!Directory.Exists(folder)&&System.IO.File.Exists(folder))SplitFile(folder,result);}catch(Exception){}
                return result;
            });
            Task done=await Task.WhenAny(work,Task.Delay(timeoutMs));
            return done==work?work.Result:target;
        }
        // Folder only (new project dialog): a file path means its parent folder.
        internal static string FolderOnly(string text)
        {
            if(string.IsNullOrWhiteSpace(text))return text;
            return Resolve(text).Folder;
        }
    }
}

namespace ProjectExplorer
{
    public sealed partial class ExplorerHost
    {
        // Select one item by name without walking the list: local folders ask the shell view directly.
        internal int SelectByParsingPath(string fullPath)
        {
            IntPtr pidl;uint attributes;int hr=Native.SHParseDisplayName(fullPath,IntPtr.Zero,out pidl,0,out attributes);if(hr<0)return hr;
            try
            {
                IntPtr last=AddrILFindLastID(pidl);object view=View(typeof(IShellView).GUID);
                try{return ((IShellView)view).SelectItem(last,0x1Du);}finally{Native.Release(view);}
            }
            finally{Marshal.FreeCoTaskMem(pidl);}
        }
        [DllImport("shell32.dll",EntryPoint="ILFindLastID")]static extern IntPtr AddrILFindLastID(IntPtr pidl);
    }
    public sealed partial class ExplorerForm
    {
        int selectTicket;
        void CancelPendingSelect(){selectTicket++;}
        // Address bar Enter: clean the text, open the folder, and select the file when a file was given.
        internal void NavigateTyped(string text)
        {
            var target=AddressInput.Resolve(text);
            if(!target.Unverified){OpenTarget(target);return;}
            RemoteTyped(target);
        }
        async void RemoteTyped(AddressTarget target)
        {
            int ticket=++selectTicket;var host=ActiveHost;var page=Tabs.SelectedTab;
            // Network existence checks stay off the UI thread and stop waiting after 3 seconds.
            target=await AddressInput.ResolveRemote(target,3000);
            if(IsDisposed||Disposing||ticket!=selectTicket||ActiveHost!=host||Tabs.SelectedTab!=page)return;
            OpenTarget(target);
        }
        void OpenTarget(AddressTarget target)
        {
            var before=ActiveHost;int start=before==null?0:before.CompleteCount;
            NavigateAddress(target.Folder);
            // A released tab gets its view created by NavigateAddress; its count starts at zero.
            var host=ActiveHost;if(host!=before)start=0;
            if(host!=null&&target.File.Length>0)SelectWhenLoaded(host,target.Folder,target.File,start,++selectTicket);
        }
        void SelectNotice(string text){notice=text;status.Text=text;tips.SetToolTip(status,text);}
        async void SelectWhenLoaded(ExplorerHost host,string folder,string file,int start,int ticket)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();int seen=-1;long seenAt=0;bool remote=FolderParser.Network(folder);
            while(clock.ElapsedMilliseconds<20000)
            {
                await System.Threading.Tasks.Task.Delay(80);
                // Any newer navigation, typed address or refresh bumps the ticket: an old request never moves the selection.
                if(IsDisposed||host.IsDisposed||ticket!=selectTicket||ActiveHost!=host)return;
                try
                {
                    bool here=string.Equals(host.LocationPath.TrimEnd('\\'),folder.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
                    if(seen>=0&&(host.CompleteCount!=seen||!here))return;
                    if(host.CompleteCount<=start||!host.CanInteract||!here)continue;
                    if(seen<0){seen=host.CompleteCount;seenAt=clock.ElapsedMilliseconds;}
                    if(remote)
                    {
                        // Network folders: scan every row in small slices so the window keeps painting.
                        int count=host.ItemCount(false);
                        for(int i=0;i<count;i++)
                        {
                            if(string.Equals(host.FullItemName(i),file,StringComparison.OrdinalIgnoreCase)){host.SelectIndex(i,false);return;}
                            if(i%300==299){await System.Threading.Tasks.Task.Delay(1);if(IsDisposed||host.IsDisposed||ticket!=selectTicket||ActiveHost!=host||host.CompleteCount!=seen)return;}
                        }
                    }
                    else if(host.SelectByParsingPath(System.IO.Path.Combine(folder,file))>=0&&host.SelectedPaths().Any(p=>string.Equals(System.IO.Path.GetFileName(p),file,StringComparison.OrdinalIgnoreCase)))return;
                    // Rows may still be arriving; only report after the listing had time to settle.
                    if(clock.ElapsedMilliseconds-seenAt>6000){SelectNotice("목록에서 '"+file+"'을(를) 찾지 못했습니다 · 숨김 항목이거나 폴더가 방금 바뀌었을 수 있습니다.");return;}
                }
                catch(System.Runtime.InteropServices.COMException){}
            }
            if(ticket==selectTicket&&!IsDisposed)SelectNotice("'"+file+"'을(를) 선택하지 못했습니다 · 폴더 열기가 끝나지 않았습니다.");
        }
    }
}
