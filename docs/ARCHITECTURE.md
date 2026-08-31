# WISP — Architecture

Living document. Everything below was verified against the decompiled game (v1.17.0) with
ILSpy, not inferred. Where something is *not* verified it says so.

## Target environment

| | |
|---|---|
| Game | Cities: Skylines 1.17.0 (final) |
| Runtime | Mono, .NET 3.5 (`ImageRuntimeVersion v2.0.50727`) |
| References | `Cities_Data/Managed/{ICities, ColossalManaged, Assembly-CSharp, UnityEngine}.dll` |
| Patching | CitiesHarmony (workshop `2040656402`) |

## Why the design looks like this

### Coverage uses the game's own occlusion model

`FirewatchTowerAI.ProduceGoods` emits through
`ImmaterialResourceManager.AddObstructedResource`, from an emitter raised to the top of the
building model:

```csharp
Vector3 position = buildingData.m_position;
position.y += m_info.m_generatedInfo.m_size.y;
```

`AddObstructedResource` is a shadow-casting horizon scan over a 256x256 grid of 38.4 m
cells. It keeps 256 angular sectors, each holding a running max slope; a cell is attenuated
by how far it sits below its sector's established horizon, and a cell rising above that
horizon becomes the new one — so ridges cast shadows behind them.

Consequence: **placement altitude matters, but not by changing the radius.**
`m_firewatchRadius` is a flat prefab constant; `GetCurrentRange` scales it by production
rate and budget only. A tower on a hill emits from a higher `position.y`, clears more
terrain, and attenuates less in every direction. We get real RF behaviour — including
directional terrain shadowing — without inventing an elevation curve.

We cannot reuse the manager itself: it writes to
`m_localTempResources[(z * 256 + x) * 35 + resource]`, the stride of 35 is compiled into
every accessor, and the array is serialized into saves. So `Resource` is closed and we port
the algorithm into our own grid. It reads no private game state — only
`TerrainManager.FinalHeights` (public `ushort[]`, 1081x1081, `z * 1081 + x`, value / 64 =
metres, indexed `Clamp(RoundToInt(world / 16f + 540f), 0, 1080)`).

Only terrain occludes. Buildings, trees and props are invisible to the scan.

### Shadows are pockets, not wedges

A cell is occluded when nearer terrain rises above the straight line from emitter to cell.
When the emitter sits *above* a ridge, that sight line clears the ridge and keeps descending,
so ground far beyond it is visible again — the shadow is a bounded pocket immediately behind
the obstacle, not an infinite wedge. This looks wrong at first glance and is correct.

The practical consequence is that **antenna height, not the algorithm, decides whether
terrain matters at all.** An emitter above the surrounding ridges sees over all of them, and
the occlusion model silently stops mattering while still being perfectly correct. Keep masts
at a realistic scale (tens of metres) or the mechanic evaporates.

### Antenna height is ours, not the model's

Vanilla raises the emitter by the model's own height (`m_generatedInfo.m_size.y`). We do
**not** copy that, because it would couple gameplay to whichever art we managed to clone.
Measured from the prefab inventory:

| Candidate | Footprint | Model height | Gating |
|---|---|---|---|
| Radio Mast Tall | 2x2 | 220.0 m | NaturalDisasters |
| Radio Mast Short | 2x1 | 100.0 m | NaturalDisasters |
| Water Tower | 2x2 | 27.8 m | base game |

A 27.8 m emitter versus a 220 m one is a completely different game. So each tower tier
carries its **own `m_antennaHeight`** and the emitter sits at
`terrainHeight + m_antennaHeight`, independent of the mesh. Art becomes purely cosmetic and
coverage behaves identically for every player. Clone sources are then free to differ:

- **Tower**: `Radio Mast Tall` / `Radio Mast Short` when present, else `Water Tower`.
- **Data Centre**: `Police Headquarters` (6x4, 28.2 m) — a plain base-game box with no
  particle effects, unlike the plant-style alternatives.

