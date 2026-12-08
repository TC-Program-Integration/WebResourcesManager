using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.AppCode.Args;
using MscrmTools.WebresourcesManager.Forms;
using MscrmTools.WebresourcesManager.UI.Guided;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using XrmTools.UI;

namespace MscrmTools.WebresourcesManager
{
    public partial class MyPluginControl
    {
        private const int StepLoad = 0;
        private const int StepLinks = 1;
        private const int StepReview = 2;
        private const int StepPush = 3;

        private HeaderBar headerBar;
        private StepperBar stepper;
        private FooterBar footerBar;
        private BusyBar busyBar;
        private Panel pagesPanel;
        private PageHost pageLoad;
        private PageHost pageLinks;
        private Panel pageReview;
        private PageHost pagePush;

        private ContextMenuStrip moreMenu;
        private readonly ToolTip tips = new ToolTip();

        // Step 0: Load resources
        private VStack cardRecentSolutions;
        private VStack recentSolutionsList;
        private WrapLabel lblLoadStatus;

        // Step 1: Link files
        private ActionRow rowLinkLocalFiles;
        private ActionRow rowSaveLinksFile;
        private ActionRow rowUseLinksFile;
        private ActionRow rowStopLinksFile;
        private WrapLabel lblLinkWatchSummary;
        private WrapLabel lblBuildCommandSummary;
        private WrapLabel lblEnvironmentSafety;

        // Step 2: Review & edit
        private StatTile tilePending;
        private StatTile tileLinked;
        private StatTile tileDrafts;
        private StatTile tileAll;
        private Panel reviewDockHost;
        private FlatButton btnQuickRefresh;
        private FlatButton btnQuickLinks;
        private FlatButton btnQuickWatch;
        private FlatButton btnQuickChecked;
        private ContextMenuStrip checkedActionsMenu;

        // Step 3: Push
        private WrapLabel lblPushSummary;
        private WrapLabel lblPushTargets;
        private WrapLabel lblPushList;
        private ActionRow rowPushAction;
        private ActionRow rowPushRefresh;

        // More menu items needing dynamic enabled state
        private ToolStripMenuItem miMoreSaveToDisk;
        private ToolStripMenuItem miMoreSaveToDiskRoots;
        private ToolStripMenuItem miMoreUpdateChecked;
        private ToolStripMenuItem miMoreUpdatePublishChecked;
        private ToolStripMenuItem miMoreUpdatePublishAddChecked;
        private ToolStripMenuItem miMoreDeleteChecked;
        private ToolStripMenuItem miMoreExportCsv;
        private ToolStripMenuItem miMoreExportClipboard;
        private ToolStripMenuItem miMoreFindUnused;
        private ToolStripMenuItem miMoreSaveLinksFile;
        private ToolStripMenuItem miMoreStopLinksFile;
        private ToolStripMenuItem miMoreUseLinksFile;
        private ToolStripMenuItem miMoreManageLinks;
        private ToolStripMenuItem miMoreRefreshDisk;
        private ToolStripMenuItem miMoreReload;

        private int currentStep;
        private bool hasLoadedResourcesOnce;
        private string recentSolutionsKey;

        private void InitGuidedUi()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            Font = Look.Body;
            BackColor = Look.Page;
            ForeColor = Look.Ink;

            // Keep the legacy ToolStrip in Controls (hidden) so existing menu handlers and check scripts stay valid
            toolStripMenu.Visible = false;

            stepper = new StepperBar("Load", "Link files", "Review", "Push") { Name = "stepper" };
            stepper.StepClicked += index =>
            {
                if (index == StepLoad || WebresourcesCache.Count > 0)
                {
                    ShowStep(index);
                }
            };

            headerBar = new HeaderBar();
            headerBar.Host(stepper);
            headerBar.Help.Click += (s, e) => ShowHelp();
            tips.SetToolTip(headerBar.ThemeButton, "Switch visual theme (Light, Dark, Midnight, Forest, Sand)");
            tips.SetToolTip(headerBar.Help, "How each feature works (F1)");
            tips.SetToolTip(headerBar.More, "More actions: load, export, links file, panes, and tools");
            tips.SetToolTip(headerBar.Chip, "Currently connected Dataverse environment");

            BuildMoreMenu();
            headerBar.More.Click += (s, e) =>
            {
                UpdateMoreMenuState();
                moreMenu.Show(headerBar.More, new Point(0, headerBar.More.Height));
            };

            busyBar = new BusyBar { Visible = false };
            footerBar = new FooterBar();
            footerBar.Back.Click += (s, e) => OnFooterBack();
            footerBar.Primary.Click += (s, e) => OnFooterPrimary();

            pagesPanel = new Panel
            {
                Name = "pages",
                Dock = DockStyle.Fill,
                BackColor = Look.Page
            };

