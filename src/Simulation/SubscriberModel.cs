using UnityEngine;

namespace WispMod.Simulation
{
    /// <summary>
    /// Turns a zoned building's class into bandwidth demand and subscription revenue.
    /// <para>
    /// Deliberately isolated and stateless: the MVP uses a flat adoption rate and per-zone
    /// constants, and a future version is expected to replace this wholesale with a real
    /// demand model without disturbing anything else.
    /// </para>
    /// </summary>
    internal static class SubscriberModel
    {
        /// <summary>
        /// Only zoned (privately owned) buildings buy internet. Player service buildings,
        /// parks and our own infrastructure are not customers.
        /// </summary>
        internal static bool IsSubscribable(ItemClass itemClass)
        {
            if (itemClass == null)
            {
                return false;
            }

            switch (itemClass.m_service)
            {
                case ItemClass.Service.Residential:
                case ItemClass.Service.Commercial:
                case ItemClass.Service.Industrial:
                case ItemClass.Service.Office:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Bandwidth units drawn by one subscribing building.</summary>
        internal static int GetBandwidthDemand(ItemClass itemClass)
        {
            if (!IsSubscribable(itemClass))
            {
                return 0;
            }

            if (IsItCluster(itemClass))
            {
                return Scale(WispSettings.DemandOffice, WispSettings.ItClusterDemandMultiplier);
            }

            switch (itemClass.m_service)
            {
                case ItemClass.Service.Residential:
                    return WispSettings.DemandResidential;
                case ItemClass.Service.Commercial:
                    return WispSettings.DemandCommercial;
                case ItemClass.Service.Office:
                    return WispSettings.DemandOffice;
                case ItemClass.Service.Industrial:
                    return WispSettings.DemandIndustrial;
                default:
                    return 0;
            }
        }

        /// <summary>Weekly revenue from one subscribing building at full service quality.</summary>
        internal static int GetWeeklyRevenue(ItemClass itemClass)
        {
            if (!IsSubscribable(itemClass))
            {
                return 0;
            }

            return IsItCluster(itemClass)
                ? Scale(WispSettings.RevenuePerSubscriber, WispSettings.ItClusterRevenueMultiplier)
                : WispSettings.RevenuePerSubscriber;
        }

        /// <summary>
        /// The IT Cluster office specialisation. Present only with the Green Cities DLC, but
        /// reading the enum value costs nothing when that DLC is absent — the sub-service
        /// simply never appears on any building.
        /// </summary>
        private static bool IsItCluster(ItemClass itemClass)
        {
            return itemClass.m_subService == ItemClass.SubService.OfficeHightech;
        }

        private static int Scale(int baseValue, float multiplier)
        {
            return Mathf.Max(1, Mathf.RoundToInt(baseValue * multiplier));
        }
    }
}
