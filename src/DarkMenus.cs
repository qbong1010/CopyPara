using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal sealed class DarkMenuColors:ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground{get{return Palette.Surface;}}
        public override Color MenuBorder{get{return Palette.Line;}}
        public override Color ImageMarginGradientBegin{get{return Palette.Surface;}}
        public override Color ImageMarginGradientMiddle{get{return Palette.Surface;}}
        public override Color ImageMarginGradientEnd{get{return Palette.Surface;}}
        public override Color MenuItemSelected{get{return Palette.Hover;}}
        public override Color MenuItemBorder{get{return Palette.Line;}}
        public override Color MenuItemSelectedGradientBegin{get{return Palette.Hover;}}
        public override Color MenuItemSelectedGradientEnd{get{return Palette.Hover;}}
        public override Color SeparatorDark{get{return Palette.Line;}}
        public override Color SeparatorLight{get{return Palette.Line;}}
        public override Color CheckBackground{get{return Palette.Hover;}}
        public override Color CheckSelectedBackground{get{return Palette.Hover;}}
    }
    internal sealed class DarkMenuRenderer:ToolStripProfessionalRenderer
    {
        internal DarkMenuRenderer():base(new DarkMenuColors()){RoundedEdges=false;}
        // Windows 11: small DWM corners and a DWM border in the line colour replace
        // the square GDI border. Older builds keep the ToolStrip border.
        protected override void Initialize(ToolStrip toolStrip)
        {
            base.Initialize(toolStrip);var popup=toolStrip as ToolStripDropDown;
            if(popup!=null){popup.Opened-=RoundOnOpen;popup.Opened+=RoundOnOpen;}
        }
        static void RoundOnOpen(object sender,EventArgs e){Win11.RoundPopup(sender as ToolStripDropDown);}
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){if(Win11.Enabled&&e.ToolStrip is ToolStripDropDown)return;base.OnRenderToolStripBorder(e);}
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){e.TextColor=e.Item.Enabled?Palette.Text:Palette.Muted;base.OnRenderItemText(e);}
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){e.ArrowColor=Palette.Muted;base.OnRenderArrow(e);}
        // Inset, rounded hover row (Onlook: 5px item radius inside an 8px menu).
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if(SystemInformation.HighContrast||!(e.ToolStrip is ToolStripDropDown)){base.OnRenderMenuItemBackground(e);return;}
            if(!e.Item.Selected||!e.Item.Enabled)return;
            float s=e.ToolStrip.DeviceDpi/96f;var r=new RectangleF(Tokens.Space4*s,1*s,e.Item.Width-2*Tokens.Space4*s,e.Item.Height-2*s);
            var smoothing=e.Graphics.SmoothingMode;e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var path=Palette.Round(r,Tokens.RadiusItem*s))using(var brush=new SolidBrush(Palette.Hover))e.Graphics.FillPath(brush,path);
            e.Graphics.SmoothingMode=smoothing;
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){TextRenderer.DrawText(e.Graphics,"✓",SystemFonts.MenuFont,e.ImageRectangle,Palette.Text,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);}
    }
    // A thread-local, documented owner-draw adapter. Standard HMENU items keep
    // their IDs/verbs, native TrackPopupMenu keyboard handling and submenu events.
    // Pre-existing provider owner-draw items are forwarded unchanged.
    internal sealed class DarkShellMenus:IDisposable
    {
        [DllImport("gdi32.dll")]static extern int SaveDC(IntPtr dc);
        [DllImport("gdi32.dll")]static extern bool RestoreDC(IntPtr dc,int saved);
        [StructLayout(LayoutKind.Sequential)] struct RET{public IntPtr result,lp,wp;public uint msg;public IntPtr hwnd;}
        [StructLayout(LayoutKind.Sequential)] struct MENUITEM{public uint size,mask,type,state,id;public IntPtr sub,checkedBitmap,uncheckedBitmap;public UIntPtr data;public IntPtr text;public uint length;public IntPtr bitmap;}
        [StructLayout(LayoutKind.Sequential)] struct MENUINFO{public uint size,mask,style,height;public IntPtr brush;public uint help;public UIntPtr data;}
        [StructLayout(LayoutKind.Sequential)] struct DRAWITEM{public uint ctl,id,item,action,state;public IntPtr window,dc;public RECT rect;public UIntPtr data;}
        [StructLayout(LayoutKind.Sequential)] struct MEASURE{public uint ctl,id,item,width,height;public UIntPtr data;}
        delegate IntPtr HookProc(int code,IntPtr wp,IntPtr lp);
        delegate bool EnumProc(IntPtr window,IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id,HookProc proc,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr wp,IntPtr lp);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]static extern bool EnumThreadWindows(uint thread,EnumProc callback,IntPtr data);
        [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr menu);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMenuItemInfo(IntPtr menu,uint index,bool position,ref MENUITEM item);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetMenuItemInfo(IntPtr menu,uint index,bool position,ref MENUITEM item);
        [DllImport("user32.dll")] static extern bool SetMenuInfo(IntPtr menu,ref MENUINFO info);
        [DllImport("user32.dll")] static extern bool IsMenu(IntPtr menu);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        sealed class Item{internal IntPtr Menu;internal int Index;internal MENUITEM Original;internal string Text;internal bool NativeDraw;}
        readonly Dictionary<ulong,Item> items=new Dictionary<ulong,Item>();
        readonly Dictionary<IntPtr,OwnerHook> owners=new Dictionary<IntPtr,OwnerHook>();
        readonly Dictionary<IntPtr,PopupHook> popups=new Dictionary<IntPtr,PopupHook>();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder text,int max);
        [DllImport("user32.dll")]static extern IntPtr GetWindowDC(IntPtr h);
        [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr h,IntPtr dc);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out RECT r);
        [DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr destination,int x,int y,int width,int height,IntPtr source,int sx,int sy,uint rop);
        readonly HookProc callback;
        readonly HookProc createCallback;
        readonly Timer popupTimer=new Timer {Interval=30};
        IntPtr hook,createHook,brush;
        int brushVersion=-1;
        ulong serial=0x50450000;
        internal int ThemedPopups,ForwardedOwnerDraw;
        internal IntPtr LastMenu {get;private set;}
        internal int FirstSubmenuIndex {get{int index=int.MaxValue;foreach(var p in items)if(p.Value.Menu==LastMenu&&p.Value.Original.sub!=IntPtr.Zero)index=Math.Min(index,p.Value.Index);return index==int.MaxValue?-1:index;}}
        internal int FirstSubmenuKeySteps {get{int index=FirstSubmenuIndex,count=0;foreach(var p in items)if(p.Value.Menu==LastMenu&&p.Value.Index<index&&(p.Value.Original.type&0x800)==0&&(p.Value.Original.state&3)==0)count++;return count;}}
        internal int HighlightedItemIndex{get{int count=GetMenuItemCount(LastMenu);for(int i=0;i<count;i++){var item=new MENUITEM{size=(uint)Marshal.SizeOf(typeof(MENUITEM)),mask=1};if(GetMenuItemInfo(LastMenu,(uint)i,true,ref item)&&(item.state&0x80)!=0)return i;}return -1;}}
        internal int PopupWindowCount{get{return popups.Count;}}
        internal DarkShellMenus()
        {
            callback=AfterMessage;createCallback=BeforeCreate;brush=CreateSolidBrush(0x27211D);hook=SetWindowsHookEx(12,callback,IntPtr.Zero,GetCurrentThreadId());createHook=SetWindowsHookEx(5,createCallback,IntPtr.Zero,GetCurrentThreadId());
            popupTimer.Tick+=delegate{if(ThemedPopups>0&&!SystemInformation.HighContrast)EnumThreadWindows(GetCurrentThreadId(),delegate(IntPtr h,IntPtr p){AttachPopup(h);return true;},IntPtr.Zero);};popupTimer.Start();
        }
        IntPtr BeforeCreate(int code,IntPtr wp,IntPtr lp){if(code==3&&!SystemInformation.HighContrast)AttachPopup(wp);return CallNextHookEx(createHook,code,wp,lp);}
        void AttachPopup(IntPtr window)
        {
            var name=new System.Text.StringBuilder(64);GetClassName(window,name,64);
            if(name.ToString()=="#32768"&&!popups.ContainsKey(window)){popups[window]=new PopupHook(this,window);FilterPopup(window,IntPtr.Zero);}
        }
        IntPtr AfterMessage(int code,IntPtr wp,IntPtr lp)
        {
            if(code>=0&&!SystemInformation.HighContrast)
            {
                RET m=(RET)Marshal.PtrToStructure(lp,typeof(RET));
                if(m.msg==0x117&&IsMenu(m.wp))Theme(m.wp,m.hwnd);
                if(m.msg==1||m.msg==0x47||m.msg==0x18||m.msg==0xF||m.msg==0x85||m.msg==0x317)
                {
                    var name=new System.Text.StringBuilder(64);GetClassName(m.hwnd,name,64);
                    if(name.ToString()=="#32768"&&!popups.ContainsKey(m.hwnd))
                    {
                        popups[m.hwnd]=new PopupHook(this,m.hwnd);
                        if(m.msg==0xF||m.msg==0x85||m.msg==0x317)FilterPopup(m.hwnd,m.msg==0x317?m.wp:IntPtr.Zero);
                    }
                }
            }
            return CallNextHookEx(hook,code,wp,lp);
        }
        void Theme(IntPtr menu,IntPtr owner)
        {
            if(brushVersion!=Palette.Version){if(brush!=IntPtr.Zero)DeleteObject(brush);Color c=Palette.Surface;brush=CreateSolidBrush((uint)(c.R|c.G<<8|c.B<<16));brushVersion=Palette.Version;}
            LastMenu=menu;
            if(!owners.ContainsKey(owner))owners[owner]=new OwnerHook(this,owner);
            var info=new MENUINFO{size=(uint)Marshal.SizeOf(typeof(MENUINFO)),mask=2,brush=brush};SetMenuInfo(menu,ref info);ThemedPopups++;
            int count=GetMenuItemCount(menu);
            for(int i=0;i<count;i++)
            {
                var item=new MENUITEM{size=(uint)Marshal.SizeOf(typeof(MENUITEM)),mask=0x1E7,text=Marshal.AllocHGlobal(4096),length=2048};
                Marshal.WriteInt16(item.text,0);
                try
                {
                    if(!GetMenuItemInfo(menu,(uint)i,true,ref item))continue;
                    var entry=new Item{Menu=menu,Index=i,Original=item,Text=(item.type&0x100)!=0?"":Marshal.PtrToStringUni(item.text)};
                    if((item.type&0x100)!=0)
                    {
                        bool tracked=false;foreach(var p in items)if(p.Value.Menu==menu&&p.Value.Index==i){tracked=true;break;}
                        if(!tracked){entry.NativeDraw=true;items[++serial]=entry;ForwardedOwnerDraw++;}continue;
                    }
                    ulong key=++serial;var change=new MENUITEM{size=item.size,mask=0x120,type=item.type|0x100,data=new UIntPtr(key)};
                    if(SetMenuItemInfo(menu,(uint)i,true,ref change))items[key]=entry;
                }
                finally{Marshal.FreeHGlobal(item.text);}
            }
        }
        void Restore(IntPtr menu)
        {
            var remove=new List<ulong>();foreach(var pair in items)if(pair.Value.Menu==menu)
            {
                if(!pair.Value.NativeDraw&&IsMenu(menu)){var old=pair.Value.Original;old.mask=0x120;SetMenuItemInfo(menu,(uint)pair.Value.Index,true,ref old);}remove.Add(pair.Key);
            }
            foreach(ulong key in remove)items.Remove(key);
        }
        bool Handle(ref Message m)
        {
            if(m.Msg==0x125){Restore(m.WParam);return false;}
            if(m.Msg==0x2C)
            {
                MEASURE d=(MEASURE)Marshal.PtrToStructure(m.LParam,typeof(MEASURE));Item item;
                if(d.ctl!=1||!items.TryGetValue(d.data.ToUInt64(),out item))return false;
                bool separator=(item.Original.type&0x800)!=0;
                d.height=(uint)(separator?9:Math.Max(25,SystemFonts.MenuFont.Height+10));d.width=(uint)(TextRenderer.MeasureText(item.Text??"",SystemFonts.MenuFont).Width+66);
                Marshal.StructureToPtr(d,m.LParam,false);m.Result=new IntPtr(1);return true;
            }
            if(m.Msg==0x2B)
            {
                DRAWITEM d=(DRAWITEM)Marshal.PtrToStructure(m.LParam,typeof(DRAWITEM));Item item;
                if(d.ctl!=1||!items.TryGetValue(d.data.ToUInt64(),out item))return false;
                bool selected=(d.state&1)!=0,disabled=(d.state&6)!=0;
                Rectangle r=Rectangle.FromLTRB(d.rect.Left,d.rect.Top,d.rect.Right,d.rect.Bottom);
                using(var g=Graphics.FromHdc(d.dc))using(var bg=new SolidBrush(selected?Palette.Hover:Palette.Surface))
                {
                    g.FillRectangle(bg,r);
                    if((item.Original.type&0x800)!=0){using(var pen=new Pen(Palette.Line))g.DrawLine(pen,r.Left+12,r.Top+r.Height/2,r.Right-12,r.Top+r.Height/2);}
                    else
                    {
                        Color fg=disabled?Palette.Muted:Palette.Text;string text=item.Text??"";string[] parts=text.Split('\t');
                        var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|((d.state&0x100)!=0?TextFormatFlags.HidePrefix:0);
                        TextRenderer.DrawText(g,parts[0],SystemFonts.MenuFont,new Rectangle(r.Left+31,r.Top,Math.Max(0,r.Width-52),r.Height),fg,flags);
                        if(parts.Length>1)TextRenderer.DrawText(g,parts[1],SystemFonts.MenuFont,new Rectangle(r.Left+31,r.Top,r.Width-50,r.Height),Palette.Muted,flags|TextFormatFlags.Right);
                        if((d.state&8)!=0)TextRenderer.DrawText(g,"✓",SystemFonts.MenuFont,new Rectangle(r.Left+7,r.Top,20,r.Height),fg,TextFormatFlags.VerticalCenter);
                        else if(item.Original.bitmap.ToInt64()>16)try{using(var icon=Image.FromHbitmap(item.Original.bitmap))g.DrawImage(icon,r.Left+8,r.Top+(r.Height-16)/2,16,16);}catch(ArgumentException){}catch(ExternalException){}
                        if(item.Original.sub!=IntPtr.Zero)TextRenderer.DrawText(g,"›",SystemFonts.MenuFont,new Rectangle(r.Right-18,r.Top,14,r.Height),Palette.Muted,flags);
                    }
                }
                m.Result=new IntPtr(1);return true;
            }
            return false;
        }
        sealed class OwnerHook:NativeWindow
        {
            readonly DarkShellMenus owner;
            internal OwnerHook(DarkShellMenus o,IntPtr h){owner=o;AssignHandle(h);}
            void Original(ref Message m){base.WndProc(ref m);}
            protected override void WndProc(ref Message m){IntPtr dc=IntPtr.Zero;int saved=0;if(m.Msg==0x2B&&m.LParam!=IntPtr.Zero){var draw=(DRAWITEM)Marshal.PtrToStructure(m.LParam,typeof(DRAWITEM));if(draw.ctl==1&&draw.dc!=IntPtr.Zero){dc=draw.dc;saved=SaveDC(dc);}}try{if(owner.Handle(ref m))return;base.WndProc(ref m);if(m.Msg==0x82){owner.owners.Remove(m.HWnd);ReleaseHandle();}}finally{if(saved!=0)RestoreDC(dc,saved);}}
            internal void Detach(){if(Handle!=IntPtr.Zero)ReleaseHandle();}
        }
        void FilterRegion(IntPtr source,RECT rect,bool selected,bool disabled)
        {
            int width=rect.Right-rect.Left,height=rect.Bottom-rect.Top;if(width<1||height<1)return;
            using(var bitmap=new Bitmap(width,height,PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(bitmap)){IntPtr dc=g.GetHdc();try{if(!BitBlt(dc,0,0,width,height,source,rect.Left,rect.Top,0x00CC0020))return;}finally{g.ReleaseHdc(dc);}}
                var data=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
                try
                {
                    byte[] bytes=new byte[data.Stride*height];Marshal.Copy(data.Scan0,bytes,0,bytes.Length);
                    for(int y=0;y<height;y++)
                    {
                        int sample=y*data.Stride+Math.Max(0,width-9)*4;int sb=bytes[sample],sg=bytes[sample+1],sr=bytes[sample+2];
                        if(Math.Abs(sr-Palette.Surface.R)+Math.Abs(sg-Palette.Surface.G)+Math.Abs(sb-Palette.Surface.B)<8||Math.Abs(sr-Palette.Hover.R)+Math.Abs(sg-Palette.Hover.G)+Math.Abs(sb-Palette.Hover.B)<8)continue;
                        bool rowSelected=selected||(sb>sr+25&&sg>sr+8);Color bg=rowSelected?Palette.Hover:Palette.Surface,fg=disabled?Palette.Muted:Palette.Text;
                        for(int x=0;x<width;x++)
                        {
                            int at=y*data.Stride+x*4,b=bytes[at],green=bytes[at+1],r=bytes[at+2];int max=Math.Max(r,Math.Max(green,b)),min=Math.Min(r,Math.Min(green,b));
                            if(Math.Abs(r-sr)+Math.Abs(green-sg)+Math.Abs(b-sb)<35){bytes[at]=bg.B;bytes[at+1]=bg.G;bytes[at+2]=bg.R;}
                            else if(max-min<24)
                            {
                                double light=(r+green+b)/3.0,sourceLight=(sr+sg+sb)/3.0;double t=sourceLight<128?(light-sourceLight)/Math.Max(1,248-sourceLight):(sourceLight-light)/Math.Max(1,sourceLight);t=Math.Max(0,Math.Min(1,t));if(rowSelected&&light>210)t=1;
                                bytes[at]=(byte)(bg.B+(fg.B-bg.B)*t);bytes[at+1]=(byte)(bg.G+(fg.G-bg.G)*t);bytes[at+2]=(byte)(bg.R+(fg.R-bg.R)*t);
                            }
                            bytes[at+3]=255;
                        }
                    }
                    Marshal.Copy(bytes,0,data.Scan0,bytes.Length);
                }
                finally{bitmap.UnlockBits(data);}
                using(var g=Graphics.FromHdc(source))g.DrawImageUnscaled(bitmap,rect.Left,rect.Top);
            }
        }
        void FilterPopup(IntPtr window,IntPtr supplied)
        {
            if(SystemInformation.HighContrast)return;RECT r;if(!GetWindowRect(window,out r))return;int width=r.Right-r.Left,height=r.Bottom-r.Top;if(width<1||height<1)return;
            if(supplied!=IntPtr.Zero)
            {
                FilterRegion(supplied,new RECT(width,height),false,false);
                using(var g=Graphics.FromHdc(supplied))DrawBorder(g,width,height);
                return;
            }
            // Never read desktop/window pixels: ask the original menu to render into
            // a cleared app-owned bitmap, then map its neutral colors and present it.
            using(var bitmap=new Bitmap(width,height,PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(bitmap))
                {
                    g.Clear(Palette.Surface);IntPtr dc=g.GetHdc();
                    try{Native.SendMessage(window,0x317,dc,new IntPtr(0x16));FilterRegion(dc,new RECT(width,height),false,false);}
                    finally{g.ReleaseHdc(dc);}
                }
                IntPtr destination=GetWindowDC(window);if(destination==IntPtr.Zero)return;
                try{using(var g=Graphics.FromHdc(destination)){g.DrawImageUnscaled(bitmap,0,0);DrawBorder(g,width,height);}}
                finally{ReleaseDC(window,destination);}
            }
        }
        static void DrawBorder(Graphics g,int width,int height)
        {
            using(var bg=new SolidBrush(Palette.Surface)){g.FillRectangle(bg,0,0,width,6);g.FillRectangle(bg,0,height-6,width,6);g.FillRectangle(bg,0,0,6,height);g.FillRectangle(bg,width-6,0,6,height);}
            using(var line=new Pen(Palette.Line))g.DrawRectangle(line,0,0,width-1,height-1);
        }
        sealed class PopupHook:NativeWindow
        {
            readonly DarkShellMenus owner;bool filtering;
            internal PopupHook(DarkShellMenus o,IntPtr h){owner=o;AssignHandle(h);}
            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if(m.Msg==0x82){owner.popups.Remove(m.HWnd);ReleaseHandle();return;}
                if(!filtering&&(m.Msg==0xF||m.Msg==0x85||m.Msg==0x317||m.Msg==0x318||m.Msg==0x200||m.Msg==0x100||m.Msg==0x113))
                {filtering=true;try{owner.FilterPopup(m.HWnd,m.Msg==0x317||m.Msg==0x318?m.WParam:IntPtr.Zero);}finally{filtering=false;}}
            }
            internal void Detach(){if(Handle!=IntPtr.Zero)ReleaseHandle();}
        }
        public void Dispose()
        {
            popupTimer.Stop();popupTimer.Dispose();if(createHook!=IntPtr.Zero){UnhookWindowsHookEx(createHook);createHook=IntPtr.Zero;}
            if(hook!=IntPtr.Zero){UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}
            var menus=new HashSet<IntPtr>();foreach(var p in items)menus.Add(p.Value.Menu);foreach(var menu in menus)Restore(menu);
            foreach(var owner in new List<OwnerHook>(owners.Values))owner.Detach();owners.Clear();
            foreach(var popup in new List<PopupHook>(popups.Values))popup.Detach();popups.Clear();
            if(brush!=IntPtr.Zero){DeleteObject(brush);brush=IntPtr.Zero;}
        }
    }
}
