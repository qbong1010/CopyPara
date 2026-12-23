using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace ProjectExplorer
{
    // The image list belongs to the Shell; only icons obtained by GetIcon are
    // owned here. Cache bitmaps per view, image list, index and requested DPI.
    internal sealed class ShellFileIcons:IDisposable
    {
        [DllImport("comctl32.dll")]static extern IntPtr ImageList_GetIcon(IntPtr list,int index,uint flags);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct FileInfo{public IntPtr Icon;public int Index;public uint Attributes;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string Name;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string Type;}
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SHGetFileInfo(string path,uint attributes,out FileInfo info,uint size,uint flags);
        readonly Dictionary<string,Bitmap> cache=new Dictionary<string,Bitmap>();
        internal int Count {get{return cache.Count;}}
        internal int ShellDraws;
        static readonly System.Drawing.Imaging.ImageAttributes ghost=Ghost();
        static System.Drawing.Imaging.ImageAttributes Ghost(){var a=new System.Drawing.Imaging.ImageAttributes();a.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix{Matrix33=.5f});return a;}
        // state: LVIS_OVERLAYMASK (0xF00) adds the Shell overlay (shortcut arrow, sync badge) through
        // ImageList_GetIcon's INDEXTOOVERLAYMASK; LVIS_CUT (4) draws the icon at half opacity.
        internal bool Draw(Graphics g,IntPtr list,int index,Rectangle bounds,string extension,uint state=0)
        {
            if(list==IntPtr.Zero||index<0)return false;
            uint overlay=state&0xF00;
            bool association=overlay==0&&new[]{".hwp",".hwpx",".ppt",".pptx",".xls",".xlsx",".doc",".docx",".pdf"}.Contains(extension);
            string key=(association?extension:list.ToInt64()+":"+index+":"+overlay)+":"+bounds.Width;
            Bitmap bitmap;
            if(!cache.TryGetValue(key,out bitmap))
            {
                IntPtr handle=IntPtr.Zero;
                if(association){FileInfo info;SHGetFileInfo(extension,0x80,out info,(uint)Marshal.SizeOf(typeof(FileInfo)),0x100|0x10|(bounds.Width<24?1u:0u));handle=info.Icon;}
                if(handle==IntPtr.Zero)handle=ImageList_GetIcon(list,index,1|overlay);if(handle==IntPtr.Zero)return false;
                try{using(var icon=Icon.FromHandle(handle))bitmap=icon.ToBitmap();}
                finally{DestroyIcon(handle);}
                if(cache.Count>=128)Clear();cache.Add(key,bitmap);
            }
            if((state&4)!=0)g.DrawImage(bitmap,bounds,0,0,bitmap.Width,bitmap.Height,GraphicsUnit.Pixel,ghost);else g.DrawImage(bitmap,bounds);
            ShellDraws++;return true;
        }
        internal void Clear(){foreach(var bitmap in cache.Values)bitmap.Dispose();cache.Clear();}
        public void Dispose(){Clear();}
    }
}
