using ColossalFramework;
using UnityEngine;
using WispMod.Buildings;
using WispMod.Simulation;

namespace WispMod.Network
{
    /// <summary>
    /// Works out which towers can actually reach a data centre over the backhaul network, and
    /// pools bandwidth per connected component.
    /// <para>
    /// Modelled on <c>WaterManager</c>'s pulse-group flood fill, but deliberately much
    /// smaller. Water needs pressure allocation and conduction into a cell grid because
    /// consumers query by position; our towers attach at their own node, so all we need is
    /// connected-component labelling over the segment graph. Porting the ring buffer, the
    /// union-find merges and the 128-frame amortisation would be copying machinery we have no
    /// use for.
    /// </para>
    /// <para>
    /// The whole flood therefore runs in a single pass once per 256-frame sweep. A backhaul
    /// network is a few hundred nodes in practice and the hard ceiling is 32768, which is
    /// cheap enough to do at once — see <see cref="MaxVisitsPerPass"/> for the guard if that
    /// ever stops being true.
    /// </para>
    /// </summary>
    internal sealed class BackhaulGraph
    {
        private const ushort Unassigned = ushort.MaxValue;
        private const int MaxComponents = 512;

        /// <summary>
        /// Safety valve. Far above any realistic network; if it ever trips we have a cycle bug
        /// rather than a big city, so it logs instead of silently truncating.
        /// </summary>
        private const int MaxVisitsPerPass = NetManager.MAX_NODE_COUNT * 2;

        private readonly ushort[] _nodeComponent = new ushort[NetManager.MAX_NODE_COUNT];
        private readonly ushort[] _queue = new ushort[NetManager.MAX_NODE_COUNT];

        private readonly int[] _capacity = new int[MaxComponents];
        private readonly int[] _draw = new int[MaxComponents];

        private int _componentCount;

        internal int TotalCapacity { get; private set; }
        internal int TotalDraw { get; private set; }

        /// <summary>Towers with no path to any data centre.</summary>
        internal int OrphanedTowers { get; private set; }

        internal void Clear()
        {
            for (int i = 0; i < _nodeComponent.Length; i++)
            {
                _nodeComponent[i] = Unassigned;
            }

            _componentCount = 0;
            TotalCapacity = 0;
            TotalDraw = 0;
            OrphanedTowers = 0;
        }

        /// <summary>
        /// Component a building's backhaul stub belongs to, or -1 when it has no stub or the
        /// stub is not part of any labelled component.
        /// </summary>
        internal int ComponentOf(ushort buildingId)
        {
            ushort node = FindBackhaulNode(buildingId);
            if (node == 0)
            {
                return -1;
            }

            ushort component = _nodeComponent[node];
            return component == Unassigned ? -1 : component;
        }

        /// <summary>
        /// Fraction of demand served in this building's component: 1 when there is spare
        /// capacity, proportional when oversubscribed, and 0 when there is no data centre in
        /// reach at all.
        /// </summary>
        internal float ServiceQualityFor(ushort buildingId)
        {
            int component = ComponentOf(buildingId);
            if (component < 0)
            {
                return 0f;
            }

            int capacity = _capacity[component];
            int draw = _draw[component];

            if (capacity <= 0)
            {
                return 0f;
            }

            return draw <= 0 ? 1f : Mathf.Clamp01((float)capacity / draw);
        }

        internal int CapacityOf(ushort buildingId)
        {
            int component = ComponentOf(buildingId);
            return component < 0 ? 0 : _capacity[component];
        }

        internal int DrawOf(ushort buildingId)
        {
            int component = ComponentOf(buildingId);
            return component < 0 ? 0 : _draw[component];
        }

        /// <summary>Whether this building can reach a data centre with capacity.</summary>
        internal bool IsConnected(ushort buildingId)
        {
            return CapacityOf(buildingId) > 0;
        }

        /// <summary>
        /// Relabels every backhaul node and re-pools capacity. Runs on the simulation thread.
        /// </summary>
        internal void Recalculate()
        {
            NetManager net = Singleton<NetManager>.instance;
            uint frame = Singleton<SimulationManager>.instance.m_currentFrameIndex;

            for (int i = 0; i < _nodeComponent.Length; i++)
            {
                _nodeComponent[i] = Unassigned;
            }

            for (int i = 0; i < MaxComponents; i++)
            {
                _capacity[i] = 0;
                _draw[i] = 0;
            }

            _componentCount = 0;
            int visits = 0;

            for (int i = 1; i < NetManager.MAX_NODE_COUNT; i++)
            {
                if (_nodeComponent[i] != Unassigned || !IsBackhaulNode(net, (ushort)i, frame))
                {
                    continue;
                }

                if (_componentCount >= MaxComponents)
                {
                    Log.Warn("Backhaul component limit reached; remaining nodes unlabelled.");
                    break;
                }

                Flood(net, (ushort)i, (ushort)_componentCount, frame, ref visits);
                _componentCount++;

                if (visits > MaxVisitsPerPass)
                {
                    Log.Error("Backhaul flood exceeded its visit budget; aborting this pass.");
                    break;
                }
            }

            PoolBandwidth();
        }

