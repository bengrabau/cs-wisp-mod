using ColossalFramework;
using UnityEngine;

namespace WispMod.Simulation
{
    /// <summary>
    /// The WISP signal grid: a port of <c>ImmaterialResourceManager.AddObstructedResource</c>
    /// onto storage we own.
    /// <para>
    /// We cannot reuse the vanilla manager — its arrays are indexed
    /// <c>(z * 256 + x) * 35 + resource</c> with the stride compiled into every accessor, and
    /// the <c>Resource</c> enum is closed and serialised into saves. But the algorithm itself
    /// reads no private game state beyond the public <see cref="TerrainManager.FinalHeights"/>,
    /// so porting it is straightforward and keeps coverage behaving exactly like the fire
    /// watch and radio systems players already understand.
    /// </para>
    /// <para>
    /// The algorithm is a shadow-casting horizon scan. Cells are visited in expanding rings
    /// around the emitter. Each of 256 angular sectors remembers the steepest slope seen so
    /// far; a cell is attenuated by how far it sits below its sector's horizon, and a cell
    /// that rises above the horizon becomes the new one — so ridges cast shadows behind them.
    /// </para>
    /// </summary>
    internal sealed class CoverageGrid
    {
        internal const int Resolution = 256;
        internal const float CellSize = 38.4f;

        private const int SectorCount = 256;
        private const int TerrainResolution = 1081;
        private const int MinCell = 2;
        private const int MaxCell = 253;

        /// <summary>Accumulates emissions; drained row by row into <see cref="_final"/>.</summary>
        private readonly ushort[] _temp = new ushort[Resolution * Resolution];

        /// <summary>What consumers read. Stable for a full 256-frame sweep.</summary>
        private readonly ushort[] _final = new ushort[Resolution * Resolution];

        // Per-emission scratch. Reused rather than allocated: this runs once per tower per
        // 256 frames and allocating here would churn the heap for no reason.
        private readonly float[] _sectorSlopes = new float[SectorCount];
        private readonly float[] _sectorDistances = new float[SectorCount];
        private readonly int[] _circleMinX = new int[Resolution];
        private readonly int[] _circleMaxX = new int[Resolution];

        internal ushort[] FinalCells
        {
            get { return _final; }
        }

        internal void Clear()
        {
            for (int i = 0; i < _temp.Length; i++)
            {
                _temp[i] = 0;
                _final[i] = 0;
            }
        }

        /// <summary>Grid cell index for a world position, clamped to the map.</summary>
        internal static int CellIndex(Vector3 position)
        {
            int x = Mathf.Clamp((int)(position.x / CellSize + 128f), 0, Resolution - 1);
            int z = Mathf.Clamp((int)(position.z / CellSize + 128f), 0, Resolution - 1);
            return z * Resolution + x;
        }

        /// <summary>Signal level at a world position, 0..65535.</summary>
        internal int Sample(Vector3 position)
        {
            return _final[CellIndex(position)];
        }

        /// <summary>
        /// Promotes one Z row from temp to final and clears it, mirroring the vanilla
        /// cadence of a single row per simulation frame — a full sweep every 256 frames,
        /// roughly 4.3 seconds at normal speed. Emitters run on the same cycle, so each
        /// contributes once per window.
        /// </summary>
        /// <param name="row">Row to promote, derived from the current frame index.</param>
        internal void PromoteRow(int row)
        {
            int rowStart = row * Resolution;
            for (int x = 0; x < Resolution; x++)
            {
                int index = rowStart + x;
                _final[index] = _temp[index];
                _temp[index] = 0;
            }
        }

