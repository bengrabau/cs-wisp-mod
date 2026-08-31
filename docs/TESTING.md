# Testing cadence

A full game load costs **6–8 minutes**; a build costs ~3 seconds. That asymmetry drives
everything below.

## Rules

1. **Never spend a load on one question.** Accumulate open questions in the checklist below
   and only ask for a load when the list justifies it.
2. **Diagnostics write files, not log lines.** Anything we want to inspect goes to a file
   next to the save games, where it can be read directly afterwards. Never make the user
   transcribe what is on screen.
3. **Dump broadly.** While we have a loaded game, capture more than the immediate question —
   the marginal cost of extra data in a dump is zero, and it saves a future load.
4. **Try ModTools first.** Its runtime C# console can query and poke the live game without
   restarting. Many questions can be answered there.
5. **Reload the save, not the game,** where that suffices — it is far cheaper. Only a full
   restart picks up a rebuilt mod DLL.
6. **Land every pending code change before asking for a load.** A load that tests a stale
   build is a wasted load.
7. **Never deploy while the game is starting.** The build copies straight into
   `Addons\Mods\WispMod\`, and `PluginManager` scans that folder during startup. Overwriting
   the DLL mid-scan risks a torn read, and anything deployed after the scan is silently not
   under test. Build with `-p:SkipDeploy=true` while a load is in progress, then deploy once
   it settles.

## Diagnostic outputs

Written to `%LOCALAPPDATA%\Colossal Order\Cities_Skylines\`:

| File | Contents |
|---|---|
| `WispMod_prefabs.txt` | Every loaded `BuildingInfo`: name, service, sub-service, level, footprint, model height, placement style, expansion/modder-pack gating, AI type |
| `WispMod_props.txt` | Every loaded `PropInfo`: name, class, bounding size, expansion/modder-pack gating — for dressing cloned buildings with dishes and antennae |
| `WispMod_net_diag.txt` | Our backhaul `NetInfo` side by side with the Water Pipe it clones: AI type, `BuildUnderground`/`SupportUnderground`/`UseMinHeight`, class/service/level/layer, `m_netLayers`, height and slope limits, per-segment Unity layer and `NetType` material tag; plus every placed backhaul node with its world Y, terrain height and depth |
| `WispMod_coverage.txt` | Coverage grid summary (non-zero cells, max, mean, covered area) and a per-tower radial profile: signal and terrain height sampled north/south/east/west at 0–2400 m |

`WispMod_net_diag.txt` and `WispMod_coverage.txt` refresh every 20 seconds while a city is
loaded, so a single session can answer questions about things placed during it.

## Controls

| Key | Action |
|---|---|
| `Ctrl+Shift+W` | Toggle the coverage overlay |
| `Ctrl+Shift+I` | Toggle the WISP overview panel |
| `Ctrl+Shift+O` | Cycle the overlay's grid-to-texture orientation (0–7), temporary |

## Open checklist

Things awaiting the next load. Clear them as they are answered.

- [ ] **Backhaul carries no water.** Run a backhaul line from a water pump to a dry
      building and confirm no water arrives — this is the `Level3` exclusion working.
      (Now less likely to matter, since backhaul refuses to join water pipes at all, but
      the simulation-side exclusion is still unproven.)
- [ ] Deliberately break registration and confirm saving is blocked rather than buildings
      being released.
- [ ] Confirm whether a minimal playset shortens the 6–8 minute load materially.

### Phase 3/4 (coverage + overlay) — retest after the antenna-height change

- [ ] Tier 1 (12 m mast) is blocked by a moderate ridge, not just an enormous one.
- [ ] Tier 3 (60 m) reaches further but does **not** erase the shadow entirely.
- [ ] A tier 1 placed **on top of** the ridge covers both sides — terrain siting is the play.

### Phase 5/6 (subscribers + bandwidth) — verified

- [ ] Clicking a tower shows antenna height, range, signal at mast and bandwidth draw in the
      stock info panel, in m / dBm / Mbps.
- [ ] Clicking a data centre shows bandwidth used/total, service quality, subscribers and
      revenue.
- [ ] Subscriber counts are **stable**, not flickering between sweeps.
- [ ] Units render correctly after the rescale — residential should read 10 Mbps per
      subscriber, a data centre 2.0 Gbps.

### Current build (theme fix, balance, network overlay)

- [ ] All five prefabs appear in the **European** city, under their proper names —
      Relay Mast, Sector Tower, Macro Tower, WISP Data Centre, Backhaul Cable.
- [ ] The data centre's new clone source (`Police Headquarters EU`, 6x5) reads acceptably as
      a facility.
- [ ] Upkeep is meaningfully higher: roughly 48 / 144 / 352 per week for the three towers and
      **800** for a data centre, at 100% Electricity budget.
- [ ] The business is profitable but not trivially so, and construction takes real time to pay
      back.
- [ ] **Upkeep** slider under "Running costs" moves the charge, the building panel and the
      overview together within a sweep.
- [ ] Coverage overlay now draws the network: backhaul as blue lines, towers as rings (white
      connected, **red** orphaned), data centres as larger cyan rings.

### Phase 8/9 (economy + overview panel)

- [ ] `Ctrl+Shift+I` opens the overview panel; it drags by its title bar and closes on the X.
- [ ] Upkeep on the data centre panel is plausible: roughly 16 x the sum of each building's
      maintenance cost, scaled by the Electricity budget slider.
- [ ] Overview figures agree with the data centre panel and `WispMod_coverage.txt`.
- [ ] Bandwidth bar turns red when oversubscribed; quality bar is green above 95%, amber
      70–95%, red below.
- [ ] Profit goes negative if you over-build towers, and reads red.
- [ ] By-zone rows list IT Cluster separately from generic office.
- [ ] Panel survives opening/closing repeatedly and does not linger after returning to the
      main menu.

## Verified

- Mod appears in Content Manager and enables cleanly. *(2026-08-29)*
- Options page renders; groups and controls all present, including IT Cluster. *(2026-08-29)*
- Radio Mast (Short/Tall) is Natural Disasters content, filed under Disaster Services — not
  usable as an unconditional clone source. *(2026-08-29)*
- Prefab inventory written: 2149 building prefabs. Clone sources chosen — Tower prefers
  `Radio Mast Tall`/`Radio Mast Short`, falls back to `Water Tower`; Data Centre uses
  `Police Headquarters`. *(2026-08-29)*
- Options sliders show their live values in the caption. *(2026-08-29)*
- All five prefabs register, appear in the Water & Sewage tab, and place. *(2026-08-29)*
- Placed WISP buildings survive save → quit → relaunch → reload. The registration timing and
  rebind machinery works. *(2026-08-29)*
- Prop inventory written: 1483 props. `Wifi antenna`, `Microwave antenna`, `Satellite` and
  `Radio mast` are all base-game with no expansion gating. *(2026-08-29)*
- Backhaul snaps to towers and the data centre via the `m_paths` stub node. *(2026-08-29)*
- Backhaul is visible and **bulldozable in the water info view**. That is correct vanilla
  behaviour for a `WaterPipes`-layer network, not a bug: the default view's tool raycast
  accepts `ItemClass.Layer.Default` only. *(2026-08-29)*
- `WispMod_net_diag.txt` confirms the backhaul `NetInfo` is field-for-field identical to
  `Water Pipe` apart from the deliberate `Level3`. *(2026-08-29)*
- Selecting the backhaul tool auto-switches to the water info view; the tower and data centre
  tools hold that view while placing, so buried backhaul stays visible. *(2026-08-29)*
- Backhaul **crosses** water pipes cleanly and **refuses to join** them. Ending a run on a
  pipe reports "space already occupied" — a generic collision message rather than a bespoke
  one, but the outcome (no shared node) is correct. *(2026-08-29)*
- All backhaul nodes, including `Untouchable` building stubs, sit at depth −6.0 to −6.4.
  *(2026-08-29)*

**Phase 2 (prefab registration) is complete.**

- Coverage grid, overlay and terrain shadowing all work. Lower antenna heights (12/30/60 m)
  make terrain matter; the earlier 40/90/180 m masts sat above most ridges and silently
  neutered the occlusion model. *(2026-08-29)*
- Subscribers and bandwidth verified against a live city: adoption 591/843 = 70.1% against a
  70% setting; zone rows sum exactly to the subscriber total; per-zone bandwidth and revenue
  multiply out exactly, **including the IT Cluster ×3 bandwidth and ×2.5 revenue**; and
  oversubscription at 200/215 gave 93% quality with revenue scaled to match. *(2026-08-29)*

- Backhaul connectivity verified: unconnected towers emit nothing and flag a problem, cutting
  a run kills coverage within a sweep, and separate networks pool separately.
  *(2026-08-30)*
- Per-tower capacity verified: a saturated tower turns customers away (305 subscribed, 213
  unserved of 518 willing), and tower capacities summing above data centre capacity produced
  6.9 Gbps against 5.0 Gbps at 72.4% quality — the two-level constraint stacking correctly.
  *(2026-08-30)*
- Problem icons appear on oversubscribed data centres and disconnected towers. These must be
  raised from the building's **own** `SimulationStep`: `CommonBuildingAI` rebuilds
  `m_problems` wholesale each step, so anything set externally is silently wiped.
  *(2026-08-30)*

- **Backhaul carries no water.** Confirmed: it can be drawn to water infrastructure but the
  building still reports "water pipe not connected". The `Level3` exclusion works — this had
  been unverified since phase 2. *(2026-08-31)*
- Save → quit → load rebuilds coverage and the overview within a few seconds. *(2026-08-31)*
- Bulldozing a data centre leaves towers reporting "no backhaul to data centre".
  *(2026-08-31)*
- Relocating a tower disconnects it; dropping it onto an existing backhaul run reconnects it.
  *(2026-08-31)*
- Two data centres on one network pool their capacity. *(2026-08-31)*
- Income scales with game speed, which is correct — sweeps track simulation frames, so income
  per in-game week is constant. *(2026-08-31)*
- **The save guard works on a real failure.** Registration failed in a European city, every
  placed WISP building was released from the loaded city, saving was blocked, and after the
  fix all buildings returned from the untouched save. *(2026-08-31)*

**Phases 3–9 are complete.** Remaining: phase 10 (persist the ledger), and per-tower coverage
isolation with subscriber highlighting, both deferred until after MVP.
