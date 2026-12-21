# Mind Over Magic Mod Manager

**Install, switch on and off, and update your Mind Over Magic mods without opening the game.**

Download: [GitHub Releases](../../releases)

> **Works with [Mod Menu](https://github.com/Alcar-s-Mods/mom-mod-menu):** the manager installs and updates mods; Mod Menu changes their settings in game, in the Mods tab of the Settings window.

## What it does

Mods for Mind Over Magic run on BepInEx, and managing them by hand means digging through the game folder: unzipping into the right place, deleting folders to turn a mod off, and checking each mod's page for new versions.

With the Mod Manager:
- It finds your game in Steam by itself, and tells you when the game has updated since you last used it.
- It shows every BepInEx mod you have, with its version, and flags problems (a missing required mod, the same mod installed twice, a mod made for a different game).
- One switch turns a mod off or on. Nothing is deleted.
- **Settings** changes a mod's settings right in the manager: switches, lists and checked number boxes, each with its description and default. To change settings while you play, add Mod Menu from the one-click list.
- The **Load mods** box at the top, unticked, plays the game without any mods, without uninstalling anything.
- **Profiles** save which mods you have and which are on (and, if you like, their settings). Switch between them in one click, or export one as a small file to share; whoever imports it is offered the missing mods.
- Drop a mod's zip on the box in **Get Mods** to install it. Older copies are replaced and kept, so **Roll back** puts the previous version back. **Roll back updates** returns every mod updated since you opened the manager to its earlier version, and those mods show an **Updated** tag.
- **Uninstall** can keep a copy: the mod stays in the list as Uninstalled, and **Restore** puts it back (or **Install** gets the newest version).
- The **Saves** tab backs up, restores and deletes schools and saves, and can back up your saves on its own before mods are installed or updated. Deleted saves go to the Recycle Bin; deleting a whole school asks you to type its name.
- It checks GitHub for new versions of mods that support it, and updates them in one click.
- It installs BepInEx for you if it's missing, and updates it from the **BepInEx** tab, which links to BepInEx's official page (and, for modders, to ScriptEngine).
- It checks for new versions of itself and updates in one click.
- The **Get Mods** tab links to Nexus Mods, where many Mind Over Magic mods are shared, and installs listed mods that publish GitHub releases in one click.
- A mod that logged errors in your last game is flagged in the list.
- Any text in the window can be selected and copied, handy for bug reports.
- The **Settings** tab controls what the manager keeps: older mod versions (for Roll back), automatic save backups, and update checks. Kept versions can be restored or deleted to free space.
- The **Help** tab explains each tab of the manager, answers common questions for people new to mods, and helps when something breaks. **Copy bug report** there copies your game, BepInEx and mod versions and recent errors, with your folder names removed.
- The **About** tab shows the manager's version, its pages, and how modders can add their mods to the one-click list.

## How to use it

1. Open `MindOverMagicModManager.exe`. New to mods? The **Getting Started** guide at the top walks you through it: find the game, install BepInEx (the manager offers this the first time), start the game once, and add your first mod.
2. If your game isn't found, click **Change folder** at the top and pick the folder Mind Over Magic is installed in.
3. Install mods in **Get Mods**: drop their zip files on the box, use **Choose zip...**, or click **Install** next to a listed mod.
4. Use the switch next to a mod to turn it off or on. Changes apply the next time you start the game.

The manager won't change any files while the game is running.

## How to install

**You need:** Windows 10 or 11 (64-bit) and Mind Over Magic on Steam. Nothing else: .NET is included.

### Installer (recommended)

1. Download `MindOverMagicModManager-Setup-<version>.exe` from the [Releases](../../releases) page.
2. Run it. It installs for your Windows user only, so it doesn't ask for administrator rights.
3. The Mod Manager is now in your Start menu (and on your desktop, if you ticked that box), and in **Settings > Apps** like any other program.

**To uninstall:** Settings > Apps > Mind Over Magic Mod Manager > Uninstall. Your mods, saves and save backups are not touched.

### Portable (no installer)

The portable version is the same app in a zip. Nothing is installed, so you choose where it lives.

1. Download `MindOverMagicModManager-<version>.zip` from the [Releases](../../releases) page.
2. Make a folder you'll keep, for example `Documents\Mind Over Magic Mod Manager`. Don't use Downloads, since files there tend to get cleaned up.
3. Right-click the zip and choose **Extract All**, then pick that folder. Don't run the exe from inside the zip without extracting it: Windows runs it from a temporary folder, and updates won't stick.
4. Open the folder and double-click `MindOverMagicModManager.exe`. Windows may show a SmartScreen message the first time (see ["Windows protected your PC"](#windows-protected-your-pc) below).
5. Optional: to find it again easily, right-click the exe and choose **Pin to Start**, or **Send to > Desktop (create shortcut)**. On Windows 11, Send to is under **Show more options**.

**Updates:** the portable version updates itself in its folder, just like the installed one.

**To uninstall:** close the manager and delete its folder. Your mods, saves and save backups are not touched.

### "Windows protected your PC"

The first time you run the installer or the exe, Windows SmartScreen may show this message. It appears because the Mod Manager isn't signed with a paid code-signing certificate, which is common for free community tools. It doesn't mean a virus was found.

To continue: click **More info**, check that the file is the one you downloaded, then click **Run anyway**. You only need to do this once per version.

To stay safe, only download the Mod Manager from its [Releases](../../releases) page or its [Nexus Mods page](https://www.nexusmods.com/mindovermagic/mods/12). The full source code is in this repository, and every release is built from it.

### Where the manager keeps its files

Settings, older mod versions kept for roll back, and save backups are in `%LocalAppData%\Alcar\MindOverMagicModManager`. Uninstalling leaves this folder, so your backups are safe; delete it by hand if you want them gone.

## FAQ

**A mod is misbehaving. How do I report it?**
See the mod's own page for where to report bugs. In the manager, **Help > Something Isn't Working > Copy bug report** copies everything the author needs (versions and recent errors, with your folder names removed); paste it into your report.

**Where do disabled mods go?**
Into `BepInEx\plugins-disabled` in the game folder. BepInEx doesn't look there, so they don't load.

**Which mods get update checks?**
Mods that name their GitHub page with one line in their code (see Notes for modders), plus my own mods. For other mods, check their Nexus or GitHub page as usual.

**Does it download from Nexus Mods?**
No. Nexus only allows direct downloads through its API for Premium members, so the manager links to the Nexus page instead. Download the zip there and drop it on the manager.

**Does it send anything about me?**
No. Update checks are plain requests for a mod's public release page on GitHub, and the one-click list is a public file read from GitHub. Nothing about you or your mods is sent, and there are no analytics.

## Notes for modders

- **Developer mode:** press Ctrl+Shift+D in the manager (again to turn it off). The header turns teal and a banner appears. It shows builds loaded from `BepInEx\scripts` by ScriptEngine, ScriptEngine itself, a modder section on the Help tab, and a **Log** button: BepInEx's log from the last game start, errors and warnings highlighted, lines selectable and copyable. It's off for players.

- To get update checks, add one line to your plugin's project. It is the same line Mod Menu's in-game update check reads:
  ```xml
  <ItemGroup>
    <AssemblyMetadata Include="ModMenu.UpdateUrl" Value="https://github.com/you/your-mod" />
    <AssemblyMetadata Include="ModMenu.NexusUrl" Value="https://www.nexusmods.com/mindovermagic/mods/123" />
  </ItemGroup>
  ```
  Publish releases (not drafts or pre-releases) tagged `vX.Y.Z` with your mod's zip attached. The value may also be an https JSON file: `{ "version": "1.2.0", "url": "https://..." }`.
- To have your mod in the one-click install list, click **Add your mod** on the About tab and fill in the form. The list accepts open-source code mods with a public GitHub repo; every mod's code is reviewed and the mod is tested in game before it is added. The list is a file online, so your mod shows up for everyone without a new version of the manager. If the list can't be loaded, the manager uses the copy built into it.
- **Settings editor:** players can change your mod's settings in the manager. It reads your `.cfg` file (plain-word names, your descriptions). To pick the exact names, groups, order and descriptions, ship a `modmanager.json` display file in your mod's folder: see [docs/settings-display-file.md](docs/settings-display-file.md).
- Zips can be laid out as `BepInEx\plugins\YourMod\...` (preferred), as a Thunderstore package (`plugins\...`), as one folder of DLLs, or as loose DLLs.
- Mods are read from their DLL metadata (`BepInPlugin`, `BepInDependency`, `BepInProcess`); the manager never loads mod code.
- Source: C# on .NET 8, WPF. `src/ModManager.Core` (no UI, tested in `tests/`), `src/ModManager.App` (the window). `tools/package.ps1` builds the release zip.

<!-- shared:reporting-a-bug -->
## Reporting a bug

Found a problem? Please let me know, either on the [Issues](../../issues) page here on GitHub or in the Bugs tab of the Mod Manager's [Nexus Mods page](https://www.nexusmods.com/mindovermagic/mods/12). Include:

- your Mod Manager version (on the About tab),
- what happened, and what you expected to happen,
- the text from **Help > Something Isn't Working > Copy bug report** (your folder names are removed), and if the manager itself misbehaved, its log from **Open manager log** on the same page.
<!-- /shared:reporting-a-bug -->

## Feedback and ideas

I welcome feedback and ideas. The best place for them is the [Feedback and Ideas discussions](https://github.com/orgs/Alcar-s-Mods/discussions) on GitHub.

<!-- shared:ai-disclosure -->
## AI disclosure

I have coding experience, and I use AI (Anthropic's Claude) extensively when creating my mods. All of the code is ultimately reviewed by me and tested extensively in game before I release it to the public.

— Alcar
<!-- /shared:ai-disclosure -->

<!-- shared:other-mods -->
## Other mods by Alcar

All of my Mind Over Magic mods can be installed and updated from the Mod Manager's one-click list.

- **[Mod Menu](https://github.com/Alcar-s-Mods/mom-mod-menu)** ([Nexus Mods](https://www.nexusmods.com/mindovermagic/mods/8)): change your mods' settings in game, in the Mods tab of the Settings window.
- **[Emergency Task Priority](https://github.com/Alcar-s-Mods/mom-emergency-task-priority)** ([Nexus Mods](https://www.nexusmods.com/mindovermagic/mods/11)): adds Emergency (!!) to Task Priority, so any task can be rushed without waking sleeping mages.
- **[Storage Manager](https://github.com/Alcar-s-Mods/mom-storage-manager)** ([Nexus Mods](https://www.nexusmods.com/mindovermagic/mods/10)): name your chests, see which are full or overallocated, and manage every chest and item from one Storage window.
- **[Schedule Fix](https://github.com/Alcar-s-Mods/mom-schedule-fix)** ([Nexus Mods](https://www.nexusmods.com/mindovermagic/mods/9)): mages stay close to home during their Sleep, Eating and Recreation blocks instead of running off to do chores.
<!-- /shared:other-mods -->

<!-- shared:credits-license -->
## Credits and license

Made by **Alcar**. The Mod Manager is released under the MIT license; see [LICENSE](LICENSE).

This is an unofficial fan tool. It is not made, endorsed or supported by Sparkypants or Klei, and is not affiliated with them. Mind Over Magic belongs to its owners. This repository contains no game files.
<!-- /shared:credits-license -->
