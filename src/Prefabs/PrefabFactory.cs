using System;
using System.Linq;
using UnityEngine;

namespace WispMod.Prefabs
{
    /// <summary>
    /// Clones and registers prefabs at runtime.
    /// <para>
    /// See docs/ARCHITECTURE.md before changing anything here. Two rules are load-bearing:
    /// the whole GameObject must be cloned (mesh and material are read off its components by
    /// <c>InitializePrefab</c>, they are outputs not inputs), and a prefab's
    /// <c>gameObject.name</c> is a permanent save-format contract.
    /// </para>
    /// </summary>
    internal static class PrefabFactory
    {
        /// <summary>
        /// Which vanilla asset each of our prefabs was cloned from, for the diagnostics dump.
        /// Worth surfacing because the answer depends on DLC and on load timing, so "why does
        /// my tower look like a water tower" is otherwise unanswerable without a debugger.
        /// </summary>
        internal static readonly System.Collections.Generic.Dictionary<string, string> CloneSources =
            new System.Collections.Generic.Dictionary<string, string>();

        /// <summary>Parent for our cloned prefabs, kept alive across level loads.</summary>
        private static GameObject _container;

        internal static GameObject Container
        {
            get
            {
                if (_container == null)
                {
                    _container = new GameObject("WispModPrefabs");
                    UnityEngine.Object.DontDestroyOnLoad(_container);
                }

                return _container;
            }
        }

        /// <summary>
        /// Finds a loaded prefab by name, trying each candidate in order.
        /// <para>
        /// Used so we can prefer a good-looking DLC asset while still falling back to a
        /// base-game one, rather than taking a hard DLC dependency.
        /// </para>
        /// </summary>
        /// <returns>The first candidate that exists, or null if none do.</returns>
        internal static T FindFirstAvailable<T>(params string[] candidateNames) where T : PrefabInfo
        {
            foreach (string name in candidateNames)
            {
                T found = Resources.FindObjectsOfTypeAll<T>()
                    .FirstOrDefault(p => p != null && p.name == name);

                if (found != null)
                {
                    Log.Info("Clone source resolved: '" + name + "' for " + typeof(T).Name + ".");
                    return found;
                }

                Log.Info("Clone source '" + name + "' unavailable; trying next.");
            }

            return null;
        }

        /// <summary>
        /// Last-resort clone source: any base-game building of roughly the right shape.
        /// <para>
        /// Building collections are per map theme, so the same asset appears as
        /// "Police Headquarters" in the default themes and "Police Headquarters EU" in the
        /// European one — and future themes or DLC can add more variants. Matching on shape
        /// rather than on name means a theme we have never seen still gets a usable source,
        /// instead of the mod silently losing a building.
        /// </para>
        /// </summary>
        /// <param name="services">Acceptable services, most preferred first.</param>
        internal static BuildingInfo FindBuildingLike(
            ItemClass.Service[] services, int minCells, int maxCells)
        {
            int count = PrefabCollection<BuildingInfo>.LoadedCount();

            // Outer loop over services so the preference order is honoured.
            for (int s = 0; s < services.Length; s++)
            {
                for (uint i = 0; i < count; i++)
                {
                    BuildingInfo info = PrefabCollection<BuildingInfo>.GetLoaded(i);

                    if (info == null || info.m_class == null ||
                        info.m_class.m_service != services[s] ||
                        info.m_placementStyle != ItemClass.Placement.Manual ||
                        info.m_requiredExpansion != SteamHelper.ExpansionBitMask.None ||
                        info.m_requiredModderPack != SteamHelper.ModderPackBitMask.None)
                    {
                        continue;
                    }

                    int cells = info.m_cellWidth * info.m_cellLength;
                    if (cells < minCells || cells > maxCells)
                    {
                        continue;
                    }

                    Log.Info("Clone source resolved by shape: '" + info.name + "'.");
                    return info;
                }
            }

            return null;
        }