        /// <summary>Breadth-first walk over connected backhaul segments.</summary>
        private void Flood(NetManager net, ushort start, ushort component, uint frame, ref int visits)
        {
            int head = 0;
            int tail = 0;

            _queue[tail++] = start;
            _nodeComponent[start] = component;

            while (head < tail)
            {
                ushort node = _queue[head++];
                visits++;

                for (int i = 0; i < 8; i++)
                {
                    ushort segment = net.m_nodes.m_buffer[node].GetSegment(i);
                    if (segment == 0)
                    {
                        continue;
                    }

                    ushort startNode = net.m_segments.m_buffer[segment].m_startNode;
                    ushort endNode = net.m_segments.m_buffer[segment].m_endNode;
                    ushort next = (startNode != node) ? startNode : endNode;

                    if (next == 0 || _nodeComponent[next] != Unassigned ||
                        !IsBackhaulNode(net, next, frame))
                    {
                        continue;
                    }

                    _nodeComponent[next] = component;

                    if (tail < _queue.Length)
                    {
                        _queue[tail++] = next;
                    }
                }
            }
        }

        private static bool IsBackhaulNode(NetManager net, ushort node, uint frame)
        {
            if (net.m_nodes.m_buffer[node].m_flags == NetNode.Flags.None)
            {
                return false;
            }

            // Skip anything built in the current 128-frame window. Copied from WaterManager:
            // a half-created network would otherwise be walked mid-construction.
            if (net.m_nodes.m_buffer[node].m_buildIndex >= (frame & 0xFFFFFF80u))
            {
                return false;
            }

            NetInfo info = net.m_nodes.m_buffer[node].Info;
            return info != null && info.m_netAI is BackhaulNetAI;
        }

        /// <summary>
        /// Adds each data centre's capacity and each tower's draw to whichever component its
        /// stub node landed in.
        /// </summary>
        private void PoolBandwidth()
        {
            BuildingManager buildings = Singleton<BuildingManager>.instance;
            FastList<ushort> serviceBuildings =
                buildings.GetServiceBuildings(ItemClass.Service.Water);

            int totalCapacity = 0;
            int totalDraw = 0;
            int orphans = 0;

            if (serviceBuildings == null)
            {
                TotalCapacity = TotalDraw = OrphanedTowers = 0;
                return;
            }

            for (int i = 0; i < serviceBuildings.m_size; i++)
            {
                ushort id = serviceBuildings.m_buffer[i];
                Building.Flags flags = buildings.m_buildings.m_buffer[id].m_flags;

                if ((flags & Building.Flags.Active) == Building.Flags.None ||
                    (flags & Building.Flags.Completed) == Building.Flags.None)
                {
                    continue;
                }

                BuildingInfo info = buildings.m_buildings.m_buffer[id].Info;
                if (info == null)
                {
                    continue;
                }

                // The Water service list also holds real pumps and plants, so identify ours by
                // AI rather than by class.
                int component = ComponentOf(id);

                WispDataCentreAI dataCentre = info.m_buildingAI as WispDataCentreAI;
                if (dataCentre != null)
                {
                    int capacity = Mathf.RoundToInt(
                        dataCentre.m_bandwidthCapacity * WispSettings.DataCentreCapacityMultiplier);

                    totalCapacity += capacity;
                    if (component >= 0)
                    {
                        _capacity[component] += capacity;
                    }

                    continue;
                }

                WispTowerAI tower = info.m_buildingAI as WispTowerAI;
                if (tower != null)
                {
                    // Actual traffic from the customers this tower carries, not a flat per-mast
                    // constant. Charging per mast would make subscriber growth free.
                    int draw = WispManager.exists
                        ? WispManager.instance.Subscribers.DrawForTower(id)
                        : 0;

                    totalDraw += draw;
                    if (component >= 0)
                    {
                        _draw[component] += draw;
                    }
                    else
                    {
                        orphans++;
                    }
                }
            }

            // A tower in a component with no data centre is just as dark as one with no cable.
            for (int i = 0; i < serviceBuildings.m_size; i++)
            {
                ushort id = serviceBuildings.m_buffer[i];
                BuildingInfo info = buildings.m_buildings.m_buffer[id].Info;

                if (info == null || !(info.m_buildingAI is WispTowerAI))
                {
                    continue;
                }

                int component = ComponentOf(id);
                if (component >= 0 && _capacity[component] <= 0)
                {
                    orphans++;
                }
            }

            TotalCapacity = totalCapacity;
            TotalDraw = totalDraw;
            OrphanedTowers = orphans;
        }

        /// <summary>
        /// Finds a building's backhaul stub. A building's nodes are chained through
        /// <c>m_nextBuildingNode</c>, and ours may sit alongside others, so the chain is walked
        /// rather than assuming <c>m_netNode</c> is the one we want.
        /// </summary>
        private static ushort FindBackhaulNode(ushort buildingId)
        {
            BuildingManager buildings = Singleton<BuildingManager>.instance;
            NetManager net = Singleton<NetManager>.instance;

            ushort node = buildings.m_buildings.m_buffer[buildingId].m_netNode;
            int guard = 0;

            while (node != 0 && guard++ < 16)
            {
                NetInfo info = net.m_nodes.m_buffer[node].Info;
                if (info != null && info.m_netAI is BackhaulNetAI)
                {
                    return node;
                }

                node = net.m_nodes.m_buffer[node].m_nextBuildingNode;
            }

            return 0;
        }
    }
}
