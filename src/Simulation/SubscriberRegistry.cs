using ColossalFramework;
using UnityEngine;
using WispMod.Buildings;

namespace WispMod.Simulation
{
    /// <summary>
    /// Decides which buildings are WISP customers, attributes each to a serving tower, and
    /// totals what they demand and pay.
    /// <para>
    /// Swept in slices on the simulation thread, 192 buildings per frame — the same cadence
    /// <c>BuildingManager</c> itself uses, so a full pass takes 256 frames and lines up with
    /// the coverage grid's own sweep.
    /// </para>
    /// <para>
    /// Attribution matters because a tower is finite kit. Without it, subscriber growth is
    /// free: bandwidth would be charged per mast rather than per customer, so covering a dense
    /// district would cost exactly the same as covering an empty field. Each subscriber is
    /// therefore assigned to the nearest connected tower that both reaches it and still has
    /// room, and a tower that runs out of radios or backhaul simply stops taking customers.
    /// </para>
    /// </summary>
    internal sealed class SubscriberRegistry
    {
        /// <summary>Buildings visited per simulation frame; 49152 / 256.</summary>
        private const int BuildingsPerFrame = 192;

        private const int MaxTowers = 128;

        internal enum State : byte
        {
            None = 0,
            NotCovered = 1,
            Declined = 2,
            Subscribed = 3,

            /// <summary>Covered and willing, but every tower in reach is full.</summary>
            Unserved = 4
        }

        /// <summary>A tower's live load during the sweep in progress.</summary>
        private struct TowerLoad
        {
            public ushort BuildingId;
            public Vector3 Position;
            public float RadiusSq;
            public int SubscriberCapacity;
            public int BandwidthCapacity;
            public int Served;
            public int Demand;
        }

        private readonly byte[] _state = new byte[BuildingManager.MAX_BUILDING_COUNT];

        private TowerLoad[] _towers = new TowerLoad[MaxTowers];
        private int _towerCount;

        // Published per-tower results, held stable while the next sweep runs.
        private TowerLoad[] _publishedTowers = new TowerLoad[MaxTowers];
        private int _publishedTowerCount;

        // Zone slots: 0 residential, 1 commercial, 2 industrial, 3 office, 4 IT cluster.
        internal const int ZoneCount = 5;

        private readonly int[] _tempZoneSubscribers = new int[ZoneCount];
        private readonly int[] _tempZoneDemand = new int[ZoneCount];
        private readonly int[] _zoneSubscribers = new int[ZoneCount];
        private readonly int[] _zoneDemand = new int[ZoneCount];

        private int _tempSubscribers;
        private int _tempCovered;
        private int _tempUnserved;
        private int _tempDemand;
        private int _tempRevenue;

        internal int Subscribers { get; private set; }
        internal int CoveredBuildings { get; private set; }

        /// <summary>Covered and willing, but turned away because every tower in reach is full.</summary>
        internal int UnservedBuildings { get; private set; }

        internal int BandwidthDemand { get; private set; }
        internal int GrossRevenue { get; private set; }

        internal int ZoneSubscribers(int slot)
        {
            return (slot >= 0 && slot < ZoneCount) ? _zoneSubscribers[slot] : 0;
        }

        internal int ZoneDemand(int slot)
        {
            return (slot >= 0 && slot < ZoneCount) ? _zoneDemand[slot] : 0;
        }

        /// <summary>Zone slot for a building class; IT Cluster is split out from office.</summary>
        internal static int ZoneSlot(ItemClass itemClass)
        {
            if (itemClass == null)
            {
                return -1;
            }

            if (itemClass.m_subService == ItemClass.SubService.OfficeHightech)
            {
                return 4;
            }

            switch (itemClass.m_service)
            {
                case ItemClass.Service.Residential: return 0;
                case ItemClass.Service.Commercial: return 1;
                case ItemClass.Service.Industrial: return 2;
                case ItemClass.Service.Office: return 3;
                default: return -1;
            }
        }

        internal State GetState(ushort buildingId)
        {
            return (State)_state[buildingId];
        }

