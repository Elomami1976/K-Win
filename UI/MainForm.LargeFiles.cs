using System.Diagnostics;
using KWin.Controls;
using KWin.Core;
using KWin.Models;
using KWin.Themes;
using KWin.UI.Pages;
using KWin.Utils;
using Microsoft.VisualBasic.FileIO;
using static KWin.Utils.Loc;

namespace KWin.UI
{
    public partial class MainForm
    {
        /// <summary>Tools &gt; Large files: what is filling the disk. Only ticked files are ever removed.</summary>
        private Control BuildLargeFilesSection()
        {
            var card = new RoundedPanel { Kind = SurfaceKind.Card, Padding = new Padding(14) };
            var grid = Ui.Grid(1, 5);
            Ui.Rows(grid, (SizeType.Absolute, 44), (SizeType.Absolute, 26), (SizeType.Percent, 100), (SizeType.Absolute, 46), (SizeType.Absolute, 44));

            string folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            CancellationTokenSource? scan = null;

            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };

            AccentButton Btn(string text, bool primary, Control parent)
            {
                var b = new AccentButton { Text = text, Secondary = !primary, FontSize = 9.5f, Height = 34, Margin = new Padding(0, 4, 8, 0) };
                using (var g = CreateGraphics())
                    b.Width = TextRenderer.MeasureText(g, text, UiFonts.Semibold(9.5f)).Width + Draw.S(this, 36);
                parent.Controls.Add(b);
                return b;
            }

            var choose = Btn(Get("large.choose"), false, toolbar);
            var sizes = new[] { 10L, 100L, 500L, 1024L };
            var minimum = new ThemedComboBox { Width = 130, Font = UiFonts.Regular(9.5f), Margin = new Padding(0, 6, 10, 0) };
            minimum.Items.AddRange(sizes.Select(m => (object)Loc.Ltr($"≥ {CleanupManager.FormatSize(m * 1024 * 1024)}")).ToArray());
            minimum.SelectedIndex = 1;
            toolbar.Controls.Add(minimum);
            var start = Btn(Get("large.scan"), true, toolbar);
            var cancel = Btn(Get("common.cancel"), false, toolbar);
            cancel.Enabled = false;
            grid.Controls.Add(toolbar, 0, 0);

            var folderLabel = new ThemedLabel { Dock = DockStyle.Fill, Role = TextRole.Muted, Font = UiFonts.Regular(9.5f), AutoEllipsis = true, Text = Loc.Ltr(folder) };
            grid.Controls.Add(folderLabel, 0, 1);

            var list = new ThemedListView { Dock = DockStyle.Fill, CheckBoxes = true, ShowItemToolTips = true };
            list.Columns.Add(Get("apps.col_name"), 240);
            list.Columns.Add(Get("apps.col_size"), 100);
            list.Columns.Add(Get("large.col_modified"), 110);
            list.Columns.Add(Get("apps.col_type"), 100);
            list.Columns.Add(Get("large.col_location"), 300);
            list.NumericColumns.Add(1);
            list.NumericColumns.Add(2);
            grid.Controls.Add(list, 0, 2);

            var open = Btn(Get("large.open"), false, actions);
            var recycle = Btn(Get("large.recycle"), true, actions);
            var status = new ThemedLabel { AutoSize = true, Role = TextRole.Muted, Font = UiFonts.Regular(9f), Margin = new Padding(0, 14, 0, 0), AutoEllipsis = false };
            actions.Controls.Add(status);
            grid.Controls.Add(actions, 0, 3);
            grid.Controls.Add(Ui.Text(Get("large.note"), UiFonts.Regular(9.5f), TextRole.Muted, wrap: true), 0, 4);

            // Folders and protected files cannot be ticked.
            list.ItemCheck += (s, e) =>
            {
                if (list.Items[e.Index].Tag is SizedItem { IsProtected: true }) e.NewValue = CheckState.Unchecked;
            };

