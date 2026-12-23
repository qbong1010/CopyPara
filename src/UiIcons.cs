using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
namespace ProjectExplorer
{
    // UI icons come from the Windows icon font that ships with the OS:
    // Segoe Fluent Icons (Windows 11) → Segoe MDL2 Assets (Windows 10) →
    // the embedded Material Icons font as the last resort. Nothing is installed.
    internal static class UiIcons
    {
        // Same code points in both Segoe icon fonts.
        static readonly Dictionary<string,int> segoe=new Dictionary<string,int>
        {
            {"arrow_back",0xE72B},{"arrow_forward",0xE72A},{"arrow_upward",0xE74A},
            {"download",0xE896},{"refresh",0xE72C},{"folder",0xE8B7},
            {"grid_view",0xF0E2},{"view_list",0xE8FD},{"description",0xE8A5},
            {"push_pin",0xE718},{"desktop_windows",0xE7F4},{"storage",0xEDA2},
            {"lan",0xE8CE},{"add",0xE710},{"close",0xE711},{"more_horiz",0xE712},
            {"chevron_left",0xE76B},{"chevron_right",0xE76C},{"expand_more",0xE70D},{"chat",0xE8BD},{"edit",0xE70F},
            {"caption_minimize",0xE921},{"caption_maximize",0xE922},{"search",0xE721},{"light_mode",0xE706},{"dark_mode",0xE708},{"caption_restore",0xE923},{"caption_close",0xE8BB}
        };
        static readonly string family=Resolve();
        static readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
        static string Resolve()
        {
            foreach(string name in new[]{"Segoe Fluent Icons","Segoe MDL2 Assets"})
                try{using(var probe=new Font(name,10f,FontStyle.Regular,GraphicsUnit.Pixel))if(string.Equals(probe.Name,name,StringComparison.OrdinalIgnoreCase))return name;}catch(ArgumentException){}
            return null;
        }
        internal static string FontFamilyName{get{return family??MaterialIcons.FontFamilyName;}}
        internal static bool HasSystemFont{get{return family!=null;}}
        // Caption buttons keep their text (tests and accessibility read it); only drawing changes.
        internal static string CaptionGlyph(string text)
        {
            if(family==null)return null;
            switch(text){case "−":return "caption_minimize";case "□":return "caption_maximize";case "▣":return "caption_restore";case "×":return "caption_close";default:return null;}
        }
        // Segoe icon glyphs fill the whole em; Material keeps a 2/24 margin.
        // 0.84 of the box keeps the visible size of the old icons.
        internal static int EmFor(int box){return Math.Max(8,(int)Math.Round(box*.84));}
        static bool IsCaption(string name){return name.StartsWith("caption_",StringComparison.Ordinal);}
        // Layout and view toggles have no matching pair in the icon fonts; they are drawn as outlines
        // so the 4-split, 2-split and tile buttons read the same on Windows 10 and 11.
        static bool DrawShape(Graphics g,string name,Rectangle b,Color color)
        {
            if(name!="split4"&&name!="split2"&&name!="view_tiles")return false;
            float u=b.Width/18f;var mode=g.SmoothingMode;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var pen=new Pen(color,Math.Max(1f,1.4f*u)))
            {
                Action<float,float,float,float> box=(x,y,w,h)=>{using(var path=Palette.Round(new RectangleF(b.Left+x*u,b.Top+y*u,w*u,h*u),1.5f*u))g.DrawPath(pen,path);};
                if(name=="split4"){box(2,2,6,6);box(10,2,6,6);box(2,10,6,6);box(10,10,6,6);}
                else if(name=="split2"){box(2,2.5f,14,13);g.DrawLine(pen,b.Left+9*u,b.Top+2.5f*u,b.Left+9*u,b.Top+15.5f*u);}
                else {box(2,2.5f,14,5.5f);box(2,10,14,5.5f);}
            }
            g.SmoothingMode=mode;return true;
        }
        internal static void Draw(Graphics graphics,string name,Rectangle bounds,Color color)
        {
            if(DrawShape(graphics,name,bounds,color))return;
            int code;
            if(family==null||!segoe.TryGetValue(name,out code)){MaterialIcons.Draw(graphics,name,bounds,color);return;}
            int em=IsCaption(name)?Math.Max(8,bounds.Height-2):EmFor(bounds.Height);Font font;
            lock(fonts){if(!fonts.TryGetValue(em,out font)){font=new Font(family,em,FontStyle.Regular,GraphicsUnit.Pixel);fonts[em]=font;}}
            // GDI (TextRenderer) keeps the font's hinting; ascent+descent = em so
            // vertical centring in the box is exact.
            TextRenderer.DrawText(graphics,char.ConvertFromUtf32(code),font,bounds,color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.NoClipping);
        }
    }
}
