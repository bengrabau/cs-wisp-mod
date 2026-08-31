using System;
using System.Collections.Generic;
using WispMod.Buildings;
using WispMod.Network;
using WispMod.UI;
using UnityEngine;

namespace WispMod.Prefabs
{
    /// <summary>
    /// Owns when our prefabs get created, and refuses to let a broken registration reach a
    /// save file.
    /// <para>
    /// Timing is the hard part. Registration must happen on the main thread before
    /// <c>LoadingManager.EssentialScenesLoaded</c> executes: <c>OnCreated</c> is too early on
    /// a cold start (the vanilla prefabs do not exist yet) and <c>OnLevelLoaded</c> is far too
    /// late — by then <c>BuildingManager.UpdateData</c> has already released every building
    /// whose prefab was missing.
    /// </para>
    /// <para>
    /// Note that we cannot simply wait inside a queued loading action:
    /// <c>LoadingManager.Update</c> peeks the queue head and only dequeues when the enumerator
    /// finishes, so waiting on prefabs from inside the queue deadlocks the loading screen.
    /// </para>
    /// </summary>
    internal static class PrefabRegistrar
    {
        private static readonly object Gate = new object();

        private static bool _attempted;

        /// <summary>
        /// True when registration ran and something did not land. While set, saving is
        /// blocked — see <c>Patches.SaveLevelPatch</c>.
        /// </summary>
        internal static bool RegistrationFailed { get; private set; }

        /// <summary>Resets per level load, before anything is registered.</summary>
        internal static void Reset()
        {
            lock (Gate)
            {
                _attempted = false;
                RegistrationFailed = false;
            }
        }

        /// <summary>
        /// Registers everything, once. Safe to call from several hooks — the polling
        /// initialiser and the <c>EssentialScenesLoaded</c> backstop both call it, and
        /// whichever arrives first wins.
        /// </summary>
        /// <param name="source">Which hook triggered this, for the log.</param>
        internal static void EnsureRegistered(string source)
        {
            lock (Gate)
            {
                if (_attempted)
                {
                    return;
                }

                _attempted = true;
            }

            try
            {
                Log.Info("Registering prefabs (triggered by " + source + ").");
                bool ok = RegisterAll();

                if (!ok)
                {
                    RegistrationFailed = true;
                    Log.Error(
                        "One or more WISP prefabs failed to register. Saving is now blocked to " +
                        "protect your city — placed WISP buildings would be permanently lost.");
                }
                else
                {
                    Log.Info("All prefabs registered.");
                }
            }
            catch (Exception e)
            {
                RegistrationFailed = true;
                Log.Exception("Prefab registration threw. Saving is blocked.", e);
            }
        }

        /// <summary>
        /// Tower tier definition. Antenna height is ours rather than the mesh's, so the three
        /// tiers play identically regardless of which clone source was available.
        /// </summary>
        private struct TowerSpec
        {
            public string Name;
            public string[] Sources;
            public float AntennaHeight;
            public int TransmitterPower;
            public float CoverageRadius;
            public int BandwidthCapacity;
            public int SubscriberCapacity;
            public int ConstructionCost;
            public int MaintenanceCost;
            public int UIPriority;
            public string[] Props;
        }

        /// <summary>
        /// Prefab names are a permanent save-format contract — renaming one orphans every
        /// placed instance. They are namespaced so a workshop asset can never collide.
        /// </summary>
        private static readonly TowerSpec[] Towers =
        {
            new TowerSpec
            {
                Name = "WISP_Tower_1",
                Sources = new[] { "Radio Mast Short", "Water Tower", "Water Tower EU" },
                AntennaHeight = 12f, TransmitterPower = 60, CoverageRadius = 600f, BandwidthCapacity = 1000, SubscriberCapacity = 100,
                ConstructionCost = 8000, MaintenanceCost = 300, UIPriority = 60,
                Props = new[] { "Wifi antenna" }
            },
            new TowerSpec
            {
                Name = "WISP_Tower_2",
                Sources = new[] { "Radio Mast Tall", "Radio Mast Short", "Water Tower", "Water Tower EU" },
                AntennaHeight = 30f, TransmitterPower = 75, CoverageRadius = 1100f, BandwidthCapacity = 2500, SubscriberCapacity = 250,
                ConstructionCost = 20000, MaintenanceCost = 900, UIPriority = 61,
                Props = new[] { "Wifi antenna", "Microwave antenna" }
            },
            new TowerSpec
            {
                Name = "WISP_Tower_3",
                Sources = new[] { "Radio Mast Tall", "Radio Mast Short", "Water Tower", "Water Tower EU" },
                AntennaHeight = 60f, TransmitterPower = 90, CoverageRadius = 1800f, BandwidthCapacity = 5000, SubscriberCapacity = 500,
                ConstructionCost = 45000, MaintenanceCost = 2200, UIPriority = 62,
                Props = new[] { "Wifi antenna", "Microwave antenna", "Satellite" }
            }
        };

