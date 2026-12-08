# Better Orders

[![Steam Workshop](https://img.shields.io/badge/Steam%20Workshop-3708188095-1b2838?logo=steam)](https://steamcommunity.com/sharedfiles/filedetails/?id=3708188095)

A [Barotrauma](https://barotraumagame.com/) quality-of-life mod for managing bot crews, built for **Lua / C# For Barotrauma**.

**Steam Workshop:** https://steamcommunity.com/sharedfiles/filedetails/?id=3708188095

![Mass assign and dismiss buttons in the Barotrauma order ring](docs/mass-orders.png)

## Features

- **Issue and dismiss orders in mass:** Adds **Everyone** and **All \<Job\>** buttons on the left of the manual-assignment ring, and **Dismiss Everyone** / **Dismiss \<Job\>** buttons on the right for crew members currently holding that order.
- **Mass operate weapons (and multi-target orders):** Unlocks mass assignment on multi-target orders from both the assignment ring and the minimap target-selection ring. Each selected character is assigned a distinct reachable target ranked by:
  1. Bots before human players
  2. Matching job (e.g. Security Officers for weapons, Engineers for reactors)
  3. Relevant skill level (`weapons`, `electrical`, `mechanical`, `medical`, `helm`)
  4. Closest interaction point (each bot moves to the closest linked periscope/controller when `UseController=true`, rather than the exterior turret)

  Extra crew members beyond the number of available targets are skipped instead of double-assigned.

  ![Mass operate weapons in the order ring](docs/mass-operate-weapons.png)

- **Configurable order limit up to 6:** Raises the simultaneous manual order cap per character from vanilla's `3` up to `6` (default `6`), resizing each crew row's order-icon container (`NonScaledSize`) and inter-icon spacing proportionally.
- **In-game pause menu settings:** Adds a **Better Orders Settings** button to the pause menu to toggle **Extended orders (ON/OFF)** and adjust the cap between `3` and `6` live without restarting.
- **Bot medication restrictions:** Prevents bots from wasting strong meds and opioids on lightly injured crewmates unless they are actually hurt (player-initiated treatment is untouched):

  | Item | Identifier | Max target HP% for bot use |
  | --- | --- | ---: |
  | Fentanyl | `antidama2` | 20% |
  | Blood Pack | `antibloodloss2` | 40% |
  | Morphine | `antidama1` | 50% |
  | Antibiotic Glue | `antibleeding3` | 60% |
  | Haloperidol | `antipsychosis` | 70% |
  | Saline | `antibloodloss1` | 75% |

- **More Orders compatibility:** If [More Orders](https://steamcommunity.com/sharedfiles/filedetails/?id=3574799606) (`MoreOrders.Mod`) is loaded, Better Orders automatically unpatches its own order-cap and crew-row scaling hooks (`AddCurrentOrderIcon`, `AddPreviousOrderIcon`, `HighestManualOrderPriority`, and `AddCharacterToCrewList`) while keeping mass orders, minimap distribution, and smart medication active.

> **Note:** Changing bot behavior is experimental.

## Requirements

- **Barotrauma** (`1.15.34.1` or newer)
- **[Lua For Barotrauma](https://steamcommunity.com/sharedfiles/filedetails/?id=2559634234)** (Workshop id `2559634234`), subscribed **and enabled in the mod list**, with **C# enabled for the session**

> **After the Barotrauma 1.15 update:** Lua For Barotrauma is no longer installed by replacing the game executable — it is now a regular Workshop mod that loads through the game's built-in plugin support. The Steam update overwrote any old client-side install, so Better Orders' C# features will not run until Lua For Barotrauma is enabled in the mod list. When the game asks whether to enable C# for the session, choose **Enable C# for this session**; choosing *Cancel* runs Lua only, and Better Orders will do nothing beyond adding its settings button.

## Installation

### Steam Workshop (recommended)

Subscribe to [Better Orders on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3708188095) and [Lua For Barotrauma](https://steamcommunity.com/sharedfiles/filedetails/?id=2559634234), enable both in your Barotrauma mod list, and accept the C# prompt when it appears.

### Local development (`LocalMods`)

1. Copy or clone this repository into `<Barotrauma>/LocalMods/RescueAndMassOrder/` (the folder name doesn't matter to Barotrauma, though `RescueAndMassOrder` matches the C# namespace).
2. Enable **Better Orders** in the in-game mod menu with client-side Lua/C# scripting enabled.

## Configuration

Settings can be changed from **Pause Menu → Better Orders Settings**, or by editing:

```text
%LOCALAPPDATA%\Daedalic Entertainment GmbH\Barotrauma\ModConfigs\BetterOrders.cfg
```

```ini
# Better Orders config. Changes apply immediately; no restart needed.
EnableOrderExpansion=True
MaxCurrentOrders=6
```

`Lua/Autorun/settings.lua` writes this file directly, and `HighestManualOrderPriorityPatch` polls the file's modification timestamp at most once every 3 seconds to reload changes into C# without requiring Lua-to-C# reflection.

## Project layout

| Path | Purpose |
| --- | --- |
| `filelist.xml` | Barotrauma content package manifest (`modversion="1.0.3"`) |
| `CSharp/RunConfig.xml` | Legacy LuaCs run config (ignored by the current LuaCs plugin, kept for older installs) |
| `CSharp/Shared/Plugin.cs` | `IAssemblyPlugin` entry point, Harmony setup, patch diagnostics, and More Orders detection |
| `CSharp/Shared/Config.cs` | Key-value config persistence and debounced file-change reload |
| `CSharp/Shared/SmartMedicationPatch.cs` | Bot-only HP thresholds on `CharacterHealth.GetSuitableTreatments` |
| `CSharp/Shared/AssemblyInfo.cs` | `IgnoresAccessChecksTo` attributes for game assemblies |
| `CSharp/Client/Plugin.cs` | `CreateAssignmentNodes` mass-assign/dismiss buttons and per-character target resolver |
| `CSharp/Client/AllowManualAssignmentPatch.cs` | Unlocks right-click manual assignment for multi-target orders |
| `CSharp/Client/MinimapMassAssignmentPatch.cs` | Mass-distribute buttons on the minimap target-selection ring |
| `CSharp/Client/MaxOrdersPatches.cs` | Order cap patch, full-prefix icon list replacement, and baseline-tracked crew-row resizing |
| `CSharp/Client/PauseMenuPatch.cs` | Compatibility cleanup stub (UI moved to `Lua/Autorun/settings.lua`) |
| `Lua/Autorun/settings.lua` | Pause menu settings button and modal panel |

## License

[MIT](LICENSE)
