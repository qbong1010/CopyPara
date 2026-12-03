using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Linq;
using Microsoft.Diagnostics.Runtime;
internal static class NativeCrashReplay
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Startup{public uint Size;public string Reserved,Desktop,Title;public uint X,Y,Width,Height,CharsX,CharsY,Fill,Flags;public ushort Show,Extra;public IntPtr Data,In,Out,Error;}
    [StructLayout(LayoutKind.Sequential)]struct ProcessInfo{public IntPtr Process,Thread;public uint ProcessId,ThreadId;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string exe,StringBuilder command,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr environment,string folder,ref Startup startup,out ProcessInfo info);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool WaitForDebugEvent(IntPtr data,uint timeout);
    [DllImport("kernel32.dll")]static extern bool ContinueDebugEvent(uint process,uint thread,uint action);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")]static extern IntPtr OpenThread(uint access,bool inherit,uint id);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetThreadContext(IntPtr thread,IntPtr context);
    [DllImport("dbghelp.dll",CharSet=CharSet.Unicode)]static extern bool SymInitializeW(IntPtr process,string path,bool invade);
    [DllImport("dbghelp.dll")]static extern bool SymCleanup(IntPtr process);
    [DllImport("dbghelp.dll")]static extern uint SymSetOptions(uint flags);
    [DllImport("dbghelp.dll")]static extern bool SymFromAddr(IntPtr process,ulong address,out ulong displacement,IntPtr symbol);
    [DllImport("dbghelp.dll")]static extern ulong SymGetModuleBase64(IntPtr process,ulong address);
    [DllImport("dbghelp.dll")]static extern IntPtr SymFunctionTableAccess64(IntPtr process,ulong address);
    delegate IntPtr TableAccess(IntPtr process,ulong address);delegate ulong ModuleBase(IntPtr process,ulong address);
    [DllImport("dbghelp.dll")]static extern bool StackWalk64(uint machine,IntPtr process,IntPtr thread,IntPtr frame,IntPtr context,IntPtr read,TableAccess table,ModuleBase module,IntPtr translate);
    [DllImport("psapi.dll",CharSet=CharSet.Unicode)]static extern uint GetModuleFileNameEx(IntPtr process,IntPtr module,StringBuilder path,int size);
    static readonly List<object> events=new List<object>();static string output;
    static void Save(){File.WriteAllText(output,new JavaScriptSerializer().Serialize(events));}
    static string Name(IntPtr process,ulong address){ulong module=SymGetModuleBase64(process,address),offset;var path=new StringBuilder(1024);GetModuleFileNameEx(process,new IntPtr(unchecked((long)module)),path,1024);IntPtr symbol=Marshal.AllocHGlobal(1112);try{for(int i=0;i<1112;i++)Marshal.WriteByte(symbol,i,0);Marshal.WriteInt32(symbol,0,88);Marshal.WriteInt32(symbol,80,1024);string name=SymFromAddr(process,address,out offset,symbol)?Marshal.PtrToStringAnsi(IntPtr.Add(symbol,84)):"+0x"+(address-module).ToString("X");return Path.GetFileName(path.ToString())+"!"+name;}finally{Marshal.FreeHGlobal(symbol);}}
    static void Stack(IntPtr process,uint threadId,uint pid,uint code,ulong fastFail)
    {
        ManagedStack(pid,threadId);
        IntPtr thread=OpenThread(0x48,false,threadId),raw=Marshal.AllocHGlobal(1280),frame=Marshal.AllocHGlobal(512);var frames=new List<string>();
        try{IntPtr context=new IntPtr((raw.ToInt64()+15)&~15L);for(int i=0;i<1232;i++)Marshal.WriteByte(context,i,0);Marshal.WriteInt32(context,48,0x10001f);bool read=GetThreadContext(thread,context);if(!read){events.Add(new{pid=pid,code=code.ToString("X"),contextError=Marshal.GetLastWin32Error()});Save();return;}
            SymSetOptions(4|2|0x80000);bool symbols=SymInitializeW(process,"",true);
            for(int i=0;i<512;i++)Marshal.WriteByte(frame,i,0);Marshal.WriteInt64(frame,0,Marshal.ReadInt64(context,248));Marshal.WriteInt32(frame,12,3);Marshal.WriteInt64(frame,32,Marshal.ReadInt64(context,160));Marshal.WriteInt32(frame,44,3);Marshal.WriteInt64(frame,48,Marshal.ReadInt64(context,152));Marshal.WriteInt32(frame,60,3);
            frames.Add(Name(process,unchecked((ulong)Marshal.ReadInt64(context,248))));TableAccess table=SymFunctionTableAccess64;ModuleBase module=SymGetModuleBase64;for(int i=0;i<48;i++){if(!StackWalk64(0x8664,process,thread,frame,context,IntPtr.Zero,table,module,IntPtr.Zero))break;ulong address=unchecked((ulong)Marshal.ReadInt64(frame));if(address==0)break;frames.Add(Name(process,address));}events.Add(new{pid=pid,thread=threadId,code=code.ToString("X8"),fastFail=fastFail,symbols=symbols,frames=frames});Save();if(symbols)SymCleanup(process);
        }finally{if(thread!=IntPtr.Zero)CloseHandle(thread);Marshal.FreeHGlobal(raw);Marshal.FreeHGlobal(frame);}
    }
    static void ManagedStack(uint pid,uint threadId)
    {
        try{using(var target=DataTarget.AttachToProcess((int)pid,5000,AttachFlag.Passive))foreach(var version in target.ClrVersions){if(string.IsNullOrEmpty(version.LocalMatchingDac)){events.Add(new{pid=pid,managedError="No matching local DAC"});continue;}var runtime=version.CreateRuntime(version.LocalMatchingDac);var thread=runtime.Threads.FirstOrDefault(x=>x.OSThreadId==threadId);var exceptions=new List<object>();if(thread!=null){var error=thread.CurrentException;for(int i=0;error!=null&&i<6;i++,error=error.Inner)exceptions.Add(new{type=error.Type.Name,message=error.Message,frames=error.StackTrace.Select(f=>f.ToString()).ToArray()});}events.Add(new{pid=pid,managedThread=threadId,domains=runtime.AppDomains.Select(d=>d.Name).ToArray(),exceptions=exceptions,managedFrames=thread==null?new string[0]:thread.StackTrace.Select(f=>f.ToString()).ToArray()});Save();}}
        catch(Exception ex){events.Add(new{pid=pid,managedError=ex.ToString()});Save();}
    }
    static string Quote(string value){return "\""+value+"\"";}
    static int Main(string[] args)
    {
        string app=Path.GetFullPath(args[0]);output=Path.GetFullPath(args[1]);string probe=Path.GetFullPath(args[2]);Directory.CreateDirectory(Path.GetDirectoryName(output));var startup=new Startup{Size=(uint)Marshal.SizeOf(typeof(Startup)),Flags=1,Show=0};ProcessInfo info;if(!CreateProcess(app,new StringBuilder(Quote(app)+" --isolated --probe --panels-smoke --out "+Quote(probe)),IntPtr.Zero,IntPtr.Zero,false,1,IntPtr.Zero,Path.GetDirectoryName(app),ref startup,out info))return Marshal.GetLastWin32Error();CloseHandle(info.Process);CloseHandle(info.Thread);
        IntPtr data=Marshal.AllocHGlobal(176);var processes=new Dictionary<uint,IntPtr>();var threads=new Dictionary<uint,IntPtr>();int exit=0;var watch=Stopwatch.StartNew();try{while(watch.ElapsedMilliseconds<170000){if(!WaitForDebugEvent(data,1000))continue;uint kind=unchecked((uint)Marshal.ReadInt32(data,0)),pid=unchecked((uint)Marshal.ReadInt32(data,4)),tid=unchecked((uint)Marshal.ReadInt32(data,8));uint action=0x10002;
                if(kind==3){processes[pid]=Marshal.ReadIntPtr(data,24);threads[tid]=Marshal.ReadIntPtr(data,32);IntPtr file=Marshal.ReadIntPtr(data,16);if(file!=IntPtr.Zero)CloseHandle(file);events.Add(new{created=pid});}
                if(kind==2)threads[tid]=Marshal.ReadIntPtr(data,16);
                if(kind==6){IntPtr file=Marshal.ReadIntPtr(data,16);if(file!=IntPtr.Zero)CloseHandle(file);}
                if(kind==1){uint code=unchecked((uint)Marshal.ReadInt32(data,16));bool first=Marshal.ReadInt32(data,168)!=0;action=code==0x80000003?0x10002u:0x80010001u;if(code==0xc0000409||(!first&&code!=0x80000003)){IntPtr handle;if(processes.TryGetValue(pid,out handle))Stack(handle,tid,pid,code,unchecked((ulong)Marshal.ReadInt64(data,48)));}}
                if(kind==4){IntPtr handle;if(threads.TryGetValue(tid,out handle)){CloseHandle(handle);threads.Remove(tid);}}
                if(kind==5){uint code=unchecked((uint)Marshal.ReadInt32(data,16));events.Add(new{exited=pid,exitCode=code.ToString("X8")});IntPtr handle;if(processes.TryGetValue(pid,out handle)){CloseHandle(handle);processes.Remove(pid);}if(pid==info.ProcessId)exit=unchecked((int)code);}
                ContinueDebugEvent(pid,tid,action);if(processes.Count==0)break;
            }Save();return exit;
        }finally{foreach(var handle in threads.Values)CloseHandle(handle);foreach(var handle in processes.Values)CloseHandle(handle);Marshal.FreeHGlobal(data);}
    }
}