There is no `m_effects` array on `BuildingInfo` or `BuildingAI` — particle effects hang off
the *concrete* AI (e.g. `WaterPipeAI.m_connectionEffect`), so replacing the AI component
drops them automatically. Effects attached to `m_props` entries would survive, but none of
our chosen sources carry any.

`BuildingInfo.Prop` is `{ m_prop, m_tree, m_position, m_angle, m_probability, m_fixedHeight,
m_requiredLength }` — that is where dish and antenna props get attached to dress a clone.

### Tower tiers are separate prefabs

No vanilla player building has a player-triggered upgrade — `GetUpgradeInfo` is declared
only on `BuildingAI` / `PlayerBuildingAI` / `PrivateBuildingAI` and is driven only for
zoned buildings. Short vs. Tall Radio Mast are two prefabs differing in
`m_transmitterPower`, which drives both emitted power and radius. We follow that. A taller
tower wins twice: more power, and a taller model raising the emitter.

### Backhaul is a flood fill, not pathfinding

Water, heating and electricity do not use `PathManager`. `WaterManager` uses
`PulseGroup` / `PulseUnit` / `Cell` — a union-find flood fill over the pipe node graph,
amortised across 256 frames (0–127 reset and seed, 128–255 BFS with budget
`(frame - 127) * m_conductiveCells >> 7`, uncapped on frame 255). Pathfinding is for
vehicles and citizens.

**We deliberately implement much less than that.** Water needs pressure allocation and
conduction into a cell grid because consumers query by world position; our towers attach at
their own `m_paths` stub node, so all we need is connected-component labelling over the
segment graph. `BackhaulGraph` therefore runs a plain BFS in a single pass once per sweep —
a backhaul network is a few hundred nodes in practice against a 32768 ceiling. Porting the
ring buffer, union-find merges and 128-frame amortisation would be copying machinery we have
no use for. The one idiom worth keeping is the half-built-network guard,
`m_buildIndex >= (frame & 0xFFFFFF80u)`.

Bandwidth is pooled **per component**, not city-wide: two unconnected halves of a network
are two separate businesses and must not prop each other up. City-wide totals exist only for
the overview and diagnostics.

### Economy hooks into existing lines

`ItemClass.Service` and `SubService` are closed enums with the budget UI and save data
sized to them; all 42 public service slots are used. There is no room for a WISP budget
line.

- **Upkeep**: derive from `PlayerBuildingAI`, set `m_maintenanceCost`, override
  `GetBudgetItemClass()`. That one override drives the budget slider multiplier, the
  production-rate scaling, the `m_expenses[]` bucket and the tooltips. No custom debiting.
- **Revenue**: `EconomyManager.Resource.PublicIncome`. **Not** `PrivateIncome` — it applies
  a zoned tax rate and `PrivateClassIndex` returns -1 for public services, so the money
  would vanish from the ledger.
- **Our own ledger is required.** `EconomyManager` keeps only 182-class aggregates; there is
  no per-building revenue anywhere. `GetIncomeAndExpenses` sums the 16 completed periods and
  excludes the live accumulator, so vanilla panels lag us by one 256-frame period.

### Posting cadence and rounding

Revenue is quoted weekly but posted per sweep. `SIMULATION_WEEK_FRAMES` is 4096 and a sweep
is 256 frames, so weekly figures are divided by 16 before posting.

`WispLedger` carries the sub-unit remainder between sweeps. This is not fussiness: truncating
each of 16 postings to an integer loses up to 16 currency units a week, which for a small
operator is more than the revenue itself. Without the carry, a young network earns nothing at
all and looks broken.

## Units

The simulation works in two raw quantities that are presented differently:

- **Bandwidth** is stored directly in **Mbps**, so there is no hidden conversion — a data
  centre's 2000 is 2 Gbps. `Units.Bandwidth` switches to Gbps above 1000.
- **Signal** is stored as the coverage grid's linear "rate" and displayed as **dBm**. Real
  received power is logarithmic, so the two are related by a log curve rather than a scale
  factor. `Units` anchors that curve at two points: the default subscribe threshold sits near
  −80 dBm (marginal but usable) and a strong signal near a mast near −40 dBm, clamped to
  −100…−20 dBm.

