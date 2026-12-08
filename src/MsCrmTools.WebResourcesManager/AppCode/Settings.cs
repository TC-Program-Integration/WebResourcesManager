using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.ComponentModel;
using System.Drawing.Design;
using System.IO;
using System.Windows.Forms.Design;
using WeifenLuo.WinFormsUI.Docking;
using XrmToolBox.Extensibility;

namespace MscrmTools.WebresourcesManager.AppCode
{
    public class Settings
    {
        //private static Settings instance;

        //private Settings()
        //{
        //}

        //public static Settings Instance
        //{
        //    get
        //    {
        //        if (instance == null)
        //        {
        //            if (!SettingsManager.Instance.TryLoad(typeof(Settings), out instance))
        //            {
        //                instance = new Settings();
        //            }
        //        }

        //        if (instance.PendingUpdatesDockState == DockState.Unknown)
        //            instance.PendingUpdatesDockState = DockState.DockLeftAutoHide;

        //        if (instance.PropertiesDockState == DockState.Unknown)
        //            instance.PropertiesDockState = DockState.DockRightAutoHide;

        //        if (instance.SettingsDockState == DockState.Unknown)
        //            instance.SettingsDockState = DockState.DockRightAutoHide;

        //        if (instance.TreeviewDockState == DockState.Unknown)
        //            instance.TreeviewDockState = DockState.DockLeft;

        //        return instance;
        //    }
        //}

        [Category("Local Sync Settings")]
        [DisplayName("Add missing extension")]
        [Description("Add missing extension when saving webresource to local file")]
        public bool AddMissingExtensionOnDiskWrite { get; set; }

        [Category("Post events Settings")]
        [DisplayName("After publish command")]
        [Description("Command to execute after a webresource is published. You can use {FilePath} tag to get webresource location")]
        public string AfterPublishCommand { get; set; }

        [Category("Post events Settings")]
        [DisplayName("After update command")]
        [Description("Command to execute after a webresource is updated on connected organization. You can use {FilePath} tag to get webresource location")]
        public string AfterUpdateCommand { get; set; }

        [Category("Miscellaneous Settings")]
        [DisplayName("Auto save when leaving")]
        [Description("TBD")]
        public bool AutoSaveWhenLeaving { get; set; }

        [Category("Compare Settings")]
        [DisplayName("Tool arguments")]
        [Description("Arguments to use with the tool specified")]
        public string CompareToolArgs { get; set; }

        [Category("Compare Settings")]
        [DisplayName("Tool path")]
        [Description("Path of the tool to use to compare content")]
        [Editor(typeof(FileNameEditor), typeof(UITypeEditor))]
        public string CompareToolPath { get; set; }

        [Category("Display Settings")]
        [DisplayName("Display search bar on top")]
        [Description("Specify where the search bar is displayed in webresources explorer")]
        public bool DisplayExplorerSearchBarOnTop { get; set; }

        [Category("Loading Settings")]
        [DisplayName("Customization prefix blacklist")]
        [Description("List customization prefix that won't be loaded. Comma separated (example:adx_,msdyn_)\n\n")]
        public string ExcludedPrefixes { get; set; } = "msdyn_,adx_,cc_MscrmControls";

        [Category("Display Settings")]
        [DisplayName("Expand webresources treeview")]
        [Description("Specifiy to expand all treeview nodes when loading webresources")]
        public bool ExpandAllOnLoadingResources { get; set; }

        [Category("Miscellaneous Settings")]
        [DisplayName("Force webresource update")]
        [Description("If false, a more recent version is searched on the connected organization. If so, you will be prompted before updating this webresource.")]
        public bool ForceResourceUpdate { get; set; }

        [Browsable(false)]
        public List<FileBinding> FileBindings { get; set; } = new List<FileBinding>();

        [Browsable(false)]
        public List<FolderBinding> FolderBindings { get; set; } = new List<FolderBinding>();

