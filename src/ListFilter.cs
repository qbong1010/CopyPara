using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // The documented defview collection interface. Only AddObject/RemoveObject/SetRedraw are called;
    // the earlier slots exist to keep the vtable order.
    [ComImport, Guid("37A378C0-F82D-11CE-AE65-08002B2E1262"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellFolderView
    {
        [PreserveSig] int Rearrange(IntPtr parameter);
        [PreserveSig] int GetArrangeParam(out IntPtr parameter);
        [PreserveSig] int ArrangeGrid();
        [PreserveSig] int AutoArrange();
        [PreserveSig] int GetAutoArrange();
        [PreserveSig] int AddObject(IntPtr pidl, out uint item);
        [PreserveSig] int GetObject(out IntPtr pidl, uint item);
        [PreserveSig] int RemoveObject(IntPtr pidl, out uint item);
        [PreserveSig] int GetObjectCount(out uint count);
        [PreserveSig] int SetObjectCount(uint count, uint flags);
        [PreserveSig] int UpdateObject(IntPtr oldPidl, IntPtr newPidl, out uint item);
        [PreserveSig] int RefreshObject(IntPtr pidl, out uint item);
        [PreserveSig] int SetRedraw(int redraw);
    }

    public sealed partial class ExplorerHost
    {
        // Hides items whose name does not contain the text. The files are not touched; Refresh brings
        // every item back. Returns how many items stay visible, or -1 when this view cannot filter.
        internal int HideUnmatched(string text)
        {
            object view = null, collection = null;
            var hidden = new List<IntPtr>();
            try
            {
                view = View(typeof(IFolderView).GUID); var folder = (IFolderView)view;
                collection = View(typeof(IShellView).GUID); var items = collection as IShellFolderView;
                if (items == null) return -1;
                int count; Native.Check(folder.ItemCount(2u, out count));
                for (int i = 0; i < count; i++)
                {
                    string name = FullItemName(i);
                    if (name == null || name.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0) continue;
                    IntPtr pidl; if (folder.Item(i, out pidl) >= 0 && pidl != IntPtr.Zero) hidden.Add(pidl);
                }
                if (hidden.Count > 0)
                {
                    items.SetRedraw(0);
                    try { uint index; foreach (IntPtr pidl in hidden) items.RemoveObject(pidl, out index); }
                    finally { items.SetRedraw(1); }
                    dark.ClearItems(); ApplyTheme(); if (ListWindow != IntPtr.Zero) Native.RedrawWindow(ListWindow, IntPtr.Zero, IntPtr.Zero, 0x185);
                }
                int visible; Native.Check(folder.ItemCount(2u, out visible)); return visible;
            }
            catch (COMException) { return -1; }
            catch (InvalidOperationException) { return -1; }
            finally { foreach (IntPtr pidl in hidden) Marshal.FreeCoTaskMem(pidl); Native.Release(collection); Native.Release(view); }
        }
    }

    // Toolbar search: a name filter over the active pane's current folder (no recursion, no index).
    public sealed partial class ExplorerForm
    {
        Timer filterTimer;
        ExplorerHost filterHost; int filterComplete, filterTotal, filterShown, filterWait;
        string filterApplied = "";
        internal string FilterStatus { get { return filterHost == null ? null : "이름 필터 '" + filterApplied + "' · " + filterShown.ToString("N0") + " / " + filterTotal.ToString("N0") + "개 표시 · Esc로 해제"; } }
        internal string SearchQuery { get { return searchText == null ? "" : searchText.Text; } set { if (searchText != null) searchText.Text = value; } }

        void QueueFilter()
        {
            if (filterTimer == null)
            {
                filterTimer = new Timer { Interval = 180 }; filterTimer.Tick += delegate { ApplyFilterNow(); };
                Disposed += delegate { filterTimer.Dispose(); };
            }
            filterTimer.Stop(); filterTimer.Start();
        }

        internal void ApplyFilterNow()
        {
            if (filterTimer != null) filterTimer.Stop();
            if (formResourcesDisposed || IsDisposed || searchText == null) return;
            string text = searchText.Text.Trim(); var host = ActiveHost;
            if (text.Length == 0) { RestoreFiltered(); return; }
            if (host == null || !host.CanInteract) return;
            try
            {
                if (filterHost != host)
                {
                    RestoreFiltered();
                    filterTotal = host.ItemCount(false); filterHost = host; filterComplete = host.CompleteCount; filterApplied = ""; filterWait = 0;
                }
                // A wider query needs the hidden items back first; the Shell repopulates asynchronously.
                if (filterApplied.Length > 0 && text.IndexOf(filterApplied, StringComparison.CurrentCultureIgnoreCase) < 0)
                {
                    host.RefreshView(); filterApplied = ""; filterWait = 0; filterTimer.Start(); return;
                }
                if (filterApplied.Length == 0 && host.ItemCount(false) < filterTotal && ++filterWait < 15) { filterTimer.Start(); return; }
                if (filterApplied.Length == 0) filterTotal = host.ItemCount(false);
                int shown = host.HideUnmatched(text);
                if (shown < 0) { filterHost = null; ActionNotice("이 보기에서는 이름 필터를 사용할 수 없습니다."); return; }
                filterApplied = text; filterShown = shown; selectionKey = ""; notice = ""; UpdateState();
            }
            catch (COMException) { filterHost = null; }
        }

        void RestoreFiltered()
        {
            var host = filterHost; bool hid = host != null && filterApplied.Length > 0;
            ForgetState();
            if (hid && !host.IsDisposed && host.CanInteract && host.CompleteCount > 0) try { host.RefreshView(); selectionKey = ""; } catch (COMException) { }
        }
        void ForgetState() { filterHost = null; filterApplied = ""; }
        // Refresh/F5 shows everything again, so the field must not claim a filter that is gone.
        void ForgetFilter() { ForgetState(); if (searchText != null && searchText.TextLength > 0) searchText.Clear(); if (filterTimer != null) filterTimer.Stop(); }
        internal void ClearSearch() { if (searchText == null) return; searchText.Clear(); ApplyFilterNow(); }

        // Another pane, tab, project or folder became current: the filter belongs to the old list.
        void SyncFilter()
        {
            if (filterHost == null) return;
            if (filterHost == ActiveHost && !filterHost.IsDisposed && filterHost.CompleteCount == filterComplete) return;
            // A navigated host already shows its new folder in full; only a list left behind needs its items back.
            if (filterHost == ActiveHost) ForgetState(); else RestoreFiltered();
            if (searchText != null) searchText.Clear(); if (filterTimer != null) filterTimer.Stop();
        }
    }
}
