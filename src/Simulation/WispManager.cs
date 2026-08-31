using ColossalFramework;
using ColossalFramework.Math;
using UnityEngine;

namespace WispMod.Simulation
{
    /// <summary>
    /// Owns the WISP signal grid and draws its overlay.
    /// <para>
    /// Registered through <c>SimulationManager.RegisterManager</c>, which enrols one object as
    /// both an <see cref="ISimulationManager"/> and an <see cref="IRenderableManager"/>.
    /// <c>SimulationManagerBase</c> supplies every member of both interfaces but declares
    /// neither, so we declare them here and let the base satisfy them.
    /// </para>
    /// </summary>
    public sealed class WispManager
        : SimulationManagerBase<WispManager, MonoBehaviour>, ISimulationManager, IRenderableManager
    {
        /// <summary>Half the map extent covered by the grid, in metres.</summary>
        private const float HalfExtent = CoverageGrid.Resolution * CoverageGrid.CellSize * 0.5f;

        private const float TextureRefreshSeconds = 0.25f;

        private readonly CoverageGrid _coverage = new CoverageGrid();
        private readonly SubscriberRegistry _subscribers = new SubscriberRegistry();
        private readonly BandwidthPool _bandwidth = new BandwidthPool();
        private readonly WispLedger _ledger = new WispLedger();

        private readonly System.Collections.Generic.List<Vector3> _towerPositions =
            new System.Collections.Generic.List<Vector3>();

        private readonly System.Collections.Generic.List<bool> _towerConnected =
            new System.Collections.Generic.List<bool>();

        private readonly System.Collections.Generic.List<Vector3> _dataCentrePositions =
            new System.Collections.Generic.List<Vector3>();

        private const int MaxBackhaulSegments = 2048;
        private readonly Segment3[] _backhaulSegments = new Segment3[MaxBackhaulSegments];
        private int _backhaulCount;

        private Vector3 _gridPeakPosition;
        private int _gridPeakLevel;

        private Texture2D _overlayTexture;
        private Color32[] _overlayPixels;
        private float _sinceTextureRefresh;

        /// <summary>Toggled from the hotkey in <see cref="WispThreading"/>.</summary>
        internal static bool OverlayVisible;


        internal CoverageGrid Coverage
        {
            get { return _coverage; }
        }

        internal SubscriberRegistry Subscribers
        {
            get { return _subscribers; }
        }

        internal BandwidthPool Bandwidth
        {
            get { return _bandwidth; }
        }

        internal WispLedger Ledger
        {
            get { return _ledger; }
        }

        /// <summary>Signal level at a world position, 0..65535.</summary>
        internal static int SampleCoverage(Vector3 position)
        {
            return exists ? instance._coverage.Sample(position) : 0;
        }

        /// <summary>
        /// Emits from a tower. Called from <c>ProduceGoods</c>, so already on the simulation
        /// thread — which is required, because the scan reads
        /// <c>TerrainManager.FinalHeights</c>.
        /// </summary>
        internal static void EmitCoverage(int rate, Vector3 position, float radius)
        {
            if (exists)
            {
                instance._coverage.Emit(rate, position, radius);
            }
        }

        protected override void SimulationStepImpl(int subStep)
        {
            // subStep 0 is a paused tick and 1000 is the new-game fast-forward. Both vanilla
            // grid managers early-out on them and so do we.
            if (subStep == 0 || subStep == 1000)
            {
                return;
            }

            uint frame = Singleton<SimulationManager>.instance.m_currentFrameIndex;
            int slice = (int)(frame & 0xFF);

            _coverage.PromoteRow(slice);
            _subscribers.SimulationStep(slice);

            // Once per full sweep: the totals only mean anything as a complete set.
            if (slice == 255)
            {
                _bandwidth.Recalculate();

                // After Recalculate, so quality reflects this sweep rather than the last.
                _ledger.PostIncome(_subscribers.GrossRevenue, _bandwidth.ServiceQuality);
                _ledger.TrackExpenses();
                WispChirper.Update(_bandwidth.ServiceQuality, _subscribers.Subscribers);
            }
        }

        public override void UpdateData(SimulationManager.UpdateMode mode)
        {
            base.UpdateData(mode);

            // Singleton<T> is DontDestroyOnLoad, so without this the previous city's coverage
            // would bleed into the next one.
            _coverage.Clear();
            _subscribers.Clear();
            _bandwidth.Clear();
            WispChirper.Reset();
            _ledger.Clear();
        }

        protected override void EndOverlayImpl(RenderManager.CameraInfo cameraInfo)
        {
            base.EndOverlayImpl(cameraInfo);

            if (!OverlayVisible)
            {
                return;
            }

            RefreshTexture();

            if (_overlayTexture == null)
            {
                return;
            }

            Quad3 quad = default(Quad3);
            quad.a = new Vector3(-HalfExtent, 0f, -HalfExtent);
            quad.b = new Vector3(HalfExtent, 0f, -HalfExtent);
            quad.c = new Vector3(HalfExtent, 0f, HalfExtent);
            quad.d = new Vector3(-HalfExtent, 0f, HalfExtent);

            // One textured quad over the whole map rather than 65,536 small ones. The grid is
            // only 256x256, so a texture is both cheaper and smoother than per-cell geometry.
            Singleton<RenderManager>.instance.OverlayEffect.DrawQuad(
                cameraInfo, _overlayTexture, Color.white, quad, -100f, 1800f, false, true);

            DrawAlignmentMarkers(cameraInfo);
        }

        /// <summary>
        /// Draws the network over the heatmap, plus the debug alignment marker when enabled.
        /// <para>
        /// The cyan peak ring is a development aid: it marks the strongest grid cell, so a
        /// disagreement between the simulation and the drawing is visible rather than deduced.
        /// </para>
        /// </summary>
        private void DrawAlignmentMarkers(RenderManager.CameraInfo cameraInfo)
        {
            OverlayEffect overlay = Singleton<RenderManager>.instance.OverlayEffect;

            DrawInfrastructure(cameraInfo, overlay);

            if (!WispSettings.ShowDebugMarkers)
            {
                return;
            }

            if (_gridPeakLevel > 0)
            {
                overlay.DrawCircle(cameraInfo, Color.cyan, _gridPeakPosition, 360f,
                    _gridPeakPosition.y - 200f, _gridPeakPosition.y + 400f, false, true);
            }
        }

        /// <summary>
        /// Draws the network itself over the heatmap: backhaul runs, towers and data centres.
        /// <para>
        /// The coverage view is where siting decisions get made, and a heatmap alone does not
        /// say <i>why</i> a patch is bright or how to extend it. Showing the buried cable and
        /// the kit on top of it makes the two halves of the problem — signal and backhaul —
        /// visible at the same time, which is otherwise impossible since the cable is only
        /// visible in the water view.
        /// </para>
        /// </summary>
        private void DrawInfrastructure(RenderManager.CameraInfo cameraInfo, OverlayEffect overlay)
        {
            Color32 cableColor = new Color32(90, 190, 255, 190);
            Color32 connected = new Color32(255, 255, 255, 230);
            Color32 orphaned = new Color32(240, 70, 60, 230);
            Color32 dataCentre = new Color32(120, 220, 255, 235);

            for (int i = 0; i < _backhaulCount; i++)
            {
                Segment3 segment = _backhaulSegments[i];
                overlay.DrawSegment(cameraInfo, cableColor, segment, 12f, 0f,
                    segment.Min().y - 200f, segment.Max().y + 400f, false, true);
            }

            for (int i = 0; i < _towerPositions.Count; i++)
            {
                Vector3 position = _towerPositions[i];
                overlay.DrawCircle(cameraInfo, _towerConnected[i] ? connected : orphaned,
                    position, 120f, position.y - 200f, position.y + 400f, false, true);
            }

            for (int i = 0; i < _dataCentrePositions.Count; i++)
            {
                Vector3 position = _dataCentrePositions[i];
                overlay.DrawCircle(cameraInfo, dataCentre, position, 220f,
                    position.y - 200f, position.y + 400f, false, true);
            }
        }

        /// <summary>
        /// Refreshes the marker positions. Scanning every building is far too expensive per
        /// frame, so this rides the same quarter-second cadence as the texture.
        /// </summary>
        private void RefreshMarkers(ushort[] cells)
        {
            _towerPositions.Clear();
            _towerConnected.Clear();
            _dataCentrePositions.Clear();

            BuildingManager buildings = Singleton<BuildingManager>.instance;
            FastList<ushort> serviceBuildings =
                buildings.GetServiceBuildings(ItemClass.Service.Water);

            if (serviceBuildings != null)
            {
                for (int i = 0; i < serviceBuildings.m_size; i++)
                {
                    ushort id = serviceBuildings.m_buffer[i];
                    if (buildings.m_buildings.m_buffer[id].m_flags == Building.Flags.None)
                    {
                        continue;
                    }

                    BuildingInfo info = buildings.m_buildings.m_buffer[id].Info;
                    if (info == null)
                    {
                        continue;
                    }

                    Vector3 position = buildings.m_buildings.m_buffer[id].m_position;

                    if (info.m_buildingAI is WispMod.Buildings.WispTowerAI)
                    {
                        _towerPositions.Add(position);
                        _towerConnected.Add(_bandwidth.IsConnected(id));
                    }
                    else if (info.m_buildingAI is WispMod.Buildings.WispDataCentreAI)
                    {
                        _dataCentrePositions.Add(position);
                    }
                }
            }

            RefreshBackhaulSegments();

            _gridPeakLevel = 0;
            int peakIndex = -1;

            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] > _gridPeakLevel)
                {
                    _gridPeakLevel = cells[i];
                    peakIndex = i;
                }
            }

            if (peakIndex >= 0)
            {
                int cellZ = peakIndex / CoverageGrid.Resolution;
                int cellX = peakIndex % CoverageGrid.Resolution;

                // Cell centre, matching the emitter's own view of the grid.
                _gridPeakPosition = new Vector3(
                    (cellX - 127.5f) * CoverageGrid.CellSize,
                    0f,
                    (cellZ - 127.5f) * CoverageGrid.CellSize);
            }
        }

        /// <summary>
        /// Caches the backhaul run geometry for the overlay. Capped, because a very large
        /// network would otherwise cost more in draw calls than it is worth showing.
        /// </summary>
        private void RefreshBackhaulSegments()
        {
            _backhaulCount = 0;

            NetManager net = Singleton<NetManager>.instance;

            for (int i = 1; i < NetManager.MAX_SEGMENT_COUNT && _backhaulCount < MaxBackhaulSegments; i++)
            {
                if (net.m_segments.m_buffer[i].m_flags == NetSegment.Flags.None)
                {
                    continue;
                }

                NetInfo info = net.m_segments.m_buffer[i].Info;
                if (info == null || !(info.m_netAI is WispMod.Network.BackhaulNetAI))
                {
                    continue;
                }

                ushort startNode = net.m_segments.m_buffer[i].m_startNode;
                ushort endNode = net.m_segments.m_buffer[i].m_endNode;

                Segment3 segment = default(Segment3);
                segment.a = net.m_nodes.m_buffer[startNode].m_position;
                segment.b = net.m_nodes.m_buffer[endNode].m_position;

                _backhaulSegments[_backhaulCount++] = segment;
            }
        }

        /// <summary>
        /// Rebuilds the overlay texture from the grid, at most a few times a second.
        /// <para>
        /// Reads the final grid without synchronisation. The simulation thread only ever
        /// writes whole <c>ushort</c> cells, so the worst case is one frame of stale colour in
        /// a cosmetic overlay — not worth a lock on the simulation's hot path.
        /// </para>
        /// </summary>
        private void RefreshTexture()
        {
            if (_overlayTexture == null)
            {
                _overlayTexture = new Texture2D(CoverageGrid.Resolution, CoverageGrid.Resolution,
                    TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };

                _overlayPixels = new Color32[CoverageGrid.Resolution * CoverageGrid.Resolution];
                _sinceTextureRefresh = TextureRefreshSeconds;
            }

            _sinceTextureRefresh += Time.deltaTime;
            if (_sinceTextureRefresh < TextureRefreshSeconds)
            {
                return;
            }

            _sinceTextureRefresh = 0f;

            ushort[] cells = _coverage.FinalCells;
            const int n = CoverageGrid.Resolution;

            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    // Transposed on purpose. OverlayEffect.DrawQuad passes the shader only the
                    // quad's corner coordinates and lets it derive UVs, and that shader turns
                    // out to run u along world z and v along world x — the opposite of what the
                    // a/b/c/d corner order implies. Verified in game against markers drawn at
                    // known world positions; writing this the obvious way puts the heatmap in
                    // the wrong place.
                    _overlayPixels[x * n + z] = SignalColor(cells[z * n + x]);
                }
            }

            RefreshMarkers(cells);

            _overlayTexture.SetPixels32(_overlayPixels);
            _overlayTexture.Apply(false);
        }

        /// <summary>
        /// Maps a signal level to a colour, anchored to the level at which a building will
        /// actually subscribe.
        /// <para>
        /// Red is below the service threshold, amber is marginal, green is comfortably served.
        /// Anchoring to the threshold rather than to an arbitrary ceiling is what makes the
        /// overlay answer the only question that matters when siting a tower — "will these
        /// buildings buy internet?" — and it keeps every tier legible, since a low-powered
        /// tower reaches full green near its mast just as a high-powered one does.
        /// </para>
        /// </summary>
        private static Color32 SignalColor(ushort level)
        {
            if (level == 0)
            {
                return new Color32(0, 0, 0, 0);
            }

            float threshold = Mathf.Max(1f, WispSettings.MinimumSignal);

            // Full green once comfortably clear of the threshold, rather than at some fixed
            // absolute level no tier-1 tower could ever reach.
            float t = Mathf.Clamp01(level / (threshold * 3f));

            byte alpha = (byte)Mathf.Lerp(50f, 190f, Mathf.Clamp01(level / threshold));

            if (t < 0.5f)
            {
                float k = t / 0.5f;
                return new Color32(220, (byte)Mathf.Lerp(40f, 200f, k), 40, alpha);
            }

            float k2 = (t - 0.5f) / 0.5f;
            return new Color32((byte)Mathf.Lerp(220f, 40f, k2), 200, (byte)Mathf.Lerp(40f, 90f, k2), alpha);
        }
    }
}