        [Browsable(false)]
        public List<RecentSolution> RecentSolutions { get; set; } = new List<RecentSolution>();

        [Category("Local Sync Settings")]
        [DisplayName("Watch linked files")]
        [Description("Refresh a web resource as soon as its linked local file changes on disk. Web resources with unsaved edits in the tool are never refreshed automatically.")]
        public bool WatchLinkedFiles { get; set; } = true;

        [Category("Local Sync Settings")]
        [DisplayName("Push watched files automatically")]
        [Description("When a watched local file changes, also update and publish its web resource on the connected organization")]
        public bool AutoPushWatchedFiles { get; set; }

        [Category("Build and Push")]
        [DisplayName("Build command")]
        [Description("Command run before Push changes, for example npm run build. Push stops if it fails. A links file in your repo can set its own build command, which is used instead.")]
        public string BuildCommand { get; set; }

        [Category("Build and Push")]
        [DisplayName("Build folder")]
        [Description("Folder the build command runs in, usually the root of your repo. Empty: the folder of the links file, if any.")]
        [Editor(typeof(FolderNameEditor), typeof(UITypeEditor))]
        public string BuildFolder { get; set; }

        [Category("Build and Push")]
        [DisplayName("Editor command")]
        [Description("Command used by Open in editor, followed by the file path. Empty: open the file with Notepad.")]
        public string EditorCommand { get; set; } = "code";

        [Category("Build and Push")]
        [DisplayName("Open the form after push")]
        [Description("After a script is pushed, open in the browser the form you chose for it with 'Open a form using this script'")]
        public bool OpenFormAfterPush { get; set; } = true;

        [Category("Build and Push")]
        [DisplayName("Links file")]
        [Description("File in your repo that stores the links between web resources and local files, with paths relative to it, so teammates get the same links. Set it with Link local files > Use a links file.")]
        [Editor(typeof(FileNameEditor), typeof(UITypeEditor))]
        public string SharedLinksFile { get; set; }

        [Browsable(false)]
        public List<ScriptForm> ScriptForms { get; set; } = new List<ScriptForm>();

        [Category("Build and Push")]
        [DisplayName("Environment types")]
        [Description("Environments you were asked about when pushing to another environment. Pushing there is allowed only to development and test environments; remove one to be asked again.")]
        public List<EnvironmentType> EnvironmentTypes { get; set; } = new List<EnvironmentType>();

        /// <summary>The type recorded for an environment, or null when the user wasn't asked yet</summary>
        public EnvironmentType GetEnvironmentType(string webApplicationUrl)
        {
            var key = EnvironmentType.Normalize(webApplicationUrl);
            return EnvironmentTypes.FirstOrDefault(t => EnvironmentType.Normalize(t.Url) == key);
        }

        /// <summary>
        /// Records whether an environment, identified by its URL, is development or test
        /// </summary>
        public void SetEnvironmentType(string webApplicationUrl, string name, bool isDevOrTest)
        {
            var key = EnvironmentType.Normalize(webApplicationUrl);
            EnvironmentTypes.RemoveAll(t => EnvironmentType.Normalize(t.Url) == key);
            EnvironmentTypes.Add(new EnvironmentType { Url = key, Name = name, IsDevOrTest = isDevOrTest });
        }

        /// <summary>
        /// Build commands of links files the user agreed to run, as "links file path|command":
        /// a command that comes from a repo runs only once the user saw and allowed it
        /// </summary>
        [Browsable(false)]
        public List<string> AllowedBuildCommands { get; set; } = new List<string>();

        [Browsable(false)] public bool LastFilterByLcid { get; set; }

        [Browsable(false)] public bool LastLoadAllWebresources { get; set; }

        [Browsable(false)] public Guid LastSolutionId { get; set; }

        [Browsable(false)] public string LastSolutionName { get; set; }

        [Browsable(false)] public List<int> LastTypesToLoad { get; set; } = new List<int>();

