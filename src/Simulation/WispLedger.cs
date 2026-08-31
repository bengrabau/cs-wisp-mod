using ColossalFramework;
using UnityEngine;
using WispMod.Prefabs;

namespace WispMod.Simulation
{
    /// <summary>
    /// Posts subscription income into the city's economy and keeps the books.
    /// <para>
    /// Income goes in through <c>EconomyManager.AddResource</c> with
    /// <see cref="EconomyManager.Resource.PublicIncome"/> — deliberately not
    /// <c>PrivateIncome</c>, which routes through <c>AddPrivateIncome</c>, applies a zoned tax
    /// rate, and whose <c>PrivateClassIndex</c> returns -1 for public services, so the money
    /// would vanish from the ledger entirely.
    /// </para>
    /// <para>
    /// It is posted against the same <c>ItemClass</c> that <c>GetBudgetItemClass</c> charges
    /// upkeep to, so income and expenses land on one budget line rather than being split
    /// across two.
    /// </para>
    /// </summary>
    internal sealed class WispLedger
    {
        /// <summary>
        /// Sweeps per in-game week. A sweep is 256 frames and
        /// <c>SIMULATION_WEEK_FRAMES</c> is 4096, so weekly figures are divided by this before
        /// being posted.
        /// </summary>
        private const float SweepsPerWeek = 4096f / 256f;

        /// <summary>
        /// Converts a maintenance resource rate into weekly currency. Taken from
        /// <c>LocaleFormatter.FormatUpkeep</c>, which is what every vanilla panel uses to turn
        /// the same rate into the number players see.
        /// </summary>
        private const float UpkeepToWeekly = 0.0016f;

        /// <summary>
        /// Sub-unit remainder carried between sweeps. Without it, truncating every posting to
        /// an integer would quietly lose most of a small operator's income — at 16 postings a
        /// week the rounding loss is larger than the revenue.
        /// </summary>
        private float _carry;

        /// <summary>Weekly income at the current subscriber base and service quality.</summary>
        internal int WeeklyIncome { get; private set; }

        /// <summary>Everything earned since the city was started.</summary>
        internal long LifetimeIncome { get; private set; }

        /// <summary>Income actually posted on the last sweep.</summary>
        internal int LastPosted { get; private set; }

        /// <summary>Weekly upkeep across every WISP building.</summary>
        internal int WeeklyExpenses { get; private set; }

        internal int WeeklyProfit
        {
            get { return WeeklyIncome - WeeklyExpenses; }
        }

        internal void Clear()
        {
            _carry = 0f;
            WeeklyIncome = 0;
            WeeklyExpenses = 0;
            LifetimeIncome = 0;
            LastPosted = 0;
        }

        /// <summary>
        /// Totals what our buildings are actually being charged in upkeep.
        /// <para>
        /// We recompute rather than read it back, because <c>EconomyManager</c> only keeps
        /// 182-class aggregates and our upkeep is charged to the shared Electricity line —
        /// once it lands there it is indistinguishable from power stations. Mirroring
        /// <c>PlayerBuildingAI.SimulationStepActive</c>'s arithmetic
        /// (<c>productionRate * budget / 100 * maintenanceCost / 100</c>, charged once per
        /// 256-frame sweep) gives the same figure the game is really taking.
        /// </para>
        /// </summary>
        internal void TrackExpenses()
        {
            BuildingManager buildings = Singleton<BuildingManager>.instance;
            FastList<ushort> serviceBuildings =
                buildings.GetServiceBuildings(ItemClass.Service.Water);

            if (serviceBuildings == null)
            {
                WeeklyExpenses = 0;
                return;
            }

            float weekly = 0f;

            for (int i = 0; i < serviceBuildings.m_size; i++)
            {
                ushort id = serviceBuildings.m_buffer[i];
                Building.Flags flags = buildings.m_buildings.m_buffer[id].m_flags;

                if ((flags & Building.Flags.Created) == Building.Flags.None ||
                    (flags & Building.Flags.Original) != Building.Flags.None)
                {
                    continue;
                }

                BuildingInfo info = buildings.m_buildings.m_buffer[id].Info;
                if (info == null)
                {
                    continue;
                }

                PlayerBuildingAI ai = info.m_buildingAI as PlayerBuildingAI;
                if (ai == null || !IsOurs(info))
                {
                    continue;
                }

                // The building's own rate, exactly as CityServiceWorldInfoPanel reads it, so
                // our total always agrees with the per-building panel. It already accounts for
                // production rate, the budget slider and any AdjustMaintenanceCost override.
                int rate = ai.GetResourceRate(id, ref buildings.m_buildings.m_buffer[id],
                    EconomyManager.Resource.Maintenance);

                weekly += Mathf.Abs(rate) * UpkeepToWeekly;
            }

            WeeklyExpenses = Mathf.RoundToInt(weekly);
        }

        private static bool IsOurs(BuildingInfo info)
        {
            return info.m_buildingAI is Buildings.WispTowerAI ||
                   info.m_buildingAI is Buildings.WispDataCentreAI;
        }

        /// <summary>
        /// Posts one sweep's worth of income. Called on the simulation thread once per
        /// completed sweep.
        /// </summary>
        /// <param name="grossWeekly">Weekly revenue before degradation.</param>
        /// <param name="serviceQuality">Fraction of demand actually served, 0..1.</param>
        internal void PostIncome(int grossWeekly, float serviceQuality)
        {
            WeeklyIncome = Mathf.RoundToInt(grossWeekly * Mathf.Clamp01(serviceQuality));
            LastPosted = 0;

            if (WeeklyIncome <= 0)
            {
                return;
            }

            float due = WeeklyIncome / SweepsPerWeek + _carry;
            int amount = (int)due;
            _carry = due - amount;

            if (amount <= 0)
            {
                return;
            }

            try
            {
                ItemClass itemClass = WispItemClasses.Budget;
                if (itemClass == null)
                {
                    return;
                }

                Singleton<EconomyManager>.instance.AddResource(
                    EconomyManager.Resource.PublicIncome, amount, itemClass);

                LastPosted = amount;
                LifetimeIncome += amount;
            }
            catch (System.Exception e)
            {
                Log.Exception("Failed to post WISP income.", e);
            }
        }
    }
}
