using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.AppCode.Args;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using WeifenLuo.WinFormsUI.Docking;
using XrmTools.UI;

namespace MscrmTools.WebresourcesManager.Forms
{
    /// <summary>
    /// Start page in the document area, shown while no web resource is loaded and hidden once some are.
    /// Closing it hides it; it is shown again when the list becomes empty.
    /// </summary>
    internal class StartPageContent : DockContent
    {
        private readonly Action<StartAction, RecentSolution> onAction;
        private readonly StartPage page;

        /// <param name="onAction">Runs the start action picked by the user (the same actions as the explorer used to offer)</param>
        public StartPageContent(Action<StartAction, RecentSolution> onAction)
        {
            this.onAction = onAction;

            HideOnClose = true;
            ShowHint = DockState.Document;
            TabText = @"Start";
            Text = @"Start";

            page = new StartPage
            {
                Dock = DockStyle.Fill,
                Title = @"Web Resources Manager",
                Intro = @"Load web resources, edit them, then push your changes back to the organization."
            };
            page.AddStep(@"Connect to an organization in XrmToolBox (the connection bar of the tool).");
            page.AddStep(@"Load web resources of one solution.",
                @"Load a solution...", () => onAction(StartAction.OpenSolution, null));
            page.AddStep(@"Or load every web resource of the organization.",
                @"Load all web resources...", () => onAction(StartAction.OpenAll, null));
            page.AddStep(@"Or open the files of a local folder, without the organization.",
                @"Open a local folder...", () => onAction(StartAction.OpenFolder, null));
            page.AddStep(@"Edit them: open a web resource from the explorer. Link it to a local file with Link local files and saved files are picked up automatically.");
            page.AddStep(@"Push changes: review what changed, compare it and push it to the organization.");
            page.AddStep(@"Read the help for each feature (F1).", @"Open the help", () => onAction(StartAction.Help, null));

            Controls.Add(page);
            UI.Guided.Native.WatchTheme(this);
        }

        /// <summary>Lists the recent solutions, most recent first</summary>
        /// <param name="recents">Recent solutions from the settings. Null or empty hides the list</param>
        public void SetRecent(IEnumerable<RecentSolution> recents)
        {
            var items = (recents ?? Enumerable.Empty<RecentSolution>())
                .Select(r => (Text: r.Name, OnClick: (Action)(() => onAction(StartAction.OpenRecent, r))))
                .ToList();
            page.SetRecent(@"Recent solutions", items);
        }
    }
}
