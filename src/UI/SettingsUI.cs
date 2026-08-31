using System;
using ColossalFramework.UI;
using ICities;

namespace WispMod.UI
{
    /// <summary>
    /// Helpers for the options page.
    /// <para>
    /// The stock <c>UIHelper.AddSlider</c> gives no readout of the current value, and long
    /// labels wrap into the slider below them. Both are fixed here by reaching into the
    /// <c>OptionsSliderTemplate</c> panel that <c>UIHelper</c> builds: it contains a
    /// <see cref="UILabel"/> named "Label" and a <see cref="UISlider"/> named "Slider".
    /// </para>
    /// <para>
    /// That structure is a game template we do not own, so every access is defensive — a
    /// layout change upstream should cost us the value readout, never the settings page.
    /// </para>
    /// </summary>
    internal static class SettingsUI
    {
        /// <summary>Vertical breathing room between controls, in pixels.</summary>
        private const int RowSpacing = 8;

        /// <summary>
        /// Adds a slider whose label carries its current value, e.g. "Adoption rate: 70%".
        /// </summary>
        /// <param name="caption">Short label. Keep it brief; it shares a row with the value.</param>
        /// <param name="format">
        /// Formats the value for display, e.g. <c>v => v + "%"</c>.
        /// </param>
        internal static void AddSlider(
            UIHelperBase helper,
            string caption,
            float min,
            float max,
            float step,
            float initial,
            Func<float, string> format,
            OnValueChanged onChange)
        {
            UILabel label = null;

            OnValueChanged handler = value =>
            {
                if (label != null)
                {
                    label.text = caption + ": " + format(value);
                }

                onChange(value);
            };

            // The caption passed to AddSlider is replaced immediately below, but it must be
            // non-empty or UIHelper refuses to build the control at all.
            object created = helper.AddSlider(caption, min, max, step, initial, handler);

            UISlider slider = created as UISlider;
            if (slider == null)
            {
                Log.Warn("Options slider '" + caption + "' was not created.");
                return;
            }

            label = FindLabel(slider);
            if (label != null)
            {
                label.text = caption + ": " + format(initial);

                // Stop long captions wrapping onto the slider beneath them.
                label.autoSize = false;
                label.wordWrap = false;
                label.width = Math.Max(label.width, 420f);
            }

            helper.AddSpace(RowSpacing);
        }

        private static UILabel FindLabel(UISlider slider)
        {
            try
            {
                UIComponent parent = slider.parent;
                return parent == null ? null : parent.Find<UILabel>("Label");
            }
            catch (Exception e)
            {
                // Non-fatal: we simply lose the value readout for this row.
                Log.Exception("Could not locate the label for an options slider.", e);
                return null;
            }
        }

        internal static string Percent(float value)
        {
            return Math.Round(value) + "%";
        }

        internal static string Whole(float value)
        {
            return Math.Round(value).ToString();
        }

        internal static string Multiplier(float value)
        {
            return value.ToString("0.0") + "x";
        }

        internal static string Megabits(float value)
        {
            return Math.Round(value) + " Mbps";
        }

        internal static string Dbm(float value)
        {
            return Math.Round(value) + " dBm";
        }
    }
}
