using System;
using System.Collections.Generic;
using System.Globalization;
using Metrolist.Plugins;

namespace CustomWallpaperPlugin
{
    public sealed class CustomWallpaperProvider : IThemePlugin
    {
        static readonly string[] OpacityOptions = new string[]
        {
            "10%", "15%", "20%", "25%", "35%", "45%", "60%", "75%"
        };

        static readonly string[] BlurOptions = new string[]
        {
            "None", "Subtle", "Medium", "Strong"
        };

        IPluginHost host;

        public int ApiVersion { get { return 1; } }
        public string Id { get { return "custom-wallpaper"; } }
        public string Name { get { return "Custom Wallpaper"; } }
        public string Version { get { return "1.0.0"; } }
        public string Author { get { return "zerocritdamage"; } }
        public string Description { get { return "Display a blurred or dimmed custom image wallpaper behind the app UI"; } }

        public IList<PluginSettingField> GetSettingsSchema()
        {
            return new List<PluginSettingField>
            {
                new PluginSettingField
                {
                    Key = "imagePath",
                    Label = "Wallpaper image",
                    Description = "Choose a PNG, JPG, or BMP image from your PC",
                    Kind = PluginSettingKind.File,
                    DefaultValue = "",
                    FileFilter = "Image files (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files (*.*)|*.*"
                },
                new PluginSettingField
                {
                    Key = "opacity",
                    Label = "Wallpaper visibility",
                    Description = "Controls how strongly the wallpaper shows through the theme background",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = "25%",
                    Options = OpacityOptions
                },
                new PluginSettingField
                {
                    Key = "blur",
                    Label = "Blur strength",
                    Description = "Softens the wallpaper so text and cards stay easy to read",
                    Kind = PluginSettingKind.Choice,
                    DefaultValue = "Medium",
                    Options = BlurOptions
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

        static float ParseOpacity(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0.25f;
            string s = raw.Trim().TrimEnd('%').Trim();
            float pct;
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out pct) && pct >= 5f && pct <= 85f)
                return pct / 100f;
            return 0.25f;
        }

        static int ParseBlur(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 2;
            string s = raw.Trim();
            if (string.Equals(s, "None", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(s, "Subtle", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(s, "Strong", StringComparison.OrdinalIgnoreCase)) return 4;
            return 2;
        }

        public PluginThemeOverrides GetThemeOverrides()
        {
            if (host == null) return new PluginThemeOverrides();
            string path = (host.GetSetting("imagePath", "") ?? "").Trim();
            return new PluginThemeOverrides
            {
                BackgroundImagePath = path,
                BackgroundOpacity = ParseOpacity(host.GetSetting("opacity", "25%")),
                BackgroundBlur = ParseBlur(host.GetSetting("blur", "Medium"))
            };
        }
    }
}
