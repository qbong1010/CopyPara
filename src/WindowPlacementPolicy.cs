using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal static class WindowPlacementPolicy
    {
        [StructLayout(LayoutKind.Sequential)]struct MONITOR{public uint size;public RECT bounds,work;public uint flags;}
        [StructLayout(LayoutKind.Sequential)]struct LIMITS{public POINT reserved,maxSize,maxPosition,minTrack,maxTrack;}
        [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
        [DllImport("user32.dll")]static extern bool GetMonitorInfo(IntPtr h,ref MONITOR info);
        [DllImport("user32.dll")]internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")]internal static extern bool IsZoomed(IntPtr h);
        internal static Rectangle RelativeMaxBounds(Rectangle monitor,Rectangle work){return new Rectangle(work.Left-monitor.Left,work.Top-monitor.Top,work.Width,work.Height);}
        internal static void ApplyMaxInfo(IntPtr window,IntPtr data)
        {
            if(data==IntPtr.Zero)return;var monitor=new MONITOR{size=(uint)Marshal.SizeOf(typeof(MONITOR))};
            if(!GetMonitorInfo(MonitorFromWindow(window,2),ref monitor))return;
            var area=RelativeMaxBounds(Rectangle.FromLTRB(monitor.bounds.Left,monitor.bounds.Top,monitor.bounds.Right,monitor.bounds.Bottom),Rectangle.FromLTRB(monitor.work.Left,monitor.work.Top,monitor.work.Right,monitor.work.Bottom));
            var limits=(LIMITS)Marshal.PtrToStructure(data,typeof(LIMITS));limits.maxPosition=new POINT{X=area.X,Y=area.Y};limits.maxSize=new POINT{X=area.Width,Y=area.Height};Marshal.StructureToPtr(limits,data,false);
        }
        internal static Rectangle Fit(Rectangle bounds,Rectangle work)
        {
            int width=Math.Min(Math.Max(1,bounds.Width),work.Width),height=Math.Min(Math.Max(1,bounds.Height),work.Height);
            return new Rectangle(Math.Max(work.Left,Math.Min(work.Right-width,bounds.Left)),Math.Max(work.Top,Math.Min(work.Bottom-height,bounds.Top)),width,height);
        }
        internal static void RestoreVisible(Form form,Rectangle bounds)
        {
            Rectangle work=Screen.FromRectangle(bounds).WorkingArea;
            if(form.MinimumSize.Width>work.Width||form.MinimumSize.Height>work.Height)form.MinimumSize=new Size(Math.Min(form.MinimumSize.Width,work.Width),Math.Min(form.MinimumSize.Height,work.Height));
            Rectangle visible=Fit(bounds,work);if(form.Bounds!=visible)form.Bounds=visible;
        }
    }
}
