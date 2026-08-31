using System;
using System.Reflection;
using ColossalFramework.Plugins;
using HarmonyLib;
using UnityEngine;
using WispMod.Prefabs;

namespace WispMod.Patches
{
    /// <summary>
    /// Hard deadline for prefab registration.
    /// <para>
    /// Patches the compiler-generated <c>MoveNext</c> of <c>LoadingManager.EssentialScenesLoaded</c>,
    /// which executes on the main thread immediately after every earlier loading-queue item —
    /// including the collections' own <c>InitializePrefabs</c> calls. That is precisely our
    /// deadline, so registering here converts an implicit race into a guarantee.
    /// </para>
    /// </summary>
    [HarmonyPatch]
    internal static class EssentialScenesLoadedPatch
    {
        internal static MethodBase TargetMethod()
        {
            MethodInfo iterator = AccessTools.Method(typeof(LoadingManager), "EssentialScenesLoaded");
            if (iterator == null)
            {
                Log.Error("LoadingManager.EssentialScenesLoaded not found; the registration " +
                          "backstop is inactive.");
                return null;
            }

            MethodBase moveNext = AccessTools.EnumeratorMoveNext(iterator);
            if (moveNext == null)
            {
                Log.Error("Could not resolve the EssentialScenesLoaded state machine; the " +
                          "registration backstop is inactive.");
            }

            return moveNext;
        }

        /// <summary>
        /// Runs on every MoveNext slice, so it must stay idempotent —
        /// <see cref="PrefabRegistrar.EnsureRegistered"/> guards that.
        /// </summary>
        internal static void Prefix()
        {
            PrefabRegistrar.EnsureRegistered("EssentialScenesLoaded");
        }
    }

    /// <summary>
    /// Refuses to save when our prefabs are missing.
    /// <para>
    /// Every save path — manual, autosave, save-and-quit, scenario — funnels through
    /// <c>LoadingManager.SaveLevel</c>, and it already returns null when it cannot save, with
    /// all callers simply <c>yield return</c>ing that. So blocking here reuses a path the game
    /// exercises itself rather than inventing one.
    /// </para>
    /// <para>
    /// Without this, a failed registration means <c>BuildingManager.UpdateData</c> silently
    /// releases every placed WISP building and the next autosave writes that loss permanently.
    /// </para>
    /// </summary>
    [HarmonyPatch(typeof(LoadingManager), "SaveLevel")]
    internal static class SaveLevelPatch
    {
        private static bool _warned;

        internal static bool Prefix(ref Coroutine __result)
        {
            if (!PrefabRegistrar.RegistrationFailed)
            {
                return true;
            }

            __result = null;

            if (!_warned)
            {
                _warned = true;
                const string message =
                    "WISP: saving is blocked because the mod's buildings failed to load. " +
                    "Saving now would permanently delete any WISP buildings in this city. " +
                    "Check the log, then restart the game.";

                Log.Error(message);

                try
                {
                    DebugOutputPanel.AddMessage(PluginManager.MessageType.Error, message);
                }
                catch (Exception)
                {
                    // Panel unavailable; the log line above is enough.
                }
            }

            return false;
        }
    }
}
