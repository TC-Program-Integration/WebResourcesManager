using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.AppCode.Args;
using MscrmTools.WebresourcesManager.UI.Guided;
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using XrmTools.UI;

namespace MscrmTools.WebresourcesManager.CustomControls
{
    /// <summary>
    /// Explorer node of a web resource. Its color, font and tooltip follow the state of the web
    /// resource: blue when changed and not pushed, red with unsaved edits, gray italic when not linked
    /// </summary>
    public class WebresourceNode : TreeNode
    {
        private readonly int draftImageIndex;
        private readonly int syncedImageIndex;

        public WebresourceNode(Webresource resource, int draftImageIndex, int syncedImageIndex, Settings settings)
        {
            this.draftImageIndex = draftImageIndex;
            this.syncedImageIndex = syncedImageIndex;

            Resource = resource;
            Resource.StateChanged += Resource_StateChanged;
            Resource.SavedToDisk += Resource_SavedToDisk;

            ImageIndex = Resource.Synced ? syncedImageIndex : draftImageIndex;
            SelectedImageIndex = Resource.Synced ? syncedImageIndex : draftImageIndex;
            Text = resource.Name.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Last();
            if (resource.HasExtensionlessMappingFile && settings.SyncMatchingJsFilesAsExtensionless)
            {
                Text = System.IO.Path.GetFileNameWithoutExtension(Text ?? string.Empty);
            }
            Name = Text;
            UpdateLinkMarker();
        }

        /// <summary>
        /// The web resource shown by this node
        /// </summary>
        public Webresource Resource { get; }

        /// <summary>
        /// Shows web resources that are not linked to a local file in italic, and the
        /// linked file in the node tooltip
        /// </summary>
        public void UpdateLinkMarker()
        {
            var filePath = Resource.FilePath;
            var isLinked = !string.IsNullOrEmpty(filePath);

            var link = !isLinked ? "Not linked to a local file"
                : System.IO.File.Exists(filePath) ? $"Local file: {filePath}"
                : $"Local file: {filePath} (file missing)";

            var state = Resource.State == WebresourceState.Saved ? "Changed, not pushed to the organization yet"
                : Resource.State == WebresourceState.Draft ? "Unsaved edits in the tool"
                : Resource.Id == System.Guid.Empty ? "Not on the organization yet"
                : null;

            ToolTipText = state == null ? link : $"{link}\n{state}";

            if (TreeView != null)
            {
                NodeFont = isLinked ? null : GetUnlinkedFont(TreeView.Font);
            }
        }

        private static Font unlinkedFont;
        private static Font unlinkedFontBase;

        /// <summary>
        /// Italic version of the tree font, created once and shared by every unlinked node
        /// </summary>
        private static Font GetUnlinkedFont(Font treeFont)
        {
            if (unlinkedFont == null || !Equals(unlinkedFontBase, treeFont))
            {
                unlinkedFontBase = treeFont;
                unlinkedFont = new Font(treeFont, FontStyle.Italic);
            }

            return unlinkedFont;
        }

        /// <summary>
        /// The local file changed (linked or unlinked): update the italic marker and the tooltip
        /// </summary>
        private void Resource_SavedToDisk(object sender, ResourceEventArgs e)
        {
            var treeView = TreeView;
            if (treeView != null && treeView.InvokeRequired)
            {
                treeView.Invoke(new Action(UpdateLinkMarker));
            }
            else
            {
                UpdateLinkMarker();
            }
        }

        public void RefreshColor()
        {
            ForeColor = Resource.State == WebresourceState.Saved ? Theme.RowReady :
                Resource.State == WebresourceState.Draft ? Theme.RowConflict : Look.Ink;
        }

        /// <summary>
        /// Color and tooltip follow the state of the web resource
        /// </summary>
        private void Resource_StateChanged(object sender, StateEventArgs e)
        {
            ((Webresource)sender).Node.TreeView?.Invoke(new Action(() =>
            {
                ImageIndex = Resource.Synced ? syncedImageIndex : draftImageIndex;
                SelectedImageIndex = Resource.Synced ? syncedImageIndex : draftImageIndex;

                RefreshColor();

                (Parent as FolderNode)?.SetFolderColor();
                UpdateLinkMarker();
            }));
        }
    }
}