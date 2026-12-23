using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    [ComImport,Guid("000214F4-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IFileContextMenu2
    {
        [PreserveSig]int QueryContextMenu(IntPtr menu,uint index,uint first,uint last,uint flags);[PreserveSig]int InvokeCommand(IntPtr info);[PreserveSig]int GetCommandString(UIntPtr id,uint flags,IntPtr reserved,IntPtr name,uint max);[PreserveSig]int HandleMenuMsg(uint message,IntPtr wp,IntPtr lp);
    }
    [ComImport,Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IFileContextMenu3
    {
        [PreserveSig]int QueryContextMenu(IntPtr menu,uint index,uint first,uint last,uint flags);[PreserveSig]int InvokeCommand(IntPtr info);[PreserveSig]int GetCommandString(UIntPtr id,uint flags,IntPtr reserved,IntPtr name,uint max);[PreserveSig]int HandleMenuMsg(uint message,IntPtr wp,IntPtr lp);[PreserveSig]int HandleMenuMsg2(uint message,IntPtr wp,IntPtr lp,out IntPtr result);
    }
    internal sealed class HostFileMenu:NativeWindow,IDisposable
    {
        readonly ExplorerHost host;IContextMenu active;bool showing,disposed;string editingName;
        internal static ExplorerHost CurrentHost;
        internal static uint LastCommand;
        internal static string LastVerb="";
        static readonly System.Collections.Generic.List<Action> afterMenu=new System.Collections.Generic.List<Action>();
        delegate IntPtr HookProc(int code,IntPtr wp,IntPtr lp);
        readonly HookProc menuKeyHook;
        IntPtr filterHook;
        [DllImport("user32.dll")]static extern IntPtr SetWindowsHookEx(int kind,HookProc callback,IntPtr module,uint thread);
        [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr wp,IntPtr lp);
        [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]static extern bool EndMenu();
        internal static void AfterMenu(Action action){if(CurrentHost==null){action();return;}afterMenu.Add(action);EndMenu();}
        [StructLayout(LayoutKind.Sequential)]struct NotifyHeader{public IntPtr Window;public UIntPtr Id;public int Code;}
        const uint UndoId=0x7ffe,MoveId=0x7fff;
        [StructLayout(LayoutKind.Sequential)]struct InvokeInfo{public int Size,Mask;public IntPtr Owner,Verb,Parameters,Directory;public int Show,Hotkey;public IntPtr Icon;}
        [DllImport("user32.dll")]static extern uint TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr parameters);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool AppendMenu(IntPtr menu,uint flags,UIntPtr id,string text);
        [DllImport("user32.dll")]static extern bool DeleteMenu(IntPtr menu,uint item,uint flags);
        [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr window);
        internal HostFileMenu(ExplorerHost view){host=view;menuKeyHook=FilterMenuKey;}
        IntPtr FilterMenuKey(int code,IntPtr wp,IntPtr lp)
        {
            // TrackPopupMenu has its own native message loop; WinForms message
            // filters cannot see all of its keys. This hook exists only on this
            // UI thread, only during this menu, and is removed before disposal.
            if(code==2&&lp!=IntPtr.Zero){var message=(MSG)Marshal.PtrToStructure(lp,typeof(MSG));if(message.message==0x100||message.message==0x104){Keys key=(Keys)message.wParam.ToInt32()|Control.ModifierKeys;var owner=AppFileCommands.Owner(host);if(key==(Keys.Control|Keys.Z)){AfterMenu(delegate{AppFileCommands.Undo(host);});return new IntPtr(1);}if(owner!=null&&(key==(Keys.Control|Keys.W)||key==(Keys.Control|Keys.N))){owner.HandleShortcut(key);return new IntPtr(1);}}}return CallNextHookEx(filterHook,code,wp,lp);
        }
        internal void Attach(){if(disposed||host.Disposing||host.IsDisposed)return;IntPtr window=host.ListWindow==IntPtr.Zero?IntPtr.Zero:GetParent(host.ListWindow);if(window==Handle)return;if(Handle!=IntPtr.Zero)ReleaseHandle();if(window!=IntPtr.Zero)AssignHandle(window);}
        internal bool Watching{get{return Handle!=IntPtr.Zero&&host.ListWindow!=IntPtr.Zero&&Handle==GetParent(host.ListWindow);}}
        string LabelText(){IntPtr edit=Native.SendMessage(host.ListWindow,0x1018,IntPtr.Zero,IntPtr.Zero);if(edit==IntPtr.Zero)return null;var text=new System.Text.StringBuilder(32768);return Native.GetWindowText(edit,text,text.Capacity)>0?text.ToString():null;}
        const int NoAsync=0x100;
        static int Invoke(IContextMenu menu,IntPtr owner,IntPtr verb,int mask){var invoke=new InvokeInfo{Size=Marshal.SizeOf(typeof(InvokeInfo)),Mask=mask,Owner=owner,Verb=verb,Show=1};IntPtr buffer=Marshal.AllocHGlobal(invoke.Size);try{Marshal.StructureToPtr(invoke,buffer,false);return menu.InvokeCommand(buffer);}finally{Marshal.FreeHGlobal(buffer);}}
        // The Delete key runs the same Shell verb here, synchronously, because the
        // view's own accelerator does not report whether the user cancelled.
        internal static int DeleteSelection(ExplorerHost host,bool permanent)
        {
            object view=null,context=null;IntPtr menu=IntPtr.Zero,verb=IntPtr.Zero;
            using(ShellCallLifetime.Enter())try{
                view=host.View(typeof(IShellView).GUID);Guid iid=typeof(IContextMenu).GUID;Native.Check(((IShellView)view).GetItemObject(1u,ref iid,out context));var commands=(IContextMenu)context;
                menu=Native.CreatePopupMenu();Native.Check(commands.QueryContextMenu(menu,0,1,0x7fff,0));verb=Marshal.StringToHGlobalAnsi("delete");
                return Invoke(commands,host.ViewWindow(),verb,NoAsync|(permanent?0x10000000:0));
            }finally{Marshal.FreeHGlobal(verb);if(menu!=IntPtr.Zero)Native.DestroyMenu(menu);Native.Release(context);Native.Release(view);}
        }
        static string Verb(IContextMenu menu,uint id){IntPtr text=Marshal.AllocHGlobal(1024);try{Marshal.WriteInt16(text,0);return menu.GetCommandString(new UIntPtr(id),4,IntPtr.Zero,text,512)>=0?Marshal.PtrToStringUni(text):"";}finally{Marshal.FreeHGlobal(text);}}
        internal void Show(Point screen,bool keyboard)
        {
            if(disposed||showing||!host.CanInteract)return;object view=null,context=null;IntPtr menu=IntPtr.Zero;
            try{
                showing=true;CurrentHost=host;view=host.View(typeof(IShellView).GUID);Guid iid=typeof(IContextMenu).GUID;Native.Check(((IShellView)view).GetItemObject(host.ItemCount(true)>0?1u:0u,ref iid,out context));active=(IContextMenu)context;menu=Native.CreatePopupMenu();uint options=(Control.ModifierKeys&Keys.Shift)!=0?0x100u:0u;int query=active.QueryContextMenu(menu,0,1,0x7ffd,options);Native.Check(query);int count=query&65535;
                for(uint i=0;i<count;i++)if(IsUndo(Verb(active,i)))DeleteMenu(menu,i+1,0);
                AppendMenu(menu,0x800,UIntPtr.Zero,null);AppendMenu(menu,0,new UIntPtr(UndoId),"이 앱의 최근 이동 되돌리기(&U)\tCtrl+Z");if(host.ItemCount(true)>0)AppendMenu(menu,0,new UIntPtr(MoveId),"폴더로 이동… (되돌리기 지원)");
                if(keyboard)screen=host.PointToScreen(new Point(20,40));filterHook=SetWindowsHookEx(-1,menuKeyHook,IntPtr.Zero,GetCurrentThreadId());uint command=TrackPopupMenuEx(menu,0x100|0x2,screen.X,screen.Y,Handle,IntPtr.Zero);LastCommand=command;LastVerb="";if(command==0)return;
                if(command==UndoId){AppFileCommands.Undo(host);return;}if(command==MoveId){AppFileCommands.MoveDialog(host);return;}
                string verb=Verb(active,command-1);LastVerb=verb;if(IsUndo(verb)){AppFileCommands.Undo(host);return;}if(string.Equals(verb,"paste",StringComparison.OrdinalIgnoreCase)&&AppFileCommands.Paste(host))return;
                // The complete provider menu remains intact. Verbs whose mutation
                // cannot be attributed safely stop our journal, never global undo.
                bool delete=string.Equals(verb,"delete",StringComparison.OrdinalIgnoreCase);var files=delete?AppFileCommands.DeletionSnapshot(host):null;string barrier=null;
                if(!SafeVerb(verb)&&!AppFileCommands.Unsupported(host,"Windows 메뉴의 "+(string.IsNullOrEmpty(verb)?"확장 명령":verb)+" 작업",out barrier))return;
                int mask=(Control.ModifierKeys&Keys.Shift)!=0?0x10000000:0;if(files!=null)mask|=NoAsync;
                int result=Invoke(active,Handle,new IntPtr(command-1),mask);if(!AppFileCommands.WithdrawCancelledDelete(host,barrier,files,result))Native.Check(result);
            }catch(Exception ex){AppFileCommands.Notice(host,"Windows 메뉴를 실행하지 못했습니다 · "+ex.Message);}finally{if(filterHook!=IntPtr.Zero){UnhookWindowsHookEx(filterHook);filterHook=IntPtr.Zero;}active=null;if(menu!=IntPtr.Zero)Native.DestroyMenu(menu);Native.Release(context);Native.Release(view);showing=false;CurrentHost=null;var pending=afterMenu.ToArray();afterMenu.Clear();foreach(var action in pending)action();}
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x4e&&m.LParam!=IntPtr.Zero){var notify=(NotifyHeader)Marshal.PtrToStructure(m.LParam,typeof(NotifyHeader));if(notify.Window==host.ListWindow&&(notify.Code==-109||notify.Code==-111)&&!AppFileCommands.Unsupported(host,"Windows 원본 드래그 · 앱 안 대상에서 확인한 이동만 새로 기록됩니다. 외부 목적지·취소·복사는 이동 되돌리기 대상이 아닙니다.")){m.Result=IntPtr.Zero;return;}}
            if(m.Msg==0x4e&&m.LParam!=IntPtr.Zero){var notify=(NotifyHeader)Marshal.PtrToStructure(m.LParam,typeof(NotifyHeader));if(notify.Window==host.ListWindow){
                // LVN_BEGINLABELEDIT: the Shell fills the edit box while handling it.
                if(notify.Code==-175||notify.Code==-105){editingName=null;base.WndProc(ref m);editingName=LabelText();return;}
                // LVN_ENDLABELEDIT: no text means cancelled, the same text changes
                // nothing. An unknown starting name counts as a rename.
                if(notify.Code==-176||notify.Code==-106){string before=editingName;editingName=null;IntPtr text=Marshal.ReadIntPtr(m.LParam,IntPtr.Size==8?48:32);if(text!=IntPtr.Zero&&!string.Equals(before,notify.Code==-176?Marshal.PtrToStringUni(text):Marshal.PtrToStringAnsi(text),StringComparison.Ordinal)&&!AppFileCommands.Unsupported(host,"Windows 파일 이름 변경은 이동 되돌리기의 대상이 아닙니다.")){m.Result=IntPtr.Zero;return;}}
            }}
            if(active!=null&&(m.Msg==0x117||m.Msg==0x2b||m.Msg==0x2c||m.Msg==0x120)){var cm3=active as IFileContextMenu3;IntPtr result;if(cm3!=null&&cm3.HandleMenuMsg2((uint)m.Msg,m.WParam,m.LParam,out result)==0){m.Result=result;return;}var cm2=active as IFileContextMenu2;if(cm2!=null&&cm2.HandleMenuMsg((uint)m.Msg,m.WParam,m.LParam)==0){m.Result=IntPtr.Zero;return;}}
            if(m.Msg==0x7b&&!showing){long value=m.LParam.ToInt64();Point point=new Point((short)(value&65535),(short)((value>>16)&65535));Show(point,value==-1);m.Result=IntPtr.Zero;return;}
            base.WndProc(ref m);if(m.Msg==0x82&&Handle!=IntPtr.Zero)ReleaseHandle();
        }
        public void Dispose(){disposed=true;if(Handle!=IntPtr.Zero)ReleaseHandle();}
        static bool SafeVerb(string verb){foreach(string value in new[]{"cut","copy","open","openas","opennewwindow","explore","properties","refresh","view","viewdetails","viewlargeicons","viewsmallicons","viewlist","viewtiles","viewcontent","sort","group"})if(string.Equals(value,verb,StringComparison.OrdinalIgnoreCase))return true;return false;}
        static bool IsUndo(string verb){return verb!=null&&verb.StartsWith("undo",StringComparison.OrdinalIgnoreCase);}
    }
}
