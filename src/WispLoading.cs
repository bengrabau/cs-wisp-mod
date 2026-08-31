using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using ICities;
using ColossalFramework;
using WispMod.Prefabs;
using WispMod.Simulation;
using WispMod.UI;

namespace WispMod
{
    /// <summary>
    /// Level lifecycle hook: starts prefab registration, joins WispManager to the simulation
    /// and render loops, and emits the development-time prefab inventories.
    /// </summary>
    public sealed class WispLoading : LoadingExtensionBase
    {
        private static bool _managerRegistered;

        public override void OnCreated(ILoading loading)
        {
            base.OnCreated(loading);

            // OnCreated can fire more than once: LoadingWrapper.GetImplementations is
            // subscribed to both eventPluginsChanged and eventPluginsStateChanged, and each
            // re-runs the extension constructors. Ensure() and Rearm() are both idempotent.
            PrefabRegistrar.Reset();
            PrefabInitializer.Rearm();
            PrefabInitializer.Ensure();
            EnsureManagerRegistered();
        }

        /// <summary>
        /// Joins <see cref="WispManager"/> to the simulation and render loops.
        /// <para>
        /// Registered here rather than in <c>OnLevelLoaded</c> so we are in place before
        /// <c>Managers_UpdateData</c> runs — that is what clears the previous city's grid, and
        /// <c>Singleton&lt;T&gt;</c> is <c>DontDestroyOnLoad</c> so the data would otherwise
        /// carry over.
        /// </para>
        /// <para>
        /// <c>SimulationManager.m_managers</c> is static and never cleared, hence the guard:
        /// registering twice would step the grid twice per frame.
        /// </para>
        /// </summary>
        private static void EnsureManagerRegistered()
        {
            if (_managerRegistered)
            {
                return;
            }

            // One call enrols the object as both ISimulationManager and IRenderableManager.
            SimulationManager.RegisterManager(Singleton<WispManager>.instance);
            _managerRegistered = true;
            Log.Info("WispManager registered with the simulation and render loops.");
        }

        public override void OnLevelUnloading()
        {
            base.OnLevelUnloading();
            WispPanelManager.Destroy();
        }

        public override void OnLevelLoaded(LoadMode mode)
        {
            base.OnLevelLoaded(mode);

            if (mode != LoadMode.LoadGame && mode != LoadMode.NewGame &&
                mode != LoadMode.NewGameFromScenario)
            {
                return;
            }

            WispPanelManager.Create();

            PrefabInventory.Dump();
            PropInventory.Dump();
            NetDiagnostics.Dump();
        }
    }

    /// <summary>
    /// Writes every loaded <see cref="BuildingInfo"/> to a file next to the save games, so we
    /// can choose clone sources from real data rather than guesswork.
    /// <para>
    /// Development aid only — this goes away once the clone sources are settled.
    /// </para>
    /// </summary>
    internal static class PrefabInventory
    {
        private const string FileName = "WispMod_prefabs.txt";

        internal static void Dump()
        {
            try
            {
                string path = InventoryPath(FileName);

                StringBuilder sb = new StringBuilder(1 << 18);
                // m_requiredExpansion / m_requiredModderPack are the two fields that actually
                // gate PrefabCollection.InitializePrefabImpl, so they are what decides whether
                // a given prefab is safe to use as a clone source. (The older m_dlcRequired is
                // marked obsolete in favour of a GetRequiredDLCs() that this build does not
                // actually declare.)
                sb.AppendLine("name\tservice\tsubservice\tlevel\tsize\theight\tplacement\texpansion\tmodderpack\tai");

                int count = PrefabCollection<BuildingInfo>.LoadedCount();
                int written = 0;

                for (uint i = 0; i < count; i++)
                {
                    BuildingInfo info = PrefabCollection<BuildingInfo>.GetLoaded(i);
                    if (info == null || info.m_class == null)
                    {
                        continue;
                    }

                    sb.Append(info.name).Append('\t')
                      .Append(info.m_class.m_service).Append('\t')
                      .Append(info.m_class.m_subService).Append('\t')
                      .Append(info.m_class.m_level).Append('\t')
                      .Append(info.m_cellWidth).Append('x').Append(info.m_cellLength).Append('\t')
                      .Append(Height(info).ToString("0.0", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(info.m_placementStyle).Append('\t')
                      .Append(info.m_requiredExpansion).Append('\t')
                      .Append(info.m_requiredModderPack).Append('\t')
                      .Append(info.m_buildingAI == null ? "<none>" : info.m_buildingAI.GetType().Name)
                      .AppendLine();

                    written++;
                }

                File.WriteAllText(path, sb.ToString());
                Log.Info("Wrote " + written + " building prefabs to " + path);
            }
            catch (Exception e)
            {
                Log.Exception("Failed to write the prefab inventory.", e);
            }
        }

        /// <summary>
        /// Model height. Vanilla adds this to the emitter position; we deliberately do not
        /// (see docs/ARCHITECTURE.md), but it is still the best proxy for how a mesh reads
        /// as a tower.
        /// </summary>
        private static float Height(BuildingInfo info)
        {
            return info.m_generatedInfo == null ? 0f : info.m_generatedInfo.m_size.y;
        }

        internal static string InventoryPath(string fileName)
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.Combine(Path.Combine("Colossal Order", "Cities_Skylines"), fileName));
        }
    }

    /// <summary>
    /// Dumps the loaded <see cref="PropInfo"/> set, so we can dress cloned buildings with
    /// dishes and antennae via <c>BuildingInfo.m_props</c> rather than depending on a
    /// particular mesh looking right.
    /// </summary>
    internal static class PropInventory
    {
        private const string FileName = "WispMod_props.txt";

        internal static void Dump()
        {
            try
            {
                StringBuilder sb = new StringBuilder(1 << 18);
                sb.AppendLine("name\tclass\tsize\texpansion\tmodderpack");

                int count = PrefabCollection<PropInfo>.LoadedCount();
                int written = 0;

                for (uint i = 0; i < count; i++)
                {
                    PropInfo info = PrefabCollection<PropInfo>.GetLoaded(i);
                    if (info == null)
                    {
                        continue;
                    }

                    Vector3 size = info.m_generatedInfo == null
                        ? Vector3.zero
                        : info.m_generatedInfo.m_size;

                    sb.Append(info.name).Append('\t')
                      .Append(info.m_class == null ? "<none>" : info.m_class.name).Append('\t')
                      .Append(size.x.ToString("0.0", CultureInfo.InvariantCulture)).Append('x')
                      .Append(size.y.ToString("0.0", CultureInfo.InvariantCulture)).Append('x')
                      .Append(size.z.ToString("0.0", CultureInfo.InvariantCulture)).Append('\t')
                      .Append(info.m_requiredExpansion).Append('\t')
                      .Append(info.m_requiredModderPack)
                      .AppendLine();

                    written++;
                }

                string path = PrefabInventory.InventoryPath(FileName);
                File.WriteAllText(path, sb.ToString());
                Log.Info("Wrote " + written + " props to " + path);
            }
            catch (Exception e)
            {
                Log.Exception("Failed to write the prop inventory.", e);
            }
        }
    }
}
