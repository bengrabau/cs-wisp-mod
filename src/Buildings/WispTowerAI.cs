using UnityEngine;
using WispMod.Prefabs;
using WispMod.Simulation;

namespace WispMod.Buildings
{
    /// <summary>
    /// A WISP transmission tower: emits terrain-occluded signal into the coverage grid.
    /// <para>
    /// Finite kit: it radiates only while backhauled to a data centre, and carries a bounded
    /// number of customers within a bounded backhaul link.
    /// </para>
    /// </summary>
    public class WispTowerAI : PlayerBuildingAI
    {
        /// <summary>
        /// Height of the emitter above ground, in metres.
        /// <para>
        /// Deliberately <b>not</b> derived from the model. Vanilla raises its emitter by
        /// <c>m_info.m_generatedInfo.m_size.y</c>, which would tie coverage to whichever mesh
        /// we managed to clone — 220 m for a Radio Mast, 27.8 m for a Water Tower. Owning this
        /// number keeps the simulation identical for every player and lets the three tiers
        /// differ without needing three meshes.
        /// </para>
        /// <para>
        /// Kept to a realistic mast scale (tens of metres, not hundreds). This is the single
        /// most important number for whether terrain matters: an emitter above the surrounding
        /// ridges sees over all of them, so tall antennas quietly delete the occlusion model
        /// even though the geometry is working perfectly.
        /// </para>
        /// </summary>
        [CustomizableProperty("Antenna Height")]
        public float m_antennaHeight = 12f;

        /// <summary>
        /// Emitted signal strength, scaled by the building's production rate before being
        /// written into the grid — the same shape as <c>RadioMastAI.m_transmitterPower</c>.
        /// </summary>
        [CustomizableProperty("Transmitter Power")]
        public int m_transmitterPower = 25;

        /// <summary>
        /// Nominal range in metres. Kept separate from <see cref="m_transmitterPower"/> so
        /// range and signal strength can be balanced independently — vanilla derives one from
        /// the other, which makes a tier impossible to adjust in one dimension alone.
        /// </summary>
        [CustomizableProperty("Coverage Radius")]
        public float m_coverageRadius = 600f;

        /// <summary>
        /// Size of this tower's backhaul link, in Mbps. A ceiling on what its customers can
        /// collectively pull, not a flat cost — a bigger mast carries more radios and more
        /// traffic.
        /// </summary>
        [CustomizableProperty("Backhaul Capacity")]
        public int m_bandwidthCapacity = 1000;

        /// <summary>
        /// How many customers this tower has radios for. Binds before backhaul in dense
        /// residential, where each subscriber is cheap in Mbps but still occupies a slot.
        /// </summary>
        [CustomizableProperty("Subscriber Capacity")]
        public int m_subscriberCapacity = 100;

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
        /// Routes upkeep to the Electricity budget line. This one override drives the budget
        /// slider multiplier, the production-rate scaling and the expense bucket — no manual
        /// debiting anywhere.
        /// </summary>
        protected override ItemClass GetBudgetItemClass()
        {
            return WispItemClasses.Budget ?? base.GetBudgetItemClass();
        }

        /// <summary>
        /// Towers are unmanned masts, so they can sit on a remote hilltop with no road —
        /// the same call <c>FirewatchTowerAI</c> makes. Siting for line of sight rather than
        /// for access is the whole point of the coverage model.
        /// </summary>
        public override bool RequireRoadAccess()
        {
            return false;
        }

        /// <summary>
        /// Keeps the water info view up while siting a tower, so the buried backhaul stays
        /// visible. Without this the view snaps back to the surface the moment you pick up the
        /// tower, and you cannot see the network you are trying to reach.
        /// </summary>
        public override void GetPlacementInfoMode(out InfoManager.InfoMode mode,
            out InfoManager.SubInfoMode subMode, float elevation)
        {
            mode = InfoManager.InfoMode.Water;
            subMode = InfoManager.SubInfoMode.PipeWater;
        }

        /// <summary>
        /// Raises the disconnected problem after the base step — see
        /// <see cref="WispDataCentreAI.SimulationStep"/> for why this cannot be done from
        /// outside the building's own step.
        /// </summary>
        public override void SimulationStep(ushort buildingID, ref Building data, ref Building.Frame frameData)
        {
            base.SimulationStep(buildingID, ref data, ref frameData);

            if (!WispManager.exists)
            {
                return;
            }

            data.m_problems = WispManager.instance.Bandwidth.IsConnected(buildingID)
                ? Notification.RemoveProblems(data.m_problems, Notification.Problem1.NoResources)
                : Notification.AddProblems(data.m_problems, Notification.Problem1.NoResources);
        }

