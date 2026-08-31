using UnityEngine;

namespace WispMod.Prefabs
{
    /// <summary>
    /// The <see cref="ItemClass"/> instances our prefabs use.
    /// <para>
    /// Class choice is load-bearing in two independent ways: it decides which toolbar tab a
    /// prefab appears in, and — for networks — which simulation manager claims it.
    /// </para>
    /// </summary>
    internal static class WispItemClasses
    {
        /// <summary>
        /// Towers and the data centre. <c>Service.Water</c> puts them in the Water &amp; Sewage
        /// tab alongside the backhaul network, so the whole WISP kit lives in one place.
        /// Buildings are never claimed by <c>WaterManager</c> on class alone — water behaviour
        /// comes from the AI — so this is inert.
        /// </summary>
        internal static ItemClass Buildings { get; private set; }

        /// <summary>
        /// The backhaul network. <c>Level3</c> is what keeps it out of the water simulation:
        /// <c>WaterManager</c> only conducts through nets matching
        /// <c>m_service == Service.Water &amp;&amp; m_level &lt;= Level2</c>.
        /// <para>
        /// Note this trick does <b>not</b> transfer to Electricity —
        /// <c>ElectricityManager</c> tests the service with no level check at all, so an
        /// Electricity-classed net would conduct power whatever level we gave it.
        /// </para>
        /// </summary>
        internal static ItemClass Backhaul { get; private set; }

        /// <summary>
        /// Where upkeep is charged. Returned from <c>GetBudgetItemClass()</c>, which is
        /// independent of <c>m_info.m_class</c> — so our buildings can sit in the Water tab
        /// while their running costs land on the existing Electricity budget line (the one
        /// carrying <c>[EnumPosition("Budget", "Electricity", 1)]</c>, hence a working slider).
        /// </summary>
        internal static ItemClass Budget { get; private set; }

        internal static void EnsureCreated()
        {
            if (Buildings != null)
            {
                return;
            }

            Buildings = Create("WISP_Buildings", ItemClass.Service.Water,
                ItemClass.Level.Level1, ItemClass.Layer.Default);

            // WaterPipes layer is what puts a network in the underground view. Leaving
            // m_layer at its default draws the backhaul as a surface road instead.
            Backhaul = Create("WISP_Backhaul", ItemClass.Service.Water,
                ItemClass.Level.Level3, ItemClass.Layer.WaterPipes);

            Budget = Create("WISP_Budget", ItemClass.Service.Electricity,
                ItemClass.Level.Level1, ItemClass.Layer.Default);
        }

        private static ItemClass Create(string name, ItemClass.Service service,
            ItemClass.Level level, ItemClass.Layer layer)
        {
            ItemClass itemClass = ScriptableObject.CreateInstance<ItemClass>();
            itemClass.name = name;
            itemClass.m_service = service;
            itemClass.m_subService = ItemClass.SubService.None;
            itemClass.m_level = level;
            itemClass.m_layer = layer;

            // Runtime-created ScriptableObjects are otherwise destroyed on scene changes.
            itemClass.hideFlags = HideFlags.HideAndDontSave;

            return itemClass;
        }
    }
}
