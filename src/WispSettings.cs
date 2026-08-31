namespace WispMod
{
    /// <summary>
    /// Gameplay tunables. Surfaced through <see cref="ModEntry.OnSettingsUI"/>.
    /// Values live in one place so balance passes touch a single file.
    /// </summary>
    internal static class WispSettings
    {
        /// <summary>Fraction of covered buildings that actually subscribe.</summary>
        internal static float AdoptionRate = 0.70f;

        /// <summary>Weekly revenue per subscribing building, before any multiplier.</summary>
        internal static int RevenuePerSubscriber = 5;

        /// <summary>
        /// Scales every WISP building's upkeep. Applied through AdjustMaintenanceCost, which
        /// the game itself calls when charging and when reporting, so one knob moves the
        /// charge, the building panel and our ledger together.
        /// </summary>
        internal static float UpkeepMultiplier = 1.0f;

        /// <summary>
        /// Scales every tower's antenna height. The single most powerful knob for how much
        /// terrain matters: lower masts sit under more ridges, so shadows deepen and siting
        /// for line of sight becomes the dominant decision. Raise it and terrain stops
        /// mattering, even though the occlusion model is working perfectly.
        /// </summary>
        internal static float AntennaHeightMultiplier = 1.0f;

        /// <summary>
        /// Scales every tower's range. Lowering antenna height deepens terrain shadows and so
        /// shrinks useful coverage; this is the knob to compensate with, keeping the shape of
        /// the occlusion while restoring its reach.
        /// </summary>
        internal static float CoverageRadiusMultiplier = 1.0f;

        /// <summary>Scales emitted signal strength, and so how far the usable edge sits.</summary>
        internal static float TransmitterPowerMultiplier = 1.0f;

        // Megabits per second drawn by one subscribing building, by zone type.
        internal static int DemandResidential = 10;
        internal static int DemandCommercial = 30;
        internal static int DemandOffice = 40;
        internal static int DemandIndustrial = 20;

        // IT Cluster offices (ItemClass.SubService.OfficeHightech) are the premium customer:
        // they pull far more bandwidth and pay accordingly. Multipliers apply on top of the
        // Office values above.
        internal static float ItClusterDemandMultiplier = 3.0f;
        internal static float ItClusterRevenueMultiplier = 2.5f;

        // Global scaling on tower kit, so the whole build can be tuned for playability without
        // editing per-tier constants. Deliberately separate knobs: backhaul binds first in
        // business districts where each customer is bandwidth-hungry, while radio slots bind
        // first in dense residential where customers are cheap but numerous.
        internal static float TowerBandwidthMultiplier = 1.0f;
        internal static float TowerSubscriberMultiplier = 1.0f;
        internal static float DataCentreCapacityMultiplier = 1.0f;

        /// <summary>
        /// Signal level at which a building will subscribe. Also anchors the overlay's colour
        /// ramp, so what you see when siting a tower is exactly what will sell.
        /// </summary>
        internal static int MinimumSignal = 60;

        /// <summary>Let citizens complain on Chirper when service quality drops.</summary>
        internal static bool ChirperComplaints = true;

        /// <summary>Draw rings at tower positions and the grid peak. Debugging only.</summary>
        internal static bool ShowDebugMarkers = false;

        /// <summary>Log every coverage sweep. Very noisy; debugging only.</summary>
        internal static bool VerboseLogging = false;
    }
}