        /// <summary>
        /// Deep-clones a prefab's GameObject and prepares it for registration.
        /// </summary>
        /// <param name="newName">
        /// Permanent identity in the save file. Namespace it (e.g. "WISP_Tower_01") so a
        /// workshop asset can never collide — on collision, one of the two silently loses.
        /// </param>
        internal static T Clone<T>(T original, string newName) where T : PrefabInfo
        {
            if (original == null)
            {
                throw new ArgumentNullException("original");
            }

            CloneSources[newName] = original.name;

            GameObject go = UnityEngine.Object.Instantiate(original.gameObject);
            go.name = newName;
            go.transform.SetParent(Container.transform);

            // Park it far off-map so it can never be seen or interacted with.
            go.transform.localPosition = new Vector3(-7500f, -7500f, -7500f);
            go.SetActive(false);

            T clone = go.GetComponent<T>();
            clone.name = newName;

            // Force InitializePrefab to run again for the clone.
            clone.m_prefabInitialized = false;

            // Clones inherit these from their source and they silently gate registration in
            // PrefabCollection.InitializePrefabImpl. Clearing them keeps the mod installable
            // for players who do not own whatever DLC we cloned from.
            clone.m_requiredExpansion = SteamHelper.ExpansionBitMask.None;
            clone.m_requiredModderPack = SteamHelper.ModderPackBitMask.None;

            return clone;
        }

        /// <summary>
        /// Swaps a clone's inherited AI for one of ours.
        /// <para>
        /// The old AI component survives <c>Instantiate</c> (only the <c>[NonSerialized]</c>
        /// <c>m_buildingAI</c> / <c>m_netAI</c> *references* come back null), so it must be
        /// destroyed or <c>GetComponent</c> stays ambiguous.
        /// </para>
        /// <para>
        /// We then leave the info's AI field null on purpose. <c>InitializePrefab</c> takes its
        /// <c>GetComponent</c> branch, wires <c>m_info</c> and calls the AI's own
        /// <c>InitializePrefab()</c> — and for <see cref="NetInfo"/> that call happens
        /// <i>only</i> in that branch, so assigning the field ourselves would silently skip it.
        /// </para>
        /// </summary>
        internal static TAi ReplaceAI<TAi>(BuildingInfo info) where TAi : BuildingAI
        {
            foreach (BuildingAI existing in info.gameObject.GetComponents<BuildingAI>())
            {
                UnityEngine.Object.DestroyImmediate(existing);
            }

            info.m_buildingAI = null;
            return info.gameObject.AddComponent<TAi>();
        }

        /// <inheritdoc cref="ReplaceAI{TAi}(BuildingInfo)"/>
        internal static TAi ReplaceAI<TAi>(NetInfo info) where TAi : NetAI
        {
            foreach (NetAI existing in info.gameObject.GetComponents<NetAI>())
            {
                UnityEngine.Object.DestroyImmediate(existing);
            }

            info.m_netAI = null;
            return info.gameObject.AddComponent<TAi>();
        }

        /// <summary>
        /// Registers prefabs and confirms they actually landed.
        /// <para>
        /// Registration failures are silent in this engine — every <c>PrefabException</c> is
        /// swallowed into <c>LoadingManager.m_brokenAssets</c>. So we verify explicitly; the
        /// alternative is <c>BuildingManager.UpdateData</c> quietly releasing every placed
        /// instance and the next autosave making that permanent.
        /// </para>
        /// </summary>
        /// <returns>True if every prefab is present after registration.</returns>
        internal static bool RegisterAndVerify<T>(string collectionName, T[] prefabs) where T : PrefabInfo
        {
            if (prefabs == null || prefabs.Length == 0)
            {
                return true;
            }

            try
            {
                PrefabCollection<T>.InitializePrefabs(collectionName, prefabs, null);
                PrefabCollection<T>.BindPrefabs();
            }
            catch (Exception e)
            {
                Log.Exception("InitializePrefabs threw for collection '" + collectionName + "'.", e);
                return false;
            }

            bool allPresent = true;
            foreach (T prefab in prefabs)
            {
                if (!PrefabCollection<T>.LoadedExists(prefab.name))
                {
                    Log.Error("Prefab '" + prefab.name + "' failed to register.");
                    allPresent = false;
                }
            }

            return allPresent;
        }

        /// <summary>
        /// Already-registered check. Uses the collection rather than a mod-side flag on
        /// purpose: loading two saves with the same environment leaves our prefabs in place
        /// (re-registering would throw "Duplicate prefab name"), but an environment change
        /// runs DestroyAllPrefabs and we must re-create them.
        /// </summary>
        internal static bool IsRegistered<T>(string prefabName) where T : PrefabInfo
        {
            return PrefabCollection<T>.LoadedExists(prefabName);
        }
    }
}
