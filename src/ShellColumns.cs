using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    [StructLayout(LayoutKind.Sequential)]internal struct PropertyKey{internal Guid Format;internal uint Id;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]internal struct ColumnInfo{internal uint Size,Mask,State,Width,DefaultWidth,IdealWidth;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]internal string Name;}
    [ComImport,Guid("d8ec27bb-3f3b-4042-b10a-4acfd924d453"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]internal interface IColumnManager
    {
        [PreserveSig]int SetColumnInfo(ref PropertyKey key,ref ColumnInfo info);
        [PreserveSig]int GetColumnInfo(ref PropertyKey key,ref ColumnInfo info);
        [PreserveSig]int GetColumnCount(uint flags,out uint count);
        [PreserveSig]int GetColumns(uint flags,[Out,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=2)]PropertyKey[] keys,uint count);
        [PreserveSig]int SetColumns([In,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=1)]PropertyKey[] keys,uint count);
    }
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]internal interface IShellItemName
    {
        [PreserveSig]int BindToHandler(IntPtr bind,ref Guid handler,ref Guid iid,out IntPtr value);
        [PreserveSig]int GetParent(out IntPtr value);
        [PreserveSig]int GetDisplayName(uint kind,out IntPtr value);
        [PreserveSig]int GetAttributes(uint mask,out uint attributes);
    }
    public sealed partial class ExplorerHost
    {
        PropertyKey[] fullColumns;int columnProfile=-1;IntPtr columnsView;
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int ViewItem(IntPtr self,int index,ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)]out object item);
        internal string FullItemName(int index)
        {
            object view=null,item=null;IntPtr unknown=IntPtr.Zero,extended=IntPtr.Zero,text=IntPtr.Zero;
            try{
                view=View(typeof(IFolderView).GUID);unknown=Marshal.GetIUnknownForObject(view);Guid iid=new Guid("1AF3A467-214F-4298-908E-06B03E0B39F9");if(Marshal.QueryInterface(unknown,ref iid,out extended)<0)return null;
                var call=(ViewItem)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(extended),29*IntPtr.Size),typeof(ViewItem));iid=typeof(IShellItemName).GUID;if(call(extended,index,ref iid,out item)<0)return null;
                if(((IShellItemName)item).GetDisplayName(0x80018001,out text)<0)return null;
                uint attributes;bool gotAttributes=((IShellItemName)item).GetAttributes(0x20400000,out attributes)>=0;
                // Archive namespace providers may expose both FOLDER and STREAM.
                // A stream-backed container still represents a file in this row.
                dark.LastResolvedAttributes=gotAttributes?attributes:0;
                dark.LastResolvedFolder=gotAttributes&&(attributes&0x20000000)!=0&&(attributes&0x00400000)==0;
                string value=Marshal.PtrToStringUni(text);int slash=value.LastIndexOf('\\');return slash<0?value:value.Substring(slash+1);
            }catch(COMException){return null;}
            finally{if(text!=IntPtr.Zero)Marshal.FreeCoTaskMem(text);Native.Release(item);if(extended!=IntPtr.Zero)Marshal.Release(extended);if(unknown!=IntPtr.Zero)Marshal.Release(unknown);Native.Release(view);}
        }
        internal bool SetColumnProfile(int profile)
        {
            object view=null;
            try{
                IntPtr hwnd=ViewWindow();if(columnsView!=hwnd){columnsView=hwnd;fullColumns=null;columnProfile=-1;}
                view=View(typeof(IColumnManager).GUID);var columns=(IColumnManager)view;
                if(fullColumns==null){uint count;Native.Check(columns.GetColumnCount(2,out count));if(count==0||count>64)return false;fullColumns=new PropertyKey[count];Native.Check(columns.GetColumns(2,fullColumns,count));}
                int wanted=profile==2?fullColumns.Length:Math.Min(fullColumns.Length,profile==1?2:1);uint visible;Native.Check(columns.GetColumnCount(2,out visible));if(columnProfile==profile&&visible==wanted)return true;
                var keys=new PropertyKey[wanted];Array.Copy(fullColumns,keys,wanted);Native.Check(columns.SetColumns(keys,(uint)wanted));columnProfile=profile;return true;
            }catch(COMException){return false;}finally{Native.Release(view);}
        }
    }
}