        /// <summary>Bandwidth a tower is actually carrying, from the last completed sweep.</summary>
        internal int DrawForTower(ushort buildingId)
        {
            for (int i = 0; i < _publishedTowerCount; i++)
            {
                if (_publishedTowers[i].BuildingId == buildingId)
                {
                    return _publishedTowers[i].Demand;
                }
            }

            return 0;
        }

        /// <summary>Customers a tower is actually serving, from the last completed sweep.</summary>
        internal int ServedByTower(ushort buildingId)
        {
            for (int i = 0; i < _publishedTowerCount; i++)
            {
                if (_publishedTowers[i].BuildingId == buildingId)
                {
                    return _publishedTowers[i].Served;
                }
            }

            return 0;
        }

        internal void Clear()
        {
            for (int i = 0; i < _state.Length; i++)
            {
                _state[i] = 0;
            }

            _towerCount = 0;
            _publishedTowerCount = 0;
            _tempSubscribers = _tempCovered = _tempUnserved = _tempDemand = _tempRevenue = 0;
            Subscribers = CoveredBuildings = UnservedBuildings = BandwidthDemand = GrossRevenue = 0;

            for (int i = 0; i < ZoneCount; i++)
            {
                _tempZoneSubscribers[i] = _tempZoneDemand[i] = 0;
                _zoneSubscribers[i] = _zoneDemand[i] = 0;
            }
        }

        internal void SimulationStep(int frameSlice)
        {
            if (frameSlice == 0)
            {
                RebuildTowerList();
            }

            BuildingManager buildings = Singleton<BuildingManager>.instance;

            int start = frameSlice * BuildingsPerFrame;
            int end = start + BuildingsPerFrame;

            for (int i = start; i < end; i++)
            {
                Evaluate(buildings, (ushort)i);
            }

            if (frameSlice == 255)
            {
                Publish();
            }
        }

        /// <summary>
        /// Snapshots every connected tower's position and capacity for this sweep. Rebuilt
        /// once per pass rather than looked up per building.
        /// </summary>
        private void RebuildTowerList()
        {
            _towerCount = 0;

            BuildingManager buildings = Singleton<BuildingManager>.instance;
            FastList<ushort> serviceBuildings =
                buildings.GetServiceBuildings(ItemClass.Service.Water);

            if (serviceBuildings == null)
            {
                return;
            }

            for (int i = 0; i < serviceBuildings.m_size && _towerCount < MaxTowers; i++)
            {
                ushort id = serviceBuildings.m_buffer[i];
                Building.Flags flags = buildings.m_buildings.m_buffer[id].m_flags;

                if ((flags & Building.Flags.Active) == Building.Flags.None ||
                    (flags & Building.Flags.Completed) == Building.Flags.None)
                {
                    continue;
                }

                BuildingInfo info = buildings.m_buildings.m_buffer[id].Info;
                WispTowerAI tower = (info == null) ? null : info.m_buildingAI as WispTowerAI;

                if (tower == null)
                {
                    continue;
                }

                // A tower with no backhaul carries nobody. Connectivity is from the previous
                // sweep, which is a frame-scale lag on a several-second cycle.
                if (WispManager.exists && !WispManager.instance.Bandwidth.IsConnected(id))
                {
                    continue;
                }

                _towers[_towerCount++] = new TowerLoad
                {
                    BuildingId = id,
                    Position = buildings.m_buildings.m_buffer[id].m_position,
                    RadiusSq = tower.m_coverageRadius * tower.m_coverageRadius,
                    SubscriberCapacity = Mathf.Max(1, Mathf.RoundToInt(
                        tower.m_subscriberCapacity * WispSettings.TowerSubscriberMultiplier)),
                    BandwidthCapacity = Mathf.Max(1, Mathf.RoundToInt(
                        tower.m_bandwidthCapacity * WispSettings.TowerBandwidthMultiplier)),
                    Served = 0,
                    Demand = 0
                };
            }
        }