            BuildStepLoad();
            BuildStepLinks();
            BuildStepReview();
            BuildStepPush();

            pagesPanel.Controls.AddRange(new Control[] { pagePush, pageReview, pageLinks, pageLoad });

            if (Controls.Contains(dpMain))
            {
                Controls.Remove(dpMain);
            }
            dpMain.Dock = DockStyle.Fill;
            reviewDockHost.Controls.Add(dpMain);

            if (!Controls.Contains(noticeBar))
            {
                Controls.Add(noticeBar);
            }
            Controls.Add(busyBar);
            Controls.Add(footerBar);
            Controls.Add(headerBar);
            Controls.Add(pagesPanel);

            ArrangeGuidedDocking();
            RefreshRecentSolutionsList();
            ShowStep(StepLoad);
            Native.WatchTheme(this, RefreshAfterThemeChange);
            RefreshAfterThemeChange();
            ResumeLayout(false);
        }

        private void RefreshAfterThemeChange()
        {
            ApplyDockPanelTheme();
            Native.StyleMenu(moreMenu);
            Native.StyleMenu(checkedActionsMenu);
            Native.StyleMenu(cmsWebresourceTreeview);
            tv?.RefreshTheme();
            if (pud != null && !pud.IsDisposed) Native.ApplyTheme(pud);
            if (rpd != null && !rpd.IsDisposed) Native.ApplyTheme(rpd);
            if (sd != null && !sd.IsDisposed) Native.ApplyTheme(sd);
            if (startPageContent != null && !startPageContent.IsDisposed) Native.ApplyTheme(startPageContent);
            if (dpMain != null && !dpMain.IsDisposed)
            {
                foreach (var doc in dpMain.Documents)
                {
                    if (doc is Control dc && !dc.IsDisposed)
                    {
                        Native.ApplyTheme(dc);
                    }
                }
            }

            Invalidate(true);
        }

        private void ArrangeGuidedDocking()
        {
            if (headerBar == null || footerBar == null || busyBar == null || noticeBar == null || pagesPanel == null)
            {
                return;
            }

            // BringToFront outer-to-inner places outermost bars at highest z-index (docked first) and Fill at index 0
            headerBar.BringToFront();
            footerBar.BringToFront();
            noticeBar.BringToFront();
            busyBar.BringToFront();
            pagesPanel.BringToFront();
        }

        private static VStack MakeCard(string title)
        {
            var card = new VStack
            {
                Card = true,
                Inset = new Padding(Look.Px(20), Look.Px(16), Look.Px(20), Look.Px(16)),
                Gap = Look.Px(4)
            };
            card.Controls.Add(Ui.Strong(title));
            return card;
        }

        private void BuildStepLoad()
        {
            pageLoad = new PageHost { Visible = false };
            var col = pageLoad.Column;

            col.Controls.Add(Ui.Heading("Load web resources"));
            col.Controls.Add(Ui.Muted("Load web resources from your Dataverse environment or open files from a local folder."));

            var cardLoad = MakeCard("Choose where to load from");
            cardLoad.Controls.Add(new ActionRow(
                "Load a solution...",
                "Pick an unmanaged or managed solution from the connected organization.",
                "Choose solution...",
                () =>
                {
                    if (ConfirmDiscardDrafts()) ExecuteMethod(LoadWebresourcesGeneral, true);
                }));
            cardLoad.Controls.Add(new ActionRow(
                "Load all web resources...",
                "Pick web resource types and load them across the organization.",
                "Load all...",
                () =>
                {
                    if (ConfirmDiscardDrafts()) ExecuteMethod(LoadWebresourcesGeneral, false);
                }));
            var rowFolder = new ActionRow(
                "Open a local folder...",
                "Work with web resource files from disk without connecting first.",
                "Open folder...",
                () =>
                {
                    if (ConfirmDiscardDrafts()) LoadFromDisk();
                })
            {
                Divider = false
            };
            cardLoad.Controls.Add(rowFolder);
            col.Controls.Add(cardLoad);

            cardRecentSolutions = MakeCard("Recent solutions");
            cardRecentSolutions.Visible = false;
            recentSolutionsList = new VStack { Gap = Look.Px(4), BackColor = Look.Surface };
            cardRecentSolutions.Controls.Add(recentSolutionsList);
            col.Controls.Add(cardRecentSolutions);

            lblLoadStatus = Ui.Muted(string.Empty);
            col.Controls.Add(lblLoadStatus);
        }

