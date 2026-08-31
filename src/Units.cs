using System.Globalization;
using ColossalFramework.Globalization;
using UnityEngine;

namespace WispMod
{
    /// <summary>
    /// Presentation of the simulation's raw numbers in the units a WISP operator would
    /// actually use.
    /// </summary>
    internal static class Units
    {
        // Anchors for the level-to-dBm curve. Signal strength is logarithmic in reality,
        // whereas the coverage grid holds a linear "rate", so the two are related by a log
        // mapping rather than a scale factor. These two points define it: the default
        // subscribe threshold lands near -80 dBm (marginal but usable) and a strong signal
        // close to a mast lands near -40 dBm.
        private const float RefLowLevel = 60f;
        private const float RefLowDbm = -80f;
        private const float RefHighLevel = 900f;
        private const float RefHighDbm = -40f;

        private const float FloorDbm = -100f;
        private const float CeilingDbm = -20f;

        /// <summary>
        /// Currency, formatted the way the rest of the game formats it.
        /// <para>
        /// Uses the game's own <c>Settings.moneyFormatNoCents</c> and
        /// <c>LocaleManager.cultureInfo</c>, so the symbol, separators and placement follow the
        /// player's locale rather than being hardcoded — the same call every vanilla panel
        /// makes.
        /// </para>
        /// </summary>
        internal static string Money(long amount)
        {
            return amount.ToString(Settings.moneyFormatNoCents, LocaleManager.cultureInfo);
        }

        /// <summary>Currency per week, for recurring figures.</summary>
        internal static string MoneyPerWeek(long amount)
        {
            return Money(amount) + " / week";
        }

        /// <summary>Bandwidth, switching to Gbps once the number gets unwieldy.</summary>
        internal static string Bandwidth(int mbps)
        {
            if (mbps < 1000)
            {
                return mbps + " Mbps";
            }

            return (mbps / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " Gbps";
        }

        /// <summary>Signal strength as received power.</summary>
        internal static string Signal(int level)
        {
            if (level <= 0)
            {
                return "no signal";
            }

            return Mathf.RoundToInt(ToDbm(level)) + " dBm";
        }

        /// <summary>Converts a grid level to dBm on the curve anchored above.</summary>
        internal static float ToDbm(int level)
        {
            if (level <= 0)
            {
                return FloorDbm;
            }

            float slope = (RefHighDbm - RefLowDbm) /
                          (Mathf.Log10(RefHighLevel) - Mathf.Log10(RefLowLevel));
            float intercept = RefLowDbm - slope * Mathf.Log10(RefLowLevel);

            return Mathf.Clamp(intercept + slope * Mathf.Log10(level), FloorDbm, CeilingDbm);
        }

        /// <summary>
        /// Inverse of <see cref="ToDbm"/>, so settings can be expressed in dBm while the
        /// simulation keeps working in linear levels.
        /// </summary>
        internal static int LevelFromDbm(float dbm)
        {
            float slope = (RefHighDbm - RefLowDbm) /
                          (Mathf.Log10(RefHighLevel) - Mathf.Log10(RefLowLevel));
            float intercept = RefLowDbm - slope * Mathf.Log10(RefLowLevel);

            return Mathf.Max(1, Mathf.RoundToInt(Mathf.Pow(10f, (dbm - intercept) / slope)));
        }
    }
}
