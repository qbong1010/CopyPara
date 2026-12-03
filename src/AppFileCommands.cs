using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static class AppFileCommands
    {
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,out IFileShellItem item);
        [DllImport("user32.dll")]static extern IntPtr GetFocus();
        [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
        internal static int Busy;
        // Test payload is never installed in the system clipboard. Only a private
        // ProjectExplorerProbe desktop may supply it through reflection.
        internal static System.Windows.Forms.IDataObject IsolatedClipboard=null;
        internal static readonly List<string> ProbeKeyTrace=new List<string>();
        internal static bool TextEditor(IntPtr window){var control=Control.FromHandle(window);if(control is TextBoxBase)return true;var name=new System.Text.StringBuilder(128);Native.GetClassName(window,name,name.Capacity);return name.ToString().IndexOf("edit",StringComparison.OrdinalIgnoreCase)>=0;}
        internal static ExplorerForm Owner(ExplorerHost host){var form=host.FindForm();return form as ExplorerForm??(form==null?null:form.Owner as ExplorerForm);}
        internal static void Notice(ExplorerHost host,string text){var owner=Owner(host);if(owner!=null)owner.ActionNotice(text);var quick=host.FindForm() as QuickDropWindow;if(quick!=null)quick.OperationNotice(text);}
        internal static bool Key(ExplorerHost host,IntPtr window,Keys key)
        {
            if(IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_")){if(ProbeKeyTrace.Count>128)ProbeKeyTrace.RemoveAt(0);ProbeKeyTrace.Add(key+" editor="+TextEditor(window)+" busy="+Busy);}
            if(TextEditor(window))return false;
            if(key==(Keys.Control|Keys.Z)){Undo(host);return true;}
            if(key==(Keys.Control|Keys.V)||key==(Keys.Shift|Keys.Insert))return Paste(host);
            return false;
        }
        internal static void Undo(ExplorerHost host){if(Busy>0){Notice(host,"파일 작업이 끝난 뒤 되돌리세요.");return;}try{Busy++;Notice(host,FileMoveHistory.Undo());Refresh(host);}catch(Exception ex){Notice(host,"이동 되돌리기 실패 · "+ex.Message);}finally{Busy--;}}
        static void Refresh(ExplorerHost host){if(host.CanInteract&&!host.IsDisposed)host.RefreshView();var owner=Owner(host);if(owner!=null&&owner.ActiveHost!=null&&owner.ActiveHost!=host&&owner.ActiveHost.CanInteract)owner.ActiveHost.RefreshView();}
        internal static bool Paste(ExplorerHost host)
        {
            try{
                uint sequence=GetClipboardSequenceNumber();var data=IsolatedRunner.CurrentDesktopName().StartsWith("ProjectExplorerProbe_")&&IsolatedClipboard!=null?IsolatedClipboard:Clipboard.GetDataObject();if(data==null||!data.GetDataPresent(DataFormats.FileDrop))return false;
                var paths=data.GetData(DataFormats.FileDrop) as string[];if(paths==null||paths.Length==0){Notice(host,"붙여넣을 일반 파일이 없습니다.");return true;}
                uint effect=PreferredEffect(data);if(effect!=1&&effect!=2)return !Unsupported(host,"링크·제공자 붙여넣기는 Windows 표준 메뉴를 사용합니다.");
                // Unsupported volumes/providers retain the original Shell paste.
                // A barrier makes that limitation explicit instead of undoing an
                // unrelated earlier move. Name conflicts remain refused here.
                try{foreach(string path in paths)FileMoveHistory.Capture(path,host.LocationPath);}catch(Exception ex){if(ex.Message.Contains("같은 이름")||ex.Message.Contains("같은 위치")||ex.Message.Contains("하위 폴더")){Notice(host,"파일 작업 실패 · "+ex.Message);return true;}return !Unsupported(host,"Windows 표준 붙여넣기 사용 · 이 경로의 이동 복원은 지원하지 않습니다. "+ex.Message);}
                bool moved=Execute(host,paths,host.LocationPath,effect==2);
                // An optimized move must acknowledge only Paste Succeeded. Sending
                // Performed DropEffect=MOVE too can make the source delete again.
                if(moved&&effect==2&&GetClipboardSequenceNumber()==sequence&&data!=IsolatedClipboard){var native=data as System.Runtime.InteropServices.ComTypes.IDataObject;if(native!=null)SetPasteSucceeded(native);}
                return true;
            }catch(Exception ex){Notice(host,"파일 붙여넣기 실패 · "+ex.Message);return true;}
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern ushort RegisterClipboardFormat(string name);
        [DllImport("kernel32.dll")]static extern IntPtr GlobalAlloc(uint flags,UIntPtr bytes);
        [DllImport("kernel32.dll")]static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")]static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")]static extern IntPtr GlobalFree(IntPtr memory);
        static uint PreferredEffect(System.Windows.Forms.IDataObject data)
        {
            var native=data as System.Runtime.InteropServices.ComTypes.IDataObject;
            if(native!=null){var format=new System.Runtime.InteropServices.ComTypes.FORMATETC{cfFormat=unchecked((short)RegisterClipboardFormat("Preferred DropEffect")),dwAspect=System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT,lindex=-1,tymed=System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL};var medium=new System.Runtime.InteropServices.ComTypes.STGMEDIUM();bool acquired=false;try{if(native.QueryGetData(ref format)>=0){native.GetData(ref format,out medium);acquired=true;IntPtr p=GlobalLock(medium.unionmember);if(p!=IntPtr.Zero)try{return unchecked((uint)Marshal.ReadInt32(p));}finally{GlobalUnlock(medium.unionmember);}}}finally{if(acquired)Native.ReleaseStgMedium(ref medium);}}
            object value=data.GetData("Preferred DropEffect");var stream=value as MemoryStream;var bytes=value as byte[];if(stream!=null)bytes=stream.ToArray();if(bytes!=null&&bytes.Length>=4)return BitConverter.ToUInt32(bytes,0);if(value is int)return unchecked((uint)(int)value);if(value is uint)return (uint)value;return 1;
        }
        static void SetPasteSucceeded(System.Runtime.InteropServices.ComTypes.IDataObject data){IntPtr memory=GlobalAlloc(0x42,new UIntPtr(4));if(memory==IntPtr.Zero)return;IntPtr pointer=GlobalLock(memory);if(pointer==IntPtr.Zero){GlobalFree(memory);return;}Marshal.WriteInt32(pointer,2);GlobalUnlock(memory);var format=new System.Runtime.InteropServices.ComTypes.FORMATETC{cfFormat=unchecked((short)RegisterClipboardFormat("Paste Succeeded")),dwAspect=System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT,lindex=-1,tymed=System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL};var medium=new System.Runtime.InteropServices.ComTypes.STGMEDIUM{tymed=System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL,unionmember=memory};try{data.SetData(ref format,ref medium,true);memory=IntPtr.Zero;}finally{if(memory!=IntPtr.Zero)Native.ReleaseStgMedium(ref medium);}}
        internal static string ItemPath(IFileShellItem item){if(item==null)return "";IntPtr name;if(item.GetDisplayName(0x80058000,out name)<0)return "";try{return Marshal.PtrToStringUni(name);}finally{Marshal.FreeCoTaskMem(name);}}
        static IFileShellItem Item(string path){Guid iid=typeof(IFileShellItem).GUID;IFileShellItem item;Native.Check(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item));return item;}
        internal static bool Execute(ExplorerHost host,string[] paths,string target,bool move)
        {
            if(Busy>0){Notice(host,"다른 파일 작업이 진행 중입니다.");return false;}bool complete=false;
            try{Busy++;complete=FileMoveHistory.Locked(delegate{
                if(paths==null||paths.Length==0)throw new IOException("선택한 파일이 없습니다.");if(paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Length)throw new IOException("중복된 항목이 포함되어 있습니다.");
                var captured=paths.Select(p=>FileMoveHistory.Capture(p,target)).ToArray();foreach(var item in captured)if(captured.Any(x=>!ReferenceEquals(x,item)&&item.Source.StartsWith(x.Source+"\\",StringComparison.OrdinalIgnoreCase)))throw new IOException("폴더와 그 하위 항목을 함께 이동할 수 없습니다.");
                var batch=new MoveBatch{Id=Guid.NewGuid().ToString("N"),Reason="파일 작업이 완료되지 않았습니다. 확인할 수 없는 작업은 되돌리지 않습니다."};FileMoveHistory.Add(batch);
                object instance=null;IFileShellItem destination=null;uint cookie=0;int callbackErrors=0;var objects=new List<IFileShellItem>();
                var sink=new AppOperationSink();sink.Moved=delegate(IFileShellItem original,IFileShellItem result,int hr){try{if(hr<0||result==null)return;string source=ItemPath(original),path=ItemPath(result);var entry=captured.FirstOrDefault(x=>string.Equals(x.Source,source,StringComparison.OrdinalIgnoreCase));if(entry==null||FileMoveHistory.Identity(path)!=entry.Identity||File.Exists(entry.Source)||Directory.Exists(entry.Source)){callbackErrors++;return;}entry.Destination=path;batch.Items.Add(entry);FileMoveHistory.Update(batch);}catch{callbackErrors++;}};
                try{
                    instance=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));var operation=(IAppFileOperation)instance;Native.Check(operation.SetOperationFlags(8|0x200|0x400|0x100000));Native.Check(operation.SetOwnerWindow(host.FindForm().Handle));Native.Check(operation.Advise(sink,out cookie));destination=Item(target);
                    foreach(var entry in captured){var item=Item(entry.Source);objects.Add(item);Native.Check(move?operation.MoveItem(item,destination,null,null):operation.CopyItem(item,destination,null,null));}
                    int hr=operation.PerformOperations();bool aborted;Native.Check(operation.GetAnyOperationsAborted(out aborted));
                    if(move&&batch.Items.Count>0&&callbackErrors==0){batch.Reason=null;FileMoveHistory.Update(batch);}else{batch.Reason=move?"완료된 이동의 파일 식별자를 확인할 수 없습니다.":"파일 복사는 이동 되돌리기의 대상이 아닙니다.";FileMoveHistory.Update(batch);}
                    if(hr<0)Marshal.ThrowExceptionForHR(hr);if(aborted)throw new IOException("파일 작업을 취소했습니다. 완료된 이동만 기록했습니다.");if(move&&(batch.Items.Count!=captured.Length||callbackErrors>0))throw new IOException("일부 이동 결과를 확인할 수 없습니다. 기록을 확인하세요.");return true;
                }finally{if(instance!=null&&cookie!=0)((IAppFileOperation)instance).Unadvise(cookie);foreach(var item in objects)Native.Release(item);Native.Release(destination);Native.Release(instance);GC.KeepAlive(sink);}
            });Notice(host,move?"파일 이동 완료 · Ctrl+Z로 이 앱의 이동 되돌리기":"파일 복사 완료 · 복사는 이동 되돌리기 대상이 아닙니다.");}
            catch(Exception ex){Notice(host,"파일 작업 실패 · "+ex.Message);}finally{Busy--;Refresh(host);}return complete;
        }
        internal static void MoveDialog(ExplorerHost host){using(var dialog=new FolderBrowserDialog{Description="선택한 항목을 이동할 폴더 · Ctrl+Z로 되돌릴 수 있습니다.",ShowNewFolderButton=false})if(dialog.ShowDialog(host.FindForm())==DialogResult.OK)Execute(host,host.SelectedPaths(),dialog.SelectedPath,true);}
        internal static bool Unsupported(ExplorerHost host,string reason){try{FileMoveHistory.Barrier(reason);}catch(Exception ex){Notice(host,"작업을 시작하지 않았습니다 · 이동 기록 저장 실패: "+ex.Message);return false;}Notice(host,"이 작업의 앱 실행 취소는 지원하지 않습니다 · "+reason);return true;}
    }
}
