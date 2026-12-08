using McTools.Xrm.Connection;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualBasic.CompilerServices;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.AppCode.Args;
using MscrmTools.WebresourcesManager.AppCode.Exceptions;
using MscrmTools.WebresourcesManager.CustomControls;
using MscrmTools.WebresourcesManager.Forms;
using MscrmTools.WebresourcesManager.Forms.Contents;
using MscrmTools.WebresourcesManager.UI.Guided;
using MsCrmTools.WebResourcesManager.Forms;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using WeifenLuo.WinFormsUI.Docking;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;
using XrmTools.UI;

namespace MscrmTools.WebresourcesManager
{
    public partial class MyPluginControl : MultipleConnectionsPluginControlBase, IShortcutReceiver, IGitHubPlugin
    {
        private readonly Dictionary<ToolStripItem, Action<MyPluginControl>> onTvItemClickedMap;
        private FolderNode contextFolderNode;
        private WebresourceNode contextResourceNode;
        private Webresource contextStripResource;
        private ConnectionDetail detail;
        private InvalidFilenamesDialog ifnd;
        private LoadResourcesSettings lastSettings;
        private bool isControlLoaded;
        private bool reopenLastSolutionPending;
        private const int MaxRecentSolutions = 5;
        private readonly LinkedFileWatcher fileWatcher;
        private readonly ToolStripButton tsbWatchStatus;
        private readonly Timer watchListTimer;
        private PendingUpdatesDialog pud;
        private ResourcePropertiesDialog rpd;
        private SettingsDialog sd;
        private Settings settings;
        private WebresourcesTreeView tv;

        #region IGitHubPlugin

        public virtual string RepositoryName => "MsCrmTools.WebResourcesManager";
        public virtual string UserName => "MscrmTools";

        #endregion IGitHubPlugin

        public MyPluginControl()
        {
            InitializeComponent();

            SetTheme();

            tv = new WebresourcesTreeView(this);
            tv.ResourceDisplayRequested += Tv_ResourceDisplayRequested;
            tv.ContextMenuRequested += Tv_ContextMenuRequested;
            tv.ResourceSelected += Tv_ResourceSelected;
            tv.ShowInvalidFilesRequested += Tv_ShowInvalidFilesRequested;
            tv.ShowPendingUpdatesRequested += Tv_ShowPendingUpdatesRequested;

            pud = new PendingUpdatesDialog(this);
            rpd = new ResourcePropertiesDialog();
            sd = new SettingsDialog();
            sd.OnSettingsChanged += (sender, e) =>
            {
                settings.Save(ConnectionDetail?.ConnectionId.ToString());
                RefreshGuidedState();
            };

            // The bottom pane gets 40% of the height, so that its list of changed web resources is visible
            dpMain.DockBottomPortion = 0.4;
            tv.Show(dpMain, DockState.DockLeft);
            pud.Show(dpMain, DockState.DockBottom);
            rpd.Show(dpMain, DockState.DockRight);
            sd.Show(dpMain, DockState.DockRightAutoHide);

            startPageContent = new StartPageContent((action, solution) => Tv_StartActionRequested(this, new StartActionEventArgs(action, solution)));

            noticeBar = new NoticeStrip();
            Controls.Add(noticeBar);
            ArrangeDocking();

            onTvItemClickedMap = InitializeOnTvItemClickedMap();

            tsmiOpenInEditor = new ToolStripMenuItem("Open in your editor") { ToolTipText = "Opens the linked local file with the editor command of the settings (VS Code by default)" };
            cmsWebresourceTreeview.Items.Insert(cmsWebresourceTreeview.Items.IndexOf(tsmiRefreshFileFromDisk) + 1, tsmiOpenInEditor);
            onTvItemClickedMap.Add(tsmiOpenInEditor, c => c.OpenInEditor(c.contextStripResource.FilePath));

            tsmiOpenForm = new ToolStripMenuItem("Open a form using this script...") { ToolTipText = "Opens a form that loads this script, to test it" };
            cmsWebresourceTreeview.Items.Insert(cmsWebresourceTreeview.Items.IndexOf(tsmiOpenInCrm) + 1, tsmiOpenForm);
            onTvItemClickedMap.Add(tsmiOpenForm, c => c.OpenFormForScript(c.contextStripResource));

            // Settings are replaced by the connection's own settings in UpdateConnection. Until then
            // (tool opened without a connection), use the default settings so that closing the tool
            // or loading files from disk doesn't fail on missing settings.
            try
            {
                settings = Settings.Load();
            }
            catch
            {
                settings = new Settings();
            }

            tv.Settings = settings;
            sd.Settings = settings;
            tv.RefreshStartPage();

            fileWatcher = new LinkedFileWatcher(files =>
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    BeginInvoke(new Action(() => OnLinkedFilesChanged(files)));
                }
            });

            // Linked files change in many places (loading, links window, save to disk...):
            // checking the list periodically is simpler and cheap
            watchListTimer = new Timer { Interval = 2000 };
            watchListTimer.Tick += (s, e) =>
            {
                try
                {
                    UpdateWatchedFiles();
                }
                catch (Exception)
                {
                    // Retried on the next tick
                }
            };
            watchListTimer.Start();

            tsbWatchStatus = new ToolStripButton
            {
                Alignment = ToolStripItemAlignment.Right,
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                Text = @"Watch off",
                ToolTipText = @"Shows whether the linked local files are watched for saves. Click for details"
            };
            tsbWatchStatus.Click += (s, e) => ShowWatchDetails();

            // Right-aligned items are laid out from the right: Help ends up last
            var tsbHelp = new ToolStripButton("Help")
            {
                Alignment = ToolStripItemAlignment.Right,
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = "How each feature works (F1)"
            };
            tsbHelp.Click += (s, e) => ShowHelp();
            toolStripMenu.Items.Add(tsbHelp);
            toolStripMenu.Items.Add(new ToolStripSeparator { Alignment = ToolStripItemAlignment.Right });
            toolStripMenu.Items.Add(tsbWatchStatus);
            toolStripMenu.Items.Add(new ToolStripSeparator { Alignment = ToolStripItemAlignment.Right });
            envBadge = new EnvironmentBadge();
            toolStripMenu.Items.Add(envBadge);

            tsmiHelp = new ToolStripMenuItem("Help") { ShortcutKeyDisplayString = "F1", ToolTipText = "How each feature works (F1)" };
            tsddWindow.DropDownItems.Add(new ToolStripSeparator());
            tsddWindow.DropDownItems.Add(tsmiHelp);

            tsbManageFileLinks.DropDownItems.Add(new ToolStripMenuItem("Link local files...", null, (s, e) => ManageFileLinks())
            {
                Font = Theme.Bold,
                ToolTipText = "Open the link window: link each web resource to its local file, or auto-match from a folder"
            });
            tsbManageFileLinks.DropDownItems.Add(new ToolStripSeparator());
            tsmiSaveLinksFile = new ToolStripMenuItem("Save links to a file in your repo...", null, (s, e) => SaveLinksFile())
            {
                ToolTipText = "Writes the links to a file with paths relative to it, so teammates who use it get the same links"
            };
            tsmiUseLinksFile = new ToolStripMenuItem("Use a links file...", null, (s, e) => UseLinksFile())
            {
                ToolTipText = "Links the web resources to the files listed in a links file of your repo"
            };
            tsmiStopLinksFile = new ToolStripMenuItem("Stop using the links file", null, (s, e) => StopUsingLinksFile())
            {
                ToolTipText = "Stop reading the links from the links file; the links you have stay as they are"
            };
            tsbManageFileLinks.DropDownItems.AddRange(new ToolStripItem[] { tsmiSaveLinksFile, tsmiUseLinksFile, tsmiStopLinksFile });
            tsbManageFileLinks.DropDownOpening += (s, e) =>
            {
                var linksFile = settings?.SharedLinksFile;
                var using_ = !string.IsNullOrWhiteSpace(linksFile);
                tsmiStopLinksFile.Visible = using_;
                tsmiStopLinksFile.Text = using_ ? $"Stop using {Path.GetFileName(linksFile)}" : "Stop using the links file";
                tsmiSaveLinksFile.Text = using_ ? $"Links are shared in {Path.GetFileName(linksFile)}" : "Save links to a file in your repo...";
                tsmiSaveLinksFile.Enabled = !using_;
            };

