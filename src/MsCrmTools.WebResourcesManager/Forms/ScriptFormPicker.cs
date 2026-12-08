using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.UI.Guided;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MscrmTools.WebresourcesManager.Forms
{
    /// <summary>Lets the user pick, among the forms that load a script, the one to open to test it</summary>
    public class ScriptFormPicker : Form
    {
        private readonly CheckBox chkOpenAfterPush;
        private readonly ListView lv;

        public ScriptFormPicker(string scriptName, IEnumerable<ScriptForm> forms, Guid selectedFormId, bool openAfterPush)
        {
            Text = @"Open a form using this script";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(Look.Px(640), Look.Px(400));
            MinimumSize = new Size(Look.Px(450), Look.Px(260));
            ShowIcon = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;
            Padding = new Padding(Look.Px(16));

            var lblHeader = new Label
            {
                Dock = DockStyle.Top,
                AutoSize = false,
                Height = Look.Px(48),
                Padding = new Padding(0, 0, 0, Look.Px(6)),
                ForeColor = Look.Ink,
                BackColor = Look.Page,
                Font = Look.Body,
                Text = $@"Forms that load {scriptName}. Pick the one to open: the tool remembers it for this script."
            };

            lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                BackColor = Look.Surface,
                ForeColor = Look.Ink,
                Font = Look.Body,
                BorderStyle = BorderStyle.FixedSingle
            };
            lv.Columns.Add("Table", Look.Px(200));
            lv.Columns.Add("Form", Look.Px(380));
            foreach (var form in forms.OrderBy(f => f.EntityName).ThenBy(f => f.FormName))
            {
                var item = new ListViewItem(form.EntityName) { Tag = form };
                item.SubItems.Add(form.FormName);
                lv.Items.Add(item);
                if (form.FormId == selectedFormId)
                {
                    item.Selected = true;
                }
            }
            if (lv.SelectedItems.Count == 0 && lv.Items.Count > 0)
            {
                lv.Items[0].Selected = true;
            }
            lv.DoubleClick += (s, e) => Accept();

            chkOpenAfterPush = new CheckBox
            {
                Text = @"Open the form of a script after pushing and publishing it",
                Checked = openAfterPush,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                ForeColor = Look.Ink,
                BackColor = Look.Page,
                Font = Look.Body
            };
            var btnOpen = Ui.Primary("Open", Accept);
            var btnCancel = Ui.Secondary("Cancel", () => { DialogResult = DialogResult.Cancel; Close(); });
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Margin = new Padding(Look.Px(8), 0, 0, 0);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 3, Padding = new Padding(0, Look.Px(10), 0, 0), BackColor = Look.Page };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Controls.Add(chkOpenAfterPush, 0, 0);
            bottom.Controls.Add(btnOpen, 1, 0);
            bottom.Controls.Add(btnCancel, 2, 0);

            Controls.Add(lv);
            Controls.Add(lblHeader);
            Controls.Add(bottom);

            AcceptButton = btnOpen;
            CancelButton = btnCancel;
            Native.WatchTheme(this);
        }

        /// <summary>
        /// Value of the "Open the form ... after pushing" box, saved in the settings
        /// </summary>
        public bool OpenAfterPush => chkOpenAfterPush.Checked;

        /// <summary>
        /// The form picked, or null
        /// </summary>
        public ScriptForm SelectedForm => lv.SelectedItems.Count == 1 ? (ScriptForm)lv.SelectedItems[0].Tag : null;

        private void Accept()
        {
            if (SelectedForm == null) return;

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
