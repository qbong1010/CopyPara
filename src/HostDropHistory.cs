using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ComData=System.Runtime.InteropServices.ComTypes.IDataObject;
namespace ProjectExplorer
{
    [ComVisible(true),Guid("00000122-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]public interface IAppDropTarget
    {
        [PreserveSig]int DragEnter(ComData data,uint keys,POINT point,ref uint effect);[PreserveSig]int DragOver(uint keys,POINT point,ref uint effect);[PreserveSig]int DragLeave();[PreserveSig]int Drop(ComData data,uint keys,POINT point,ref uint effect);
    }
    // Delegate to documented Shell folder drop targets. The observer records
    // only a proven same-volume move; it never implements source deletion.
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]internal sealed class HostDropHistory:IAppDropTarget,IDisposable
    {
        readonly ExplorerHost host;IntPtr registered;object dropObject;IProbeDropTarget drop;ComData current;string folder;bool dragging,disposed;uint offered;
        [DllImport("ole32.dll")]static extern int RegisterDragDrop(IntPtr window,IAppDropTarget target);
        [DllImport("ole32.dll")]static extern int RegisterDragDrop(IntPtr window,IProbeDropTarget target);
        [DllImport("ole32.dll")]static extern int RevokeDragDrop(IntPtr window);
        [DllImport("user32.dll")]static extern bool ScreenToClient(IntPtr window,ref POINT point);
        [StructLayout(LayoutKind.Sequential)]struct Hit{public POINT Point;public uint Flags;public int Item,Subitem,Group;}
        internal HostDropHistory(ExplorerHost view){host=view;}
        internal string Status="not attached";
        internal void Attach()
        {
            if(disposed||dragging||!host.CanInteract||host.ListWindow==IntPtr.Zero)return;if(registered==host.ListWindow&&folder==host.LocationPath)return;
            Detach();try{SetTarget(host.LocationPath);if(drop==null)return;IntPtr window=host.ListWindow;int revoke=RevokeDragDrop(window);if(revoke<0&&revoke!=unchecked((int)0x80040100)){Status="native revoke failed 0x"+revoke.ToString("X8");return;}int hr=RegisterDragDrop(window,(IAppDropTarget)this);if(hr<0){RegisterDragDrop(window,drop);Status="register failed 0x"+hr.ToString("X8");return;}registered=window;Status="native folder target + identity observer";}catch(Exception ex){Status=ex.Message;}
        }
        object FolderTarget(string path)
        {
            object view=null,nativeFolder=null,result=null;try{
                if(string.Equals(path,host.LocationPath,StringComparison.OrdinalIgnoreCase)){view=host.View(typeof(IFolderView).GUID);Guid folderId=typeof(IProbeShellFolder).GUID;Native.Check(((IFolderView)view).GetFolder(ref folderId,out nativeFolder));}
                else{IntPtr pidl;uint attrs;Native.Check(Native.SHParseDisplayName(path,IntPtr.Zero,out pidl,0,out attrs));try{Guid id=typeof(IProbeShellFolder).GUID;Native.Check(SHBindToObject(IntPtr.Zero,pidl,IntPtr.Zero,ref id,out nativeFolder));}finally{Marshal.FreeCoTaskMem(pidl);}}
                Guid target=typeof(IProbeDropTarget).GUID;Native.Check(((IProbeShellFolder)nativeFolder).CreateViewObject(host.ViewWindow(),ref target,out result));return result;
            }finally{Native.Release(nativeFolder);Native.Release(view);}
        }
        [DllImport("shell32.dll")]static extern int SHBindToObject(IntPtr folder,IntPtr pidl,IntPtr context,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out object result);
        void SetTarget(string path){object next=FolderTarget(path);Native.Release(dropObject);dropObject=next;drop=(IProbeDropTarget)next;folder=path;}
        string Target(POINT point){POINT client=point;ScreenToClient(host.ListWindow,ref client);var hit=new Hit{Point=client};IntPtr p=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Hit)));try{Marshal.StructureToPtr(hit,p,false);int index=Native.SendMessage(host.ListWindow,0x1039,IntPtr.Zero,p).ToInt32();if(index>=0){string name=host.FullItemName(index);string path=Path.Combine(host.LocationPath,name);if(Directory.Exists(path))return path;}}finally{Marshal.FreeHGlobal(p);}return host.LocationPath;}
        void Retarget(uint keys,POINT point,ref uint effect){string target=Target(point);if(string.Equals(folder,target,StringComparison.OrdinalIgnoreCase))return;drop.DragLeave();SetTarget(target);uint allowed=offered;drop.DragEnter(current,keys,point,ref allowed);effect=allowed;}
        internal static string[] Paths(ComData data){var f=new System.Runtime.InteropServices.ComTypes.FORMATETC{cfFormat=15,dwAspect=System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT,lindex=-1,tymed=System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL};var m=new System.Runtime.InteropServices.ComTypes.STGMEDIUM();bool acquired=false;try{if(data.QueryGetData(ref f)<0)return new string[0];data.GetData(ref f,out m);acquired=true;uint count=Native.DragQueryFile(m.unionmember,uint.MaxValue,null,0);var result=new string[count];for(uint i=0;i<count;i++){var name=new System.Text.StringBuilder(32768);Native.DragQueryFile(m.unionmember,i,name,(uint)name.Capacity);result[i]=name.ToString();}return result;}finally{if(acquired)Native.ReleaseStgMedium(ref m);}}
        public int DragEnter(ComData data,uint keys,POINT point,ref uint effect){try{dragging=true;current=data;offered=effect;string target=Target(point);if(folder!=target)SetTarget(target);return drop.DragEnter(data,keys,point,ref effect);}catch(Exception ex){effect=0;AppFileCommands.Notice(host,"드롭 준비 실패 · "+ex.Message);return 0;}}
        public int DragOver(uint keys,POINT point,ref uint effect){try{Retarget(keys,point,ref effect);return drop.DragOver(keys,point,ref effect);}catch{effect=0;return 0;}}
        public int DragLeave(){try{return drop==null?0:drop.DragLeave();}finally{dragging=false;current=null;}}
        public int Drop(ComData data,uint keys,POINT point,ref uint effect)
        {
            uint actual=effect;int result=0;bool ownsBusy=false;
            try{if(AppFileCommands.Busy>0){effect=0;AppFileCommands.Notice(host,"파일 작업이 진행 중입니다.");return 0;}AppFileCommands.Busy++;ownsBusy=true;
                // Keep the Shell data object/effect contract intact. Captured source
                // identities and final absence distinguish real moves from copies.
                result=FileMoveHistory.Locked(delegate{
                    string[] paths=Paths(data);MoveEntry[] entries=null;string unsupported=null;try{if(paths.Length==0)throw new IOException("가상 항목 드롭");entries=paths.Select(p=>FileMoveHistory.Capture(p,folder)).ToArray();}catch(Exception ex){unsupported=ex.Message;}
                    var batch=new MoveBatch{Id=Guid.NewGuid().ToString("N"),Reason=unsupported??"드롭 결과를 확인 중입니다."};FileMoveHistory.Add(batch);
                    int hr=drop.Drop(data,keys,point,ref actual);
                    // Native Shell optimized moves can return NONE so the source
                    // will not delete twice. Exact filesystem identities, rather
                    // than only the returned effect, prove that a move happened.
                    if(hr>=0&&entries!=null){foreach(var entry in entries)if(!File.Exists(entry.Source)&&!Directory.Exists(entry.Source)&&(File.Exists(entry.Destination)||Directory.Exists(entry.Destination))&&FileMoveHistory.Identity(entry.Destination)==entry.Identity)batch.Items.Add(entry);batch.Reason=batch.Items.Count==entries.Length?null:batch.Items.Count>0?"일부 드롭 결과를 확인할 수 없어 되돌리기를 지원하지 않습니다.":actual==1?"복사 드롭은 이동 되돌리기의 대상이 아닙니다.":actual==0?"드롭이 취소되었거나 이동 결과를 확인할 수 없습니다.":"드롭 결과를 확인할 수 없어 되돌리기를 지원하지 않습니다.";}
                    else batch.Reason=unsupported??(actual==0?"드롭이 취소되었습니다.":actual==1?"복사 드롭은 이동 되돌리기의 대상이 아닙니다.":"링크·확장 드롭은 이동 되돌리기의 대상이 아닙니다.");
                    FileMoveHistory.Update(batch);AppFileCommands.Notice(host,batch.Reason??"파일 이동 완료 · Ctrl+Z로 이 앱의 이동 되돌리기");return hr;
                });effect=actual;return result;
            }catch(Exception ex){effect=0;AppFileCommands.Notice(host,"드롭 기록 실패 · "+ex.Message);return 0;}finally{if(ownsBusy)AppFileCommands.Busy--;dragging=false;current=null;}
        }
        void Detach(){if(registered!=IntPtr.Zero&&Native.IsWindow(registered)){RevokeDragDrop(registered);try{if(drop!=null)RegisterDragDrop(registered,drop);}catch{}}registered=IntPtr.Zero;Native.Release(dropObject);dropObject=null;drop=null;folder=null;}
        public void Dispose(){if(disposed)return;disposed=true;Detach();}
    }
}
