using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
public static class WindowSnapshot
{
    public static IntPtr ExactWindow;
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,System.Text.StringBuilder text,int size);
    [StructLayout(LayoutKind.Sequential)]public struct POINT{public int X,Y;}
    [StructLayout(LayoutKind.Sequential)]public struct RECT{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]public struct PLACEMENT{public uint length,flags,show;public POINT min,max;public RECT normal;}
    [StructLayout(LayoutKind.Sequential)]public struct MONITOR{public uint size;public RECT monitor,work;public uint flags;}
    [DllImport("user32.dll")]static extern bool GetWindowPlacement(IntPtr h,ref PLACEMENT placement);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out RECT rect);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
    [DllImport("user32.dll")]static extern bool GetMonitorInfo(IntPtr h,ref MONITOR monitor);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr GetWindowLongPtr(IntPtr h,int index);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out uint value,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]static extern int DwmRect(IntPtr h,int attribute,out RECT rect,int size);
    delegate bool EnumMonitorProc(IntPtr monitor,IntPtr dc,IntPtr rect,IntPtr data);
    [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,EnumMonitorProc callback,IntPtr data);
    [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")]static extern int GetRgnBox(IntPtr h,out RECT rect);
    [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr h,IntPtr region);
    [DllImport("user32.dll")]static extern bool GetLayeredWindowAttributes(IntPtr h,out uint key,out byte alpha,out uint flags);
    public static Dictionary<string,object> Read(int id)
    {
        var result=new Dictionary<string,object>();using(var process=Process.GetProcessById(id))
        {
            process.Refresh();IntPtr h=ExactWindow==IntPtr.Zero?process.MainWindowHandle:ExactWindow;var title=new System.Text.StringBuilder(256);GetWindowText(h,title,256);result["pid"]=id;result["hwnd"]=h.ToInt64();result["title"]=title.ToString();result["responding"]=process.Responding;
            var placement=new PLACEMENT{length=(uint)Marshal.SizeOf(typeof(PLACEMENT))};result["placementRead"]=GetWindowPlacement(h,ref placement);result["placement"]=placement;
            RECT rect;result["rectRead"]=GetWindowRect(h,out rect);result["rect"]=rect;
            result["visible"]=IsWindowVisible(h);result["iconic"]=IsIconic(h);result["zoomed"]=IsZoomed(h);
            result["style"]=GetWindowLongPtr(h,-16).ToInt64().ToString("X16");result["exStyle"]=GetWindowLongPtr(h,-20).ToInt64().ToString("X16");result["owner"]=GetWindowLongPtr(h,-8).ToInt64();
            var monitor=new MONITOR{size=(uint)Marshal.SizeOf(typeof(MONITOR))};GetMonitorInfo(MonitorFromWindow(h,2),ref monitor);result["nearestMonitor"]=monitor;
            uint cloak;result["cloakHr"]=DwmGetWindowAttribute(h,14,out cloak,4);result["cloaked"]=cloak;
            RECT frame;result["frameHr"]=DwmRect(h,9,out frame,Marshal.SizeOf(typeof(RECT)));result["extendedFrame"]=frame;
            result["utc"]=DateTime.UtcNow.ToString("o");
            IntPtr region=CreateRectRgn(0,0,0,0);try{result["windowRegionType"]=GetWindowRgn(h,region);RECT bounds;GetRgnBox(region,out bounds);result["windowRegionBounds"]=bounds;}finally{DeleteObject(region);}
            uint key,layerFlags;byte alpha;result["layeredAttributesRead"]=GetLayeredWindowAttributes(h,out key,out alpha,out layerFlags);result["layeredAlpha"]=alpha;result["layeredFlags"]=layerFlags;
            var monitors=new List<MONITOR>();EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr mon,IntPtr dc,IntPtr r,IntPtr data){var info=new MONITOR{size=(uint)Marshal.SizeOf(typeof(MONITOR))};if(GetMonitorInfo(mon,ref info))monitors.Add(info);return true;},IntPtr.Zero);result["allMonitors"]=monitors;
        }return result;
    }
}