        [Category("Loading Settings")]
        [DisplayName("Reopen last solution")]
        [Description("When the tool opens, load the web resources of the solution you last loaded on this connection")]
        public bool ReopenLastSolution { get; set; } = true;

        [Category("Local Files")]
        [DisplayName("Ignored Files")]
        [Description("Files to ignore and not display an error for loading from disk")]
        [Editor(@"System.Windows.Forms.Design.StringCollectionEditor,System.Design, Version=2.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a", typeof(UITypeEditor))]
        [TypeConverter(typeof(ListConverter))]
        public List<string> IgnoredLocalFiles { get; set; } = new List<string>();

        [Category("Loading Settings")]
        [DisplayName("Customization prefix whitelist")]
        [Description("List customization prefix that will be loaded. Comma separated (example:adx_,msdyn_)")]
        public string IncludedPrefixes { get; set; }

        [Category("Local Sync Settings")]
        [DisplayName("Local folder for webresources")]
        [Description("Location of the folder used to save/load webresources")]
        [Editor(typeof(FolderNameEditor), typeof(UITypeEditor))]
        public string LastFolderUsed { get; set; }

        [Category("Loading Settings")]
        [DisplayName("Lazy loading of webresources")]
        [Description("Determines if a web resource content should be loaded when you open it first time or during loading of the web resources tree")]
        public bool LazyLoadingOfWebResources { get; set; } = false;

        [Category("Loading Settings")]
        [DisplayName("Load managed webresources")]
        [Description("Defines if managed webresources must be loaded")]
        public bool LoadManaged { get; set; } = false;

        [Category("Loading Settings")]
        [DisplayName("Load only resources with valid extension")]
        [Description("Check the extension of a webresource name and load it only if valid")]
        public bool LoadOnlyValidExtensions { get; set; } = false;

        [Category("Loading Settings")]
        [DisplayName("Load Hidden system webresources")]
        [Description("Specify wether to load system webresources that are normaly hidden. Only works when loading webresources without specifying a solution to load")]
        public bool LoadSystemHiddenResources { get; set; }

        [Category("Local Sync Settings")]
        [DisplayName("Local files out of date on load")]
        [Description("Treats local files as out of date when they are initially loaded.  Setting to false will only track future changes.")]
        public bool LocalFilesOutOfDateOnLoad { get; set; } = true;

        [Browsable(false)]
        public bool ObfuscateJavascript { get; set; }

        [Browsable(false)] public DockState PendingUpdatesDockState { get; set; } = DockState.DockBottom;

        [Browsable(false)] public DockState PropertiesDockState { get; set; } = DockState.DockRight;

        [Category("Miscellaneous Settings")]
        [DisplayName("Push TypeScript files")]
        [Description("Specify wether to push map and ts files if existing on disk")]
        public bool PushTsMapFiles { get; set; }

        [Browsable(false)]
        public bool RemoveCssComments { get; set; }

        [Category("Local Sync Settings")]
        [DisplayName("Save content on local files")]
        [Description("Only available for webresources loaded from disk or saved to disk")]
        public bool SaveOnDisk { get; set; }

        [Browsable(false)] public DockState SettingsDockState { get; set; } = DockState.DockRightAutoHide;

        [Category("Local Sync Settings")]
        [DisplayName("Sync matching files as extensionless")]
        [Description("CRM doesn't enforce adding an extension to a webresource.  If there is a local file \"new_a\" and another \"new_a.js\", \"new_a.js\" will be pushed as \"new_a\"")]
        public bool SyncMatchingJsFilesAsExtensionless { get; set; } = true;

