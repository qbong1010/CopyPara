using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace ProjectExplorer
{
    // A private desktop is created but never switched to. Native Shell calls can
    // activate windows there without taking the person's working desktop.
    internal static class IsolatedRunner
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct STARTUPINFO
        {
            public uint cb;
            public string reserved, desktop, title;
            public uint x, y, width, height, xChars, yChars, fill, flags;
            public ushort show, reservedBytes;
            public IntPtr reservedData, stdin, stdout, stderr;
        }
        [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr process, thread; public uint processId, threadId; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr attributes);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcess(string application, StringBuilder command, IntPtr processAttributes, IntPtr threadAttributes, bool inherit, uint flags, IntPtr environment, string directory, ref STARTUPINFO startup, out PROCESS_INFORMATION process);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out uint code);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder value, uint bytes, out uint needed);

        internal static string CurrentDesktopName()
        {
            var value = new StringBuilder(256); uint needed;
            return GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()), 2, value, (uint)value.Capacity * 2, out needed) ? value.ToString() : "unknown";
        }

        internal static int Run(string[] args)
        {
            string name = "ProjectExplorerProbe_" + Guid.NewGuid().ToString("N");
            IntPtr desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
            if (desktop == IntPtr.Zero) return Marshal.GetLastWin32Error();
            PROCESS_INFORMATION info = new PROCESS_INFORMATION();
            try
            {
                string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                var startup = new STARTUPINFO { cb = (uint)Marshal.SizeOf(typeof(STARTUPINFO)), desktop = name, flags = 1, show = 0 };
                string command = Quote(exe) + " " + string.Join(" ", args.Where(a => a != "--isolated").Select(Quote));
                if (!CreateProcess(exe, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, AppDomain.CurrentDomain.BaseDirectory, ref startup, out info))
                    return Marshal.GetLastWin32Error();
                if (WaitForSingleObject(info.process, 180000) != 0) { TerminateProcess(info.process, 124); return 124; }
                uint code; return GetExitCodeProcess(info.process, out code) ? (int)code : 1;
            }
            finally
            {
                if (info.thread != IntPtr.Zero) CloseHandle(info.thread);
                if (info.process != IntPtr.Zero) CloseHandle(info.process);
                CloseDesktop(desktop);
            }
        }

        static string Quote(string value)
        {
            // CommandLineToArgvW-compatible quoting, including trailing backslashes.
            var b = new StringBuilder("\""); int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { b.Append('\\', slashes * 2 + 1); b.Append(c); slashes = 0; continue; }
                b.Append('\\', slashes); slashes = 0; b.Append(c);
            }
            b.Append('\\', slashes * 2); b.Append('"'); return b.ToString();
        }
    }
}
