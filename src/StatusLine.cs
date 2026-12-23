using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ProjectExplorer
{
    // Status bar: the selection/notice text (Text), then the item total and the active drive's free space.
    // Quiet by design: no rule above it and no separators, just spacing; empty when there is nothing to report.
    internal sealed class StatusLine : Label
    {
        const TextFormatFlags Flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        string summary = "", drive = ""; int reserve;
        internal string Summary { get { return summary; } set { if (summary != value) { summary = value; Invalidate(); } } }
        internal string Drive { get { return drive; } set { if (drive != value) { drive = value; Invalidate(); } } }
        // Width the selection action bar covers on the left.
        internal int ReserveLeft { get { return reserve; } set { if (reserve != value) { reserve = value; Invalidate(); } } }
        internal StatusLine() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        // Measuring with EndEllipsis would report the width of the ellipsis, not of the text.
        int Measure(string text) { return text.Length == 0 ? 0 : TextRenderer.MeasureText(text, Font, Size.Empty, Flags & ~TextFormatFlags.EndEllipsis).Width; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Palette.Background);
            float s = DeviceDpi / 96f; int gap = (int)Math.Round(Tokens.StatusGap * s), x = reserve > 0 ? reserve + (int)Math.Round(Tokens.StatusGap * s) : Padding.Left;
            var parts = new List<string>(); if (summary.Length > 0) parts.Add(summary); if (drive.Length > 0) parts.Add(drive);
            // The message keeps priority: drop the drive, then the totals, before cutting it short.
            int message = reserve > 0 ? 0 : Measure(Text), room = Width - x - Padding.Right;
            while (parts.Count > 0 && message + parts.Sum(p => Measure(p) + 2 * gap) > room) parts.RemoveAt(parts.Count - 1);
            bool first = true;
            if (message > 0) { int width = Math.Min(message, Math.Max(1, room)); TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(x, 0, width, Height), ForeColor, Flags); x += width; first = false; }
            foreach (string part in parts)
            {
                if (!first) x += 2 * gap;
                int width = Measure(part); TextRenderer.DrawText(e.Graphics, part, Font, new Rectangle(x, 0, width, Height), ForeColor, Flags); x += width; first = false;
            }
        }
    }

    internal struct DriveSpace { internal long Total, Free; internal DateTime Read; }

    public sealed partial class ExplorerForm
    {
        // Sizes are read off the UI thread, only for local fixed/removable drives, and kept for a minute.
        static readonly Dictionary<string, DriveSpace> driveSpace = new Dictionary<string, DriveSpace>(StringComparer.OrdinalIgnoreCase);
        bool driveReading; DateTime driveAsked = DateTime.MinValue;

        void InitializeDriveUsage()
        {
            Shown += delegate { RefreshDriveSpace(); };
        }

        static string DriveRoot(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 3 || path[1] != ':' || path[2] != '\\') return null;
            return char.ToUpperInvariant(path[0]) + ":\\";
        }
        static string Gigabytes(long bytes)
        {
            double gb = bytes / 1073741824.0;
            return gb >= 1024 ? (gb / 1024).ToString("0.#") + "TB" : gb.ToString(gb < 10 ? "0.#" : "0") + "GB";
        }

        async void RefreshDriveSpace()
        {
            if (driveReading || formResourcesDisposed) return;
            driveReading = true; driveAsked = DateTime.UtcNow;
            var roots = locationButtons.Select(b => b.Tag as string).Where(p => p != null && p.Length == 3).Concat(new[] { DriveRoot(CurrentPath()) })
                .Select(DriveRoot).Where(r => r != null && (Native.GetDriveType(r) == 2 || Native.GetDriveType(r) == 3)).Distinct().ToArray();
            try
            {
                var read = await Task.Run(() => roots.Select(root =>
                {
                    try { var d = new DriveInfo(root); return d.IsReady && d.TotalSize > 0 ? new KeyValuePair<string, DriveSpace>(root, new DriveSpace { Total = d.TotalSize, Free = d.TotalFreeSpace, Read = DateTime.UtcNow }) : new KeyValuePair<string, DriveSpace>(root, new DriveSpace()); }
                    catch (IOException) { return new KeyValuePair<string, DriveSpace>(root, new DriveSpace()); }
                    catch (UnauthorizedAccessException) { return new KeyValuePair<string, DriveSpace>(root, new DriveSpace()); }
                }).ToArray());
                if (formResourcesDisposed || IsDisposed) return;
                foreach (var entry in read) driveSpace[entry.Key] = entry.Value;
                ApplyDriveUsage(); UpdatePaneSummary();
            }
            finally { driveReading = false; }
        }

        // A drive entry grows by one row to show its usage bar; the collapsed rail keeps the icon only.
        void ApplyDriveUsage()
        {
            bool changed = false;
            foreach (var b in locationButtons)
            {
                var path = b.Tag as string; if (path == null || path.Length != 3 || DriveRoot(path) == null) continue;
                DriveSpace space; bool known = driveSpace.TryGetValue(DriveRoot(path), out space) && space.Total > 0;
                double usage = known ? (double)(space.Total - space.Free) / space.Total : -1;
                string text = known ? Gigabytes(space.Total - space.Free) + " / " + Gigabytes(space.Total) : null;
                int height = (int)Math.Round((Tokens.PlaceHeight + (known && !sidebarCollapsed ? Tokens.DriveUsageHeight : 0)) * (DeviceDpi / 96f));
                if (b.Usage == usage && b.UsageText == text && b.Height == height) continue;
                b.Usage = usage; b.UsageText = text; b.Height = height; changed = true; b.Invalidate();
                // The bar is the only visual; the figures stay reachable by hover and by screen readers.
                const string marker = "\r\n사용 "; string tip = tips.GetToolTip(b) ?? ""; int cut = tip.IndexOf(marker, StringComparison.Ordinal); if (cut >= 0) tip = tip.Substring(0, cut);
                string described = b.AccessibleDescription ?? ""; int part = described.IndexOf(" · 사용 ", StringComparison.Ordinal); if (part >= 0) described = described.Substring(0, part);
                tips.SetToolTip(b, text == null ? tip : tip + marker + text); b.AccessibleDescription = text == null ? described : described + " · 사용 " + text;
            }
            if (changed) { places.PerformLayout(); places.Invalidate(); if (sidebarScroll != null) sidebarScroll.Update(); }
        }

        // Count badges in the pane headers and the totals/drive segments of the status bar.
        void UpdatePaneSummary()
        {
            int opened = 0, total = 0;
            for (int i = 0; i < paneCount && i < panes.Count; i++)
            {
                var p = panes[i]; var host = p.Opened ? p.ActiveHost : null; int count = -1;
                if (host != null && !host.IsBusy && host.CompleteCount > 0) try { count = host.ItemCount(false); } catch (System.Runtime.InteropServices.COMException) { } catch (InvalidOperationException) { }
                p.Strip.ItemCount = count;
                if (count >= 0) { opened++; total += count; }
            }
            status.Summary = (opened == paneCount ? "총 " : "열린 패널 ") + total.ToString("N0") + "개 항목";
            string root = panes.Count == 0 ? null : DriveRoot(PanePath(panes[activePane]));
            DriveSpace space = new DriveSpace();
            bool known = root != null && driveSpace.TryGetValue(root, out space) && space.Total > 0;
            if (!known) status.Drive = "";
            else
            {
                status.Drive = root.Substring(0, 2) + " 사용 가능 " + Gigabytes(space.Free) + " / " + Gigabytes(space.Total);
            }
            bool stale = !known || (DateTime.UtcNow - space.Read).TotalSeconds > 60;
            if (root != null && stale && Visible && (DateTime.UtcNow - driveAsked).TotalSeconds > 60) RefreshDriveSpace();
        }
    }
}
