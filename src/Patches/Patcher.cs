using System;
using System.Reflection;
using HarmonyLib;

namespace WispMod.Patches
{
    /// <summary>
    /// Harmony lifecycle. Always entered via <c>HarmonyHelper.DoOnHarmonyReady</c> so we
    /// never touch Harmony types before the CitiesHarmony mod has loaded them.
    /// </summary>
    internal static class Patcher
    {
        internal const string HarmonyId = "com.github.cs-wisp-mod";

        private static bool _patched;

        internal static void PatchAll()
        {
            if (_patched)
            {
                return;
            }

            try
            {
                new Harmony(HarmonyId).PatchAll(Assembly.GetExecutingAssembly());
                _patched = true;
                Log.Info("Harmony patches applied.");
            }
            catch (Exception e)
            {
                Log.Exception("Failed to apply Harmony patches.", e);
            }
        }

        internal static void UnpatchAll()
        {
            if (!_patched)
            {
                return;
            }

            try
            {
                new Harmony(HarmonyId).UnpatchAll(HarmonyId);
                Log.Info("Harmony patches removed.");
            }
            catch (Exception e)
            {
                Log.Exception("Failed to remove Harmony patches.", e);
            }
            finally
            {
                _patched = false;
            }
        }
    }
}
