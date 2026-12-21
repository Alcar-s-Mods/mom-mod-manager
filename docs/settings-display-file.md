# Making your settings look nice in the Mod Manager

The Mind Over Magic Mod Manager has a settings editor, so players can change a mod's
settings without opening a `.cfg` file. This guide shows how to control what players
see there: the name of each setting, the group it is in, its order and its help text.

**You don't have to do anything.** Without the file described here, the editor still
works: it reads your mod's `.cfg` file, turns each setting's key into plain words
(`ShowChestNames` becomes "Show chest names"), uses each section as a group, and shows
your description under each setting.

If you want to choose the exact text, add a small file called `modmanager.json` to your
mod. There are two ways to make it:

- **Way A: export it from Mod Menu.** Use this if your mod already gives its settings
  friendly names in code (`ConfigurationManagerAttributes`). You keep one source, your
  code, and generate the file from it.
- **Way B: write it yourself.** Use this if you don't use `ConfigurationManagerAttributes`,
  or prefer a file. Mod Menu reads this file too, so players see the same text in game.

Either way, the file goes into your release zip. Players never need to touch it.

---

## Where the file goes

| Your mod is installed as | Put the file here |
|---|---|
| A folder (recommended) | `BepInEx\plugins\YourMod\modmanager.json` |
| A single DLL | `BepInEx\plugins\YourMod.modmanager.json` (beside `YourMod.dll`) |

In your release zip, that means:

```
YourMod-1.0.0.zip
└── BepInEx
    └── plugins
        └── YourMod
            ├── YourMod.dll
            └── modmanager.json
```

---

## Way A: export it from Mod Menu

1. Install Mod Menu and start the game with your mod turned on.
2. Open Mod Menu's **Mods** tab and press **Ctrl+Shift+D** to turn on its developer mode
   (the same keys as in the Mod Manager).
3. Pick your mod and click **Export for Mod Manager**.
4. Mod Menu writes the file to
   `BepInEx\cache\ModMenu-export\<your mod's folder>\modmanager.json`
   (or `<DllName>.modmanager.json` for a mod that is a single DLL) and shows the path
   under the button. It never overwrites a file in your mod's own folder.
5. Copy that file into your mod's folder and your release zip, as shown above.
6. Export again whenever you rename, add or remove settings.

The export copies `DispName`, `Category`, `Description`, `Order`, `Browsable` and
`IsAdvanced` from your `ConfigurationManagerAttributes`. Settings without attributes are
left out, so the editor uses their plain-word names.

---

## Way B: write it yourself

### Step 1: find your settings' section and key

Each setting is identified by the **section** and **key** you pass to `Config.Bind`.
Say your plugin has:

```csharp
[BepInPlugin("com.you.mom.tidychests", "Tidy Chests", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    private void Awake()
    {
        Config.Bind("Chests", "ShowNames", true,
            "Show each chest's name above it.");
        Config.Bind("Chests", "FullWarning", 90,
            new ConfigDescription("Warn when a chest is this full (percent).",
                new AcceptableValueRange<int>(50, 100)));
        Config.Bind("Debug", "VerboseLog", false,
            "Write extra lines to the BepInEx log.");
        Config.Bind("Internal", "LastSeenVersion", "",
            "Used by the mod itself.");
    }
}
```

The `.cfg` file BepInEx creates (`BepInEx\config\com.you.mom.tidychests.cfg`) shows the
same section and key names:

```ini
[Chests]

## Show each chest's name above it.
# Setting type: Boolean
# Default value: true
ShowNames = true

## Warn when a chest is this full (percent).
# Setting type: Int32
# Default value: 90
# Acceptable value range: From 50 to 100
FullWarning = 90

[Debug]
...
```

So the four settings are `Chests` / `ShowNames`, `Chests` / `FullWarning`,
`Debug` / `VerboseLog` and `Internal` / `LastSeenVersion`.

### Step 2: write the file

Create `modmanager.json` with this layout. The GUID under `plugins` is the first value
in your `[BepInPlugin]` attribute.

