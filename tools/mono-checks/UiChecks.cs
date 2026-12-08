// UI asserts for the guided 4-step UI: header/stepper/footer chrome, tooltips on every menu item,
// Load step shown before web resources are loaded and Review step after, 4 StatTiles,
// no overlap or overflow at 1000 px, and the NoticeStrip showing a message.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Xrm.Sdk;
using MscrmTools.WebresourcesManager;
using MscrmTools.WebresourcesManager.AppCode;
using MscrmTools.WebresourcesManager.UI.Guided;
using WeifenLuo.WinFormsUI.Docking;

class UiChecks
{
    static int fails;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (!ok) fails++;
    }

    static void Pump(int n)
    {
        for (var i = 0; i < n; i++)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(50);
        }
    }

    static object Field(object o, string name)
    {
        return o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
    }

    static void CheckMenuTooltips(ToolStripItemCollection items, string prefix, List<string> missing)
    {
        foreach (ToolStripItem item in items)
        {
            if (item is ToolStripSeparator || item.Tag is RecentSolution) continue;
            if (string.IsNullOrWhiteSpace(item.ToolTipText))
            {
                missing.Add(prefix + item.Text);
            }
            if (item is ToolStripDropDownItem dropDown && dropDown.DropDownItems.Count > 0)
            {
                CheckMenuTooltips(dropDown.DropDownItems, prefix + item.Text + " > ", missing);
            }
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        Settings.KeepInMemory = true;
        var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), Size = new Size(1000, 700) };
        var c = new MyPluginControl { Dock = DockStyle.Fill };
        form.Controls.Add(c);
        form.Show();
        Pump(10);

        var header = (HeaderBar)Field(c, "headerBar");
        var stepper = (StepperBar)Field(c, "stepper");
        var footer = (FooterBar)Field(c, "footerBar");
        var pageLoad = (Control)Field(c, "pageLoad");
        var pageReview = (Control)Field(c, "pageReview");
        var startPage = (DockContent)Field(c, "startPageContent");
        var moreMenu = (ContextMenuStrip)Field(c, "moreMenu");
        var checkedMenu = (ContextMenuStrip)Field(c, "checkedActionsMenu");
        var strip = (ToolStrip)Field(c, "toolStripMenu");

        // 1. Every menu item has a tooltip
        var missing = new List<string>();
        CheckMenuTooltips(moreMenu.Items, "More > ", missing);
        CheckMenuTooltips(checkedMenu.Items, "With ticked > ", missing);
        CheckMenuTooltips(strip.Items, "Legacy toolbar > ", missing);
        Check(missing.Count == 0, "every menu and toolbar item has a tooltip" + (missing.Count > 0 ? ": " + string.Join(", ", missing) : string.Empty));

        // 2. Step 0 (Load) visible before data, Step 2 (Review) shown once web resources are loaded
        Check(stepper.Current == 0 && pageLoad.Visible && !pageReview.Visible && !footer.Back.Visible && !footer.Primary.Enabled,
            "load step shown at step 0 before data");

        var settings = (Settings)Field(c, "settings");
        var e = new Entity("webresource", Guid.NewGuid());
        e["name"] = "new_/ui.js";
        e["webresourcetype"] = new OptionSetValue(3);
        e["content"] = "eA==";
        c.WebresourcesCache.Add(new Webresource(e, c, settings));
        Pump(10);

        Check(stepper.Current == 2 && pageReview.Visible && !pageLoad.Visible && !startPage.Visible && footer.Primary.Enabled,
            "review step shown at step 2 once web resources are loaded");

        var tilePending = (StatTile)Field(c, "tilePending");
        var tileLinked = (StatTile)Field(c, "tileLinked");
        var tileDrafts = (StatTile)Field(c, "tileDrafts");
        var tileAll = (StatTile)Field(c, "tileAll");
        Check(tilePending.Visible && tileLinked.Visible && tileDrafts.Visible && tileAll.Visible && tileAll.Value == 1 && tileAll.Caption == "All loaded",
            "4 stat tiles visible on review step");

        // 3. Guided header, stepper, env chip and footer fit without overlap at 1000 px
        form.Width = 1000;
        Pump(10);
        Check(header.Visible && stepper.Right <= header.Chip.Left
            && header.Chip.Right <= header.Help.Left
            && header.Help.Right <= header.More.Left
            && header.More.Right <= header.ClientSize.Width,
            "guided header fits at 1000 px without overlap");
        Check(footer.Visible && footer.Back.Right < footer.Primary.Left && footer.Primary.Right <= footer.ClientSize.Width,
            "guided footer fits at 1000 px");

        // 4. NoticeStrip shows an information or error message without a modal box
        var notice = (NoticeStrip)Field(c, "noticeBar");
        c.GetType().GetMethod("ShowNotice", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(c, new object[] { Enum.Parse(Type.GetType("XrmTools.UI.Severity, " + typeof(MyPluginControl).Assembly.GetName().Name, true), "Info"), "UI check message" });
        Pump(5);
        Check(notice.Visible && notice.CurrentText == "UI check message", "notice bar shows the message");

        // 5. Theme toggle button and all 5 themes update the UI cleanly
        Check(header.ThemeButton != null && header.ThemeButton.Visible && header.ThemeButton.Right <= header.Chip.Left,
            "header exposes theme toggle button to the left of env chip");
        XrmTools.UI.Theme.KeepInMemory = true;
        try
        {
            var tv = (Control)Field(c, "tv");
            var dpMain = (DockPanel)Field(c, "dpMain");
            foreach (var kind in XrmTools.UI.Theme.ExplicitThemes)
            {
                XrmTools.UI.Theme.SetTheme(kind, save: false);
                Pump(3);
                var expected = XrmTools.UI.Theme.ForKind(kind);
                Check(c.BackColor.ToArgb() == expected.Page.ToArgb(), "theme " + kind + " updates WebResourcesManager Page background");
                Check(tv.BackColor.ToArgb() == expected.Page.ToArgb(), "theme " + kind + " updates WebresourcesTreeView background");
                Check(dpMain.DockBackColor.ToArgb() == expected.Page.ToArgb(), "theme " + kind + " updates DockPanel background");
            }
        }
        finally
        {
            XrmTools.UI.Theme.SetTheme(XrmTools.UI.ThemeKind.System, save: false);
        }

        Console.WriteLine(fails == 0 ? "ALL PASSED" : fails + " FAILED");
        form.Close();
    }
}
