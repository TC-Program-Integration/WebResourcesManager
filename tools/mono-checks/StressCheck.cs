using System; using System.Reflection; using System.Text; using System.Threading; using System.Windows.Forms; using System.Drawing;
using Microsoft.Xrm.Sdk; using MscrmTools.WebresourcesManager; using MscrmTools.WebresourcesManager.AppCode;
class T { [STAThread] static void Main() {
  Settings.KeepInMemory = true;
  var f = new Form(); var c = new MyPluginControl { Dock = DockStyle.Fill }; f.Controls.Add(c); f.Show();
  var settings = (Settings)typeof(MyPluginControl).GetField("settings", BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);
  var upd = typeof(MyPluginControl).GetMethod("UpdateToolbarState", BindingFlags.NonPublic|BindingFlags.Instance);
  var watch = typeof(MyPluginControl).GetMethod("UpdateWatchedFiles", BindingFlags.NonPublic|BindingFlags.Instance);
  Exception fail = null; int errors = 0;
  Application.ThreadException += (s, e) => { errors++; fail = e.Exception; };
  for (int round = 0; round < 5; round++) {
    var done = false;
    var t = new Thread(() => { c.WebresourcesCache.Clear(); for (int i = 0; i < 4000; i++) {
      var e = new Entity("webresource", Guid.NewGuid()); e["name"] = "new_/s/f" + i + ".js"; e["webresourcetype"] = new OptionSetValue(3); e["content"] = "eA==";
      var w = new Webresource(e, c, settings); if (i % 2 == 0) w.FilePath = "/tmp/f" + i + ".js"; c.WebresourcesCache.Add(w); } done = true; });
    t.Start();
    while (!done) { try { upd.Invoke(c, null); watch.Invoke(c, null); } catch (Exception ex) { errors++; fail = ex.InnerException ?? ex; } Application.DoEvents(); }
    t.Join();
  }
  Application.DoEvents(); upd.Invoke(c, null);
  var btn = (ToolStripItem)typeof(MyPluginControl).GetField("tsbPushChanges", BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);
  Console.WriteLine("errors=" + errors + (fail != null ? " " + fail : "") + " count=" + c.WebresourcesCache.Count + " enabled=" + btn.Enabled);
  f.Close(); } }
