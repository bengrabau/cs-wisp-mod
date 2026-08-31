using UnityEngine;
using WispMod.Prefabs;
using WispMod.Simulation;

namespace WispMod.Buildings
{
    /// <summary>
    /// A WISP data centre: the bandwidth source that towers draw from over the backhaul
    /// network.
    /// <para>
    /// Capacity is pooled per connected backhaul component and degrades proportionally when
    /// the towers on that component draw more than it supplies.
    /// </para>
    /// </summary>
    public class WispDataCentreAI : PlayerBuildingAI
    {
        /// <summary>Total bandwidth available to all connected towers.</summary>
        [CustomizableProperty("Bandwidth Capacity")]
        public int m_bandwidthCapacity = 200;

        /// <summary>
        /// Applies the upkeep multiplier.
        /// <para>
        /// This is the right seam because the game calls it both when charging upkeep in
        /// SimulationStepActive and when reporting it through GetResourceRate — so the charge,
        /// the building panel and our own ledger all move together from one setting.
        /// </para>
        /// </summary>
        protected override int AdjustMaintenanceCost(ushort buildingID, ref Building data,
            int maintenanceCost)
        {
            int adjusted = base.AdjustMaintenanceCost(buildingID, ref data, maintenanceCost);
            return Mathf.RoundToInt(adjusted * Mathf.Max(0.01f, WispSettings.UpkeepMultiplier));
        }

        /// <summary>
        /// Routes upkeep to the Electricity budget line — see
        /// <see cref="WispTowerAI.GetBudgetItemClass"/>.
        /// </summary>
        protected override ItemClass GetBudgetItemClass()
        {
            return WispItemClasses.Budget ?? base.GetBudgetItemClass();
        }

        /// <summary>
        /// Keeps the buried backhaul visible while siting the data centre — see
        /// <see cref="WispTowerAI.GetPlacementInfoMode"/>.
        /// </summary>
        public override void GetPlacementInfoMode(out InfoManager.InfoMode mode,
            out InfoManager.SubInfoMode subMode, float elevation)
        {
            mode = InfoManager.InfoMode.Water;
            subMode = InfoManager.SubInfoMode.PipeWater;
        }

        /// <summary>
        /// Raises the oversubscribed problem after the base step has finished.
        /// <para>
        /// Problems must be set from the building's own simulation step, not from outside it.
        /// <c>CommonBuildingAI</c> rebuilds <c>m_problems</c> wholesale each step — it clears
        /// the flags it owns and re-adds them — so anything written externally is silently
        /// wiped within a sweep. That is why the icon never appeared despite the flag being
        /// set correctly.
        /// </para>
        /// </summary>
        public override void SimulationStep(ushort buildingID, ref Building data, ref Building.Frame frameData)
        {
            base.SimulationStep(buildingID, ref data, ref frameData);

            if (!WispManager.exists)
            {
                return;
            }

            BandwidthPool pool = WispManager.instance.Bandwidth;
            bool oversubscribed = pool.DrawFor(buildingID) > pool.CapacityFor(buildingID);

            data.m_problems = oversubscribed
                ? Notification.AddProblems(data.m_problems, Notification.Problem1.NoResources)
                : Notification.RemoveProblems(data.m_problems, Notification.Problem1.NoResources);
        }

        /// <summary>
        /// Fills the stats block of the stock city-service panel.
        /// <para>
        /// <c>CityServiceWorldInfoPanel</c> already pipes this virtual into its info label, so
        /// overriding it puts real numbers on screen with no UI code at all — worth having long
        /// before the custom panels exist.
        /// </para>
        /// </summary>
        public override string GetLocalizedStats(ushort buildingID, ref Building data)
        {
            BandwidthPool pool = WispManager.exists ? WispManager.instance.Bandwidth : null;
            SubscriberRegistry subs = WispManager.exists ? WispManager.instance.Subscribers : null;

            if (pool == null || subs == null)
            {
                return "Bandwidth capacity: " + Units.Bandwidth(m_bandwidthCapacity);
            }

            // Reported for this data centre's own connected component, not city-wide. Two
            // separate backhaul networks are two separate businesses.
            int capacity = pool.CapacityFor(buildingID);
            int draw = pool.DrawFor(buildingID);
            float quality = pool.ServiceQualityFor(buildingID);

            WispLedger ledger = WispManager.instance.Ledger;

            return "Bandwidth: " + Units.Bandwidth(draw) + " of " + Units.Bandwidth(capacity) +
                   "\nService quality: " + Mathf.RoundToInt(quality * 100f) + "%" +
                   "\nSubscribers: " + subs.Subscribers +
                   "\nGross revenue: " + subs.GrossRevenue + " /week" +
                   "\nNet revenue: " + ledger.WeeklyIncome + " /week" +
                   "\nEarned to date: " + ledger.LifetimeIncome;
        }

        public override string GetLocalizedStatus(ushort buildingID, ref Building data)
        {
            if (WispManager.exists &&
                WispManager.instance.Bandwidth.DrawFor(buildingID) >
                WispManager.instance.Bandwidth.CapacityFor(buildingID))
            {
                return "Oversubscribed - not enough bandwidth";
            }

            return base.GetLocalizedStatus(buildingID, ref data);
        }
    }
}
