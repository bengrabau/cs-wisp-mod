using System;
using CitiesHarmony.API;
using ICities;
using WispMod.Patches;
using WispMod.UI;

namespace WispMod
{
    /// <summary>
    /// Mod entry point. Discovered by the game's PluginManager.
    /// <para>
    /// Note that <c>OnEnabled</c>, <c>OnDisabled</c> and <c>OnSettingsUI</c> are not on
    /// <see cref="IUserMod"/> (which declares only Name and Description) — the game finds
    /// them reflectively.
    /// </para>
    /// </summary>
    public sealed class ModEntry : IUserMod
    {
        internal const string ModName = "WISP";
        internal const string ModVersion = "0.1.0";

        public string Name
        {
            get { return ModName + " " + ModVersion; }
        }

        public string Description
        {
            get { return "Run a Wireless Internet Service Provider as a city business."; }
        }

        public void OnEnabled()
        {
            Log.Info("Enabled (" + ModVersion + ").");
            HarmonyHelper.DoOnHarmonyReady(Patcher.PatchAll);
        }

        public void OnDisabled()
        {
            if (HarmonyHelper.IsHarmonyInstalled)
            {
                Patcher.UnpatchAll();
            }

            Log.Info("Disabled.");
        }

        public void OnSettingsUI(UIHelperBase helper)
        {
            try
            {
                BuildSettingsUI(helper);
            }
            catch (Exception e)
            {
                Log.Exception("Failed to build the settings page.", e);
            }
        }

        private static void BuildSettingsUI(UIHelperBase helper)
        {
            UIHelperBase subscribers = helper.AddGroup("Subscribers");
            SettingsUI.AddSlider(subscribers, "Adoption rate", 0f, 100f, 5f,
                WispSettings.AdoptionRate * 100f, SettingsUI.Percent,
                value => WispSettings.AdoptionRate = value / 100f);
            SettingsUI.AddSlider(subscribers, "Weekly revenue each", 1f, 30f, 1f,
                WispSettings.RevenuePerSubscriber, SettingsUI.Whole,
                value => WispSettings.RevenuePerSubscriber = (int)value);

            UIHelperBase bandwidth = helper.AddGroup("Bandwidth per subscriber");
            SettingsUI.AddSlider(bandwidth, "Residential", 5f, 200f, 5f,
                WispSettings.DemandResidential, SettingsUI.Megabits,
                value => WispSettings.DemandResidential = (int)value);
            SettingsUI.AddSlider(bandwidth, "Commercial", 5f, 200f, 5f,
                WispSettings.DemandCommercial, SettingsUI.Megabits,
                value => WispSettings.DemandCommercial = (int)value);
            SettingsUI.AddSlider(bandwidth, "Office", 5f, 200f, 5f,
                WispSettings.DemandOffice, SettingsUI.Megabits,
                value => WispSettings.DemandOffice = (int)value);
            SettingsUI.AddSlider(bandwidth, "Industrial", 5f, 200f, 5f,
                WispSettings.DemandIndustrial, SettingsUI.Megabits,
                value => WispSettings.DemandIndustrial = (int)value);

            UIHelperBase economy = helper.AddGroup("Running costs");
            SettingsUI.AddSlider(economy, "Upkeep", 0.25f, 4f, 0.25f,
                WispSettings.UpkeepMultiplier, SettingsUI.Multiplier,
                value => WispSettings.UpkeepMultiplier = value);

            UIHelperBase kit = helper.AddGroup("Tower and data centre capacity");
            SettingsUI.AddSlider(kit, "Tower backhaul", 0.25f, 4f, 0.25f,
                WispSettings.TowerBandwidthMultiplier, SettingsUI.Multiplier,
                value => WispSettings.TowerBandwidthMultiplier = value);
            SettingsUI.AddSlider(kit, "Tower subscriber slots", 0.25f, 4f, 0.25f,
                WispSettings.TowerSubscriberMultiplier, SettingsUI.Multiplier,
                value => WispSettings.TowerSubscriberMultiplier = value);
            SettingsUI.AddSlider(kit, "Data centre capacity", 0.25f, 4f, 0.25f,
                WispSettings.DataCentreCapacityMultiplier, SettingsUI.Multiplier,
                value => WispSettings.DataCentreCapacityMultiplier = value);

            UIHelperBase itCluster = helper.AddGroup("IT Cluster offices");
            SettingsUI.AddSlider(itCluster, "Bandwidth multiplier", 1f, 10f, 0.5f,
                WispSettings.ItClusterDemandMultiplier, SettingsUI.Multiplier,
                value => WispSettings.ItClusterDemandMultiplier = value);
            SettingsUI.AddSlider(itCluster, "Revenue multiplier", 1f, 10f, 0.5f,
                WispSettings.ItClusterRevenueMultiplier, SettingsUI.Multiplier,
                value => WispSettings.ItClusterRevenueMultiplier = value);

            // Expressed in dBm because that is how signal strength is actually quoted, even
            // though the simulation works in linear levels underneath.
            UIHelperBase coverage = helper.AddGroup("Coverage");
            SettingsUI.AddSlider(coverage, "Antenna height", 0.1f, 2f, 0.05f,
                WispSettings.AntennaHeightMultiplier, SettingsUI.Multiplier,
                value => WispSettings.AntennaHeightMultiplier = value);
            SettingsUI.AddSlider(coverage, "Range", 0.25f, 3f, 0.05f,
                WispSettings.CoverageRadiusMultiplier, SettingsUI.Multiplier,
                value => WispSettings.CoverageRadiusMultiplier = value);
            SettingsUI.AddSlider(coverage, "Transmitter power", 0.25f, 3f, 0.05f,
                WispSettings.TransmitterPowerMultiplier, SettingsUI.Multiplier,
                value => WispSettings.TransmitterPowerMultiplier = value);
            SettingsUI.AddSlider(coverage, "Minimum signal to subscribe", -95f, -50f, 1f,
                Units.ToDbm(WispSettings.MinimumSignal), SettingsUI.Dbm,
                value => WispSettings.MinimumSignal = Units.LevelFromDbm(value));

            UIHelperBase diagnostics = helper.AddGroup("Feedback and diagnostics");
            diagnostics.AddCheckbox("Citizens complain about outages on Chirper",
                WispSettings.ChirperComplaints,
                value => WispSettings.ChirperComplaints = value);
            diagnostics.AddCheckbox("Show coverage debug markers", WispSettings.ShowDebugMarkers,
                value => WispSettings.ShowDebugMarkers = value);
            diagnostics.AddCheckbox("Verbose logging", WispSettings.VerboseLogging,
                value => WispSettings.VerboseLogging = value);
        }
    }
}
