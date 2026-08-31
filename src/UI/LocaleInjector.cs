using System;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework.Globalization;

namespace WispMod.UI
{
    /// <summary>
    /// Adds our prefab names and descriptions to the game's string table.
    /// <para>
    /// Without this, every panel shows the raw lookup — <c>BUILDING_TITLE[WISP_Tower_3]:0</c> —
    /// because <c>BuildingInfo.GetLocalizedTitle</c> resolves through
    /// <c>Locale.Get("BUILDING_TITLE", gameObject.name)</c> and there is no entry to find.
    /// </para>
    /// <para>
    /// There is no public API for adding strings, so this reflects into
    /// <c>Locale.m_LocalizedStrings</c>. That dictionary is rebuilt whenever the player
    /// changes language, hence re-injecting on <c>LocaleManager.eventLocaleChanged</c>.
    /// </para>
    /// </summary>
    internal static class LocaleInjector
    {
        private struct Entry
        {
            public string Identifier;
            public string Key;
            public string Value;
        }

        private static readonly List<Entry> Entries = new List<Entry>();

        private static bool _hooked;

        internal static void Register(string prefabName, string title, string description)
        {
            Entries.Add(new Entry
            {
                Identifier = "BUILDING_TITLE",
                Key = prefabName,
                Value = title
            });

            Entries.Add(new Entry
            {
                Identifier = "BUILDING_DESC",
                Key = prefabName,
                Value = description
            });

            Entries.Add(new Entry
            {
                Identifier = "BUILDING_SHORT_DESC",
                Key = prefabName,
                Value = description
            });
        }

        /// <summary>Registers the network's own name, which uses a different identifier.</summary>
        internal static void RegisterNet(string prefabName, string title, string description)
        {
            Entries.Add(new Entry { Identifier = "NET_TITLE", Key = prefabName, Value = title });
            Entries.Add(new Entry { Identifier = "NET_DESC", Key = prefabName, Value = description });
        }

        internal static void Apply()
        {
            if (!_hooked)
            {
                _hooked = true;
                LocaleManager.eventLocaleChanged += Inject;
            }

            Inject();
        }

        private static void Inject()
        {
            if (Entries.Count == 0)
            {
                return;
            }

            try
            {
                Dictionary<Locale.Key, string> strings = GetStringTable();
                if (strings == null)
                {
                    return;
                }

                foreach (Entry entry in Entries)
                {
                    Locale.Key key = default(Locale.Key);
                    key.m_Identifier = entry.Identifier;
                    key.m_Key = entry.Key;
                    key.m_Index = 0;

                    strings[key] = entry.Value;
                }
            }
            catch (Exception e)
            {
                // Cosmetic: a failure here means raw lookup keys on screen, nothing worse.
                Log.Exception("Failed to inject locale strings.", e);
            }
        }

        private static Dictionary<Locale.Key, string> GetStringTable()
        {
            if (!LocaleManager.exists)
            {
                return null;
            }

            FieldInfo localeField = typeof(LocaleManager).GetField(
                "m_Locale", BindingFlags.Instance | BindingFlags.NonPublic);

            if (localeField == null)
            {
                Log.Warn("LocaleManager.m_Locale not found; names will show as raw keys.");
                return null;
            }

            Locale locale = localeField.GetValue(LocaleManager.instance) as Locale;
            if (locale == null)
            {
                return null;
            }

            FieldInfo stringsField = typeof(Locale).GetField(
                "m_LocalizedStrings", BindingFlags.Instance | BindingFlags.NonPublic);

            if (stringsField == null)
            {
                Log.Warn("Locale.m_LocalizedStrings not found; names will show as raw keys.");
                return null;
            }

            return stringsField.GetValue(locale) as Dictionary<Locale.Key, string>;
        }
    }
}