            WebresourcesCache.CollectionChanged += (s, e) =>
            {
                foreach (var resource in e.NewItems?.OfType<Webresource>() ?? Enumerable.Empty<Webresource>())
                {
                    resource.StateChanged += (rs, re) => RequestToolbarUpdate();
                }

                RequestToolbarUpdate();
            };
            InitGuidedUi();
            UpdateToolbarState();
            ArrangeDocking();
        }

        /// <summary>
        /// Keeps the child order that the docking needs: document area first, then the notice bar, then the toolbar on top
        /// </summary>
        private void ArrangeDocking()
        {
            if (headerBar != null)
            {
                ArrangeGuidedDocking();
                return;
            }

            foreach (var control in new Control[] { dpMain, noticeBar, toolStripMenu })
            {
                Controls.SetChildIndex(control, Controls.Count - 1);
            }
        }

        /// <summary>Shows a message in the notice bar above the document area, without a modal box</summary>
        /// <param name="severity">Colour and glyph of the message</param>
        /// <param name="text">Message text</param>
        internal void ShowNotice(Severity severity, string text)
        {
            if (IsDisposed || noticeBar == null) return;

            noticeBar.Show(severity, text);
            ArrangeDocking();
        }

        /// <summary>
        /// Shows the start page while no web resource is loaded, and hides it once some are
        /// </summary>
        /// <param name="hasResources">True when web resources are loaded</param>
        private void UpdateStartPage(bool hasResources)
        {
            if (startPageContent == null || startPageContent.IsDisposed) return;

            if (hasResources)
            {
                if (!startPageContent.IsHidden) startPageContent.Hide();
                return;
            }

            if (startPageContent.IsHidden)
            {
                startPageContent.SetRecent(settings?.RecentSolutions);
                startPageContent.Show(dpMain, DockState.Document);
            }
        }

        private HelpDialog help;
        private StartPageContent startPageContent;
        private NoticeStrip noticeBar;
        private EnvironmentBadge envBadge;
        private ToolStripMenuItem tsmiHelp;
        private ToolStripMenuItem tsmiOpenForm;
        private ToolStripMenuItem tsmiOpenInEditor;
        private ToolStripMenuItem tsmiSaveLinksFile;
        private ToolStripMenuItem tsmiStopLinksFile;
        private ToolStripMenuItem tsmiUseLinksFile;
        private int toolbarUpdatePending;

        /// <summary>
        /// Schedules a toolbar refresh on the UI thread. Web resources are added from a background
        /// thread while loading, so many requests are merged into one refresh
        /// </summary>
        private void RequestToolbarUpdate()
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (System.Threading.Interlocked.Exchange(ref toolbarUpdatePending, 1) == 1) return;

            BeginInvoke(new Action(() =>
            {
                toolbarUpdatePending = 0;
                UpdateToolbarState();
            }));
        }

        /// <summary>
        /// A copy of the loaded web resources that can be enumerated safely: the list is filled
        /// from a background thread while web resources load, which breaks a direct enumeration
        /// </summary>
        internal List<Webresource> GetWebresourcesSnapshot()
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return WebresourcesCache.ToList();
                }
                catch (Exception error) when ((error is InvalidOperationException || error is ArgumentException) && attempt < 10)
                {
                    System.Threading.Thread.Sleep(10);
                }
            }
        }

        /// <summary>Shows how many web resources wait to be pushed and enables the actions that make sense</summary>
        private void UpdateToolbarState()
        {
            if (IsDisposed) return;

            List<Webresource> resources;
            try
            {
                resources = GetWebresourcesSnapshot();
            }
            catch (Exception)
            {
                // Still loading: the next change will refresh the toolbar
                RequestToolbarUpdate();
                return;
            }

            var changes = resources.Count(r => r != null && r.State == WebresourceState.Saved);
            var hasResources = resources.Count > 0;

            tsbPushChanges.Text = changes > 0 ? $@"Push changes ({changes})" : @"Push changes";
            tsbPushChanges.Font = changes > 0 ? Theme.Bold : Theme.Font;
            tsbPushChanges.Enabled = hasResources;
            tsbRefreshAllFromDisk.Enabled = hasResources;
            tsbManageFileLinks.Enabled = hasResources;
            UpdateStartPage(hasResources);
            RefreshGuidedState();
        }

        public ObservableCollection<Webresource> WebresourcesCache { get; set; } = new ObservableCollection<Webresource>();

        public override void ClosingPlugin(PluginCloseInfo info)
        {
            settings.TreeviewDockState = tv.DockState;
            settings.PendingUpdatesDockState = pud.DockState;
            settings.SettingsDockState = sd.DockState;
            settings.PropertiesDockState = rpd.DockState;

            settings.Save(ConnectionDetail?.ConnectionId.ToString());

            if (!info.Cancel)
            {
                watchListTimer.Stop();
                fileWatcher.Dispose();
            }

            base.ClosingPlugin(info);
        }

        public void Export(bool toCsv)
        {
            var separator = toCsv ? "," : "\t";
            var selectedWebresources = WebresourcesCache.Where(r => r.Node.Checked).ToList();
            if (selectedWebresources.Any())
            {
                var sb = new StringBuilder();
                foreach (var resource in selectedWebresources)
                {
                    sb.AppendLine(
                        $"{resource.Name}{separator}{resource.FormattedType}{separator}{resource.DisplayName}{separator}{resource.Description}");
                }

                try
                {
                    if (toCsv)
                    {
                        using (var sfd = new SaveFileDialog { Filter = @"CSV file (*.csv)|*.csv" })
                        {
                            if (sfd.ShowDialog(this) == DialogResult.OK)
                            {
                                using (var fileStream = new FileStream(sfd.FileName, FileMode.OpenOrCreate))
                                using (var writer = new StreamWriter(fileStream, Encoding.Default))
                                {
                                    writer.WriteLine(sb.ToString());
                                }
                            }
                        }
                    }
                    else
                    {
                        Clipboard.SetText(sb.ToString());
                    }
                }
                catch (Exception e)
                {
                    ShowNotice(Severity.Danger, $@"An error occured while exporting webresources: {e.Message}");
                }
            }
        }

        public void ShowSettings()
        {
            if (sd.IsDisposed)
            {
                sd = new SettingsDialog();
            }

            sd.ShowDocked();
        }

        public override void UpdateConnection(IOrganizationService newService, ConnectionDetail detail, string actionName, object parameter)
        {
            // Another environment to push to: the web resources stay on the main connection
            if (actionName == "AdditionalOrganization")
            {
                base.UpdateConnection(newService, detail, actionName, parameter);
                return;
            }

            tv.Service = newService;
            tv.OrganizationMajorVersion = detail.OrganizationMajorVersion;

            try
            {
                if (!SettingsManager.Instance.TryLoad(GetType(), out settings, detail.ConnectionId.ToString()))
                {
                    settings = new Settings();
                }
            }
            catch
            {
                settings = new Settings();
            }

            tv.Show(dpMain, settings.TreeviewDockState);
            pud.Show(dpMain, settings.PendingUpdatesDockState);
            rpd.Show(dpMain, settings.PropertiesDockState);
            sd.Show(dpMain, settings.SettingsDockState);

            tv.Settings = settings;
            sd.Settings = settings;
            tv.RefreshStartPage();
            envBadge.Set(detail.ConnectionName ?? detail.OrganizationFriendlyName, settings.GetEnvironmentType(detail.WebApplicationUrl)?.IsDevOrTest);
            UpdateToolbarState();

            if (detail.OrganizationMajorVersion < 8 || detail.OrganizationMajorVersion == 8 && detail.OrganizationMinorVersion < 2)
            {
                Webresource.Columns.Columns.Remove("dependencyxml");
                Webresource.LazyLoadingColumns.Columns.Remove("dependencyxml");
            }
            else
            {
                if (!Webresource.Columns.Columns.Contains("dependencyxml")) Webresource.Columns.Columns.Add("dependencyxml");
                if (!Webresource.LazyLoadingColumns.Columns.Contains("dependencyxml")) Webresource.LazyLoadingColumns.Columns.Add("dependencyxml");
            }

            base.UpdateConnection(newService, detail, actionName, parameter);

            // Reopen the last solution when the tool opens, but never replace web resources
            // already loaded (for example when switching connection with work in progress)
            reopenLastSolutionPending = settings.ReopenLastSolution
                && settings.LastSolutionId != Guid.Empty
                && (settings.LastLoadAllWebresources || settings.LastTypesToLoad.Count > 0)
                && WebresourcesCache.Count == 0
                && string.IsNullOrEmpty(actionName);
            ReopenLastSolutionIfPending();
        }

        //public void ShowContentNotUpdated()
        //{
        //    Invoke(new Action(() =>
        //    {
        //        var message = @"Whereas update action succeeded, it seems that the content of the webresource did not change on the database. This might be due to a temporary problem on the target organization";
        //        MessageBox.Show(this, message, @"Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        //    }));
        //}
        internal void DisplayWaitingForUpdatePanel()
        {
            tv.DisplayWaitingForUpdatePanel();
        }

        internal int GetOrgMajorVersion()
        {
            return ConnectionDetail?.OrganizationMajorVersion ?? 0;
        }

        private static void AddExistingFile(MyPluginControl plugin)
        {
            using (var ofd = new OpenFileDialog { Multiselect = true, Title = @"Select file(s) to add as webresource(s)" })
            {
                if (ofd.ShowDialog(plugin.ParentForm) == DialogResult.OK)
                {
                    var invalidFileNames = new List<string>();
                    plugin.tv.AddFilesAsNodes(plugin.contextFolderNode, ofd.FileNames.ToList(), invalidFileNames);
                    plugin.ShowInvalidFiles(invalidFileNames);
                }
            }
        }

        private static void AddNewFolder(MyPluginControl plugin)
        {
            using (var newFolderDialog = new NewFolderDialog(plugin.ConnectionDetail?.OrganizationMajorVersion ?? -1))
            {
                if (newFolderDialog.ShowDialog(plugin) == DialogResult.OK)
                {
                    plugin.tv.AddSingleFolder(plugin.contextFolderNode, newFolderDialog.FolderName);
                }
            }
        }

        private static void OpenInBrowser(MyPluginControl plugin)
        {
            if (plugin.contextStripResource.Id == Guid.Empty)
            {
                plugin.ShowNotice(Severity.Warn, @"This web resource is not on the organization yet: push it first.");
                return;
            }

            Process.Start($"{plugin.ConnectionDetail.WebApplicationUrl}/main.aspx?id={plugin.contextStripResource.Id}&etc=9333&pagetype=webresourceedit");
        }

        private static void RefreshFileFromDisk(MyPluginControl plugin)
        {
            if (string.IsNullOrEmpty(plugin.contextStripResource.FilePath))
            {
                var extension = System.IO.Path.GetExtension(plugin.contextStripResource.Name);
                using (var ofd = new OpenFileDialog
                {
                    Title = $@"Local file for {plugin.contextStripResource.Name}",
                    FileName = System.IO.Path.GetFileName(plugin.contextStripResource.Name),
                    Filter = string.IsNullOrEmpty(extension) ? @"All files (*.*)|*.*" : $@"{extension} files|*{extension}|All files (*.*)|*.*"
                })
                {
                    if (ofd.ShowDialog(plugin) != DialogResult.OK) return;

                    plugin.contextStripResource.FilePath = ofd.FileName;
                    plugin.settings.Save(plugin.ConnectionDetail?.ConnectionId.ToString());
                    (plugin.contextStripResource.Node as WebresourceNode)?.UpdateLinkMarker();
                }
            }

            plugin.contextStripResource.RefreshFromDisk();
        }

        private static void RenameWebResource(MyPluginControl plugin)
        {
            using (var renameDialog = new RenameWebResourceDialog(plugin.contextStripResource.Name, plugin.ConnectionDetail?.OrganizationMajorVersion ?? -1))
            {
                if (renameDialog.ShowDialog(plugin) == DialogResult.OK)
                {
                    if (plugin.contextStripResource.Name != renameDialog.WebResourceName)
                    {
                        if (plugin.contextStripResource.Id == Guid.Empty)
                        {
                            plugin.contextStripResource.Name = renameDialog.WebResourceName;
                            plugin.contextStripResource.Rename(plugin.contextStripResource.Node, renameDialog.WebResourceName);
                        }
                        else
                        {
                            plugin.ExecuteMethod(plugin.RenameWebresource, renameDialog.WebResourceName);
                        }
                    }
                }
            }
        }

        private static void SetDependencyXml(MyPluginControl plugin)
        {
            using (var dialog = new DependencyDialog(plugin.contextStripResource, plugin))
            {
                {
                    if (dialog.ShowDialog(plugin) == DialogResult.OK)
                    {
                        plugin.contextStripResource.DependencyXml = dialog.UpdatedDependencyXml;
                    }
                }
            }
        }

        private static void ShowProperties(MyPluginControl plugin)
        {
            if (plugin.rpd.IsDisposed)
            {
                plugin.rpd = new ResourcePropertiesDialog();
            }

            plugin.rpd.Resource = plugin.contextStripResource;
            plugin.rpd.ShowDocked();
        }

        private void CloseOpenedContents()
        {
            var toClose = dpMain.Contents.OfType<BaseContentForm>().ToList();
            for (var i = 0; i < toClose.Count; i++)
            {
                toClose[i].Close();
                toClose[i].Dispose();
            }
        }

        private void cmsTabs_ItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            if (e.ClickedItem == cmsTabsCloseThis)
            {
                var content = dpMain.ActiveContent as BaseContentForm;
                if (content != null)
                {
                    content.Close();
                    content.Dispose();
                }
                (dpMain.ActiveContent as BaseContentForm)?.Close();
            }
            else if (e.ClickedItem == cmsTabsCloseExceptThis)
            {
                var currentContent = dpMain.ActiveContent as BaseContentForm;
                var list = dpMain.Contents.OfType<BaseContentForm>().Where(bcf => bcf != currentContent).ToList();
                foreach (var content in list)
                {
                    if (content != currentContent)
                    {
                        content.Close();
                        content.Dispose();
                    }
                }
            }
            else if (e.ClickedItem == cmsTabsCloseAll)
            {
                var list = dpMain.Contents.OfType<BaseContentForm>().ToList();
                foreach (var content in list)
                {
                    content.Close();
                    content.Dispose();
                }
            }
        }

        private void cmsWebresourceTreeview_ItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            try
            {
                if (e.ClickedItem != tsmiAddNewResource)
                {
                    cmsWebresourceTreeview.Hide();
                }

                if (onTvItemClickedMap.TryGetValue(e.ClickedItem, out var action))
                {
                    action(this);
                }
            }
            catch (Exception error)
            {
                ShowNotice(Severity.Danger, error.Message);
            }
        }

        private void DeleteWebresource(Webresource resource)
        {
            if (DialogResult.Yes == MessageBox.Show(this,
                    @"This webresource will be deleted from the organization if it exists.

Are you sure you want to delete this webresource?",
                    @"Question",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question))
            {
                WorkAsync(new WorkAsyncInfo
                {
                    Message = @"Deleting webresource...",
                    AsyncArgument = resource,
                    Work = (bw, e) =>
                    {
                        ((Webresource)e.Argument).Delete(Service);
                        WebresourcesCache.Remove((Webresource)e.Argument);
                    },
                    PostWorkCallBack = e =>
                    {
                        if (e.Error != null)
                        {
                            ShowNotice(Severity.Danger, $@"An error occured while deleting the webresource: {e.Error.Message}");
                        }
                        else
                        {
                            resource.Node.Remove();
                        }
                    }
                });
            }
        }

        private void DisplayContent(Webresource resource)
        {
            if (resource == null) return;

            var existingContent = dpMain.Contents.OfType<BaseContentForm>().FirstOrDefault(c => c.Resource == resource);
            if (existingContent != null)
            {
                existingContent.Show(dpMain, existingContent.DockState);
                return;
            }

            if (!resource.IsLoaded)
            {
                LazyLoadWebResource(resource);
            }
            else
            {
                DisplayContentForm(resource);
            }
        }

        private void DisplayContentForm(Webresource resource)
        {
            BaseContentForm content = null;

            switch (resource.Type)
            {
                case (int)WebresourceType.Gif:
                case (int)WebresourceType.Jpg:
                case (int)WebresourceType.Png:
                case (int)WebresourceType.Vector:
                    {
                        content = new ImageContentForm(this, resource);
                    }
                    break;

                case (int)WebresourceType.Resx:
                    {
                        content = new ResxContentForm(this, resource);
                    }
                    break;

                case (int)WebresourceType.Data:
                case (int)WebresourceType.Xsl:
                case (int)WebresourceType.Css:
                case (int)WebresourceType.Script:
                case (int)WebresourceType.WebPage:
                    {
                        content = new CodeEditorForm(this, resource);
                    }
                    break;

                case (int)WebresourceType.Ico:
                case (int)WebresourceType.Silverlight:
                    {
                        ShowNotice(Severity.Warn, @"No visualization available for this webresource type");
                    }
                    break;
            }

            if (content != null)
            {
                content.Settings = settings;
                content.TabPageContextMenuStrip = cmsTabs;
                content.Show(dpMain, DockState.Document);
            }
        }

        private void DisplayContextMenuStripItems(bool visible, Webresource wr = null)
        {
            foreach (ToolStripItem item in cmsWebresourceTreeview.Items)
            {
                item.Visible = visible;
            }

            // SVG
            if (wr?.Type == 11)
            {
                tsmiSetTableIcon.Visible = visible && !string.IsNullOrEmpty(wr.Name) && wr.Synced;
                tsmiAddEventToForm.Visible = false;
            }
            // Script
            else if (wr?.Type == 3)
            {
                tsmiAddEventToForm.Visible = visible && !string.IsNullOrEmpty(wr.Name) && wr.Synced;
                tsmiSetTableIcon.Visible = false;
            }
            else
            {
                tsmiSetTableIcon.Visible = false;
                tsmiAddEventToForm.Visible = false;
            }

            tsmiAddNewFolder.Visible = !visible;
            tsmiAddExistingFile.Visible = !visible;
            tsmiAddNewResource.Visible = !visible;
            tsmiCollapse.Visible = !visible;
            tsmiExpand.Visible = !visible;
            tsmiUpdateFolderFromDisk.Visible = !visible;

            tssFolder1.Visible = !visible;
            tssFolder2.Visible = !visible;

            tsmiSetDependencies.Visible = visible && ConnectionDetail?.OrganizationMajorVersion >= 9;

            tsmiOpenInEditor.Visible = visible && !string.IsNullOrEmpty(wr?.FilePath);
            tsmiOpenForm.Visible = visible && wr?.Type == 3 && wr.Id != Guid.Empty;

            if (wr != null)
            {
                // The same item links the web resource to a file, or reads the linked file again
                tsmiRefreshFileFromDisk.Text = string.IsNullOrEmpty(wr.FilePath) ? @"Link to a local file..." : @"Refresh from local file";
            }
        }

        private void FindActiveLayer()
        {
            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Searching an active layer for {contextStripResource.Name}...",
                Work = (bw, evt) =>
                {
                    var query = new QueryExpression("msdyn_componentlayer")
                    {
                        NoLock = true,
                        ColumnSet = new ColumnSet(true),
                        Criteria = new FilterExpression
                        {
                            Conditions =
                        {
                                    new ConditionExpression("msdyn_solutioncomponentname",ConditionOperator.Equal,"WebResource"),
                                    new ConditionExpression("msdyn_componentid",ConditionOperator.Equal, contextStripResource.Id),
                                    new ConditionExpression("msdyn_solutionname",ConditionOperator.Equal, "Active"),
                        }
                        }
                    };

                    var result = Service.RetrieveMultiple(query);

                    evt.Result = result;
                },
                PostWorkCallBack = evt =>
                {
                    if (evt.Error != null)
                    {
                        ShowNotice(Severity.Danger, $@"An error occured while searching for an active layer: {evt.Error.Message}");
                        return;
                    }

                    var result = (EntityCollection)evt.Result;

                    if (result.Entities.Count == 0)
                    {
                        ShowNotice(Severity.Good, "No active layer has been found for this web resource. You are all good!");
                        return;
                    }

                    var dr = MessageBox.Show(this, "An active layer has been found!\n\nWould you like to remove it?", "Active layer found!", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (dr == DialogResult.Yes)
                    {
                        WorkAsync(new WorkAsyncInfo
                        {
                            Message = $"Removing active layer for {contextStripResource.Name}...",
                            Work = (bw2, evt2) =>
                            {
                                var request = new OrganizationRequest("RemoveActiveCustomizations");
                                request.Parameters["SolutionComponentName"] = result.Entities.First().GetAttributeValue<string>("msdyn_solutioncomponentname");
                                request.Parameters["ComponentId"] = result.Entities.First().GetAttributeValue<Guid>("msdyn_componentid");

                                Service.Execute(request);

                                Invoke(new Action(() =>
                                {
                                    contextStripResource.GetLatestVersion();
                                }));
                            },
                            PostWorkCallBack = evt2 =>
                            {
                                if (evt.Error != null)
                                {
                                    ShowNotice(Severity.Danger, $@"An error occured while removing the active layer: {evt.Error.Message}");
                                    return;
                                }
                            }
                        });
                    }
                }
            });
        }

        private void FindUnusedResources()
        {
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Starting analysis...",
                Work = (bw, e) =>
                {
                    var unusedWebResources = new List<Webresource>();
                    int i = 1;
                    foreach (var resource in WebresourcesCache)
                    {
                        bw.ReportProgress(i * 100 / WebresourcesCache.Count, "Analyzing web resource " + resource.Name + "...");

                        if (!resource.HasDependencies(Service))
                        {
                            unusedWebResources.Add(resource);
                        }
                        i++;
                    }

                    e.Result = unusedWebResources;
                },
                ProgressChanged = e =>
                    {
                        SetWorkingMessage($"{e.ProgressPercentage}% - {e.UserState}");
                    },
                PostWorkCallBack = e =>
                {
                    using (var dialog = new UnusedWebResourcesListDialog((List<Webresource>)e.Result, Service))
                    {
                        dialog.ShowDialog(this);
                    }
                }
            });
        }

        private Dictionary<ToolStripItem, Action<MyPluginControl>> InitializeOnTvItemClickedMap()
        {
            return new Dictionary<ToolStripItem, Action<MyPluginControl>>
            {
                // CRM
                {tsmiUpdate, (c) => c.UpdateResources() },
                {tsmiUpdatePublish, (c) => c.UpdateResources(true) },
                {tsmiUpdatePublishAdd, (c) => c.UpdateResources(true, true) },
                {tsmiFindActiveLayer, (c) => c.FindActiveLayer() },

                // File
                {tsmiRefreshFileFromDisk, RefreshFileFromDisk },
                {tsmiUpdateFolderFromDisk, UpdateFolderFromDisk },

                // Window
                {tsmiProperties, ShowProperties },

                // Tools
                {tsmiSetDependencies, SetDependencyXml },

                // TreeViewNode Right Click Menu
                {tsmiRenameWebresource, RenameWebResource },
                {tsmiGetLatest, (c) => c.contextStripResource.GetLatestVersion() },
                {tsmiCompareWithServer, (c) => c.CompareWithServer(c.contextStripResource) },
                {tsmiDelete, (c) => c.ExecuteMethod(c.DeleteWebresource, c.contextStripResource) },
                {tsmiOpenInCrm, OpenInBrowser },
                {tsmiCopyNameToClipboard, (c) => Clipboard.SetData(DataFormats.StringFormat, c.contextStripResource.Name) },

                // TreeViewNode Folder Right Click Menu
                {tsmiAddExistingFile, AddExistingFile },
                {tsmiNewCss, (c) => c.tv.AddNewWebresource(c.contextFolderNode, WebresourceType.Css) },
                {tsmiNewData, (c) => c.tv.AddNewWebresource(c.contextFolderNode, WebresourceType.Data) },
                {tsmiNewHtml, (c) => c.tv.AddNewWebresource(c.contextFolderNode, WebresourceType.WebPage) },
                {tsmiNewResx, (c) => c.tv.AddNewWebresource(c.contextFolderNode, WebresourceType.Resx) },
                {tsmiNewScript, (c) => c.tv.AddNewWebresource(c.contextFolderNode, WebresourceType.Script) },
                {tsmiNewXsl, (c) => c.tv.AddNewWebresource(c.contextFolderNode, WebresourceType.Xsl) },
                {tsmiAddNewFolder, AddNewFolder },
                {tsmiCollapse, (c) => c.contextFolderNode.Collapse(false) },
                {tsmiExpand, (c) => c.contextFolderNode.ExpandAll() },
                {tsmiDuplicate, (c)=> c.tv.DuplicateWebresource(c.contextResourceNode) },
                {tsmiSetTableIcon, (c) =>
                {
                    using(var dlg = new UpdateEntityImageDialog(Service, c.contextStripResource.Name))
                    {
                    dlg.ShowDialog(this);
                    }
                }},
                {
                    tsmiAddEventToForm, (c) =>
                    {
                        using(var dlg = new CreateEventDialog(c.contextStripResource.Name,Service)){
                        dlg.ShowDialog(this);
                        }
                    }
                }
            };
        }

        private void LazyLoadWebResource(Webresource resource)
        {
            WorkAsync(
                new WorkAsyncInfo("Loading web resource...", e =>
                {
                    resource.LazyLoadWebResource(Service);
                })
                {
                    PostWorkCallBack = e =>
                    {
                        DisplayContentForm(resource);
                    }
                });
        }

        private void MyPluginControl_Load(object sender, EventArgs e)
        {
            isControlLoaded = true;
            ReopenLastSolutionIfPending();
        }

        /// <summary>
        /// Reopens the last solution once the connection is ready, when the setting is on
        /// </summary>
        private void ReopenLastSolutionIfPending()
        {
            if (!reopenLastSolutionPending || !isControlLoaded || Service == null) return;

            reopenLastSolutionPending = false;

            OpenSolution(new RecentSolution
            {
                Id = settings.LastSolutionId,
                Name = settings.LastSolutionName,
                LoadAllWebresources = settings.LastLoadAllWebresources,
                FilterByLcid = settings.LastFilterByLcid,
                TypesToLoad = new List<int>(settings.LastTypesToLoad)
            });
        }

        /// <summary>Loads the web resources of a solution with the options used last time</summary>
        private void OpenSolution(RecentSolution solution)
        {
            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Opening solution {solution.Name}...",
                Work = (bw, e) =>
                {
                    e.Result = Service.Retrieve("solution", solution.Id, Solution.Columns);
                },
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        // Most likely the solution was deleted: forget it rather than failing every time
                        if (settings.LastSolutionId == solution.Id)
                        {
                            settings.LastSolutionId = Guid.Empty;
                        }
                        settings.RecentSolutions.RemoveAll(r => r.Id == solution.Id);
                        settings.Save(ConnectionDetail?.ConnectionId.ToString());

                        ShowNotice(Severity.Warn, $@"The solution {solution.Name} could not be opened: {e.Error.Message}");
                        return;
                    }

                    lastSettings = new LoadResourcesSettings
                    {
                        Solution = (Entity)e.Result,
                        LoadAllWebresources = solution.LoadAllWebresources,
                        FilterByLcid = solution.FilterByLcid,
                        TypesToload = new List<int>(solution.TypesToLoad ?? new List<int>())
                    };

                    LoadWebresources(lastSettings);
                }
            });
        }

        /// <summary>
        /// Saves what was opened, to reopen it next time and list it in Recent solutions
        /// </summary>
        private void RememberLastSolution(LoadResourcesSettings loadSettings)
        {
            if (loadSettings.Solution != null)
            {
                settings.LastSolutionId = loadSettings.Solution.Id;
                settings.LastSolutionName = loadSettings.Solution.GetAttributeValue<string>("friendlyname");
                settings.LastLoadAllWebresources = loadSettings.LoadAllWebresources;
                settings.LastFilterByLcid = loadSettings.FilterByLcid;
                settings.LastTypesToLoad = new List<int>(loadSettings.TypesToload ?? new List<int>());

                settings.RecentSolutions.RemoveAll(r => r.Id == settings.LastSolutionId);
                settings.RecentSolutions.Insert(0, new RecentSolution
                {
                    Id = settings.LastSolutionId,
                    Name = settings.LastSolutionName,
                    LoadAllWebresources = settings.LastLoadAllWebresources,
                    FilterByLcid = settings.LastFilterByLcid,
                    TypesToLoad = new List<int>(settings.LastTypesToLoad)
                });

                if (settings.RecentSolutions.Count > MaxRecentSolutions)
                {
                    settings.RecentSolutions.RemoveRange(MaxRecentSolutions, settings.RecentSolutions.Count - MaxRecentSolutions);
                }
            }
            else
            {
                // Loaded without a solution: don't reopen an older solution next time
                settings.LastSolutionId = Guid.Empty;
                settings.LastSolutionName = null;
            }

            settings.Save(ConnectionDetail?.ConnectionId.ToString());
        }

        /// <summary>
        /// Rebuilds the recent solutions of the Open menu each time it opens
        /// </summary>
        private void tsddCrmMenu_DropDownOpening(object sender, EventArgs e)
        {
            // Recent solutions are listed directly in the menu, under their header
            foreach (var item in tsddCrmMenu.DropDownItems.OfType<ToolStripItem>().Where(i => i.Tag is RecentSolution).ToList())
            {
                tsddCrmMenu.DropDownItems.Remove(item);
            }

            var index = tsddCrmMenu.DropDownItems.IndexOf(tsmiRecentSolutions) + 1;
            foreach (var solution in settings.RecentSolutions)
            {
                tsddCrmMenu.DropDownItems.Insert(index++, new ToolStripMenuItem(solution.Name) { Tag = solution, Padding = new Padding(12, 0, 0, 0) });
            }

            tsmiRecentSolutions.Visible = settings.RecentSolutions.Count > 0;
            tssOpen2.Visible = settings.RecentSolutions.Count > 0;
        }

        /// <summary>Opens a recent solution, after confirming that unsaved edits can be lost</summary>
        internal void OpenRecentSolution(RecentSolution solution)
        {
            if (!ConfirmDiscardDrafts()) return;

            ExecuteMethod(OpenSolution, solution);
        }

        /// <summary>
        /// Asks before replacing open web resources that have unsaved edits; true to go on
        /// </summary>
        private bool ConfirmDiscardDrafts()
        {
            return !WebresourcesCache.Any(r => r.State == WebresourceState.Draft)
                   || MessageBox.Show(this, @"Some web resources have unsaved edits that will be lost. Continue anyway?",
                       @"Question", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        private void RenameWebresource(string newName)
        {
            WorkAsync(new WorkAsyncInfo
            {
                Message = @"Renaming webresource...",
                AsyncArgument = newName,
                Work = (bw, e) =>
                {
                    contextStripResource.Rename(e.Argument.ToString());
                },
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        ShowNotice(Severity.Danger, $@"An error occured while renaming the webresource: {e.Error.Message}");
                    }
                }
            });
        }

        private void SetTheme()
        {
            if (Theme.Current == ThemeKind.System && XrmToolBox.Options.Instance.Theme != null)
            {
                switch (XrmToolBox.Options.Instance.Theme)
                {
                    case "Light theme":
                        Theme.DarkOverride = false;
                        break;
                    case "Dark theme":
                        Theme.DarkOverride = true;
                        break;
                }
            }

            ApplyDockPanelTheme();
        }

        private void ApplyDockPanelTheme()
        {
            if (dpMain == null || dpMain.IsDisposed)
            {
                return;
            }

            var wantBlue = !Theme.IsDark && Theme.Current == ThemeKind.System
                && string.Equals(XrmToolBox.Options.Instance.Theme, "Blue theme", StringComparison.Ordinal);
            var alreadyApplied = Theme.IsDark
                ? dpMain.Theme is VS2015DarkTheme
                : wantBlue
                    ? dpMain.Theme is VS2015BlueTheme
                    : dpMain.Theme is VS2015LightTheme;

            if (alreadyApplied)
            {
                dpMain.DockBackColor = UI.Guided.Look.Page;
                return;
            }

            ThemeBase dockTheme = Theme.IsDark
                ? (ThemeBase)new VS2015DarkTheme()
                : wantBlue
                    ? (ThemeBase)new VS2015BlueTheme()
                    : new VS2015LightTheme();

            if (dpMain.Panes.Count == 0 && dpMain.FloatWindows.Count == 0)
            {
                dpMain.Theme = dockTheme;
                dpMain.DockBackColor = UI.Guided.Look.Page;
                return;
            }

            var active = dpMain.ActiveContent as WeifenLuo.WinFormsUI.Docking.DockContent;
            var open = dpMain.Contents
                .OfType<WeifenLuo.WinFormsUI.Docking.DockContent>()
                .Select(dc => new
                {
                    Content = dc,
                    State = dc.DockState != DockState.Unknown && dc.DockState != DockState.Hidden ? dc.DockState : dc.VisibleState,
                    Hidden = dc.IsHidden
                })
                .ToList();

            dpMain.SuspendLayout(true);
            try
            {
                foreach (var entry in open)
                {
                    entry.Content.DockPanel = null;
                }

                dpMain.Theme = dockTheme;
                dpMain.DockBackColor = UI.Guided.Look.Page;

                foreach (var entry in open)
                {
                    if (entry.State == DockState.Unknown || entry.State == DockState.Hidden)
                    {
                        continue;
                    }

                    entry.Content.Show(dpMain, entry.State);
                    if (entry.Hidden)
                    {
                        entry.Content.Hide();
                    }
                }

                if (active != null && !active.IsDisposed && !active.IsHidden)
                {
                    active.Show(dpMain);
                }
            }
            finally
            {
                dpMain.ResumeLayout(true, true);
            }
        }

        private void ShowInvalidFiles(List<string> invalidFileNames)
        {
            if (invalidFileNames.Any())
            {
                if (ifnd?.DockPanel == null || ifnd.IsDisposed)
                {
                    ifnd = new InvalidFilenamesDialog { DockPanel = dpMain };
                }

                ifnd.InvalidFiles = invalidFileNames;
                ifnd.ShowDocked(DockState.DockBottom);
            }
        }

        private void tsddTools_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            if (e.ClickedItem == findWebresourcesWithoutDependenciesToolStripMenuItem)
            {
                if (WebresourcesCache.Count == 0)
                {
                    ShowNotice(Severity.Warn, @"Open web resources from the organization first.");
                    return;
                }

                ExecuteMethod(FindUnusedResources);
            }
            else if (e.ClickedItem == toCSVToolStripMenuItem)
            {
                Export(true);
            }
            else if (e.ClickedItem == toClipboardToolStripMenuItem)
            {
                Export(false);
            }
        }

        private void tsddWindow_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            if (e.ClickedItem == tsmiWebresourcesExplorer)
            {
                tv.ShowDocked();
            }
            else if (e.ClickedItem == tsmiPendingUpdates)
            {
                pud.ShowDocked();
            }
            else if (e.ClickedItem == tsmiMainProperties)
            {
                rpd.ShowDocked();
            }
            else if (e.ClickedItem == tsmiSettings)
            {
                sd.ShowDocked();
            }
            else if (e.ClickedItem == tsmiHelp)
            {
                ShowHelp();
            }
        }

        /// <summary>Opens the Help tab next to the opened web resources, or in a popup when on another step</summary>
        internal void ShowHelp(string topic = null)
        {
            if (currentStep == StepReview)
            {
                if (help == null || help.IsDisposed)
                {
                    help = new HelpDialog();
                }

                help.Show(dpMain, DockState.Document);
                help.SelectTopic(topic);
                return;
            }

            using (var dlg = new Form
            {
                Text = @"Help",
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(Look.Px(920), Look.Px(620)),
                MinimumSize = new Size(Look.Px(620), Look.Px(400)),
                ShowIcon = false,
                ShowInTaskbar = false,
                AutoScaleMode = AutoScaleMode.None,
                BackColor = Look.Page,
                ForeColor = Look.Ink
            })
            {
                var h = new HelpDialog { TopLevel = false, FormBorderStyle = FormBorderStyle.None, Dock = DockStyle.Fill };
                dlg.Controls.Add(h);
                h.Show();
                h.SelectTopic(topic);
                dlg.ShowDialog(this);
            }
        }

        private void Tv_ContextMenuRequested(object sender, NodeSelectedEventArgs e)
        {
            if (e.Node is FolderNode fn)
            {
                DisplayContextMenuStripItems(false);
                tsmiUpdateFolderFromDisk.Text = string.IsNullOrEmpty(fn.FolderPath) ? @"Link to a local folder..." : @"Refresh from local folder";

                tsmiCollapse.Enabled = e.Node.IsExpanded;
                tsmiExpand.Enabled = !e.Node.IsExpanded;

                contextFolderNode = fn;
            }
            else if (e.Node is WebresourceNode wn)
            {
                DisplayContextMenuStripItems(true, wn.Resource);
                contextStripResource = wn.Resource;

                contextResourceNode = wn;
            }

            cmsWebresourceTreeview.Tag = e.Node;
            cmsWebresourceTreeview.Show(tv, new Point(e.Location.X, e.Location.Y + 20));
        }

        private void Tv_ResourceDisplayRequested(object sender, ResourceEventArgs e)
        {
            rpd.Resource = e.Resource;
            DisplayContent(e.Resource);
        }

        private void Tv_ResourceSelected(object sender, ResourceEventArgs e)
        {
            if (rpd == null)
            {
                rpd = new ResourcePropertiesDialog();
            }

            rpd.Resource = e.Resource;
        }

        private void Tv_ShowInvalidFilesRequested(object sender, InvalidFilesEventArgs e)
        {
            ShowInvalidFiles(e.InvalidFilesList);
        }

        private void Tv_ShowPendingUpdatesRequested(object sender, EventArgs e)
        {
            ExecuteMethod(PushChanges);
        }

        /// <summary>
        /// Runs a link clicked on the start page
        /// </summary>
        private void Tv_StartActionRequested(object sender, StartActionEventArgs e)
        {
            switch (e.Action)
            {
                case StartAction.OpenSolution:
                    ExecuteMethod(LoadWebresourcesGeneral, true);
                    break;

                case StartAction.OpenAll:
                    ExecuteMethod(LoadWebresourcesGeneral, false);
                    break;

                case StartAction.OpenFolder:
                    LoadFromDisk();
                    break;

                case StartAction.OpenRecent:
                    OpenRecentSolution(e.Solution);
                    break;

                case StartAction.Help:
                    ShowHelp();
                    break;
            }
        }

        private void UpdateFolderFromDisk(MyPluginControl plugin)
        {
            if (string.IsNullOrEmpty(plugin.contextFolderNode.FolderPath))
            {
                using (var fbd = new CustomFolderBrowserDialog(tv.OrganizationMajorVersion, true, false) { Text = $@"Local folder for {plugin.contextFolderNode.ResourceFullPath}" })
                {
                    if (fbd.ShowDialog(plugin) != DialogResult.OK) return;

                    plugin.contextFolderNode.FolderPath = fbd.FolderPath;
                    plugin.settings.SetFolderBinding(plugin.contextFolderNode.ResourceFullPath, fbd.FolderPath);
                    plugin.settings.Save(plugin.ConnectionDetail?.ConnectionId.ToString());
                }
            }

            var invalidFileNames = new List<string>();
            plugin.tv.RefreshFolderNodeContent(plugin.contextFolderNode, invalidFileNames, null);
            plugin.ShowInvalidFiles(invalidFileNames);
        }

        private void UpdateResources(bool publish = false, bool addToSolution = false)
        {
            var us = new UpdateResourcesSettings
            {
                Webresources = new List<Webresource> { contextStripResource },
                Publish = publish,
                AddToSolution = addToSolution
            };

            ExecuteMethod(UpdateWebResources, us);
        }

        #region Menu Items Events

        private void tsddCrmMenu_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            // Closing the menu first avoids the item staying highlighted during the load
            ((ToolStripDropDownItem)sender).HideDropDown();

            if (e.ClickedItem.Tag is RecentSolution solution)
            {
                OpenRecentSolution(solution);
            }
            else if (e.ClickedItem == TsmiLoadWebResources)
            {
                if (ConfirmDiscardDrafts()) ExecuteMethod(LoadWebresourcesGeneral, false);
            }
            else if (e.ClickedItem == TsmiLoadWebResourcesFromASpecificSolution)
            {
                if (ConfirmDiscardDrafts()) ExecuteMethod(LoadWebresourcesGeneral, true);
            }
            else if (e.ClickedItem == tsmiReloadFromCurrentSolution)
            {
                if (ConfirmDiscardDrafts()) LoadWebresources(lastSettings);
            }
            else if (e.ClickedItem == tsmiLoadFromDisk)
            {
                if (ConfirmDiscardDrafts()) LoadFromDisk();
            }
        }

        private void tsbPushChanges_Click(object sender, EventArgs e)
        {
            ExecuteMethod(PushChanges);
        }

        private void tsbRefreshAllFromDisk_Click(object sender, EventArgs e)
        {
            RefreshAllFromDisk();
        }

        private void tsbManageFileLinks_Click(object sender, EventArgs e)
        {
            ManageFileLinks();
        }

        /// <summary>Actions on the web resources checked in the explorer</summary>
        private void tsddFileMenu_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            if (e.ClickedItem == toolStripMenuItem1) return;

            if (tv.CheckedWebresources.Count == 0)
            {
                ((ToolStripDropDownItem)sender).HideDropDown();
                ShowNotice(Severity.Info, @"Check web resources in the explorer first.");
                return;
            }

            if (e.ClickedItem == tsmiSaveToDiskWithRoots)
            {
                SaveToDisk(WebresourcesCache.Where(r => r?.Node?.Checked == true), true);
            }
            else if (e.ClickedItem == tsmiSaveToDisk)
            {
                SaveToDisk(WebresourcesCache.Where(r => r?.Node?.Checked == true));
            }
            else if (e.ClickedItem == tsmiBulkDelete)
            {
                DeleteWebResources();
            }
            else if (e.ClickedItem == tsmiUpdateWebresources)
            {
                var us = new UpdateResourcesSettings
                {
                    Webresources = WebresourcesCache.Where(r => r.Node.Checked)
                };

                ExecuteMethod(UpdateWebResources, us);
            }
            else if (e.ClickedItem == tsmiUpdatePublishWebresources)
            {
                var us = new UpdateResourcesSettings
                {
                    Webresources = WebresourcesCache.Where(r => r.Node != null && r.Node.Checked),
                    Publish = true
                };

                ExecuteMethod(UpdateWebResources, us);
            }
            else if (e.ClickedItem == tsmiUpdatePublishAddWebresources)
            {
                var us = new UpdateResourcesSettings
                {
                    Webresources = WebresourcesCache.Where(r => r.Node.Checked),
                    Publish = true,
                    AddToSolution = true
                };

                ExecuteMethod(UpdateWebResources, us);
            }
        }

        #endregion Menu Items Events

        #region CRM

        public void DeleteWebResources()
        {
            var resourcesToDelete = tv.CheckedWebresources;

            if (MessageBox.Show(this, $@"Are you sure you want to delete {resourcesToDelete.Count} webresource(s)?", @"Question", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            tv.Service = Service;

            WorkAsync(new WorkAsyncInfo
            {
                Message = "Deleting web resources...",
                AsyncArgument = resourcesToDelete,
                Work = (bw, e) =>
                {
                    var resources = (List<Webresource>)e.Argument;

                    foreach (var resource in resources)
                    {
                        try
                        {
                            bw.ReportProgress(1, $"Deleting {resource}...");
                            Invoke(new Action(() => { resource.Delete(Service); }));

                            resource.LastException = null;
                        }
                        catch (Exception error)
                        {
                            resource.LastException = error;
                        }
                    }
                },
                ProgressChanged = e => { SetWorkingMessage(e.UserState.ToString()); },
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        ShowNotice(Severity.Danger, e.Error.Message);
                    }
                }
            });
        }

        public void LoadWebresourcesGeneral(bool fromSolution)
        {
            lastSettings = new LoadResourcesSettings();

            // If from solution, display the solution picker so that user can
            // select the solution containing the web resources he wants to
            // display
            if (fromSolution)
            {
                using (var sPicker = new SolutionPicker(Service) { StartPosition = FormStartPosition.CenterParent, PreselectedSolutionId = settings.LastSolutionId })
                {
                    if (sPicker?.ShowDialog(ParentForm) == DialogResult.OK)
                    {
                        lastSettings.Solution = sPicker.SelectedSolution;
                        lastSettings.LoadAllWebresources = sPicker.LoadAllWebresources;

                        if (lastSettings.LoadAllWebresources)
                        {
                            lastSettings.FilterByLcid = sPicker.FilterByLcid;
                        }
                    }
                    else
                    {
                        return;
                    }
                }
            }

            if (!lastSettings.LoadAllWebresources)
            {
                // Display web resource types selection dialog
                using (var dialog = new WebResourceTypeSelectorDialog(ConnectionDetail?.OrganizationMajorVersion ?? -1, settings))
                {
                    if (dialog.ShowDialog(ParentForm) == DialogResult.OK)
                    {
                        lastSettings.TypesToload = dialog.TypesToLoad;
                        lastSettings.FilterByLcid = dialog.FilterByLcid;
                    }
                    else
                    {
                        return;
                    }
                }
            }

            LoadWebresources(lastSettings);
        }

        public void PerformUpdate(UpdateResourcesSettings us)
        {
            ExecuteMethod(UpdateWebResources, us);
        }

        public void UpdateWebResources(UpdateResourcesSettings us)
        {
            if (us.AddToSolution)
            {
                using (var sPicker = new SolutionPicker(Service, true) { StartPosition = FormStartPosition.CenterParent })
                {
                    if (sPicker.ShowDialog(this) == DialogResult.OK)
                    {
                        us.SolutionUniqueName = sPicker.SelectedSolution["uniquename"].ToString();
                    }
                    else
                    {
                        return;
                    }
                }
            }

            // TODO Disable controls during update

            tv.Service = Service;
            List<Webresource> resourcesPushed = null;

            WorkAsync(new WorkAsyncInfo
            {
                Message = "Updating web resources...",
                AsyncArgument = us,
                Work = (bw, e) =>
                {
                    var currentSettings = (UpdateResourcesSettings)e.Argument;
                    var resourcesUpdated = new List<Webresource>();
                    var resources = new List<Webresource>();

                    // Add Regular Resources, and Associated Web Resources
                    foreach (var resource in currentSettings.Webresources)
                    {
                        resources.Add(resource);
                        if (resource.AssociatedResources.Any())
                        {
                            resources.AddRange(resource.AssociatedResources);
                        }
                    }

                    foreach (var resource in resources)
                    {
                        try
                        {
                            bw.ReportProgress(1, $"Updating {resource}...");
                            resource.Update(Service, us.Overwrite);

                            resourcesUpdated.Add(resource);
                            resource.LastException = null;
                        }
                        catch (Exception error)
                        {
                            resource.LastException = error;
                        }
                    }

                    // Process post Update command
                    if (!string.IsNullOrEmpty(settings.AfterUpdateCommand))
                    {
                        foreach (var webResource in resourcesUpdated)
                        {
                            EventManager.ActAfterUpdate(webResource, settings);
                        }
                    }

                    // if publish
                    if (currentSettings.Publish && resourcesUpdated.Count > 0)
                    {
                        bw.ReportProgress(2, "Publishing web resources...");

                        Webresource.Publish(resourcesUpdated, Service);
                    }

                    // Process post Publish command
                    if (!string.IsNullOrEmpty(settings.AfterPublishCommand))
                    {
                        foreach (var webResource in resourcesUpdated)
                        {
                            EventManager.ActAfterPublish(webResource, settings);
                        }
                    }

                    if (currentSettings.AddToSolution && !string.IsNullOrEmpty(currentSettings.SolutionUniqueName) && resourcesUpdated.Count > 0)
                    {
                        bw.ReportProgress(3, "Adding web resources to solution...");
                        Webresource.AddToSolution(resourcesUpdated, currentSettings.SolutionUniqueName, Service);
                    }

                    resourcesPushed = resourcesUpdated;
                    e.Result = new UpdateResourcesResult
                    {
                        FaultedResources = resources.Except(resourcesUpdated),
                        Publish = currentSettings.Publish,
                        AddToSolution = currentSettings.AddToSolution,
                        SolutionUniqueName = currentSettings.SolutionUniqueName
                    };
                },
                ProgressChanged = e => { SetWorkingMessage(e.UserState.ToString()); },
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        ShowNotice(Severity.Danger, e.Error.Message);
                        return;
                    }

                    var result = (UpdateResourcesResult)e.Result;

                    if (result.Publish)
                    {
                        OpenFormsOfPushedScripts(resourcesPushed);
                    }

                    // Identifies resources with concurrency behavior error
                    //var unsyncResources = result.FaultedResources.Where(r =>
                    //    r.LastException is FaultException<OrganizationServiceFault>
                    //    && ((FaultException<OrganizationServiceFault>)r.LastException).Detail.ErrorCode ==
                    //    -2147088254).ToList();
                    var unsyncResources =
                        result.FaultedResources.Where(r => r.LastException is MoreRecentRecordExistsException).ToList();
                    var otherResources = result.FaultedResources.Except(unsyncResources).ToList();

                    if (unsyncResources.Any() || otherResources.Any())
                    {
                        using (var dialog = new ConcurrencySummaryDialog(unsyncResources, otherResources))
                        {
                            if (dialog.ShowDialog(this) == DialogResult.Retry)
                            {
                                var retryUs = new UpdateResourcesSettings
                                {
                                    Webresources = unsyncResources,
                                    Publish = result.Publish,
                                    AddToSolution = result.AddToSolution,
                                    SolutionUniqueName = result.SolutionUniqueName,
                                    Overwrite = true
                                };

                                UpdateWebResources(retryUs);
                            }
                        }
                    }
                }
            });
        }

        private void LoadWebresources(LoadResourcesSettings loadSettings)
        {
            tv.Enabled = false;
            tv.OrganizationMajorVersion = ConnectionDetail?.OrganizationMajorVersion ?? -1;
            tv.Service = Service;

            CloseOpenedContents();

            WorkAsync(new WorkAsyncInfo("Loading web resources...", e =>
            {
                var request = new RetrieveProvisionedLanguagesRequest();
                var response = (RetrieveProvisionedLanguagesResponse)Service.Execute(request);

                var args = (LoadResourcesSettings)e.Argument;

                var items = Webresource.RetrieveWebresources(this, Service, settings, args.Solution?.Id ?? Guid.Empty,
                     args.TypesToload,
                     args.FilterByLcid,
                     response.RetrieveProvisionedLanguages);
                e.Result = items;

                WebresourcesCache.Clear();

                foreach (var item in items)
                {
                    WebresourcesCache.Add(item);
                }
            })
            {
                AsyncArgument = loadSettings,
                PostWorkCallBack = e =>
                {
                    tv.Enabled = true;

                    if (e.Error != null)
                    {
                        ShowNotice(Severity.Danger, $@"An error occured while loading web resources: {e.Error.Message}");
                        return;
                    }

                    RememberLastSolution(loadSettings);
                    tv.SetSourceCaption(@"All web resources of the organization");
                    tv.DisplayNodes((IEnumerable<Webresource>)e.Result, loadSettings.Solution);

                    if (loadSettings.Solution != null)
                    {
                        tsmiReloadFromCurrentSolution.Text = string.Format(
                            tsmiReloadFromCurrentSolution.Tag.ToString(),
                            loadSettings.Solution.GetAttributeValue<string>("friendlyname"),
                            loadSettings.Solution.GetAttributeValue<string>("version"));
                        tsmiReloadFromCurrentSolution.Visible = true;
                    }
                    else
                    {
                        tsmiReloadFromCurrentSolution.Visible = false;
                    }
                }
            });
        }

        #endregion CRM

        #region Disk

        private void LoadFromDisk()
        {
            try
            {
                // Let the user decides where to find files
                using (var fbd = new CustomFolderBrowserDialog(tv.OrganizationMajorVersion, true))
                {
                    if (!string.IsNullOrWhiteSpace(settings.LastFolderUsed) && Directory.Exists(settings.LastFolderUsed))
                    {
                        fbd.FolderPath = settings.LastFolderUsed;
                    }

                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        settings.LastFolderUsed = fbd.FolderPath;
                        settings.Save(ConnectionDetail?.ConnectionId.ToString());

                        if (fbd.FolderPath.EndsWith("\\"))
                            fbd.FolderPath = fbd.FolderPath.Substring(0, fbd.FolderPath.Length - 1);

                        CloseOpenedContents();

                        var invalidFilenames = new List<string>();
                        WebresourcesCache.Clear();
                        tv.DisplayWaitingForUpdatePanel();
                        tv.SetSourceCaption($@"Local folder: {fbd.FolderPath}");
                        var resources = Webresource.RetrieveFromDirectory(this, settings, fbd.FolderPath, fbd.ExtensionsToLoad, invalidFilenames, ConnectionDetail?.OrganizationMajorVersion ?? -1);

                        tv.DisplayNodes(resources, null, settings.ExpandAllOnLoadingResources);

                        if (invalidFilenames.Count > 0)
                        {
                            if (ifnd == null || ifnd.IsDisposed)
                            {
                                ifnd = new InvalidFilenamesDialog();
                            }

                            ifnd.InvalidFiles = invalidFilenames;
                            ifnd.Show(dpMain, DockState.DockBottom);
                        }
                        else if (ifnd != null && !ifnd.IsDisposed)
                        {
                            ifnd.InvalidFiles = invalidFilenames;
                        }
                    }
                }
            }
            catch (Exception error)
            {
                ShowNotice(Severity.Danger, $@"An error occured while loading webresources from disk: {error.Message}");
            }
        }

        private void SaveToDisk(IEnumerable<Webresource> resources, bool withRoot = false)
        {
            using (var fbd = new CustomFolderBrowserDialog(tv.OrganizationMajorVersion, true, false))
            {
                if (!string.IsNullOrEmpty(settings.LastFolderUsed))
                {
                    fbd.FolderPath = settings.LastFolderUsed;
                }

                if (fbd.ShowDialog() == DialogResult.OK)
                {
                    settings.LastFolderUsed = fbd.FolderPath;
                    settings.Save(ConnectionDetail?.ConnectionId.ToString());

                    var outsideFolder = new List<string>();
                    foreach (var resource in resources)
                    {
                        // A name with ".." must not write outside the chosen folder
                        if (PathSafety.CombineInside(fbd.FolderPath, resource.Name) == null)
                        {
                            outsideFolder.Add(resource.Name);
                            continue;
                        }

                        string[] partPath = resource.Name.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                        string path = fbd.FolderPath;

                        if (withRoot)
                        {
                            for (int i = 0; i < partPath.Length - 1; i++)
                            {
                                path = Path.Combine(path, partPath[i]);

                                if (!Directory.Exists(path))
                                {
                                    Directory.CreateDirectory(path);
                                }
                            }
                        }

                        if (resource.Node.Parent is FolderNode fldNode)
                        {
                            fldNode.FolderPath = path;
                            settings.SetFolderBinding(fldNode.ResourceFullPath, path);
                            fldNode.Synced = true;
                        }

                        path = Path.Combine(path, partPath[partPath.Length - 1]);

                        resource.SaveToDisk(path, Service);

                        resource.FilePath = path;
                    }

                    settings.Save(ConnectionDetail?.ConnectionId.ToString());

                    if (outsideFolder.Any())
                    {
                        MessageBox.Show(this, $"{outsideFolder.Count} web resource(s) were not saved because their name points outside the folder:\n\n{string.Join("\n", outsideFolder.Take(10))}",
                            @"Save to local folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
        }

        /// <summary>
        /// Compares a web resource with its version on the organization, in the diff window
        /// </summary>
        internal void CompareWithServer(Webresource resource)
        {
            if (Service == null)
            {
                ShowNotice(Severity.Info, @"Connect to an organization to compare with it.");
                return;
            }

            var name = resource.HasExtensionlessMappingFile && settings.SyncMatchingJsFilesAsExtensionless
                ? resource.NameWithoutExtension
                : resource.Name;

            Entity serverRecord;
            try
            {
                Cursor.Current = Cursors.WaitCursor;
                serverRecord = Webresource.RetrieveWebresource(name, Service);
            }
            catch (Exception error)
            {
                ShowNotice(Severity.Danger, $@"The web resource could not be retrieved from the organization: {error.Message}");
                return;
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }

            using (var viewer = new DiffViewerForm(resource.Name, resource.Type, serverRecord?.GetAttributeValue<string>("content"), resource.Content, settings))
            {
                viewer.ShowDialog(this);
            }
        }

        /// <summary>
        /// Called on the UI thread by the file watcher with the linked files that changed
        /// </summary>
        private void OnLinkedFilesChanged(List<string> files)
        {
            OnLinkedFilesChanged(files, 1);
        }

        /// <summary>
        /// Refreshes the web resources whose linked file changed. Files still locked by the editor are
        /// retried a few times; web resources with unsaved edits in the tool are never overwritten
        /// </summary>
        private void OnLinkedFilesChanged(List<string> files, int attempt)
        {
            if (!settings.WatchLinkedFiles || IsDisposed) return;

            var changedFiles = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            var refreshed = new List<Webresource>();
            var skippedDrafts = new List<Webresource>();
            var lockedFiles = new List<string>();

            foreach (var resource in GetWebresourcesSnapshot().Where(r => !string.IsNullOrEmpty(r?.FilePath)))
            {
                string fullPath;
                try
                {
                    fullPath = Path.GetFullPath(resource.FilePath);
                }
                catch (Exception)
                {
                    continue;
                }

                if (!changedFiles.Contains(fullPath)) continue;

                // Never overwrite edits made in the tool that are not saved yet
                if (resource.State == WebresourceState.Draft)
                {
                    skippedDrafts.Add(resource);
                    continue;
                }

                var contentBefore = resource.Content;
                try
                {
                    resource.RefreshFromDisk();
                }
                catch (IOException)
                {
                    // Usually the file is still being written by the editor or build tool
                    lockedFiles.Add(fullPath);
                    continue;
                }
                catch (Exception)
                {
                    continue;
                }

                if (resource.Content != contentBefore)
                {
                    refreshed.Add(resource);
                }
            }

            if (lockedFiles.Count > 0 && attempt < 4)
            {
                var retryTimer = new Timer { Interval = 700 * attempt };
                retryTimer.Tick += (s, e) =>
                {
                    retryTimer.Stop();
                    retryTimer.Dispose();
                    OnLinkedFilesChanged(lockedFiles, attempt + 1);
                };
                retryTimer.Start();
            }

            ShowWatchNotification(refreshed, skippedDrafts);

            if (settings.AutoPushWatchedFiles && refreshed.Count > 0 && Service != null)
            {
                try
                {
                    UpdateWebResources(new UpdateResourcesSettings { Webresources = refreshed, Publish = true });
                }
                catch (Exception error)
                {
                    ShowNotice(Severity.Danger, $@"The changed files could not be pushed automatically: {error.Message}");
                }
            }
        }

        private Timer notificationTimer;

        /// <summary>
        /// Shows the notification bar listing what the watcher refreshed or skipped
        /// </summary>
        private void ShowWatchNotification(List<Webresource> refreshed, List<Webresource> skippedDrafts)
        {
            if (refreshed.Count == 0 && skippedDrafts.Count == 0) return;

            string Names(List<Webresource> resources) =>
                string.Join(", ", resources.Take(3).Select(r => r.Name.Split('/').Last()))
                + (resources.Count > 3 ? $" and {resources.Count - 3} more" : string.Empty);

            var parts = new List<string>();
            if (refreshed.Count > 0)
            {
                parts.Add($"Changed on disk, refreshed: {Names(refreshed)}"
                          + (settings.AutoPushWatchedFiles && Service != null ? " (pushing to the organization)" : " (use Push changes to push them)"));
            }
            if (skippedDrafts.Count > 0)
            {
                parts.Add($"Not refreshed because of unsaved edits in the tool: {Names(skippedDrafts)}");
            }

            var message = string.Join(". ", parts);
            if (skippedDrafts.Count > 0)
            {
                ShowWarningNotification(message, null);
            }
            else
            {
                ShowInfoNotification(message, null);
            }

            // Hide it after a while so it doesn't stay on screen for an old change
            notificationTimer?.Stop();
            notificationTimer?.Dispose();
            notificationTimer = new Timer { Interval = 10000 };
            notificationTimer.Tick += (s, e) =>
            {
                notificationTimer.Stop();
                HideNotification();
            };
            notificationTimer.Start();
        }

        private PushChangesDialog openPushDialog;

        /// <summary>
        /// Push changes: runs the build command, reads the linked files again, checks which web
        /// resources someone else changed on the organization, then lets the user review and push
        /// </summary>
        private void PushChanges()
        {
            var build = GetBuildCommand();
            if (build == null)
            {
                PushChangesAfterBuild();
                return;
            }

            if (!ConfirmBuildCommandFromLinksFile(build.Item1))
            {
                return;
            }

            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Running {build.Item1}...",
                Work = (bw, e) =>
                {
                    e.Result = BuildRunner.Run(build.Item1, build.Item2, line => bw.ReportProgress(0, line));
                },
                ProgressChanged = e =>
                {
                    var line = e.UserState?.ToString();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        SetWorkingMessage($"Running {build.Item1}...\n{(line.Length > 120 ? line.Substring(0, 120) + "..." : line)}");
                    }
                },
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        ShowNotice(Severity.Danger, $@"The build command could not run: {e.Error.Message}");
                        return;
                    }

                    var result = (BuildResult)e.Result;
                    if (!result.Succeeded)
                    {
                        var header = result.TimedOut
                            ? $"'{result.Command}' was stopped after {BuildRunner.Timeout.TotalMinutes} minutes. Nothing was pushed."
                            : $"'{result.Command}' failed (exit code {result.ExitCode}) in {result.Folder}. Nothing was pushed.";
                        using (var dialog = new TextOutputDialog(@"Build failed", header, result.Output))
                        {
                            dialog.ShowDialog(this);
                        }
                        return;
                    }

                    PushChangesAfterBuild();
                }
            });
        }

        /// <summary>
        /// A build command written in the links file of a repo runs on this machine at each push: it runs
        /// only after the user saw and allowed it, and again each time it changes in the file
        /// </summary>
        private bool ConfirmBuildCommandFromLinksFile(string command)
        {
            var linksFile = GetSharedLinksFile(out var linksFilePath);
            if (string.IsNullOrWhiteSpace(linksFile?.BuildCommand)) return true;

            var key = $"{Path.GetFullPath(linksFilePath)}|{command}";
            if (settings.AllowedBuildCommands.Contains(key)) return true;

            var message = $"The links file {linksFilePath} asks to run this command on your computer before each push:\n\n{command}\n\n"
                          + "Allow it only if you trust the repo and know what this command does. You'll be asked again if it changes.\n\n"
                          + "Run it now and before the next pushes?";
            if (MessageBox.Show(this, message, @"Build command from the repo", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                ShowNotice(Severity.Warn, @"Nothing was pushed. Remove the BuildCommand from the links file, or allow it, to push.");
                return false;
            }

            settings.AllowedBuildCommands.RemoveAll(k => k.StartsWith(Path.GetFullPath(linksFilePath) + "|", StringComparison.OrdinalIgnoreCase));
            settings.AllowedBuildCommands.Add(key);
            settings.Save(ConnectionDetail?.ConnectionId.ToString());
            return true;
        }

        /// <summary>The build command and the folder it runs in, or null when there is none</summary>
        private Tuple<string, string> GetBuildCommand()
        {
            var linksFile = GetSharedLinksFile(out var linksFilePath);
            var command = !string.IsNullOrWhiteSpace(linksFile?.BuildCommand) ? linksFile.BuildCommand : settings.BuildCommand;
            if (string.IsNullOrWhiteSpace(command)) return null;

            var folder = !string.IsNullOrWhiteSpace(settings.BuildFolder) && string.IsNullOrWhiteSpace(linksFile?.BuildCommand)
                ? settings.BuildFolder
                : linksFilePath != null ? Path.GetDirectoryName(Path.GetFullPath(linksFilePath)) : settings.BuildFolder;

            return Tuple.Create(command.Trim(), folder);
        }

        /// <summary>
        /// Second step of Push changes: refreshes linked files, collects what changed, checks for
        /// changes made by someone else in the background, then shows the push dialog
        /// </summary>
        private void PushChangesAfterBuild()
        {
            var linked = GetWebresourcesSnapshot().Where(r => !string.IsNullOrEmpty(r?.FilePath)).ToList();
            var drafts = linked.Where(r => r.State == WebresourceState.Draft).ToList();
            var missingFiles = new List<string>();
            var errors = new List<string>();

            foreach (var resource in linked.Except(drafts))
            {
                if (!File.Exists(resource.FilePath))
                {
                    missingFiles.Add(resource.Name);
                    continue;
                }

                try
                {
                    resource.RefreshFromDisk();
                }
                catch (Exception error)
                {
                    errors.Add($"{resource.Name}: {error.Message}");
                }
            }

            var ignoredFiles = settings.IgnoredFiles?.ToList() ?? new List<string>();
            var changed = GetWebresourcesSnapshot()
                .Where(r => r.State == WebresourceState.Saved
                            && !ignoredFiles.Any(i => LikeOperator.LikeString(r.Name, i, Microsoft.VisualBasic.CompareMethod.Text)))
                .ToList();

            var notes = new List<string>();
            if (drafts.Any()) notes.Add($"{drafts.Count} web resource(s) with unsaved edits in the tool were left out; save them first.");
            if (missingFiles.Any()) notes.Add($"{missingFiles.Count} linked file(s) not found: {string.Join(", ", missingFiles.Take(5))}{(missingFiles.Count > 5 ? ", ..." : "")}");
            if (errors.Any()) notes.Add($"{errors.Count} file(s) could not be read: {string.Join("; ", errors.Take(3))}");

            if (changed.Count == 0)
            {
                ShowNotice(Severity.Info, "Nothing to push: no web resource has changed since it was opened or last pushed."
                                          + (notes.Any() ? " " + string.Join(" ", notes) : string.Empty));
                return;
            }

            WorkAsync(new WorkAsyncInfo
            {
                Message = "Checking for changes made by someone else...",
                Work = (bw, e) => { e.Result = FindChangesBySomeoneElse(changed, Service); },
                PostWorkCallBack = e =>
                {
                    // The check is a safety net: if it fails, the usual check made while updating still applies
                    var conflicts = e.Error == null ? (Dictionary<Webresource, string>)e.Result : new Dictionary<Webresource, string>();
                    if (e.Error != null)
                    {
                        notes.Add($"Changes made by someone else could not be checked: {e.Error.Message}");
                    }

                    ShowPushDialog(changed, conflicts, e.Error == null, string.Join(" ", notes));
                }
            });
        }

        /// <summary>
        /// Web resources whose record changed on the organization since they were opened or last
        /// pushed, with the content now on the organization
        /// </summary>
        private static Dictionary<Webresource, string> FindChangesBySomeoneElse(IEnumerable<Webresource> resources, IOrganizationService service)
        {
            var conflicts = new Dictionary<Webresource, string>();
            foreach (var resource in resources.Where(r => r.Id != Guid.Empty && !string.IsNullOrEmpty(r.RowVersion)))
            {
                var server = service.Retrieve("webresource", resource.Id, new ColumnSet("content"));
                if (string.IsNullOrEmpty(server.RowVersion)
                    || !long.TryParse(server.RowVersion, out var serverVersion)
                    || !long.TryParse(resource.RowVersion, out var openedVersion)
                    || serverVersion <= openedVersion)
                {
                    continue;
                }

                // A newer version with the same content is only a publish or a metadata change
                var serverContent = server.GetAttributeValue<string>("content");
                if (resource.OrganizationContent != null && resource.OrganizationContent == serverContent) continue;

                conflicts[resource] = serverContent;
            }

            return conflicts;
        }

        /// <param name="conflictsChecked">
        /// True when the changes made by someone else were checked: the web resources not listed in
        /// conflicts only had a publish or metadata change, which pushing can overwrite
        /// </param>
        private void ShowPushDialog(List<Webresource> changed, Dictionary<Webresource, string> conflicts, bool conflictsChecked, string notes)
        {
            void Compare(Webresource resource)
            {
                if (conflicts.TryGetValue(resource, out var serverContent))
                {
                    using (var viewer = new DiffViewerForm(resource.Name, resource.Type, serverContent, resource.Content, settings, resource.OrganizationContent))
                    {
                        viewer.ShowDialog(this);
                    }
                }
                else
                {
                    CompareWithServer(resource);
                }
            }

            using (var dialog = new PushChangesDialog(changed, Compare, notes, conflicts.Keys,
                       ConnectionDetail?.ConnectionName ?? ConnectionDetail?.OrganizationFriendlyName,
                       AdditionalConnectionDetails, AddAdditionalOrganization, ConfirmPushTarget, DescribePushTarget))
            {
                openPushDialog = dialog;
                try
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK || !dialog.SelectedResources.Any()) return;
                }
                finally
                {
                    openPushDialog = null;
                }

                if (dialog.TargetEnvironment != null)
                {
                    PushToEnvironment(dialog.SelectedResources, dialog.TargetEnvironment, dialog.Publish || dialog.AddToSolution, dialog.AddToSolution);
                    return;
                }

                UpdateWebResources(new UpdateResourcesSettings
                {
                    Webresources = dialog.SelectedResources,
                    Publish = dialog.Publish || dialog.AddToSolution,
                    AddToSolution = dialog.AddToSolution,
                    Overwrite = dialog.Overwrite || conflictsChecked
                });
            }
        }

        /// <summary>
        /// XrmToolBox added or removed another connection: refresh the Push to list of an open push dialog
        /// </summary>
        protected override void ConnectionDetailsUpdated(NotifyCollectionChangedEventArgs e)
        {
            // A connection added from the Push changes window becomes its target right away
            var added = e.NewItems?.OfType<ConnectionDetail>().LastOrDefault();
            void Refresh()
            {
                if (openPushDialog != null && !openPushDialog.IsDisposed)
                {
                    openPushDialog.SetEnvironments(AdditionalConnectionDetails, added);
                }
            }

            if (InvokeRequired) BeginInvoke(new Action(Refresh));
            else Refresh();
        }

        /// <summary>Pushes web resources to another environment, matching them by name there</summary>
        private string DescribePushTarget(ConnectionDetail target)
        {
            var name = target.ConnectionName ?? target.OrganizationFriendlyName;
            var type = settings.GetEnvironmentType(target.WebApplicationUrl);
            return type == null ? name : $"{name} ({(type.IsDevOrTest ? "dev or test" : "production, not allowed")})";
        }

        /// <summary>
        /// The team pushes directly only to development and test environments: production gets its
        /// changes through solutions. The type of each environment is asked once, then remembered
        /// </summary>
        private bool ConfirmPushTarget(ConnectionDetail target)
        {
            var name = target.ConnectionName ?? target.OrganizationFriendlyName;
            var url = target.WebApplicationUrl;
            if (string.IsNullOrWhiteSpace(url))
            {
                EnvironmentPrompt.ShowUnknownAddress(this, name, @"Push to another environment");
                return false;
            }

            var known = settings.GetEnvironmentType(url);
            if (known != null)
            {
                if (!known.IsDevOrTest) ShowProductionRefusal(name);
                return known.IsDevOrTest;
            }

            // Labelled as production in XrmToolBox: no need to ask
            if (target.EnvironmentText?.IndexOf("prod", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ShowProductionRefusal(name);
                return false;
            }

            var answer = EnvironmentPrompt.Ask(this, name, url, @"Push to another environment",
                "Web resources are pushed directly only to development and test environments. Production gets its changes through solutions.",
                "Your answer is remembered; you can change it in Settings > Environment types.");
            if (answer == EnvironmentAnswer.Cancel) return false;

            settings.SetEnvironmentType(url, name, answer == EnvironmentAnswer.DevOrTest);
            settings.Save(ConnectionDetail?.ConnectionId.ToString());

            if (answer != EnvironmentAnswer.DevOrTest) ShowProductionRefusal(name);
            return answer == EnvironmentAnswer.DevOrTest;
        }

        /// <summary>
        /// Explains that production environments get their changes through solutions
        /// </summary>
        private void ShowProductionRefusal(string name)
        {
            EnvironmentPrompt.ShowRefusal(this, name, $@"{name} is a production environment: web resources aren't pushed there directly. Move them with a solution instead.");
        }

        /// <summary>
        /// Pushes to another environment, matching web resources by name there. Only development and
        /// test environments are accepted, checked again here whatever the caller did
        /// </summary>
        private void PushToEnvironment(List<Webresource> resources, ConnectionDetail target, bool publish, bool addToSolution)
        {
            var targetName = target.ConnectionName ?? target.OrganizationFriendlyName;

            // Checked again here so that no other path can push to production
            if (settings.GetEnvironmentType(target.WebApplicationUrl)?.IsDevOrTest != true)
            {
                ShowProductionRefusal(targetName);
                return;
            }

            if (MessageBox.Show(this, $"Push {resources.Count} web resource(s) to {targetName}?\n\n{target.WebApplicationUrl}\n\n"
                                      + "This changes that environment directly" + (publish ? " and publishes them." : "."),
                    @"Push to another environment", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            IOrganizationService targetService;
            try
            {
                targetService = target.ServiceClient ?? target.GetCrmServiceClient();
            }
            catch (Exception error)
            {
                ShowNotice(Severity.Danger, $@"Could not connect to {target.ConnectionName}: {error.Message}");
                return;
            }

            string solutionUniqueName = null;
            if (addToSolution)
            {
                using (var picker = new SolutionPicker(targetService, true) { StartPosition = FormStartPosition.CenterParent })
                {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    solutionUniqueName = picker.SelectedSolution["uniquename"].ToString();
                }
            }

            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Pushing to {target.ConnectionName}...",
                Work = (bw, e) =>
                {
                    e.Result = EnvironmentPusher.Push(resources, targetService, publish, solutionUniqueName,
                        settings.SyncMatchingJsFilesAsExtensionless, message => bw.ReportProgress(0, message));
                },
                ProgressChanged = e => SetWorkingMessage(e.UserState?.ToString()),
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        ShowNotice(Severity.Danger, $@"Pushing to {target.ConnectionName} failed: {e.Error.Message}");
                        return;
                    }

                    var result = (EnvironmentPushResult)e.Result;
                    var summary = $"{target.ConnectionName}: {result.Updated.Count} web resource(s) updated, {result.Created.Count} created"
                                  + (publish ? ", published." : ".")
                                  + "\n\nThey still count as changes for this environment until you push them here too.";
                    if (result.Failed.Any())
                    {
                        summary += $"\n\n{result.Failed.Count} failed:\n{string.Join("\n", result.Failed.Take(10))}";
                    }

                    if (result.Failed.Any())
                    {
                        // The list of failures is a report: kept in a dialog so that no name is cut
                        MessageBox.Show(this, summary, @"Push changes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else
                    {
                        ShowNotice(Severity.Good, summary.Replace("\n\n", " "));
                    }
                }
            });
        }

        /// <summary>
        /// Gives the file watcher the current list of linked files (called by a timer)
        /// </summary>
        private void UpdateWatchedFiles()
        {
            var files = settings?.WatchLinkedFiles == true
                ? GetWebresourcesSnapshot().Where(r => !string.IsNullOrEmpty(r?.FilePath)).Select(r => r.FilePath).ToList()
                : new List<string>();

            UpdateWatchStatus(files.Count);

            var current = fileWatcher.WatchedFiles;
            if (files.Count == current.Count && files.All(f =>
                {
                    try { return current.Contains(Path.GetFullPath(f)); }
                    catch (Exception) { return true; }
                }))
            {
                return;
            }

            fileWatcher.SetFiles(files);
        }

        /// <summary>
        /// Updates the watch button at the right of the toolbar
        /// </summary>
        private void UpdateWatchStatus(int linkedFiles)
        {
            if (settings?.WatchLinkedFiles != true)
            {
                tsbWatchStatus.Text = @"Watch off";
            }
            else if (linkedFiles == 0)
            {
                tsbWatchStatus.Text = @"No linked files";
            }
            else
            {
                tsbWatchStatus.Text = $@"Watching {linkedFiles} file(s)";
            }

            tsbWatchStatus.ToolTipText = fileWatcher.LastEventTime.HasValue
                ? $@"Last change seen at {fileWatcher.LastEventTime:HH:mm:ss}: {fileWatcher.LastEventPath}{Environment.NewLine}Click for details"
                : @"No change seen yet in the linked files' folders. Click for details";
            RefreshWatchLabels(linkedFiles);
        }

        /// <summary>
        /// Shows what is watched and the last change seen, to troubleshoot missed saves
        /// </summary>
        private void ShowWatchDetails()
        {
            var sb = new StringBuilder();
            sb.AppendLine(settings?.WatchLinkedFiles == true
                ? $"Watching {fileWatcher.WatchedFiles.Count} linked file(s) in these folders:"
                : "Watching linked files is turned off in Settings.");
            foreach (var folder in fileWatcher.WatchedFolders.OrderBy(f => f))
            {
                sb.AppendLine("  " + folder);
            }

            sb.AppendLine();
            if (fileWatcher.LastEventTime.HasValue)
            {
                sb.AppendLine($"Last change seen at {fileWatcher.LastEventTime:HH:mm:ss}:");
                sb.AppendLine("  " + fileWatcher.LastEventPath);
                sb.AppendLine(fileWatcher.LastEventMatched
                    ? "This file is linked to a web resource, so it was refreshed."
                    : "This file is not linked to any web resource, so it was ignored.");
            }
            else
            {
                sb.AppendLine("No change has been seen in these folders since the tool was opened.");
            }

            MessageBox.Show(this, sb.ToString(), @"Watched files", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>
        /// Opens the Link files window and saves the links when it closes with Save
        /// </summary>
        private void ManageFileLinks()
        {
            if (WebresourcesCache.Count == 0)
            {
                ShowNotice(Severity.Info, @"Open web resources first, then link them to your local files.");
                return;
            }

            using (var dialog = new FileLinksDialog(WebresourcesCache, settings))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    settings.Save(ConnectionDetail?.ConnectionId.ToString());
                    tv.RefreshLinkMarkers();
                }
            }
        }

        /// <summary>Opens a local file with the editor command of the settings, or with Notepad</summary>
        private void OpenInEditor(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                ShowNotice(Severity.Warn, $@"The local file was not found: {path}");
                return;
            }

            var command = settings.EditorCommand?.Trim();
            // cmd.exe expands %...% even between quotes: such a file name goes to the fallback below
            if (!string.IsNullOrEmpty(command) && path.IndexOfAny(new[] { '%', '"' }) < 0)
            {
                try
                {
                    // Through the shell so that commands found in the PATH (code, code.cmd) work
                    using (Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c {command} \"{path}\"")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WorkingDirectory = Path.GetDirectoryName(path)
                    }))
                    {
                    }
                    return;
                }
                catch (Exception)
                {
                    // Not found: the default program below
                }
            }

            try
            {
                // Not the program associated with the file: for .js, .vbs or .hta files Windows runs them
                using (Process.Start(new ProcessStartInfo("notepad.exe") { Arguments = $"\"{path}\"", UseShellExecute = false }))
                {
                }
            }
            catch (Exception error)
            {
                ShowNotice(Severity.Danger, $@"The file couldn't be opened: {error.Message}");
            }
        }

        /// <summary>Opens the form remembered for a script, after asking which one when there is none yet</summary>
        private void OpenFormForScript(Webresource script)
        {
            if (script == null || script.Id == Guid.Empty)
            {
                ShowNotice(Severity.Info, @"This script is not on the organization yet: push it first.");
                return;
            }

            var scriptName = script.Name;
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Looking for the forms that load this script...",
                Work = (bw, e) => { e.Result = FindFormsUsingScript(Service, scriptName); },
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        ShowNotice(Severity.Danger, e.Error.Message);
                        return;
                    }

                    var forms = (List<ScriptForm>)e.Result;
                    if (forms.Count == 0)
                    {
                        ShowNotice(Severity.Info, $@"No form loads {scriptName} yet. Use ""Add this script to a form..."" first.");
                        return;
                    }

                    var remembered = settings.ScriptForms.FirstOrDefault(f => string.Equals(f.ScriptName, scriptName, StringComparison.OrdinalIgnoreCase));
                    using (var picker = new ScriptFormPicker(scriptName, forms, remembered?.FormId ?? Guid.Empty, settings.OpenFormAfterPush))
                    {
                        if (picker.ShowDialog(this) != DialogResult.OK) return;

                        var form = picker.SelectedForm;
                        settings.ScriptForms.RemoveAll(f => string.Equals(f.ScriptName, scriptName, StringComparison.OrdinalIgnoreCase));
                        settings.ScriptForms.Add(form);
                        settings.OpenFormAfterPush = picker.OpenAfterPush;
                        settings.Save(ConnectionDetail?.ConnectionId.ToString());

                        OpenForm(form);
                    }
                }
            });
        }

        /// <summary>
        /// Main and quick create forms whose form XML references the script as a library
        /// </summary>
        private static List<ScriptForm> FindFormsUsingScript(IOrganizationService service, string scriptName)
        {
            var query = new QueryExpression("systemform")
            {
                ColumnSet = new ColumnSet("objecttypecode", "name", "formid"),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        // The libraries of a form are listed in its XML
                        new ConditionExpression("formxml", ConditionOperator.Like, $"%\"{EscapeLike(scriptName)}\"%"),
                        // Main and quick create forms
                        new ConditionExpression("type", ConditionOperator.In, 2, 7)
                    }
                }
            };

            return service.RetrieveMultiple(query).Entities.Select(form => new ScriptForm
            {
                EntityName = form.GetAttributeValue<string>("objecttypecode"),
                FormId = form.Id,
                FormName = form.GetAttributeValue<string>("name"),
                ScriptName = scriptName
            }).ToList();
        }

        /// <summary>Makes _, % and [ match themselves in a Like condition</summary>
        private static string EscapeLike(string value)
        {
            return value.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
        }

        /// <summary>
        /// Opens a new record with this form in the browser, only for an http(s) organization URL
        /// </summary>
        private void OpenForm(ScriptForm form)
        {
            var url = ConnectionDetail?.WebApplicationUrl?.TrimEnd('/');
            if (string.IsNullOrEmpty(url)) return;

            // Only a web address goes to the shell: a table name from the organization or from the
            // settings file can't turn it into a command or a local file
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
                || !System.Text.RegularExpressions.Regex.IsMatch(form.EntityName ?? "", "^[A-Za-z0-9_]+$"))
            {
                return;
            }

            using (Process.Start($"{url}/main.aspx?pagetype=entityrecord&etn={form.EntityName}&formid={form.FormId}"))
            {
            }
        }

        /// <summary>After a push and publish, opens the forms remembered for the scripts pushed, to test them</summary>
        private void OpenFormsOfPushedScripts(IEnumerable<Webresource> pushed)
        {
            if (!settings.OpenFormAfterPush || pushed == null) return;

            var forms = pushed.Where(r => r.Type == 3)
                .Select(r => settings.ScriptForms.FirstOrDefault(f => string.Equals(f.ScriptName, r.Name, StringComparison.OrdinalIgnoreCase)))
                .Where(f => f != null)
                .GroupBy(f => f.FormId)
                .Select(g => g.First())
                .Take(3)
                .ToList();

            foreach (var form in forms)
            {
                try
                {
                    OpenForm(form);
                }
                catch (Exception)
                {
                    // The push worked: a browser that doesn't start isn't worth an error
                }
            }
        }

        /// <summary>
        /// The links file in use, or null when there is none or it can't be read
        /// </summary>
        private SharedLinksFile GetSharedLinksFile(out string path)
        {
            path = null;
            try
            {
                return settings?.GetSharedLinks(out path);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Creates a links file in the repo with the links of the open web resources</summary>
        private void SaveLinksFile()
        {
            var linked = GetWebresourcesSnapshot().Where(r => !string.IsNullOrEmpty(r.FilePath) && File.Exists(r.FilePath)).ToList();
            if (linked.Count == 0)
            {
                ShowNotice(Severity.Info, @"None of the open web resources is linked to a local file yet. Link them first, then save the links to your repo.");
                return;
            }

            using (var sfd = new SaveFileDialog
            {
                Title = @"Save the links to a file at the root of your repo",
                FileName = SharedLinksFile.DefaultFileName,
                Filter = @"Links file (*.links.xml)|*.links.xml|XML file (*.xml)|*.xml",
                InitialDirectory = GuessRepoFolder(linked.Select(r => r.FilePath)),
                OverwritePrompt = false
            })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return;

                StartUsingLinksFile(sfd.FileName, true);
            }
        }

        /// <summary>
        /// Asks for a links file of the repo and starts using it
        /// </summary>
        private void UseLinksFile()
        {
            using (var ofd = new OpenFileDialog
            {
                Title = @"Select the links file of your repo",
                Filter = @"Links file (*.links.xml)|*.links.xml|XML file (*.xml)|*.xml|All files (*.*)|*.*",
                CheckFileExists = true
            })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                StartUsingLinksFile(ofd.FileName, false);
            }
        }

        /// <summary>
        /// Starts using a links file (creating it from the current links when saving), links the open
        /// web resources it lists and tells the user what it contains
        /// </summary>
        private void StartUsingLinksFile(string path, bool saving)
        {
            var existed = File.Exists(path);
            var resources = GetWebresourcesSnapshot();
            try
            {
                settings.UseSharedLinksFile(path, resources.Select(r => r.Name));
            }
            catch (Exception error)
            {
                settings.SharedLinksFile = null;
                ShowNotice(Severity.Danger, $@"The links file can't be used: {error.Message}");
                return;
            }

            var applied = ApplySharedLinks(resources);
            settings.Save(ConnectionDetail?.ConnectionId.ToString());
            tv.RefreshLinkMarkers();
            RequestToolbarUpdate();

            var links = GetSharedLinksFile(out _);
            var message = (saving && !existed ? $"Links saved to {path}." : $"Using the links file {path}.")
                          + $"\n\nIt lists {links?.Links.Count ?? 0} file link(s) and {links?.Folders.Count ?? 0} folder link(s)."
                          + (applied > 0 ? $"\n{applied} open web resource(s) were linked from it." : "")
                          + "\n\nCommit it so that teammates can use it with Link local files > Use a links file. New links to files of the repo are added to it."
                          + "\nYou can also add a BuildCommand element to it to run your build before each push.";
            MessageBox.Show(this, message, @"Links file", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>
        /// Stops using the links file; the links already made stay on this computer
        /// </summary>
        private void StopUsingLinksFile()
        {
            settings.SharedLinksFile = null;
            settings.Save(ConnectionDetail?.ConnectionId.ToString());
        }

        /// <summary>Links the web resources that have no local file (or a missing one) to the file of the links file</summary>
        private int ApplySharedLinks(IEnumerable<Webresource> resources)
        {
            var count = 0;
            foreach (var resource in resources)
            {
                if (!string.IsNullOrEmpty(resource.FilePath) && File.Exists(resource.FilePath)) continue;

                var path = settings.GetFileBinding(resource.Name);
                if (!string.IsNullOrEmpty(path) && File.Exists(path) && !string.Equals(path, resource.FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    resource.FilePath = path;
                    count++;
                }
            }

            return count;
        }

        /// <summary>The folder holding .git above the linked files, or the folder they share</summary>
        private static string GuessRepoFolder(IEnumerable<string> files)
        {
            var folders = files.Select(Path.GetDirectoryName).Where(f => !string.IsNullOrEmpty(f)).Distinct().ToList();
            if (folders.Count == 0) return null;

            var common = folders.Aggregate((a, b) =>
            {
                var partsA = a.Split(Path.DirectorySeparatorChar);
                var partsB = b.Split(Path.DirectorySeparatorChar);
                var i = 0;
                while (i < partsA.Length && i < partsB.Length && string.Equals(partsA[i], partsB[i], StringComparison.OrdinalIgnoreCase)) i++;
                return string.Join(Path.DirectorySeparatorChar.ToString(), partsA.Take(i));
            });

            for (var folder = common; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
            {
                if (Directory.Exists(Path.Combine(folder, ".git"))) return folder;
            }

            return string.IsNullOrEmpty(common) ? folders[0] : common;
        }

        /// <summary>
        /// Reads every linked file again, asking first what to do with web resources that have unsaved edits
        /// </summary>
        private void RefreshAllFromDisk()
        {
            var syncedResources = WebresourcesCache.Where(r => !string.IsNullOrEmpty(r?.FilePath)).ToList();
            if (syncedResources.Count == 0)
            {
                ShowNotice(Severity.Info, @"None of the open web resources is linked to a local file yet. Use Link local files to link them.");
                return;
            }

            var drafts = syncedResources.Where(r => r.State == WebresourceState.Draft).ToList();
            var skippedDraftsCount = 0;
            if (drafts.Any())
            {
                var message = $"{drafts.Count} web resource(s) have unsaved changes:\n\n{string.Join("\n", drafts.Take(10).Select(r => r.Name))}{(drafts.Count > 10 ? "\n..." : "")}\n\nDo you want to overwrite them with the local files too?\n\nYes: overwrite them\nNo: skip them and refresh the others\nCancel: do nothing";
                var result = MessageBox.Show(this, message, @"Question", MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);

                if (result == DialogResult.Cancel)
                {
                    return;
                }

                if (result == DialogResult.No)
                {
                    syncedResources = syncedResources.Except(drafts).ToList();
                    skippedDraftsCount = drafts.Count;
                }
            }

            var refreshedCount = 0;
            var missingFiles = new List<string>();
            var errors = new List<string>();

            foreach (var resource in syncedResources)
            {
                if (!File.Exists(resource.FilePath))
                {
                    missingFiles.Add($"{resource.Name} ({resource.FilePath})");
                    continue;
                }

                try
                {
                    resource.RefreshFromDisk();
                    refreshedCount++;
                }
                catch (Exception error)
                {
                    errors.Add($"{resource.Name}: {error.Message}");
                }
            }

            var summary = $"{refreshedCount} web resource(s) refreshed from disk.";
            if (skippedDraftsCount > 0)
            {
                summary += $"\n\n{skippedDraftsCount} web resource(s) with unsaved changes skipped.";
            }
            if (missingFiles.Any())
            {
                summary += $"\n\n{missingFiles.Count} local file(s) not found:\n{string.Join("\n", missingFiles.Take(10))}{(missingFiles.Count > 10 ? "\n..." : "")}";
            }
            if (errors.Any())
            {
                summary += $"\n\n{errors.Count} error(s):\n{string.Join("\n", errors.Take(10))}{(errors.Count > 10 ? "\n..." : "")}";
            }

            MessageBox.Show(this, summary, @"Refresh from disk", MessageBoxButtons.OK,
                missingFiles.Any() || errors.Any() ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        #endregion Disk

        #region IShortcutReceiver

        private bool isCtrlM, isCtrlK;

        public void ReceiveKeyDownShortcut(KeyEventArgs e)
        {
            var activeContent = dpMain.ActiveContent;

            if (e.KeyCode == Keys.F1 && !e.Control && !e.Alt && !e.Shift)
            {
                e.Handled = true;
                ShowHelp();
                return;
            }

            if (e.Control && e.KeyCode == Keys.S)
            {
                if (activeContent is BaseContentForm bcf)
                {
                    bcf.Resource.Save(Service);
                }

                isCtrlM = false;
                isCtrlK = false;
            }
            else if (e.Control && e.KeyCode == Keys.P)
            {
                e.SuppressKeyPress = true;
                if (activeContent is BaseContentForm bcf)
                {
                    e.Handled = true;
                    bcf.Resource.Save(Service);
                    var us = new UpdateResourcesSettings
                    {
                        Webresources = new List<Webresource> { bcf.Resource },
                        Publish = true
                    };

                    ExecuteMethod(UpdateWebResources, us);
                }

                isCtrlM = false;
                isCtrlK = false;
            }
            else if (e.Control && e.KeyCode == Keys.U)
            {
                if (!isCtrlK)
                {
                    if (activeContent is BaseContentForm bcf)
                    {
                        var us = new UpdateResourcesSettings
                        {
                            Webresources = new List<Webresource> { bcf.Resource },
                            Publish = true
                        };

                        ExecuteMethod(UpdateWebResources, us);
                    }
                }
                else if (activeContent is CodeEditorForm cef)
                {
                    cef.UncommentSelectedLines();
                }

                isCtrlM = false;
                isCtrlK = false;
            }
            else if (e.Control && e.KeyCode == Keys.G)
            {
                if (activeContent is CodeEditorForm cef)
                {
                    cef.GoToLine();
                }

                isCtrlM = false;
                isCtrlK = false;
            }
            else if (e.Control && e.KeyCode == Keys.F)
            {
                if (activeContent is CodeEditorForm cef)
                {
                    cef.Find(false);
                }
                isCtrlM = false;
                isCtrlK = false;
            }
            else if (e.Control && e.KeyCode == Keys.H)
            {
                if (activeContent is CodeEditorForm cef)
                {
                    cef.Find(true);
                }
                isCtrlM = false;
                isCtrlK = false;
            }
            else if (e.Control && e.KeyCode == Keys.M)
            {
                isCtrlM = true;
                isCtrlK = false;
            }
            else if (e.Control && e.KeyCode == Keys.K)
            {
                isCtrlM = false;
                isCtrlK = true;
            }
            else if (e.Control && e.KeyCode == Keys.O)
            {
                if (isCtrlM && activeContent is CodeEditorForm cef)
                {
                    cef.ContractFolds();
                }

                isCtrlM = false;
                isCtrlK = false;
            }
            else if (e.Control && e.KeyCode == Keys.C)
            {
                if (activeContent is CodeEditorForm cef)
                    if (isCtrlK)
                    {
                        cef.CommentSelectedLines();
                    }
                    else
                    {
                        cef.Copy();
                    }

                isCtrlM = false;
                isCtrlK = false;
            }
            else
            {
                isCtrlM = false;
                isCtrlK = false;
            }
        }

        public void ReceiveKeyPressShortcut(KeyPressEventArgs e)
        {
        }

        public void ReceiveKeyUpShortcut(KeyEventArgs e)
        {
        }

        public void ReceivePreviewKeyDownShortcut(PreviewKeyDownEventArgs e)
        {
        }

        #endregion IShortcutReceiver
    }
}