using System;
using System.Globalization;
using System.IO;
using System.Text;
using ColossalFramework;
using UnityEngine;
using WispMod.Buildings;

namespace WispMod.Simulation
{
    /// <summary>
    /// Numeric evidence about the coverage grid, independent of the overlay.
    /// <para>
    /// Deliberately not a substitute for looking at the map — but if the overlay renders
    /// wrongly, this still says whether the simulation underneath is correct, so one bad load
    /// cannot cost us both answers.
    /// </para>
    /// </summary>
    internal static class CoverageDiagnostics
    {
        private const string FileName = "WispMod_coverage.txt";

        /// <summary>Distances, in metres, sampled outward from each tower.</summary>
        private static readonly float[] ProfileDistances = { 0f, 200f, 400f, 800f, 1200f, 1800f, 2400f };

        internal static void Dump()
        {
            try
            {
                if (!WispManager.exists)
                {
                    return;
                }

                StringBuilder sb = new StringBuilder(8192);
                ushort[] cells = WispManager.instance.Coverage.FinalCells;

                WriteSummary(sb, cells);
                sb.AppendLine();
                WriteSubscribers(sb);
                sb.AppendLine();
                WriteTowerProfiles(sb);

                File.WriteAllText(InventoryPath(), sb.ToString());
            }
            catch (Exception e)
            {
                Log.Exception("Failed to write coverage diagnostics.", e);
            }
        }

        private static void WriteSummary(StringBuilder sb, ushort[] cells)
        {
            int nonZero = 0;
            int max = 0;
            long total = 0;

            for (int i = 0; i < cells.Length; i++)
            {
                int value = cells[i];
                if (value == 0)
                {
                    continue;
                }

                nonZero++;
                total += value;
                if (value > max)
                {
                    max = value;
                }
            }

            sb.AppendLine("=== clone sources ===");
            if (Prefabs.PrefabFactory.CloneSources.Count == 0)
            {
                sb.AppendLine("  none recorded (prefabs already registered from an earlier load)");
            }
            else
            {
                foreach (System.Collections.Generic.KeyValuePair<string, string> pair
                         in Prefabs.PrefabFactory.CloneSources)
                {
                    sb.AppendLine("  " + pair.Key + "  <- " + pair.Value);
                }
            }

            sb.AppendLine();
            sb.AppendLine("=== coverage grid ===");
            sb.AppendLine("  cells total     = " + cells.Length);
            sb.AppendLine("  cells non-zero  = " + nonZero);
            sb.AppendLine("  max level       = " + max + " (" + Units.Signal(max) + ")");
            sb.AppendLine("  mean (non-zero) = " +
                          (nonZero == 0 ? "0" : (total / nonZero).ToString()));
            sb.AppendLine("  covered area    = " +
                          F(nonZero * CoverageGrid.CellSize * CoverageGrid.CellSize / 1000000f) + " km2");

            WriteHotspots(sb, cells);
        }

        /// <summary>
        /// Lists the strongest well-separated cells with their world coordinates.
        /// <para>
        /// This exists so "where are the hotspots" is a number rather than a judgement about a
        /// screenshot: each hotspot here can be compared directly against the tower positions
        /// below it. If they coincide, the grid is right and only the drawing is displaced.
        /// </para>
        /// </summary>
        private static void WriteHotspots(StringBuilder sb, ushort[] cells)
        {
            const int MaxHotspots = 6;
            const float MinSeparation = 300f;

            sb.AppendLine("  hotspots (strongest cells, >=" + (int)MinSeparation + "m apart):");

            System.Collections.Generic.List<Vector3> taken =
                new System.Collections.Generic.List<Vector3>();

            for (int found = 0; found < MaxHotspots; found++)
            {
                int bestIndex = -1;
                int bestValue = 0;

                for (int i = 0; i < cells.Length; i++)
                {
                    if (cells[i] <= bestValue)
                    {
                        continue;
                    }

                    Vector3 candidate = CellCentre(i);
                    bool tooClose = false;

                    for (int t = 0; t < taken.Count; t++)
                    {
                        if (Vector3.Distance(candidate, taken[t]) < MinSeparation)
                        {
                            tooClose = true;
                            break;
                        }
                    }

                    if (!tooClose)
                    {
                        bestValue = cells[i];
                        bestIndex = i;
                    }
                }

                if (bestIndex < 0)
                {
                    break;
                }

                Vector3 centre = CellCentre(bestIndex);
                taken.Add(centre);
                sb.AppendLine("    " + F(centre.x) + ", " + F(centre.z) + "  level=" + bestValue);
            }

            if (taken.Count == 0)
            {
                sb.AppendLine("    none");
            }
        }

