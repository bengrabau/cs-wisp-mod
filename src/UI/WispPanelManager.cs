using System;
using ColossalFramework.UI;
using UnityEngine;

namespace WispMod.UI
{
    /// <summary>
    /// Creates and tears down the overview panel around the level lifecycle.
    /// <para>
    /// The panel is attached to the active <see cref="UIView"/> rather than registered in
    /// <c>UIView.library</c>, so it must be destroyed explicitly on level unload — nothing
    /// else owns it, and a stale panel would survive into the next city pointing at a
    /// manager that has been reset.
    /// </para>
    /// </summary>
    internal static class WispPanelManager
    {
        private static WispOverviewPanel _panel;

        internal static void Create()
        {
            if (_panel != null)
            {
                return;
            }

            try
            {
                UIView view = UIView.GetAView();
                if (view == null)
                {
                    Log.Warn("No UIView available; the overview panel was not created.");
                    return;
                }

                _panel = (WispOverviewPanel)view.AddUIComponent(typeof(WispOverviewPanel));
            }
            catch (Exception e)
            {
                Log.Exception("Failed to create the overview panel.", e);
            }
        }

        internal static void Destroy()
        {
            if (_panel == null)
            {
                return;
            }

            try
            {
                UnityEngine.Object.Destroy(_panel.gameObject);
            }
            catch (Exception e)
            {
                Log.Exception("Failed to destroy the overview panel.", e);
            }
            finally
            {
                _panel = null;
            }
        }

        internal static void Toggle()
        {
            if (_panel == null)
            {
                Create();
            }

            if (_panel == null)
            {
                return;
            }

            if (_panel.isVisible)
            {
                _panel.Hide();
            }
            else
            {
                _panel.Show();
                _panel.BringToFront();
            }
        }
    }
}
