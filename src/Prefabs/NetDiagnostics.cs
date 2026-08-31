using System;
using System.Globalization;
using System.IO;
using System.Text;
using ColossalFramework;

namespace WispMod.Prefabs
{
    /// <summary>
    /// Dumps our backhaul network side by side with the Water Pipe it was cloned from.
    /// <para>
    /// Development aid. A full game load costs 6–8 minutes, so when something about the clone
    /// misbehaves it is far cheaper to capture every field that could plausibly explain it and
    /// diff them than to guess a fix and pay for another load.
    /// </para>
    /// </summary>
    internal static class NetDiagnostics
    {
        private const string FileName = "WispMod_net_diag.txt";

        internal static void Dump()
        {
            try
            {
                StringBuilder sb = new StringBuilder(4096);

                NetInfo backhaul = PrefabCollection<NetInfo>.FindLoaded("WISP_Backhaul");

                Describe(sb, "WISP_Backhaul", backhaul);
                sb.AppendLine();
                Describe(sb, "Water Pipe (reference)", PrefabCollection<NetInfo>.FindLoaded("Water Pipe"));
                sb.AppendLine();
                DescribePlacedNodes(sb, backhaul);

                string path = PrefabInventory.InventoryPath(FileName);
                File.WriteAllText(path, sb.ToString());
                // Refreshed on a timer, so keep this quiet to avoid flooding the log.
            }
            catch (Exception e)
            {
                Log.Exception("Failed to write net diagnostics.", e);
            }
        }

        private static void Describe(StringBuilder sb, string label, NetInfo info)
        {
            sb.Append("=== ").Append(label).AppendLine(" ===");

            if (info == null)
            {
                sb.AppendLine("  NOT LOADED");
                return;
            }

            NetAI ai = info.m_netAI;
            sb.AppendLine("  netAI              = " + (ai == null ? "<null>" : ai.GetType().Name));

            if (ai != null)
            {
                // The two that decide whether the tool places this below ground.
                sb.AppendLine("  BuildUnderground   = " + ai.BuildUnderground());
                sb.AppendLine("  SupportUnderground = " + ai.SupportUnderground());
                sb.AppendLine("  UseMinHeight       = " + ai.UseMinHeight());
                sb.AppendLine("  aiInfoIsSelf       = " + ReferenceEquals(ai.m_info, info));
            }

            if (info.m_class == null)
            {
                sb.AppendLine("  class              = <null>");
            }
            else
            {
                sb.AppendLine("  class              = " + info.m_class.name);
                sb.AppendLine("  service/level      = " + info.m_class.m_service + " / " + info.m_class.m_level);
                sb.AppendLine("  layer              = " + info.m_class.m_layer);
            }

            sb.AppendLine("  netLayers          = " + info.m_netLayers);
            sb.AppendLine("  placementStyle     = " + info.m_placementStyle);
            sb.AppendLine("  availableIn        = " + info.m_availableIn);
            sb.AppendLine("  prefabInitialized  = " + info.m_prefabInitialized);
            sb.AppendLine("  useFixedHeight     = " + info.m_useFixedHeight);
            sb.AppendLine("  buildHeight        = " + F(info.m_buildHeight));
            sb.AppendLine("  minHeight          = " + F(info.m_minHeight));
            sb.AppendLine("  maxHeight          = " + F(info.m_maxHeight));
            sb.AppendLine("  maxSlope           = " + F(info.m_maxSlope));
            sb.AppendLine("  halfWidth          = " + F(info.m_halfWidth));

            sb.AppendLine("  segments           = " + (info.m_segments == null ? 0 : info.m_segments.Length));
            if (info.m_segments != null)
            {
                for (int i = 0; i < info.m_segments.Length; i++)
                {
                    NetInfo.Segment segment = info.m_segments[i];
                    string netType = "<no material>";
                    if (segment != null && segment.m_material != null)
                    {
                        netType = segment.m_material.GetTag("NetType", false);
                        if (string.IsNullOrEmpty(netType))
                        {
                            netType = "<untagged>";
                        }
                    }

                    sb.AppendLine("    [" + i + "] unityLayer=" +
                                  (segment == null ? "?" : segment.m_layer.ToString()) +
                                  " NetType=" + netType);
                }
            }

            sb.AppendLine("  nodes              = " + (info.m_nodes == null ? 0 : info.m_nodes.Length));
        }

        /// <summary>
        /// Reports every backhaul node actually placed in the world, with its height relative
        /// to the terrain. A pipe should sit below ground; anything at or above 0 means the
        /// placement elevation is wrong rather than the prefab.
        /// </summary>
        private static void DescribePlacedNodes(StringBuilder sb, NetInfo backhaul)
        {
            sb.AppendLine("=== placed backhaul nodes ===");

            if (backhaul == null)
            {
                sb.AppendLine("  backhaul prefab not loaded");
                return;
            }

            NetManager net = Singleton<NetManager>.instance;
            TerrainManager terrain = Singleton<TerrainManager>.instance;
            int found = 0;

            for (int i = 1; i < NetManager.MAX_NODE_COUNT && found < 20; i++)
            {
                if (net.m_nodes.m_buffer[i].m_flags == NetNode.Flags.None)
                {
                    continue;
                }

                if (!ReferenceEquals(net.m_nodes.m_buffer[i].Info, backhaul))
                {
                    continue;
                }

                found++;
                UnityEngine.Vector3 pos = net.m_nodes.m_buffer[i].m_position;
                float ground = terrain.SampleRawHeightSmooth(pos);

                sb.AppendLine("  node " + i +
                              " y=" + F(pos.y) +
                              " terrain=" + F(ground) +
                              " depth=" + F(pos.y - ground) +
                              " elevation=" + net.m_nodes.m_buffer[i].m_elevation +
                              " flags=" + net.m_nodes.m_buffer[i].m_flags);
            }

            if (found == 0)
            {
                sb.AppendLine("  none placed in this city");
            }
        }

        private static string F(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
