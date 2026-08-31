using ICities;
using UnityEngine;
using WispMod.Prefabs;
using WispMod.Simulation;
using WispMod.UI;

namespace WispMod
{
    /// <summary>
    /// Per-frame hook on the main thread: the coverage overlay toggle, and periodic
    /// diagnostics refreshes.
    /// <para>
    /// Refreshing the dumps on a timer rather than only at level load means a single session
    /// can answer questions about things placed during it. At 6–8 minutes per load, that
    /// distinction matters more than the negligible cost of the writes.
    /// </para>
    /// </summary>
    public sealed class WispThreading : ThreadingExtensionBase
    {
        private const float RefreshSeconds = 20f;

        private float _sinceLastDump;

        public override void OnUpdate(float realTimeDelta, float simulationTimeDelta)
        {
            base.OnUpdate(realTimeDelta, simulationTimeDelta);

            HandleOverlayToggle();
            HandlePanelToggle();

            _sinceLastDump += realTimeDelta;
            if (_sinceLastDump < RefreshSeconds)
            {
                return;
            }

            _sinceLastDump = 0f;
            NetDiagnostics.Dump();
            CoverageDiagnostics.Dump();
        }

        /// <summary>Ctrl+Shift+I opens the WISP overview panel.</summary>
        private static void HandlePanelToggle()
        {
            if (!Input.GetKeyDown(KeyCode.I))
            {
                return;
            }

            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (ctrl && shift)
            {
                WispPanelManager.Toggle();
            }
        }

        /// <summary>
        /// Ctrl+Shift+W toggles the coverage overlay.
        /// <para>
        /// A hotkey rather than an info view because <c>InfoManager.InfoMode</c> is a closed
        /// enum with no room for a WISP mode — see docs/ARCHITECTURE.md.
        /// </para>
        /// </summary>
        private static void HandleOverlayToggle()
        {
            if (!Input.GetKeyDown(KeyCode.W))
            {
                return;
            }

            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (!ctrl || !shift)
            {
                return;
            }

            WispManager.OverlayVisible = !WispManager.OverlayVisible;
            Log.Info("Coverage overlay " + (WispManager.OverlayVisible ? "ON" : "OFF") + ".");
        }

    }
}