        private ObservableCollection<string> ignoredFiles;
        [Category("Pending Updates Settings")]
        [DisplayName("Ignored Files")]
        [Description("Semicolon-separated list of files to not display in the Pending Updates dialog. Use wildcard * as desired.")]
        [Editor(@"System.Windows.Forms.Design.StringCollectionEditor,System.Design, Version=2.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a", typeof(UITypeEditor))]
        [TypeConverter(typeof(ListConverter))]
        public ObservableCollection<string> IgnoredFiles
        {
            get => ignoredFiles;
            set
            {
                if (ignoredFiles != value)
                {
                    if (ignoredFiles != null)
                    {
                        ignoredFiles.CollectionChanged -= onIgnoredFilesChanged;
                    }

                    ignoredFiles = value;

                    if (ignoredFiles != null)
                    {
                        ignoredFiles.CollectionChanged += onIgnoredFilesChanged;
                    }
                }
            }
        }
        [Browsable(false)] public DockState TreeviewDockState { get; set; } = DockState.DockLeft;

        public event EventHandler SettingChangedCustom;

        public Settings()
        {
            this.IgnoredFiles = new ObservableCollection<string>();
        }

        /// <summary>
        /// When true, Load and Save don't touch XrmToolBox's settings store. The mono checks set it so that
        /// their runs never read or write the user's settings. Stays false in the plugin.
        /// </summary>
        public static bool KeepInMemory { get; set; }

        public static Settings Load(string name = null)
        {
            if (KeepInMemory || !SettingsManager.Instance.TryLoad(typeof(Settings), out Settings instance, name))
            {
                instance = new Settings();
            }

            if (instance.PendingUpdatesDockState == DockState.Unknown)
                instance.PendingUpdatesDockState = DockState.DockBottom;

            if (instance.PropertiesDockState == DockState.Unknown)
                instance.PropertiesDockState = DockState.DockRight;

            if (instance.SettingsDockState == DockState.Unknown)
                instance.SettingsDockState = DockState.DockRightAutoHide;

            if (instance.TreeviewDockState == DockState.Unknown)
                instance.TreeviewDockState = DockState.DockLeft;

            return instance;
        }

        private SharedLinksFile sharedLinks;
        private bool sharedLinksChanged;
        private string sharedLinksLoadedPath;
        private DateTime sharedLinksLoadedTime;

        /// <summary>
        /// Returns the configured local binding path even when missing on disk, or null if not linked
        /// </summary>
        public string GetConfiguredFileBinding(string webresourceName)
        {
            if (string.IsNullOrEmpty(webresourceName)) return null;

            var own = FileBindings.FirstOrDefault(b => string.Equals(b.WebresourceName, webresourceName, StringComparison.OrdinalIgnoreCase))?.FilePath;
            var links = GetSharedLinks(out var linksFilePath);
            var shared = AppCode.SharedLinksFile.ToFullPath(linksFilePath, links?.GetFile(webresourceName));
            return !string.IsNullOrEmpty(own) && File.Exists(own)
                ? own
                : (!string.IsNullOrEmpty(shared) && File.Exists(shared) ? shared : (shared ?? own));
        }

        /// <summary>
        /// Local file of a web resource: the one linked on this machine, or else the one of the links file of the repo
        /// </summary>
        public string GetFileBinding(string webresourceName)
        {
            if (string.IsNullOrEmpty(webresourceName)) return null;

            var own = FileBindings.FirstOrDefault(b => string.Equals(b.WebresourceName, webresourceName, StringComparison.OrdinalIgnoreCase))?.FilePath;
            if (!string.IsNullOrEmpty(own) && File.Exists(own)) return own;

            var links = GetSharedLinks(out var linksFilePath);
            var shared = AppCode.SharedLinksFile.ToFullPath(linksFilePath, links?.GetFile(webresourceName));
            return !string.IsNullOrEmpty(shared) && File.Exists(shared) ? shared : own;
        }

        public string GetFolderBinding(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;

            var own = FolderBindings.FirstOrDefault(b => string.Equals(b.ResourcePath, resourcePath, StringComparison.OrdinalIgnoreCase))?.FolderPath;
            if (!string.IsNullOrEmpty(own) && Directory.Exists(own)) return own;

            var links = GetSharedLinks(out var linksFilePath);
            var shared = AppCode.SharedLinksFile.ToFullPath(linksFilePath, links?.GetFolder(resourcePath));
            return !string.IsNullOrEmpty(shared) && Directory.Exists(shared) ? shared : own;
        }