        private const string DataCentreName = "WISP_DataCentre";
        private const string BackhaulName = "WISP_Backhaul";
        private const string CollectionName = "WISP";

        /// <summary>
        /// Creates and registers the tower, data centre and backhaul prefabs.
        /// </summary>
        /// <returns>True when every prefab is confirmed present.</returns>
        private static bool RegisterAll()
        {
            WispItemClasses.EnsureCreated();

            // Backhaul first, and this order is mandatory. BuildingInfo.InitializePrefab
            // resolves every m_paths entry through PrefabCollection<NetInfo>.FindLoaded and
            // *throws* PrefabException when it cannot — which would silently drop all four
            // buildings into m_brokenAssets.
            if (!RegisterBackhaul())
            {
                return false;
            }

            bool ok = RegisterBuildings();
            RegisterNames();
            return ok;
        }

        /// <summary>
        /// Gives our prefabs display names. Without these every panel shows the raw lookup,
        /// e.g. BUILDING_TITLE[WISP_Tower_3]:0.
        /// </summary>
        private static void RegisterNames()
        {
            LocaleInjector.Register("WISP_Tower_1",
                "Relay Mast",
                "A 12 m mast for local coverage. Cheap to run, but easily blocked by terrain - " +
                "site it high and in line of sight of its customers.");

            LocaleInjector.Register("WISP_Tower_2",
                "Sector Tower",
                "A 30 m tower carrying more radios and a fatter backhaul link. Sees over modest " +
                "ridges that would block a relay mast.");

            LocaleInjector.Register("WISP_Tower_3",
                "Macro Tower",
                "A 60 m tower covering a wide area with capacity for hundreds of customers. " +
                "Expensive, and still beaten by a big enough hill.");

            LocaleInjector.Register(DataCentreName,
                "WISP Data Centre",
                "Supplies bandwidth to every tower reachable over the backhaul network. " +
                "Oversubscribe it and service quality drops for all of them.");

            LocaleInjector.RegisterNet(BackhaulName,
                "Backhaul Cable",
                "Buried fibre linking towers to a data centre. A tower with no backhaul " +
                "carries no customers.");

            LocaleInjector.Apply();
        }

        /// <summary>
        /// Builds and registers the buildings.
        /// <para>
        /// Every prefab is attempted independently and whatever succeeds is registered. An
        /// earlier version bailed on the first failure, so a single unavailable clone source
        /// took down all four buildings — including three that had built perfectly. Losing one
        /// prefab is a problem; losing the mod because of it is a much bigger one.
        /// </para>
        /// </summary>
        private static bool RegisterBuildings()
        {
            List<BuildingInfo> pending = new List<BuildingInfo>();
            bool complete = true;

            foreach (TowerSpec spec in Towers)
            {
                // LoadedExists rather than a mod-side flag: loading a second save with the same
                // environment leaves our prefabs in place, but an environment change runs
                // DestroyAllPrefabs and we must build them again.
                if (PrefabFactory.IsRegistered<BuildingInfo>(spec.Name))
                {
                    continue;
                }

                BuildingInfo tower = BuildTower(spec);
                if (tower == null)
                {
                    complete = false;
                    continue;
                }

                pending.Add(tower);
            }

            if (!PrefabFactory.IsRegistered<BuildingInfo>(DataCentreName))
            {
                BuildingInfo dataCentre = BuildDataCentre();
                if (dataCentre == null)
                {
                    complete = false;
                }
                else
                {
                    pending.Add(dataCentre);
                }
            }

            return PrefabFactory.RegisterAndVerify(CollectionName, pending.ToArray()) && complete;
        }

