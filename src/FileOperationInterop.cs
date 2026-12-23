using System;
using System.Runtime.InteropServices;
namespace ProjectExplorer
{
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]internal interface IFileShellItem
    {
        [PreserveSig]int BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out IntPtr result);
        [PreserveSig]int GetParent(out IFileShellItem parent);
        [PreserveSig]int GetDisplayName(uint kind,out IntPtr name);
        [PreserveSig]int GetAttributes(uint mask,out uint attributes);
        [PreserveSig]int Compare(IFileShellItem item,uint hint,out int order);
    }
    [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]internal interface IAppFileOperation
    {
        [PreserveSig]int Advise(IAppOperationSink sink,out uint cookie);[PreserveSig]int Unadvise(uint cookie);
        [PreserveSig]int SetOperationFlags(uint flags);[PreserveSig]int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)]string text);[PreserveSig]int SetProgressDialog(IntPtr dialog);[PreserveSig]int SetProperties(IntPtr changes);[PreserveSig]int SetOwnerWindow(IntPtr window);
        [PreserveSig]int ApplyPropertiesToItem(IFileShellItem item);[PreserveSig]int ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)]object items);
        [PreserveSig]int RenameItem(IFileShellItem item,[MarshalAs(UnmanagedType.LPWStr)]string name,IAppOperationSink sink);[PreserveSig]int RenameItems([MarshalAs(UnmanagedType.IUnknown)]object items,[MarshalAs(UnmanagedType.LPWStr)]string name);
        [PreserveSig]int MoveItem(IFileShellItem item,IFileShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,IAppOperationSink sink);[PreserveSig]int MoveItems([MarshalAs(UnmanagedType.IUnknown)]object items,IFileShellItem folder);
        [PreserveSig]int CopyItem(IFileShellItem item,IFileShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,IAppOperationSink sink);[PreserveSig]int CopyItems([MarshalAs(UnmanagedType.IUnknown)]object items,IFileShellItem folder);
        [PreserveSig]int DeleteItem(IFileShellItem item,IAppOperationSink sink);[PreserveSig]int DeleteItems([MarshalAs(UnmanagedType.IUnknown)]object items);
        [PreserveSig]int NewItem(IFileShellItem folder,uint attributes,[MarshalAs(UnmanagedType.LPWStr)]string name,[MarshalAs(UnmanagedType.LPWStr)]string template,IAppOperationSink sink);
        [PreserveSig]int PerformOperations();[PreserveSig]int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
    }
    [ComVisible(true),Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]internal interface IAppOperationSink
    {
        [PreserveSig]int StartOperations();[PreserveSig]int FinishOperations(int result);
        [PreserveSig]int PreRenameItem(uint flags,IFileShellItem item,[MarshalAs(UnmanagedType.LPWStr)]string name);[PreserveSig]int PostRenameItem(uint flags,IFileShellItem item,[MarshalAs(UnmanagedType.LPWStr)]string name,int result,IFileShellItem created);
        [PreserveSig]int PreMoveItem(uint flags,IFileShellItem item,IFileShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name);[PreserveSig]int PostMoveItem(uint flags,IFileShellItem item,IFileShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,int result,IFileShellItem created);
        [PreserveSig]int PreCopyItem(uint flags,IFileShellItem item,IFileShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name);[PreserveSig]int PostCopyItem(uint flags,IFileShellItem item,IFileShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,int result,IFileShellItem created);
        [PreserveSig]int PreDeleteItem(uint flags,IFileShellItem item);[PreserveSig]int PostDeleteItem(uint flags,IFileShellItem item,int result,IFileShellItem created);
        [PreserveSig]int PreNewItem(uint flags,IFileShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name);[PreserveSig]int PostNewItem(uint flags,IFileShellItem folder,[MarshalAs(UnmanagedType.LPWStr)]string name,[MarshalAs(UnmanagedType.LPWStr)]string template,uint attributes,int result,IFileShellItem created);
        [PreserveSig]int UpdateProgress(uint total,uint done);[PreserveSig]int ResetTimer();[PreserveSig]int PauseTimer();[PreserveSig]int ResumeTimer();
    }
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]internal sealed class AppOperationSink:IAppOperationSink
    {
        internal Action<bool,IFileShellItem,IFileShellItem,int> Done;
        public int StartOperations(){return 0;}public int FinishOperations(int result){return 0;}
        public int PreRenameItem(uint f,IFileShellItem i,string n){return 0;}public int PostRenameItem(uint f,IFileShellItem i,string n,int r,IFileShellItem c){return 0;}
        public int PreMoveItem(uint f,IFileShellItem i,IFileShellItem d,string n){return 0;}public int PostMoveItem(uint f,IFileShellItem i,IFileShellItem d,string n,int r,IFileShellItem c){if(Done!=null)Done(true,i,c,r);return 0;}
        public int PreCopyItem(uint f,IFileShellItem i,IFileShellItem d,string n){return 0;}public int PostCopyItem(uint f,IFileShellItem i,IFileShellItem d,string n,int r,IFileShellItem c){if(Done!=null)Done(false,i,c,r);return 0;}
        public int PreDeleteItem(uint f,IFileShellItem i){return 0;}public int PostDeleteItem(uint f,IFileShellItem i,int r,IFileShellItem c){return 0;}
        public int PreNewItem(uint f,IFileShellItem d,string n){return 0;}public int PostNewItem(uint f,IFileShellItem d,string n,string t,uint a,int r,IFileShellItem c){return 0;}
        public int UpdateProgress(uint t,uint d){return 0;}public int ResetTimer(){return 0;}public int PauseTimer(){return 0;}public int ResumeTimer(){return 0;}
    }
}