        /// <summary>World centre of a grid cell, matching how the emitter addresses it.</summary>
        private static Vector3 CellCentre(int index)
        {
            int z = index / CoverageGrid.Resolution;
            int x = index % CoverageGrid.Resolution;
            return new Vector3(
                (x - 127.5f) * CoverageGrid.CellSize,
                0f,
                (z - 127.5f) * CoverageGrid.CellSize);
        }

        /// <summary>
        /// Subscriber totals plus a breakdown by zone, so the per-zone bandwidth rates and the
        /// IT Cluster multiplier can be checked against the aggregate rather than taken on
        /// trust.
        /// </summary>
        private static void WriteSubscribers(StringBuilder sb)
        {
            SubscriberRegistry registry = WispManager.instance.Subscribers;

            sb.AppendLine("=== subscribers ===");
            sb.AppendLine("  threshold       = " + WispSettings.MinimumSignal +
                          " (" + Units.Signal(WispSettings.MinimumSignal) + ")" +
                          "  adoption=" + F(WispSettings.AdoptionRate * 100f) + "%");
            sb.AppendLine("  covered         = " + registry.CoveredBuildings);
            sb.AppendLine("  subscribed      = " + registry.Subscribers);
            sb.AppendLine("  unserved        = " + registry.UnservedBuildings +
                          " (covered and willing, but every tower in reach is full)");
            sb.AppendLine("  bandwidth demand= " + Units.Bandwidth(registry.BandwidthDemand));
            sb.AppendLine("  gross revenue   = " + Units.MoneyPerWeek(registry.GrossRevenue));

            BandwidthPool pool = WispManager.instance.Bandwidth;
            sb.AppendLine("  bandwidth pool  = " + Units.Bandwidth(pool.Draw) + " of " + Units.Bandwidth(pool.Capacity) +
                          "  quality=" + F(pool.ServiceQuality * 100f) + "%" +
                          (pool.Oversubscribed ? "  OVERSUBSCRIBED" : string.Empty));
            WispLedger ledger = WispManager.instance.Ledger;
            sb.AppendLine("  net revenue     = " + ledger.WeeklyIncome + " /week" +
                          "  (posted " + ledger.LastPosted + " last sweep)");
            sb.AppendLine("  weekly upkeep   = " + Units.MoneyPerWeek(ledger.WeeklyExpenses));
            sb.AppendLine("  weekly profit   = " + Units.MoneyPerWeek(ledger.WeeklyProfit));
            sb.AppendLine("  earned to date  = " + Units.Money(ledger.LifetimeIncome));
            sb.AppendLine("  orphaned towers = " + pool.OrphanedTowers +
                          " (no backhaul path to a data centre)");

            // Live recount by zone. The registry deliberately does not carry these, since they
            // are only wanted here.
            BuildingManager buildings = Singleton<BuildingManager>.instance;
            int[] counts = new int[5];
            int[] demand = new int[5];
            int itCluster = 0;

            for (int i = 1; i < BuildingManager.MAX_BUILDING_COUNT; i++)
            {
                if (registry.GetState((ushort)i) != SubscriberRegistry.State.Subscribed)
                {
                    continue;
                }

                BuildingInfo info = buildings.m_buildings.m_buffer[i].Info;
                if (info == null || info.m_class == null)
                {
                    continue;
                }

                int slot = ZoneSlot(info.m_class.m_service);
                counts[slot]++;
                demand[slot] += SubscriberModel.GetBandwidthDemand(info.m_class);

                if (info.m_class.m_subService == ItemClass.SubService.OfficeHightech)
                {
                    itCluster++;
                }
            }

            sb.AppendLine("  by zone (subscribers / bandwidth):");
            sb.AppendLine("    residential = " + counts[0] + " / " + demand[0]);
            sb.AppendLine("    commercial  = " + counts[1] + " / " + demand[1]);
            sb.AppendLine("    industrial  = " + counts[2] + " / " + demand[2]);
            sb.AppendLine("    office      = " + counts[3] + " / " + demand[3] +
                          "   (of which IT Cluster: " + itCluster + ")");
        }

