using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal sealed partial class ShellDarkView
    {
        [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr value);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr value);
        IntPtr rowFont,paintFont,originalFont,originalHeaderFont,fontWindow;
        internal void DetailsRowMetrics(bool details)
        {
            if(ListWindow==IntPtr.Zero)return;
            if(fontWindow!=ListWindow){ReleaseRowFonts();fontWindow=ListWindow;originalFont=Native.SendMessage(ListWindow,0x31,IntPtr.Zero,IntPtr.Zero);IntPtr header=Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero);originalHeaderFont=Native.SendMessage(header,0x31,IntPtr.Zero,IntPtr.Zero);}
            if(!details||SystemInformation.HighContrast){if(rowFont!=IntPtr.Zero&&Native.SendMessage(ListWindow,0x31,IntPtr.Zero,IntPtr.Zero)!=originalFont)Native.SendMessage(ListWindow,0x30,originalFont,new IntPtr(1));return;}
            // The list uses this supported font metric for spacing; CDRF_NEWFONT
            // draws with the ordinary UI font. Images remain Shell's small list.
            if(rowFont==IntPtr.Zero){using(var font=new Font(itemFont.FontFamily,20*Scale,FontStyle.Regular,GraphicsUnit.Pixel))rowFont=font.ToHfont();paintFont=itemFont.ToHfont();}
            if(Native.SendMessage(ListWindow,0x31,IntPtr.Zero,IntPtr.Zero)!=rowFont)Native.SendMessage(ListWindow,0x30,rowFont,new IntPtr(1));IntPtr head=Native.SendMessage(ListWindow,0x101F,IntPtr.Zero,IntPtr.Zero);if(Native.SendMessage(head,0x31,IntPtr.Zero,IntPtr.Zero)!=originalHeaderFont)Native.SendMessage(head,0x30,originalHeaderFont,new IntPtr(1));
        }
        void ReleaseRowFonts(){if(fontWindow!=IntPtr.Zero&&Native.IsWindow(fontWindow)){Native.SendMessage(fontWindow,0x30,originalFont,new IntPtr(1));IntPtr head=Native.SendMessage(fontWindow,0x101F,IntPtr.Zero,IntPtr.Zero);Native.SendMessage(head,0x30,originalHeaderFont,new IntPtr(1));}if(rowFont!=IntPtr.Zero)DeleteObject(rowFont);if(paintFont!=IntPtr.Zero)DeleteObject(paintFont);rowFont=paintFont=fontWindow=IntPtr.Zero;}
    }
}