        private void BuildStepLinks()
        {
            pageLinks = new PageHost { Visible = false };
            var col = pageLinks.Column;

            col.Controls.Add(Ui.Heading("Link local files"));
            col.Controls.Add(Ui.Muted("Link loaded web resources to local files so edits in VS Code or another editor are picked up automatically."));

            var cardLinks = MakeCard("Local files & shared team links");
            rowLinkLocalFiles = new ActionRow(
                "Link local files...",
                "Match web resources to files on disk or browse individually.",
                "Link files...",
                ManageFileLinks);
            rowSaveLinksFile = new ActionRow(
                "Save links to a file in your repo...",
                "Write a .links.xml file with relative paths so teammates share the same links.",
                "Save links file...",
                SaveLinksFile);
            rowUseLinksFile = new ActionRow(
                "Use a links file...",
                "Load shared links and an optional build command from a repo links file.",
                "Use links file...",
                UseLinksFile);
            rowStopLinksFile = new ActionRow(
                "Stop using the shared links file",
                "Keep your current local links on this computer only.",
                "Stop using",
                () =>
                {
                    StopUsingLinksFile();
                    RefreshGuidedState();
                })
            {
                Divider = false,
                Visible = false
            };

            cardLinks.Controls.Add(rowLinkLocalFiles);
            cardLinks.Controls.Add(rowSaveLinksFile);
            cardLinks.Controls.Add(rowUseLinksFile);
            cardLinks.Controls.Add(rowStopLinksFile);
            col.Controls.Add(cardLinks);

            var cardStatus = MakeCard("Watch & environment safety");
            lblLinkWatchSummary = Ui.Text("Watch status will appear here once resources are linked.");
            var rowWatchDetails = new ActionRow(
                "Watched folders",
                "Inspect which local folders and recent file saves are being watched.",
                "Watch details...",
                ShowWatchDetails);
            lblBuildCommandSummary = Ui.Muted("Build command: none configured.");
            lblEnvironmentSafety = Ui.Muted("Environment safety: checked before pushing.");
            cardStatus.Controls.Add(lblLinkWatchSummary);
            cardStatus.Controls.Add(rowWatchDetails);
            cardStatus.Controls.Add(lblBuildCommandSummary);
            cardStatus.Controls.Add(lblEnvironmentSafety);
            col.Controls.Add(cardStatus);
        }

        private void BuildStepReview()
        {
            pageReview = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Look.Page,
                Visible = false
            };

