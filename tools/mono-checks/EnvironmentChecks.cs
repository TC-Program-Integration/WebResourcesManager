using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Reflection; using System.Text; using System.Windows.Forms; using System.Drawing;
using Microsoft.Xrm.Sdk; using McTools.Xrm.Connection; using MscrmTools.WebresourcesManager; using MscrmTools.WebresourcesManager.AppCode; using MscrmTools.WebresourcesManager.Forms;
class T {
  static int fails; static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }
  static void Pump(int n = 10) { for (int i = 0; i < n; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); } }
  static int skipped;
  // The screenshot needs ImageMagick's import (Linux). Without it the step is skipped, never reported as passed.
  static bool HasImport() {
    try { using (var p = Process.Start(new ProcessStartInfo("import", "-version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })) { if (p == null) return false; p.WaitForExit(); return true; } }
    catch (System.ComponentModel.Win32Exception) { return false; }
  }
  static void Snap(string file) {
    if (file == null || !HasImport()) { skipped++; Console.WriteLine("SKIP (needs ImageMagick import): screenshot not taken" + (file == null ? " (no path given)" : "")); return; }
    Process.Start("import", "-window root " + file).WaitForExit();
  }
  [STAThread] static void Main(string[] a) {
    Settings.KeepInMemory = true;
    var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(0,0), Size = new Size(1280, 800), BackColor = Color.White };
    var c = new MyPluginControl { Dock = DockStyle.Top, Height = 40 }; f.Controls.Add(c); f.Show(); Pump();
    var settings = (Settings)c.GetType().GetField("settings", BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);
    var dev = new ConnectionDetail { ConnectionName = "Contoso TEST", WebApplicationUrl = "https://contoso-test.crm3.dynamics.com/" };
    var prod = new ConnectionDetail { ConnectionName = "Contoso PROD", WebApplicationUrl = "https://contoso.crm3.dynamics.com" };
    settings.SetEnvironmentType("https://CONTOSO-TEST.crm3.dynamics.com", "Contoso TEST", true);
    settings.SetEnvironmentType("https://contoso.crm3.dynamics.com/", "Contoso PROD", false);
    Check(settings.GetEnvironmentType(dev.WebApplicationUrl)?.IsDevOrTest == true, "dev recorded, URL case and slash ignored");
    var confirm = c.GetType().GetMethod("ConfirmPushTarget", BindingFlags.NonPublic|BindingFlags.Instance);
    var describe = c.GetType().GetMethod("DescribePushTarget", BindingFlags.NonPublic|BindingFlags.Instance);
    Check((bool)confirm.Invoke(c, new object[] { dev }), "known dev environment allowed without asking");
    Check(((string)describe.Invoke(c, new object[] { prod })).EndsWith("(production, not allowed)"), "production labelled in the list");
    // Serialization round trip (XrmToolBox stores settings as XML)
    var xs = new System.Xml.Serialization.XmlSerializer(typeof(Settings)); var sw = new System.IO.StringWriter(); xs.Serialize(sw, settings);
    var back = (Settings)xs.Deserialize(new System.IO.StringReader(sw.ToString()));
    Check(back.EnvironmentTypes.Count == 2 && back.GetEnvironmentType(prod.WebApplicationUrl).IsDevOrTest == false, "environment types saved and read back");
    // Dialog: selecting production reverts to this environment
    var e = new Entity("webresource", Guid.NewGuid()); e["name"] = "new_/a.js"; e["webresourcetype"] = new OptionSetValue(3); e["content"] = "eA==";
    var w = new Webresource(e, c, settings);
    var asked = new List<string>();
    var pd = new PushChangesDialog(new List<Webresource> { w }, x => {}, null, null, "Contoso DEV", new[] { dev, prod }, () => {},
      t => { asked.Add(t.ConnectionName); return t == dev; }, t => (string)describe.Invoke(c, new object[] { t }));
    pd.StartPosition = FormStartPosition.Manual; pd.Location = new Point(100, 80); pd.Show(); Pump();
    var cbb = pd.Controls.OfType<TableLayoutPanel>().First().Controls.OfType<ComboBox>().First();
    cbb.SelectedIndex = 2; Pump(); Check(pd.TargetEnvironment == null && cbb.SelectedIndex == 0, "production refused, back to this environment");
    cbb.SelectedIndex = 1; Pump(); Check(pd.TargetEnvironment == dev, "test environment selectable");
    cbb.DroppedDown = true; Pump(); Snap(a.Length > 0 ? a[0] : null); cbb.DroppedDown = false;
    Check(asked.SequenceEqual(new[] { "Contoso PROD", "Contoso TEST" }), "each selection checked: " + string.Join(",", asked));
    pd.Close(); f.Close();
    Console.WriteLine(fails == 0 ? "ALL PASSED" + (skipped > 0 ? " (" + skipped + " SKIPPED)" : "") : fails + " FAILED");
  }
}
