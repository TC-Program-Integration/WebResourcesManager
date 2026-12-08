using System; using System.Collections.Generic; using System.Diagnostics; using System.Reflection; using System.Text; using System.Windows.Forms; using System.Drawing; using System.Linq;
using Microsoft.Xrm.Sdk; using McTools.Xrm.Connection; using MscrmTools.WebresourcesManager; using MscrmTools.WebresourcesManager.AppCode; using MscrmTools.WebresourcesManager.Forms;
class T {
  static string B64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }
  static void Pump(int n = 10) { for (int i = 0; i < n; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); } }
  static void Snap(string file) { Pump(); Process.Start("import", "-window root " + file).WaitForExit(); }
  static object F(object o, string n) { return o.GetType().GetField(n, BindingFlags.NonPublic|BindingFlags.Instance).GetValue(o); }
  static void Place(Form d) { d.StartPosition = FormStartPosition.Manual; d.Location = new Point(120, 80); }
  [STAThread] static void Main(string[] a) {
    string dir = a[0];
    var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(0,0), Size = new Size(1280, 800), Text = "Web Resources Manager", BackColor = Color.White };
    var c = new MyPluginControl { Dock = DockStyle.Top, Height = 40 };
    f.Controls.Add(c); f.Show(); Pump();
    var settings = (Settings)F(c, "settings");
    var list = new List<Webresource>();
    foreach (var n in new[] { "new_/scripts/account.form.js", "new_/scripts/contact.form.js", "new_/scripts/common/utils.js", "new_/css/theme.css" }) {
      var e = new Entity("webresource", Guid.NewGuid()); e["name"] = n; e["webresourcetype"] = new OptionSetValue(n.EndsWith(".js") ? 3 : 2); e["content"] = B64("// " + n);
      var w = new Webresource(e, c, settings); w.FilePath = @"C:\repos\contoso\src\" + n.Substring(5).Replace("/", @"\"); list.Add(w);
    }
    // Link files split button
    var links = (ToolStripSplitButton)F(c, "tsbManageFileLinks"); c.WebresourcesCache.Add(list[0]); links.Enabled = true; links.ShowDropDown(); Snap(dir + "/1-link-files-menu.png"); links.HideDropDown();
    // Push dialog with a conflict and another environment
    var envs = new List<ConnectionDetail> { new ConnectionDetail { ConnectionName = "Contoso UAT" }, new ConnectionDetail { ConnectionName = "Contoso PROD" } };
    var pd = new PushChangesDialog(list, w => {}, "Build ran: npm run build (succeeded).", new[] { list[1] }, "Contoso DEV", envs, () => {});
    Place(pd); pd.Show(); Snap(dir + "/2-push-conflict.png");
    var cbb = pd.Controls.OfType<TableLayoutPanel>().First().Controls.OfType<ComboBox>().First(); cbb.SelectedIndex = 1; Pump(); Snap(dir + "/3-push-other-env.png");
    cbb.DroppedDown = true; Snap(dir + "/4-push-env-list.png"); cbb.DroppedDown = false; pd.Close();
    // Three-version compare
    var opened = "function onLoad(ctx) {\n  var form = ctx.getFormContext();\n  form.getControl('name').setDisabled(true);\n}\n";
    var server = "function onLoad(ctx) {\n  var form = ctx.getFormContext();\n  form.getControl('name').setDisabled(true);\n  form.getControl('telephone1').setVisible(false); // teammate\n}\n";
    var mine = "function onLoad(ctx) {\n  const form = ctx.getFormContext();\n  form.getControl('name').setDisabled(true);\n  form.getAttribute('revenue').setRequiredLevel('required');\n}\n";
    var dv = new DiffViewerForm("new_/scripts/contact.form.js", 3, B64(server), B64(mine), settings, B64(opened));
    Place(dv); dv.Size = new Size(1000, 560); dv.Show(); Snap(dir + "/5-compare-someone-else.png");
    var tabs = dv.Controls.OfType<TabControl>().FirstOrDefault(); if (tabs != null) { tabs.SelectedIndex = 0; Snap(dir + "/6-compare-yours.png"); } dv.Close();
    // Build failure
    // The kit's TextOutputDialog is internal: created by reflection, as the plugin does at runtime
    var td = (System.Windows.Forms.Form)Activator.CreateInstance(typeof(MyPluginControl).Assembly.GetType("XrmTools.UI.TextOutputDialog"), new object[] { "Build failed", "npm run build failed (exit code 2) in C:\\repos\\contoso. Nothing was pushed.",
      "> contoso@1.0.0 build\n> tsc -p .\n\nsrc/scripts/account.form.ts(12,5): error TS2339: Property 'getFormContext' does not exist on type 'Context'.\n\nFound 1 error." });
    Place(td); td.Show(); Snap(dir + "/7-build-failed.png"); td.Close();
    // Form picker
    var forms = new[] { new ScriptForm { EntityName = "contact", FormName = "Contact", FormId = Guid.NewGuid() }, new ScriptForm { EntityName = "contact", FormName = "Contact Quick Create", FormId = Guid.NewGuid() } };
    var fp = new ScriptFormPicker("new_/scripts/contact.form.js", forms, Guid.Empty, true); Place(fp); fp.Show(); Snap(dir + "/8-form-picker.png"); fp.Close();
    // Context menu of a linked script
    var cms = (ContextMenuStrip)F(c, "cmsWebresourceTreeview");
    typeof(MyPluginControl).GetField("contextStripResource", BindingFlags.NonPublic|BindingFlags.Instance).SetValue(c, list[0]);
    typeof(MyPluginControl).GetMethod("DisplayContextMenuStripItems", BindingFlags.NonPublic|BindingFlags.Instance).Invoke(c, new object[] { true, list[0] });
    cms.Show(f, new Point(300, 60)); Snap(dir + "/9-context-script.png"); cms.Hide();
    f.Close();
  }
}
