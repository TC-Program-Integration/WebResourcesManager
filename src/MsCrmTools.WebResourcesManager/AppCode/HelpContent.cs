using System.Collections.Generic;

namespace MscrmTools.WebresourcesManager.AppCode
{
    /// <summary>One page of the Help tab</summary>
    public class HelpTopic
    {
        public HelpTopic(string title, string body)
        {
            Title = title;
            Body = body;
        }

        /// <summary>
        /// Lines of text: "## " starts a heading, "- " a bullet, "1. " a numbered step, "> " a tip;
        /// **text** is bold
        /// </summary>
        public string Body { get; }

        /// <summary>
        /// Title shown in the list of topics
        /// </summary>
        public string Title { get; }

        public override string ToString() => Title;
    }

    /// <summary>The help shown in the tool, written for teammates who start using it</summary>
    public static class HelpContent
    {
        public static readonly IReadOnlyList<HelpTopic> Topics = new List<HelpTopic>
        {
            new HelpTopic("Getting started", @"
The Web Resources Manager lets you work on your web resources in your own editor and push them to Dataverse in a few clicks.

## The usual day
1. **Load web resources** > **Web resources of a solution...** and pick the solution you work on. Next time, it reopens by itself.
2. Use **Link local files** once to link each web resource to its file in your repo. Links are remembered.
3. Edit and save the files in your editor. The tool sees the saved changes and marks those web resources as changed.
4. Click **Push changes** to review, compare and push them, then publish.

## The explorer
The explorer on the left lists the web resources you opened, in their folders. Its colors tell you their state:
- **Blue**: changed and not pushed to the organization yet.
- **Red**: unsaved edits in the tool's own editor.
- **Gray italic**: not linked to a local file.

Right-click a web resource or a folder for everything you can do with it. Hover a web resource to see its state and its local file.

> Tip: tick web resources in the explorer, then use the **With ticked items** menu to push, save or delete them together.

The start page in the document area shows these steps while nothing is loaded. It hides itself once web resources are loaded."),

            new HelpTopic("Opening web resources", @"
Everything starts from the **Load web resources** menu.

- **Web resources of a solution...**: the web resources of one solution. This is what you will use most.
- **All web resources of the organization...**: every web resource you are allowed to see. Slower on big organizations.
- **Reload**: reads the same set again from the organization.
- **Recent solutions**: the last solutions you opened, one click away. They are also on the start page.
- **Local folder...**: opens files from a folder without connecting them to a solution, to create new web resources.

The last solution reopens when the tool opens. Turn this off with **Reopen last solution** in Settings.

> Opening again while you have unsaved edits in the tool asks you first, so nothing is lost."),

            new HelpTopic("Linking local files", @"
A link tells the tool which file of your computer holds each web resource. Links are remembered for each connection.

## Link local files window
Click **Link local files** in the toolbar.
- **Auto-match from folder...**: pick the root of your repo, and the tool proposes a file for each web resource by name. Untick the proposals you don't want.
- Double-click a row, or drop a file on it, to link it by hand. Dropping several files links each one to the web resource with the matching name.
- **Unlink** removes a link; **Open folder** shows the file in Explorer.
- Nothing changes until you click **Save**.

## One at a time
Right-click a web resource > **Link to a local file...**. Right-click a folder > **Link to a local folder...** to link everything inside it at once.

> A link whose file was moved or deleted shows the web resource in gray italic again. Link it again from the same window."),

            new HelpTopic("Sharing links with the team", @"
Instead of every teammate linking files one by one, save the links in a file of your repo. Its paths are relative to that file, so they work on every computer.

## Create it (once, for the team)
1. Link your files as usual.
2. **Link local files** (arrow) > **Save links to a file in your repo...**. Keep the name **webresources.links.xml** and save it at the root of the repo.
3. Commit the file.

## Use it (each teammate)
**Link local files** (arrow) > **Use a links file...** and pick webresources.links.xml in your copy of the repo. Every web resource it lists is linked right away.

New links you make to files of the repo are added to the file; commit them like any other change. Links to files outside the repo stay on your computer only.

## Build command in the links file
The file can also hold the command that builds your web resources:
- <BuildCommand>npm run build</BuildCommand>

It runs in the folder of the links file before each push (see Build before push). Because it comes from the repo, the tool shows it and asks you before running it the first time, and again whenever it changes.

> Links in the file can only point inside the repo. A link like ../../somewhere is ignored."),

            new HelpTopic("Refresh from disk and file watching", @"
When you save a linked file, the tool reads it again and marks the web resource as changed (blue).

- The **Watching N linked file(s)** button on the right of the toolbar shows what is watched. Click it to see the folders and the last changes seen.
- A bar at the top tells you which web resources were refreshed. Web resources with unsaved edits in the tool are not overwritten; the bar lists them.
- **Refresh from disk** in the toolbar reads every linked file again, in case a change was missed (a git pull, a branch switch, a network drive).

## Settings
- **Watch linked files**: on by default.
- **Push watched files automatically**: off by default. When on, every saved file is pushed and published right away, without the review. Keep it off on shared environments.

> If saved files are not picked up, check the watch button first: it should count your linked files. Refresh from disk always works as a fallback."),

            new HelpTopic("Pushing changes", @"
**Push changes** in the toolbar shows how many web resources changed. Clicking it:

1. Runs your build command, if you set one (see Build before push).
2. Reads every linked file again, so you push what is saved on disk.
3. Checks whether someone else changed the same web resources on the organization.
4. Opens the push window.

## The push window
- Each changed web resource is listed with its local file. Untick the ones to leave out.
- Double-click one, or **Compare...**, to see the differences with the organization.
- **Mark as unchanged** forgets the change without pushing it (the content is not reverted).
- **Publish** is ticked by default. **Add to a solution...** also adds them to a solution you pick.
- **Push to** chooses the environment (see Pushing to another environment).

The **Changes to push** panel (View menu) lists the same changes and stays open while you work.

> Unsaved edits in the tool's own editor are left out: save them first (Ctrl+S)."),

            new HelpTopic("Build before push", @"
If your web resources come out of a build (TypeScript, bundling, minifying), the tool can run it before each push so you never push stale files.

- Set **Build command** in Settings > Build and Push, for example **npm run build** or **pnpm build**.
- Set **Build folder** to the root of your repo. When empty, the folder of the links file is used.
- A links file of the repo can also set the command for the whole team (see Sharing links with the team). It then wins over your setting.

If the build fails, nothing is pushed and a window shows its output, so you can copy the error. A build is stopped after 10 minutes.

> The command runs on your computer with your rights, like typing it in a terminal."),

            new HelpTopic("Changed by someone else", @"
Before pushing, the tool checks whether a web resource was changed on the organization since you opened it, for example by a teammate.

- Those web resources show in red as **Changed by someone else** in the push window, and they are unticked.
- **Compare...** opens two tabs: **What someone else changed on the organization** and **Organization vs your version**.
- To push one anyway, tick it: the tool asks you to confirm that their changes will be overwritten.

A record that was only published, with the same content, is not reported.

> The safest fix is usually to get their change into your file first: copy it from the compare window, save, then push."),

            new HelpTopic("Comparing", @"
Compare your version with the one on the organization:

- Right-click a web resource > **Compare with organization**.
- Double-click a row of the push window or of the Changes to push panel.
- In an editor tab, **Compare** > **With the organization version...**.

Removed lines start with - (red), added lines with + (green), and long unchanged parts are folded.

To use your own tool (WinMerge, Beyond Compare, VS Code...), set **Tool path** and **Tool arguments** in Settings > Compare Settings, then use **Open in compare tool**."),

            new HelpTopic("Pushing to another environment", @"
The push window can push straight to another environment, for example from DEV to TEST.

1. In **Push to**, pick **Add an environment...** and connect to it through XrmToolBox (once per session).
2. The first time, the tool asks whether it is a development or test environment.
3. Pick it in **Push to** and click **Push to** followed by its name.

Web resources are matched by name on the other environment. Existing ones are updated, missing ones are created, then they are published and added to a solution if you asked for it.

## Development and test only
The team pushes directly only to development and test environments. Production gets its changes through solutions.
- Environments you marked as production, and environments labelled PROD in XrmToolBox, show as **not allowed** and can't be picked.
- Your answers are kept in Settings > **Environment types**. Remove one to be asked again.

> Pushing elsewhere doesn't count as pushing here: the web resources stay listed as changes for your current environment."),

            new HelpTopic("Open in your editor", @"
Right-click a linked web resource > **Open in your editor** to open its file.

- The command comes from **Editor command** in Settings > Build and Push. It is **code** (VS Code) by default; you can use another editor command available on your computer.
- If the command can't be started, the file opens in Notepad."),

            new HelpTopic("Testing scripts on a form", @"
Right-click a script > **Open a form using this script...**.

1. The tool lists the main and quick create forms that load this script.
2. Pick one and click **Open**: it opens in your browser as a new record, ready to test.
3. The tool remembers that form for this script.

With **Open the form of a script after pushing and publishing it** ticked, that form opens by itself after each push and publish of the script (three forms at most). Turn it off in the same window or in Settings > Build and Push.

> No form listed? Use **Add this script to a form...** first."),

            new HelpTopic("Editing in the tool", @"
Double-click a web resource to open it in a tab. Images are previewed; text web resources open in an editor.

## Shortcuts in an editor tab
- **Ctrl+S**: save in the tool (the web resource turns blue).
- **Ctrl+P**: save, push and publish this web resource.
- **Ctrl+U**: push and publish this web resource as last saved, without saving first.
- **Ctrl+F** / **Ctrl+H**: find / replace.
- **Ctrl+G**: go to a line.
- **Ctrl+K** then **Ctrl+C** / **Ctrl+U**: comment / uncomment the selected lines.
- **Ctrl+M** then **Ctrl+O**: fold everything.
- **F1**: open this help.

> When your files live in a repo, edit them in your own editor instead: the tool picks up saved files, and your edits stay under source control."),

            new HelpTopic("Settings", @"
**View** > **Settings** opens the settings panel. The ones that matter most:

## Build and Push
- **Build command** and **Build folder**: the build run before each push.
- **Editor command**: the command for Open in your editor.
- **Open the form after push**: reopen the form of a pushed script.
- **Links file**: the links file of the repo you use.
- **Environment types**: which environments are development or test.

## Local Sync Settings
- **Watch linked files** and **Push watched files automatically**.
- **Local folder for webresources**: the folder used to find files by name.

## Loading Settings
- **Reopen last solution**, prefixes to include or exclude, managed and hidden web resources.

Settings are saved for each connection, on your computer."),

            new HelpTopic("Security and safety", @"
What teammates and reviewers usually ask:

- **Sign-in**: the tool never sees passwords or tokens. It uses your XrmToolBox connection and can only do what your Dataverse security role allows.
- **Network**: it talks only to the environments you connected, through the official SDK. No telemetry.
- **Writes**: nothing changes on the organization without an explicit push, publish or delete, except when you turn on Push watched files automatically.
- **Production**: direct pushes to another environment are allowed only to development and test environments.
- **Commands**: the build command, the editor command and the compare tool run on your computer with your rights. A build command from the repo runs only after you allow it.
- **Files**: web resource names and links from the repo can't make the tool read or write files outside their folder.
- **SVG previews**: SVGs that declare a DOCTYPE are not previewed, because they can read local files.

Settings stay on your computer and hold no secrets: file paths, solution names and form ids."),

            new HelpTopic("Troubleshooting", @"
## Saved files are not picked up
- Check the **Watching N linked file(s)** button: it should count your linked files. Click it for details.
- Make sure the web resource is linked (not gray italic).
- Use **Refresh from disk** as a fallback.

## Nothing to push
The files may be identical to what is on the organization. Compare one to check.

## The build failed
The window shows the build output: fix the error and push again. Nothing was pushed.

## An environment is not allowed in Push to
It is marked as production. If that is wrong, remove it from Settings > Environment types and pick it again.

## A web resource stays red
It has unsaved edits in the tool. Save them with Ctrl+S in its tab.

## Reporting a problem
Copy the whole error message, including the details, and say what you clicked just before."),
        };
    }
}
