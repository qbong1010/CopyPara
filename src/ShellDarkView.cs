using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // Subclasses only this browser's windows, on its UI thread. Hooks are detached
    // before Destroy and on WM_NCDESTROY; no process/global theme changes.
    internal sealed partial class ShellDarkView : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct HDR { public IntPtr hwnd; public UIntPtr id; public int code; }
        [StructLayout(LayoutKind.Sequential)] struct DRAW { public HDR hdr; public uint stage; public IntPtr dc; public RECT rect; public UIntPtr item; public uint state; public IntPtr parameter; }
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetFocus();
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int command);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", EntryPoint="GetWindowLongW")] static extern int GetStyle(IntPtr h, int index);
        [DllImport("user32.dll", EntryPoint="SetWindowLongW")] static extern int SetStyle(IntPtr h, int index, int value);
        [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h, IntPtr rect, bool erase);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetProp(IntPtr h,string name);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT rect);
        [DllImport("comctl32.dll")] static extern bool ImageList_Draw(IntPtr images,int index,IntPtr dc,int x,int y,uint style);
        [DllImport("comctl32.dll")]static extern bool ImageList_DrawEx(IntPtr images,int index,IntPtr dc,int x,int y,int width,int height,int background,int foreground,uint style);
        [StructLayout(LayoutKind.Sequential)]struct ImageDraw{public uint size;public IntPtr images;public int index;public IntPtr dc;public int x,y,width,height,sourceX,sourceY;public int background,foreground;public uint style,rop,state,alpha,effect;}
        [DllImport("comctl32.dll")]static extern bool ImageList_DrawIndirect(ref ImageDraw draw);
        [DllImport("comctl32.dll")] static extern bool ImageList_GetIconSize(IntPtr images,out int width,out int height);
        [StructLayout(LayoutKind.Sequential)] struct ITEM { public uint mask; public int index,sub; public uint state,stateMask; public IntPtr text; public int max,image; public IntPtr parameter; public int indent,group,columns; public IntPtr cols,formats; public int groupIndex; }
        [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr GetItem(IntPtr h,uint msg,IntPtr wp,ref ITEM item);
        readonly Dictionary<IntPtr, Hook> hooks = new Dictionary<IntPtr, Hook>();
        readonly Font itemFont=SystemFonts.MessageBoxFont;
        public IntPtr ListWindow { get; private set; }
        public string Status = "Shell view pending";
        bool contrast;
        bool applying;
        int themeVersion=-1;
        public string Diagnostics { get { return "hooks="+hooks.Count+", textbg="+Native.SendMessage(ListWindow,0x1025,IntPtr.Zero,IntPtr.Zero)+", draws="+draws+", stage="+stage+", struct="+Marshal.SizeOf(typeof(DRAW))+", lastFit="+fitTrace; } }
        int draws; uint stage;
        internal int ThemeDrawsBefore,ThemeDrawsAfter,NativePaints,LastNativePaintVersion,NativePrints,LastNativePrintVersion,RedrawChanges;internal bool ThemeRedraw,RedrawEnabled=true;
        internal int PaintDepth,ThemePaintDepth;internal bool ThemeRedrawEnabled;
        bool customRows;
        IntPtr listPaintDc;
        internal bool LastResolvedFolder;
        internal uint LastResolvedAttributes;
        sealed class CachedItem { public string Text,NativeText,Date,ShortDate,WideDate,Fitted;public string[] Columns;public bool IsFolder;public int FittedWidth=-1; public int Image; public uint State,Attributes;public IntPtr Identity;public DateTime DateRead; }
        readonly Dictionary<int,CachedItem> items=new Dictionary<int,CachedItem>();
        readonly Dictionary<int,CachedItem> nameCache=new Dictionary<int,CachedItem>();
        readonly Queue<int> nameOrder=new Queue<int>();
        int knownItemCount=-1;
        DateTime refreshed=DateTime.MinValue;
        internal void ViewportMoved(){ClearHover();items.Clear();PaintedNameRows=0;refreshed=DateTime.MinValue;}
        internal void ClearItems() { shellIcons.Clear();ViewportMoved();nameCache.Clear();nameOrder.Clear();knownItemCount=-1; }
        void RefreshItems(bool force=false)
        {
            if(!force&&(DateTime.UtcNow-refreshed).TotalMilliseconds<500) return;
            refreshed=DateTime.UtcNow;
            int count=Native.SendMessage(ListWindow,0x1004,IntPtr.Zero,IntPtr.Zero).ToInt32();
            knownItemCount=count;
            if(count==0){refreshed=DateTime.MinValue;return;}
            int mode=Native.SendMessage(ListWindow,0x108F,IntPtr.Zero,IntPtr.Zero).ToInt32();
            var visible=new List<int>();
            int cursor=-1;
            bool plainReport=mode==1&&Native.SendMessage(ListWindow,0x10AF,IntPtr.Zero,IntPtr.Zero)==IntPtr.Zero;
            if(plainReport)
            {
                int top=Native.SendMessage(ListWindow,0x1027,IntPtr.Zero,IntPtr.Zero).ToInt32(),page=Native.SendMessage(ListWindow,0x1028,IntPtr.Zero,IntPtr.Zero).ToInt32();
                for(int i=Math.Max(0,top);i<Math.Min(count,top+page+2);i++)visible.Add(i);
            }
            while(!plainReport&&visible.Count<1000)
            {
                int nextIndex=Native.SendMessage(ListWindow,0x100C,new IntPtr(cursor),new IntPtr(0x40)).ToInt32(); // LVNI_VISIBLEONLY
                if(nextIndex<0 || nextIndex==cursor) break;
                visible.Add(nextIndex); cursor=nextIndex;
            }
            if(visible.Count==0 && count>0)
            {
                int start=mode==1?Native.SendMessage(ListWindow,0x1027,IntPtr.Zero,IntPtr.Zero).ToInt32():0;
                int max=mode==1?Math.Min(count,start+Native.SendMessage(ListWindow,0x1028,IntPtr.Zero,IntPtr.Zero).ToInt32()+2):Math.Min(count,100);
                for(int i=start;i<max;i++) visible.Add(i);
            }
            var next=new Dictionary<int,CachedItem>();
            int columnCount=mode==1?Native.SendMessage(Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero),0x1200,IntPtr.Zero,IntPtr.Zero).ToInt32():0;
            foreach(int i in visible)
            {
                var item=new ITEM {mask=11,index=i,text=Marshal.AllocHGlobal(2048),max=1024,stateMask=0xF04};
                try { GetItem(ListWindow,0x104B,IntPtr.Zero,ref item);string native=Marshal.PtrToStringUni(item.text);CachedItem old;bool cached=nameCache.TryGetValue(i,out old)&&old.NativeText==native&&old.Image==item.image&&old.Identity==item.parameter;string full=cached?old.Text:ResolveName==null?native:ResolveName(i)??native;if(full!=native&&HiddenExtension(full)&&!HiddenExtension(native))full=native;int image=item.image;uint state=item.state;IntPtr identity=item.parameter;DateTime dateRead=DateTime.UtcNow;bool reuseDate=cached&&!string.IsNullOrEmpty(old.Date)&&(dateRead-old.DateRead).TotalMilliseconds<1000;string date;if(reuseDate){date=old.Date;dateRead=old.DateRead;}else{item.sub=1;GetItem(ListWindow,0x104B,IntPtr.Zero,ref item);date=Marshal.PtrToStringUni(item.text);}var current=new CachedItem {Text=full,IsFolder=cached?old.IsFolder:LastResolvedFolder,Attributes=cached?old.Attributes:LastResolvedAttributes,Columns=reuseDate?old.Columns:null,NativeText=native,Date=date,DateRead=dateRead,ShortDate=old!=null&&old.Date==date?old.ShortDate:CompactDate(date),WideDate=old!=null&&old.Date==date?old.WideDate:DateLabel(date,false),Image=image,State=state,Identity=identity,Fitted=old!=null&&old.Text==full?old.Fitted:null,FittedWidth=old!=null&&old.Text==full?old.FittedWidth:-1};next[i]=current;if(!nameCache.ContainsKey(i)){while(nameCache.Count>=128&&nameOrder.Count>0)nameCache.Remove(nameOrder.Dequeue());nameOrder.Enqueue(i);}nameCache[i]=current; }
                finally {Marshal.FreeHGlobal(item.text);}
                if(columnCount>2){var current=next[i];CachedItem previous;bool reuse=nameCache.TryGetValue(i,out previous)&&previous.Columns!=null&&previous.Columns.Length==columnCount&&(DateTime.UtcNow-previous.DateRead).TotalMilliseconds<1000;current.Columns=reuse?previous.Columns:new string[columnCount];if(!reuse){IntPtr text=Marshal.AllocHGlobal(2048);try{for(int c=1;c<columnCount;c++){var cell=new ITEM{mask=1,index=i,sub=c,text=text,max=1024};GetItem(ListWindow,0x104B,IntPtr.Zero,ref cell);current.Columns[c]=Marshal.PtrToStringUni(text);}}finally{Marshal.FreeHGlobal(text);}}}
            }
            bool changed=items.Count!=next.Count;
            foreach(var pair in next) { CachedItem old; if(!items.TryGetValue(pair.Key,out old) || old.Text!=pair.Value.Text || old.Image!=pair.Value.Image || old.State!=pair.Value.State) changed=true; }
            items.Clear(); foreach(var pair in next) items[pair.Key]=pair.Value;
            if(changed) InvalidateRect(ListWindow,IntPtr.Zero,true);
        }
        public void Attach(IntPtr root)
        {
            IntPtr list = IntPtr.Zero;
            Native.EnumChildWindows(root, delegate(IntPtr h, IntPtr p) { var c = new StringBuilder(128); Native.GetClassName(h, c, 128); if (c.ToString() == "SysListView32") list = h; return true; }, IntPtr.Zero);
            if (list == IntPtr.Zero) { ListWindow=IntPtr.Zero;ClearItems();Status = "Shell view does not expose documented list-view colors"; return; }
            bool changed = list != ListWindow || contrast != SystemInformation.HighContrast || themeVersion!=Palette.Version;
            if(list!=ListWindow) { ClearItems(); density=-1;lastWidth=-1;wideWidths=null;manualName=false;RedrawEnabled=GetProp(list,"SysSetRedraw")==IntPtr.Zero; }
            ListWindow = list; contrast = SystemInformation.HighContrast;
            HookWindow(GetParent(list)); HookWindow(list);
            if (changed) Apply();
            if(!contrast) { SyncHeaderVisibility();FitColumns(); RefreshItems(); }
        }
        void SyncHeaderVisibility(){if(ListWindow==IntPtr.Zero)return;IntPtr header=Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero);if(header==IntPtr.Zero)return;bool report=Native.SendMessage(ListWindow,0x108F,IntPtr.Zero,IntPtr.Zero).ToInt32()==1;if(((GetStyle(header,-16)&0x10000000)!=0)!=report)ShowWindow(header,report?5:0);}
        void HookWindow(IntPtr h) { if (h != IntPtr.Zero && !hooks.ContainsKey(h)) hooks[h] = new Hook(this, h); }
        static int Ref(Color c) { return c.R | c.G << 8 | c.B << 16; }
        [DllImport("user32.dll")]static extern bool RedrawWindow(IntPtr hwnd,IntPtr rect,IntPtr region,uint flags);
        internal void RefreshPaletteNow(bool paintVisible)
        {
            if(ListWindow==IntPtr.Zero||!Native.IsWindow(ListWindow))return;
            // Palette-dependent bitmaps and native double-buffered surfaces must
            // be refreshed in this transition, before the caller returns.
            ThemePaintDepth=PaintDepth;ThemeRedrawEnabled=RedrawEnabled;ThemeDrawsBefore=draws;ReleaseLineIcons();Apply();
            bool paused=!RedrawEnabled||GetProp(ListWindow,"SysSetRedraw")!=IntPtr.Zero;
            if(paused&&!paintVisible){ThemeDrawsAfter=draws;return;}
            if(paused)Native.SendMessage(ListWindow,0xB,new IntPtr(1),IntPtr.Zero);
            try{
            IntPtr header=Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero);
            if(header!=IntPtr.Zero)RedrawWindow(header,IntPtr.Zero,IntPtr.Zero,0x185);
            ThemeRedraw=RedrawWindow(ListWindow,IntPtr.Zero,IntPtr.Zero,0x185);ThemeDrawsAfter=draws;
            }finally{if(paused)Native.SendMessage(ListWindow,0xB,IntPtr.Zero,IntPtr.Zero);}
        }
        void Apply()
        {
            if(applying || ListWindow==IntPtr.Zero || !Native.IsWindow(ListWindow)) return;
            applying=true;
            try {
            bool hc = SystemInformation.HighContrast;
            if(rowFont!=IntPtr.Zero)DetailsRowMetrics(!hc&&Native.SendMessage(ListWindow,0x108F,IntPtr.Zero,IntPtr.Zero).ToInt32()==1);
            themeVersion=Palette.Version;
            Native.SetWindowTheme(ListWindow, hc ? null : "", hc ? null : "");
            Native.SendMessage(ListWindow, 0x1001, IntPtr.Zero, new IntPtr(Ref(hc ? SystemColors.Window : Palette.Surface)));
            Native.SendMessage(ListWindow, 0x1024, IntPtr.Zero, new IntPtr(Ref(hc ? SystemColors.WindowText : Palette.Text)));
            Native.SendMessage(ListWindow, 0x1026, IntPtr.Zero, new IntPtr(Ref(hc ? SystemColors.Window : Palette.Surface)));
            Native.SendMessage(ListWindow, 0x108C, new IntPtr(-1), IntPtr.Zero); // LVM_SETSELECTEDCOLUMN: avoid light sort-column fill
            SetStyle(ListWindow, -16, GetStyle(ListWindow, -16) | 8); // LVS_SHOWSELALWAYS
            Native.SendMessage(ListWindow,0x1036,new IntPtr(0x400),new IntPtr(0x400)); // LVS_EX_INFOTIP, retain Shell's other styles
            IntPtr header = Native.SendMessage(ListWindow, 0x101F, IntPtr.Zero, IntPtr.Zero);
            if (header != IntPtr.Zero) { HookWindow(header); Native.SetWindowTheme(header, hc ? null : "", hc ? null : ""); }
            SyncHeaderVisibility();
            Status = hc ? "System high contrast" : "Documented native list colors + scoped NM_CUSTOMDRAW";
            InvalidateRect(ListWindow, IntPtr.Zero, true);
            } finally { applying=false; }
        }
        bool Draw(ref Message m)
        {
            if (m.Msg != 0x4E || m.LParam == IntPtr.Zero || SystemInformation.HighContrast) return false;
            HDR h = (HDR)Marshal.PtrToStructure(m.LParam, typeof(HDR));
            if(h.code==-176||h.code==-106||h.code==-108||h.code==-302||h.code==-322||h.code==-102||h.code==-103||h.code==-104)ClearItems(); // rename, sort, insert/delete
            if(h.code==-101&&(Marshal.ReadInt32(m.LParam,40)&7)!=0)ClearItems(); // text/image/identity, not selection state
            if((h.code==-175||h.code==-105)&&paintFont!=IntPtr.Zero){IntPtr edit=Native.SendMessage(ListWindow,0x1018,IntPtr.Zero,IntPtr.Zero);if(edit!=IntPtr.Zero)Native.SendMessage(edit,0x30,paintFont,new IntPtr(1));}
            if(h.code==-327||h.code==-307)CaptureManualColumns(); // HDN_ENDTRACK, actual native divider drag
            if(h.code==-158&&h.hwnd==ListWindow){InfoTip tip=(InfoTip)Marshal.PtrToStructure(m.LParam,typeof(InfoTip));CachedItem cached;if(items.TryGetValue(tip.item,out cached)&&tip.text!=IntPtr.Zero&&tip.max>0){string text=cached.Text+(string.IsNullOrEmpty(cached.Date)?"":"\r\n"+cached.Date);char[] chars=(text.Length<tip.max?text:text.Substring(0,tip.max-1)).ToCharArray();Marshal.Copy(chars,0,tip.text,chars.Length);Marshal.WriteInt16(tip.text,chars.Length*2,0);m.Result=IntPtr.Zero;return true;}}
            if (h.code != -12) return false;
            if(h.hwnd!=ListWindow) { var name=new StringBuilder(128); Native.GetClassName(h.hwnd,name,128); if(name.ToString()!="SysHeader32") return false; }
            DRAW d = (DRAW)Marshal.PtrToStructure(m.LParam, typeof(DRAW));
            draws++; stage=d.stage;
            bool list = h.hwnd == ListWindow;
            if(list&&paintFont!=IntPtr.Zero)SelectObject(d.dc,paintFont);
            if (d.stage == 1) {
                if(list){listPaintDc=d.dc;FitColumns();int top=Native.SendMessage(ListWindow,0x1027,IntPtr.Zero,IntPtr.Zero).ToInt32(),count=Native.SendMessage(ListWindow,0x1004,IntPtr.Zero,IntPtr.Zero).ToInt32(),page=Native.SendMessage(ListWindow,0x1028,IntPtr.Zero,IntPtr.Zero).ToInt32();if(count>0&&(!items.ContainsKey(top)||!items.ContainsKey(Math.Min(count-1,top+Math.Max(0,page-1)))))RefreshItems(true);customRows=density>=0&&Native.SendMessage(ListWindow,0x108F,IntPtr.Zero,IntPtr.Zero).ToInt32()==1&&Native.SendMessage(ListWindow,0x10AF,IntPtr.Zero,IntPtr.Zero)==IntPtr.Zero&&Native.SendMessage(ListWindow,0x1002,new IntPtr(2),IntPtr.Zero)==IntPtr.Zero&&Native.SendMessage(ListWindow,0x1018,IntPtr.Zero,IntPtr.Zero)==IntPtr.Zero;}
                m.Result = new IntPtr(0x30); return true;
            }
            if(d.stage==2)
            {
                if(list){PaintNames(d.dc);listPaintDc=IntPtr.Zero;customRows=false;}
                else
                {
                    int count=Native.SendMessage(h.hwnd,0x1200,IntPtr.Zero,IntPtr.Zero).ToInt32(); RECT last=RectMessage(h.hwnd,0x1207,count-1,0);
                    using(var g=Graphics.FromHdc(d.dc)) using(var b=new SolidBrush(Palette.HeaderSurface)) g.FillRectangle(b,last.Right,d.rect.Top,Math.Max(0,d.rect.Right-last.Right),Math.Max(0,d.rect.Bottom-d.rect.Top));
                }
                m.Result=IntPtr.Zero; return true;
            }
            if (!list && d.stage == 0x10001)
            {
                var item = new HDITEM { mask = 6, text = Marshal.AllocHGlobal(1024), max = 512 };
                try
                {
                    SendHeader(h.hwnd, 0x120B, new IntPtr((long)d.item.ToUInt64()), ref item);
                    using (Graphics g = Graphics.FromHdc(d.dc))
                    using (var brush = new SolidBrush(Palette.HeaderSurface))
                    {
                        Rectangle r = Rectangle.FromLTRB(d.rect.Left, d.rect.Top, d.rect.Right, d.rect.Bottom);
                        g.FillRectangle(brush, r); r.Inflate(-13, 0);
                        string label=Marshal.PtrToStringUni(item.text);if(density==1&&d.item.ToUInt64()==1)label="수정일";
                        bool date=d.item.ToUInt64()==1;
                        TextRenderer.DrawText(g, label, itemFont, r, Palette.Muted, TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis|(date?TextFormatFlags.Right:0));
                        if((item.format&0x600)!=0)TextRenderer.DrawText(g,(item.format&0x400)!=0?"▴":"▾",itemFont,new Rectangle(date?d.rect.Left+2:d.rect.Right-20,d.rect.Top,16,d.rect.Bottom-d.rect.Top),Palette.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
                    }
                }
                finally { Marshal.FreeHGlobal(item.text); }
                m.Result = new IntPtr(4); return true;
            }
            if (!list) return false;
            if(d.stage==0x10001){FilePaintCount++;if(FilePainted!=null)FilePainted();}
            int index = (int)d.item.ToUInt64();
            // These profiles already paint every visible cell at CDDS_POSTPAINT.
            // Avoid drawing the same Shell text/icons once underneath, then again.
            // Editing, grouped/state-image and uncached rows retain native drawing. Overlay (shortcut)
            // and cut rows are custom-drawn too: their overlay and ghosting come from the Shell image list.
            if(d.stage==0x10001&&customRows&&d.dc==listPaintDc&&items.ContainsKey(index)){m.Result=new IntPtr(4);return true;}
            bool selected = (Native.SendMessage(ListWindow, 0x102C, new IntPtr(index), new IntPtr(2)).ToInt64() & 2) != 0;
            bool focused = GetFocus() == ListWindow;
            if (d.stage == 0x10001 || d.stage == 0x30001)
            {
                Color bg = selected ? (PaneActive ? Palette.SelectionActive : Palette.SelectionInactive) : index==hoverRow?Palette.RowHover:Palette.Surface;
                Color fg = selected ? Palette.Text : Palette.Text;
                Marshal.WriteInt32(m.LParam, Marshal.SizeOf(typeof(DRAW)), Ref(fg));
                Marshal.WriteInt32(m.LParam, Marshal.SizeOf(typeof(DRAW)) + 4, Ref(bg));
                Marshal.WriteInt32(m.LParam, Marshal.SizeOf(typeof(DRAW)) + 16, Ref(bg));
                d.state &= ~17u; Marshal.StructureToPtr(d, m.LParam, false);
                m.Result = new IntPtr(d.stage == 0x10001 ? 0x32 : 0x12); return true;
            }
            if (d.stage == 0x10002 && selected)
            {
                RECT r = new RECT(); IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RECT)));
                try
                {
                    Marshal.StructureToPtr(r, p, false);
                    Native.SendMessage(ListWindow, 0x100E, new IntPtr(index), p);
                    r = (RECT)Marshal.PtrToStructure(p, typeof(RECT));
                    using (Graphics g = Graphics.FromHdc(d.dc))
                    using (var pen = new Pen(focused ? Palette.SelectionEdge : Palette.SelectionIdleEdge, 1))
                    {
                        if (r.Right > r.Left && r.Bottom > r.Top) g.DrawRectangle(pen, r.Left+1, r.Top+1, r.Right-r.Left-3, r.Bottom-r.Top-3);
                        using (var marker = new SolidBrush(Palette.SelectionMark)) g.FillRectangle(marker, r.Left+2, r.Top+3, 2, Math.Max(1,r.Bottom-r.Top-6));
                    }
                }
                finally { Marshal.FreeHGlobal(p); }
                m.Result = IntPtr.Zero; return true;
            }
            return false;
        }
        internal long FilePaintCount;
        internal int PaintedNameRows;
        internal event Action NamesPainted;
        internal event Action FilePainted;
        static RECT RectMessage(IntPtr hwnd,uint message,int index,int kind)
        {
            IntPtr memory=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RECT)));
            try { var r=new RECT { Left=kind }; Marshal.StructureToPtr(r,memory,false); Native.SendMessage(hwnd,message,new IntPtr(index),memory); return (RECT)Marshal.PtrToStructure(memory,typeof(RECT)); }
            finally { Marshal.FreeHGlobal(memory); }
        }
        void PaintNames(IntPtr dc)
        {
            if(Native.SendMessage(ListWindow,0x108F,IntPtr.Zero,IntPtr.Zero).ToInt32()==1){if(customRows)PaintDetailsRows(dc);else if(Native.SendMessage(ListWindow,0x10AF,IntPtr.Zero,IntPtr.Zero)==IntPtr.Zero){if(Native.SendMessage(ListWindow,0x1018,IntPtr.Zero,IntPtr.Zero)!=IntPtr.Zero&&Native.SendMessage(ListWindow,0x1002,new IntPtr(2),IntPtr.Zero)==IntPtr.Zero)PaintFallbackNames(dc);RECT client,head;GetClientRect(ListWindow,out client);GetClientRect(Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero),out head);using(var g=Graphics.FromHdc(dc))PaintDetailsTail(g,client,head.Bottom);}return;}
            PaintFallbackNames(dc);
        }
        void PaintFallbackNames(IntPtr dc)
        {
            int mode=Native.SendMessage(ListWindow,0x108F,IntPtr.Zero,IntPtr.Zero).ToInt32(); // LVM_GETVIEW: 0 icon, 1 details
            bool report=mode==1;
            RECT client; GetClientRect(ListWindow,out client);
            IntPtr header=Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero);
            RECT col=ColumnRect(0);
            RECT headerSize; GetClientRect(header,out headerSize);
            IntPtr images=Native.SendMessage(ListWindow,0x1002,new IntPtr(report?1:0),IntPtr.Zero);
            int iw=16,ih=16; ImageList_GetIconSize(images,out iw,out ih);
            using(var g=Graphics.FromHdc(dc))
            {
                int painted=0;
                var original=g.Save();
                if(report)
                {
                    g.SetClip(new Rectangle(Math.Max(0,col.Left),headerSize.Bottom,Math.Max(0,Math.Min(client.Right,col.Right)-Math.Max(0,col.Left)),Math.Max(0,client.Bottom-headerSize.Bottom)));
                    // Never erase a whole name column while Shell is still supplying
                    // its first items. Uncached rows retain truthful native rendering.
                }
                foreach(int i in new List<int>(items.Keys))
                {
                    CachedItem item; if(!items.TryGetValue(i,out item)) continue;
                    RECT bounds=RectMessage(ListWindow,0x100E,i,0);
                    if(bounds.Bottom<=headerSize.Bottom || bounds.Top>=client.Bottom || bounds.Right<=0 || bounds.Left>=client.Right) continue;
                    bool selected=(Native.SendMessage(ListWindow,0x102C,new IntPtr(i),new IntPtr(2)).ToInt32()&2)!=0;
                    if(!report && !selected) continue;
                    bool focused=GetFocus()==ListWindow;
                    Color bg=selected?(PaneActive?Palette.SelectionActive:Palette.SelectionInactive):i==hoverRow?Palette.RowHover:Palette.Surface;
                    Color fg=PaneActive?Palette.Text:Palette.InactiveText;
                    Rectangle area=Rectangle.FromLTRB(report?col.Left:bounds.Left,bounds.Top,report?col.Right:bounds.Right,bounds.Bottom);
                    using(var b=new SolidBrush(bg)) g.FillRectangle(b,area);
                    painted++;
                    {
                        string text=item.Text;
                        IntPtr hdc=g.GetHdc();
                        try { int icon=report?(int)Math.Round(18*Scale):iw;int x=report?area.Left+5+(iw-icon)/2:area.Left+(area.Width-iw)/2,y=report?area.Top+(area.Height-icon)/2:area.Top+2;uint style=1 | (item.State&0xF00) | ((item.State&4)!=0?4u:0u);if(report){var draw=new ImageDraw{size=(uint)Marshal.SizeOf(typeof(ImageDraw)),images=images,index=item.Image,dc=hdc,x=x,y=y,width=icon,height=icon,background=-1,foreground=Ref(Palette.Surface),style=style|0x2000,state=Palette.IsDark?8u:0u,alpha=Palette.IsDark?205u:255u};ImageList_DrawIndirect(ref draw);}else if(Palette.IsDark)ImageList_DrawEx(images,item.Image,hdc,x,y,0,0,-1,Ref(Palette.Surface),style|2);else ImageList_Draw(images,item.Image,hdc,x,y,style); }
                        finally {g.ReleaseHdc(hdc);}
                        Rectangle label=report?new Rectangle(area.Left+iw+9,area.Top,Math.Max(0,area.Width-iw-12),area.Height):new Rectangle(area.Left+2,area.Top+ih+5,Math.Max(0,area.Width-4),Math.Max(0,area.Height-ih-5));
                        if(report){if(item.FittedWidth!=label.Width){item.Fitted=MiddleName(text,itemFont,label.Width-4);item.FittedWidth=label.Width;}text=item.Fitted;}
                        TextRenderer.DrawText(g,text,itemFont,label,fg,TextFormatFlags.PreserveGraphicsClipping|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|(report?TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine:TextFormatFlags.HorizontalCenter|TextFormatFlags.WordBreak));
                        if(selected)
                        {
                            using(var pen=new Pen(focused?Palette.SelectionEdge:Palette.SelectionIdleEdge,1)) g.DrawRectangle(pen,area.Left+1,area.Top+1,Math.Max(1,area.Width-3),Math.Max(1,area.Height-3));
                            using(var marker=new SolidBrush(PaneActive?Palette.SelectionMark:Palette.SelectionIdleEdge)) g.FillRectangle(marker,area.Left+2,area.Top+3,2,Math.Max(1,area.Height-6));
                        }
                    }
                }
                g.Restore(original);
                if(report&&density==1)
                {
                    RECT date=ColumnRect(1);g.SetClip(new Rectangle(Math.Max(0,date.Left),headerSize.Bottom,Math.Max(0,Math.Min(client.Right,date.Right)-Math.Max(0,date.Left)),Math.Max(0,client.Bottom-headerSize.Bottom)));
                    foreach(var entry in items){RECT row=RectMessage(ListWindow,0x100E,entry.Key,0);if(row.Bottom<=headerSize.Bottom||row.Top>=client.Bottom)continue;bool selected=(Native.SendMessage(ListWindow,0x102C,new IntPtr(entry.Key),new IntPtr(2)).ToInt32()&2)!=0;Rectangle cell=Rectangle.FromLTRB(date.Left,row.Top,date.Right,row.Bottom);Color bg=selected?(PaneActive?Palette.SelectionActive:Palette.SelectionInactive):entry.Key==hoverRow?Palette.RowHover:Palette.Surface;using(var b=new SolidBrush(bg))g.FillRectangle(b,cell);cell.Inflate(-9,0);TextRenderer.DrawText(g,entry.Value.ShortDate,itemFont,cell,Palette.Muted,TextFormatFlags.PreserveGraphicsClipping|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);}
                }
                PaintedNameRows=painted;if(painted>0&&NamesPainted!=null)NamesPainted();
            }
        }
        [StructLayout(LayoutKind.Sequential)] struct HDITEM { public uint mask; public int width; public IntPtr text, bitmap; public int max, format; public IntPtr parameter; public int image, order, type; public IntPtr filter; public uint state; }
        [StructLayout(LayoutKind.Sequential)]struct InfoTip{public HDR hdr;public uint flags;public IntPtr text;public int max,item,sub;public IntPtr parameter;}
        [DllImport("user32.dll", EntryPoint="SendMessageW")] static extern IntPtr SendHeader(IntPtr h, uint message, IntPtr index, ref HDITEM item);
        sealed class Hook : NativeWindow
        {
            readonly ShellDarkView owner;
            public Hook(ShellDarkView o, IntPtr h) { owner = o; AssignHandle(h); }
            protected override void WndProc(ref Message m)
            {
                bool painting=m.HWnd==owner.ListWindow&&m.Msg==15;if(painting)owner.PaintDepth++;
                try{
                if(m.HWnd==owner.ListWindow&&m.Msg==15){owner.NativePaints++;owner.LastNativePaintVersion=Palette.Version;}
                if(m.HWnd==owner.ListWindow&&(m.Msg==0x317||m.Msg==0x318)){owner.NativePrints++;owner.LastNativePrintVersion=Palette.Version;}
                if(m.HWnd==owner.ListWindow&&m.Msg==0xB){owner.RedrawChanges++;owner.RedrawEnabled=m.WParam!=IntPtr.Zero;}
                if(m.HWnd==owner.ListWindow&&(m.Msg==5||m.Msg==0x114||m.Msg==0x115||m.Msg==0x20A||m.Msg==0x20E||m.Msg==0x1014||m.Msg==0x108E))owner.ClearHover();
                if(m.HWnd==owner.ListWindow&&(m.Msg==0x102F||m.Msg==0x1030||m.Msg==0x1051||m.Msg==0x1074||m.Msg==0x102E))owner.ClearItems();
                if(owner.Draw(ref m)) return;
                base.WndProc(ref m);
                if (m.Msg == 0x82) { owner.hooks.Remove(m.HWnd); ReleaseHandle(); return; }
                if(m.HWnd==owner.ListWindow){if(m.Msg==5)owner.FitColumns();if(m.Msg==0x200)owner.TrackHover(m.LParam,false);if(m.Msg==0x2A3)owner.TrackHover(IntPtr.Zero,true);}
                if ((m.Msg == 7 || m.Msg == 8) && m.HWnd == owner.ListWindow) InvalidateRect(m.HWnd, IntPtr.Zero, true);
                if (m.Msg == 0x31A || m.Msg == 0x15) { owner.contrast = SystemInformation.HighContrast; owner.Apply(); }
                }finally{if(painting)owner.PaintDepth--;}
            }
            public void Detach() { if (Handle != IntPtr.Zero) ReleaseHandle(); }
        }
        public void Dispose() { foreach (Hook h in new List<Hook>(hooks.Values)) h.Detach(); hooks.Clear();ClearItems();ReleaseRowFonts();ReleaseLineIcons();shellIcons.Dispose(); ListWindow = IntPtr.Zero; itemFont.Dispose();numberFont.Dispose();badgeFont.Dispose(); }
    }
}
