using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
namespace ProjectExplorer
{
    internal static class ClipboardIsolation
    {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Startup{public uint Size;public string Reserved,Desktop,Title;public uint X,Y,Width,Height,CharsX,CharsY,Fill,Flags;public ushort Show,Extra;public IntPtr Data,In,Out,Error;}
        [StructLayout(LayoutKind.Sequential)]struct ProcessInfo{public IntPtr Process,Thread;public uint ProcessId,ThreadId;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateWindowStation(string name,uint flags,uint access,IntPtr security);
        [DllImport("user32.dll")]static extern IntPtr GetProcessWindowStation();
        [DllImport("user32.dll",SetLastError=true)]static extern bool SetProcessWindowStation(IntPtr station);
        [DllImport("user32.dll")]static extern bool CloseWindowStation(IntPtr station);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr security);
        [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetUserObjectInformation(IntPtr handle,int index,StringBuilder value,uint bytes,out uint needed);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string exe,StringBuilder command,IntPtr processSecurity,IntPtr threadSecurity,bool inherit,uint flags,IntPtr environment,string directory,ref Startup startup,out ProcessInfo info);
        [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr handle,uint ms);
        [DllImport("kernel32.dll")]static extern bool GetExitCodeProcess(IntPtr handle,out uint code);
        [DllImport("kernel32.dll")]static extern bool TerminateProcess(IntPtr handle,uint code);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
        internal static string StationName(){var s=new StringBuilder(256);uint needed;return GetUserObjectInformation(GetProcessWindowStation(),2,s,512,out needed)?s.ToString():"unknown";}
        internal static string Quote(string value){var b=new StringBuilder("\"");int n=0;foreach(char c in value){if(c=='\\'){n++;continue;}if(c=='\"'){b.Append('\\',n*2+1);b.Append(c);n=0;continue;}b.Append('\\',n);n=0;b.Append(c);}b.Append('\\',n*2);b.Append('"');return b.ToString();}
        internal static int Run(string[] args)
        {
            string suffix=Guid.NewGuid().ToString("N"),stationName="ProjectExplorerClipboard_"+suffix,desktopName="ProjectExplorerProbe_"+suffix;
            IntPtr original=GetProcessWindowStation(),station=CreateWindowStation(stationName,0,0x37f,IntPtr.Zero),desktop=IntPtr.Zero;var process=new ProcessInfo();
            if(station==IntPtr.Zero)return 1000+Marshal.GetLastWin32Error();
            try{
                if(!SetProcessWindowStation(station))return 2000+Marshal.GetLastWin32Error();
                desktop=CreateDesktop(desktopName,IntPtr.Zero,IntPtr.Zero,0,0x1ff,IntPtr.Zero);if(desktop==IntPtr.Zero)return 3000+Marshal.GetLastWin32Error();
                string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;var startup=new Startup{Size=(uint)Marshal.SizeOf(typeof(Startup)),Desktop=stationName+"\\"+desktopName,Flags=1,Show=0};
                if(!CreateProcess(exe,new StringBuilder(Quote(exe)+" "+string.Join(" ",args.Where(x=>x!="--isolated-clipboard").Select(Quote))),IntPtr.Zero,IntPtr.Zero,false,0,IntPtr.Zero,AppDomain.CurrentDomain.BaseDirectory,ref startup,out process))return 4000+Marshal.GetLastWin32Error();
                SetProcessWindowStation(original);
                if(WaitForSingleObject(process.Process,180000)!=0){TerminateProcess(process.Process,124);return 124;}uint code;return GetExitCodeProcess(process.Process,out code)?(int)code:1;
            }finally{SetProcessWindowStation(original);if(process.Thread!=IntPtr.Zero)CloseHandle(process.Thread);if(process.Process!=IntPtr.Zero)CloseHandle(process.Process);if(desktop!=IntPtr.Zero)CloseDesktop(desktop);CloseWindowStation(station);}
        }
    }
}
