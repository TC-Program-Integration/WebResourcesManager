using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.ServiceModel;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using McTools.Xrm.Connection;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using MscrmTools.WebresourcesManager;
using MscrmTools.WebresourcesManager.AppCode;
using Newtonsoft.Json.Linq;
using XrmToolBox.Extensibility.Interfaces;

namespace WebResourcesChecks
{
    internal static class Program
    {
        private static int _fails;

        [STAThread]
        private static int Main()
        {
            Settings.KeepInMemory = true;
            var root = Path.Combine(Path.GetTempPath(), "wrm-checks-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                CheckPluginControlLoadsWithoutPreserializedResources();
                CheckGetPlainTextStripsBomAndKeepsLeadingQuote();
                CheckSaveToDiskLazyLoadsBinaryPng();
                CheckRetrieveWebresourcesPagesAndBatches(root);
                CheckEnvironmentPusherCapturesPublishAndSolutionErrors();
                CheckCliWorkflowAsync(root).GetAwaiter().GetResult();
                CheckCliCreatesNewLinkedWebResourcesAsync(root).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _fails++;
                Console.Error.WriteLine("FAIL Unhandled exception: " + ex);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(root))
                    {
                        Directory.Delete(root, true);
                    }
                }
                catch
                {
                    // Ignore best-effort temp cleanup failure
                }
            }

