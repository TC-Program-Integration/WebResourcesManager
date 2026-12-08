using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Windows.Forms;
using Microsoft.Xrm.Sdk; using MscrmTools.WebresourcesManager; using MscrmTools.WebresourcesManager.AppCode;
class T {
  static int fails; static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }
  static string B64(string s) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s));
  [STAThread] static void Main() {
    Settings.KeepInMemory = true;
    var root = Path.Combine(Path.GetTempPath(), "wrmsec" + Guid.NewGuid().ToString("N")); var repo = Path.Combine(root, "repo"); Directory.CreateDirectory(repo);
    var secret = Path.Combine(root, "secret.txt"); File.WriteAllText(secret, "TOP SECRET");
    Check(PathSafety.CombineInside(repo, "new_/../../secret.txt") == null, "name with .. rejected");
    Check(PathSafety.CombineInside(repo, "new_/scripts/a.js") == Path.Combine(repo, "new_", "scripts", "a.js"), "normal name kept inside");
    Check(PathSafety.CombineInside(repo, secret) == null, "absolute path rejected");
    Check(PathSafety.CombineInside(repo, "..") == null && PathSafety.CombineInside(repo + "x", "a") != null && !PathSafety.IsInside(repo + "x/a", repo), "sibling folder with the same prefix is outside");

    var links = Path.Combine(repo, "webresources.links.xml");
    File.WriteAllText(links, "<WebResourcesManagerLinks><Links><Link Name=\"new_/a.js\" Path=\"../secret.txt\" /><Link Name=\"new_/b.js\" Path=\"" + secret + "\" /></Links></WebResourcesManagerLinks>");
    var st = new Settings { SharedLinksFile = links };
    Check(st.GetFileBinding("new_/a.js") == null && st.GetFileBinding("new_/b.js") == null, "links file can't point outside the repo");

    File.WriteAllText(links, "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY s SYSTEM \"file://" + secret + "\">]><WebResourcesManagerLinks><BuildCommand>&s;</BuildCommand></WebResourcesManagerLinks>");
    try { var l = SharedLinksFile.Load(links); Check(false, "DTD in links file rejected (got " + l.BuildCommand + ")"); } catch (InvalidOperationException e) { Check(e.InnerException is System.Xml.XmlException, "DTD in links file rejected"); }

    var f = new Form(); var c = new MyPluginControl { Dock = DockStyle.Fill }; f.Controls.Add(c); f.Show();
    var settings = (Settings)typeof(MyPluginControl).GetField("settings", BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);
    settings.LastFolderUsed = Path.Combine(repo, "out"); Directory.CreateDirectory(settings.LastFolderUsed);
    var e1 = new Entity("webresource", Guid.NewGuid()); e1["name"] = "new_/../../secret.txt"; e1["webresourcetype"] = new OptionSetValue(4); e1["content"] = B64("x");
    var w = new Webresource(e1, c, settings);
    Check(string.IsNullOrEmpty(w.FilePath), "web resource named with .. not linked to a file outside the folder");
    var like = (string)typeof(MyPluginControl).GetMethod("EscapeLike", BindingFlags.NonPublic|BindingFlags.Static).Invoke(null, new object[] { "new_/a%[b].js" });
    Check(like == "new[_]/a[%][[]b].js", "Like wildcards escaped: " + like);
    settings.SharedLinksFile = links; File.WriteAllText(links, "<WebResourcesManagerLinks><BuildCommand>npm run build</BuildCommand></WebResourcesManagerLinks>");
    settings.AllowedBuildCommands.Add(Path.GetFullPath(links) + "|npm run build");
    var ok = (bool)typeof(MyPluginControl).GetMethod("ConfirmBuildCommandFromLinksFile", BindingFlags.NonPublic|BindingFlags.Instance).Invoke(c, new object[] { "npm run build" });
    Check(ok, "allowed build command runs without asking again");

    // Why SVG previews refuse DOCTYPEs: the bundled Svg library resolves external entities
    var svg = "<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY s SYSTEM \"file://" + secret + "\">]><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><text>&s;</text></svg>";
    try { var doc = Svg.SvgDocument.FromSvg<Svg.SvgDocument>(svg); var text = doc.Descendants().OfType<Svg.SvgTextBase>().FirstOrDefault()?.Text; Console.WriteLine("INFO Svg 3.1.1 entity resolved to: " + (text ?? "(nothing)")); }
    catch (Exception ex) { Console.WriteLine("INFO Svg 3.1.1 refused: " + ex.GetType().Name + " " + ex.Message); }

    Directory.Delete(root, true);
    Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED"); f.Close();
  }
}
