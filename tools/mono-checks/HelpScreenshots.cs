using System; using System.Diagnostics; using System.Linq; using System.Reflection; using System.Windows.Forms; using System.Drawing;
using MscrmTools.WebresourcesManager; using MscrmTools.WebresourcesManager.AppCode; using MscrmTools.WebresourcesManager.Forms;
class T {
  static void Pump(int n = 10) { for (int i = 0; i < n; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); } }
  static void Snap(string file) { Pump(); Process.Start("import", "-window root " + file).WaitForExit(); }
  [STAThread] static void Main(string[] a) {
    string dir = a[0];
    var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(0,0), Size = new Size(1280, 800), BackColor = Color.White };
    var c = new MyPluginControl { Dock = DockStyle.Top, Height = 40 }; f.Controls.Add(c);
    var h = new HelpDialog(); h.TopLevel = false; h.FormBorderStyle = FormBorderStyle.None; h.Location = new Point(0, 40); h.Size = new Size(1270, 720);
    f.Controls.Add(h); h.Visible = true; f.Show(); Pump();
    h.SelectTopic("Getting started"); Snap(dir + "/1-help-getting-started.png");
    h.SelectTopic("Pushing to another environment"); Snap(dir + "/2-help-environments.png");
    var search = h.Controls.OfType<SplitContainer>().First().Panel1.Controls[0].Controls.OfType<TextBox>().First();
    search.Text = "build"; Pump(); Snap(dir + "/3-help-search-build.png");
    var lb = h.Controls.OfType<SplitContainer>().First().Panel1.Controls[0].Controls.OfType<ListBox>().First();
    Console.WriteLine("search 'build' -> " + string.Join(" | ", lb.Items.Cast<object>()));
    search.Text = "zzzz"; Pump(); Console.WriteLine("no match -> " + lb.Items.Count);
    search.Text = ""; Pump(); Console.WriteLine("topics: " + lb.Items.Count);
    var view = (ToolStripDropDownItem)c.GetType().GetField("tsddWindow", BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);
    view.ShowDropDown(); Snap(dir + "/4-view-menu.png"); view.HideDropDown();
    f.Close();
  }
}
