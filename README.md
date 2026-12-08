# MsCrmTools.WebResourcesManager

Our feature fork of [MscrmTools/MsCrmTools.WebResourcesManager](https://github.com/MscrmTools/MsCrmTools.WebResourcesManager) (base commit `93e9bf3`): link Dataverse web resources to local files in your repository, edit them in your own editor with live file watching, build before pushing, compare differences, and push safely to dev/test environments or via the XrmToolBox CLI. **Version 2.2026.11.20** (plus CLI workflow and creating new linked web resources on `main`).

**Documentation**: [Web Resources Manager documentation](https://tc-program-integration.github.io/docs/tools/plugins/web-resources-manager/)

## What it does
- **Guided 4-step workflow (`Load → Link files → Review → Push`)**:
  - **Load**: choose a solution, load all web resources across the organization, open a local folder, or reopen a recent solution (remembers the last solution on connect).
  - **Link files**: link web resources to local files on disk (auto-match from a folder or drag-and-drop), save or apply a team-shared `webresources.links.xml` with repo-confined relative paths, inspect watched folders and repo `<BuildCommand>` settings, and view environment safety state.
  - **Review**: clickable summary tiles (`Pending push`, `Linked to disk`, `Unsaved drafts`, `All loaded`) above the docked explorer, pending updates, properties, settings, and editor tabs, plus quick buttons for disk refresh, file links, watch status, and checked actions.
  - **Push**: review pending changes and build hooks, refresh linked files from disk, and open the push confirmation dialog (with conflict detection and dev/test environment safety).
- **Theme toggle and 5 themes**: switch between **Light**, **Dark**, **Midnight**, **Forest**, **Sand**, or **Follow Windows** from the header theme button or **More > Theme**, with dark-mode dialog, tree view, dock panel, and code editor styling plus rounded buttons (`FlatButton` and `XrmTools.UI` v1.4.1).
- **Automatic file watching**: watches linked folders (500 ms debounce), refreshes modified resources, skips unsaved editor drafts, and optionally auto-pushes watched changes.
- **Build before push**: runs a configured build command (with explicit user trust confirmation for repo `<BuildCommand>` entries in `webresources.links.xml`), captures output, and aborts the push if the build fails.
- **Built-in compare & conflict detection**: line-by-line diff viewer (plus optional external compare tool), and 3-way conflict warnings when the server `RowVersion` and content changed since load.
- **Create new linked web resources on push** and map `.json` files to `Data` web resources, with 5,000+ solution component paging.
- **Development and test safety**: pushing to another environment asks once per URL whether it is dev or test and blocks production / `PROD`-labelled environments; paths are confined inside the repo via `PathSafety`, XML DTDs are disabled, `LIKE` wildcards are escaped, and SVG previews guard against `DOCTYPE`.
- **Developer shortcuts**: Open in editor (`code` default), Open a form using this script, searchable Help (`F1`), and **More** (`Load`, `Disk links`, `Checked actions`, `Tools`, `Panes`, `Theme`).

## CLI workflow
Run `xtb run webresources-manager` using the `TC-Program-Integration/XrmToolBox` fork CLI host (omit the subcommand to run `validate` by default, or use the interactive CLI menu):
- `validate` (`--links`/`-l`, default `webresources.links.xml`): offline check that `webresources.links.xml` is valid and all linked files stay inside the repo.
- `list` (alias `scan`, `--links`/`-l`, `--folder`/`-f`, `--solution`/`-s`): list solution web resources and compare against local files, including new local-only entries in `webresources.links.xml`.
- `diff` (alias `compare`, `--links`/`-l`, `--folder`/`-f`, `--solution`/`-s`): show line diffs between Dataverse and local files.
- `pull` (alias `save`, `--links`/`-l`, `--folder`/`-f`, `--solution`/`-s`, `--overwrite`): save selected web resources locally without overwriting locally modified files unless `--overwrite` is set.
- `push` (aliases `publish`, `apply`, `--links`/`-l`, `--folder`/`-f`, `--solution`/`-s`, `--build`, `--allow-repo-build`, `--env-type dev|prod`): optionally build, update existing or create new linked web resources in dev/test, publish, and add created items to the solution.

Supports `--json` output, `--non-interactive`, and `--yes` auto-confirm, with fail-closed guards (exit codes: `0` success, `1` error, `2` invalid command or option, `4` not connected, `5` blocked production/unclassified environment, untrusted repo `BuildCommand` without `--allow-repo-build`, or overwrite refusal, `130` cancelled).

## Get the code

The plugin uses the shared WinForms kit `XrmTools.UI` as a git submodule (`external/XrmTools.UI`). Clone with submodules:

```powershell
git clone --recurse-submodules https://github.com/TC-Program-Integration/WebResourcesManager.git
```

If you already cloned without it: `git submodule update --init --recursive`.

Building also requires `XrmToolBox.Extensibility.dll` from the `TC-Program-Integration/XrmToolBox` fork (resolved from `external\XrmToolBox\...`, a sibling `XrmToolBox` repo next to `XrmTools` (`..\..\..\..\XrmToolBox\...` from `src\MsCrmTools.WebResourcesManager`), or `-p:XrmToolBoxExtensibilityDll=<path>`).

## Build & install

### Install
- **GitHub Releases**: download `WebResourcesManager-v*.zip` from [Releases](https://github.com/TC-Program-Integration/WebResourcesManager/releases), extract all 5 DLLs (`MscrmTools.WebresourcesManager.dll`, `Fizzler.dll`, `Yahoo.Yui.Compressor.dll`, `Svg.dll`, `EcmaScript.NET.dll`) into `%AppData%\MscrmTools\XrmToolBox\Plugins`, run `Unblock-File` if downloaded via browser, and restart XrmToolBox. This fork ships via GitHub Releases rather than publishing under upstream's `MsCrmTools.WebResourcesManager` NuGet ID.
- **Compatibility**: the plugin GUI runs on **standard upstream XrmToolBox** as well as the `TC-Program-Integration/XrmToolBox` fork. Headless and interactive CLI commands (`xtb run webresources-manager`) require the `TC-Program-Integration/XrmToolBox` fork CLI host (`XrmToolBox.Cli.exe`).

### Build
- **Visual Studio**: open `MsCrmTools.WebResourcesManager.sln` and build Release (Release builds attempt `ILMerge` `3.0.41` when present, otherwise copying the unmerged DLLs).
- **.NET SDK**: `dotnet build MsCrmTools.WebResourcesManager.sln -c Release` (`Directory.Build.targets` resolves NuGet refs, clears `PostBuildEvent`, converts `.resx` outputs to classic `.NET Framework .resources` via `XrmToolsClassicResGen`, and auto-deploys Debug builds via `DeployToXrmToolBox` unless `-p:DeployToXrmToolBox=false`).

CI (`.github/workflows/build.yml`) builds without ILMerge and packages the 5 unmerged DLLs for `%AppData%\MscrmTools\XrmToolBox\Plugins`:
`MscrmTools.WebresourcesManager.dll`, `Fizzler.dll`, `Yahoo.Yui.Compressor.dll`, `Svg.dll`, and `EcmaScript.NET.dll` (CLI usage also requires the fork CLI host).

## Checks & developer guide

- **SDK checks (34 checks)**: `dotnet run --project tools/checks/WebResourcesChecks.csproj -c Release` checks classic `.resources`, UTF-8 BOM handling, binary lazy-load, 5,000+ paging/batching, `EnvironmentPusher`, CLI workflow, and creating new linked web resources.
- **Standalone Mono & Windows checks**: see [tools/mono-checks/README.md](tools/mono-checks/README.md) (`FeatureChecks`, `SecurityChecks`, `EnvironmentChecks`, `StressCheck`, and `UiChecks`).
- **Architecture & internals**: see [docs/DEVELOPER-GUIDE.md](docs/DEVELOPER-GUIDE.md).

## License & Attribution

This project is a modified fork of [MscrmTools/MsCrmTools.WebResourcesManager](https://github.com/MscrmTools/MsCrmTools.WebResourcesManager) (originally created by Tanguy Touzard / MscrmTools), modified in 2026 to add the guided 4-step UI, multi-theme support, file links and watching, build-before-push, dev/test environment safety guards, and XrmToolBox CLI workflow support.

Licensed under the **GNU General Public License v3.0** — see [LICENSE](LICENSE).