        private static BuildingInfo BuildTower(TowerSpec spec)
        {
            BuildingInfo source = PrefabFactory.FindFirstAvailable<BuildingInfo>(spec.Sources);
            if (source == null)
            {
                Log.Error("No clone source available for " + spec.Name + ".");
                return null;
            }

            BuildingInfo tower = PrefabFactory.Clone(source, spec.Name);
            ConfigureCommon(tower, WispItemClasses.Buildings, spec.UIPriority);
            AttachBackhaulNode(tower);
            AttachAntennaProps(tower, spec.Props);

            WispTowerAI ai = PrefabFactory.ReplaceAI<WispTowerAI>(tower);
            ai.m_antennaHeight = spec.AntennaHeight;
            ai.m_transmitterPower = spec.TransmitterPower;
            ai.m_coverageRadius = spec.CoverageRadius;
            ai.m_bandwidthCapacity = spec.BandwidthCapacity;
            ai.m_subscriberCapacity = spec.SubscriberCapacity;
            ai.m_constructionCost = spec.ConstructionCost;
            ai.m_maintenanceCost = spec.MaintenanceCost;

            // Towers are self-powered: solar and a backup generator on site, paid for through
            // upkeep. Demanding mains electricity would contradict RequireRoadAccess = false —
            // you would have to drag power lines up every ridge, which defeats the point of
            // siting for line of sight. Unpowered towers were also silently running at a third
            // of their rated output via Building.Flags.RateReduced.
            ai.m_electricityConsumption = 0;
            ai.m_waterConsumption = 0;
            ai.m_sewageAccumulation = 0;
            ai.m_garbageAccumulation = 0;

            return tower;
        }

        private static BuildingInfo BuildDataCentre()
        {
            // Both naming conventions: default themes use bare names, the European theme
            // suffixes them, and other themes may differ again.
            BuildingInfo source = PrefabFactory.FindFirstAvailable<BuildingInfo>(
                "Police Headquarters", "Police Headquarters EU",
                "Elementary School", "Elementary_School_EU",
                "Combustion Plant");

            if (source == null)
            {
                // Shape-based fallback, so an unseen map theme cannot cost us the building.
                source = PrefabFactory.FindBuildingLike(
                    new[]
                    {
                        ItemClass.Service.PoliceDepartment,
                        ItemClass.Service.Education,
                        ItemClass.Service.FireDepartment,
                        ItemClass.Service.Garbage
                    },
                    16, 48);
            }

            if (source == null)
            {
                Log.Error("No clone source available for " + DataCentreName + ".");
                return null;
            }

            BuildingInfo dataCentre = PrefabFactory.Clone(source, DataCentreName);
            ConfigureCommon(dataCentre, WispItemClasses.Buildings, 63);
            AttachBackhaulNode(dataCentre);
            AttachAntennaProps(dataCentre, new[] { "Satellite", "Microwave antenna" });

            WispDataCentreAI ai = PrefabFactory.ReplaceAI<WispDataCentreAI>(dataCentre);
            ai.m_bandwidthCapacity = 20000;
            ai.m_constructionCost = 60000;
            ai.m_maintenanceCost = 5000;
            ai.m_electricityConsumption = 240;

            return dataCentre;
        }

        private static bool RegisterBackhaul()
        {
            if (PrefabFactory.IsRegistered<NetInfo>(BackhaulName))
            {
                return true;
            }

            NetInfo source = PrefabFactory.FindFirstAvailable<NetInfo>("Water Pipe");
            if (source == null)
            {
                Log.Error("No clone source available for " + BackhaulName + ".");
                return false;
            }

            NetInfo backhaul = PrefabFactory.Clone(source, BackhaulName);
            backhaul.m_class = WispItemClasses.Backhaul;
            backhaul.m_availableIn = ItemClass.Availability.Game;
            backhaul.m_placementStyle = ItemClass.Placement.Manual;
            backhaul.m_UIPriority = 64;

            // Declare our own connection identity rather than inheriting Water Pipe's, so
            // nothing matches us into the water network. Paired with
            // BackhaulNetAI.CanConnect, which is the gate that actually refuses the join.
            backhaul.m_connectionClass = WispItemClasses.Backhaul;
            backhaul.m_intersectClass = null;

            // Run deeper than water mains. Both nets carry a +/-1 collision envelope around
            // their build height, so at Water Pipe's -2 the two would overlap and the tool
            // would reject a crossing. -6 clears it with room to spare.
            backhaul.m_buildHeight = -6f;

            BackhaulNetAI ai = PrefabFactory.ReplaceAI<BackhaulNetAI>(backhaul);
            ai.m_constructionCost = 120;
            ai.m_maintenanceCost = 12;

            return PrefabFactory.RegisterAndVerify(CollectionName, new[] { backhaul });
        }

        /// <summary>
        /// The three properties <c>GeneratedScrollPanel.CollectAssets</c> actually filters on,
        /// plus ordering. Get any of them wrong and the prefab registers but never appears.
        /// </summary>
        private static void ConfigureCommon(BuildingInfo info, ItemClass itemClass, int uiPriority)
        {
            info.m_class = itemClass;
            info.m_placementStyle = ItemClass.Placement.Manual;
            info.m_availableIn = ItemClass.Availability.Game;
            info.m_UIPriority = uiPriority;
        }