            var topSection = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(Look.Px(24), Look.Px(14), Look.Px(24), Look.Px(8)),
                BackColor = Look.Page
            };

            tilePending = new StatTile { Name = "tilePending" };
            tileLinked = new StatTile { Name = "tileLinked" };
            tileDrafts = new StatTile { Name = "tileDrafts" };
            tileAll = new StatTile { Name = "tileAll", Selected = true };

            tilePending.Set(0, "Pending push", Severity.Info);
            tileLinked.Set(0, "Linked to disk", Severity.Info);
            tileDrafts.Set(0, "Unsaved drafts", Severity.Info);
            tileAll.Set(0, "All loaded", Severity.Info);

            tips.SetToolTip(tilePending, "Web resources ready to push; click to view the Pending Updates pane");
            tips.SetToolTip(tileLinked, "Web resources linked to local files; click to view Explorer");
            tips.SetToolTip(tileDrafts, "Web resources with unsaved edits in open tabs");
            tips.SetToolTip(tileAll, "Total loaded web resources; click to focus Explorer");

            tilePending.Click += (s, e) =>
            {
                SelectReviewTile(tilePending);
                pud.ShowDocked();
            };
            tileLinked.Click += (s, e) =>
            {
                SelectReviewTile(tileLinked);
                tv.ShowDocked();
            };
            tileDrafts.Click += (s, e) =>
            {
                SelectReviewTile(tileDrafts);
                tv.ShowDocked();
            };
            tileAll.Click += (s, e) =>
            {
                SelectReviewTile(tileAll);
                tv.ShowDocked();
            };

            var tiles = new TileRow { Dock = DockStyle.Top };
            tiles.Controls.AddRange(new Control[] { tilePending, tileLinked, tileDrafts, tileAll });

            BuildCheckedActionsMenu();

            btnQuickRefresh = Ui.Secondary("Refresh from disk", RefreshAllFromDisk);
            btnQuickLinks = Ui.Secondary("Link files...", ManageFileLinks);
            btnQuickWatch = Ui.Secondary("Watch status...", ShowWatchDetails);
            btnQuickChecked = Ui.Secondary("With ticked ▾", () =>
            {
                checkedActionsMenu.Show(btnQuickChecked, new Point(0, btnQuickChecked.Height));
            });

            btnQuickRefresh.Margin = new Padding(0, Look.Px(8), Look.Px(8), 0);
            btnQuickLinks.Margin = new Padding(0, Look.Px(8), Look.Px(8), 0);
            btnQuickWatch.Margin = new Padding(0, Look.Px(8), Look.Px(8), 0);
            btnQuickChecked.Margin = new Padding(0, Look.Px(8), 0, 0);

            tips.SetToolTip(btnQuickRefresh, "Re-read all linked local files from disk");
            tips.SetToolTip(btnQuickLinks, "Open File links window to link or match local files");
            tips.SetToolTip(btnQuickWatch, "View watched folders and the most recent file change");
            tips.SetToolTip(btnQuickChecked, "Actions for web resources ticked in the explorer");

            var actionsBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                BackColor = Look.Page,
                Padding = new Padding(0, Look.Px(4), 0, Look.Px(2))
            };
            actionsBar.Controls.AddRange(new Control[] { btnQuickRefresh, btnQuickLinks, btnQuickWatch, btnQuickChecked });

            topSection.Controls.Add(actionsBar);
            topSection.Controls.Add(tiles);

            reviewDockHost = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(Look.Px(24), 0, Look.Px(24), Look.Px(10)),
                BackColor = Look.Page
            };

            pageReview.Controls.Add(reviewDockHost);
            pageReview.Controls.Add(topSection);
        }

        private void BuildStepPush()
        {
            pagePush = new PageHost { Visible = false };
            var col = pagePush.Column;

            col.Controls.Add(Ui.Heading("Push changes to Dataverse"));
            col.Controls.Add(Ui.Muted("Compare changed web resources against the organization, check for conflicts, and push safely."));

            var cardSummary = MakeCard("Ready to push");
            lblPushSummary = Ui.Strong("No pending changes yet.");
            lblPushTargets = Ui.Muted(string.Empty);
            lblPushList = Ui.Text(string.Empty);
            cardSummary.Controls.Add(lblPushSummary);
            cardSummary.Controls.Add(lblPushTargets);
            cardSummary.Controls.Add(lblPushList);
            col.Controls.Add(cardSummary);

            var cardActions = MakeCard("Push options");
            rowPushAction = new ActionRow(
                "Review and push changes...",
                "Choose which changed web resources to push, whether to publish, and which dev/test target to use.",
                "Push changes...",
                () => ExecuteMethod(PushChanges));
            rowPushRefresh = new ActionRow(
                "Refresh all from disk",
                "Re-read linked local files first so external edits are included.",
                "Refresh",
                () =>
                {
                    RefreshAllFromDisk();
                    RefreshGuidedState();
                })
            {
                Divider = false
            };
            cardActions.Controls.Add(rowPushAction);
            cardActions.Controls.Add(rowPushRefresh);
            col.Controls.Add(cardActions);
        }

        private void BuildCheckedActionsMenu()
        {
            checkedActionsMenu = new ContextMenuStrip();

            var miSave = new ToolStripMenuItem("Save checked to disk...", null, (s, e) =>
            {
                if (EnsureCheckedResources()) SaveToDisk(WebresourcesCache.Where(r => r?.Node?.Checked == true));
            })
            {
                ToolTipText = "Save checked web resources to a local folder and remember their links"
            };
            var miSaveRoots = new ToolStripMenuItem("Save checked to disk (with roots)...", null, (s, e) =>
            {
                if (EnsureCheckedResources()) SaveToDisk(WebresourcesCache.Where(r => r?.Node?.Checked == true), true);
            })
            {
                ToolTipText = "Save checked web resources preserving publisher/root folders"
            };
            var miUpdate = new ToolStripMenuItem("Update checked in Dataverse", null, (s, e) =>
            {
                if (EnsureCheckedResources())
                {
                    ExecuteMethod(UpdateWebResources, new UpdateResourcesSettings { Webresources = WebresourcesCache.Where(r => r.Node.Checked) });
                }
            })
            {
                ToolTipText = "Upload checked web resources without publishing"
            };
            var miUpdatePub = new ToolStripMenuItem("Update & publish checked", null, (s, e) =>
            {
                if (EnsureCheckedResources())
                {
                    ExecuteMethod(UpdateWebResources, new UpdateResourcesSettings { Webresources = WebresourcesCache.Where(r => r.Node.Checked), Publish = true });
                }
            })
            {
                ToolTipText = "Upload and publish checked web resources"
            };
            var miUpdatePubAdd = new ToolStripMenuItem("Update, publish & add to solution...", null, (s, e) =>
            {
                if (EnsureCheckedResources())
                {
                    ExecuteMethod(UpdateWebResources, new UpdateResourcesSettings { Webresources = WebresourcesCache.Where(r => r.Node.Checked), Publish = true, AddToSolution = true });
                }
            })
            {
                ToolTipText = "Upload, publish, and add checked web resources to a solution"
            };
            var miDelete = new ToolStripMenuItem("Delete checked web resources...", null, (s, e) =>
            {
                if (EnsureCheckedResources()) DeleteWebResources();
            })
            {
                ToolTipText = "Delete the checked web resources from the organization"
            };

            checkedActionsMenu.Items.AddRange(new ToolStripItem[]
            {
                miSave, miSaveRoots, new ToolStripSeparator(),
                miUpdate, miUpdatePub, miUpdatePubAdd, new ToolStripSeparator(),
                miDelete
            });
            Native.StyleMenu(checkedActionsMenu);
        }

        private void BuildMoreMenu()
        {
            moreMenu = new ContextMenuStrip();

            var miLoadSol = new ToolStripMenuItem("Load from solution...", null, (s, e) =>
            {
                if (ConfirmDiscardDrafts()) ExecuteMethod(LoadWebresourcesGeneral, true);
            })
            {
                ToolTipText = "Pick a solution from the organization and load its web resources"
            };
            var miLoadAll = new ToolStripMenuItem("Load all web resources...", null, (s, e) =>
            {
                if (ConfirmDiscardDrafts()) ExecuteMethod(LoadWebresourcesGeneral, false);
            })
            {
                ToolTipText = "Load web resources across the organization by type"
            };
            miMoreReload = new ToolStripMenuItem("Reload current selection", null, (s, e) =>
            {
                if (ConfirmDiscardDrafts() && lastSettings != null) LoadWebresources(lastSettings);
            })
            {
                ToolTipText = "Reload the current solution or web resource selection"
            };
            var miOpenFolder = new ToolStripMenuItem("Open a local folder...", null, (s, e) =>
            {
                if (ConfirmDiscardDrafts()) LoadFromDisk();
            })
            {
                ToolTipText = "Open web resource files from a local folder"
            };

            miMoreRefreshDisk = new ToolStripMenuItem("Refresh all from disk", null, (s, e) => RefreshAllFromDisk())
            {
                ToolTipText = "Re-read all linked local files from disk"
            };
            miMoreManageLinks = new ToolStripMenuItem("Link local files...", null, (s, e) => ManageFileLinks())
            {
                ToolTipText = "Open File links to match loaded web resources with local files"
            };
            miMoreSaveLinksFile = new ToolStripMenuItem("Save links to a file in your repo...", null, (s, e) => SaveLinksFile())
            {
                ToolTipText = "Write shared relative links to a .links.xml file in your repo"
            };
            miMoreUseLinksFile = new ToolStripMenuItem("Use a links file...", null, (s, e) => UseLinksFile())
            {
                ToolTipText = "Apply shared links and build settings from a .links.xml file"
            };
            miMoreStopLinksFile = new ToolStripMenuItem("Stop using links file", null, (s, e) =>
            {
                StopUsingLinksFile();
                RefreshGuidedState();
            })
            {
                ToolTipText = "Stop reading links from the shared links file"
            };
            var miWatch = new ToolStripMenuItem("Watched files...", null, (s, e) => ShowWatchDetails())
            {
                ToolTipText = "Show watched local folders and recent file events"
            };

            miMoreSaveToDisk = new ToolStripMenuItem("Save checked to disk...", null, (s, e) =>
            {
                if (EnsureCheckedResources()) SaveToDisk(WebresourcesCache.Where(r => r?.Node?.Checked == true));
            })
            {
                ToolTipText = "Save checked web resources to a folder"
            };
            miMoreSaveToDiskRoots = new ToolStripMenuItem("Save checked to disk (with roots)...", null, (s, e) =>
            {
                if (EnsureCheckedResources()) SaveToDisk(WebresourcesCache.Where(r => r?.Node?.Checked == true), true);
            })
            {
                ToolTipText = "Save checked web resources keeping root folder names"
            };
            miMoreUpdateChecked = new ToolStripMenuItem("Update checked in Dataverse", null, (s, e) =>
            {
                if (EnsureCheckedResources())
                {
                    ExecuteMethod(UpdateWebResources, new UpdateResourcesSettings { Webresources = WebresourcesCache.Where(r => r.Node.Checked) });
                }
            })
            {
                ToolTipText = "Upload checked web resources without publishing"
            };
            miMoreUpdatePublishChecked = new ToolStripMenuItem("Update & publish checked", null, (s, e) =>
            {
                if (EnsureCheckedResources())
                {
                    ExecuteMethod(UpdateWebResources, new UpdateResourcesSettings { Webresources = WebresourcesCache.Where(r => r.Node.Checked), Publish = true });
                }
            })
            {
                ToolTipText = "Upload and publish checked web resources"
            };
            miMoreUpdatePublishAddChecked = new ToolStripMenuItem("Update, publish & add to solution...", null, (s, e) =>
            {
                if (EnsureCheckedResources())
                {
                    ExecuteMethod(UpdateWebResources, new UpdateResourcesSettings { Webresources = WebresourcesCache.Where(r => r.Node.Checked), Publish = true, AddToSolution = true });
                }
            })
            {
                ToolTipText = "Upload, publish, and add checked web resources to a solution"
            };
            miMoreDeleteChecked = new ToolStripMenuItem("Delete checked web resources...", null, (s, e) =>
            {
                if (EnsureCheckedResources()) DeleteWebResources();
            })
            {
                ToolTipText = "Delete checked web resources from the organization"
            };

            miMoreFindUnused = new ToolStripMenuItem("Find unused web resources...", null, (s, e) => ExecuteMethod(FindUnusedResources))
            {
                ToolTipText = "Find loaded web resources that have no reported dependencies"
            };
            miMoreExportCsv = new ToolStripMenuItem("Export checked to CSV", null, (s, e) => Export(true))
            {
                ToolTipText = "Copy comma-separated list of checked web resources"
            };
            miMoreExportClipboard = new ToolStripMenuItem("Export checked to clipboard", null, (s, e) => Export(false))
            {
                ToolTipText = "Copy tab-separated list of checked web resources"
            };

            var miPanes = new ToolStripMenuItem("Panes")
            {
                ToolTipText = "Show or dock Explorer, Pending updates, Properties, or Settings"
            };
            miPanes.DropDownItems.Add(new ToolStripMenuItem("Webresources explorer", null, (s, e) =>
            {
                ShowStep(StepReview);
                tv.ShowDocked();
            })
            { ToolTipText = "Show Webresources explorer pane" });
            miPanes.DropDownItems.Add(new ToolStripMenuItem("Pending updates", null, (s, e) =>
            {
                ShowStep(StepReview);
                pud.ShowDocked();
            })
            { ToolTipText = "Show Pending updates pane" });
            miPanes.DropDownItems.Add(new ToolStripMenuItem("Properties", null, (s, e) =>
            {
                ShowStep(StepReview);
                rpd.ShowDocked();
            })
            { ToolTipText = "Show Web resource properties pane" });
            miPanes.DropDownItems.Add(new ToolStripMenuItem("Settings", null, (s, e) =>
            {
                ShowStep(StepReview);
                sd.ShowDocked();
            })
            { ToolTipText = "Show Settings pane" });

            moreMenu.Items.AddRange(new ToolStripItem[]
            {
                miLoadSol, miLoadAll, miMoreReload, miOpenFolder,
                new ToolStripSeparator(),
                miMoreRefreshDisk, miMoreManageLinks, miMoreSaveLinksFile, miMoreUseLinksFile, miMoreStopLinksFile, miWatch,
                new ToolStripSeparator(),
                miMoreSaveToDisk, miMoreSaveToDiskRoots, miMoreUpdateChecked, miMoreUpdatePublishChecked, miMoreUpdatePublishAddChecked, miMoreDeleteChecked,
                new ToolStripSeparator(),
                miMoreFindUnused, miMoreExportCsv, miMoreExportClipboard,
                new ToolStripSeparator(),
                miPanes,
                new ToolStripSeparator(),
                ThemeToggleButton.CreateThemeSubmenu()
            });
            Native.StyleMenu(moreMenu);
        }

        private bool EnsureCheckedResources()
        {
            if (tv.CheckedWebresources.Count > 0)
            {
                return true;
            }

            ShowNotice(Severity.Info, @"Check web resources in the explorer first.");
            return false;
        }

        private void SelectReviewTile(StatTile active)
        {
            tilePending.Selected = active == tilePending;
            tileLinked.Selected = active == tileLinked;
            tileDrafts.Selected = active == tileDrafts;
            tileAll.Selected = active == tileAll;
        }

        private void ShowStep(int step)
        {
            currentStep = Math.Max(StepLoad, Math.Min(StepPush, step));
            pageLoad.Visible = currentStep == StepLoad;
            pageLinks.Visible = currentStep == StepLinks;
            pageReview.Visible = currentStep == StepReview;
            pagePush.Visible = currentStep == StepPush;
            RefreshGuidedState();
        }

        private void OnFooterBack()
        {
            if (currentStep > StepLoad)
            {
                ShowStep(currentStep - 1);
            }
        }

        private void OnFooterPrimary()
        {
            switch (currentStep)
            {
                case StepLoad:
                    if (WebresourcesCache.Count > 0) ShowStep(StepLinks);
                    break;
                case StepLinks:
                    if (WebresourcesCache.Count > 0) ShowStep(StepReview);
                    break;
                case StepReview:
                    if (WebresourcesCache.Count > 0) ShowStep(StepPush);
                    break;
                case StepPush:
                    ExecuteMethod(PushChanges);
                    break;
            }
        }

        private void UpdateMoreMenuState()
        {
            var hasResources = WebresourcesCache.Count > 0;
            var linksFile = settings?.SharedLinksFile;
            var usingLinks = !string.IsNullOrWhiteSpace(linksFile);

            miMoreReload.Enabled = lastSettings != null;
            miMoreRefreshDisk.Enabled = hasResources;
            miMoreManageLinks.Enabled = hasResources;
            miMoreUseLinksFile.Enabled = hasResources;
            miMoreSaveLinksFile.Enabled = hasResources && !usingLinks;
            miMoreSaveLinksFile.Text = usingLinks ? $"Links shared in {Path.GetFileName(linksFile)}" : "Save links to a file in your repo...";
            miMoreStopLinksFile.Visible = usingLinks;
            miMoreStopLinksFile.Text = usingLinks ? $"Stop using {Path.GetFileName(linksFile)}" : "Stop using links file";

            miMoreSaveToDisk.Enabled = hasResources;
            miMoreSaveToDiskRoots.Enabled = hasResources;
            miMoreUpdateChecked.Enabled = hasResources;
            miMoreUpdatePublishChecked.Enabled = hasResources;
            miMoreUpdatePublishAddChecked.Enabled = hasResources;
            miMoreDeleteChecked.Enabled = hasResources;
            miMoreFindUnused.Enabled = hasResources;
            miMoreExportCsv.Enabled = hasResources;
            miMoreExportClipboard.Enabled = hasResources;
        }

        private void RefreshRecentSolutionsList()
        {
            if (recentSolutionsList == null)
            {
                return;
            }

            var recents = (settings?.RecentSolutions ?? new List<RecentSolution>()).Take(MaxRecentSolutions).ToList();
            var key = string.Join("|", recents.Select(r => r.Id + ":" + r.Name));
            if (key == recentSolutionsKey)
            {
                cardRecentSolutions.Visible = recents.Count > 0;
                return;
            }

            recentSolutionsKey = key;
            recentSolutionsList.Controls.Clear();
            cardRecentSolutions.Visible = recents.Count > 0;

            for (var i = 0; i < recents.Count; i++)
            {
                var recent = recents[i];
                var row = new ActionRow(
                    recent.Name,
                    recent.LoadAllWebresources ? "All selected types" : "Recent solution",
                    "Open",
                    () => OpenRecentSolution(recent))
                {
                    Divider = i < recents.Count - 1
                };
                recentSolutionsList.Controls.Add(row);
            }
        }

        private void RefreshWatchLabels(int linkedFiles)
        {
            if (lblLinkWatchSummary == null)
            {
                return;
            }

            lblLinkWatchSummary.Text = settings?.WatchLinkedFiles == true
                ? (linkedFiles > 0 ? $"Watching {linkedFiles} linked local file(s) for changes." : "File watching is on, waiting for linked local files.")
                : "File watching is off in Settings.";
        }

        private void RefreshGuidedEnvironment()
        {
            if (headerBar == null)
            {
                return;
            }

            if (ConnectionDetail == null)
            {
                headerBar.Chip.Set("Not connected", Severity.Info);
                return;
            }

            var name = ConnectionDetail.ConnectionName ?? ConnectionDetail.OrganizationFriendlyName ?? "Connected";
            var envType = settings?.GetEnvironmentType(ConnectionDetail.WebApplicationUrl);
            var tone = envType == null ? Severity.Info : envType.IsDevOrTest ? Severity.Good : Severity.Warn;
            var suffix = envType == null ? string.Empty : envType.IsDevOrTest ? " (dev/test)" : " (production)";
            headerBar.Chip.Set(name + suffix, tone);
        }

        private void RefreshGuidedState()
        {
            if (stepper == null || footerBar == null)
            {
                return;
            }

            List<Webresource> resources;
            try
            {
                resources = GetWebresourcesSnapshot();
            }
            catch
            {
                return;
            }

            var total = resources.Count;
            var hasResources = total > 0;
            var pending = resources.Count(r => r != null && r.State == WebresourceState.Saved);
            var linked = resources.Count(r => r != null && !string.IsNullOrEmpty(r.FilePath));
            var drafts = resources.Count(r => r != null && r.State == WebresourceState.Draft);

            // Auto-advance StepLoad -> StepReview when web resources are loaded for the first time
            if (hasResources && !hasLoadedResourcesOnce)
            {
                hasLoadedResourcesOnce = true;
                if (currentStep == StepLoad)
                {
                    currentStep = StepReview;
                    pageLoad.Visible = false;
                    pageLinks.Visible = false;
                    pageReview.Visible = true;
                    pagePush.Visible = false;
                }
            }
            else if (!hasResources)
            {
                hasLoadedResourcesOnce = false;
                if (currentStep != StepLoad)
                {
                    currentStep = StepLoad;
                    pageLoad.Visible = true;
                    pageLinks.Visible = false;
                    pageReview.Visible = false;
                    pagePush.Visible = false;
                }
            }

            stepper.Set(currentStep, new[] { true, hasResources, hasResources, hasResources });
            RefreshGuidedEnvironment();
            RefreshRecentSolutionsList();

            tilePending.Set(pending, "Pending push", pending > 0 ? Severity.Warn : Severity.Info);
            tileLinked.Set(linked, "Linked to disk", linked > 0 ? Severity.Good : Severity.Info);
            tileDrafts.Set(drafts, "Unsaved drafts", drafts > 0 ? Severity.Warn : Severity.Info);
            tileAll.Set(total, "All loaded", Severity.Info);

            lblLoadStatus.Text = hasResources
                ? $"{total} web resource(s) loaded ({pending} pending push, {linked} linked to disk)."
                : "No web resources loaded yet.";

            rowLinkLocalFiles.Description = hasResources
                ? $"{linked} of {total} web resource(s) linked to local files."
                : "Open web resources first, then link them to local files.";
            rowLinkLocalFiles.Button.Enabled = hasResources;

            var linksFile = settings?.SharedLinksFile;
            var usingLinks = !string.IsNullOrWhiteSpace(linksFile);
            rowSaveLinksFile.Button.Enabled = hasResources && !usingLinks;
            rowSaveLinksFile.Description = usingLinks
                ? $"Currently sharing links via {Path.GetFileName(linksFile)}."
                : "Write a .links.xml file with relative paths so teammates share the same links.";
            rowUseLinksFile.Button.Enabled = hasResources;
            rowStopLinksFile.Visible = usingLinks;
            rowStopLinksFile.TitleLabel.Text = usingLinks ? $"Stop using {Path.GetFileName(linksFile)}" : "Stop using the shared links file";

            var watched = fileWatcher?.WatchedFiles.Count ?? 0;
            lblLinkWatchSummary.Text = settings?.WatchLinkedFiles == true
                ? (watched > 0 ? $"Watching {watched} linked local file(s) for changes." : "File watching is on, waiting for linked local files.")
                : "File watching is off in Settings.";
            var buildCmd = GetBuildCommand();
            lblBuildCommandSummary.Text = buildCmd == null || string.IsNullOrWhiteSpace(buildCmd.Item1)
                ? "Build command: none configured."
                : $"Build command before push: {buildCmd.Item1}";

            var connName = ConnectionDetail?.ConnectionName ?? ConnectionDetail?.OrganizationFriendlyName;
            var envType = ConnectionDetail == null ? null : settings?.GetEnvironmentType(ConnectionDetail.WebApplicationUrl);
            lblEnvironmentSafety.Text = envType == null
                ? (string.IsNullOrEmpty(connName) ? "Environment: not connected." : $"Environment: {connName} (type checked when pushing).")
                : (envType.IsDevOrTest ? $"Environment: {connName} (dev or test)." : $"Environment: {connName} (production — direct pushes require another dev/test target).");

            btnQuickRefresh.Enabled = hasResources;
            btnQuickLinks.Enabled = hasResources;
            btnQuickChecked.Enabled = hasResources;

            var pendingNames = resources
                .Where(r => r != null && r.State == WebresourceState.Saved)
                .Select(r => r.Name)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
            lblPushSummary.Text = pending > 0
                ? $"{pending} changed web resource(s) ready to push."
                : "No changed web resources ready to push yet.";
            lblPushTargets.Text = lblEnvironmentSafety.Text + (drafts > 0 ? $" Note: {drafts} unsaved draft tab(s) — save with Ctrl+S to include them." : string.Empty);
            lblPushList.Text = pendingNames.Count == 0
                ? "Edit web resources in Step 3 (Review) or save linked local files, then return here to push."
                : string.Join(Environment.NewLine, pendingNames.Take(10)) + (pendingNames.Count > 10 ? $"{Environment.NewLine}... and {pendingNames.Count - 10} more" : string.Empty);
            rowPushAction.Button.Enabled = hasResources;
            rowPushRefresh.Button.Enabled = hasResources;

            footerBar.Back.Visible = currentStep > StepLoad;
            switch (currentStep)
            {
                case StepLoad:
                    footerBar.Primary.Text = "Next: Link files";
                    footerBar.Primary.Enabled = hasResources;
                    footerBar.Hint = hasResources ? $"{total} web resource(s) loaded." : "Load a solution, all resources, or a local folder first.";
                    break;
                case StepLinks:
                    footerBar.Primary.Text = "Next: Review";
                    footerBar.Primary.Enabled = hasResources;
                    footerBar.Hint = $"{linked} linked to local files.";
                    break;
                case StepReview:
                    footerBar.Primary.Text = pending > 0 ? $"Next: Push ({pending})" : "Next: Push";
                    footerBar.Primary.Enabled = hasResources;
                    footerBar.Hint = pending > 0
                        ? $"{pending} pending change(s) ready for Push."
                        : "Double-click any web resource in the explorer to open or edit it.";
                    break;
                case StepPush:
                    footerBar.Primary.Text = pending > 0 ? $"Push {pending} change(s)..." : "Push changes...";
                    footerBar.Primary.Enabled = pending > 0;
                    footerBar.Hint = pending > 0
                        ? "Opens the push review window with conflict check and publish options."
                        : "Save changes or refresh linked local files first.";
                    break;
            }
        }
    }
}
