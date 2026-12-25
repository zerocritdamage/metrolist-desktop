using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using Metrolist.Plugins;

namespace CustomFontPlugin
{
    public sealed class CustomFontProvider : IThemePlugin
    {
        const string DefaultPreset = "Default (Segoe UI)";

        static readonly string[] CuratedFonts = new string[]
        {
            "Bahnschrift",
            "Calibri",
            "Cambria",
            "Cascadia Code",
            "Cascadia Mono",
            "Comic Sans MS",
            "Consolas",
            "Georgia",
            "Lucida Sans Unicode",
            "Segoe Print",
            "Tahoma",
            "Times New Roman",
            "Trebuchet MS",
            "Verdana"
        };

        static readonly string[] ScaleOptions = new string[]
        {
            "90%", "95%", "100%", "105%", "110%", "115%"
        };

        IPluginHost host;
        string[] cachedPresets;

        public int ApiVersion { get { return 1; } }
        public string Id { get { return "custom-font"; } }
        public string Name { get { return "Custom Font"; } }
        public string Version { get { return "1.0.0"; } }
        public string Author { get { return "zerocritdamage"; } }
        public string Description { get { return "Override the app UI and lyrics font family and text scale live"; } }

        string[] GetInstalledPresets()
        {
            if (cachedPresets != null) return cachedPresets;
            HashSet<string> installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                FontFamily[] all = FontFamily.Families;
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && !string.IsNullOrEmpty(all[i].Name))
                        installed.Add(all[i].Name);
                }
            }
            catch { }

            List<string> list = new List<string>();
            list.Add(DefaultPreset);
            for (int i = 0; i < CuratedFonts.Length; i++)
            {
                if (installed.Contains(CuratedFonts[i]))
                    list.Add(CuratedFonts[i]);
            }
            cachedPresets = list.ToArray();
            return cachedPresets;
        }

        public IList<PluginSettingField> GetSettingsSchema()
        {
            return new List<PluginSettingField>
            {
                new PluginSettingField
                {
                    Key = "fontPreset",
                    Label = "Font family",
                    Description = "Choose an installed Windows font",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = DefaultPreset,
                    Options = GetInstalledPresets()
                },
                new PluginSettingField
                {
                    Key = "customFontName",
                    Label = "Custom font name (optional)",
                    Description = "Type any installed Windows font name (e.g. Inter, Poppins) to override the preset above",
                    Kind = PluginSettingKind.Text,
                    DefaultValue = ""
                },
                new PluginSettingField
                {
                    Key = "fontScale",
                    Label = "Text size scale",
                    Description = "Adjust UI and lyrics text size independently from window scaling",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = "100%",
                    Options = ScaleOptions
                }
            };
        }

        public void Initialize(IPluginHost pluginHost)
        {
            host = pluginHost;
        }

        public void Shutdown()
        {
            host = null;
        }

        static float ParseScalePercent(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 1.0f;
            string s = raw.Trim().TrimEnd('%').Trim();
            float pct;
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out pct) && pct >= 85f && pct <= 125f)
                return pct / 100f;
            return 1.0f;
        }

        public PluginThemeOverrides GetThemeOverrides()
        {
            if (host == null) return new PluginThemeOverrides();
            string customName = (host.GetSetting("customFontName", "") ?? "").Trim();
            string preset = (host.GetSetting("fontPreset", DefaultPreset) ?? DefaultPreset).Trim();
            string family = "";
            if (customName.Length > 0)
                family = customName;
            else if (!string.IsNullOrEmpty(preset) && !string.Equals(preset, DefaultPreset, StringComparison.OrdinalIgnoreCase))
                family = preset;

            float scale = ParseScalePercent(host.GetSetting("fontScale", "100%"));
            return new PluginThemeOverrides
            {
                FontFamily = family,
                FontScale = scale
            };
        }
    }
}
