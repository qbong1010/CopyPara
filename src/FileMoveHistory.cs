using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace ProjectExplorer
{
    // Never invokes Explorer's session-wide Undo manager. Entries contain exact
    // file identities, and restore uses a no-replace rename while the complete
    // destination directory chain is held against rename/replacement.
    internal sealed class MoveEntry
    {
        public string Source,Destination,Identity,ParentIdentity;
    }
    internal sealed class MoveBatch
    {
        public string Id,Reason;
        public List<MoveEntry> Items=new List<MoveEntry>();
    }
    internal sealed class MoveLedger
    {
        public int Version=1;
        public List<MoveBatch> Batches=new List<MoveBatch>();
    }
    internal static class FileMoveHistory
    {
        [StructLayout(LayoutKind.Sequential)]struct FileInfo {public uint Attributes;public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;}
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandle(SafeFileHandle file,out FileInfo info);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetFileInformationByHandle(SafeFileHandle file,int kind,IntPtr buffer,uint size);
        internal static string Root {get{return Environment.GetEnvironmentVariable("PROJECT_EXPLORER_WINDOW_ROOT")??Path.GetDirectoryName(ExplorerForm.SettingsPath);}}
        internal static string PathName {get{return Path.Combine(Root,"file-moves-v1.json");}}
        static string MutexName {get{using(var hash=System.Security.Cryptography.SHA256.Create())return "Local\\ProjectExplorerMoves_"+BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(Root).ToUpperInvariant()))).Replace("-","");}}
        static MoveLedger Read(){if(!File.Exists(PathName))return new MoveLedger();var data=new JavaScriptSerializer().Deserialize<MoveLedger>(File.ReadAllText(PathName));if(data==null||data.Version!=1||data.Batches==null)throw new IOException("이동 기록 형식을 확인할 수 없습니다. 기존 기록을 보존합니다.");return data;}
        static void Write(MoveLedger data){Directory.CreateDirectory(Root);string temp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(temp,new JavaScriptSerializer().Serialize(data),new System.Text.UTF8Encoding(false));if(File.Exists(PathName))File.Replace(temp,PathName,PathName+".bak");else File.Move(temp,PathName);}finally{if(File.Exists(temp))File.Delete(temp);}}
        internal static T Locked<T>(Func<T> action){using(var mutex=new Mutex(false,MutexName)){bool held=false;try{try{held=mutex.WaitOne(0);}catch(AbandonedMutexException){held=true;}if(!held)throw new IOException("다른 창에서 파일 작업 중입니다. 완료 후 다시 시도하세요.");return action();}finally{if(held)mutex.ReleaseMutex();}}}
        internal static void Add(MoveBatch batch){var data=Read();data.Batches.Add(batch);if(data.Batches.Count>128)data.Batches.RemoveRange(0,data.Batches.Count-128);Write(data);}
        internal static void Update(MoveBatch batch){var data=Read();int index=data.Batches.FindIndex(x=>x.Id==batch.Id);if(index<0)throw new IOException("작업 기록이 없어 복원 정보를 저장할 수 없습니다.");data.Batches[index]=batch;Write(data);}
        internal static string Barrier(string reason){return Locked(delegate{var batch=new MoveBatch{Id=Guid.NewGuid().ToString("N"),Reason=reason};Add(batch);return batch.Id;});}
        // Only for a barrier whose operation is proven to have changed nothing.
        internal static void Withdraw(string id){Locked(delegate{var data=Read();if(data.Batches.RemoveAll(x=>x.Id==id&&x.Items.Count==0)>0)Write(data);return 0;});}
        internal static string Identity(string path){using(var file=Open(path,0x80,7))return Identity(file);}
        static string Identity(SafeFileHandle file){FileInfo info;if(!GetFileInformationByHandle(file,out info))throw new Win32Exception(Marshal.GetLastWin32Error());return info.Volume.ToString("X8")+":"+info.IndexHigh.ToString("X8")+info.IndexLow.ToString("X8")+":"+info.Created.dwHighDateTime.ToString("X8")+info.Created.dwLowDateTime.ToString("X8");}
        static SafeFileHandle Open(string path,uint access,uint share){var file=CreateFile(path,access,share,IntPtr.Zero,3,0x02200000,IntPtr.Zero);if(file.IsInvalid){int error=Marshal.GetLastWin32Error();file.Dispose();throw new Win32Exception(error,"파일 위치나 접근 권한을 확인하세요: "+path);}return file;}
        static SafeFileHandle HoldParentChain(string path,List<SafeFileHandle> held)
        {
            var chain=new List<string>();for(string part=path;!string.IsNullOrEmpty(part);part=Path.GetDirectoryName(part))chain.Add(part);chain.Reverse();SafeFileHandle parent=null;
            foreach(string part in chain){var item=Open(part,0x80,3);held.Add(item);FileInfo info;if(!GetFileInformationByHandle(item,out info))throw new Win32Exception(Marshal.GetLastWin32Error());if((info.Attributes&0x400)!=0)throw new IOException("상위 경로가 연결 경로로 바뀌었습니다. 복원을 중단했습니다.");parent=item;}return parent;
        }
        internal static string LocalPath(string path)
        {
            string full=Path.GetFullPath(path);if(full.Length>Path.GetPathRoot(full).Length)full=full.TrimEnd('\\');if(full.StartsWith("\\\\")||full.Length>240||full.Length<3||Native.GetDriveType(Path.GetPathRoot(full))!=3)throw new IOException("되돌리기를 보장할 수 없는 경로입니다. 로컬 고정 드라이브의 일반 경로를 사용하세요.");
            string current=full;while(!string.IsNullOrEmpty(current)){if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new IOException("연결·클라우드 재분석 경로의 이동은 이 앱의 되돌리기 대상이 아닙니다.");current=Path.GetDirectoryName(current);}return full;
        }
        // Can this item be handled (and undone) by the app at all? Name clashes are not checked.
        internal static void Validate(string source,string folder)
        {
            source=LocalPath(source);folder=LocalPath(folder);if(string.IsNullOrEmpty(Path.GetFileName(source)))throw new IOException("드라이브 루트 자체는 이동할 수 없습니다.");if(!Directory.Exists(folder))throw new IOException("대상 폴더가 없습니다.");
            Identity(source);Identity(Path.GetDirectoryName(source));if(Identity(source).Split(':')[0]!=Identity(folder).Split(':')[0])throw new IOException("다른 볼륨으로의 이동은 안전한 되돌리기를 지원하지 않습니다.");
        }
        // Drop observer: refuses every name clash (a clash only means "no undo record" there).
        internal static MoveEntry Capture(string source,string folder)
        {
            string name=Path.GetFileName(LocalPath(source));return Capture(source,folder,name,false);
        }
        // destName is the final name inside folder. An existing destination is an error
        // unless the caller explicitly chose to overwrite it.
        internal static MoveEntry Capture(string source,string folder,string destName,bool allowExisting)
        {
            source=LocalPath(source);folder=LocalPath(folder);if(string.IsNullOrEmpty(Path.GetFileName(source)))throw new IOException("드라이브 루트 자체는 이동할 수 없습니다.");if(!Directory.Exists(folder))throw new IOException("대상 폴더가 없습니다.");string dest=Path.Combine(folder,destName);
            if(string.Equals(source,dest,StringComparison.OrdinalIgnoreCase)||folder.StartsWith(source+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("같은 위치 또는 항목 자신의 하위 폴더로 이동할 수 없습니다.");
            if(!allowExisting&&(File.Exists(dest)||Directory.Exists(dest)))throw new IOException("대상에 같은 이름이 있습니다. 덮어쓰지 않았습니다: "+dest);
            string id=Identity(source),parent=Identity(Path.GetDirectoryName(source));if(id.Split(':')[0]!=Identity(folder).Split(':')[0])throw new IOException("다른 볼륨으로의 이동은 안전한 되돌리기를 지원하지 않습니다.");
            return new MoveEntry{Source=source,Destination=dest,Identity=id,ParentIdentity=parent};
        }
        internal static string Undo()
        {
            return Locked(delegate{
                var data=Read();if(data.Batches.Count==0)return "되돌릴 앱 이동 기록이 없습니다. 다른 앱의 실행 취소는 호출하지 않았습니다.";
                var batch=data.Batches[data.Batches.Count-1];if(!string.IsNullOrEmpty(batch.Reason))return "최근 작업의 되돌리기를 지원하지 않습니다 · "+batch.Reason;
                if(batch.Items.Count==0)return "되돌릴 이동 항목이 없습니다.";
                var held=new List<SafeFileHandle>();var parents=new List<SafeFileHandle>();
                try{
                    foreach(var entry in batch.Items){LocalPath(entry.Destination);string parent=LocalPath(Path.GetDirectoryName(entry.Source));if(File.Exists(entry.Source)||Directory.Exists(entry.Source))throw new IOException("원래 위치에 같은 이름이 있습니다. 기존 항목을 보존했습니다: "+entry.Source);
                        var directory=HoldParentChain(parent,parents);if(Identity(directory)!=entry.ParentIdentity)throw new IOException("원래 상위 폴더가 이동되거나 교체되었습니다. 복원을 중단했습니다.");var file=Open(entry.Destination,0x10080,3);held.Add(file);if(Identity(file)!=entry.Identity)throw new IOException("이동했던 파일과 현재 항목의 식별자가 다릅니다. 복원을 중단했습니다.");}
                    // Check every entry before the first rename. A partial OS failure remains
                    // in the journal, so retry never applies to unrelated older operations.
                    for(int i=batch.Items.Count-1;i>=0;i--){var entry=batch.Items[i];string name=entry.Source;byte[] bytes=System.Text.Encoding.Unicode.GetBytes(name+"\0");int offset=IntPtr.Size==8?20:12;IntPtr buffer=Marshal.AllocHGlobal(offset+bytes.Length);try{for(int j=0;j<offset;j++)Marshal.WriteByte(buffer,j,0);Marshal.WriteIntPtr(buffer,IntPtr.Size==8?8:4,IntPtr.Zero);Marshal.WriteInt32(buffer,IntPtr.Size==8?16:8,bytes.Length-2);Marshal.Copy(bytes,0,IntPtr.Add(buffer,offset),bytes.Length);if(!SetFileInformationByHandle(held[i],3,buffer,(uint)(offset+bytes.Length)))throw new Win32Exception(Marshal.GetLastWin32Error(),"복원 실패 · 기존 파일을 덮어쓰지 않았습니다. Win32="+Marshal.GetLastWin32Error());batch.Items.RemoveAt(i);Write(data);}finally{Marshal.FreeHGlobal(buffer);}}
                    data.Batches.RemoveAt(data.Batches.Count-1);Write(data);return "최근 파일 이동을 원래 위치로 되돌렸습니다.";
                }finally{foreach(var file in held)file.Dispose();foreach(var directory in parents)directory.Dispose();}
            });
        }
    }
}