`Units.LevelFromDbm` is the inverse, which lets the settings page express the subscribe
threshold in dBm while the simulation keeps working in linear levels.

## Threading

| Runs on | What |
|---|---|
| Simulation thread | `SimulationStepImpl`, all four `IThreadingExtension.OnBefore/AfterSimulation*`, `OnSaveData` / `OnLoadData` |
| Main thread | `OnUpdate`, all rendering, all Unity API calls |

Raw `m_buildings` / `m_nodes` / `m_segments` buffers are unlocked and mutated only on the
simulation thread. UI writes must go through `SimulationManager.AddAction(...)`.
`BuildingManager.m_buildingGrid` *is* lock-guarded — take
`Monitor.TryEnter(grid, SimulationManager.SYNCHRONIZE_TIMEOUT)` for off-thread queries.

`subStep` is `0` when paused and `1000` during the new-game fast-forward. Early-out on both,
as `ImmaterialResourceManager` and `WaterManager` do.

## Simulation manager registration

`SimulationManager.RegisterManager(UnityEngine.Object)` is public static and registers one
object as `ISimulationManager`, `IRenderableManager`, `IAudibleManager` and
`ITerrainManager` at once. `SimulationManagerBase` does **not** implement
`ISimulationManager` — declare it and supply explicit forwarders, as every vanilla manager
does.

Three traps:

1. **Never implement `GetData` for persistence.** `SimulationManager.Data.Serialize` writes
   assembly-qualified type names into the savegame, so a save made with the mod would fail
   to load without it. Use `ISerializableData` instead.
2. `SimulationManager.m_managers` is static and never cleared — guard against
   double-registration on a second load.
3. `Singleton<T>` uses `DontDestroyOnLoad`, so our arrays survive into the next city. Reset
   them in `UpdateData(SimulationManager.UpdateMode)`.

## Prefab creation — read this before touching `src/Prefabs`

Proven by two shipped mods: `ElevatedTrainStationTrack` (workshop `515489008`) and
`NetworkExtensions2` (`812125426`).

Clone the **whole GameObject**, never just the info — `InitializePrefab()` reads mesh and
material off the `Renderer` / `MeshFilter` components, so those fields are outputs.
`m_buildingAI` and `BuildingAI.m_info` are `[NonSerialized]`, so `Instantiate` leaves them
null and `InitializePrefab` rewires them. That is why the pattern works.

Nets differ: `NetInfo.InitializePrefab()` calls `m_netAI.InitializePrefab()` **only** in the
`if (m_netAI == null)` branch. If we assign `m_netAI` ourselves we must set `m_info` and
call `InitializePrefab()` by hand, and `DestroyImmediate` the cloned original AI first.

**Backhaul must not conduct water.** `WaterManager` identifies pipes purely by
`m_class.m_service == Service.Water && m_class.m_level <= Level2`. We use a fresh
`ItemClass` at `Service.Water` + **`Level3`**: visible in the Water & Sewage tab, invisible
to `WaterManager`. *(Verified against the four service/level guards, not exhaustively
through the grid-conductivity code — smoke-test it.)*

Toolbar placement is free. `GeneratedScrollPanel.CollectAssets` needs only a matching
`m_class.m_service`, `m_placementStyle == Placement.Manual`, and `m_availableIn` including
`Availability.Game`.

### Keeping backhaul out of the water network

Sharing `Service.Water` and `Layer.WaterPipes` with real pipes has consequences beyond
`WaterManager`. Node snapping matches on **service, sub-service and layer — never level** —
so by default backhaul merges straight into water mains. Three things keep them apart:

- `BackhaulNetAI.CanConnect(other)` returns true only for another `BackhaulNetAI`. The engine
  requires both nets to agree (`a.CanConnect(b) && b.CanConnect(a)`), so refusing from one
  side is sufficient.