            async Task ScanAsync()
            {
                if (scan != null) return;
                using var cts = new CancellationTokenSource();
                scan = cts;
                start.Enabled = choose.Enabled = recycle.Enabled = false;
                cancel.Enabled = true;
                list.Items.Clear();
                status.Text = Get("large.scanning", 0);
                var progress = new Progress<int>(n => { if (scan == cts) status.Text = Get("large.scanning", n); });
                string root = folder;
                long min = sizes[minimum.SelectedIndex] * 1024 * 1024;
                try
                {
                    var found = await Task.Run(() => LargeFileScanner.Scan(root, min, progress: progress, ct: cts.Token), cts.Token);
                    scan = null; // late progress reports must not overwrite the result
                    list.BeginUpdate();
                    foreach (var f in found)
                    {
                        var item = new ListViewItem(Path.GetFileName(f.Path)) { Tag = f, ToolTipText = f.Path };
                        item.SubItems.Add(Loc.Ltr(CleanupManager.FormatSize(f.Bytes))).Tag = f.Bytes;
                        item.SubItems.Add(f.Modified.ToString("d", Loc.Culture)).Tag = f.Modified.Ticks;
                        item.SubItems.Add(Get(f.IsFolder ? "large.type_folder" : f.IsProtected ? "large.type_protected" : "large.type_file"));
                        item.SubItems.Add(Loc.Ltr(Path.GetDirectoryName(f.Path) ?? ""));
                        list.Items.Add(item);
                    }
                    list.EndUpdate();
                    status.Text = Get("large.found", found.Count);
                }
                catch (OperationCanceledException) { status.Text = Get("large.cancelled"); }
                catch (Exception ex)
                {
                    Logger.Instance.Error("LargeFileScan", root, ex);
                    status.Text = ex.Message;
                }
                finally
                {
                    scan = null;
                    start.Enabled = choose.Enabled = recycle.Enabled = true;
                    cancel.Enabled = false;
                }
            }

            void ChooseFolder(string path)
            {
                folder = path;
                folderLabel.Text = Loc.Ltr(path);
            }

            void OpenLocation()
            {
                var item = list.SelectedItems.Count > 0 ? list.SelectedItems[0] : null;
                if (item?.Tag is not SizedItem f) return;
                var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                Process.Start(explorer, $"/select,\"{f.Path}\"")?.Dispose();
            }

            void RecycleTicked()
            {
                var ticked = list.CheckedItems.Cast<ListViewItem>().ToList();
                if (ticked.Count == 0) { status.Text = Get("large.none_ticked"); return; }
                if (DevMode.IsUiPreview) { ShowDevPreviewBlocked(Get("large.op_name")); return; }

                var lines = new List<string> { Get("large.confirm", ticked.Count) };
                lines.AddRange(ticked.Select(i => (SizedItem)i.Tag!).Select(f => $"  • {f.Path} ({CleanupManager.FormatSize(f.Bytes)})"));
                if (!PreviewDialog.ShowPreview(this, Get("large.op_name"), lines, null)) return;

                var removed = new List<string>();
                var errors = new List<string>();
                foreach (var item in ticked)
                {
                    var f = (SizedItem)item.Tag!;
                    try
                    {
                        var info = new FileInfo(f.Path);
                        if (!info.Exists || SafeFileWalker.IsReparsePoint(info) || LargeFileScanner.IsProtected(info))
                        {
                            errors.Add($"{f.Path}: {Get("large.changed")}");
                            continue;
                        }
                        // Windows asks before deleting permanently (no Recycle Bin, or file too large for it).
                        FileSystem.DeleteFile(f.Path, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
                        removed.Add(f.Path);
                        list.Items.Remove(item);
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex) { errors.Add($"{f.Path}: {ex.Message}"); }
                }

                status.Text = Get("large.done", removed.Count, errors.Count);
                if (removed.Count == 0 && errors.Count == 0) return;
                RecordOperation(Get("large.op_name"),
                    errors.Count == 0 ? OperationStatus.Completed : OperationStatus.Failed, Reversibility.None,
                    string.Join(", ", removed), errors.Count > 0 ? string.Join(" | ", errors) : null);
                SetStatus(status.Text, errors.Count > 0);
            }

            choose.Click += (s, e) =>
            {
                using var dialog = new FolderBrowserDialog { SelectedPath = folder, UseDescriptionForTitle = true, Description = Get("large.choose") };
                if (dialog.ShowDialog(this) == DialogResult.OK) ChooseFolder(dialog.SelectedPath);
            };
            start.Click += async (s, e) => await ScanAsync();
            cancel.Click += (s, e) => scan?.Cancel();
            open.Click += (s, e) => OpenLocation();
            recycle.Click += (s, e) => RecycleTicked();
            list.DoubleClick += async (s, e) =>
            {
                // Double-click: look inside a folder, or show a file in Explorer.
                if (list.SelectedItems.Count == 0 || list.SelectedItems[0].Tag is not SizedItem f) return;
                if (!f.IsFolder) OpenLocation();
                else if (scan == null) { ChooseFolder(f.Path); await ScanAsync(); }
            };

            card.Controls.Add(grid);
            return card;
        }
    }
}
