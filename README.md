# WISP — a Cities: Skylines mod

Run a Wireless Internet Service Provider as a city business. Put up **towers**, link them to
**data centres** over buried **backhaul cable**, and sell broadband to the buildings your
signal actually reaches.

The catch is that signal is blocked by terrain. Coverage is computed with a line-of-sight
scan over the real heightmap, so a mast in a valley serves the valley and nothing beyond the
ridge. Where you put your towers is the game.

> **Status: pre-alpha playtest.** It works end to end, but the balance is deliberately
> unfinished — see [What we need feedback on](#what-we-need-feedback-on). Not on the Steam
> Workshop yet.

---

## Requirements

| | |
|---|---|
| Cities: Skylines | 1.17+ (base game is enough — no DLC required) |
| [CitiesHarmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2040656402) | **Required.** Subscribe on the Workshop. |

No DLC is needed. If you own Natural Disasters the towers borrow the Radio Mast model, which
looks better; without it they borrow a water tower. Gameplay is identical either way.

## Install

1. Subscribe to **CitiesHarmony** and let Steam download it.
2. Download this repo (green **Code** button → **Download ZIP**, or clone it).
3. Copy the **contents of `dist/`** into a new folder here:

   ```
   %LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\WispMod\
   ```

   Paste that path straight into Explorer's address bar. You should end up with:

   ```
   Addons\Mods\WispMod\WispMod.dll
   Addons\Mods\WispMod\CitiesHarmony.API.dll
   ```

4. Launch the game and enable **WISP** in *Content Manager → Mods*.

### Uninstalling — please read

If you remove the mod from a save that contains WISP buildings, **those buildings are
permanently deleted** the next time that save loads. This is how Cities: Skylines handles any
missing asset and there is no way around it.

The mod protects you from the *accidental* version of this: if it ever fails to load its
buildings properly, it blocks saving entirely rather than letting a broken save overwrite a
good one. But a deliberate uninstall is a deliberate uninstall.

**Use a save you don't mind losing.**

---

## Quick start

1. Open the **Water & Sewage** build menu — everything lives there, alongside the pipes.
2. Place a **WISP Data Centre**. It needs road access and a lot of power.
3. Place a **Relay Mast** somewhere with a clear view of houses. Towers need *no* road, so put
   them on hills.
4. Draw **Backhaul Cable** from the data centre to the tower. It buries itself, and the game
   switches to the underground view while you draw.
5. Press **`Ctrl+Shift+W`** to see your coverage.
6. Press **`Ctrl+Shift+I`** for the network dashboard.

A tower with no backhaul carries nobody — it will say so, and show a problem icon.

## Controls

| Key | Action |
|---|---|
| `Ctrl+Shift+W` | Coverage overlay |
| `Ctrl+Shift+I` | WISP Network dashboard |

The coverage overlay shows signal strength, plus your backhaul runs (blue), towers (white
rings, **red** if unconnected) and data centres (cyan rings).

**Green means customers will buy.** Red is fringe signal that nobody subscribes to.

## What you're building

| | |
|---|---|
| **Relay Mast** | 12 m. Cheap, short range, easily blocked. |
| **Sector Tower** | 30 m. More radios, fatter link, sees over modest ridges. |
| **Macro Tower** | 60 m. Wide reach, hundreds of customers, expensive. |
| **WISP Data Centre** | Supplies bandwidth to every tower on its backhaul network. |
| **Backhaul Cable** | Buried link. Only joins other backhaul — not water pipes. |

Two things limit a tower: **radio slots** (how many customers) and **backhaul capacity** (how
many megabits). Dense housing runs out of slots; offices and IT Clusters run out of bandwidth.
Oversubscribe a data centre and service quality drops for everyone on that network, which cuts
your revenue and makes citizens complain on Chirper.

Separate backhaul networks are separate businesses — a data centre on one won't feed towers on
another.

---

## What we need feedback on

**The balance is unfinished and we know it.** Everything below is a slider in
*Options → WISP*, and we're trying to work out where the defaults should sit. Rough notes are
more useful than precise ones.

1. **Antenna height** (Coverage group). This is the big one. It decides how much terrain
   matters — low masts get blocked by hills, tall ones see over everything. Try it on a hilly
   map and tell us where it stops feeling silly and starts feeling real. Our tester so far
   likes it very low.
2. **Is it too profitable?** Should running a WISP be a comfortable side business or a
   genuine balancing act?
3. **Range** and **Transmitter power**. How far a tower reaches, and how sharply its signal
   drops off at the edge.
4. **Tower and data centre capacity.** Do you hit radio slots or bandwidth first? Does that
   feel right for the zone you're covering?
5. **Construction costs.** Is a Macro Tower at ₡45,000 a real decision, or trivial by the time
   you can afford one?
6. **Should this be gated?** Right now all five are available from minute one. Should a WISP
   need a population milestone first?

Also worth reporting: anything that looks broken, any building that won't place, and how it
behaves on map themes other than European and Temperate.

## Reporting a problem

The mod writes diagnostics next to your saves, in
`%LOCALAPPDATA%\Colossal Order\Cities_Skylines\`:

| File | Contents |
|---|---|
| `WispMod_coverage.txt` | Subscribers, bandwidth, finances, per-tower detail |
| `WispMod_net_diag.txt` | Backhaul network state |
| `WispMod_prefabs.txt` | Every building prefab the game loaded |

`WispMod_coverage.txt` is the useful one — attach it to any bug report. It refreshes every 20
seconds while a city is loaded.

## Known limitations

- Lifetime earnings reset when you reload a save. Everything else recalculates within a few
  seconds.
- Upkeep is charged to the **Electricity** budget line, because the game has no free budget
  category to add. Use the WISP dashboard to see your actual profit.
- Buildings borrow existing models as placeholders. Proper assets are coming.
- Maximum 128 towers.

---

## Building from source

Requires the .NET SDK. Game assemblies are referenced straight from the Steam install and the
build deploys into your mods folder.

```
dotnet build
```

Override paths if your install differs:

```
dotnet build -p:CitiesDir="D:\SteamLibrary\steamapps\common\Cities_Skylines"
dotnet build -p:SkipDeploy=true
```

`docs/ARCHITECTURE.md` explains how it works and why — worth reading before changing anything
in `src/Simulation` or `src/Prefabs`, since several constraints there are non-obvious.
`docs/TESTING.md` tracks what's verified.