        /// <summary>The links file of the repo, read again when it changed on disk (after a pull), or null when there is none</summary>
        public SharedLinksFile GetSharedLinks(out string path)
        {
            path = null;
            if (string.IsNullOrWhiteSpace(SharedLinksFile) || !File.Exists(SharedLinksFile))
            {
                return null;
            }

            path = SharedLinksFile;
            try
            {
                var writeTime = File.GetLastWriteTimeUtc(path);
                if (sharedLinks == null || !sharedLinksChanged && (sharedLinksLoadedPath != path || sharedLinksLoadedTime != writeTime))
                {
                    sharedLinks = AppCode.SharedLinksFile.Load(path);
                    sharedLinksLoadedPath = path;
                    sharedLinksLoadedTime = writeTime;
                }
            }
            catch
            {
                // Unreadable (e.g. a merge conflict in it): the links of this machine still work
                if (sharedLinks == null || sharedLinksLoadedPath != path) return null;
            }

            return sharedLinks;
        }

        /// <summary>Uses a links file of the repo, creating it with the links of this machine when it doesn't exist</summary>
        public void UseSharedLinksFile(string path, IEnumerable<string> openWebresourceNames)
        {
            SharedLinksFile = path;
            sharedLinks = null;
            sharedLinksChanged = false;

            var links = File.Exists(path) ? GetSharedLinks(out _) : new SharedLinksFile();
            if (links == null) throw new InvalidDataException($"{path} is not a links file");

            // Share the links of the open web resources and the folder links that aren't in the file yet
            foreach (var name in openWebresourceNames ?? Enumerable.Empty<string>())
            {
                var own = FileBindings.FirstOrDefault(b => string.Equals(b.WebresourceName, name, StringComparison.OrdinalIgnoreCase))?.FilePath;
                if (!string.IsNullOrEmpty(own) && links.GetFile(name) == null && File.Exists(own)
                    && IsUnder(own, Path.GetDirectoryName(Path.GetFullPath(path))))
                {
                    links.SetFile(name, AppCode.SharedLinksFile.ToRelativePath(path, own));
                }
            }
            foreach (var folder in FolderBindings.Where(f => links.GetFolder(f.ResourcePath) == null && Directory.Exists(f.FolderPath)
                                                             && IsUnder(f.FolderPath, Path.GetDirectoryName(Path.GetFullPath(path)))))
            {
                links.SetFolder(folder.ResourcePath, AppCode.SharedLinksFile.ToRelativePath(path, folder.FolderPath));
            }

            sharedLinks = links;
            sharedLinksLoadedPath = path;
            sharedLinksChanged = true;
            SaveSharedLinks();
        }

