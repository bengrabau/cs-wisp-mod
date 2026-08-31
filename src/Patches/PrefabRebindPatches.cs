using HarmonyLib;

namespace WispMod.Patches
{
    /// <summary>
    /// Last line of defence against losing placed buildings.
    /// <para>
    /// <c>BuildingManager.UpdateData</c> releases any building whose prefab resolved to null:
    /// </para>
    /// <code>
    /// BuildingInfo info = m_buildings.m_buffer[i].Info;
    /// if ((object)info == null) ReleaseBuilding((ushort)i);
    /// </code>
    /// <para>
    /// <c>BindPrefabs</c> preserves <c>m_name</c> on slots it could not resolve, so re-binding
    /// immediately beforehand lets a late registration still reconnect and spares the
    /// buildings.
    /// </para>
    /// <para>
    /// These run on the simulation thread: re-bind only, never create prefabs here.
    /// </para>
    /// </summary>
    [HarmonyPatch(typeof(BuildingManager), "UpdateData", new[] { typeof(SimulationManager.UpdateMode) })]
    internal static class BuildingManagerUpdateDataPatch
    {
        internal static void Prefix()
        {
            PrefabCollection<BuildingInfo>.BindPrefabs();
        }
    }

    /// <summary>
    /// Same protection for the backhaul network. <c>NetManager.UpdateData</c> calls
    /// <c>ReleaseNode</c> / <c>ReleaseSegment</c> for unresolved prefabs.
    /// </summary>
    [HarmonyPatch(typeof(NetManager), "UpdateData", new[] { typeof(SimulationManager.UpdateMode) })]
    internal static class NetManagerUpdateDataPatch
    {
        internal static void Prefix()
        {
            PrefabCollection<NetInfo>.BindPrefabs();
        }
    }
}
