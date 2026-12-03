using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ProjectExplorer
{
    internal sealed partial class ShellDarkView
    {
        [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr from,IntPtr to,ref RECT rect,uint points);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        int density=-1,lastWidth=-1,hoverRow=-1;
        int[] wideWidths;
        bool manualName;
        void CaptureManualColumns(){if(sizing||density!=2||wideWidths==null)return;for(int i=0;i<wideWidths.Length;i++)wideWidths[i]=Native.SendMessage(ListWindow,0x101D,new IntPtr(i),IntPtr.Zero).ToInt32();manualName=true;}
        [StructLayout(LayoutKind.Sequential)]struct MouseTrack{public uint size,flags;public IntPtr hwnd;public uint time;}
        [DllImport("user32.dll")]static extern bool TrackMouseEvent(ref MouseTrack value);
        [DllImport("user32.dll",EntryPoint="InvalidateRect")]static extern bool InvalidateRow(IntPtr hwnd,ref RECT rectangle,bool erase);
        bool sizing;
        string fitTrace="";
        internal Func<int,bool> ConfigureColumns;
        internal Func<int,string> ResolveName;
        internal static string CompactDate(string value){if(string.IsNullOrEmpty(value))return "";DateTime parsed;if(DateTime.TryParse(value,out parsed))return parsed.ToString("MM-dd");var m=System.Text.RegularExpressions.Regex.Match(value,@"(\d{4})\D+(\d{1,2})\D+(\d{1,2})");return m.Success?m.Groups[2].Value.PadLeft(2,'0')+"-"+m.Groups[3].Value.PadLeft(2,'0'):value;}
        internal bool PaneActive=true;
        internal int Density {get{return density;}}
        float Scale {get{try{return GetDpiForWindow(ListWindow)/96f;}catch(EntryPointNotFoundException){return 1f;}}}
        internal void SetPaneActive(bool value){if(PaneActive==value)return;PaneActive=value;ClearHover();if(ListWindow!=IntPtr.Zero)InvalidateRect(ListWindow,IntPtr.Zero,false);}
        RECT ColumnRect(int index)
        {
            IntPtr header=Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero);
            RECT r=RectMessage(header,0x1207,index,0);MapWindowPoints(header,ListWindow,ref r,2);return r;
        }
        // IColumnManager changes visible keys; native widths fill the remaining space.
        // Shell item values, edit text, PIDLs and sort keys remain untouched.
        void FitColumns()
        {
            if(sizing||ListWindow==IntPtr.Zero||SystemInformation.HighContrast||Native.SendMessage(ListWindow,0x108F,IntPtr.Zero,IntPtr.Zero).ToInt32()!=1)return;
            RECT client;GetClientRect(ListWindow,out client);int width=client.Right;
            // A stable scrollbar gutter avoids refitting when the first Shell
            // enumeration adds its delayed vertical bar (or focus reveals it).
            if((GetStyle(ListWindow,-16)&0x200000)==0)width-=(int)Math.Round(SystemInformation.VerticalScrollBarWidth*Scale);
            if(width<60)return;
            IntPtr header=Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero);int count=Native.SendMessage(header,0x1200,IntPtr.Zero,IntPtr.Zero).ToInt32();
            if(count<1)return;
            int expected=density==0?1:density==1?2:wideWidths==null?count:wideWidths.Length;
            // Shell UIActivate can change its focus edge by two device pixels.
            // Do not treat that as a pane resize or discard horizontal position.
            if(lastWidth>=0&&Math.Abs(width-lastWidth)<=Math.Ceiling(3*Scale)&&count==expected)return;
            float scale=Scale;int logical=(int)(width/scale);
            int next=density;
            if(next<0)next=logical<360?0:logical<640?1:2;
            else if(next==0&&logical>=384)next=logical>=664?2:1;
            else if(next==1){if(logical<336)next=0;else if(logical>=664)next=2;}
            else if(next==2&&logical<616)next=logical<336?0:1;
            if(wideWidths==null){wideWidths=new int[count];for(int i=0;i<count;i++)wideWidths[i]=Native.SendMessage(ListWindow,0x101D,new IntPtr(i),IntPtr.Zero).ToInt32();}
            if(density==2&&next!=2)for(int i=0;i<count;i++)wideWidths[i]=Native.SendMessage(ListWindow,0x101D,new IntPtr(i),IntPtr.Zero).ToInt32();
            sizing=true;
            fitTrace="width="+width+", previous="+lastWidth+", cols="+count+", expected="+expected+", density="+density+"→"+next;
            try
            {
                Native.SendMessage(ListWindow,0xB,IntPtr.Zero,IntPtr.Zero);
                if((next!=density||count!=expected)&&ConfigureColumns!=null)ConfigureColumns(next);
                count=Native.SendMessage(header,0x1200,IntPtr.Zero,IntPtr.Zero).ToInt32();
                // Return to the horizontal origin when changing the responsive profile.
                // Explicit overflow scrolling remains available within any profile.
                {RECT r=ColumnRect(0);if(r.Left<0)Native.SendMessage(ListWindow,0x1014,new IntPtr(r.Left),IntPtr.Zero);}
                int metadata=0;
                for(int i=1;i<count;i++)
                {
                    int w=next==2&&i<wideWidths.Length?Math.Max(0,wideWidths[i]):next==1&&i==1?(int)(90*scale):0;
                    Native.SendMessage(ListWindow,0x101E,new IntPtr(i),new IntPtr(w));metadata+=w;
                }
                int name=next==2&&manualName?wideWidths[0]:Math.Max((int)(110*scale),width-metadata-2);
                Native.SendMessage(ListWindow,0x101E,IntPtr.Zero,new IntPtr(name));
                density=next;lastWidth=width;
            }
            finally{Native.SendMessage(ListWindow,0xB,new IntPtr(1),IntPtr.Zero);sizing=false;InvalidateRect(ListWindow,IntPtr.Zero,true);}
        }
        internal static string MiddleName(string value,Font font,int width)
        {
            if(string.IsNullOrEmpty(value)||width<=0)return "";
            var flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
            if(TextRenderer.MeasureText(value,font,Size.Empty,flags).Width<=width)return value;
            int[] elements=StringInfo.ParseCombiningCharacters(value);int n=elements.Length;if(n<2)return "…";
            // Reserve the version suffix and compound extension before expanding the front.
            int dot=value.LastIndexOf('.'),underscore=value.LastIndexOf('_');int suffix=dot>0?dot:Math.Max(1,value.Length-12);
            if(underscore>0&&value.Length-underscore<=32)suffix=Math.Min(suffix,underscore);
            if(dot>0){int earlier=value.LastIndexOf('.',dot-1);if(earlier>0&&value.Length-earlier<=12)suffix=Math.Min(suffix,earlier);}
            int tail=0;while(tail<n&&elements[tail]<suffix)tail++;
            int start=1;
            while(tail<n-1&&TextRenderer.MeasureText(value.Substring(0,elements[start])+"…"+value.Substring(elements[tail]),font,Size.Empty,flags).Width>width)tail++;
            int lo=1,hi=Math.Max(1,tail-1);
            while(lo<hi){int mid=(lo+hi+1)/2;string s=value.Substring(0,elements[mid])+"…"+value.Substring(elements[Math.Min(tail,n-1)]);if(TextRenderer.MeasureText(s,font,Size.Empty,flags).Width<=width)lo=mid;else hi=mid-1;}
            return n<2?"…":value.Substring(0,elements[lo])+"…"+value.Substring(elements[Math.Min(tail,n-1)]);
        }
        void TrackHover(IntPtr point,bool leave)
        {
            // CommCtrl.h: SUBITEMHITTEST is FIRST+57 decimal. FIRST+87 is
            // GETSTRINGWIDTHW and interprets this structure as a string, not a row.
            int row=-1;
            if(!leave){var track=new MouseTrack{size=(uint)Marshal.SizeOf(typeof(MouseTrack)),flags=2,hwnd=ListWindow};TrackMouseEvent(ref track);var hit=new RowHit{X=(short)point.ToInt64(),Y=(short)(point.ToInt64()>>16),Item=-1,SubItem=-1,Group=-1};row=HitRow(ListWindow,0x1039,IntPtr.Zero,ref hit).ToInt32();if(row<0||row>=Native.SendMessage(ListWindow,0x1004,IntPtr.Zero,IntPtr.Zero).ToInt32())row=-1;}
            if(row==hoverRow)return;int previous=hoverRow;hoverRow=row;
            if(previous>=0){RECT r=RectMessage(ListWindow,0x100E,previous,0);InvalidateRow(ListWindow,ref r,false);}
            if(row>=0){RECT r=RectMessage(ListWindow,0x100E,row,0);InvalidateRow(ListWindow,ref r,false);}
        }
        [StructLayout(LayoutKind.Sequential)]struct RowHit{public int X,Y;public uint Flags;public int Item,SubItem,Group;}
        [DllImport("user32.dll",EntryPoint="SendMessageW")]static extern IntPtr HitRow(IntPtr h,uint message,IntPtr w,ref RowHit hit);
        void ClearHover(){if(hoverRow<0)return;int before=hoverRow;hoverRow=-1;if(ListWindow!=IntPtr.Zero){RECT r=RectMessage(ListWindow,0x100E,before,0);InvalidateRow(ListWindow,ref r,false);}}
    }
}