            Console.WriteLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
            return _fails == 0 ? 0 : 1;
        }

        private static void Check(bool condition, string what)
        {
            Console.WriteLine((condition ? "PASS " : "FAIL ") + what);
            if (!condition)
            {
                _fails++;
            }
        }

        private static void CheckPluginControlLoadsWithoutPreserializedResources()
        {
            var asm = typeof(MyPluginControl).Assembly;
            var preserialized = new List<string>();
            foreach (var name in asm.GetManifestResourceNames().Where(n => n.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)))
            {
                using (var s = asm.GetManifestResourceStream(name))
                using (var ms = new MemoryStream())
                {
                    s?.CopyTo(ms);
                    var ascii = Encoding.ASCII.GetString(ms.ToArray());
                    if (ascii.IndexOf("System.Resources.Extensions", StringComparison.Ordinal) >= 0)
                    {
                        preserialized.Add(name);
                    }
                }
            }

            Check(preserialized.Count == 0,
                $"Plugin assembly embeds classic .resources with zero System.Resources.Extensions dependency (found={preserialized.Count})");

            using (var ctrl = new MyPlugin().GetControl() as MyPluginControl)
            {
                Check(ctrl != null, "MyPlugin.GetControl() instantiates MyPluginControl without missing resource exceptions");
            }
        }

        private static void CheckGetPlainTextStripsBomAndKeepsLeadingQuote()
        {
            var settings = new Settings();
            var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("\"hello\"")).ToArray();
            var entity = MakeWebResourceEntity(Guid.NewGuid(), "new_/bom.js", 3, Convert.ToBase64String(bytes), "1");
            var wr = new Webresource(entity, null, settings);

            Check(wr.GetPlainText() == "\"hello\"", "GetPlainText strips UTF-8 BOM while preserving leading double quote");
        }

        private static void CheckSaveToDiskLazyLoadsBinaryPng()
        {
            var settings = new Settings { LazyLoadingOfWebResources = true };
            var id = Guid.NewGuid();
            var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0xFF, 0xFE, 0x81 };
            var lazyEntity = new Entity("webresource", id)
            {
                ["webresourceid"] = id,
                ["name"] = "new_/logo.png",
                ["displayname"] = "Logo",
                ["webresourcetype"] = new OptionSetValue((int)WebresourceType.Png)
            };

            var service = new FakeOrganizationService();
            service.WebResources[id] = MakeWebResourceEntity(id, "new_/logo.png", (int)WebresourceType.Png, Convert.ToBase64String(pngBytes), "1");

            var wr = new Webresource(lazyEntity, null, settings);
            Check(!wr.HasLoadedContent, "Lazy Webresource starts without loaded content");

            var outDir = Path.Combine(Path.GetTempPath(), "wrm-png-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outDir);
            var outFile = Path.Combine(outDir, "logo.png");
            try
            {
                wr.SaveToDisk(outFile, service);
                var written = File.ReadAllBytes(outFile);
                Check(wr.HasLoadedContent && service.RetrieveCount == 1, "SaveToDisk lazy-loads binary resource when content was omitted");
                Check(written.SequenceEqual(pngBytes), "SaveToDisk writes exact binary PNG bytes without UTF-8 corruption");
            }
            finally
            {
                if (Directory.Exists(outDir))
                {
                    Directory.Delete(outDir, true);
                }
            }
        }

        private static void CheckRetrieveWebresourcesPagesAndBatches(string root)
        {
            var settings = new Settings();
            var solutionId = Guid.NewGuid();
            var service = new FakeOrganizationService();

            var ids = new List<Guid>(5005);
            for (var i = 0; i < 5005; i++)
            {
                var id = Guid.NewGuid();
                ids.Add(id);
                service.SolutionComponentIds.Add(id);
                service.WebResources[id] = MakeWebResourceEntity(id, $"new_/item_{i}.js", 3, Convert.ToBase64String(Encoding.UTF8.GetBytes($"var x = {i};")), "1");
            }

            var loaded = Webresource.RetrieveWebresources(null, service, settings, solutionId, new List<int> { 3 }).ToList();

            Check(loaded.Count == 5005, $"RetrieveWebresources loads all 5005 resources across pages (actual {loaded.Count})");
            Check(service.SolutionComponentQueries.Count == 2, $"Solution component queries paged cleanly across 5000 limit (queries={service.SolutionComponentQueries.Count})");
            Check(service.WebResourceBatches.Count == 11, $"WebResource IDs batched cleanly into 500-item IN queries (batches={service.WebResourceBatches.Count})");
            Check(service.WebResourceBatches.All(b => b <= 500), "Every WebResource batch contains <= 500 IDs");
        }

        private static void CheckEnvironmentPusherCapturesPublishAndSolutionErrors()
        {
            var settings = new Settings();
            var id = Guid.NewGuid();
            var service = new FakeOrganizationService();
            service.WebResources[id] = MakeWebResourceEntity(id, "new_/script.js", 3, Convert.ToBase64String(Encoding.UTF8.GetBytes("var a = 1;")), "1");
            var wr = new Webresource(service.WebResources[id], null, settings);
            wr.ReplaceContent(Convert.ToBase64String(Encoding.UTF8.GetBytes("var a = 2;")));

            service.ThrowOnAddSolutionComponent = true;
            service.ThrowOnPublishXml = true;

            var res = EnvironmentPusher.Push(new[] { wr }, service, publish: true, solutionUniqueName: "mysol", extensionlessNames: false, progress: null);
            Check(res.Updated.Count == 1, "EnvironmentPusher still records updated resource when post-update steps fail");
            Check(res.Failed.Any(f => f.Contains("Publish failed")) && res.Failed.Any(f => f.Contains("Solution link")), "EnvironmentPusher records AddSolutionComponent and PublishXml failures in result.Failed");
        }

        private static async Task CheckCliWorkflowAsync(string root)
        {
            var solutionId = Guid.NewGuid();
            var linkedId = Guid.NewGuid();
            var missingId = Guid.NewGuid();
            var unlinkedId = Guid.NewGuid();
            var service = new FakeOrganizationService();
            service.Solutions.Add(MakeSolutionEntity(solutionId, "mysol", "My Solution"));

            var syncedText = "console.log('synced');";
            var syncedBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(syncedText));
            service.WebResources[linkedId] = MakeWebResourceEntity(linkedId, "new_/linked.js", 3, syncedBase64, "1", omitContentOnRetrieveMultiple: true);
            service.WebResources[missingId] = MakeWebResourceEntity(missingId, "new_/missing.js", 3, syncedBase64, "1");
            service.WebResources[unlinkedId] = MakeWebResourceEntity(unlinkedId, "new_/unlinked.js", 3, syncedBase64, "1");
            service.SolutionComponentIds.AddRange(new[] { linkedId, missingId, unlinkedId });

            var workDir = Path.Combine(root, "repo");
            Directory.CreateDirectory(workDir);
            var linkedPath = Path.Combine(workDir, "linked.js");
            File.WriteAllText(linkedPath, syncedText, new UTF8Encoding(false));

            var buildMarker = Path.Combine(workDir, "pwned.txt");
            var linksPath = Path.Combine(workDir, SharedLinksFile.DefaultFileName);
            var links = new SharedLinksFile
            {
                BuildCommand = $"cmd /c echo blocked > \"{buildMarker}\""
            };
            links.SetFile("new_/linked.js", "linked.js");
            links.SetFile("new_/missing.js", "missing_on_disk.js");
            links.Save(linksPath);

            var connId = Guid.NewGuid();
            var connection = new ConnectionDetail
            {
                ConnectionId = connId,
                ConnectionName = "   ",
                OrganizationFriendlyName = "Dev Friendly",
                WebApplicationUrl = "https://dev-wrm-check.crm.dynamics.com"
            };

            // Seed per-connection LazyLoadingOfWebResources = true so list checks lazy loading cleanly
            var seeded = Settings.Load(connId.ToString());
            seeded.LazyLoadingOfWebResources = true;

            var listUi = new FakeCliInteraction { NonInteractive = true, AutoConfirm = true, OutputFormat = CliOutputFormat.Json };
            var listCtx = MakeContext("list", connection, service, listUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["l"] = linksPath,
                ["s"] = "mysol",
                ["json"] = "true"
            });

            var listExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(listCtx, CancellationToken.None);
            Check(listExit == 0, $"CLI list with short -l/-s flags returns 0 (actual {listExit})");
            var listObj = JObject.FromObject(listUi.WrittenObjects.Last());
            var listJson = (JArray)listObj["WebResources"];
            var statuses = listJson.ToDictionary(t => t.Value<string>("Name"), t => t.Value<string>("Status"));
            Check(statuses["new_/unlinked.js"] == "Not linked", $"Unlinked resource status is 'Not linked' (actual '{statuses["new_/unlinked.js"]}')");
            Check(statuses["new_/missing.js"] == "Local file missing", $"Missing linked file reports 'Local file missing' (actual '{statuses["new_/missing.js"]}')");
            Check(statuses["new_/linked.js"] != "Changed locally", $"Lazy-loaded synced resource does NOT falsely report 'Changed locally' (actual '{statuses["new_/linked.js"]}')");

            // Local modification vs pull --yes without/with --overwrite
            File.WriteAllText(linkedPath, "console.log('local edit');", new UTF8Encoding(false));
            var pullNoOverwriteUi = new FakeCliInteraction { NonInteractive = true, AutoConfirm = true };
            var pullNoOverwriteExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(
                MakeContext("pull", connection, service, pullNoOverwriteUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["l"] = linksPath,
                    ["s"] = "mysol",
                    ["yes"] = "true"
                }),
                CancellationToken.None);
            Check(pullNoOverwriteExit == 0 && File.ReadAllText(linkedPath).Contains("local edit"),
                $"pull --yes preserves locally modified file when --overwrite is omitted (exit={pullNoOverwriteExit})");

            var pullOverwriteUi = new FakeCliInteraction { NonInteractive = true, AutoConfirm = true };
            var pullOverwriteExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(
                MakeContext("pull", connection, service, pullOverwriteUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["l"] = linksPath,
                    ["s"] = "mysol",
                    ["overwrite"] = "true",
                    ["yes"] = "true"
                }),
                CancellationToken.None);
            Check(pullOverwriteExit == 0 && File.ReadAllText(linkedPath) == syncedText,
                $"pull --overwrite updates local file cleanly (exit={pullOverwriteExit})");

            // Untrusted buildCommand blocked without --allow-repo-build even under --yes --non-interactive
            File.WriteAllText(linkedPath, "console.log('push edit');", new UTF8Encoding(false));
            var pushBlockedUi = new FakeCliInteraction { NonInteractive = true, AutoConfirm = true };
            var pushBlockedExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(
                MakeContext("push", connection, service, pushBlockedUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["l"] = linksPath,
                    ["s"] = "mysol",
                    ["build"] = "true",
                    ["env-type"] = "dev",
                    ["yes"] = "true"
                }),
                CancellationToken.None);
            Check(pushBlockedExit == 5 && !File.Exists(buildMarker),
                $"push --build --yes blocks untrusted repo BuildCommand without --allow-repo-build (exit={pushBlockedExit})");

            // Remote RowVersion conflict detection requires ConfirmWithText matching OrganizationFriendlyName
            links.BuildCommand = null;
            links.Save(linksPath);
            service.WebResources[linkedId].Attributes.Remove("__omitContentOnQuery");
            service.ServerRowVersionOverride = "2";
            service.ServerContentOverride = Convert.ToBase64String(Encoding.UTF8.GetBytes("console.log('remote edit');"));
            var seenExpectedConfirmText = string.Empty;
            var conflictUi = new FakeCliInteraction
            {
                NonInteractive = false,
                AutoConfirm = true,
                OnConfirmWithText = (prompt, expected) =>
                {
                    seenExpectedConfirmText = expected;
                    return false;
                }
            };
            var conflictExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(
                MakeContext("push", connection, service, conflictUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["l"] = linksPath,
                    ["s"] = "mysol",
                    ["env-type"] = "dev",
                    ["yes"] = "true"
                }),
                CancellationToken.None);
            Check(conflictExit == 130 && seenExpectedConfirmText == "Dev Friendly",
                $"RowVersion conflict invokes ConfirmWithText with OrganizationFriendlyName fallback and aborts when declined (exit={conflictExit}, expected='{seenExpectedConfirmText}')");
        }

        private static async Task CheckCliCreatesNewLinkedWebResourcesAsync(string root)
        {
            var solutionId = Guid.NewGuid();
            var existingId = Guid.NewGuid();
            var otherId = Guid.NewGuid();
            var service = new FakeOrganizationService();
            service.Solutions.Add(MakeSolutionEntity(solutionId, "mysol", "My Solution"));

            var oldExistingText = "console.log('old');";
            var updatedExistingText = "console.log('updated');";
            var otherText = "console.log('other');";
            service.WebResources[existingId] = MakeWebResourceEntity(
                existingId,
                "new_/existing.js",
                (int)WebresourceType.Script,
                Convert.ToBase64String(Encoding.UTF8.GetBytes(oldExistingText)),
                "1");
            service.WebResources[otherId] = MakeWebResourceEntity(
                otherId,
                "other_existing.js",
                (int)WebresourceType.Script,
                Convert.ToBase64String(Encoding.UTF8.GetBytes(otherText)),
                "1");
            service.SolutionComponentIds.Add(existingId);

            var repoDir = Path.Combine(root, "new-links-repo");
            var distDir = Path.Combine(repoDir, "dist");
            Directory.CreateDirectory(distDir);

            var newFiles = new Dictionary<string, (string RelPath, string Content, int ExpectedType, string ExpectedDisplayName)>(StringComparer.OrdinalIgnoreCase)
            {
                ["contoso_next_step_page.html"] = ("dist/contoso_next_step_page.html", "<html><body>next</body></html>", (int)WebresourceType.WebPage, "contoso_next_step_page.html"),
                ["contoso_next_step_page.css"] = ("dist/contoso_next_step_page.css", "body { color: #111; }", (int)WebresourceType.Css, "contoso_next_step_page.css"),
                ["contoso_next_step_page.js"] = ("dist/contoso_next_step_page.js", "console.log('next step');", (int)WebresourceType.Script, "contoso_next_step_page.js"),
                ["new_/data/config.json"] = ("dist/config.json", "{\"enabled\":true}", (int)WebresourceType.Data, "config.json"),
                ["contoso_help_icon.svg"] = ("dist/contoso_help_icon.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>", (int)WebresourceType.Vector, "contoso_help_icon.svg")
            };

            var existingFilePath = Path.Combine(distDir, "existing.js");
            File.WriteAllText(existingFilePath, updatedExistingText, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(distDir, "other_existing.js"), otherText, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(distDir, "notes.txt"), "not a web resource", new UTF8Encoding(false));

            var linksPath = Path.Combine(repoDir, SharedLinksFile.DefaultFileName);
            var links = new SharedLinksFile();
            links.SetFile("new_/existing.js", "dist/existing.js");
            links.SetFile("other_existing.js", "dist/other_existing.js");
            links.SetFile("new_/ghost.js", "dist/ghost.js");
            links.SetFile("new_/notes.txt", "dist/notes.txt");
            foreach (var kv in newFiles)
            {
                var full = Path.Combine(repoDir, kv.Value.RelPath.Replace('/', Path.DirectorySeparatorChar));
                File.WriteAllText(full, kv.Value.Content, new UTF8Encoding(false));
                links.SetFile(kv.Key, kv.Value.RelPath);
            }
            links.Save(linksPath);

            var connection = new ConnectionDetail
            {
                ConnectionId = Guid.NewGuid(),
                ConnectionName = "DevNewWr",
                OrganizationFriendlyName = "Dev New WR",
                WebApplicationUrl = "https://dev-wrm-new.crm.dynamics.com"
            };

            // 1. list --json shows all 5 new linked files with Status=New, correct types, and classifies other_existing/ghost/notes properly
            var listUi = new FakeCliInteraction { NonInteractive = true, AutoConfirm = true, OutputFormat = CliOutputFormat.Json };
            var listExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(
                MakeContext("list", connection, service, listUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["l"] = linksPath,
                    ["s"] = "mysol",
                    ["json"] = "true"
                }),
                CancellationToken.None);
            Check(listExit == 0, $"CLI list with new linked files returns 0 (actual {listExit})");
            var listObj = JObject.FromObject(listUi.WrittenObjects.Last());
            var listItems = ((JArray)listObj["WebResources"]).ToDictionary(t => t.Value<string>("Name"), t => (JObject)t, StringComparer.OrdinalIgnoreCase);

            var allNewListedCorrectly = newFiles.All(kv =>
                listItems.TryGetValue(kv.Key, out var item)
                && item.Value<string>("Status") == "New"
                && item.Value<bool>("Differs")
                && item.Value<bool>("IsNew")
                && item.Value<Guid>("Id") == Guid.Empty
                && item.Value<int>("Type") == kv.Value.ExpectedType);
            Check(allNewListedCorrectly, "CLI list shows all 5 new linked files as New with Differs=true, IsNew=true, Id=Empty, and expected WebresourceType");
            Check(listItems["other_existing.js"].Value<string>("Status") == "Same as Dataverse" && !listItems["other_existing.js"].Value<bool>("Differs"),
                "Linked file existing outside target solution with identical content shows 'Same as Dataverse' and Differs=false");
            Check(listItems["new_/ghost.js"].Value<string>("Status") == "Local file missing" && !listItems["new_/ghost.js"].Value<bool>("Differs"),
                "New link missing on disk shows 'Local file missing' and Differs=false");
            Check(listItems["new_/notes.txt"].Value<string>("Status").StartsWith("Unsupported extension", StringComparison.Ordinal) && !listItems["new_/notes.txt"].Value<bool>("Differs"),
                "New link with unsupported extension shows 'Unsupported extension' and Differs=false");

            // 2. diff --json includes all 5 new files with EnvironmentText == "" and LocalText == file content
            var diffUi = new FakeCliInteraction { NonInteractive = true, AutoConfirm = true, OutputFormat = CliOutputFormat.Json };
            var diffExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(
                MakeContext("diff", connection, service, diffUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["l"] = linksPath,
                    ["s"] = "mysol",
                    ["json"] = "true"
                }),
                CancellationToken.None);
            Check(diffExit == 0, $"CLI diff with new linked files returns 0 (actual {diffExit})");
            var diffObj = JObject.FromObject(diffUi.WrittenObjects.Last());
            var diffItems = ((JArray)diffObj["Diffs"]).ToDictionary(t => t.Value<string>("Name"), t => (JObject)t, StringComparer.OrdinalIgnoreCase);
            var allNewDiffed = newFiles.All(kv =>
                diffItems.TryGetValue(kv.Key, out var d)
                && d.Value<string>("EnvironmentText") == string.Empty
                && d.Value<string>("LocalText") == kv.Value.Content);
            Check(allNewDiffed, "CLI diff includes all 5 new files with empty EnvironmentText and matching LocalText");

            // 3. pull --yes --overwrite does NOT overwrite or empty new local-only linked files
            var pullUi = new FakeCliInteraction { NonInteractive = true, AutoConfirm = true };
            var pullExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(
                MakeContext("pull", connection, service, pullUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["l"] = linksPath,
                    ["s"] = "mysol",
                    ["overwrite"] = "true",
                    ["yes"] = "true"
                }),
                CancellationToken.None);
            var newLocalFilesPreserved = newFiles.All(kv =>
            {
                var full = Path.Combine(repoDir, kv.Value.RelPath.Replace('/', Path.DirectorySeparatorChar));
                return File.Exists(full) && File.ReadAllText(full) == kv.Value.Content;
            });
            Check(pullExit == 0 && newLocalFilesPreserved, $"CLI pull --overwrite leaves all 5 new local-only files untouched (exit={pullExit})");

            // Restore local edit on existing.js before testing push (pull --overwrite reverted it to Dataverse version above)
            File.WriteAllText(existingFilePath, updatedExistingText, new UTF8Encoding(false));

            // 4. push creates all 5 new web resources, updates 1 existing, publishes all 6, and adds all 6 to mysol
            var pushUi = new FakeCliInteraction { NonInteractive = true, AutoConfirm = true, OutputFormat = CliOutputFormat.Json };
            var pushExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(
                MakeContext("push", connection, service, pushUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["l"] = linksPath,
                    ["s"] = "mysol",
                    ["env-type"] = "dev",
                    ["yes"] = "true",
                    ["json"] = "true"
                }),
                CancellationToken.None);
            Check(pushExit == 0, $"CLI push creating new linked web resources returns 0 (actual {pushExit})");
            var pushObj = JObject.FromObject(pushUi.WrittenObjects.Last());
            Check(pushObj.Value<int>("UpdatedCount") == 1 && pushObj.Value<int>("CreatedCount") == 5 && pushObj.Value<int>("FailedCount") == 0,
                $"CLI push reports Updated=1, Created=5, Failed=0 (actual U={pushObj.Value<int>("UpdatedCount")}, C={pushObj.Value<int>("CreatedCount")}, F={pushObj.Value<int>("FailedCount")})");

            var createdByName = service.CreatedEntities.ToDictionary(e => e.GetAttributeValue<string>("name"), e => e, StringComparer.OrdinalIgnoreCase);
            var createdAttributesValid = createdByName.Count == 5 && newFiles.All(kv =>
            {
                if (!createdByName.TryGetValue(kv.Key, out var ent)) return false;
                var expectedB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(kv.Value.Content));
                return ent.GetAttributeValue<string>("displayname") == kv.Value.ExpectedDisplayName
                    && ent.GetAttributeValue<OptionSetValue>("webresourcetype")?.Value == kv.Value.ExpectedType
                    && ent.GetAttributeValue<string>("content") == expectedB64;
            });
            Check(createdAttributesValid, "Created entities have exact name, displayname (file name), webresourcetype, and base64 content");

            var skippedNotPushed = !createdByName.ContainsKey("other_existing.js")
                && !createdByName.ContainsKey("new_/ghost.js")
                && !createdByName.ContainsKey("new_/notes.txt")
                && service.UpdatedEntities.Count == 1
                && service.UpdatedEntities[0].Id == existingId;
            Check(skippedNotPushed, "other_existing.js, new_/ghost.js, and new_/notes.txt were neither created nor updated");

            var expectedPushedIds = createdByName.Values.Select(e => e.Id).Concat(new[] { existingId }).ToList();
            var lastPublishXml = service.PublishedXmls.LastOrDefault() ?? string.Empty;
            var allPublished = expectedPushedIds.All(id => lastPublishXml.IndexOf(id.ToString("B"), StringComparison.OrdinalIgnoreCase) >= 0);
            var allAddedToSolution = expectedPushedIds.All(id => service.AddedSolutionComponents.Any(sc =>
                sc.ComponentId == id && sc.ComponentType == 61 && string.Equals(sc.SolutionUniqueName, "mysol", StringComparison.OrdinalIgnoreCase)));
            Check(allPublished && allAddedToSolution, "All 6 pushed web resources were published and added to solution 'mysol'");

            // 5. Re-running push is idempotent (Created=0, Updated=0, Failed=0)
            var secondPushUi = new FakeCliInteraction { NonInteractive = true, AutoConfirm = true, OutputFormat = CliOutputFormat.Json };
            var secondPushExit = await WebResourcesManagerCliWorkflow.ExecuteAsync(
                MakeContext("push", connection, service, secondPushUi, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["l"] = linksPath,
                    ["s"] = "mysol",
                    ["env-type"] = "dev",
                    ["yes"] = "true",
                    ["json"] = "true"
                }),
                CancellationToken.None);
            var secondPushObj = JObject.FromObject(secondPushUi.WrittenObjects.Last());
            Check(secondPushExit == 0
                && secondPushObj.Value<int>("CreatedCount") == 0
                && secondPushObj.Value<int>("UpdatedCount") == 0
                && secondPushObj.Value<int>("FailedCount") == 0,
                $"Second push after creation is idempotent (exit={secondPushExit}, U={secondPushObj.Value<int>("UpdatedCount")}, C={secondPushObj.Value<int>("CreatedCount")})");
        }

        private static CliExecutionContext MakeContext(
            string command,
            ConnectionDetail connection,
            IOrganizationService service,
            ICliInteraction ui,
            Dictionary<string, string> options) => new CliExecutionContext
        {
            Command = command,
            ConnectionDetail = connection,
            Service = service,
            Interaction = ui,
            NonInteractive = ui.NonInteractive,
            AutoConfirm = ui.AutoConfirm,
            OutputFormat = ui.OutputFormat,
            JsonOutput = ui.OutputFormat == CliOutputFormat.Json,
            Options = options
        };

        private static Entity MakeSolutionEntity(Guid id, string uniqueName, string friendlyName) => new Entity("solution", id)
        {
            ["solutionid"] = id,
            ["uniquename"] = uniqueName,
            ["friendlyname"] = friendlyName,
            ["isvisible"] = true
        };

        private static Entity MakeWebResourceEntity(
            Guid id,
            string name,
            int type,
            string contentBase64,
            string rowVersion,
            bool omitContentOnRetrieveMultiple = false)
        {
            var e = new Entity("webresource", id)
            {
                ["webresourceid"] = id,
                ["name"] = name,
                ["displayname"] = name,
                ["webresourcetype"] = new OptionSetValue(type),
                ["content"] = contentBase64,
                ["ismanaged"] = false,
                ["iscustomizable"] = new BooleanManagedProperty(true),
                RowVersion = rowVersion
            };
            if (omitContentOnRetrieveMultiple)
            {
                e["__omitContentOnQuery"] = true;
            }
            return e;
        }

        private sealed class FakeOrganizationService : IOrganizationService
        {
            public readonly Dictionary<Guid, Entity> WebResources = new Dictionary<Guid, Entity>();
            public readonly List<Entity> CreatedEntities = new List<Entity>();
            public readonly List<Entity> UpdatedEntities = new List<Entity>();
            public readonly List<string> PublishedXmls = new List<string>();
            public readonly List<(string SolutionUniqueName, Guid ComponentId, int ComponentType)> AddedSolutionComponents = new List<(string, Guid, int)>();
            public readonly List<Entity> Solutions = new List<Entity>();
            public readonly List<Guid> SolutionComponentIds = new List<Guid>();
            public readonly List<int> SolutionComponentQueries = new List<int>();
            public readonly List<int> WebResourceBatches = new List<int>();

            public int RetrieveCount { get; private set; }
            public bool ThrowOnPublishXml { get; set; }
            public bool ThrowOnAddSolutionComponent { get; set; }
            public string ServerRowVersionOverride { get; set; }
            public string ServerContentOverride { get; set; }

            public Guid Create(Entity entity)
            {
                var id = entity.Id == Guid.Empty ? Guid.NewGuid() : entity.Id;
                var stored = CloneEntity(entity, includeContent: true);
                stored.Id = id;
                if (string.Equals(entity.LogicalName, "webresource", StringComparison.OrdinalIgnoreCase))
                {
                    stored["webresourceid"] = id;
                    if (string.IsNullOrEmpty(stored.RowVersion))
                    {
                        stored.RowVersion = "1";
                    }
                    WebResources[id] = stored;
                }
                CreatedEntities.Add(stored);
                return id;
            }

            public void Update(Entity entity)
            {
                var updated = CloneEntity(entity, includeContent: true);
                UpdatedEntities.Add(updated);
                if (string.Equals(entity.LogicalName, "webresource", StringComparison.OrdinalIgnoreCase) &&
                    WebResources.TryGetValue(entity.Id, out var existing))
                {
                    if (entity.Contains("content"))
                    {
                        existing["content"] = entity["content"];
                    }
                }
            }

            public void Delete(string entityName, Guid id)
            {
            }

            public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
            {
            }

            public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities)
            {
            }

            public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet)
            {
                RetrieveCount++;
                if (entityName == "webresource" && WebResources.TryGetValue(id, out var src))
                {
                    var clone = CloneEntity(src, includeContent: true);
                    if (!string.IsNullOrEmpty(ServerRowVersionOverride))
                    {
                        clone.RowVersion = ServerRowVersionOverride;
                    }
                    if (!string.IsNullOrEmpty(ServerContentOverride))
                    {
                        clone["content"] = ServerContentOverride;
                    }
                    return clone;
                }

                return new Entity(entityName, id);
            }

            public OrganizationResponse Execute(OrganizationRequest request)
            {
                if (request is AddSolutionComponentRequest addReq)
                {
                    if (ThrowOnAddSolutionComponent)
                    {
                        throw new FaultException("Solution link failed");
                    }
                    AddedSolutionComponents.Add((addReq.SolutionUniqueName, addReq.ComponentId, addReq.ComponentType));
                    if (!SolutionComponentIds.Contains(addReq.ComponentId))
                    {
                        SolutionComponentIds.Add(addReq.ComponentId);
                    }
                    return new OrganizationResponse();
                }
                if (request is PublishXmlRequest pubReq)
                {
                    if (ThrowOnPublishXml)
                    {
                        throw new FaultException("Publish failed");
                    }
                    PublishedXmls.Add(pubReq.ParameterXml);
                    return new OrganizationResponse();
                }
                if (request is ExecuteMultipleRequest em)
                {
                    var resp = new ExecuteMultipleResponse { ["Responses"] = new ExecuteMultipleResponseItemCollection() };
                    for (var i = 0; i < em.Requests.Count; i++)
                    {
                        try
                        {
                            var r = Execute(em.Requests[i]);
                            resp.Responses.Add(new ExecuteMultipleResponseItem { RequestIndex = i, Response = r });
                        }
                        catch (Exception ex)
                        {
                            resp.Responses.Add(new ExecuteMultipleResponseItem
                            {
                                RequestIndex = i,
                                Fault = new OrganizationServiceFault { Message = ex.Message }
                            });
                        }
                    }
                    return resp;
                }

                return new OrganizationResponse();
            }

            public EntityCollection RetrieveMultiple(QueryBase query)
            {
                if (query is QueryByAttribute qba && qba.EntityName == "webresource")
                {
                    var matched = WebResources.Values.Where(e =>
                    {
                        for (var i = 0; i < qba.Attributes.Count; i++)
                        {
                            var attr = qba.Attributes[i];
                            var expected = qba.Values[i];
                            if (!e.Contains(attr) || !Equals(e[attr], expected))
                            {
                                return false;
                            }
                        }
                        return true;
                    }).Select(e => CloneEntity(e, includeContent: true)).ToList();
                    return new EntityCollection(matched);
                }

                var qe = query as QueryExpression;
                if (qe == null)
                {
                    return new EntityCollection();
                }

                if (qe.EntityName == "solution")
                {
                    return new EntityCollection(Solutions.ToList());
                }

                if (qe.EntityName == "solutioncomponent")
                {
                    var pageNumber = qe.PageInfo?.PageNumber ?? 1;
                    var pageSize = qe.PageInfo?.Count > 0 ? qe.PageInfo.Count : 5000;
                    SolutionComponentQueries.Add(pageNumber);
                    var slice = SolutionComponentIds
                        .Skip((pageNumber - 1) * pageSize)
                        .Take(pageSize)
                        .Select(id => new Entity("solutioncomponent", Guid.NewGuid()) { ["objectid"] = id })
                        .ToList();
                    var hasMore = pageNumber * pageSize < SolutionComponentIds.Count;
                    return new EntityCollection(slice) { MoreRecords = hasMore, PagingCookie = hasMore ? $"page-{pageNumber}" : null };
                }

                if (qe.EntityName == "webresource")
                {
                    var idCond = FindCondition(qe.Criteria, "webresourceid", ConditionOperator.In)
                              ?? qe.LinkEntities.Select(l => FindCondition(l.LinkCriteria, "webresourceid", ConditionOperator.In)).FirstOrDefault(c => c != null);
                    var matchingIds = idCond != null
                        ? ExtractGuids(idCond.Values).ToList()
                        : WebResources.Keys.ToList();

                    var pageNumber = qe.PageInfo?.PageNumber ?? 1;
                    var pageSize = qe.PageInfo?.Count > 0 ? qe.PageInfo.Count : 5000;
                    if (pageNumber == 1)
                    {
                        WebResourceBatches.Add(matchingIds.Count);
                    }

                    var includeContent = qe.ColumnSet?.Columns == null || qe.ColumnSet.Columns.Contains("content");
                    var slice = matchingIds
                        .Skip((pageNumber - 1) * pageSize)
                        .Take(pageSize)
                        .Where(WebResources.ContainsKey)
                        .Select(id =>
                        {
                            var src = WebResources[id];
                            var omit = src.Contains("__omitContentOnQuery");
                            return CloneEntity(src, includeContent && !omit);
                        })
                        .ToList();
                    var hasMore = pageNumber * pageSize < matchingIds.Count;
                    return new EntityCollection(slice) { MoreRecords = hasMore, PagingCookie = hasMore ? $"wr-page-{pageNumber}" : null };
                }

                return new EntityCollection();
            }

            private static ConditionExpression FindCondition(FilterExpression filter, string attr, ConditionOperator op)
            {
                if (filter == null) return null;
                var direct = filter.Conditions?.FirstOrDefault(c =>
                    string.Equals(c.AttributeName, attr, StringComparison.OrdinalIgnoreCase) && c.Operator == op);
                if (direct != null) return direct;
                if (filter.Filters == null) return null;
                foreach (var child in filter.Filters)
                {
                    var nested = FindCondition(child, attr, op);
                    if (nested != null) return nested;
                }
                return null;
            }

            private static IEnumerable<Guid> ExtractGuids(DataCollection<object> values)
            {
                foreach (var v in values)
                {
                    if (v is Guid g)
                    {
                        yield return g;
                    }
                    else if (v is System.Collections.IEnumerable seq && !(v is string))
                    {
                        foreach (var item in seq)
                        {
                            yield return item is Guid ig ? ig : Guid.Parse(item.ToString());
                        }
                    }
                    else if (v != null)
                    {
                        yield return Guid.Parse(v.ToString());
                    }
                }
            }

            private static Entity CloneEntity(Entity src, bool includeContent)
            {
                var clone = new Entity(src.LogicalName, src.Id) { RowVersion = src.RowVersion };
                foreach (var kv in src.Attributes)
                {
                    if (kv.Key == "__omitContentOnQuery") continue;
                    if (!includeContent && kv.Key == "content") continue;
                    clone[kv.Key] = kv.Value;
                }
                return clone;
            }
        }

        private sealed class FakeCliInteraction : ICliInteraction
        {
            public bool NonInteractive { get; set; }
            public bool AutoConfirm { get; set; }
            public bool IsInputRedirected { get; set; }
            public CliOutputFormat OutputFormat { get; set; }
            public TextReader Input { get; set; } = TextReader.Null;
            public TextWriter Output { get; set; } = TextWriter.Null;
            public TextWriter Error { get; set; } = TextWriter.Null;
            public readonly List<object> WrittenObjects = new List<object>();
            public Func<string, string, bool> OnConfirmWithText { get; set; }

            public void WriteObject(object value, IEnumerable<KeyValuePair<string, string>> textSummary = null) => WrittenObjects.Add(value);
            public void WriteTable(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows) { }
            public void WriteNotice(CliNoticeSeverity severity, string message) { }
            public void WritePanel(string title, string body) { }
            public void WriteDiff(string title, string leftLabel, string leftContent, string rightLabel, string rightContent) { }
            public void ReportProgress(string message, int? percent = null) { }

            public CliSelection<T> SelectOne<T>(string title, string prompt, IReadOnlyList<CliChoice<T>> choices, int? defaultIndex = null) =>
                CliSelection<T>.Cancelled();

            public CliMultiSelection<T> SelectMany<T>(string title, string prompt, IReadOnlyList<CliChoice<T>> choices)
            {
                if (choices == null || choices.Count == 0)
                {
                    return new CliMultiSelection<T>();
                }

                if (NonInteractive || AutoConfirm)
                {
                    var indices = new List<int>();
                    var values = new List<T>();
                    for (var i = 0; i < choices.Count; i++)
                    {
                        if (!choices[i].Disabled && choices[i].IsSelected)
                        {
                            indices.Add(i);
                            values.Add(choices[i].Value);
                        }
                    }

                    return new CliMultiSelection<T>
                    {
                        IsCancelled = false,
                        SelectedIndices = indices,
                        Values = values
                    };
                }

                return CliMultiSelection<T>.Cancelled();
            }

            public string PromptText(string prompt, string defaultValue = null, bool allowEmpty = false) => defaultValue;
            public string PromptSecret(string prompt) => null;
            public bool Confirm(string title, string message, IEnumerable<string> details = null, string confirmLabel = null, string cancelLabel = null, bool defaultValue = false) => AutoConfirm || defaultValue;
            public bool ConfirmWithText(string title, string message, string expectedText, IEnumerable<string> details = null, string prompt = null) => OnConfirmWithText?.Invoke(title, expectedText) ?? false;
            public bool ConfirmList(string title, string message, IEnumerable<string> items, string confirmLabel = null, string cancelLabel = null) => AutoConfirm;
        }
    }
}
