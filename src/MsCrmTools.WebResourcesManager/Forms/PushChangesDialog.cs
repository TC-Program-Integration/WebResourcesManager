using McTools.Xrm.Connection;
using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.UI.Guided;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MscrmTools.WebresourcesManager.Forms
{
    /// <summary>
    /// Lists the web resources whose content differs from what was last loaded or pushed,
    /// so the user can review (and compare) them before they are updated and published
    /// </summary>
    public class PushChangesDialog : Form
    {
        private const string AddEnvironmentItem = "Add an environment...";

        private readonly Action addEnvironment;
        private readonly Func<ConnectionDetail, bool> canPushTo;
        private readonly Func<ConnectionDetail, string> describeEnvironment;
        private readonly CheckBox chkAddToSolution;
        private readonly CheckBox chkPublish;
        private readonly ComboBox cbbTarget;
        private readonly Action<Webresource> compare;
        private readonly HashSet<Webresource> conflicts;
        private readonly string currentEnvironmentName;
        private readonly ListView lv;
        private int lastTargetIndex;

        /// <param name="conflicts">Web resources changed on the organization by someone else since they were opened</param>
        /// <param name="addEnvironment">Asks XrmToolBox for a connection to another environment</param>
        /// <param name="canPushTo">Says whether another environment may be pushed to (asking the user when needed)</param>
        /// <param name="describeEnvironment">Text shown for another environment in the list</param>
        public PushChangesDialog(List<Webresource> resources, Action<Webresource> compare, string notes,
            IEnumerable<Webresource> conflicts = null, string currentEnvironmentName = null,
            IEnumerable<ConnectionDetail> otherEnvironments = null, Action addEnvironment = null,
            Func<ConnectionDetail, bool> canPushTo = null, Func<ConnectionDetail, string> describeEnvironment = null)
        {
            this.canPushTo = canPushTo;
            this.describeEnvironment = describeEnvironment;
            this.compare = compare;
            this.conflicts = new HashSet<Webresource>(conflicts ?? Enumerable.Empty<Webresource>());
            this.currentEnvironmentName = currentEnvironmentName;
            this.addEnvironment = addEnvironment;

            Text = @"Push changes";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Look.Px(1080), Look.Px(560));
            MinimumSize = new Size(Look.Px(720), Look.Px(360));
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;
            Padding = new Padding(Look.Px(20));

            var header = $@"{resources.Count} web resource(s) changed and not pushed to the organization yet. Untick the ones to leave out; double-click one to compare it with the organization.";
            if (this.conflicts.Count > 0)
            {
                header += Environment.NewLine + $@"{this.conflicts.Count} of them changed on the organization since you opened them, by someone else. They are unticked: compare them before overwriting those changes.";
            }
            if (!string.IsNullOrEmpty(notes))
            {
                header += Environment.NewLine + notes;
            }

            var lblHeader = new Label
            {
                Dock = DockStyle.Top,
                AutoSize = false,
                Height = Look.Px(28 + 20 * (header.Split('\n').Length - 1)),
                Padding = new Padding(0, 0, 0, Look.Px(6)),
                ForeColor = Look.Ink,
                BackColor = Look.Page,
                Font = Look.Body,
                Text = header
            };

            lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                Font = Look.Body,
                BorderStyle = BorderStyle.FixedSingle
            };
            lv.Columns.Add("Web resource", Look.Px(320));
            lv.Columns.Add("On the organization", Look.Px(190));
            lv.Columns.Add("Local file", Look.Px(400));
            foreach (var resource in resources.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
            {
                var isConflict = this.conflicts.Contains(resource);
                var item = new ListViewItem(resource.Name) { Checked = !isConflict, Tag = resource };
                item.SubItems.Add(resource.Id == Guid.Empty ? "New" : isConflict ? "Changed by someone else" : "Changed");
                item.SubItems.Add(resource.FilePath ?? string.Empty);
                if (isConflict)
                {
                    item.ForeColor = Look.Danger;
                }
                lv.Items.Add(item);
            }
            lv.DoubleClick += (s, e) => CompareSelected();
            lv.ItemChecked += (s, e) => UpdatePushButton();

            var btnCompare = Ui.Secondary("Compare...", CompareSelected);
            var btnIgnore = Ui.Secondary("Mark as unchanged", MarkCheckedAsUnchanged);
            btnIgnore.Margin = new Padding(Look.Px(8), 0, 0, 0);
            chkPublish = new CheckBox { Text = @"Publish", Checked = true, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Look.Ink, BackColor = Look.Page, Font = Look.Body };
            chkAddToSolution = new CheckBox { Text = @"Add to a solution...", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Look.Ink, BackColor = Look.Page, Font = Look.Body, Margin = new Padding(Look.Px(8), 0, 0, 0) };
            chkAddToSolution.CheckedChanged += (s, e) =>
            {
                // Adding to a solution publishes too, like the other push actions
                if (chkAddToSolution.Checked) chkPublish.Checked = true;
                chkPublish.Enabled = !chkAddToSolution.Checked;
            };

            cbbTarget = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Look.Px(220), DropDownWidth = Look.Px(340), Anchor = AnchorStyles.Left, Font = Look.Body };
            Native.StyleInput(cbbTarget);
            SetEnvironments(otherEnvironments);
            cbbTarget.SelectedIndexChanged += CbbTarget_SelectedIndexChanged;
            var lblTarget = new Label { Text = @"Push to", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Look.Ink, BackColor = Look.Page, Font = Look.Body, Margin = new Padding(Look.Px(12), 0, Look.Px(4), 0) };

            btnPush = Ui.Primary("Push", ConfirmAndClose);
            btnPush.Margin = new Padding(Look.Px(10), 0, 0, 0);
            var btnCancel = Ui.Secondary("Cancel", () => { DialogResult = DialogResult.Cancel; Close(); });
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Margin = new Padding(Look.Px(8), 0, 0, 0);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 9, Padding = new Padding(0, Look.Px(12), 0, 0), BackColor = Look.Page };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (var i = 0; i < 6; i++) bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Controls.Add(btnCompare, 0, 0);
            bottom.Controls.Add(btnIgnore, 1, 0);
            bottom.Controls.Add(new Label { BackColor = Look.Page }, 2, 0);
            bottom.Controls.Add(lblTarget, 3, 0);
            bottom.Controls.Add(cbbTarget, 4, 0);
            bottom.Controls.Add(chkPublish, 5, 0);
            bottom.Controls.Add(chkAddToSolution, 6, 0);
            bottom.Controls.Add(btnPush, 7, 0);
            bottom.Controls.Add(btnCancel, 8, 0);

            Controls.Add(lv);
            Controls.Add(lblHeader);
            Controls.Add(bottom);

            AcceptButton = btnPush;
            CancelButton = btnCancel;

            if (lv.Items.Count > 0) lv.Items[0].Selected = true;
            UpdatePushButton();
            Native.WatchTheme(this, () =>
            {
                foreach (ListViewItem item in lv.Items)
                {
                    if (item.Tag is Webresource resource)
                    {
                        item.ForeColor = conflicts.Contains(resource) ? Look.Danger : Look.Ink;
                    }
                }
            });
        }

        private readonly FlatButton btnPush;

        /// <summary>
        /// True when the user also wants the web resources added to a solution (picked after the dialog)
        /// </summary>
        public bool AddToSolution => chkAddToSolution.Checked;

        /// <summary>True when the user agreed to overwrite changes made by someone else</summary>
        public bool Overwrite { get; private set; }

        /// <summary>
        /// True when the pushed web resources must be published
        /// </summary>
        public bool Publish => chkPublish.Checked;

        /// <summary>
        /// The ticked web resources
        /// </summary>
        public List<Webresource> SelectedResources => lv.CheckedItems.Cast<ListViewItem>().Select(i => (Webresource)i.Tag).ToList();

        /// <summary>The environment to push to, or null for the one the web resources were opened from</summary>
        public ConnectionDetail TargetEnvironment => (cbbTarget.SelectedItem as EnvironmentItem)?.Detail;

        /// <summary>Lists the other environments XrmToolBox is connected to, and selects the newest one</summary>
        public void SetEnvironments(IEnumerable<ConnectionDetail> otherEnvironments, ConnectionDetail select = null)
        {
            cbbTarget.BeginUpdate();
            cbbTarget.Items.Clear();
            cbbTarget.Items.Add(new EnvironmentItem(null, $"This environment{(string.IsNullOrEmpty(currentEnvironmentName) ? "" : $" ({currentEnvironmentName})")}"));
            foreach (var detail in otherEnvironments ?? Enumerable.Empty<ConnectionDetail>())
            {
                cbbTarget.Items.Add(new EnvironmentItem(detail, describeEnvironment?.Invoke(detail) ?? detail.ConnectionName ?? detail.OrganizationFriendlyName));
            }
            if (addEnvironment != null)
            {
                cbbTarget.Items.Add(AddEnvironmentItem);
            }

            var index = select == null || canPushTo?.Invoke(select) == false
                ? 0
                : cbbTarget.Items.Cast<object>().ToList().FindIndex(i => (i as EnvironmentItem)?.Detail == select);
            cbbTarget.SelectedIndex = lastTargetIndex = Math.Max(0, index);
            cbbTarget.EndUpdate();
        }

        /// <summary>
        /// Handles "Add an environment..." and refuses environments that may not be pushed to
        /// </summary>
        private void CbbTarget_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (cbbTarget.SelectedItem as string == AddEnvironmentItem)
            {
                // Back to the previous choice: the list is refreshed once XrmToolBox is connected
                cbbTarget.SelectedIndex = lastTargetIndex;
                addEnvironment?.Invoke();
                return;
            }

            // Only development and test environments receive pushes directly
            var target = TargetEnvironment;
            if (target != null && canPushTo?.Invoke(target) == false)
            {
                cbbTarget.SelectedIndex = lastTargetIndex;
                return;
            }

            lastTargetIndex = cbbTarget.SelectedIndex;
            UpdatePushButton();
        }

        private void CompareSelected()
        {
            if (lv.SelectedItems.Count == 1)
            {
                compare((Webresource)lv.SelectedItems[0].Tag);
            }
        }

        /// <summary>
        /// Asks before overwriting changes made by someone else, then closes with OK
        /// </summary>
        private void ConfirmAndClose()
        {
            var overwritten = TargetEnvironment == null
                ? SelectedResources.Where(conflicts.Contains).ToList()
                : new List<Webresource>();

            if (overwritten.Count > 0)
            {
                var facts = overwritten.Take(8).Select(r => r.Name).ToList();
                if (overwritten.Count > 8) facts.Add($"+ {overwritten.Count - 8} more web resource(s)");
                facts.Add("Pushing will overwrite their changes on the organization.");
                if (!ConfirmDialog.Show(this,
                        "Overwrite changes made by someone else",
                        $"{overwritten.Count} web resource(s) were changed on the organization by someone else since you opened them:",
                        facts.ToArray(),
                        "Overwrite and push",
                        "Cancel"))
                {
                    return;
                }

                Overwrite = true;
            }

            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>Forgets the changes of the checked web resources without pushing them (their content is kept)</summary>
        private void MarkCheckedAsUnchanged()
        {
            var items = lv.CheckedItems.Cast<ListViewItem>().ToList();
            if (items.Count == 0) return;

            if (!ConfirmDialog.Show(this,
                    "Mark as unchanged",
                    $"Mark {items.Count} web resource(s) as unchanged?",
                    new[]
                    {
                        "They won't be pushed and won't be listed here until they change again.",
                        "Their content is not reverted."
                    },
                    "Mark as unchanged",
                    "Cancel"))
            {
                return;
            }

            foreach (var item in items)
            {
                ((Webresource)item.Tag).ResetState();
                lv.Items.Remove(item);
            }

            if (lv.Items.Count == 0)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        }

        /// <summary>
        /// Enables Push when something is ticked and names the target environment on it
        /// </summary>
        private void UpdatePushButton()
        {
            btnPush.Enabled = lv.CheckedItems.Count > 0;
            btnPush.Text = TargetEnvironment == null ? @"Push" : $@"Push to {TargetEnvironment.ConnectionName ?? TargetEnvironment.OrganizationFriendlyName}";
        }

        /// <summary>
        /// Item of the Push to list: an environment (null for the current one) and its label
        /// </summary>
        private class EnvironmentItem
        {
            public EnvironmentItem(ConnectionDetail detail, string text)
            {
                Detail = detail;
                Text = text;
            }

            public ConnectionDetail Detail { get; }

            private string Text { get; }

            public override string ToString() => Text;
        }
    }
}