        /// <summary>
        /// Emits signal from a tower, attenuated by terrain occlusion.
        /// <para>
        /// Must be called on the simulation thread: it reads
        /// <see cref="TerrainManager.FinalHeights"/>, which is only written inside
        /// <c>SimulationManager.SimulationStep</c>'s
        /// <c>TerrainModify.BeginUpdateArea()/EndUpdateArea()</c> bracket.
        /// </para>
        /// </summary>
        /// <param name="rate">Signal strength at the source.</param>
        /// <param name="position">Emitter position, including antenna height.</param>
        /// <param name="radius">Nominal range in metres.</param>
        internal void Emit(int rate, Vector3 position, float radius)
        {
            if (rate == 0)
            {
                return;
            }

            ushort[] terrainHeights = Singleton<TerrainManager>.instance.FinalHeights;

            for (int i = 0; i < SectorCount; i++)
            {
                _sectorSlopes[i] = -100f;
                _sectorDistances[i] = 0f;
            }

            // Full strength inside falloffStart, then linear decay to a hard cut at maxRange.
            float falloffStart = radius * 0.5f;
            float maxRange = Mathf.Max(CellSize, radius + 19.2f);

            int xLow = Mathf.Clamp((int)(position.x / CellSize + 128f), MinCell, MaxCell);
            int xHigh = xLow;
            int zStart = Mathf.Clamp((int)(position.z / CellSize + 128f), MinCell, MaxCell);
            int zEnd = zStart;

            // Widen the seed band when the emitter sits near a cell boundary.
            float offsetX = position.x - ((float)xLow - 128f + 0.5f) * CellSize;
            float offsetZ = position.z - ((float)zStart - 128f + 0.5f) * CellSize;

            if (offsetX > 9.6f)
            {
                xHigh = Mathf.Min(xHigh + 1, MaxCell);
            }
            else if (offsetX < -9.6f)
            {
                xLow = Mathf.Max(xLow - 1, MinCell);
            }

            if (offsetZ > 9.6f)
            {
                zEnd = Mathf.Min(zEnd + 1, MaxCell);
            }
            else if (offsetZ < -9.6f)
            {
                zStart = Mathf.Max(zStart - 1, MinCell);
            }

            int bandLow = zStart;
            int bandHigh = zEnd;

            // Starts inverted so the first ring consults no previous row. The circle bounds
            // arrays are deliberately not cleared between calls — vanilla relies on this
            // inversion instead, and clearing them would be wasted work.
            int prevLow = bandLow + 1;
            int prevHigh = bandHigh - 1;

            int ring = 0;
            bool processedAny;

            do
            {
                processedAny = false;

                float ringLimit = CellSize * (0.75f + ring++);
                float ringLimitSq = ringLimit * ringLimit;

                for (int j = bandLow; j <= bandHigh; j++)
                {
                    // Alternate outward from the emitter row so shadows are cast in
                    // near-to-far order, which is what makes the horizon test correct.
                    int z = (j > zStart) ? j : (zStart - j + bandLow);

                    float worldZ = ((float)z - 128f + 0.5f) * CellSize;
                    float deltaZ = worldZ - position.z;
                    int terrainZ = Mathf.Clamp(Mathf.RoundToInt(worldZ / 16f + 540f), 0, TerrainResolution - 1);

                    int scanLow = xLow;
                    int scanHigh = xHigh;

                    if (z >= prevLow && z <= prevHigh)
                    {
                        scanLow = Mathf.Min(scanLow, _circleMinX[z] - 1);
                        scanHigh = Mathf.Max(scanHigh, _circleMaxX[z] + 1);
                    }

                    // Leftward from the seed column.
                    int x = scanLow;
                    while (x >= MinCell)
                    {
                        float worldX = ((float)x - 128f + 0.5f) * CellSize;
                        float deltaX = worldX - position.x;
                        float distSq = deltaZ * deltaZ + deltaX * deltaX;

                        if ((scanLow == x || distSq < ringLimitSq) && distSq < maxRange * maxRange)
                        {
                            ApplyCell(rate, position, terrainHeights, terrainZ, z, x,
                                deltaZ, deltaX, distSq, falloffStart, maxRange);
                            processedAny = true;
                        }

                        if (distSq >= ringLimitSq)
                        {
                            break;
                        }

                        scanLow = x--;
                    }

                    // Rightward from the seed column. The x != xLow guard stops the seed
                    // column being counted twice.
                    x = scanHigh;
                    while (x <= MaxCell)
                    {
                        float worldX = ((float)x - 128f + 0.5f) * CellSize;
                        float deltaX = worldX - position.x;
                        float distSq = deltaZ * deltaZ + deltaX * deltaX;

                        if ((scanHigh == x || distSq < ringLimitSq) && x != xLow &&
                            distSq < maxRange * maxRange)
                        {
                            ApplyCell(rate, position, terrainHeights, terrainZ, z, x,
                                deltaZ, deltaX, distSq, falloffStart, maxRange);
                            processedAny = true;
                        }

                        if (distSq >= ringLimitSq)
                        {
                            break;
                        }

                        scanHigh = x++;
                    }

                    _circleMinX[z] = scanLow;
                    _circleMaxX[z] = scanHigh;
                }

                prevLow = bandLow;
                prevHigh = bandHigh;

                if (bandLow > MinCell)
                {
                    bandLow--;
                }

                if (bandHigh < MaxCell)
                {
                    bandHigh++;
                }
            }
            while (processedAny);
        }

