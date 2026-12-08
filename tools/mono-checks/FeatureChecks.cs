using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Windows.Forms;
using Microsoft.Xrm.Sdk; using Microsoft.Xrm.Sdk.Query; using Microsoft.Crm.Sdk.Messages;
using MscrmTools.WebresourcesManager; using MscrmTools.WebresourcesManager.AppCode;
class Fake : IOrganizationService {
  public Dictionary<Guid, Entity> Records = new Dictionary<Guid, Entity>(); public List<string> Log = new List<string>(); public QueryBase LastQuery;
  public Guid Create(Entity e) { var id = Guid.NewGuid(); e.Id = id; Records[id] = e; Log.Add("create " + e["name"]); return id; }
  public Entity Retrieve(string n, Guid id, ColumnSet c) { return Records[id]; }
  public void Update(Entity e) { foreach (var a in e.Attributes) Records[e.Id][a.Key] = a.Value; Log.Add("update " + Records[e.Id]["name"]); }
  public void Delete(string n, Guid id) {}
  public OrganizationResponse Execute(OrganizationRequest r) { Log.Add("execute " + r.RequestName + (r is AddSolutionComponentRequest a ? " " + a.SolutionUniqueName : "") + (r is PublishXmlRequest p ? " " + p.ParameterXml.Length : "")); return new OrganizationResponse(); }
  public void Associate(string a, Guid b, Relationship c, EntityReferenceCollection d) {}
  public void Disassociate(string a, Guid b, Relationship c, EntityReferenceCollection d) {}
  public EntityCollection RetrieveMultiple(QueryBase q) { LastQuery = q; var ec = new EntityCollection();
    if (q is QueryByAttribute qa) foreach (var r in Records.Values.Where(r => (string)r["name"] == (string)qa.Values[0])) ec.Entities.Add(r);
    if (q is QueryExpression qe && qe.EntityName == "systemform") { var f = new Entity("systemform", Guid.NewGuid()); f["objecttypecode"] = "account"; f["name"] = "Account main"; ec.Entities.Add(f); }
    return ec; }
}
class T {
  static int fails; static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }
  static Entity Rec(Guid id, string name, string content, string rv) { var e = new Entity("webresource", id); e["name"] = name; e["webresourcetype"] = new OptionSetValue(3); e["content"] = B64(content); e.RowVersion = rv; return e; }
  static string B64(string s) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s));
  // Same platform test as BuildRunner: cmd.exe on Windows, sh elsewhere
  static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;
  static string FailingCommand => IsWindows ? "echo broken & exit /b 3" : "echo broken; exit 3";
  static string SucceedingCommand => IsWindows ? "exit /b 0" : "true";
  [STAThread] static void Main() {
    Settings.KeepInMemory = true;
    var f = new Form(); var c = new MyPluginControl { Dock = DockStyle.Fill }; f.Controls.Add(c); f.Show();
    var settings = (Settings)typeof(MyPluginControl).GetField("settings", BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);

    // Shared links file
    var root = Path.Combine(Path.GetTempPath(), "wrmtest" + Guid.NewGuid().ToString("N")); var repo = Path.Combine(root, "repo");
    Directory.CreateDirectory(Path.Combine(repo, "src", "forms")); Directory.CreateDirectory(Path.Combine(root, "elsewhere"));
    var aJs = Path.Combine(repo, "src", "forms", "a.js"); File.WriteAllText(aJs, "a"); var bJs = Path.Combine(repo, "src", "b.js"); File.WriteAllText(bJs, "b");
    var outside = Path.Combine(root, "elsewhere", "c.js"); File.WriteAllText(outside, "c");
    settings.SetFileBinding("new_/a.js", aJs); settings.SetFileBinding("new_/c.js", outside); settings.SetFolderBinding("new_/forms", Path.Combine(repo, "src", "forms"));
    var links = Path.Combine(repo, "webresources.links.xml");
    settings.UseSharedLinksFile(links, new[] { "new_/a.js", "new_/c.js" });
    var xml = File.ReadAllText(links); Console.WriteLine(xml);
    Check(xml.Contains("Name=\"new_/a.js\" Path=\"src/forms/a.js\""), "repo file shared with a relative path");
    Check(!xml.Contains("c.js"), "file outside the repo not shared");
    Check(xml.Contains("Name=\"new_/forms\" Path=\"src/forms\""), "folder link shared");
    // A teammate: no own bindings, same repo
    var mate = new Settings { SharedLinksFile = links };
    Check(mate.GetFileBinding("new_/a.js") == Path.GetFullPath(aJs), "teammate gets the link from the file");
    Check(mate.GetFolderBinding("new_/forms") == Path.GetFullPath(Path.Combine(repo, "src", "forms")), "teammate gets the folder link");
    Check(mate.GetFileBinding("new_/c.js") == null, "no link for an unshared resource");
    mate.SetFileBinding("new_/b.js", bJs); mate.SaveSharedLinks();
    Check(File.ReadAllText(links).Contains("Path=\"src/b.js\""), "new link written back to the file");
    var before = File.GetLastWriteTimeUtc(links); System.Threading.Thread.Sleep(1100);
    mate.SetFileBinding("new_/b.js", bJs); mate.SaveSharedLinks();
    Check(File.GetLastWriteTimeUtc(links) == before, "unchanged link doesn't rewrite the file");
    // Pulled change: file edited on disk is read again
    File.WriteAllText(links, File.ReadAllText(links).Replace("src/b.js", "src/forms/a.js"));
    Check(settings.GetFileBinding("new_/b.js") == Path.GetFullPath(aJs), "links file read again after it changed on disk");
    // Own link wins when its file exists; missing own file falls back to the shared one
    settings.FileBindings.RemoveAll(b => b.WebresourceName == "new_/b.js"); var gone = Path.Combine(root, "gone.js");
    settings.FileBindings.Add(new FileBinding { WebresourceName = "new_/b.js", FilePath = gone });
    Check(settings.GetFileBinding("new_/b.js") == Path.GetFullPath(aJs), "missing own file falls back to the links file");
    Check(SharedLinksFile.ToRelativePath(links, Path.Combine(root, "elsewhere", "c.js")) == "../elsewhere/c.js", "relative path above the file");
    // Webresource opened from the org picks the shared link
    var ent = new Entity("webresource", Guid.NewGuid()); ent["name"] = "new_/a.js"; ent["webresourcetype"] = new OptionSetValue(3); ent["content"] = B64("x");
    var mateWr = new Webresource(ent, c, mate); Check(mateWr.FilePath == Path.GetFullPath(aJs), "web resource loaded with the shared link");

    // Build runner
    var ok = BuildRunner.Run("echo built && echo warn 1>&2", repo); Check(ok.Succeeded && ok.Output.Contains("built") && ok.Output.Contains("warn"), "build output captured (stdout and stderr)");
    var ko = BuildRunner.Run(FailingCommand, repo); Check(!ko.Succeeded && ko.ExitCode == 3 && ko.Output.Contains("broken"), "failing build detected");
    try { BuildRunner.Run(SucceedingCommand, Path.Combine(root, "nope")); Check(false, "missing folder"); } catch (DirectoryNotFoundException) { Check(true, "missing build folder reported"); }
    var gbc = typeof(MyPluginControl).GetMethod("GetBuildCommand", BindingFlags.NonPublic|BindingFlags.Instance);
    settings.SaveSharedLinks(); settings.SharedLinksFile = links; File.WriteAllText(links, File.ReadAllText(links).Replace("<Folders>", "<BuildCommand>npm run build</BuildCommand><Folders>"));
    var cmd = (Tuple<string,string>)gbc.Invoke(c, null); Check(cmd.Item1 == "npm run build" && cmd.Item2 == Path.GetFullPath(repo), "build command from the links file, run in the repo");

    // Someone else changed it
    var svc = new Fake(); var id1 = Guid.NewGuid(); var id2 = Guid.NewGuid(); var id3 = Guid.NewGuid();
    var w1 = new Webresource(Rec(id1, "new_/one.js", "v1", "10"), c, settings); var w2 = new Webresource(Rec(id2, "new_/two.js", "v1", "10"), c, settings); var w3 = new Webresource(Rec(id3, "new_/three.js", "v1", "10"), c, settings);
    svc.Records[id1] = Rec(id1, "new_/one.js", "teammate", "12");  // changed by someone else
    svc.Records[id2] = Rec(id2, "new_/two.js", "v1", "12");        // only published
    svc.Records[id3] = Rec(id3, "new_/three.js", "v1", "10");      // untouched
    var find = typeof(MyPluginControl).GetMethod("FindChangesBySomeoneElse", BindingFlags.NonPublic|BindingFlags.Static);
    var conflicts = (Dictionary<Webresource, string>)find.Invoke(null, new object[] { new List<Webresource> { w1, w2, w3 }, svc });
    Check(conflicts.Count == 1 && conflicts.ContainsKey(w1) && conflicts[w1] == B64("teammate"), "only the content change by someone else is a conflict");

    // Push to another environment
    var target = new Fake(); var existing = Guid.NewGuid(); target.Records[existing] = Rec(existing, "new_/one.js", "old", "1");
    var res = EnvironmentPusher.Push(new[] { w1, w2 }, target, true, "MySolution", false, null);
    Check(res.Updated.SequenceEqual(new[] { "new_/one.js" }) && res.Created.SequenceEqual(new[] { "new_/two.js" }) && res.Failed.Count == 0, "matched by name: updated one, created one");
    Check(target.Records[existing].GetAttributeValue<string>("content") == w1.Content, "content pushed to the existing record");
    Check(target.Log.Count(l => l.StartsWith("execute PublishXml")) == 1 && target.Log.Count(l => l == "execute AddSolutionComponent MySolution") == 2, "published and added to the solution");
    Console.WriteLine(string.Join(" | ", target.Log));

    // Forms using a script
    var forms = (List<ScriptForm>)typeof(MyPluginControl).GetMethod("FindFormsUsingScript", BindingFlags.NonPublic|BindingFlags.Static).Invoke(null, new object[] { svc, "new_/one.js" });
    var q = (QueryExpression)svc.LastQuery; var like = q.Criteria.Conditions[0];
    Check(forms.Count == 1 && forms[0].EntityName == "account" && forms[0].ScriptName == "new_/one.js" && (string)like.Values[0] == "%\"new[_]/one.js\"%", "forms query and result");

    Directory.Delete(root, true);
    Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
    f.Close();
  }
}