        private void Publish()
        {
            Subscribers = _tempSubscribers;
            CoveredBuildings = _tempCovered;
            UnservedBuildings = _tempUnserved;
            BandwidthDemand = _tempDemand;
            GrossRevenue = _tempRevenue;

            for (int i = 0; i < _towerCount; i++)
            {
                _publishedTowers[i] = _towers[i];
            }

            _publishedTowerCount = _towerCount;

            _tempSubscribers = _tempCovered = _tempUnserved = _tempDemand = _tempRevenue = 0;

            for (int i = 0; i < ZoneCount; i++)
            {
                _zoneSubscribers[i] = _tempZoneSubscribers[i];
                _zoneDemand[i] = _tempZoneDemand[i];
                _tempZoneSubscribers[i] = _tempZoneDemand[i] = 0;
            }
        }

        private void Evaluate(BuildingManager buildings, ushort buildingId)
        {
            if (buildingId == 0)
            {
                return;
            }

            Building.Flags flags = buildings.m_buildings.m_buffer[buildingId].m_flags;

            if (flags == Building.Flags.None ||
                (flags & Building.Flags.Completed) == Building.Flags.None ||
                (flags & Building.Flags.Abandoned) != Building.Flags.None)
            {
                _state[buildingId] = (byte)State.None;
                return;
            }

            BuildingInfo info = buildings.m_buildings.m_buffer[buildingId].Info;
            if (info == null || !SubscriberModel.IsSubscribable(info.m_class))
            {
                _state[buildingId] = (byte)State.None;
                return;
            }

            Vector3 position = buildings.m_buildings.m_buffer[buildingId].m_position;

            if (WispManager.SampleCoverage(position) < WispSettings.MinimumSignal)
            {
                _state[buildingId] = (byte)State.NotCovered;
                return;
            }

            _tempCovered++;

            if (!WillSubscribe(buildingId))
            {
                _state[buildingId] = (byte)State.Declined;
                return;
            }

            int demand = SubscriberModel.GetBandwidthDemand(info.m_class);
            int tower = FindServingTower(position, demand);

            if (tower < 0)
            {
                // Willing, covered, but every tower in reach is out of radios or backhaul.
                _state[buildingId] = (byte)State.Unserved;
                _tempUnserved++;
                return;
            }

            _towers[tower].Served++;
            _towers[tower].Demand += demand;

            _state[buildingId] = (byte)State.Subscribed;
            _tempSubscribers++;
            _tempDemand += demand;

            int zone = ZoneSlot(info.m_class);
            if (zone >= 0)
            {
                _tempZoneSubscribers[zone]++;
                _tempZoneDemand[zone] += demand;
            }
            _tempRevenue += SubscriberModel.GetWeeklyRevenue(info.m_class);
        }

        /// <summary>
        /// Nearest tower that reaches this building and still has both a free radio slot and
        /// enough backhaul left. Falling through to a more distant tower is deliberate: a
        /// customer at the edge of a saturated cell would in practice associate with the next
        /// site along.
        /// </summary>
        private int FindServingTower(Vector3 position, int demand)
        {
            int best = -1;
            float bestDistanceSq = float.MaxValue;

            for (int i = 0; i < _towerCount; i++)
            {
                if (_towers[i].Served >= _towers[i].SubscriberCapacity ||
                    _towers[i].Demand + demand > _towers[i].BandwidthCapacity)
                {
                    continue;
                }

                float dx = _towers[i].Position.x - position.x;
                float dz = _towers[i].Position.z - position.z;
                float distanceSq = dx * dx + dz * dz;

                if (distanceSq > _towers[i].RadiusSq || distanceSq >= bestDistanceSq)
                {
                    continue;
                }

                bestDistanceSq = distanceSq;
                best = i;
            }

            return best;
        }

        /// <summary>
        /// Whether a covered building takes the service, derived deterministically from its id.
        /// <para>
        /// Deliberately not random. A live roll would re-decide every building on every sweep,
        /// so revenue would jitter several times a second and a household would flicker in and
        /// out of subscribing. Hashing the id gives a stable, evenly spread answer that also
        /// survives save and reload without being stored.
        /// </para>
        /// </summary>
        private static bool WillSubscribe(ushort buildingId)
        {
            uint hash = (uint)buildingId * 2654435761u;
            int bucket = (int)((hash >> 16) % 100u);

            return bucket < Mathf.RoundToInt(Mathf.Clamp01(WispSettings.AdoptionRate) * 100f);
        }
    }
}