        /// <summary>
        /// Gives a building a backhaul connection point.
        /// <para>
        /// <c>BuildingDecoration.LoadPaths</c> walks <c>m_paths</c> on placement, creates the
        /// nodes and chains them into <c>Building.m_netNode</c>. Without one there is simply
        /// nothing for the network tool to snap to — which is why the cloned buildings could
        /// not be wired up.
        /// </para>
        /// <para>
        /// A single node with no second point creates an isolated stub: exactly the snap
        /// target we want, and no stray segment.
        /// </para>
        /// </summary>
        private static void AttachBackhaulNode(BuildingInfo info)
        {
            NetInfo backhaul = PrefabCollection<NetInfo>.FindLoaded(BackhaulName);
            if (backhaul == null)
            {
                // Should be impossible: the backhaul registers first and we bail if it fails.
                Log.Error("Backhaul net missing while attaching a node to " + info.name + ".");
                return;
            }

            // The node offset is taken literally, not projected onto the terrain: the backhaul
            // has m_useFixedHeight = true, and RequireFixedHeight returns true immediately for
            // any such net. A y of 0 therefore puts the stub at the building's own elevation —
            // ground level — and drawing from it drags the whole run up to the surface.
            // Sitting it at the net's own build height (-2) is what keeps it buried.
            BuildingInfo.PathInfo path = new BuildingInfo.PathInfo
            {
                m_netInfo = backhaul,
                m_nodes = new[] { new Vector3(0f, backhaul.m_buildHeight, 0f) },
                m_curveTargets = new Vector3[0],
                m_maxSnapDistance = 0.1f,
                m_invertSegments = false,

                // Without this, a failed snap resets the control point to elevation 0 and we
                // are back at the surface.
                m_keepElevation = true
            };

            info.m_paths = new[] { path };
        }

        /// <summary>
        /// Dresses a tower with antenna props, so the silhouette reads as a transmitter
        /// whichever mesh we cloned — this is what makes the Water Tower fallback acceptable.
        /// <para>
        /// Missing props are skipped rather than assigned. An unresolvable prop would throw
        /// <c>PrefabException</c> during <c>InitializePrefab</c>, which would drop the whole
        /// building and block saving — far too high a price for decoration.
        /// </para>
        /// </summary>
        private static void AttachAntennaProps(BuildingInfo info, string[] propNames)
        {
            float top = info.m_generatedInfo == null ? 8f : info.m_generatedInfo.m_size.y;
            List<BuildingInfo.Prop> props = new List<BuildingInfo.Prop>();

            for (int i = 0; i < propNames.Length; i++)
            {
                PropInfo prop = PrefabCollection<PropInfo>.FindLoaded(propNames[i]);
                if (prop == null)
                {
                    Log.Warn("Prop '" + propNames[i] + "' not found; skipping decoration.");
                    continue;
                }

                // Fan them around the mast top so they do not overlap.
                float angle = i * (360f / Mathf.Max(1, propNames.Length));
                float radians = angle * Mathf.Deg2Rad;

                props.Add(new BuildingInfo.Prop
                {
                    m_prop = prop,
                    m_position = new Vector3(Mathf.Sin(radians) * 1.5f, top, Mathf.Cos(radians) * 1.5f),
                    m_angle = angle,
                    m_probability = 100,
                    m_fixedHeight = true
                });
            }

            if (props.Count > 0)
            {
                info.m_props = props.ToArray();
            }
        }

        /// <summary>
        /// True once the vanilla prefab collections exist and cloning can succeed. The
        /// polling initialiser waits on this.
        /// </summary>
        /// <summary>
        /// The clone source we would rather have than the fallback. Waiting for this
        /// specifically is the difference between a mast and a water tower.
        /// </summary>
        private const string PreferredTowerSource = "Radio Mast Tall";

        internal static bool VanillaPrefabsAvailable()
        {
            try
            {
                if (PrefabCollection<BuildingInfo>.LoadedCount() <= 0 ||
                    PrefabCollection<NetInfo>.LoadedCount() <= 0)
                {
                    return false;
                }

                // Deliberately stricter than "some collection has loaded". Prefab collections
                // arrive in stages, so firing on the first one clones from whatever happens to
                // exist at that instant — which is how a player who owns Natural Disasters
                // ended up with water towers instead of radio masts.
                //
                // Holding out for the preferred source costs nothing: the
                // EssentialScenesLoaded backstop registers at the deadline regardless, so a
                // player without that DLC still gets the fallback rather than waiting forever.
                return PrefabCollection<BuildingInfo>.LoadedExists(PreferredTowerSource);
            }
            catch (Exception)
            {
                // Collections not stood up yet.
                return false;
            }
        }
    }
}
