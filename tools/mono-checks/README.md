# Mono checks

> **Note:** For the in-repo SDK checks project (34 checks covering classic `.resources`, UTF-8 BOM, binary lazy-load, 5,000+ paging, `EnvironmentPusher`, CLI workflow, and creating new linked web resources), run `dotnet run --project tools/checks/WebResourcesChecks.csproj -c Release`. This folder holds standalone checks that run under both Mono and Windows .NET Framework 4.8.

Small console programs that load the built plugin DLL and check the added features. A fake
`IOrganizationService` stands in for Dataverse. They were written to test on Linux, where XrmToolBox
doesn't run, and they work the same on Windows with .NET Framework (use `csc` instead of `mcs`).

| File | What it checks |
| --- | --- |
| `FeatureChecks.cs` | Links file round trip and teammate lookup, build runner, conflict detection, push to another environment, forms query (21 checks) |
| `SecurityChecks.cs` | Path safety, links file outside the repo or with a DTD, `..` names, Like escaping, allowed build command (9 checks) |
| `EnvironmentChecks.cs` | Dev and test only rule, environment types saved, push dialog refusing production (7 checks); argument: a screenshot path, skipped when ImageMagick `import` is missing |
| `StressCheck.cs` | Toolbar refresh while web resources load on another thread (the "Collection was modified" crash) |
| `UiChecks.cs` | Guided 4-step UI (`pageLoad`, `pageReview`, 4 `StatTile`s, 1000 px `headerBar`/`footerBar` fit, `NoticeStrip`, `ThemeToggleButton`), menu tooltips, and all 5 themes across `MyPluginControl`, `WebresourcesTreeView`, and `DockPanel` (23 checks; compile as `UiChecks.exe` for `InternalsVisibleTo("UiChecks")`). Runs on Windows as well |
| `FeatureScreenshots.cs`, `HelpScreenshots.cs` | Screenshots of the windows (currently reference hidden legacy toolbar fields and do not set `Settings.KeepInMemory = true`); argument: an output folder |

## Running on Windows
The checks also run with .NET Framework 4.8 on Windows, without Mono:

1. Build the solution in Release with `dotnet build MsCrmTools.WebResourcesManager.sln -c Release` (requires `XrmToolBox.Extensibility.dll` from the `TC-Program-Integration/XrmToolBox` fork; `Directory.Build.targets` automatically disables `PostBuildEvent` and emits classic `.resources` via `XrmToolsClassicResGen`).
2. Copy `src\MsCrmTools.WebResourcesManager\bin\Release` to a scratch folder, and copy `XrmToolBox.Extensibility.dll` from the `TC-Program-Integration/XrmToolBox` fork build into that scratch folder (`<Private>False</Private>` keeps it out of `bin\Release`).
3. Compile each check with the SDK's Roslyn `csc.dll` (`dotnet <sdk>\Roslyn\bincore\csc.dll`) against the net48 reference assemblies (`microsoft.netframework.referenceassemblies.net48`, skipping `*Wrapper.dll` and `*Thunk.dll`), the plugin DLL and its dependencies in the scratch folder. Use `/target:exe /platform:anycpu` and write the `.exe` into the scratch folder (`UiChecks.cs` must be compiled as `UiChecks.exe`).
4. Next to each `.exe`, add a `.exe.config` with `assemblyBinding` redirects from older versions to the versions shipped in the scratch folder.
5. Run each `.exe` from the scratch folder. `EnvironmentChecks` takes a screenshot path as argument.

The checks (except the screenshot helpers) set `Settings.KeepInMemory = true`, so they never read or write the user's XrmToolBox settings in `%APPDATA%`. Build commands in the checks use `cmd.exe` on Windows and `sh` elsewhere, the same as `BuildRunner`.

## Run on Linux
Requirements: `mono-complete`, `xvfb` and ImageMagick's `import` (for screenshots).

```sh
cd src/MsCrmTools.WebResourcesManager/bin/Release      # after a Release build (copy XrmToolBox.Extensibility.dll from the fork here too)
Xvfb :99 -screen 0 1280x800x24 &
mcs -out:/tmp/FeatureChecks.exe -r:System.Windows.Forms -r:System.Drawing -r:System.Xml \
    -r:System.Runtime.Serialization -r:System.ServiceModel -r:WeifenLuo.WinFormsUI.Docking.dll \
    -r:MscrmTools.WebresourcesManager.dll -r:Microsoft.Xrm.Sdk.dll -r:Microsoft.Crm.Sdk.Proxy.dll \
    -r:XrmToolBox.Extensibility.dll -r:McTools.Xrm.Connection.dll -r:Svg.dll \
    ../../../tools/mono-checks/FeatureChecks.cs
DISPLAY=:99 MONO_PATH=. mono /tmp/FeatureChecks.exe   # prints PASS/FAIL lines, then ALL PASSED
```

On Linux, the Release build must contain classic `.resources`. Regenerate them with Mono's resource
tools, or the plugin DLL needs `System.Resources.Extensions` to load. On Windows, a normal Visual Studio
build or `dotnet build` with `XrmToolsClassicResGen` is fine.