- `m_connectionClass` is set to our own `ItemClass` and `m_intersectClass` to null, so we
  never match through the inherited Water Pipe identity. (`GetConnectionClass()` falls back
  to `m_class` when `m_connectionClass` is null.)
- `m_buildHeight = -6` puts backhaul below water mains at `-2`. Each net carries a ±1
  collision envelope around its build height, so at equal depth the tool rejects a crossing.
  `m_buildHeight` is a plain authored field — `InitializePrefab` never recomputes it.

### Info views are borrowed, not owned

`InfoManager.InfoMode` is a closed 43-value enum, so there is no way to add a WISP view.
Two separate problems hide behind that:

- **Rendering** — solved properly by our own `IRenderableManager` overlay (the same one that
  draws the coverage heatmap), which can draw in any view including the default one.
- **Selection and bulldozing** — driven by `ToolBase.GetService()`, which picks a
  `RaycastService` from `InfoManager.CurrentMode`; the default view accepts
  `ItemClass.Layer.Default` only. It is `public virtual`, so a targeted Harmony postfix on
  `BulldozeTool.GetService` can OR in `Layer.WaterPipes`.

Until both exist, `GetPlacementInfoMode` on the backhaul AI *and* on both building AIs
borrows `InfoMode.Water` / `SubInfoMode.PipeWater` so the buried network stays visible while
placing anything that connects to it.

### The overlay quad's UV mapping is transposed

`OverlayEffect.DrawQuad` hands the shader only the quad's corner coordinates
(`CornersAC` = `(a.x, a.z, c.x, c.z)`, `CornersBD` likewise) and derives UVs there. That
shader runs **u along world z and v along world x** — the opposite of what the `a`/`b`/`c`/`d`
corner order suggests, and not something the C# reveals.

So `CoverageGrid` cell `(x, z)` must be written to texel `(z, x)`:

```csharp
_overlayPixels[x * Resolution + z] = SignalColor(cells[z * Resolution + x]);
```

Writing it the obvious way puts the heatmap in the wrong place while leaving the simulation
correct — which is a confusing failure, because every number checks out. Established
empirically by drawing rings at known world positions and cycling all eight square symmetries
in game.

### The failure mode that eats cities

```csharp
// BuildingManager.UpdateData — and NetManager.UpdateData does the same
BuildingInfo info = m_buildings.m_buffer[i].Info;
if ((object)info == null) ReleaseBuilding((ushort)i);
```

If our prefabs fail to register, every placed Tower, Data Centre and Backhaul segment is
**silently released**, and the next autosave writes that loss permanently.
`Managers_UpdateData` swallows exceptions, so there is no error. Our `OnLoadData` runs in
`LateUpdateData`, after the purge, so it cannot rescue anything.

Three mandatory defences:

1. Register on the main thread **before** `LoadingManager`'s `EssentialScenesLoaded` queue
   item. `OnCreated` is too early on a cold start (the vanilla prefabs do not exist yet) and
   `OnLevelLoaded` is far too late. Never spin-wait inside a `QueueLoadingAction`:
   `LoadingManager.Update()` peeks the queue head and only dequeues when the enumerator
   finishes, so waiting on prefabs deadlocks the loading screen. Use a `DontDestroyOnLoad`
   MonoBehaviour polling in `Update()`, plus a Harmony prefix on the
   `EssentialScenesLoaded` state machine as a hard guarantee.
2. After `InitializePrefabs`, assert `PrefabCollection<T>.LoadedExists(name)` for every
   prefab and read back `LoadingManager.instance.m_brokenAssets`. On failure, **block
   saving** rather than let `UpdateData` shred the city.
3. Harmony prefix on `BuildingManager.UpdateData` / `NetManager.UpdateData` calling
   `BindPrefabs()` first. `BindPrefabs` preserves `m_name` on unresolved slots, so a late
   registration still re-binds. (Simulation thread — re-bind only, never create.)

### Other prefab pitfalls

- **`gameObject.name` is a permanent save-format contract.** Renaming it orphans every
  existing instance. Namespaced (`WISP_Tower`) so workshop assets cannot collide.