        /// <summary>
        /// Attenuates one cell against the running horizon for its angular sector, and raises
        /// that horizon if the cell stands above it.
        /// </summary>
        private void ApplyCell(int rate, Vector3 position, ushort[] terrainHeights,
            int terrainZ, int z, int x, float deltaZ, float deltaX, float distSq,
            float falloffStart, float maxRange)
        {
            float distance = Mathf.Sqrt(distSq);

            float worldX = ((float)x - 128f + 0.5f) * CellSize;
            int terrainX = Mathf.Clamp(Mathf.RoundToInt(worldX / 16f + 540f), 0, TerrainResolution - 1);

            // Raw terrain heights are stored as sixty-fourths of a metre.
            float groundHeight = terrainHeights[terrainZ * TerrainResolution + terrainX] / 64f;
            float slope = (groundHeight - position.y) / Mathf.Max(1f, distance);

            // Angular span this cell covers, in 256ths of a turn.
            float bearing = Mathf.Atan2(deltaZ, deltaX) * (128f / Mathf.PI);
            float halfSpan = Mathf.Min(CellSize / Mathf.Max(1f, distance) * (64f / Mathf.PI), 64f);
            int firstSector = Mathf.RoundToInt(bearing - halfSpan) & 0xFF;
            int lastSector = Mathf.RoundToInt(bearing + halfSpan) & 0xFF;

            float weightedExcess = 0f;
            float totalWeight = 0f;
            int sector = firstSector;

            while (true)
            {
                float horizonSlope = _sectorSlopes[sector];
                float horizonDistance = _sectorDistances[sector];
                float weight = Mathf.Clamp(distance - horizonDistance, 1f, CellSize);

                weightedExcess += (horizonSlope - slope) * weight;
                totalWeight += weight;

                if (slope > horizonSlope)
                {
                    _sectorSlopes[sector] = slope;
                    _sectorDistances[sector] = distance;
                }

                if (sector == lastSector)
                {
                    break;
                }

                sector = (sector + 1) & 0xFF;
            }

            weightedExcess /= Mathf.Max(1f, totalWeight);

            float strength = rate * (1.5f / Mathf.Max(1f, weightedExcess * 20f + 2.625f) - 0.5f);
            if (strength <= 0f)
            {
                return;
            }

            if (distance > falloffStart)
            {
                strength *= Mathf.Clamp01((maxRange - distance) / (maxRange - falloffStart));
            }

            int index = z * Resolution + x;
            _temp[index] = (ushort)Mathf.Min(_temp[index] + Mathf.RoundToInt(strength), ushort.MaxValue);
        }
    }
}