        private static int ZoneSlot(ItemClass.Service service)
        {
            switch (service)
            {
                case ItemClass.Service.Residential: return 0;
                case ItemClass.Service.Commercial: return 1;
                case ItemClass.Service.Industrial: return 2;
                case ItemClass.Service.Office: return 3;
                default: return 4;
            }
        }

        /// <summary>
        /// For each tower, samples outward along the four cardinal directions. Terrain
        /// shadowing shows up here as a large spread between directions at the same distance —
        /// which is the whole point of the model and the thing a single number would hide.
        /// </summary>
        private static void WriteTowerProfiles(StringBuilder sb)
        {
            BuildingManager buildings = Singleton<BuildingManager>.instance;
            TerrainManager terrain = Singleton<TerrainManager>.instance;
            int found = 0;

            sb.AppendLine("=== tower profiles (signal by distance, per direction) ===");

            for (int i = 1; i < BuildingManager.MAX_BUILDING_COUNT && found < 12; i++)
            {
                if (buildings.m_buildings.m_buffer[i].m_flags == Building.Flags.None)
                {
                    continue;
                }

                BuildingInfo info = buildings.m_buildings.m_buffer[i].Info;
                if (info == null)
                {
                    continue;
                }

                WispTowerAI tower = info.m_buildingAI as WispTowerAI;
                if (tower == null)
                {
                    continue;
                }

                found++;
                Vector3 position = buildings.m_buildings.m_buffer[i].m_position;

                sb.AppendLine("  " + info.name + " (building " + i + ")");
                sb.AppendLine("    position   = " + F(position.x) + ", " + F(position.z) +
                              "  terrain=" + F(terrain.SampleRawHeightSmooth(position)) +
                              "  antenna=" + F(tower.EffectiveAntennaHeight) +
                              "  radius=" + F(tower.EffectiveCoverageRadius));

                // A tower emits only when finalProductionRate is non-zero, which needs the
                // building completed, active, powered and off its problem list. Capturing the
                // inputs here means a silent tower explains itself instead of looking like a
                // coverage bug.
                sb.AppendLine("    flags      = " + buildings.m_buildings.m_buffer[i].m_flags);
                sb.AppendLine("    problems   = " + buildings.m_buildings.m_buffer[i].m_problems);
                sb.AppendLine("    production = " + buildings.m_buildings.m_buffer[i].m_productionRate +
                              "  electricity=" + buildings.m_buildings.m_buffer[i].m_electricityBuffer +
                              "  needs=" + tower.m_electricityConsumption);
                // Component identity as well as the yes/no, so a disagreement between the
                // orphan tally and the per-tower state is visible rather than deduced.
                BandwidthPool bandwidth = WispManager.instance.Bandwidth;
                sb.AppendLine("    backhaul   = component " + bandwidth.Graph.ComponentOf((ushort)i) +
                              "  capacity=" + bandwidth.CapacityFor((ushort)i) +
                              "  draw=" + bandwidth.DrawFor((ushort)i) +
                              "  connected=" + bandwidth.IsConnected((ushort)i));
                sb.AppendLine("    at source  = " + WispManager.SampleCoverage(position));

                WriteDirection(sb, "north (+z)", position, new Vector3(0f, 0f, 1f));
                WriteDirection(sb, "south (-z)", position, new Vector3(0f, 0f, -1f));
                WriteDirection(sb, "east  (+x)", position, new Vector3(1f, 0f, 0f));
                WriteDirection(sb, "west  (-x)", position, new Vector3(-1f, 0f, 0f));
            }

            if (found == 0)
            {
                sb.AppendLine("  no towers placed");
            }
        }

        private static void WriteDirection(StringBuilder sb, string label, Vector3 origin, Vector3 direction)
        {
            TerrainManager terrain = Singleton<TerrainManager>.instance;
            StringBuilder line = new StringBuilder();

            line.Append("    ").Append(label).Append(" : ");

            for (int i = 0; i < ProfileDistances.Length; i++)
            {
                Vector3 point = origin + direction * ProfileDistances[i];

                line.Append((int)ProfileDistances[i]).Append("m=")
                    .Append(WispManager.SampleCoverage(point))
                    .Append('(').Append(F(terrain.SampleRawHeightSmooth(point))).Append(") ");
            }

            sb.AppendLine(line.ToString().TrimEnd());
        }

        private static string InventoryPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.Combine(Path.Combine("Colossal Order", "Cities_Skylines"), FileName));
        }

        private static string F(float value)
        {
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
