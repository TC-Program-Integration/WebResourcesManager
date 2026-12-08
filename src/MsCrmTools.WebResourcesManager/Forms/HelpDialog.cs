using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.UI.Guided;
using System;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using WeifenLuo.WinFormsUI.Docking;

namespace MscrmTools.WebresourcesManager.Forms
{
    /// <summary>Help tab: the topics on the left, the selected one on the right, with a search box</summary>
    public class HelpDialog : DockContent
    {
        private readonly ListBox lbTopics;
        private readonly RichTextBox rtb;
        private readonly TextBox txtSearch;

        public HelpDialog()
        {
            Text = @"Help";
            TabText = @"Help";
            ShowIcon = false;
            DockAreas = DockAreas.Document | DockAreas.Float | DockAreas.DockLeft | DockAreas.DockRight;
            HideOnClose = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;

            txtSearch = new TextBox { Dock = DockStyle.Top, Font = Look.Body };
            Native.StyleInput(txtSearch);
            SetCueBanner(txtSearch, "Search the help");
            txtSearch.TextChanged += (s, e) => FilterTopics();

            lbTopics = new ListBox
            {
                Dock = DockStyle.Fill,
                IntegralHeight = false,
                BorderStyle = BorderStyle.None,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                Font = Look.Body
            };
            lbTopics.SelectedIndexChanged += (s, e) => ShowTopic(lbTopics.SelectedItem as HelpTopic);

            var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Look.Px(10)), BackColor = Look.Page };
            left.Controls.Add(lbTopics);
            left.Controls.Add(new Panel { Dock = DockStyle.Top, Height = Look.Px(8), BackColor = Look.Page });
            left.Controls.Add(txtSearch);

            rtb = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                DetectUrls = false,
                Font = Look.Body
            };
            var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Look.Px(20), Look.Px(14), Look.Px(14), Look.Px(14)), BackColor = Look.Surface };
            right.Controls.Add(rtb);

            var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, BackColor = Look.Line };
            split.Panel1.Controls.Add(left);
            split.Panel2.Controls.Add(right);
            Controls.Add(split);

            var splitSized = false;
            void FitSplit()
            {
                var min = split.Panel1MinSize + split.Panel2MinSize + split.SplitterWidth;
                if (splitSized || !split.Visible || split.Width <= min) return;
                splitSized = true;
                var target = Look.Px(240);
                var max = split.Width - split.Panel2MinSize - split.SplitterWidth;
                if (target >= split.Panel1MinSize && target <= max)
                {
                    split.SplitterDistance = target;
                }
            }
            split.SizeChanged += (s, e) => FitSplit();
            Load += (s, e) => FitSplit();

            // Formatting set before the text box has a window is lost: draw the topic again then
            rtb.HandleCreated += (s, e) => ShowTopic(lbTopics.SelectedItem as HelpTopic);

            FilterTopics();
            Native.WatchTheme(this, () => ShowTopic(lbTopics.SelectedItem as HelpTopic));
        }

        /// <summary>Shows the topic with this title, or the first one</summary>
        public void SelectTopic(string title)
        {
            txtSearch.Text = string.Empty;
            var topic = HelpContent.Topics.FirstOrDefault(t => t.Title == title) ?? HelpContent.Topics.First();
            lbTopics.SelectedItem = topic;
            ShowTopic(topic);
        }

        /// <summary>
        /// Shows a gray placeholder in an empty text box (Windows only)
        /// </summary>
        private static void SetCueBanner(TextBox textBox, string text)
        {
            // Placeholder text: EM_SETCUEBANNER, ignored where unsupported
            textBox.HandleCreated += (s, e) =>
            {
                try
                {
                    SendMessage(textBox.Handle, 0x1501, (IntPtr)1, text);
                }
                catch (Exception)
                {
                    // No placeholder outside Windows
                }
            };
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        /// <summary>
        /// Lists the topics containing every word typed, those matching in the title first
        /// </summary>
        private void FilterTopics()
        {
            var words = txtSearch.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var selected = lbTopics.SelectedItem as HelpTopic;

            lbTopics.BeginUpdate();
            lbTopics.Items.Clear();
            bool InTitle(HelpTopic t, string w) => t.Title.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (var topic in HelpContent.Topics
                         .Where(t => words.All(w => InTitle(t, w) || t.Body.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))
                         .OrderByDescending(t => words.Count(w => InTitle(t, w))))
            {
                lbTopics.Items.Add(topic);
            }
            lbTopics.EndUpdate();

            if (lbTopics.Items.Count == 0)
            {
                ShowTopic(null);
                return;
            }

            lbTopics.SelectedItem = selected != null && lbTopics.Items.Contains(selected) ? selected : lbTopics.Items[0];
        }

        /// <summary>
        /// Renders a topic: headings, bullets, numbered steps, tips and **bold** words
        /// </summary>
        private void ShowTopic(HelpTopic topic)
        {
            rtb.Clear();
            var baseFont = rtb.Font;
            var bold = new Font(baseFont, FontStyle.Bold);

            if (topic == null)
            {
                Append(@"No topic matches your search.", baseFont, Look.Muted);
                return;
            }

            Append(topic.Title, new Font(baseFont.FontFamily, baseFont.Size * 1.6f, FontStyle.Bold), Look.Ink);
            Append(Environment.NewLine, baseFont, Look.Ink);

            foreach (var raw in topic.Body.Trim().Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.TrimEnd();
                if (line.StartsWith("## "))
                {
                    Append(Environment.NewLine + line.Substring(3) + Environment.NewLine, new Font(baseFont.FontFamily, baseFont.Size * 1.2f, FontStyle.Bold), Look.Accent);
                }
                else if (line.StartsWith("> "))
                {
                    AppendInline("    " + line.Substring(2), new Font(baseFont, FontStyle.Italic), Look.Muted);
                }
                else if (line.StartsWith("- "))
                {
                    AppendInline("   •  " + line.Substring(2), baseFont, Look.Ink, bold);
                }
                else if (Regex.IsMatch(line, @"^\d+\. "))
                {
                    AppendInline("   " + line, baseFont, Look.Ink, bold);
                }
                else if (line.Length == 0)
                {
                    Append(Environment.NewLine, baseFont, Look.Ink);
                }
                else
                {
                    AppendInline(line, baseFont, Look.Ink, bold);
                }
            }

            rtb.SelectionStart = 0;
            rtb.ScrollToCaret();
        }

        /// <summary>Appends a line where **text** is bold</summary>
        private void AppendInline(string line, Font font, Color color, Font boldFont = null)
        {
            var parts = line.Split(new[] { "**" }, StringSplitOptions.None);
            for (var i = 0; i < parts.Length; i++)
            {
                Append(parts[i], i % 2 == 1 && boldFont != null ? boldFont : font, color);
            }
            Append(Environment.NewLine, font, color);
        }

        /// <summary>
        /// Adds text at the end with the given font and color
        /// </summary>
        private void Append(string text, Font font, Color color)
        {
            rtb.SelectionStart = rtb.TextLength;
            rtb.SelectionLength = 0;
            rtb.SelectionFont = font;
            rtb.SelectionColor = color;
            rtb.AppendText(text);
        }
    }
}
