using ColossalFramework;
using UnityEngine;
using WispMod.Buildings;
using WispMod.Network;

namespace WispMod.Simulation
{
    /// <summary>
    /// Bandwidth supply and demand, pooled per connected backhaul component.
    /// <para>
    /// A thin layer over <see cref="BackhaulGraph"/>: the graph decides who can reach whom,
    /// this turns that into service quality and problem flags. City-wide totals are kept for
    /// the overview and diagnostics, but nothing in the simulation uses them — every decision
    /// is made against the asking building's own component, so two unconnected halves of a
    /// network cannot prop each other up.
    /// </para>
    /// </summary>
    internal sealed class BandwidthPool
    {
        private readonly BackhaulGraph _graph = new BackhaulGraph();

        internal BackhaulGraph Graph
        {
            get { return _graph; }
        }

        /// <summary>Total capacity across every data centre, connected or not.</summary>
        internal int Capacity
        {
            get { return _graph.TotalCapacity; }
        }

        /// <summary>Total draw across every tower, connected or not.</summary>
        internal int Draw
        {
            get { return _graph.TotalDraw; }
        }

        /// <summary>Towers that cannot reach a data centre, and so emit nothing.</summary>
        internal int OrphanedTowers
        {
            get { return _graph.OrphanedTowers; }
        }

        /// <summary>
        /// City-wide service quality. Presentation only — the simulation always asks
        /// <see cref="ServiceQualityFor"/> for the specific building.
        /// </summary>
        internal float ServiceQuality
        {
            get { return Draw <= 0 ? 1f : Mathf.Clamp01((float)Capacity / Draw); }
        }

        internal bool Oversubscribed
        {
            get { return Draw > Capacity && Draw > 0; }
        }

        internal float ServiceQualityFor(ushort buildingId)
        {
            return _graph.ServiceQualityFor(buildingId);
        }

        internal bool IsConnected(ushort buildingId)
        {
            return _graph.IsConnected(buildingId);
        }

        internal int CapacityFor(ushort buildingId)
        {
            return _graph.CapacityOf(buildingId);
        }

        internal int DrawFor(ushort buildingId)
        {
            return _graph.DrawOf(buildingId);
        }

        internal void Clear()
        {
            _graph.Clear();
        }

        internal void Recalculate()
        {
            _graph.Recalculate();
            FlagProblems();
        }

        /// <summary>
        /// Raises or clears problems on our buildings: oversubscribed data centres, and towers
        /// with no data centre in reach.
        /// <para>
        /// <c>Notification.Problem1.NoResources</c> is borrowed for both rather than a custom
        /// flag, because problem icons and tooltips are resolved reflectively from attributes
        /// on the enum members — a custom bit would render no icon at all. The wording players
        /// see comes from each AI's own <c>GetLocalizedStatus</c>.
        /// </para>
        /// </summary>
        private void FlagProblems()
        {
            BuildingManager buildings = Singleton<BuildingManager>.instance;
            FastList<ushort> serviceBuildings =
                buildings.GetServiceBuildings(ItemClass.Service.Water);

            if (serviceBuildings == null)
            {
                return;
            }

            for (int i = 0; i < serviceBuildings.m_size; i++)
            {
                ushort id = serviceBuildings.m_buffer[i];
                BuildingInfo info = buildings.m_buildings.m_buffer[id].Info;

                if (info == null)
                {
                    continue;
                }

                bool raise;

                if (info.m_buildingAI is WispDataCentreAI)
                {
                    raise = DrawFor(id) > CapacityFor(id);
                }
                else if (info.m_buildingAI is WispTowerAI)
                {
                    raise = !IsConnected(id);
                }
                else
                {
                    continue;
                }

                Notification.ProblemStruct problems = buildings.m_buildings.m_buffer[id].m_problems;

                problems = raise
                    ? Notification.AddProblems(problems, Notification.Problem1.NoResources)
                    : Notification.RemoveProblems(problems, Notification.Problem1.NoResources);

                buildings.m_buildings.m_buffer[id].m_problems = problems;
            }
        }
    }
}
