using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace ProjectExplorer
{
    internal enum ConflictAction { Cancel, Overwrite, Skip, KeepBoth }

    // One pasted item. Source/Name come from the clipboard; DestName is decided by the plan.
    internal sealed class PasteRow
    {
        internal string Source, Name, DestName, Skip, SkipKind;
        internal bool IsDir, Conflict, Overwritable, Overwrite, SameFolderCopy, KeepBoth, Done, Failed, Unverified;
        // What the user was shown; checked again under the lock because time passes while the dialog is open.
        internal string SourceStamp, DestStamp, NoOverwriteReason;
        internal MoveEntry Entry;
        internal string Dest(string folder) { return Path.Combine(folder, Name); }
    }

    // Windows' own replace dialog is not used: the app must know, per item, which
    // files were copied, overwritten, renamed or skipped (accurate counts, a safe
    // undo record) and nothing may be overwritten without an explicit choice.
    internal static class PasteNames
    {
        static bool Taken(string folder, string name, HashSet<string> reserved)
        {
            string path = Path.Combine(folder, name);
            return File.Exists(path) || Directory.Exists(path) || reserved.Contains(path);
        }
        static void Split(string name, bool dir, out string stem, out string ext)
        {
            ext = dir ? "" : Path.GetExtension(name); stem = name.Substring(0, name.Length - ext.Length);
            if (stem.Length == 0) { stem = name; ext = ""; }
        }
        // Explorer style: "a - 복사본.txt", then "a - 복사본 (2).txt".
        internal static string CopyName(string folder, string name, bool dir, HashSet<string> reserved)
        {
            string stem, ext; Split(name, dir, out stem, out ext);
            string candidate = stem + " - 복사본" + ext;
            for (int n = 2; Taken(folder, candidate, reserved); n++) candidate = stem + " - 복사본 (" + n + ")" + ext;
            return candidate;
        }
        // "Keep both" into another folder: "a (2).txt", "a (3).txt".
        internal static string NumberedName(string folder, string name, bool dir, HashSet<string> reserved)
        {
            string stem, ext; Split(name, dir, out stem, out ext);
            string candidate; int n = 2;
            do { candidate = stem + " (" + n + ")" + ext; n++; } while (Taken(folder, candidate, reserved));
            return candidate;
        }
    }

    internal sealed class PasteConflictDialog : DarkToolWindow
    {
        internal ConflictAction Choice = ConflictAction.Cancel;
        internal PasteConflictDialog(IList<PasteRow> conflicts, string folder, bool move, bool anyOverwritable)
        {
            Text = "이름이 같은 항목이 있습니다"; ClientSize = new Size(580, 330); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; Name = "PasteConflictDialog";
            var head = new Label { Dock = DockStyle.Top, Height = 44, AccessibleName = "충돌 안내", Name = "paste-conflict-head", ForeColor = Palette.Text, BackColor = Palette.Surface };
            head.Text = "대상 폴더에 같은 이름이 " + conflicts.Count + "개 있습니다. " + (move ? "이동" : "복사") + " 방법을 고르세요. 겹치지 않는 항목은 영향받지 않습니다.";
            var list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, BackColor = Palette.Address, ForeColor = Palette.Text, AccessibleName = "겹치는 항목", Name = "paste-conflict-list", HorizontalScrollbar = true };
            foreach (var row in conflicts) list.Items.Add(Describe(row, folder));
            var note = new Label { Dock = DockStyle.Bottom, Height = 40, Name = "paste-conflict-note", ForeColor = Palette.Muted, BackColor = Palette.Surface };
            note.Text = anyOverwritable
                ? "덮어쓰기는 파일끼리일 때만 가능합니다. 폴더끼리 겹치면 합치지 않고 건너뜁니다. 읽기 전용 파일도 덮어쓰지 않습니다. 덮어쓴 파일은 Ctrl+Z로 되돌릴 수 없습니다."
                : "겹치는 항목이 폴더이거나 종류가 달라 덮어쓰지 않습니다. 건너뛰거나 둘 다 보관을 고르세요.";
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.RightToLeft, BackColor = Palette.Surface };
            Func<string, string, ConflictAction, int, ChromeButton> make = delegate (string text, string name, ConflictAction action, int width)
            {
                var b = new ChromeButton(text, null) { Width = width, Name = name, AccessibleName = text };
                b.Click += delegate { Choice = action; DialogResult = action == ConflictAction.Cancel ? DialogResult.Cancel : DialogResult.OK; Close(); };
                return b;
            };
            var cancel = make("취소", "paste-cancel", ConflictAction.Cancel, 84);
            var both = make("둘 다 보관", "paste-keepboth", ConflictAction.KeepBoth, 110);
            var skip = make("건너뛰기", "paste-skip", ConflictAction.Skip, 96);
            var over = make("덮어쓰기", "paste-overwrite", ConflictAction.Overwrite, 96);
            over.Enabled = anyOverwritable;
            buttons.Controls.Add(cancel); buttons.Controls.Add(both); buttons.Controls.Add(skip); buttons.Controls.Add(over);
            Content.Padding = new Padding(14);
            Content.Controls.Add(list); Content.Controls.Add(head); Content.Controls.Add(note); Content.Controls.Add(buttons);
            AcceptButton = both; CancelButton = cancel;
            Shown += delegate { both.Focus(); };
        }
        static string Info(string path, bool dir)
        {
            try
            {
                if (dir) return "폴더 · " + Directory.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm");
                var info = new FileInfo(path); return FormatSize(info.Length) + " · " + info.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
            }
            catch (Exception) { return "정보 없음"; }
        }
        static string FormatSize(long bytes) { return bytes < 1024 ? bytes + " B" : bytes < 1048576 ? (bytes / 1024) + " KB" : (bytes / 1048576) + " MB"; }
        static string Describe(PasteRow row, string folder)
        {
            string existing = row.Dest(folder);
            return row.Name + "   새: " + Info(row.Source, row.IsDir) + "   기존: " + Info(existing, Directory.Exists(existing));
        }
    }

    internal sealed class PasteOutcome { internal bool Complete; internal string Message; }

    internal static class FilePaste
    {
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static bool Inside(string folder, string parent) { return Same(folder, parent) || folder.StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        static ConflictAction Ask(ExplorerHost host, IList<PasteRow> conflicts, string folder, bool move)
        {
            using (var dialog = new PasteConflictDialog(conflicts, folder, move, conflicts.Any(x => x.Overwritable)))
            {
                dialog.ShowDialog(host.FindForm());
                return dialog.Choice;
            }
        }
        // Identity plus size/time: a file edited while the dialog was open no longer matches.
        static string Stamp(string path)
        {
            try
            {
                if (Directory.Exists(path)) return "D:" + FileMoveHistory.Identity(path);
                var info = new FileInfo(path);
                return "F:" + FileMoveHistory.Identity(path) + ":" + info.Length + ":" + info.LastWriteTimeUtc.Ticks;
            }
            catch (Exception) { return null; }
        }

        // Plans and asks WITHOUT holding the cross-window lock (the dialog may stay open for minutes),
        // then locks, re-checks everything the user saw and only then changes files.
        internal static PasteOutcome Run(ExplorerHost host, string[] paths, string target, bool move)
        {
            if (paths == null || paths.Length == 0) throw new IOException("선택한 파일이 없습니다.");
            if (paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Length) throw new IOException("중복된 항목이 포함되어 있습니다.");
            string folder = FileMoveHistory.LocalPath(target);
            if (!Directory.Exists(folder)) throw new IOException("대상 폴더가 없습니다.");
            var rows = new List<PasteRow>();
            foreach (string path in paths)
            {
                string source = FileMoveHistory.LocalPath(path);
                if (string.IsNullOrEmpty(Path.GetFileName(source))) throw new IOException("드라이브 루트 자체는 복사하거나 이동할 수 없습니다.");
                if (!File.Exists(source) && !Directory.Exists(source)) throw new IOException("원본이 없습니다: " + source);
                rows.Add(new PasteRow { Source = source, Name = Path.GetFileName(source), IsDir = Directory.Exists(source), SourceStamp = Stamp(source) });
            }
            foreach (var a in rows) foreach (var b in rows)
                    if (!ReferenceEquals(a, b) && a.Source.StartsWith(b.Source + "\\", StringComparison.OrdinalIgnoreCase)) throw new IOException("폴더와 그 하위 항목을 함께 " + (move ? "이동" : "복사") + "할 수 없습니다.");

            // 1. Decide every item on its own, so one problem never blocks the others.
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // existing targets already offered to ONE item for overwriting
            foreach (var row in rows)
            {
                if (row.IsDir && Inside(folder, row.Source)) { row.Skip = "자기 자신이나 하위 폴더에는 붙여넣을 수 없음"; row.SkipKind = "rule"; continue; }
                if (Same(Path.GetDirectoryName(row.Source), folder))
                {
                    if (move) { row.Skip = "이미 이 폴더에 있음"; row.SkipKind = "same"; continue; }
                    row.SameFolderCopy = true; row.DestName = PasteNames.CopyName(folder, row.Name, row.IsDir, reserved); reserved.Add(Path.Combine(folder, row.DestName)); continue;
                }
                string dest = row.Dest(folder);
                if (File.Exists(dest) || Directory.Exists(dest) || reserved.Contains(dest))
                {
                    row.Conflict = true; row.DestStamp = Stamp(dest);
                    // Only a file replacing a file that is already on disk may be overwritten, and only ONE item
                    // may claim a given target; otherwise the second would silently destroy the first.
                    if (row.IsDir || !File.Exists(dest) || reserved.Contains(dest)) { row.Overwritable = false; row.NoOverwriteReason = row.IsDir || Directory.Exists(dest) ? (row.IsDir ? "폴더는 합치지 않음" : "종류가 달라 덮어쓰지 않음") : "같은 이름의 다른 항목이 먼저 이 자리를 차지함"; }
                    else if (!claimed.Add(dest)) { row.Overwritable = false; row.NoOverwriteReason = "같은 이름의 다른 항목이 이미 이 파일을 덮어쓰도록 정해짐"; }
                    else row.Overwritable = true;
                    continue;
                }
                row.DestName = row.Name; reserved.Add(dest);
            }

            // 2. One question for all name conflicts (no lock held). Cancel changes nothing.
            var conflicts = rows.Where(x => x.Conflict).ToList();
            if (conflicts.Count > 0)
            {
                var action = Ask(host, conflicts, folder, move);
                if (action == ConflictAction.Cancel) return new PasteOutcome { Complete = false, Message = "붙여넣기를 취소했습니다 · 어떤 파일도 바꾸지 않았습니다." };
                foreach (var row in conflicts)
                {
                    string dest = row.Dest(folder);
                    if (action == ConflictAction.Skip) { row.Skip = "같은 이름이 있어 건너뜀"; row.SkipKind = "user"; }
                    else if (action == ConflictAction.KeepBoth) { row.KeepBoth = true; row.DestName = PasteNames.NumberedName(folder, row.Name, row.IsDir, reserved); reserved.Add(Path.Combine(folder, row.DestName)); }
                    else if (!row.Overwritable) { row.Skip = row.NoOverwriteReason; row.SkipKind = "rule"; }
                    else { row.Overwrite = true; row.DestName = row.Name; reserved.Add(dest); } // read-only / changed targets are judged under the lock
                }
            }
            return Locked(host, rows, folder, move);
        }

        static PasteOutcome Locked(ExplorerHost host, List<PasteRow> rows, string folder, bool move)
        {
            return FileMoveHistory.Locked(delegate
            {
                if (!Directory.Exists(folder)) throw new IOException("대상 폴더가 없습니다.");
                var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in rows) if (row.Skip == null && row.DestName != null) reserved.Add(Path.Combine(folder, row.DestName));
                // 3. Re-check what the user saw. Each item is settled alone; nothing is overwritten that was not chosen.
                foreach (var row in rows)
                {
                    if (row.Skip != null || row.DestName == null) continue;
                    try
                    {
                        if (row.SourceStamp == null || Stamp(row.Source) != row.SourceStamp) { row.Skip = "원본이 바뀌었거나 없어져 건너뜀"; row.SkipKind = "changed"; continue; }
                        string dest = Path.Combine(folder, row.DestName);
                        bool exists = File.Exists(dest) || Directory.Exists(dest);
                        if (row.Overwrite)
                        {
                            if (!File.Exists(dest) || Stamp(dest) != row.DestStamp) { row.Skip = "덮어쓸 파일이 바뀌어 건너뜀"; row.SkipKind = "changed"; row.Overwrite = false; }
                            else if ((File.GetAttributes(dest) & FileAttributes.ReadOnly) != 0) { row.Skip = "읽기 전용 파일은 덮어쓰지 않음"; row.SkipKind = "readonly"; row.Overwrite = false; }
                        }
                        else if (exists)
                        {
                            if (row.SameFolderCopy || row.KeepBoth)
                            {   // generated names: just pick the next free one
                                reserved.Remove(dest);
                                row.DestName = row.SameFolderCopy ? PasteNames.CopyName(folder, row.Name, row.IsDir, reserved) : PasteNames.NumberedName(folder, row.Name, row.IsDir, reserved);
                                reserved.Add(Path.Combine(folder, row.DestName));
                            }
                            else { row.Skip = "그 사이 같은 이름이 생겨 건너뜀"; row.SkipKind = "changed"; }
                        }
                        if (row.Skip == null) row.Entry = FileMoveHistory.Capture(row.Source, folder, row.DestName, row.Overwrite);
                    }
                    catch (Exception ex) { row.Skip = "확인할 수 없어 건너뜀(" + ex.Message + ")"; row.SkipKind = "changed"; row.Entry = null; }
                }

                var runnable = rows.Where(x => x.Skip == null && x.DestName != null && x.Entry != null).ToList();
                if (runnable.Count == 0) return new PasteOutcome { Complete = false, Message = Summary(rows, move, false, false) };
                var batch = new MoveBatch { Id = Guid.NewGuid().ToString("N"), Reason = "파일 작업이 완료되지 않았습니다. 확인할 수 없는 작업은 되돌리지 않습니다." }; FileMoveHistory.Add(batch);
                int groupErrors = 0;
                try
                {
                    groupErrors += RunGroup(host, runnable.Where(x => !x.Overwrite).ToList(), folder, move, 8 | 0x200 | 0x400 | 0x100000);
                    // No "rename on collision" here: these items were explicitly chosen to replace.
                    groupErrors += RunGroup(host, runnable.Where(x => x.Overwrite).ToList(), folder, move, 0x10 | 0x200 | 0x400 | 0x100000);
                }
                finally
                {
                    var moved = runnable.Where(x => x.Done && move).ToList();
                    bool overwritten = runnable.Any(x => x.Done && x.Overwrite);
                    bool unverified = groupErrors > 0 || rows.Any(x => x.Unverified);
                    batch.Items.AddRange(moved.Select(x => x.Entry));
                    if (overwritten) batch.Reason = "덮어쓴 파일은 되돌릴 수 없어 이 작업은 되돌리기를 지원하지 않습니다.";
                    else if (move && moved.Count > 0 && !unverified) batch.Reason = null;
                    else if (!move) batch.Reason = "파일 복사는 이동 되돌리기의 대상이 아닙니다.";
                    else batch.Reason = moved.Count > 0 ? "일부 이동 결과를 확인할 수 없어 되돌리기를 지원하지 않습니다." : "이동된 항목이 없습니다.";
                    FileMoveHistory.Update(batch);
                    // Nothing changed and nothing unclear: leave no barrier behind.
                    if (runnable.All(x => !x.Done) && !unverified) FileMoveHistory.Withdraw(batch.Id);
                }
                return new PasteOutcome { Complete = rows.All(x => x.Done), Message = Summary(rows, move, batch.Reason == null, runnable.Any(x => x.Done && x.Overwrite)) };
            });
        }

        // Returns the number of results that could not be verified.
        static int RunGroup(ExplorerHost host, List<PasteRow> group, string folder, bool move, uint flags)
        {
            if (group.Count == 0) return 0;
            object instance = null; IFileShellItem destination = null; uint cookie = 0; int errors = 0; var objects = new List<IFileShellItem>();
            var sink = new AppOperationSink();
            sink.Done = delegate (bool wasMove, IFileShellItem original, IFileShellItem created, int hr)
            {
                PasteRow row = null;
                try
                {
                    string source = AppFileCommands.ItemPath(original);
                    row = group.FirstOrDefault(x => Same(x.Entry.Source, source));
                    if (row == null) { errors++; return; }
                    if (hr < 0 || created == null)
                    {   // Windows says it failed; it is a confirmed failure only if the original is still there.
                        if (File.Exists(row.Entry.Source) || Directory.Exists(row.Entry.Source)) row.Failed = true; else row.Unverified = true;
                        return;
                    }
                    string path = AppFileCommands.ItemPath(created);
                    if (wasMove)
                    {
                        if (FileMoveHistory.Identity(path) != row.Entry.Identity || File.Exists(row.Entry.Source) || Directory.Exists(row.Entry.Source)) { row.Unverified = true; return; }
                        row.Entry.Destination = path;
                    }
                    else if (!File.Exists(path) && !Directory.Exists(path)) { row.Unverified = true; return; }
                    row.Done = true;
                }
                catch (Exception) { if (row != null) row.Unverified = true; else errors++; }
            };
            try
            {
                instance = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
                var operation = (IAppFileOperation)instance;
                Native.Check(operation.SetOperationFlags(flags)); Native.Check(operation.SetOwnerWindow(host.FindForm().Handle)); Native.Check(operation.Advise(sink, out cookie));
                destination = AppFileCommands.ShellItem(folder);
                foreach (var row in group)
                {
                    var item = AppFileCommands.ShellItem(row.Entry.Source); objects.Add(item);
                    string name = Same(row.DestName, row.Name) ? null : row.DestName;
                    Native.Check(move ? operation.MoveItem(item, destination, name, null) : operation.CopyItem(item, destination, name, null));
                }
                operation.PerformOperations();
            }
            catch (Exception) { errors++; }
            finally
            {
                if (instance != null && cookie != 0) ((IAppFileOperation)instance).Unadvise(cookie);
                foreach (var item in objects) Native.Release(item);
                Native.Release(destination); Native.Release(instance); GC.KeepAlive(sink);
            }
            // No (or an unusable) report for an item means its outcome is unknown, not that it failed.
            foreach (var row in group) if (!row.Done && !row.Failed) row.Unverified = true;
            return errors;
        }

        static string Summary(List<PasteRow> rows, bool move, bool undoable, bool overwritten)
        {
            string verb = move ? "이동" : "복사";
            int done = rows.Count(x => x.Done), over = rows.Count(x => x.Done && x.Overwrite);
            int copyNamed = rows.Count(x => x.Done && x.SameFolderCopy), both = rows.Count(x => x.Done && x.KeepBoth);
            int failed = rows.Count(x => x.Failed), unknown = rows.Count(x => x.Unverified), skipped = rows.Count(x => x.Skip != null);
            // Moving items that already sit in this folder is the only thing requested: say so exactly.
            if (move && done == 0 && failed == 0 && unknown == 0 && rows.Count > 0 && rows.All(x => x.SkipKind == "same"))
                return "같은 폴더에서 잘라내기한 항목은 이미 이 폴더에 있어 이동하지 않았고 아무것도 바꾸지 않았습니다.";
            var parts = new List<string>();
            parts.Add(done > 0 ? verb + " " + done + "개 완료" : verb + "한 항목이 없습니다");
            if (copyNamed > 0) parts.Add("같은 폴더 사본 " + copyNamed + "개('- 복사본')");
            if (both > 0) parts.Add("둘 다 보관 " + both + "개(이름 뒤에 번호)");
            if (over > 0) parts.Add("덮어씀 " + over + "개");
            if (skipped > 0)
            {
                // A skip the user chose needs no explanation; a rule-based one says why.
                var why = rows.Where(x => x.Skip != null && x.SkipKind != "user").GroupBy(x => x.Skip).Select(g => g.Key + " " + g.Count()).ToArray();
                parts.Add("건너뜀 " + skipped + "개" + (why.Length > 0 ? "(" + string.Join(", ", why) + ")" : ""));
            }
            if (failed > 0) parts.Add("실패 " + failed + "개 · 원본은 그대로 남아 있습니다");
            if (unknown > 0) parts.Add("결과를 확인하지 못한 항목 " + unknown + "개 · 원본과 대상 폴더를 직접 확인하세요");
            string text = string.Join(" · ", parts);
            if (overwritten) text += " · 덮어쓴 파일이 있어 Ctrl+Z로 되돌릴 수 없습니다";
            else if (done > 0 && !move) text += " · 복사는 Ctrl+Z로 되돌리지 않습니다";
            else if (done > 0 && move && undoable) text += " · Ctrl+Z로 이 앱의 이동 되돌리기";
            else if (done > 0 && move) text += " · 이 작업은 Ctrl+Z로 되돌릴 수 없습니다";
            return text;
        }
    }
}
