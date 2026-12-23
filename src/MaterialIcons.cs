using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // Google's Apache-2.0 Material Icons font is embedded and private to this process.
    // No font installation, registry writes or runtime downloads are needed.
    internal static class MaterialIcons
    {
        static readonly PrivateFontCollection collection = new PrivateFontCollection();
        static readonly GCHandle memory;
        static readonly FontFamily family;
        static readonly Dictionary<string, int> codes = new Dictionary<string, int>
        {
            { "arrow_back", 0xe5c4 }, { "arrow_forward", 0xe5c8 }, { "arrow_upward", 0xe5d8 },
            { "download", 0xf090 }, { "refresh", 0xe5d5 }, { "folder", 0xe2c7 },
            { "grid_view", 0xe9b0 }, { "view_list", 0xe8ef }, { "description", 0xe873 },
            { "push_pin", 0xf10d }, { "desktop_windows", 0xe30c }, { "storage", 0xe1db },
            { "lan", 0xeb2f }, { "add", 0xe145 }, { "close", 0xe5cd }, { "more_horiz", 0xe5d3 },
            { "chevron_left", 0xe5cb }, { "chevron_right", 0xe5cc }, { "expand_more",0xe5cf }, { "chat",0xe0b7 }, { "search",0xe8b6 }, { "light_mode",0xe518 }, { "dark_mode",0xe51c }, { "edit",0xe3c9 },
            // No Segoe Fluent/MDL2 equivalent: UiIcons falls back to this embedded glyph on every Windows.
            { "auto_awesome",0xe65f }
        };
        static MaterialIcons()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ProjectExplorer.MaterialIcons.ttf"))
            {
                if (stream == null) throw new InvalidOperationException("Embedded Material Icons font is missing.");
                var data = new byte[checked((int)stream.Length)];
                int read = 0; while (read < data.Length) { int n = stream.Read(data, read, data.Length - read); if (n == 0) throw new System.IO.EndOfStreamException(); read += n; }
                memory = GCHandle.Alloc(data, GCHandleType.Pinned);
                collection.AddMemoryFont(memory.AddrOfPinnedObject(), data.Length);
                family = collection.Families[0];
            }
            Application.ApplicationExit += delegate { family.Dispose(); collection.Dispose(); if (memory.IsAllocated) memory.Free(); };
        }
        internal static string FontFamilyName { get { return family.Name; } }
        internal static void Draw(Graphics graphics, string name, Rectangle bounds, Color color)
        {
            int code; if (!codes.TryGetValue(name, out code)) return;
            var state = graphics.Save(); graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var font = new Font(family, bounds.Height, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                // GDI+ can omit a zero-descent icon when an exact-size layout rectangle
                // rejects the first line. Point drawing preserves the font's em-square.
                format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                graphics.DrawString(char.ConvertFromUtf32(code), font, brush, new PointF(bounds.Left, bounds.Top), format);
            }
            graphics.Restore(state);
        }
    }
}
