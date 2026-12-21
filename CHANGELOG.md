# Changelog

## 1.0.1

Security hardening. None of these could happen without a harmful mod or a tampered download, but the manager now guards against them:

- Updating the Mod Manager checks the download against the checksum GitHub publishes for it, and refuses a file that doesn't match.
- Mod downloads are checked the same way whenever their release publishes a checksum.
- Installing, updating or reinstalling a mod from the list or its update page refuses a download that doesn't contain that mod, and asks before it would replace any other mod.
- Mods from other modders on the one-click list install only the exact release that was reviewed.
- A mod can't make the settings editor, Reset or profiles reach a file outside BepInEx's config folder.
- Installing a shared profile's missing mods uses the one-click list's own source and names for listed mods, shows where every other download comes from, each on its own line with the address first and a warning, and leaves mods without a source to install by hand.
- BepInEx and ScriptEngine install only the versions tested with the manager (BepInEx 5.4.23.6, ScriptEngine r11.2), checked against built-in checksums. A newer BepInEx on GitHub is shown on the BepInEx tab but isn't installed until a manager update. If you installed a newer BepInEx yourself, the manager asks before replacing it with the tested one.
- A download now also asks before replacing a mod in a folder of the same name, or an existing preloader patcher (the old patcher is backed up).
- A one-click list entry can't take over update checks for a mod whose own update page belongs to someone else.
- Update answers over 4 MB are refused.
- Zips that would unpack to more than 1 GB or 20,000 files, and downloads over 1 GB, are refused.
- The program file is no longer compressed, so antivirus scanners are less likely to flag it by mistake. The download is larger as a result.

## 1.0.0 (first release)

- Finds Mind Over Magic in Steam by itself, and tells you when the game has updated.
- Lists every BepInEx mod with its version and flags problems: a missing required mod (with a one-click Install when it's on the list), duplicates, mods for another game, and mods that logged errors in your last game. Launch game warns you about these first.
- Turn mods on and off with one switch, or play without any mods with the Load mods box. Nothing is deleted.
- Installs mod zips by drag and drop or Choose zip, and one-click installs mods from the online list (each shows its author).
- Checks GitHub for new versions, shows what's new before and for two weeks after an update, and updates one mod or all of them. Roll back returns a mod to its previous version; Roll back updates undoes everything updated since you opened the manager.
- Uninstall can keep a copy to restore later, or delete a mod for good.
- Change mod settings right in the manager, with plain names and descriptions (mods can ship a modmanager.json to choose them). Reset fixes a damaged settings file.
- Profiles: save which mods are on (and optionally their settings), switch in one click, export and import to share.
- Saves tab: back up, restore and delete schools and saves; automatic backups before mods change; deleted saves go to the Recycle Bin.
- Installs and updates BepInEx for you; a Getting Started guide walks new players through their first mod.
- Settings tab: choose what the manager keeps (older mod versions, save backups) and see how much space it uses.
- Help tab with a guide for every tab, answers for people new to mods, troubleshooting and Copy bug report (folder names removed). About tab with links and how modders can add their mods.
- Updates itself when a new version is out.
- Collects no analytics and sends nothing about you.
