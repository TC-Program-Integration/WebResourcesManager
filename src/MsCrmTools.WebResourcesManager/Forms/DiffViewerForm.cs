using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.UI.Guided;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace MscrmTools.WebresourcesManager.Forms
{
    /// <summary>
    /// Shows the differences between the version of a web resource on the organization and
    /// the version that would be pushed
    /// </summary>
    public class DiffViewerForm : Form
    {
        private readonly string localBase64;
        private readonly string name;
        private readonly string serverBase64;
        private readonly Settings settings;

        public DiffViewerForm(string name, int type, string serverBase64, string localBase64, Settings settings)
            : this(name, type, serverBase64, localBase64, settings, null)
        {
        }

        /// <param name="openedBase64">
        /// Content on the organization when the web resource was opened. When given and different from
        /// the current organization content (someone else pushed meanwhile), a second tab shows what they changed
        /// </param>
        public DiffViewerForm(string name, int type, string serverBase64, string localBase64, Settings settings, string openedBase64)
        {
            this.name = name;
            this.serverBase64 = serverBase64;
            this.localBase64 = localBase64;
            this.settings = settings;

            Text = $@"Compare with organization - {name}";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Look.Px(1000), Look.Px(700));
            MinimumSize = new Size(Look.Px(500), Look.Px(300));
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;
            Padding = new Padding(Look.Px(16));

            var legend = new Label
            {
                Dock = DockStyle.Top,
                Height = Look.Px(26),
                Padding = new Padding(0, Look.Px(2), 0, Look.Px(4)),
                Tag = "muted",
                ForeColor = Look.Muted,
                BackColor = Look.Page,
                Font = Look.Small,
                Text = serverBase64 == null
                    ? @"This web resource doesn't exist on the organization yet: every line is new."
                    : @"Lines starting with - are only on the organization, lines starting with + are only in your version."
            };

            var rtb = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                WordWrap = false,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Look.Mono
            };

            var btnCompareTool = Ui.Secondary("Open in compare tool", OpenInCompareTool);
            btnCompareTool.Enabled = !string.IsNullOrWhiteSpace(settings.CompareToolPath);
            var btnClose = Ui.Secondary("Close", () => { DialogResult = DialogResult.Cancel; Close(); });
            btnClose.DialogResult = DialogResult.Cancel;
            btnClose.Margin = new Padding(Look.Px(8), 0, 0, 0);
            var lblSummary = new Label { Dock = DockStyle.Fill, Tag = "muted", TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, ForeColor = Look.Muted, BackColor = Look.Page, Font = Look.Small };

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 3, Padding = new Padding(0, Look.Px(10), 0, 0), BackColor = Look.Page };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Controls.Add(lblSummary, 0, 0);
            bottom.Controls.Add(btnCompareTool, 1, 0);
            bottom.Controls.Add(btnClose, 2, 0);

            var showTheirChanges = openedBase64 != null && serverBase64 != null && openedBase64 != serverBase64 && !IsBinaryType(type);
            if (showTheirChanges)
            {
                var tabs = new TabControl { Dock = DockStyle.Fill, Font = Look.Body };
                var tabYours = new TabPage(@"Organization vs your version") { BackColor = Look.Page };
                var tabTheirs = new TabPage(@"What someone else changed on the organization") { BackColor = Look.Page };
                tabYours.Controls.Add(rtb);
                tabYours.Controls.Add(legend);

                var rtbTheirs = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, BackColor = Look.Surface, ForeColor = Look.Ink, BorderStyle = BorderStyle.FixedSingle, Font = rtb.Font };
                var legendTheirs = new Label
                {
                    Dock = DockStyle.Top,
                    Height = Look.Px(26),
                    Padding = new Padding(0, Look.Px(2), 0, Look.Px(4)),
                    Tag = "muted",
                    ForeColor = Look.Muted,
                    BackColor = Look.Page,
                    Font = Look.Small,
                    Text = @"Changes made on the organization since you opened this web resource: - removed, + added. Pushing your version would overwrite them."
                };
                tabTheirs.Controls.Add(rtbTheirs);
                tabTheirs.Controls.Add(legendTheirs);
                tabs.TabPages.Add(tabYours);
                tabs.TabPages.Add(tabTheirs);

                Controls.Add(tabs);
                Controls.Add(bottom);
                CancelButton = btnClose;

                var theirSummary = @"Someone else changed it on the organization: " + Fill(rtbTheirs, openedBase64, serverBase64);
                var yourSummary = Fill(rtb, type);
                tabs.SelectedIndexChanged += (s, e) => lblSummary.Text = tabs.SelectedTab == tabTheirs ? theirSummary : yourSummary;
                tabs.SelectedTab = tabTheirs;
                lblSummary.Text = theirSummary;
                Native.WatchTheme(this, () =>
                {
                    rtbTheirs.Clear();
                    rtb.Clear();
                    theirSummary = @"Someone else changed it on the organization: " + Fill(rtbTheirs, openedBase64, serverBase64);
                    yourSummary = Fill(rtb, type);
                    lblSummary.Text = tabs.SelectedTab == tabTheirs ? theirSummary : yourSummary;
                });
                return;
            }

            Controls.Add(rtb);
            Controls.Add(legend);
            Controls.Add(bottom);
            CancelButton = btnClose;

            lblSummary.Text = Fill(rtb, type);
            Native.WatchTheme(this, () =>
            {
                rtb.Clear();
                lblSummary.Text = Fill(rtb, type);
            });
        }

        /// <summary>
        /// Images and Silverlight: compared by size only, not line by line
        /// </summary>
        public static bool IsBinaryType(int type)
        {
            switch ((WebresourceType)type)
            {
                case WebresourceType.Png:
                case WebresourceType.Jpg:
                case WebresourceType.Gif:
                case WebresourceType.Silverlight:
                case WebresourceType.Ico:
                    return true;

                default:
                    return false;
            }
        }

        /// <summary>
        /// Decodes web resource content (base64 of UTF-8) and removes a byte order mark
        /// </summary>
        public static string ToText(string base64)
        {
            if (string.IsNullOrEmpty(base64)) return string.Empty;

            var text = Encoding.UTF8.GetString(Convert.FromBase64String(base64));
            return text.TrimStart('﻿');
        }

        /// <summary>
        /// Adds one colored line to the diff view
        /// </summary>
        private static void Append(RichTextBox rtb, string text, Color color, Color backColor)
        {
            rtb.SelectionStart = rtb.TextLength;
            rtb.SelectionLength = 0;
            rtb.SelectionColor = color;
            rtb.SelectionBackColor = backColor;
            rtb.AppendText(text + Environment.NewLine);
        }

        /// <summary>
        /// Shows organization vs local content and returns a one-line summary
        /// </summary>
        private string Fill(RichTextBox rtb, int type)
        {
            if (serverBase64 == localBase64)
            {
                rtb.Text = @"No differences: your version is the same as the one on the organization.";
                return "No differences.";
            }

            if (IsBinaryType(type))
            {
                var serverSize = serverBase64 == null ? 0 : Convert.FromBase64String(serverBase64).Length;
                var localSize = string.IsNullOrEmpty(localBase64) ? 0 : Convert.FromBase64String(localBase64).Length;
                rtb.Text = $@"This is a binary file, so it can't be compared line by line.{Environment.NewLine}{Environment.NewLine}Organization: {serverSize:N0} bytes{Environment.NewLine}Your version: {localSize:N0} bytes";
                return "Binary file differs.";
            }

            return Fill(rtb, serverBase64, localBase64);
        }

        /// <summary>
        /// Shows the line diff of two base64 contents and returns a one-line summary
        /// </summary>
        private static string Fill(RichTextBox rtb, string oldBase64, string newBase64)
        {
            var diff = LineDiff.Compute(ToText(oldBase64), ToText(newBase64));
            if (diff == null)
            {
                rtb.Text = @"The files are too large and too different to compare here. Use 'Open in compare tool' instead.";
                return "Too large to compare.";
            }

            int added = 0, removed = 0;
            rtb.SuspendLayout();
            foreach (var line in LineDiff.WithContext(diff))
            {
                switch (line.Kind)
                {
                    case DiffKind.Added:
                        added++;
                        Append(rtb, $"{line.NewNumber,5} + {line.Text}", Look.AddedInk, Look.AddedBack);
                        break;

                    case DiffKind.Removed:
                        removed++;
                        Append(rtb, $"{line.OldNumber,5} - {line.Text}", Look.RemovedInk, Look.RemovedBack);
                        break;

                    case DiffKind.Skipped:
                        Append(rtb, $"        {line.Text}", Look.Muted, Look.Surface);
                        break;

                    default:
                        Append(rtb, $"{line.NewNumber,5}   {line.Text}", Look.Ink, Look.Surface);
                        break;
                }
            }
            rtb.ResumeLayout();
            rtb.SelectionStart = 0;
            rtb.ScrollToCaret();

            if (added == 0 && removed == 0)
            {
                return "Only whitespace at the end of the file or line endings differ.";
            }

            return $"{removed} line(s) removed, {added} line(s) added.";
        }

        /// <summary>
        /// Writes both versions to a temporary folder and opens them with the compare tool of the settings
        /// </summary>
        private void OpenInCompareTool()
        {
            try
            {
                var folder = Path.Combine(Path.GetTempPath(), "WebResourcesManagerCompare", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                var fileName = Path.GetFileName(name.Replace('/', '\\'));
                var serverFile = Path.Combine(folder, "organization_" + fileName);
                var localFile = Path.Combine(folder, "local_" + fileName);
                File.WriteAllBytes(serverFile, string.IsNullOrEmpty(serverBase64) ? new byte[0] : Convert.FromBase64String(serverBase64));
                File.WriteAllBytes(localFile, string.IsNullOrEmpty(localBase64) ? new byte[0] : Convert.FromBase64String(localBase64));

                Process.Start(new ProcessStartInfo(settings.CompareToolPath)
                {
                    Arguments = $"{settings.CompareToolArgs} \"{serverFile}\" \"{localFile}\""
                });
            }
            catch (Exception error)
            {
                MessageBox.Show(this, $@"The compare tool could not be started: {error.Message}", @"Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
