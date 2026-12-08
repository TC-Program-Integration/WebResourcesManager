using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.UI.Guided;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MscrmTools.WebresourcesManager.Forms
{
    /// <summary>
    /// Lists every loaded web resource with the local file it is linked to, and lets the
    /// user link, relink or unlink them in one place. Nothing changes until Save.
    /// </summary>
    public class FileLinksDialog : Form
    {
        private const string FilterAll = "All web resources";
        private const string FilterChanged = "Pending changes";
        private const string FilterLinked = "Linked";
        private const string FilterMissing = "File missing";
        private const string FilterNotLinked = "Not linked";

        private const string StatusChanged = "Changed";
        private const string StatusLinked = "Linked";
        private const string StatusLinkedAuto = "Linked (auto, not saved)";
        private const string StatusMissing = "File missing";
        private const string StatusNotLinked = "Not linked";
        private const string StatusProposed = "Proposed match";
        private const string StatusSeveralMatches = "Several matches, use Browse";

        private readonly DataGridViewCheckBoxColumn colAccept;
        private readonly DataGridViewTextBoxColumn colFile;
        private readonly DataGridViewTextBoxColumn colName;
        private readonly DataGridViewTextBoxColumn colStatus;
        private readonly DataGridViewTextBoxColumn colType;
        private readonly ToolStripComboBox cbbFilter;
        private readonly DataGridView dgv;
        private readonly Label lblSummary;
        private readonly List<LinkRow> rows;
        private readonly Settings settings;
        private readonly ToolStripButton tsbIncludeLinked;
        private readonly ToolStripTextBox txtSearch;

        public FileLinksDialog(IEnumerable<Webresource> resources, Settings settings)
        {
            this.settings = settings;
            rows = resources
                .Where(r => !string.IsNullOrEmpty(r?.Name))
                .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .Select(r => new LinkRow
                {
                    Resource = r,
                    CurrentPath = r.FilePath,
                    Path = r.FilePath,
                    SavedPath = settings.GetFileBinding(r.Name)
                })
                .ToList();

            Text = @"File links";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Look.Px(1100), Look.Px(660));
            MinimumSize = new Size(Look.Px(720), Look.Px(420));
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;
            Padding = new Padding(Look.Px(16));

            // Toolbar
            var toolStrip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, BackColor = Look.Surface, ForeColor = Look.Ink, Font = Look.Body };
            var tsbAutoMatch = new ToolStripButton("Auto-match from folder...") { ToolTipText = "Pick a folder and get a proposed file for each web resource" };
            tsbAutoMatch.Click += (s, e) => AutoMatch();
            tsbIncludeLinked = new ToolStripButton("Include linked") { CheckOnClick = true, ToolTipText = "Also propose new files for web resources that are already linked" };
            var tsbBrowse = new ToolStripButton("Browse...") { ToolTipText = "Pick the local file for the selected web resource" };
            tsbBrowse.Click += (s, e) => BrowseForSelectedRow();
            var tsbUnlink = new ToolStripButton("Unlink") { ToolTipText = "Remove the link of the selected web resources" };
            tsbUnlink.Click += (s, e) => UnlinkSelectedRows();
            var tsbOpenFolder = new ToolStripButton("Open folder") { ToolTipText = "Open the folder containing the selected file" };
            tsbOpenFolder.Click += (s, e) => OpenSelectedFolder();
            cbbFilter = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AutoSize = false, Width = Look.Px(160) };
            cbbFilter.Items.AddRange(new object[] { FilterAll, FilterNotLinked, FilterMissing, FilterChanged, FilterLinked });
            cbbFilter.SelectedIndex = 0;
            cbbFilter.SelectedIndexChanged += (s, e) => RefreshGrid();
            txtSearch = new ToolStripTextBox { AutoSize = false, Width = Look.Px(200), ToolTipText = "Filter by web resource name or file path" };
            txtSearch.TextChanged += (s, e) => RefreshGrid();

            toolStrip.Items.AddRange(new ToolStripItem[]
            {
                tsbAutoMatch, tsbIncludeLinked, new ToolStripSeparator(),
                tsbBrowse, tsbUnlink, tsbOpenFolder, new ToolStripSeparator(),
                new ToolStripLabel("Show:"), cbbFilter, new ToolStripLabel("Search:"), txtSearch
            });

            var lblHelp = new Label
            {
                Dock = DockStyle.Top,
                AutoSize = false,
                Height = Look.Px(28),
                Padding = new Padding(0, Look.Px(6), 0, Look.Px(4)),
                Tag = "muted",
                ForeColor = Look.Muted,
                BackColor = Look.Page,
                Font = Look.Small,
                Text = @"Double-click a row or drop a file on it to link it. Dropping several files links each one to the web resource with the matching name. Nothing is changed until you click Save."
            };

            // Grid
            colAccept = new DataGridViewCheckBoxColumn { HeaderText = @"Accept", Width = Look.Px(60), SortMode = DataGridViewColumnSortMode.NotSortable };
            colName = new DataGridViewTextBoxColumn { HeaderText = @"Web resource", Width = Look.Px(330), ReadOnly = true, SortMode = DataGridViewColumnSortMode.Automatic };
            colType = new DataGridViewTextBoxColumn { HeaderText = @"Type", Width = Look.Px(80), ReadOnly = true, SortMode = DataGridViewColumnSortMode.Automatic };
            colFile = new DataGridViewTextBoxColumn { HeaderText = @"Local file", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Automatic };
            colStatus = new DataGridViewTextBoxColumn { HeaderText = @"Status", Width = Look.Px(190), ReadOnly = true, SortMode = DataGridViewColumnSortMode.Automatic };

            dgv = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AllowDrop = true,
                AutoGenerateColumns = false,
                BackgroundColor = Look.Surface,
                GridColor = Look.Line,
                BorderStyle = BorderStyle.FixedSingle,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                Font = Look.Body
            };
            dgv.DefaultCellStyle.BackColor = Look.Surface;
            dgv.DefaultCellStyle.ForeColor = Look.Ink;
            dgv.Columns.AddRange(colAccept, colName, colType, colFile, colStatus);
            dgv.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (dgv.IsCurrentCellDirty) dgv.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            dgv.CellValueChanged += Dgv_CellValueChanged;
            dgv.DataError += (s, e) => e.ThrowException = false;
            dgv.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex != colAccept.Index) BrowseForSelectedRow();
            };
            dgv.DragEnter += (s, e) => e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
            dgv.DragDrop += Dgv_DragDrop;

            // Bottom bar
            lblSummary = new Label { Dock = DockStyle.Fill, Tag = "muted", TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, ForeColor = Look.Muted, BackColor = Look.Page, Font = Look.Small };
            var btnSave = Ui.Primary("Save", Save);
            var btnCancel = Ui.Secondary("Cancel", () => { DialogResult = DialogResult.Cancel; Close(); });
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Margin = new Padding(Look.Px(8), 0, 0, 0);
            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 3, Padding = new Padding(0, Look.Px(12), 0, 0), BackColor = Look.Page };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Controls.Add(lblSummary, 0, 0);
            bottom.Controls.Add(btnSave, 1, 0);
            bottom.Controls.Add(btnCancel, 2, 0);

            Controls.Add(dgv);
            Controls.Add(lblHelp);
            Controls.Add(toolStrip);
            Controls.Add(bottom);

            CancelButton = btnCancel;

            RefreshGrid();
            Native.WatchTheme(this, RefreshGrid);
        }

        private static string GetTypeLabel(Webresource resource)
        {
            return resource.Type == 0 ? string.Empty : ((WebresourceType)resource.Type).ToString();
        }

        /// <summary>
        /// Asks for a folder, then proposes a file for each web resource found there
        /// </summary>
        private void AutoMatch()
        {
            using (var fbd = new FolderBrowserDialog { Description = @"Folder containing your web resource files" })
            {
                if (!string.IsNullOrEmpty(settings.LastFolderUsed) && Directory.Exists(settings.LastFolderUsed))
                {
                    fbd.SelectedPath = settings.LastFolderUsed;
                }

                if (fbd.ShowDialog(this) != DialogResult.OK) return;

                Cursor = Cursors.WaitCursor;
                try
                {
                    ApplyMatches(FileLinkMatcher.GetFiles(fbd.SelectedPath), tsbIncludeLinked.Checked, out var proposed, out var ambiguous);

                    var message = $"{proposed} link(s) proposed.";
                    if (ambiguous > 0)
                    {
                        message += $"\n\n{ambiguous} web resource(s) matched several files equally well and were left for you to pick with Browse.";
                    }
                    if (proposed > 0)
                    {
                        message += "\n\nReview the proposals (untick the ones you don't want), then click Save.";
                        cbbFilter.SelectedItem = FilterChanged;
                    }

                    MessageBox.Show(this, message, @"Auto-match", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
            }
        }

        /// <summary>
        /// Turns matches into proposals in the grid; already linked rows are skipped unless includeLinked
        /// </summary>
        private void ApplyMatches(List<string> files, bool includeLinked, out int proposed, out int ambiguous)
        {
            var targets = rows
                .Where(r => includeLinked || string.IsNullOrEmpty(r.Path) || !File.Exists(r.Path))
                .ToList();

            var matches = FileLinkMatcher.Match(targets.Select(r => r.Resource.Name), files);

            proposed = 0;
            ambiguous = 0;
            for (var i = 0; i < targets.Count; i++)
            {
                var match = matches[i];
                if (match.IsAmbiguous)
                {
                    targets[i].Candidates = match.Candidates;
                    ambiguous++;
                }
                if (match.FilePath == null || string.Equals(match.FilePath, targets[i].Path, StringComparison.OrdinalIgnoreCase)) continue;

                targets[i].ProposedPath = match.FilePath;
                targets[i].Accept = true;
                proposed++;
            }

            RefreshGrid();
        }

        private void BrowseForSelectedRow()
        {
            var row = GetSelectedRows().FirstOrDefault();
            if (row == null) return;

            using (var ofd = new OpenFileDialog { Title = $@"Local file for {row.Resource.Name}", CheckFileExists = true })
            {
                var currentPath = row.EffectivePath ?? row.Candidates?.FirstOrDefault();
                var folder = !string.IsNullOrEmpty(currentPath) ? System.IO.Path.GetDirectoryName(currentPath) : settings.LastFolderUsed;
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                {
                    ofd.InitialDirectory = folder;
                }
                ofd.FileName = row.Resource.Name.Split('/').Last();

                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    row.SetPath(ofd.FileName);
                    RefreshGrid();
                }
            }
        }

        private void Dgv_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != colAccept.Index) return;

            var gridRow = dgv.Rows[e.RowIndex];
            if (gridRow.Tag is LinkRow row && row.ProposedPath != null)
            {
                row.Accept = gridRow.Cells[colAccept.Index].Value as bool? == true;
                UpdateGridRow(gridRow, row);
                UpdateSummary();
            }
        }

        /// <summary>
        /// One file dropped on a row links it to that row; several files are linked by matching names
        /// </summary>
        private void Dgv_DragDrop(object sender, DragEventArgs e)
        {
            if (!(e.Data.GetData(DataFormats.FileDrop) is string[] dropped)) return;

            var files = dropped.Where(File.Exists).ToList();
            if (files.Count == 0) return;

            if (files.Count == 1)
            {
                var point = dgv.PointToClient(new Point(e.X, e.Y));
                var hit = dgv.HitTest(point.X, point.Y);
                if (hit.RowIndex >= 0 && dgv.Rows[hit.RowIndex].Tag is LinkRow row)
                {
                    row.SetPath(files[0]);
                    RefreshGrid();
                    return;
                }
            }

            ApplyMatches(files, true, out var proposed, out _);
            if (proposed == 0)
            {
                MessageBox.Show(this, @"None of the dropped files matches a web resource name. Drop a single file on a row to link it to that web resource.",
                    @"File links", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private List<LinkRow> GetSelectedRows()
        {
            return dgv.SelectedRows.Cast<DataGridViewRow>()
                .Select(r => r.Tag as LinkRow)
                .Where(r => r != null)
                .ToList();
        }

        private bool MatchesFilter(LinkRow row)
        {
            var search = txtSearch.Text.Trim();
            if (search.Length > 0
                && row.Resource.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0
                && (row.EffectivePath ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            var status = row.Status;
            switch (cbbFilter.SelectedItem as string)
            {
                case FilterNotLinked: return status == StatusNotLinked || status == StatusSeveralMatches;
                case FilterMissing: return status == StatusMissing;
                case FilterChanged: return status == StatusChanged || status == StatusProposed;
                case FilterLinked: return status == StatusLinked || status == StatusLinkedAuto;
                default: return true;
            }
        }

        private void OpenSelectedFolder()
        {
            var path = GetSelectedRows().FirstOrDefault()?.EffectivePath;
            if (string.IsNullOrEmpty(path)) return;

            if (File.Exists(path))
            {
                Process.Start("explorer.exe", $"/select,\"{path}\"");
            }
            else if (Directory.Exists(System.IO.Path.GetDirectoryName(path)))
            {
                Process.Start("explorer.exe", $"\"{System.IO.Path.GetDirectoryName(path)}\"");
            }
        }

        private void RefreshGrid()
        {
            var selected = new HashSet<LinkRow>(GetSelectedRows());
            var sortColumn = dgv.SortedColumn;
            var sortOrder = dgv.SortOrder;

            dgv.SuspendLayout();
            dgv.Rows.Clear();

            foreach (var row in rows.Where(MatchesFilter))
            {
                var gridRow = new DataGridViewRow { Tag = row };
                // Only proposals get a checkbox. Other rows use an empty text cell, whose null
                // value must be formatted as a string rather than the checkbox column's false.
                gridRow.Cells.Add(row.ProposedPath != null
                    ? (DataGridViewCell)new DataGridViewCheckBoxCell()
                    : new DataGridViewTextBoxCell { Style = { NullValue = string.Empty } });
                gridRow.Cells.Add(new DataGridViewTextBoxCell());
                gridRow.Cells.Add(new DataGridViewTextBoxCell());
                gridRow.Cells.Add(new DataGridViewTextBoxCell());
                gridRow.Cells.Add(new DataGridViewTextBoxCell());
                gridRow.Cells[colAccept.Index].ReadOnly = row.ProposedPath == null;
                UpdateGridRow(gridRow, row);
                dgv.Rows.Add(gridRow);
                gridRow.Selected = selected.Contains(row);
            }

            if (sortColumn != null && sortOrder != SortOrder.None)
            {
                dgv.Sort(sortColumn, sortOrder == SortOrder.Ascending ? System.ComponentModel.ListSortDirection.Ascending : System.ComponentModel.ListSortDirection.Descending);
            }

            dgv.ResumeLayout();
            UpdateSummary();
        }

        /// <summary>
        /// Applies the accepted links to the web resources and the settings, then closes
        /// </summary>
        private void Save()
        {
            foreach (var row in rows)
            {
                var path = string.IsNullOrEmpty(row.EffectivePath) ? null : row.EffectivePath;

                if (!string.Equals(path, row.Resource.FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    // The FilePath setter also stores the link in the settings
                    row.Resource.FilePath = path;
                }
                else
                {
                    // Links found automatically (local folder, loaded from disk) are saved too
                    settings.SetFileBinding(row.Resource.Name, path);
                }
            }

            DialogResult = DialogResult.OK;
            Close();
        }

        private void UnlinkSelectedRows()
        {
            foreach (var row in GetSelectedRows())
            {
                row.SetPath(null);
            }

            RefreshGrid();
        }

        private void UpdateGridRow(DataGridViewRow gridRow, LinkRow row)
        {
            var status = row.Status;
            if (row.ProposedPath != null)
            {
                gridRow.Cells[colAccept.Index].Value = row.Accept;
            }
            gridRow.Cells[colName.Index].Value = row.Resource.Name;
            gridRow.Cells[colType.Index].Value = GetTypeLabel(row.Resource);
            gridRow.Cells[colFile.Index].Value = row.ProposedPath != null && row.Accept ? row.ProposedPath : row.Path;
            gridRow.Cells[colStatus.Index].Value = status;

            Color color;
            switch (status)
            {
                case StatusMissing: color = Look.Danger; break;
                case StatusNotLinked: color = Look.Muted; break;
                case StatusSeveralMatches: color = Color.DarkOrange; break;
                case StatusChanged:
                case StatusProposed: color = Look.Accent; break;
                default: color = Look.Ink; break;
            }
            gridRow.DefaultCellStyle.ForeColor = color;
            gridRow.DefaultCellStyle.BackColor = Look.Surface;
            gridRow.DefaultCellStyle.SelectionBackColor = Look.AccentWash;
            gridRow.DefaultCellStyle.SelectionForeColor = Look.Ink;
        }

        private void UpdateSummary()
        {
            var statuses = rows.Select(r => r.Status).ToList();
            var linked = statuses.Count(s => s == StatusLinked || s == StatusLinkedAuto);
            var notLinked = statuses.Count(s => s == StatusNotLinked || s == StatusSeveralMatches);
            var missing = statuses.Count(s => s == StatusMissing);
            var changes = statuses.Count(s => s == StatusChanged || s == StatusProposed);

            lblSummary.Text = $@"{rows.Count} web resources: {linked} linked, {notLinked} not linked, {missing} with a missing file. {changes} pending change(s).";
        }

        /// <summary>
        /// One row of the grid: a web resource, its current link and the proposed one
        /// </summary>
        private class LinkRow
        {
            public bool Accept { get; set; }

            /// <summary>Files that matched equally well during the last auto-match</summary>
            public List<string> Candidates { get; set; }

            public string CurrentPath { get; set; }

            /// <summary>Path that will be saved, taking an accepted proposal into account</summary>
            public string EffectivePath => ProposedPath != null && Accept ? ProposedPath : Path;

            public string Path { get; set; }
            public string ProposedPath { get; set; }
            public Webresource Resource { get; set; }
            public string SavedPath { get; set; }

            /// <summary>
            /// What the row will do on Save, shown in the Status column
            /// </summary>
            public string Status
            {
                get
                {
                    if (ProposedPath != null && Accept) return StatusProposed;

                    if (string.IsNullOrEmpty(Path))
                    {
                        if (!string.IsNullOrEmpty(CurrentPath)) return StatusChanged;
                        return Candidates?.Count > 1 ? StatusSeveralMatches : StatusNotLinked;
                    }

                    if (!File.Exists(Path)) return Candidates?.Count > 1 ? StatusSeveralMatches : StatusMissing;
                    if (!string.Equals(Path, CurrentPath, StringComparison.OrdinalIgnoreCase)) return StatusChanged;

                    return string.Equals(Path, SavedPath, StringComparison.OrdinalIgnoreCase) ? StatusLinked : StatusLinkedAuto;
                }
            }

            public void SetPath(string path)
            {
                Path = path;
                Candidates = null;
                ProposedPath = null;
                Accept = false;
            }
        }
    }
}