        /// <summary>
        /// True when path is the folder itself or inside it
        /// </summary>
        private static bool IsUnder(string path, string folder)
        {
            var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Writes the links file of the repo when links changed</summary>
        public void SaveSharedLinks()
        {
            if (!sharedLinksChanged || sharedLinks == null || string.IsNullOrWhiteSpace(SharedLinksFile)) return;

            sharedLinks.Save(SharedLinksFile);
            sharedLinksChanged = false;
            sharedLinksLoadedPath = SharedLinksFile;
            sharedLinksLoadedTime = File.GetLastWriteTimeUtc(SharedLinksFile);
        }

        /// <summary>
        /// Mirrors a link change into the links file of the repo, for files inside the repo only.
        /// The file is written later, by <see cref="SaveSharedLinks"/>
        /// </summary>
        private void SetSharedLink(bool folder, string name, string fullPath)
        {
            var links = GetSharedLinks(out var linksFilePath);
            if (links == null) return;

            // Only files of the repo are shared: a copy saved elsewhere stays a link of this machine
            if (!string.IsNullOrEmpty(fullPath) && !IsUnder(fullPath, Path.GetDirectoryName(Path.GetFullPath(linksFilePath)))) return;

            var relative = string.IsNullOrEmpty(fullPath) ? null : AppCode.SharedLinksFile.ToRelativePath(linksFilePath, fullPath);
            var current = folder ? links.GetFolder(name) : links.GetFile(name);
            if (string.Equals(current, relative, StringComparison.Ordinal)) return;

            if (folder) links.SetFolder(name, relative);
            else links.SetFile(name, relative);
            sharedLinksChanged = true;
        }

        /// <summary>
        /// Remembers the local folder of a web resource folder (and shares it in the links file); null removes it
        /// </summary>
        public void SetFolderBinding(string resourcePath, string folderPath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return;

            SetSharedLink(true, resourcePath, folderPath);

            FolderBindings.RemoveAll(b => string.Equals(b.ResourcePath, resourcePath, StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrEmpty(folderPath))
            {
                FolderBindings.Add(new FolderBinding { ResourcePath = resourcePath, FolderPath = folderPath });
            }
        }

        /// <summary>
        /// Remembers the local file of a web resource (and shares it in the links file); null removes it
        /// </summary>
        public void SetFileBinding(string webresourceName, string filePath)
        {
            if (string.IsNullOrEmpty(webresourceName)) return;

            SetSharedLink(false, webresourceName, filePath);
            FileBindings.RemoveAll(b => string.Equals(b.WebresourceName, webresourceName, StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrEmpty(filePath))
            {
                FileBindings.Add(new FileBinding { WebresourceName = webresourceName, FilePath = filePath });
            }
        }

        public void Save(string name = null)
        {
            for (var i = 0; i < IgnoredLocalFiles.Count; i++)
            {
                IgnoredLocalFiles[i] = IgnoredLocalFiles[i].Trim();
            }

            try
            {
                SaveSharedLinks();
            }
            catch
            {
                // Read-only or locked links file: the links are still saved for this machine
            }

            if (KeepInMemory) return;

            SettingsManager.Instance.Save(GetType(), this, name);
        }

        private void onIgnoredFilesChanged(object sender, EventArgs e)
        {
            this.SettingChangedCustom?.Invoke(this, new EventArgs());
        }
    }

    /// <summary>
    /// Local folder linked to a web resource folder, on this computer
    /// </summary>
    public class FolderBinding
    {
        public string FolderPath { get; set; }
        public string ResourcePath { get; set; }
    }

    /// <summary>
    /// A solution opened recently, listed in the Open menu and on the start page
    /// </summary>
    public class RecentSolution
    {
        public bool FilterByLcid { get; set; }
        public Guid Id { get; set; }
        public bool LoadAllWebresources { get; set; }
        public string Name { get; set; }
        public List<int> TypesToLoad { get; set; } = new List<int>();
    }

    /// <summary>Whether an environment is one the team pushes to directly (development or test)</summary>
    public class EnvironmentType
    {
        [DisplayName("Development or test")]
        public bool IsDevOrTest { get; set; }

        public string Name { get; set; }

        public string Url { get; set; }

        public static string Normalize(string url) => (url ?? string.Empty).Trim().TrimEnd('/').ToLowerInvariant();

        public override string ToString() => $"{Name} ({(IsDevOrTest ? "dev or test" : "production")})";
    }

    /// <summary>The form opened to test a script after it is pushed</summary>
    public class ScriptForm
    {
        public string EntityName { get; set; }
        public Guid FormId { get; set; }
        public string FormName { get; set; }
        public string ScriptName { get; set; }
    }

    /// <summary>
    /// Local file linked to a web resource, on this computer
    /// </summary>
    public class FileBinding
    {
        public string FilePath { get; set; }
        public string WebresourceName { get; set; }
    }
}