        /// <summary>
        /// Emits signal into the coverage grid, once per 256 simulation frames along with
        /// every other building.
        /// <para>
        /// The emitter sits at <c>terrain + m_antennaHeight</c>. Vanilla instead adds the
        /// model's own height, which would tie coverage to whichever mesh we cloned — 220 m
        /// for a Radio Mast against 27.8 m for a Water Tower. Owning the number keeps the
        /// simulation identical for every player.
        /// </para>
        /// </summary>
        protected override void ProduceGoods(ushort buildingID, ref Building buildingData,
            ref Building.Frame frameData, int productionRate, int finalProductionRate,
            ref Citizen.BehaviourData behaviour, int aliveWorkerCount, int totalWorkerCount,
            int workPlaceCount, int aliveVisitorCount, int totalVisitorCount, int visitPlaceCount)
        {
            base.ProduceGoods(buildingID, ref buildingData, ref frameData, productionRate,
                finalProductionRate, ref behaviour, aliveWorkerCount, totalWorkerCount,
                workPlaceCount, aliveVisitorCount, totalVisitorCount, visitPlaceCount);

            if (finalProductionRate == 0)
            {
                return;
            }

            // No backhaul, no signal. This is what makes the network worth laying: an
            // unconnected mast is scenery, exactly as an unpowered building is inert.
            if (!WispManager.exists || !WispManager.instance.Bandwidth.IsConnected(buildingID))
            {
                return;
            }

            int rate = Mathf.RoundToInt(
                finalProductionRate * m_transmitterPower * 
                Mathf.Max(0.05f, WispSettings.TransmitterPowerMultiplier) / 10f);
            if (rate == 0)
            {
                return;
            }

            Vector3 emitter = buildingData.m_position;
            emitter.y += EffectiveAntennaHeight;

            WispManager.EmitCoverage(rate, emitter, EffectiveCoverageRadius);
        }

        /// <summary>Range after the global modifier.</summary>
        internal float EffectiveCoverageRadius
        {
            get { return m_coverageRadius * Mathf.Max(0.05f, WispSettings.CoverageRadiusMultiplier); }
        }

        /// <summary>Antenna height after the global modifier.</summary>
        internal float EffectiveAntennaHeight
        {
            get { return m_antennaHeight * Mathf.Max(0.05f, WispSettings.AntennaHeightMultiplier); }
        }

        /// <summary>
        /// Fills the stats block of the stock city-service panel — see
        /// <see cref="WispDataCentreAI.GetLocalizedStats"/> for why this is worth overriding
        /// before any custom UI exists.
        /// </summary>
        public override string GetLocalizedStats(ushort buildingID, ref Building data)
        {
            Vector3 emitter = data.m_position;
            emitter.y += m_antennaHeight;

            int signalHere = WispManager.SampleCoverage(data.m_position);

            bool connected = WispManager.exists &&
                             WispManager.instance.Bandwidth.IsConnected(buildingID);

            int served = 0;
            int carried = 0;

            if (WispManager.exists)
            {
                served = WispManager.instance.Subscribers.ServedByTower(buildingID);
                carried = WispManager.instance.Subscribers.DrawForTower(buildingID);
            }

            return "Backhaul: " + (connected ? "connected" : "NOT CONNECTED") +
                   "\nAntenna height: " + Mathf.RoundToInt(m_antennaHeight) + " m" +
                   "\nRange: " + Mathf.RoundToInt(m_coverageRadius) + " m" +
                   "\nSignal at mast: " + Units.Signal(signalHere) +
                   "\nSubscribers: " + served + " of " +
                   Mathf.RoundToInt(m_subscriberCapacity * WispSettings.TowerSubscriberMultiplier) +
                   "\nTraffic: " + Units.Bandwidth(carried) + " of " +
                   Units.Bandwidth(Mathf.RoundToInt(
                       m_bandwidthCapacity * WispSettings.TowerBandwidthMultiplier));
        }

        public override string GetLocalizedStatus(ushort buildingID, ref Building data)
        {
            if (WispManager.exists && !WispManager.instance.Bandwidth.IsConnected(buildingID))
            {
                return "No backhaul to a data centre";
            }

            return base.GetLocalizedStatus(buildingID, ref data);
        }
    }
}