- `OnCreated` can fire more than once — guard it.
- Loading save A then save B with the same environment does not run `DestroyAllPrefabs`, so
  re-registering throws "Duplicate prefab name". Guard with `LoadedExists`, not a mod-side
  bool — if the environment *did* change, everything was wiped and we must re-create.
- `m_requiredExpansion` / `m_requiredModderPack` are inherited by clones and silently gate
  registration. Zero them, or clone a base-game asset.
- Every `PrefabException` ends in `m_brokenAssets` plus a log line. Nothing surfaces to the
  user.

## UI

**Vanilla panels are not built in code.** Every `WorldInfoPanel` / `OverviewPanelBase` is a
`UICustomControl` on a prefab in `UIView.library`; `Start()` only does `Find<T>("ChildName")`
lookups and `UpdateBindings()` pushes values in. We cannot subclass and inherit a layout, and
`UIDynamicPanels` has no public registration API. So:

- **Per-building**: let the vanilla `CityServiceWorldInfoPanel` open (it does, for any
  `PlayerBuildingAI`) and inject our section as a child of its `"Wrapper"` panel.
- **City overview**: a standalone `UIPanel` on `UIView.GetAView()`.

Cheapest first step, with no UI code at all: `CityServiceWorldInfoPanel` already sets
`m_BuildingInfo.text = buildingAI.GetLocalizedStats(...)` and
`m_Status.text = buildingAI.GetLocalizedStatus(...)`. Override those two virtuals.

Patterns worth copying:

- `HotelWorldInfoPanel` — the AI owns `GetIncome` / `GetExpenses` / `GetProfit` and the panel
  just prints. Do this; it is much cleaner than Industries computing profit inline.
- `HotelWorldInfoPanel.RefreshPopBar` — encodes a cap in both `UIProgressBar.width` and
  `.maxValue` while `.value` carries current draw, with an `"x / y"` caption. Exactly the
  shape of a bandwidth capacity-vs-demand meter.
- `UITemplateList<T>` for repeated rows; `IndustryWorldInfoPanel.SafelyNormalize` is public.

`WorldInfoPanel.LateUpdate()` calls `UpdateBindings()` **every frame** while visible — keep
per-target setup in `OnSetTarget` and only values in `UpdateBindings`.

Do not call `IndustryWorldInfoPanel.instance.GetResourceColor(...)`; that singleton is null
without the Industries DLC panel loaded.

## Persistence

`ISerializableData.SaveData(id, byte[])` backed by
`SimulationManager.m_serializableDataStorage`, a `Dictionary<string, byte[]>` serialized
separately from manager data. Use `DataSerializer` + `EncodedArray.Byte` inside an
`IDataContainer` for the large arrays; the version header comes back as `s.version`, giving
free migration handling.

`OnLoadData` runs *after* the prefab purge, so it must validate every stored building id
against live `m_buildings.m_buffer[i].m_flags` and `.Info`, zeroing orphans.

Per-building state on **our own** buildings uses `Building.m_customBuffer1` /
`m_customBuffer2` (ushort each), as `UniqueFactoryAI` and `WarehouseAI` do. Coverage state
for *covered* buildings uses a parallel `byte[BuildingManager.MAX_BUILDING_COUNT]` (49152).
`Building.m_flags` has no spare bits; `m_flags2` has bits 22–31 free.

## Notifications

`Notification.Problem1` is a fully-consumed 64-bit flag enum. `Problem2` has free bits, but
icons and tooltips resolve reflectively from *attributes on the enum members*
(`Utils.GetOrderedEnumData<Notification.Problem2>("Text")`), so a custom bit renders no icon.
We raise `Notification.Problem1.NoResources` for bandwidth starvation — it has an icon and
reads correctly — and carry WISP-specific wording in `GetLocalizedStatus`.

## Useful trivia

The game already ships a `FreeWifi` district policy
(`DistrictPolicies.Services.FreeWifi`) that cuts mail accumulation to roughly 21% at a
per-building cost of 12–13. Out of scope for now, but the obvious future tie-in.
