using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using MscrmTools.WebresourcesManager.AppCode.Exceptions;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using XrmToolBox.Extensibility.Interfaces;

namespace MscrmTools.WebresourcesManager.AppCode
{
    /// <summary>
    /// Shares Web Resources Manager links validation, comparison, pull, build, and push workflows with the XrmToolBox CLI.
    /// </summary>
    [PartNotDiscoverable]
    internal static class WebResourcesManagerCliWorkflow
    {
        public static IReadOnlyList<CliCommandDescriptor> GetCommands()
        {
            return new[]
            {
                new CliCommandDescriptor
                {
                    Name = "validate",
                    Description = "Validate a webresources.links.xml file and check that every linked local file exists inside the repo.",
                    RequiresConnection = false,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "links", ShortName = "l", Description = "Path to webresources.links.xml (or folder containing it)", ValueName = "path", DefaultValue = "webresources.links.xml" }
                    },
                    Examples = new[] { "xtb run webresources-manager -- validate --links C:\\repo\\webresources.links.xml" }
                },
                new CliCommandDescriptor
                {
                    Name = "list",
                    Description = "List web resources from a Dataverse solution and compare them against linked local files.",
                    RequiresConnection = true,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "links", ShortName = "l", Description = "Path to webresources.links.xml", ValueName = "path" },
                        new CliOptionDescriptor { Name = "folder", ShortName = "f", Description = "Fallback local root folder holding prefix_ subfolders", ValueName = "dir" },
                        new CliOptionDescriptor { Name = "solution", ShortName = "s", Description = "Solution unique name, friendly name, or 'all'", ValueName = "solution" }
                    },
                    Examples = new[] { "xtb run webresources-manager -c MyDevOrg -- list --solution MySol --links C:\\repo\\webresources.links.xml" }
                },
                new CliCommandDescriptor
                {
                    Name = "diff",
                    Description = "Show line diffs between Dataverse web resources and changed local files.",
                    RequiresConnection = true,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "links", ShortName = "l", Description = "Path to webresources.links.xml", ValueName = "path" },
                        new CliOptionDescriptor { Name = "folder", ShortName = "f", Description = "Fallback local root folder", ValueName = "dir" },
                        new CliOptionDescriptor { Name = "solution", ShortName = "s", Description = "Solution unique name, friendly name, or 'all'", ValueName = "solution" }
                    },
                    Examples = new[] { "xtb run webresources-manager -c MyDevOrg -- diff --links C:\\repo\\webresources.links.xml" }
                },
                new CliCommandDescriptor
                {
                    Name = "pull",
                    Description = "Download selected web resources from Dataverse to local files.",
                    RequiresConnection = true,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "links", ShortName = "l", Description = "Path to webresources.links.xml", ValueName = "path" },
                        new CliOptionDescriptor { Name = "folder", ShortName = "f", Description = "Destination local root folder", ValueName = "dir", DefaultValue = "." },
                        new CliOptionDescriptor { Name = "solution", ShortName = "s", Description = "Solution unique name, friendly name, or 'all'", ValueName = "solution" },
                        new CliOptionDescriptor { Name = "overwrite", Description = "Overwrite locally modified files", IsFlag = true }
                    },
                    Examples = new[] { "xtb run webresources-manager -c MyDevOrg -- pull --solution MySol --folder C:\\repo\\src" }
                },
                new CliCommandDescriptor
                {
                    Name = "push",
                    Description = "Optionally run BuildCommand, select modified or new linked web resources, push to dev/test, and publish.",
                    RequiresConnection = true,
                    Options = new[]
                    {
                        new CliOptionDescriptor { Name = "links", ShortName = "l", Description = "Path to webresources.links.xml", ValueName = "path" },
                        new CliOptionDescriptor { Name = "folder", ShortName = "f", Description = "Fallback local root folder", ValueName = "dir" },
                        new CliOptionDescriptor { Name = "solution", ShortName = "s", Description = "Solution unique name to add created web resources to (or filter by)", ValueName = "solution" },
                        new CliOptionDescriptor { Name = "build", Description = "Run configured BuildCommand before pushing", IsFlag = true },
                        new CliOptionDescriptor { Name = "allow-repo-build", Description = "Trust and run BuildCommand from webresources.links.xml non-interactively", IsFlag = true },
                        new CliOptionDescriptor { Name = "env-type", Description = "Classify environment non-interactively (dev|prod)", ValueName = "dev|prod" }
                    },
                    Examples = new[] { "xtb run webresources-manager -c MyDevOrg -- push --links C:\\repo\\webresources.links.xml --solution MySol" }
                }
            };
        }

        public static async Task<int> ExecuteAsync(CliExecutionContext context, CancellationToken ct)
        {
            var ui = context.Interaction;
            var cmd = string.IsNullOrWhiteSpace(context.Command) ? "validate" : context.Command.Trim().ToLowerInvariant();
            var settings = LoadConnectionSettings(context);

            switch (cmd)
            {
                case "validate":
                    return RunValidate(settings, context, ui);
                case "list":
                case "scan":
                    if (!await context.EnsureConnectedAsync("Connect to Dataverse to list web resources.", ct))
                    {
                        EmitConnectionError(context, ui, "Connect to Dataverse to list web resources.");
                        return 4;
                    }
                    settings = LoadConnectionSettings(context);
                    return LoadAndCompare(settings, context, ui, emitList: true, ct: ct) != null ? 0 : (ct.IsCancellationRequested ? 130 : 1);
                case "diff":
                case "compare":
                    if (!await context.EnsureConnectedAsync("Connect to Dataverse to compare web resources.", ct))
                    {
                        EmitConnectionError(context, ui, "Connect to Dataverse to compare web resources.");
                        return 4;
                    }
                    settings = LoadConnectionSettings(context);
                    return RunDiff(settings, context, ui, ct);
                case "pull":
                case "save":
                    if (!await context.EnsureConnectedAsync("Connect to Dataverse to save web resources locally.", ct))
                    {
                        EmitConnectionError(context, ui, "Connect to Dataverse to save web resources locally.");
                        return 4;
                    }
                    settings = LoadConnectionSettings(context);
                    return RunPull(settings, context, ui, ct);
                case "push":
                case "publish":
                case "apply":
                    if (!await context.EnsureConnectedAsync("Connect to Dataverse to push web resources.", ct))
                    {
                        EmitConnectionError(context, ui, "Connect to Dataverse to push web resources.");
                        return 4;
                    }
                    settings = LoadConnectionSettings(context);
                    return RunPush(settings, context, ui, ct);
                default:
                    if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = $"Unknown command '{cmd}'. Supported: validate, list, diff, pull, push." });
                    else ui.WriteNotice(CliNoticeSeverity.Error, $"Unknown command '{cmd}'. Supported: validate, list, diff, pull, push.");
                    return 2;
            }
        }

        public static async Task<int> RunInteractiveAsync(CliExecutionContext context, CancellationToken ct)
        {
            var ui = context.Interaction;
            var settings = LoadConnectionSettings(context);
            if (string.IsNullOrWhiteSpace(settings.SharedLinksFile) && string.IsNullOrWhiteSpace(settings.LastFolderUsed))
            {
                var path = ui.PromptText("Path to webresources.links.xml or local folder", ".", required: true);
                ApplyPathInput(path, settings);
            }

            while (!ct.IsCancellationRequested)
            {
                var connLabel = context.GetSafeEnvironmentName("(not connected)");
                var linkDesc = !string.IsNullOrWhiteSpace(settings.SharedLinksFile) ? settings.SharedLinksFile : (settings.LastFolderUsed ?? "(none)");
                var pick = ui.SelectOne(
                    $"=== Webresources Manager (CLI Interactive Session) ===\nLocal source: {linkDesc}\nConnection: {connLabel}",
                    "Select action",
                    new[]
                    {
                        new CliChoice<string> { Label = "Validate webresources.links.xml & local links", Description = "Offline check", Value = "validate" },
                        new CliChoice<string> { Label = "Load solution web resources & compare local files", Description = connLabel, Value = "list" },
                        new CliChoice<string> { Label = "View line diffs vs Dataverse", Description = connLabel, Value = "diff" },
                        new CliChoice<string> { Label = "Pull selected web resources to local folder", Description = settings.LastFolderUsed ?? ".", Value = "pull" },
                        new CliChoice<string> { Label = "Build & push changed web resources + publish", Description = "Dev/test only", Value = "push" },
                        new CliChoice<string> { Label = "Change links file or local folder", Description = linkDesc, Value = "links" },
                        new CliChoice<string> { Label = "Connect / switch Dataverse environment", Description = connLabel, Value = "connect" }
                    });

                if (pick.IsCancelled) return 0;

                if (pick.Value == "links")
                {
                    var path = ui.PromptText("Path to webresources.links.xml or local folder", linkDesc, required: true);
                    ApplyPathInput(path, settings);
                    continue;
                }

                if (pick.Value == "connect")
                {
                    await context.SwitchConnectionAsync(null, ct);
                    settings = LoadConnectionSettings(context);
                    continue;
                }

                if (pick.Value == "validate")
                {
                    RunValidate(settings, context, ui);
                    continue;
                }

                if (!await context.EnsureConnectedAsync("Connect to Dataverse to inspect or push web resources.", ct))
                {
                    continue;
                }

                switch (pick.Value)
                {
                    case "list":
                        LoadAndCompare(settings, context, ui, emitList: true, ct: ct);
                        break;
                    case "diff":
                        RunDiff(settings, context, ui, ct);
                        break;
                    case "pull":
                        RunPull(settings, context, ui, ct);
                        break;
                    case "push":
                        RunPush(settings, context, ui, ct);
                        break;
                }
            }

            return ct.IsCancellationRequested ? 130 : 0;
        }

        private static Settings LoadConnectionSettings(CliExecutionContext context)
        {
            var connId = context?.ConnectionDetail?.ConnectionId;
            var settings = Settings.Load(connId.HasValue && connId.Value != Guid.Empty ? connId.Value.ToString() : null);
            ApplyPathOptions(context, settings);
            return settings;
        }

        private static void EmitConnectionError(CliExecutionContext context, ICliInteraction ui, string message)
        {
            if (context.IsJsonOutput)
            {
                ui.WriteObject(new { Success = false, Connected = false, Error = message });
            }
        }

        private static int RunValidate(Settings settings, CliExecutionContext context, ICliInteraction ui)
        {
            var linksPath = settings.SharedLinksFile;
            if (string.IsNullOrWhiteSpace(linksPath))
            {
                var candidate = ui.PromptText("Path to webresources.links.xml (or folder holding it)", SharedLinksFile.DefaultFileName, required: true);
                ApplyPathInput(candidate, settings);
                linksPath = settings.SharedLinksFile;
            }

            if (string.IsNullOrWhiteSpace(linksPath) || !File.Exists(linksPath))
            {
                var err = $"Links file '{linksPath ?? "(none)"}' was not found.";
                if (context.IsJsonOutput) ui.WriteObject(new { Valid = false, LinksFile = linksPath, Error = err });
                else ui.WriteNotice(CliNoticeSeverity.Error, err);
                return 1;
            }

            SharedLinksFile links;
            try
            {
                links = SharedLinksFile.Load(linksPath);
            }
            catch (Exception error)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Valid = false, LinksFile = Path.GetFullPath(linksPath), Error = error.Message });
                else ui.WriteNotice(CliNoticeSeverity.Error, error.Message);
                return 1;
            }

            var fileChecks = links.Links.Select(l =>
            {
                var full = SharedLinksFile.ToFullPath(linksPath, l.Path);
                var safe = full != null;
                var exists = safe && File.Exists(full);
                return new
                {
                    l.Name,
                    l.Path,
                    FullPath = full,
                    Safe = safe,
                    Exists = exists,
                    Status = !safe ? "Unsafe path" : (exists ? "OK" : "Missing")
                };
            }).ToList();

            var valid = fileChecks.All(c => c.Safe && c.Exists);
            if (context.IsJsonOutput)
            {
                ui.WriteObject(new
                {
                    Valid = valid,
                    LinksFile = Path.GetFullPath(linksPath),
                    links.BuildCommand,
                    LinkCount = fileChecks.Count,
                    FolderLinkCount = links.Folders.Count,
                    Links = fileChecks
                });
                return valid ? 0 : 1;
            }

            ui.WriteNotice(
                valid ? CliNoticeSeverity.Success : CliNoticeSeverity.Error,
                valid
                    ? $"Validated {fileChecks.Count} web resource link(s) in '{Path.GetFileName(linksPath)}'."
                    : $"{fileChecks.Count(c => !c.Safe || !c.Exists)} link(s) in '{Path.GetFileName(linksPath)}' have problems.");

            if (!string.IsNullOrWhiteSpace(links.BuildCommand))
            {
                ui.WriteNotice(CliNoticeSeverity.Info, "BuildCommand: " + links.BuildCommand);
            }

            ui.WriteTable(
                new[] { "WebResource", "RelativePath", "Status" },
                fileChecks.Select(c => new[] { c.Name ?? "-", c.Path ?? "-", c.Status }));
            return valid ? 0 : 1;
        }

        [PartNotDiscoverable]
        private class ComparedWebResource
        {
            public Webresource Resource { get; set; }
            public string LocalPath { get; set; }
            public string LocalContentBase64 { get; set; }
            public string LocalText { get; set; }
            public bool Differs { get; set; }
            public bool IsNew { get; set; }
            public string Status { get; set; }
        }

        [PartNotDiscoverable]
        private class LoadedScope
        {
            public SolutionChoice Solution { get; set; }
            public List<ComparedWebResource> Items { get; set; }
        }

        [PartNotDiscoverable]
        private class SolutionChoice
        {
            public Guid Id { get; set; }
            public string FriendlyName { get; set; }
            public string UniqueName { get; set; }
        }

        private static LoadedScope LoadAndCompare(Settings settings, CliExecutionContext context, ICliInteraction ui, bool emitList, CancellationToken ct = default)
        {
            if (ct.IsCancellationRequested) return null;

            SolutionChoice solution;
            List<Webresource> resources;
            try
            {
                solution = PickSolution(context.Service, context, ui, allowAll: true);
                if (solution == null) return null;

                ui.ReportProgress($"Loading web resources for '{solution.FriendlyName}'...", 30);
                resources = Webresource.RetrieveWebresources(
                    null,
                    context.Service,
                    settings,
                    solution.Id,
                    new List<int>(),
                    filterByLcid: false).ToList();
            }
            catch (Exception error)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = error.Message });
                else ui.WriteNotice(CliNoticeSeverity.Error, "Failed to read web resources: " + error.Message);
                return null;
            }

            if (ct.IsCancellationRequested) return null;

            var items = new List<ComparedWebResource>();
            foreach (var wr in resources)
            {
                if (ct.IsCancellationRequested) break;
                var path = !string.IsNullOrWhiteSpace(wr.FilePath) ? wr.FilePath : settings.GetConfiguredFileBinding(wr.Name);
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    items.Add(new ComparedWebResource
                    {
                        Resource = wr,
                        LocalPath = path,
                        Differs = false,
                        Status = string.IsNullOrWhiteSpace(path) ? "Not linked" : "Local file missing"
                    });
                    continue;
                }

                // If content wasn't returned on the initial query (e.g. lazy loading), fetch it before comparing so untouched files aren't marked changed locally.
                if (!wr.HasLoadedContent && wr.Id != Guid.Empty)
                {
                    wr.LazyLoadWebResource(context.Service);
                }

                var bytes = File.ReadAllBytes(path);
                var b64 = Convert.ToBase64String(bytes);
                var differs = !string.Equals(b64, wr.Content ?? string.Empty, StringComparison.Ordinal);
                items.Add(new ComparedWebResource
                {
                    Resource = wr,
                    LocalPath = path,
                    LocalContentBase64 = b64,
                    LocalText = System.Text.Encoding.UTF8.GetString(bytes),
                    Differs = differs,
                    Status = differs ? "Changed locally" : "Same as Dataverse"
                });
            }

            var seenNames = new HashSet<string>(items.Select(i => i.Resource.Name), StringComparer.OrdinalIgnoreCase);
            var sharedLinks = settings.GetSharedLinks(out var linksPath);
            if (sharedLinks != null && !string.IsNullOrWhiteSpace(linksPath))
            {
                foreach (var link in sharedLinks.Links ?? Enumerable.Empty<SharedFileLink>())
                {
                    if (ct.IsCancellationRequested) break;
                    if (string.IsNullOrWhiteSpace(link?.Name) || !seenNames.Add(link.Name)) continue;

                    var localPath = SharedLinksFile.ToFullPath(linksPath, link.Path);
                    if (string.IsNullOrWhiteSpace(localPath) || !File.Exists(localPath))
                    {
                        var missingType = TryGetWebresourceType(localPath ?? link.Path, link.Name);
                        items.Add(new ComparedWebResource
                        {
                            Resource = CreatePendingNewWebresource(link.Name, localPath ?? link.Path, missingType, settings),
                            LocalPath = localPath,
                            Differs = false,
                            IsNew = true,
                            Status = string.IsNullOrWhiteSpace(localPath) ? "Unsafe path" : "Local file missing"
                        });
                        continue;
                    }

                    var bytes = File.ReadAllBytes(localPath);
                    var b64 = Convert.ToBase64String(bytes);
                    var localText = System.Text.Encoding.UTF8.GetString(bytes);

                    Entity remoteEntity;
                    try
                    {
                        remoteEntity = Webresource.RetrieveWebresource(link.Name, context.Service);
                    }
                    catch (Exception error)
                    {
                        if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = error.Message });
                        else ui.WriteNotice(CliNoticeSeverity.Error, "Failed to read web resources: " + error.Message);
                        return null;
                    }

                    if (remoteEntity != null)
                    {
                        var remoteWr = new Webresource(remoteEntity, null, settings);
                        var differs = !string.Equals(b64, remoteWr.Content ?? string.Empty, StringComparison.Ordinal);
                        items.Add(new ComparedWebResource
                        {
                            Resource = remoteWr,
                            LocalPath = localPath,
                            LocalContentBase64 = b64,
                            LocalText = localText,
                            Differs = differs,
                            IsNew = false,
                            Status = differs ? "Changed locally" : "Same as Dataverse"
                        });
                    }
                    else
                    {
                        var wrType = TryGetWebresourceType(localPath, link.Name);
                        if (!wrType.HasValue)
                        {
                            var ext = TryGetExtension(localPath);
                            items.Add(new ComparedWebResource
                            {
                                Resource = CreatePendingNewWebresource(link.Name, localPath, null, settings),
                                LocalPath = localPath,
                                LocalContentBase64 = b64,
                                LocalText = localText,
                                Differs = false,
                                IsNew = true,
                                Status = string.IsNullOrEmpty(ext) ? "Unsupported extension" : $"Unsupported extension ({ext})"
                            });
                        }
                        else
                        {
                            items.Add(new ComparedWebResource
                            {
                                Resource = CreatePendingNewWebresource(link.Name, localPath, wrType, settings),
                                LocalPath = localPath,
                                LocalContentBase64 = b64,
                                LocalText = localText,
                                Differs = true,
                                IsNew = true,
                                Status = "New"
                            });
                        }
                    }
                }
            }

            items.Sort((a, b) => string.Compare(a.Resource.Name, b.Resource.Name, StringComparison.OrdinalIgnoreCase));

            if (emitList)
            {
                if (context.IsJsonOutput)
                {
                    ui.WriteObject(new
                    {
                        Solution = new { solution.Id, solution.FriendlyName, solution.UniqueName },
                        Count = items.Count,
                        WebResources = items.Select(i => new
                        {
                            i.Resource.Id,
                            i.Resource.Name,
                            i.Resource.Type,
                            i.Status,
                            i.Differs,
                            i.IsNew,
                            i.LocalPath
                        })
                    });
                }
                else
                {
                    ui.WriteTable(
                        new[] { "WebResource", "Type", "Status", "LocalPath" },
                        items.Select(i => new[]
                        {
                            i.Resource.Name,
                            i.Resource.Type.ToString(),
                            i.Status,
                            i.LocalPath ?? "-"
                        }));
                }
            }

            return new LoadedScope { Solution = solution, Items = items };
        }

        private static string TryGetExtension(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                return Path.GetExtension(path);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        private static WebresourceType? TryGetWebresourceType(string localPath, string webresourceName)
        {
            var ext = TryGetExtension(localPath);
            if (string.IsNullOrWhiteSpace(ext))
            {
                ext = TryGetExtension(webresourceName);
            }

            ext = ext?.TrimStart('.');
            if (string.IsNullOrWhiteSpace(ext))
            {
                return null;
            }

            try
            {
                return Webresource.GetTypeFromExtension(ext);
            }
            catch (UnknownExtensionException)
            {
                return null;
            }
        }

        private static Webresource CreatePendingNewWebresource(string name, string localPath, WebresourceType? type, Settings settings)
        {
            string displayName = null;
            if (!string.IsNullOrWhiteSpace(localPath))
            {
                try
                {
                    displayName = Path.GetFileName(localPath);
                }
                catch (ArgumentException)
                {
                    displayName = null;
                }
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = name;
            }

            var entity = new Entity("webresource")
            {
                ["name"] = name,
                ["displayname"] = displayName
            };

            if (type.HasValue)
            {
                entity["webresourcetype"] = new OptionSetValue((int)type.Value);
                var map = WebresourceMapper.Instance.Items.FirstOrDefault(i => i.Type == type.Value);
                if (map != null)
                {
                    entity.FormattedValues["webresourcetype"] = map.Label;
                }
            }

            return new Webresource(entity, null, settings) { Synced = false };
        }

        private static int RunDiff(Settings settings, CliExecutionContext context, ICliInteraction ui, CancellationToken ct)
        {
            var loaded = LoadAndCompare(settings, context, ui, emitList: false, ct: ct);
            if (loaded == null) return ct.IsCancellationRequested ? 130 : 1;

            var changed = loaded.Items.Where(i => i.Differs).ToList();
            if (changed.Count == 0)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Count = 0, Diffs = Array.Empty<object>() });
                else ui.WriteNotice(CliNoticeSeverity.Info, "No linked local files differ from Dataverse.");
                return 0;
            }

            if (context.IsJsonOutput)
            {
                ui.WriteObject(new
                {
                    Count = changed.Count,
                    Diffs = changed.Select(i => new
                    {
                        i.Resource.Name,
                        i.LocalPath,
                        EnvironmentText = i.Resource.StringContent ?? string.Empty,
                        LocalText = i.LocalText ?? string.Empty
                    })
                });
                return 0;
            }

            foreach (var item in changed)
            {
                ui.WriteDiff(item.Resource.Name, item.Resource.StringContent ?? string.Empty, item.LocalText ?? string.Empty, "environment", "local");
            }
            return 0;
        }

        private static int RunPull(Settings settings, CliExecutionContext context, ICliInteraction ui, CancellationToken ct)
        {
            var folder = !string.IsNullOrWhiteSpace(settings.LastFolderUsed)
                ? settings.LastFolderUsed
                : ui.PromptText("Local root folder to write web resources", ".", required: true);
            Directory.CreateDirectory(folder);
            settings.LastFolderUsed = Path.GetFullPath(folder);

            bool explicitOverwrite;
            try
            {
                explicitOverwrite = context.GetFlag("overwrite");
            }
            catch (ArgumentException ex)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Saved = 0, Error = ex.Message });
                else ui.WriteNotice(CliNoticeSeverity.Error, ex.Message);
                return 2;
            }

            var loaded = LoadAndCompare(settings, context, ui, emitList: false, ct: ct);
            if (loaded == null) return ct.IsCancellationRequested ? 130 : 1;

            var pullable = loaded.Items.Where(i => !i.IsNew && i.Resource.Id != Guid.Empty).ToList();
            if (pullable.Count == 0)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Saved = 0, Files = Array.Empty<object>() });
                else ui.WriteNotice(CliNoticeSeverity.Info, "No web resources found.");
                return 0;
            }

            var selection = ui.SelectMany(
                "Select web resources to pull to local folder",
                "Toggle web resources",
                pullable.Select(i => new CliChoice<ComparedWebResource>
                {
                    Label = i.Resource.Name,
                    Description = i.Status,
                    Value = i,
                    IsSelected = string.IsNullOrWhiteSpace(i.LocalPath) || !File.Exists(i.LocalPath) || (explicitOverwrite && i.Differs)
                }).ToList());

            if (selection.IsCancelled || selection.Values.Count == 0)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { Saved = 0, Cancelled = selection.IsCancelled, Files = Array.Empty<object>() });
                else ui.WriteNotice(CliNoticeSeverity.Info, "No web resources selected.");
                return selection.IsCancelled ? 130 : 0;
            }

            var toSave = selection.Values.ToList();
            var withChanges = toSave.Where(i => i.Differs).ToList();
            if (withChanges.Count > 0 && !explicitOverwrite)
            {
                if (ui.NonInteractive)
                {
                    var names = string.Join(", ", withChanges.Select(i => i.Resource.Name));
                    var msg = $"Refusing to overwrite locally modified file(s) ({names}). Pass --overwrite to replace them.";
                    if (context.IsJsonOutput) ui.WriteObject(new { Saved = 0, Blocked = true, Error = msg });
                    else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                    return 5;
                }

                if (!ui.Confirm(
                    "Overwrite local changes?",
                    $"Overwrite {withChanges.Count} locally modified file(s) with the Dataverse version?",
                    withChanges.Select(i => i.Resource.Name),
                    defaultValue: false))
                {
                    if (context.IsJsonOutput) ui.WriteObject(new { Saved = 0, Cancelled = true });
                    else ui.WriteNotice(CliNoticeSeverity.Warning, "Pull cancelled: local changes preserved.");
                    return 130;
                }
            }

            var savedPaths = new List<Tuple<string, string>>();
            foreach (var item in toSave)
            {
                if (ct.IsCancellationRequested) break;
                var target = !string.IsNullOrWhiteSpace(item.LocalPath)
                    ? item.LocalPath
                    : (PathSafety.CombineInside(settings.LastFolderUsed, item.Resource.Name)
                       ?? throw new InvalidOperationException($"Unsafe web resource path: {item.Resource.Name}"));
                var actual = item.Resource.SaveToDisk(target, context.Service);
                savedPaths.Add(Tuple.Create(item.Resource.Name, actual));
            }

            if (context.IsJsonOutput)
            {
                ui.WriteObject(new { Saved = savedPaths.Count, Cancelled = ct.IsCancellationRequested, Files = savedPaths.Select(p => new { Name = p.Item1, Path = p.Item2 }) });
            }
            else
            {
                ui.WriteNotice(CliNoticeSeverity.Success, $"Saved {savedPaths.Count} web resource(s) under '{settings.LastFolderUsed}'.");
            }
            return ct.IsCancellationRequested ? 130 : 0;
        }

        private static int RunPush(Settings settings, CliExecutionContext context, ICliInteraction ui, CancellationToken ct)
        {
            var envStatus = EnsureDevOrTest(settings, context, ui);
            if (envStatus != 0)
            {
                return envStatus;
            }

            bool buildFlag;
            bool allowRepoBuild;
            try
            {
                buildFlag = context.GetFlag("build");
                allowRepoBuild = context.GetFlag("allow-repo-build");
            }
            catch (ArgumentException ex)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Error = ex.Message });
                else ui.WriteNotice(CliNoticeSeverity.Error, ex.Message);
                return 2;
            }

            var links = settings.GetSharedLinks(out var linksPath);
            var fromLinksFile = !string.IsNullOrWhiteSpace(links?.BuildCommand);
            var buildCmd = fromLinksFile ? links.BuildCommand : settings.BuildCommand;
            var hasExplicitBuild = context.Options.ContainsKey("build");
            if (!string.IsNullOrWhiteSpace(buildCmd))
            {
                var shouldBuild = hasExplicitBuild
                    ? buildFlag
                    : (!ui.NonInteractive && !ui.AutoConfirm && ui.Confirm("Run build command?", $"Run '{buildCmd}' before pushing web resources?", defaultValue: false));

                if (shouldBuild)
                {
                    if (fromLinksFile && !string.IsNullOrWhiteSpace(linksPath))
                    {
                        var fullLinksPath = Path.GetFullPath(linksPath);
                        var allowKey = $"{fullLinksPath}|{buildCmd}";
                        var isTrusted = settings.AllowedBuildCommands.Contains(allowKey) || allowRepoBuild;
                        if (!isTrusted)
                        {
                            if (ui.NonInteractive || ui.AutoConfirm)
                            {
                                var msg = $"Untrusted repo build command '{buildCmd}' in '{fullLinksPath}'. Approve interactively or pass --allow-repo-build.";
                                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Blocked = true, Error = msg });
                                else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                                return 5;
                            }

                            if (!ui.Confirm(
                                "Build command from repo",
                                $"'{fullLinksPath}' asks to run this command before pushes:\n{buildCmd}\nAllow it only if you trust this repository?",
                                defaultValue: false))
                            {
                                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Cancelled = true });
                                else ui.WriteNotice(CliNoticeSeverity.Warning, "Build command declined. Push aborted.");
                                return 130;
                            }

                            settings.AllowedBuildCommands.RemoveAll(k => k.StartsWith(fullLinksPath + "|", StringComparison.OrdinalIgnoreCase));
                            settings.AllowedBuildCommands.Add(allowKey);
                            try { settings.Save(context.ConnectionDetail?.ConnectionId.ToString()); } catch (Exception) { }
                        }
                    }

                    var buildFolder = fromLinksFile && !string.IsNullOrWhiteSpace(linksPath)
                        ? Path.GetDirectoryName(Path.GetFullPath(linksPath))
                        : (!string.IsNullOrWhiteSpace(settings.BuildFolder) ? settings.BuildFolder : (settings.LastFolderUsed ?? "."));
                    ui.ReportProgress("Running build command...", 10);
                    var build = BuildRunner.Run(buildCmd, buildFolder);
                    if (!build.Succeeded)
                    {
                        if (context.IsJsonOutput)
                        {
                            ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 1, BuildFailed = true, build.ExitCode, BuildOutput = build.Output });
                        }
                        else
                        {
                            ui.WritePanel("Build output", build.Output);
                            ui.WriteNotice(CliNoticeSeverity.Error, $"Build failed with exit code {build.ExitCode}. Push aborted.");
                        }
                        return 1;
                    }
                }
            }

            var loaded = LoadAndCompare(settings, context, ui, emitList: false, ct: ct);
            if (loaded == null) return ct.IsCancellationRequested ? 130 : 1;

            var changed = loaded.Items.Where(i => i.Differs).ToList();
            if (changed.Count == 0)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Message = "No changed or new local web resources to push." });
                else ui.WriteNotice(CliNoticeSeverity.Info, "No changed or new local web resources to push.");
                return 0;
            }

            var selection = ui.SelectMany(
                "Select modified or new web resources to push & publish",
                "Toggle web resources",
                changed.Select(i => new CliChoice<ComparedWebResource>
                {
                    Label = i.Resource.Name,
                    Description = $"{i.Status} - {i.LocalPath}",
                    Value = i,
                    IsSelected = true
                }).ToList());

            if (selection.IsCancelled || selection.Values.Count == 0)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Cancelled = selection.IsCancelled, Selected = 0 });
                else ui.WriteNotice(CliNoticeSeverity.Info, "No web resources selected.");
                return selection.IsCancelled ? 130 : 0;
            }

            var selected = selection.Values.ToList();
            var envName = context.GetSafeEnvironmentName();

            if (!settings.ForceResourceUpdate)
            {
                var conflicts = FindRemoteConflicts(selected.Select(s => s.Resource), context.Service);
                if (conflicts.Count > 0)
                {
                    if (!ui.ConfirmWithText(
                        "Overwrite changes made by someone else?",
                        $"{conflicts.Count} web resource(s) changed on {envName} since load. Type the environment name to overwrite:",
                        envName,
                        conflicts.Select(c => c.Name)))
                    {
                        if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Cancelled = true, Reason = "Server conflict detected." });
                        else ui.WriteNotice(CliNoticeSeverity.Warning, "Push aborted: server changes detected.");
                        return 130;
                    }
                }
            }

            if (!ui.ConfirmList("Confirm Push & Publish", $"Push & publish {selected.Count} web resource(s) to {envName}:", selected.Select(i => i.IsNew ? $"{i.Resource.Name} (New)" : i.Resource.Name)))
            {
                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Cancelled = true });
                return 130;
            }

            if (ct.IsCancellationRequested)
            {
                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Cancelled = true });
                return 130;
            }

            foreach (var item in selected)
            {
                item.Resource.ReplaceContent(item.LocalContentBase64);
            }

            var solutionUnique = loaded.Solution.Id == Guid.Empty ? null : loaded.Solution.UniqueName;
            var result = EnvironmentPusher.Push(
                selected.Select(s => s.Resource),
                context.Service,
                publish: true,
                solutionUniqueName: solutionUnique,
                extensionlessNames: settings.SyncMatchingJsFilesAsExtensionless,
                progress: msg => ui.ReportProgress(msg));

            if (context.IsJsonOutput)
            {
                ui.WriteObject(new
                {
                    CreatedCount = result.Created.Count,
                    UpdatedCount = result.Updated.Count,
                    FailedCount = result.Failed.Count,
                    result.Created,
                    result.Updated,
                    result.Failed
                });
            }
            else
            {
                ui.WriteNotice(
                    result.Failed.Count == 0 ? CliNoticeSeverity.Success : CliNoticeSeverity.Warning,
                    $"Updated: {result.Updated.Count}, Created: {result.Created.Count}, Failed: {result.Failed.Count}.");
                foreach (var fail in result.Failed)
                {
                    ui.WriteNotice(CliNoticeSeverity.Error, fail);
                }
            }

            return result.Failed.Count > 0 ? 1 : 0;
        }

        private static List<Webresource> FindRemoteConflicts(IEnumerable<Webresource> resources, IOrganizationService service)
        {
            var conflicts = new List<Webresource>();
            foreach (var resource in resources.Where(r => r.Id != Guid.Empty && !string.IsNullOrEmpty(r.RecordRowVersion)))
            {
                var server = service.Retrieve("webresource", resource.Id, new ColumnSet("content"));
                if (server == null
                    || string.IsNullOrEmpty(server.RowVersion)
                    || !long.TryParse(server.RowVersion, out var serverVersion)
                    || !long.TryParse(resource.RecordRowVersion, out var openedVersion)
                    || serverVersion <= openedVersion)
                {
                    continue;
                }

                var serverContent = server.GetAttributeValue<string>("content");
                if (resource.OrganizationContent != null && resource.OrganizationContent == serverContent)
                {
                    continue;
                }

                conflicts.Add(resource);
            }
            return conflicts;
        }

        private static int EnsureDevOrTest(Settings settings, CliExecutionContext context, ICliInteraction ui)
        {
            var url = context.ConnectionDetail?.WebApplicationUrl ?? context.ConnectionDetail?.OriginalUrl;
            var name = context.GetSafeEnvironmentName();
            if (string.IsNullOrWhiteSpace(url))
            {
                var msg = $"The address of '{name}' is unknown, so it cannot be confirmed as dev/test.";
                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Blocked = true, Reason = msg });
                else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                return 5;
            }

            var known = settings.GetEnvironmentType(url);
            if (known != null)
            {
                if (!known.IsDevOrTest)
                {
                    var msg = $"{name} is a production environment: direct pushes are blocked.";
                    if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Blocked = true, Reason = msg });
                    else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                    return 5;
                }
                return 0;
            }

            if (context.ConnectionDetail?.EnvironmentText?.IndexOf("prod", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var msg = $"{name} appears to be production: direct pushes are blocked.";
                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Blocked = true, Reason = msg });
                else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                return 5;
            }

            var envTypeArg = context.GetOption("env-type");
            bool isDev;
            if (!string.IsNullOrWhiteSpace(envTypeArg))
            {
                if (string.Equals(envTypeArg, "dev", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(envTypeArg, "test", StringComparison.OrdinalIgnoreCase))
                {
                    isDev = true;
                }
                else if (string.Equals(envTypeArg, "prod", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(envTypeArg, "production", StringComparison.OrdinalIgnoreCase))
                {
                    isDev = false;
                }
                else
                {
                    var msg = $"Invalid --env-type '{envTypeArg}'. Use 'dev' or 'prod'.";
                    if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Error = msg });
                    else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                    return 2;
                }
            }
            else if (ui.NonInteractive)
            {
                var msg = $"Environment '{name}' is not classified yet. Re-run interactively or pass --env-type dev.";
                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Blocked = true, Reason = msg });
                else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                return 5;
            }
            else
            {
                var pick = ui.SelectOne(
                    "Confirm environment type",
                    $"Is '{name}' a development or test environment?",
                    new[]
                    {
                        new CliChoice<bool> { Label = "Development or Test (allow pushing web resources)", Value = true },
                        new CliChoice<bool> { Label = "Production (block direct pushes)", Value = false }
                    });
                if (pick.IsCancelled)
                {
                    if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Cancelled = true });
                    return 130;
                }
                isDev = pick.Value;
            }

            settings.SetEnvironmentType(url, name, isDev);
            try { settings.Save(context.ConnectionDetail?.ConnectionId.ToString()); } catch (Exception) { }

            if (!isDev)
            {
                var msg = $"{name} is marked production: direct pushes are blocked.";
                if (context.IsJsonOutput) ui.WriteObject(new { CreatedCount = 0, UpdatedCount = 0, FailedCount = 0, Blocked = true, Reason = msg });
                else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                return 5;
            }

            return 0;
        }

        private static SolutionChoice PickSolution(IOrganizationService service, CliExecutionContext context, ICliInteraction ui, bool allowAll)
        {
            var query = new QueryExpression("solution") { ColumnSet = Solution.Columns };
            query.Criteria.AddCondition("isvisible", ConditionOperator.Equal, true);
            query.AddOrder("friendlyname", OrderType.Ascending);

            var solutions = service.RetrieveMultiple(query).Entities.Select(e => new SolutionChoice
            {
                Id = e.GetAttributeValue<Guid?>("solutionid") ?? e.Id,
                FriendlyName = e.GetAttributeValue<string>("friendlyname"),
                UniqueName = e.GetAttributeValue<string>("uniquename")
            }).ToList();

            if (allowAll)
            {
                solutions.Insert(0, new SolutionChoice { Id = Guid.Empty, FriendlyName = "All web resources", UniqueName = "all" });
            }

            var requested = context.GetOption("solution", "s");
            if (!string.IsNullOrWhiteSpace(requested))
            {
                var found = solutions.FirstOrDefault(s =>
                    string.Equals(s.UniqueName, requested, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(s.FriendlyName, requested, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(s.Id.ToString(), requested, StringComparison.OrdinalIgnoreCase));
                if (found != null) return found;
                var msg = $"Solution '{requested}' was not found.";
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = msg });
                else ui.WriteNotice(CliNoticeSeverity.Error, msg);
                return null;
            }

            if (ui.NonInteractive)
            {
                const string err = "Specify --solution / -s (or 'all') when running non-interactively.";
                if (context.IsJsonOutput) ui.WriteObject(new { Success = false, Error = err });
                else ui.WriteNotice(CliNoticeSeverity.Error, err);
                return null;
            }

            var pick = ui.SelectOne(
                "Choose solution",
                "Select solution",
                solutions.Select(s => new CliChoice<SolutionChoice>
                {
                    Label = s.FriendlyName,
                    Description = s.UniqueName,
                    Value = s
                }).ToList());
            return pick.IsCancelled ? null : pick.Value;
        }

        private static void ApplyPathOptions(CliExecutionContext context, Settings settings)
        {
            var folder = context.GetOption("folder", "f");
            if (!string.IsNullOrWhiteSpace(folder))
            {
                settings.LastFolderUsed = Path.GetFullPath(folder);
            }

            var links = context.GetOption("links", "l");
            if (!string.IsNullOrWhiteSpace(links))
            {
                ApplyPathInput(links, settings);
            }
        }

        private static void ApplyPathInput(string path, Settings settings)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            var full = Path.GetFullPath(path);
            if (Directory.Exists(full))
            {
                settings.LastFolderUsed = full;
                var candidate = Path.Combine(full, SharedLinksFile.DefaultFileName);
                if (File.Exists(candidate))
                {
                    settings.SharedLinksFile = candidate;
                }
            }
            else
            {
                settings.SharedLinksFile = full;
                var dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) settings.LastFolderUsed = dir;
            }
        }
    }
}