```json
{
  "format": 1,
  "plugins": {
    "com.you.mom.tidychests": {
      "entries": [
        {
          "section": "Chests",
          "key": "ShowNames",
          "name": "Show chest names",
          "category": "Chests",
          "description": "Shows each chest's name above it, so you can find things at a glance.",
          "order": 20
        },
        {
          "section": "Chests",
          "key": "FullWarning",
          "name": "Warn when a chest is this full",
          "category": "Chests",
          "description": "A chest turns orange when it is at least this full, in percent.",
          "order": 10
        },
        {
          "section": "Debug",
          "key": "VerboseLog",
          "name": "Detailed log",
          "description": "Only turn this on if the author asks you to, for a bug report.",
          "advanced": true
        },
        {
          "section": "Internal",
          "key": "LastSeenVersion",
          "browsable": false
        }
      ]
    }
  }
}
```

What players then see in the settings editor:

```
CHESTS
  Show chest names                    [on]
  Shows each chest's name above it, so you can find things at a glance.

  Warn when a chest is this full      [90]
  A chest turns orange when it is at least this full, in percent.

ADVANCED
  Detailed log                        [off]
  Only turn this on if the author asks you to, for a bug report.
```

"Last seen version" is hidden.

### Step 3: what each field does

| Field | Required | What it does | If you leave it out |
|---|---|---|---|
| `section` | yes | The `[Section]` of the setting, exactly as in `Config.Bind` and the `.cfg` file. | The entry is ignored. |
| `key` | yes | The setting's key, exactly as in `Config.Bind` and the `.cfg` file. | The entry is ignored. |
| `name` | no | The label players see. | The key in plain words ("Show names"). |
| `category` | no | The group heading the setting appears under. Entries with the same category are grouped together, even from different sections. | The section in plain words. |
| `description` | no | The help text under the setting. | The description from the `.cfg` file. |
| `order` | no | Whole number. Higher numbers come first within a group. | 0. |
| `browsable` | no | `false` hides the setting from players. | `true` (shown). |
| `advanced` | no | `true` moves the setting into an "Advanced" group at the end. | `false`. |
| `developer` | no | `true` shows the setting only in developer mode (Ctrl+Shift+D), both in the Mod Manager and in Mod Menu. Use it for options only modders need. | `false`. |

Also good to know:

- Copy section and key from your code: they must match exactly, including upper and
  lower case. The GUID may differ in case.
- Settings you don't list still show, with the defaults from the table.
- You can't change a setting's type, default or allowed values here. Those always come
  from your code, through the `.cfg` file.
- One file can describe several plugins: add one entry under `plugins` per GUID.
- `// comments` and a trailing comma after the last item are allowed.
- Keep `"format": 1` at the top. It lets future versions read old files correctly.

### Step 4: check it

1. Put the file in your mod's folder in the game (`BepInEx\plugins\YourMod\`).
2. Start the game once with your mod turned on, so BepInEx creates the `.cfg` file. The
   editor can only show settings that exist in the `.cfg` file.
3. Open the Mod Manager, select your mod on the Installed tab, and click **Settings**.
4. Check each name, group and description. If a setting still shows its plain-word key,
   its `section` or `key` doesn't match: compare it with the `.cfg` file letter by letter.
5. If nothing changed at all, the file isn't being read. Check its name and place, and
   paste it into a JSON checker (any JSON validator website, or your code editor). One
   missing comma or quote makes the manager ignore the whole file and fall back to the
   `.cfg` text.

---

## Writing good text for players

- **Names:** short and plain, describing what the player gets. "Show chest names", not
  "EnableChestLabelRenderer".
- **Descriptions:** one or two sentences saying what changes in the game when the
  setting is on or at a given value. Mention the unit (percent, seconds, tiles).
- **Hide** settings players should never change (versions, internal state, caches).
- **Advanced** is for settings that are safe but rarely needed (logging, debug overlays,
  performance tuning).
- **Developer** is for options only modders need (export tools, test switches). Players
  never see them, in the Mod Manager or in game.
- If you also use `ConfigurationManagerAttributes`, keep the text the same in both
  places, or use Way A so you only write it once.
