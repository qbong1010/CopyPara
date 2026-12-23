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
                // Unsupported volumes/providers retain the original Shell paste. A barrier
                // makes that limitation explicit instead of undoing an unrelated earlier
                // move. Name clashes are NOT a reason to refuse: Execute asks the user.
                try{foreach(string path in paths)FileMoveHistory.Validate(path,host.LocationPath);}catch(Exception ex){return !Unsupported(host,"Windows 표준 붙여넣기 사용 · 이 경로의 이동 복원은 지원하지 않습니다. "+ex.Message);}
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
        internal static IFileShellItem ShellItem(string path){Guid iid=typeof(IFileShellItem).GUID;IFileShellItem item;Native.Check(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item));return item;}
        internal static bool Execute(ExplorerHost host,string[] paths,string target,bool move)
        {
            if(Busy>0){Notice(host,"다른 파일 작업이 진행 중입니다.");return false;}bool complete=false;
            try{Busy++;string message=null;var outcome=FilePaste.Run(host,paths,target,move);message=outcome.Message;complete=outcome.Complete;Notice(host,message);}
            catch(Exception ex){Notice(host,"파일 작업 실패 · "+ex.Message);}finally{Busy--;Refresh(host);}return complete;
        }
        internal static void MoveDialog(ExplorerHost host){using(var dialog=new FolderBrowserDialog{Description="선택한 항목을 이동할 폴더 · Ctrl+Z로 되돌릴 수 있습니다.",ShowNewFolderButton=false})if(dialog.ShowDialog(host.FindForm())==DialogResult.OK)Execute(host,host.SelectedPaths(),dialog.SelectedPath,true);}
        internal static bool Unsupported(ExplorerHost host,string reason){string barrier;return Unsupported(host,reason,out barrier);}
        internal static bool Unsupported(ExplorerHost host,string reason,out string barrier){barrier=null;try{barrier=FileMoveHistory.Barrier(reason);}catch(Exception ex){Notice(host,"작업을 시작하지 않았습니다 · 이동 기록 저장 실패: "+ex.Message);return false;}Notice(host,"이 작업의 앱 실행 취소는 지원하지 않습니다 · "+reason);return true;}
        // Identities of the selection a Delete is about to act on, or null when
        // "nothing changed" could not be proven afterwards: folders (a partly
        // deleted folder still exists), virtual, network or link items.
        internal static Dictionary<string,string> DeletionSnapshot(ExplorerHost host)
        {
            try{
                var paths=host.SelectedPaths();if(paths.Length==0||paths.Length!=host.ItemCount(true))return null;
                var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach(string path in paths){string full=FileMoveHistory.LocalPath(path);if(!File.Exists(full))return null;files[full]=FileMoveHistory.Identity(full);}
                return files;
            }catch(Exception){return null;}
        }
        // The barrier is written before the Delete runs. It is withdrawn only when
        // Windows reports a user cancel AND every file is still the same file.
        internal static bool WithdrawCancelledDelete(ExplorerHost host,string barrier,Dictionary<string,string> files,int result)
        {
            if(barrier==null||files==null||(result!=unchecked((int)0x80270000)&&result!=unchecked((int)0x800704C7)))return false;
            try{foreach(var file in files)if(!File.Exists(file.Key)||FileMoveHistory.Identity(file.Key)!=file.Value)return false;FileMoveHistory.Withdraw(barrier);}catch(Exception){return false;}
            Notice(host,"삭제를 취소했습니다 · 바뀐 파일이 없어 이전 이동은 그대로 되돌릴 수 있습니다.");return true;
        }
    }
}
