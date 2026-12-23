using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed class ParsedFolder:IDisposable
    {
        internal IntPtr Pidl;
        internal int Hr;
        public void Dispose(){if(Pidl!=IntPtr.Zero){Marshal.FreeCoTaskMem(Pidl);Pidl=IntPtr.Zero;}}
    }
    internal static class FolderParser
    {
        static readonly SemaphoreSlim slots=new SemaphoreSlim(2);
        [DllImport("shell32.dll")]static extern uint ILGetSize(IntPtr pidl);
        [DllImport("ole32.dll")]static extern int CoInitializeEx(IntPtr p,uint mode);
        [DllImport("ole32.dll")]static extern void CoUninitialize();
        internal static int TestDelayMs;
        internal static bool Network(string path){return path.StartsWith("\\\\")||(path.Length>=3&&path[1]==':'&&Native.GetDriveType(path.Substring(0,3))==4);}
        static string Quote(string value)
        {var b=new System.Text.StringBuilder("\"");int slashes=0;foreach(char c in value){if(c=='\\'){slashes++;continue;}if(c=='"'){b.Append('\\',slashes*2+1);b.Append(c);slashes=0;continue;}b.Append('\\',slashes);slashes=0;b.Append(c);}b.Append('\\',slashes*2);b.Append('"');return b.ToString();}
        internal static int Helper(string path,string output)
        {
            int apartment=CoInitializeEx(IntPtr.Zero,2);if(apartment<0){File.WriteAllBytes(output,BitConverter.GetBytes(apartment));return 0;}
            try{IntPtr pidl;uint attributes;int hr=Native.SHParseDisplayName(path,IntPtr.Zero,out pidl,0,out attributes);if(hr<0){File.WriteAllBytes(output,BitConverter.GetBytes(hr));return 0;}try{int count=checked((int)ILGetSize(pidl));var data=new byte[count+4];Marshal.Copy(pidl,data,4,count);File.WriteAllBytes(output,data);return 0;}finally{Marshal.FreeCoTaskMem(pidl);}}finally{CoUninitialize();}
        }
        internal static async Task<ParsedFolder> Parse(string path)
        {
            if(!await slots.WaitAsync(12000))throw new TimeoutException("앞선 경로 요청을 기다리는 시간이 초과됐습니다.");
            try
            {
                if(TestDelayMs>0)await Task.Delay(TestDelayMs);
                if(Network(path))
                {
                    string result=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"ProjectExplorerParse-"+Guid.NewGuid().ToString("N")+".bin");
                    try
                    {
                        // A blocked network namespace parser is bounded to a private child process.
                        // No IExplorerBrowser or COM interface leaves the UI STA.
                        using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--parse-folder "+Quote(path)+" "+Quote(result)){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden}))
                        {
                            try{ParserJob.Attach(child);}catch{if(!child.HasExited)child.Kill();throw;}
                            var watch=Stopwatch.StartNew();while(!child.HasExited&&watch.ElapsedMilliseconds<12000)await Task.Delay(40);
                            if(!child.HasExited){child.Kill();await Task.Run(delegate{child.WaitForExit(1500);});throw new TimeoutException("공유 폴더 경로 응답이 12초를 넘었습니다.");}
                            if(child.ExitCode!=0||!File.Exists(result))throw new IOException("경로 확인 프로세스를 완료하지 못했습니다.");
                        }
                        byte[] bytes=File.ReadAllBytes(result);if(bytes.Length<4||bytes.Length>1048576)throw new InvalidDataException("폴더 식별자 응답 오류");
                        int hr=BitConverter.ToInt32(bytes,0);var parsed=new ParsedFolder{Hr=hr};if(hr>=0&&bytes.Length>4){parsed.Pidl=Marshal.AllocCoTaskMem(bytes.Length-4);Marshal.Copy(bytes,4,parsed.Pidl,bytes.Length-4);}return parsed;
                    }
                    finally{try{if(File.Exists(result))File.Delete(result);}catch(IOException){}}
                }
                return await Task.Run(delegate
                {
                    int init=CoInitializeEx(IntPtr.Zero,0);try{var parsed=new ParsedFolder();uint attributes;parsed.Hr=Native.SHParseDisplayName(path,IntPtr.Zero,out parsed.Pidl,0,out attributes);return parsed;}finally{if(init>=0)CoUninitialize();}
                });
            }
            finally{slots.Release();}
        }
    }
    // Non-inheritable, private job: a helper that is stuck in a network provider
    // cannot outlive the owning application, even if the UI process exits early.
    internal static class ParserJob
    {
        [StructLayout(LayoutKind.Sequential)]struct Basic{public long ProcessTime,JobTime;public uint Flags;public UIntPtr MinWorking,MaxWorking;public uint Active;public UIntPtr Affinity;public uint Priority,Scheduling;}
        [StructLayout(LayoutKind.Sequential)]struct Io{public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;}
        [StructLayout(LayoutKind.Sequential)]struct Extended{public Basic Basic;public Io Io;public UIntPtr ProcessMemory,JobMemory,PeakProcessMemory,PeakJobMemory;}
        [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr CreateJobObject(IntPtr attributes,string name);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr job,int type,ref Extended info,uint bytes);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
        static IntPtr job;
        internal static void Attach(Process child)
        {
            if(job==IntPtr.Zero)
            {
                IntPtr created=CreateJobObject(IntPtr.Zero,null);if(created==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                var info=new Extended{Basic=new Basic{Flags=0x2000}};
                if(!SetInformationJobObject(created,9,ref info,(uint)Marshal.SizeOf(typeof(Extended)))){int error=Marshal.GetLastWin32Error();CloseHandle(created);throw new System.ComponentModel.Win32Exception(error);}job=created;
            }
            if(!AssignProcessToJobObject(job,child.Handle))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
    }
    public sealed partial class ExplorerHost
    {
        internal bool CanInteract {get{return initialized&&!stopping&&!Disposing&&!IsDisposed&&!ClosingOwner&&!IsBusy&&CompleteCount>0&&string.IsNullOrEmpty(LoadStatus);}}
        internal void RetryNavigation(){MarkReopen();Navigate(requestedPath);}
        internal static int LiveComBrowsers;
        internal bool IsBusy {get;private set;}
        internal bool HasEditWindow {get{return ListWindow!=IntPtr.Zero&&Native.FindWindowEx(ListWindow,IntPtr.Zero,"Edit",null)!=IntPtr.Zero;}}
        internal TabSnapshot RestoreSnapshot;
        internal string LoadStatus {get;private set;}
        internal double LastCompleteMs {get;private set;}
        internal double LastInitializeMs {get;private set;}
        internal double FirstFilePaintMs {get;private set;}
        internal long FilePaintCount {get{return dark.FilePaintCount;}}
        readonly List<string> travelPaths=new List<string>();int travelIndex=-1;
        bool savedTravel,restoreTravel;
        int pendingTravelFrom=-1;
        int navigationGeneration;
        string requestedPath="";
        string expectedPath;
        Stopwatch navigationTime;
        Panel loadPanel;
        internal void ShowLoadMessage(string text,bool retry)
        {
            if(IsDisposed)return;
            LoadStatus=text;
            if(loadPanel==null)
            {
                loadPanel=new Panel{Dock=DockStyle.Fill,BackColor=Palette.Surface};
                var label=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Palette.Muted,Padding=new Padding(20)};
                var button=new ChromeButton("다시 시도",null){Dock=DockStyle.Bottom,Height=38};button.Click+=delegate{RetryNavigation();};loadPanel.Controls.Add(label);loadPanel.Controls.Add(button);Controls.Add(loadPanel);
            }
            loadPanel.BackColor=Palette.Surface;loadPanel.Controls[0].Text=text;loadPanel.Controls[0].ForeColor=Palette.Muted;loadPanel.Controls[1].Visible=retry;loadPanel.Visible=true;loadPanel.BringToFront();
        }
        // ExplorerBrowser refuses BrowseToIDList with ERROR_BUSY while an earlier navigation is
        // still pending (a Quick Drop closed during a large folder load and reopened elsewhere).
        // Retry the newest request briefly instead of reporting a failed folder.
        const int BusyHr=unchecked((int)0x800700AA),BusyRetries=40,BusyDelayMs=50;
        async void BeginNavigation(string path,bool fromTravel=false,int busyRetry=0)
        {
            bool retryBusy=false;
            if(!fromTravel){if(pendingTravelFrom>=0)travelIndex=pendingTravelFrom;pendingTravelFrom=-1;savedTravel=false;}else savedTravel=true;
            if(announcePath!=null&&!string.Equals((path??"").TrimEnd('\\'),announcePath.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))announcePath=null;
            int generation=++navigationGeneration;requestedPath=path??"";expectedPath=requestedPath;IsBusy=true;navigationTime=Stopwatch.StartNew();FirstFilePaintMs=-1;FirstNamePaintMs=-1;
            ShowLoadMessage("폴더를 여는 중…\r\n"+requestedPath+"\r\n다른 프로젝트로 이동할 수 있습니다.",false);Changed();
            var watch=Stopwatch.StartNew();
            Task<ParsedFolder> parse=FolderParser.Parse(requestedPath);
            try
            {
                Task finished=await Task.WhenAny(parse,Task.Delay(14000));
                if(finished!=parse)
                {
                    ReleaseLate(parse);
                    throw new TimeoutException("폴더 확인 시간이 초과됐습니다. 연결을 확인하고 다시 시도하세요.");
                }
                using(var parsed=await parse)
                {
                    if(stopping||ClosingOwner||Disposing||IsDisposed||generation!=navigationGeneration)return;
                    if(ShellCallLifetime.Depth>0){ShellCallLifetime.WhenIdle(delegate{if(!IsDisposed&&!stopping&&!ClosingOwner&&generation==navigationGeneration)BeginNavigation(path,fromTravel);});return;}
                    using(ShellCallLifetime.Enter()){
                    LastParseMs=watch.Elapsed.TotalMilliseconds;Native.Check(parsed.Hr);if(parsed.Pidl==IntPtr.Zero)throw new IOException("폴더 경로를 해석할 수 없습니다.");
                    watch.Restart();InitializeBrowser();LastInitializeMs=watch.Elapsed.TotalMilliseconds;
                    if(stopping||ClosingOwner||Disposing||IsDisposed||generation!=navigationGeneration||!initialized||browser==null)return;
                    expectedPath=Native.PathFromPidl(parsed.Pidl);
                    if(stopping||ClosingOwner||Disposing||IsDisposed||generation!=navigationGeneration||!initialized||browser==null)return;
                    watch.Restart();NavigateRequests++;LastNavigationHr=browser.BrowseToIDList(parsed.Pidl,0);LastBrowseMs=watch.Elapsed.TotalMilliseconds;
                    if(LastNavigationHr==BusyHr&&busyRetry<BusyRetries)retryBusy=true;else Native.Check(LastNavigationHr);
                    }
                }
            }
            catch(Exception ex)
            {
                if(stopping||ClosingOwner||Disposing||IsDisposed||generation!=navigationGeneration)return;
                announcePath=null;LastNavigationHr=Marshal.GetHRForException(ex);FailedCount++;TravelFailed();ShowLoadMessage("폴더를 열지 못했습니다.\r\n"+requestedPath+"\r\n"+ex.Message+"\r\n다시 시도하거나 다른 프로젝트를 선택하세요.",true);Changed();
            }
            if(retryBusy)
            {
                await Task.Delay(BusyDelayMs);
                if(!stopping&&!ClosingOwner&&!Disposing&&!IsDisposed&&generation==navigationGeneration)BeginNavigation(path,fromTravel,busyRetry+1);
            }
        }
        static void ReleaseLate(Task<ParsedFolder> parse){parse.ContinueWith(t=>{if(t.Status==TaskStatus.RanToCompletion)t.Result.Dispose();else if(t.IsFaulted){var ignored=t.Exception;}},TaskScheduler.Default);}
        bool RejectNavigationResult(string path)
        {
            if(string.IsNullOrEmpty(expectedPath)||string.IsNullOrEmpty(path)||expectedPath.StartsWith("shell:",StringComparison.OrdinalIgnoreCase)||expectedPath.StartsWith("::"))return false;
            try{return !string.Equals(Path.GetFullPath(expectedPath).TrimEnd('\\'),Path.GetFullPath(path).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);}catch(ArgumentException){return false;}
        }
        void NavigationCompleted()
        {
            CheckAnnounce();
            expectedPath=null;IsBusy=false;LastCompleteMs=navigationTime==null?0:navigationTime.Elapsed.TotalMilliseconds;LoadStatus="";if(loadPanel!=null)loadPanel.Visible=false;
            if(RestoreSnapshot!=null)
            {
                var state=RestoreSnapshot;RestoreSnapshot=null;travelPaths.Clear();if(state.History!=null)travelPaths.AddRange(state.History.Where(p=>!string.IsNullOrEmpty(p)).Take(128));travelIndex=Math.Max(-1,Math.Min(travelPaths.Count-1,state.HistoryIndex));restoreTravel=travelPaths.Count>0;
                if(travelIndex<0||!string.Equals(travelPaths[travelIndex],LocationPath,StringComparison.OrdinalIgnoreCase)){travelPaths.Clear();travelPaths.Add(LocationPath);travelIndex=0;}
                RestoreAfterEnumeration(state,navigationGeneration);
            }
            else if(savedTravel){savedTravel=false;pendingTravelFrom=-1;}
            else if(travelIndex<0||!string.Equals(travelPaths[travelIndex],LocationPath,StringComparison.OrdinalIgnoreCase))
            {
                if(travelIndex+1<travelPaths.Count)travelPaths.RemoveRange(travelIndex+1,travelPaths.Count-travelIndex-1);travelPaths.Add(LocationPath);if(travelPaths.Count>128)travelPaths.RemoveAt(0);travelIndex=travelPaths.Count-1;
            }
        }
        bool TrySavedTravel(uint flags)
        {
            if(!restoreTravel||flags==0x2000)return false;
            int next=travelIndex+(flags==0x4000?-1:1);if(next<0||next>=travelPaths.Count)return true;
            if(pendingTravelFrom<0)pendingTravelFrom=travelIndex;travelIndex=next;BeginNavigation(travelPaths[next],true);return true;
        }
        void TravelFailed(){if(pendingTravelFrom>=0)travelIndex=pendingTravelFrom;pendingTravelFrom=-1;savedTravel=false;IsBusy=false;}
        int StartNativeTravel(uint flags)
        {
            if(TrySavedTravel(flags))return 0;
            if(browser==null||CompleteCount==0)return unchecked((int)0x80004005);
            int next=travelIndex+(flags==0x4000?-1:1);bool known=(flags==0x4000||flags==0x8000)&&next>=0&&next<travelPaths.Count;
            int rollback=pendingTravelFrom>=0?pendingTravelFrom:travelIndex;
            navigationGeneration++;expectedPath=null;IsBusy=false;savedTravel=false;pendingTravelFrom=-1;LoadStatus="";if(loadPanel!=null)loadPanel.Visible=false;
            requestedPath=LocationPath;
            if(known){pendingTravelFrom=rollback;travelIndex=next;savedTravel=true;expectedPath=requestedPath=travelPaths[next];}
            else travelIndex=rollback;
            navigationTime=Stopwatch.StartNew();FirstFilePaintMs=-1;FirstNamePaintMs=-1;NavigateRequests++;LastNavigationHr=browser.BrowseToIDList(IntPtr.Zero,flags);if(LastNavigationHr<0)TravelFailed();return LastNavigationHr;
        }
        async void RestoreAfterEnumeration(TabSnapshot state,int generation)
        {
            // NavigationComplete may precede the Shell's first item enumeration.
            // Wait without pumping a second navigation or stealing focus from another project.
            for(int i=0;i<20;i++)
            {
                await Task.Delay(60);if(IsDisposed||generation!=navigationGeneration||IsBusy)return;
                try{if(ListWindow==IntPtr.Zero)ApplyTheme();if(ItemCount(false)>0||state.Selection==null||state.Selection.Length==0){RestoreView(state);return;}}catch(COMException){}
            }
        }
        internal TabSnapshot Snapshot(TabSnapshot previous)
        {
            if(CompleteCount==0||IsBusy)return previous;
            var state=new TabSnapshot{Path=LocationPath,History=travelPaths.ToArray(),HistoryIndex=travelIndex,HasViewState=true};
            try{state.View=GetViewMode();state.Selection=SelectedPaths().Take(32).ToArray();state.ScrollY=scroll.Read(true).pos;state.ScrollX=scroll.Read(false).pos;}catch(COMException){}
            return state;
        }
        void RestoreView(TabSnapshot state)
        {
            if(!string.Equals(state.Path,LocationPath,StringComparison.OrdinalIgnoreCase))return;
            try
            {
                SetViewMode(state.View==1?1u:4u);ApplyTheme();
                if(state.Selection!=null&&state.Selection.Length>0&&ListWindow!=IntPtr.Zero)
                {
                    // Match full parsing paths, never an old row index after a folder changes.
                    object view=View(typeof(IFolderView).GUID);IntPtr folder=IntPtr.Zero;uint attributes;
                    try
                    {
                        if(!FolderParser.Network(LocationPath)&&Native.SHParseDisplayName(LocationPath,IntPtr.Zero,out folder,0,out attributes)>=0)
                        {
                            int count=Math.Min(5000,ItemCount(false));bool first=true;
                            for(int i=0;i<count;i++){IntPtr relative;if(((IFolderView)view).Item(i,out relative)<0)continue;IntPtr absolute=ILCombine(folder,relative);try{if(state.Selection.Contains(Native.PathFromPidl(absolute),StringComparer.OrdinalIgnoreCase)){((IFolderView)view).SelectItem(i,first?0x5u:1u);first=false;}}finally{Marshal.FreeCoTaskMem(relative);if(absolute!=IntPtr.Zero)Marshal.FreeCoTaskMem(absolute);}}
                        }
                    }
                    finally{if(folder!=IntPtr.Zero)Marshal.FreeCoTaskMem(folder);Native.Release(view);}
                }
                scroll.Move(true,state.ScrollY,false);scroll.Move(false,state.ScrollX,false);scroll.Update();
            }
            catch(COMException){}
        }
        [DllImport("shell32.dll")]static extern IntPtr ILCombine(IntPtr folder,IntPtr child);
    }
}
