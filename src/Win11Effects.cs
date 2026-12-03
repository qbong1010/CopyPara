using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    // Windows 11 window chrome through documented DwmSetWindowAttribute values only.
    // Windows 10 / older builds and high-contrast mode keep the system default.
    internal static class Win11
    {
        internal const int CornerDefault=0,CornerSquare=1,CornerRound=2,CornerRoundSmall=3;
        const int DWMWA_WINDOW_CORNER_PREFERENCE=33,DWMWA_BORDER_COLOR=34;
        const int DWMWA_COLOR_DEFAULT=unchecked((int)0xFFFFFFFF);
        [DllImport("dwmapi.dll")] static extern int DwmGetColorizationColor(out uint color,out bool opaque);
        static readonly int build=Environment.OSVersion.Platform==PlatformID.Win32NT&&Environment.OSVersion.Version.Major>=10?Environment.OSVersion.Version.Build:0;
        // Rounded corners and DWMWA_BORDER_COLOR shipped in build 22000.
        internal static bool CornersSupported{get{return build>=22000;}}
        internal static bool Enabled{get{return CornersSupported&&!SystemInformation.HighContrast;}}
        internal static int LastResult{get;private set;}
        static int Set(IntPtr window,int attribute,int value)
        {
            if(window==IntPtr.Zero)return -1;
            try{int v=value;LastResult=Native.DwmSetWindowAttribute(window,attribute,ref v,4);}
            catch(DllNotFoundException){LastResult=-1;}catch(EntryPointNotFoundException){LastResult=-1;}
            return LastResult;
        }
        static int Colorref(Color c){return c.R|c.G<<8|c.B<<16;}
        // corner: CornerRound for windows, CornerRoundSmall for menus/popups.
        // border: null keeps the system border colour.
        internal static void ApplyFrame(IntPtr window,int corner,Color? border)
        {
            if(!CornersSupported||window==IntPtr.Zero)return;
            if(SystemInformation.HighContrast){Set(window,DWMWA_WINDOW_CORNER_PREFERENCE,CornerDefault);Set(window,DWMWA_BORDER_COLOR,DWMWA_COLOR_DEFAULT);return;}
            Set(window,DWMWA_WINDOW_CORNER_PREFERENCE,corner);
            Set(window,DWMWA_BORDER_COLOR,border.HasValue?Colorref(border.Value):DWMWA_COLOR_DEFAULT);
        }
        // Mica is intentionally not requested: every WinForms surface here is GDI
        // painted opaque, and extending the frame (required for the backdrop to show)
        // turned PrintWindow output black and hid GDI text in an isolated trial.
        // Sidebar and caption therefore stay solid Palette.Background.
        internal static bool TryGetSystemAccent(out Color color)
        {
            color=Color.Empty;if(SystemInformation.HighContrast)return false;
            try{uint argb;bool opaque;if(DwmGetColorizationColor(out argb,out opaque)!=0)return false;color=Color.FromArgb(255,(int)(argb>>16&255),(int)(argb>>8&255),(int)(argb&255));return true;}
            catch(DllNotFoundException){return false;}catch(EntryPointNotFoundException){return false;}
        }
        internal static void RoundPopup(ToolStripDropDown popup){if(popup!=null&&!popup.IsDisposed&&popup.IsHandleCreated)ApplyFrame(popup.Handle,CornerRoundSmall,Palette.Line);}
    }
}
