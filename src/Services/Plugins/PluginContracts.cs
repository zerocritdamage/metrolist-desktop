using System;
using System.Collections.Generic;

namespace Metrolist.Plugins
{
    public enum PluginSettingKind
    {
        Text = 0,
        Secret = 1,
        Bool = 2,
        Choice = 3,
        File = 4
    }

    public sealed class PluginSettingField
    {
        public string Key = "";
        public string Label = "";
        public string Description = "";
        public PluginSettingKind Kind = PluginSettingKind.Text;
        public string DefaultValue = "";
        public string[] Options;
        public string FileFilter = "";
    }

    public sealed class PluginThemeOverrides
    {
        public string FontFamily = "";
        public float FontScale = 1.0f;
        public string BackgroundImagePath = "";
        public float BackgroundOpacity = 0.25f;
        public int BackgroundBlur = 2;
    }

    public enum PluginSearchItemKind
    {
        Track = 0,
        Album = 2,
        Artist = 3,
        Playlist = 4
    }

    public sealed class PluginSearchItem
    {
        public PluginSearchItemKind Kind = PluginSearchItemKind.Track;
        public string Id = "";
        public string Title = "";
        public string Artist = "";
        public string Album = "";
        public string Subtitle = "";
        public string ThumbUrl = "";
        public string SourceUrl = "";
        public int DurationSeconds = 0;
        public int Year = 0;
        public bool Explicit = false;
    }

    public sealed class PluginSearchSection
    {
        public string Title = "";
        public List<PluginSearchItem> Items = new List<PluginSearchItem>();
    }

    public sealed class PluginSearchResult
    {
        public List<PluginSearchSection> Sections = new List<PluginSearchSection>();
        public string Error = "";
    }

    public interface IPluginHost
    {
        int HostApiVersion { get; }
        string AppVersion { get; }
        string GetSetting(string key, string defaultValue);
        void SetSetting(string key, string value, bool isSecret);
        string HttpGet(string url, IDictionary<string, string> headers, out int statusCode);
        string HttpPostForm(string url, string formBody, IDictionary<string, string> headers, out int statusCode);
    }

    public interface IMetrolistPlugin
    {
        int ApiVersion { get; }
        string Id { get; }
        string Name { get; }
        string Version { get; }
        string Author { get; }
        string Description { get; }
        IList<PluginSettingField> GetSettingsSchema();
        void Initialize(IPluginHost host);
        void Shutdown();
    }

    public interface IThemePlugin : IMetrolistPlugin
    {
        PluginThemeOverrides GetThemeOverrides();
    }

    public interface ISearchProviderPlugin : IMetrolistPlugin
    {
        string SearchTabLabel { get; }
        string SearchPlaceholder { get; }
        bool CanHandleUrl(string input);
        PluginSearchResult Search(string query);
        PluginSearchResult ResolveUrl(string url);
        List<PluginSearchItem> GetCollectionTracks(PluginSearchItem collection);
    }
}
