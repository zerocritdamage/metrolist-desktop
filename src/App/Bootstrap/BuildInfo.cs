static class BuildInfo
{
    public const string Publisher = "zerocritdamage";
    public const string AppVersion = "2.0.0";
    public const string GitHubRepo = "zerocritdamage/metrolist-desktop";
    public const string ReleasesPageUrl = "https://github.com/zerocritdamage/metrolist-desktop/releases";
    public const string SharedRuntimeFolderName = "Metrolist";
#if METROLIST_DEV
    public const bool IsDev = true;
    public const string AppDisplayName = "Metrolist [DEV]";
    public const string AppDataFolderName = "Metrolist-Dev";
    public const string SingleInstanceMutexName = "Local\\Metrolist_SingleInstance_Dev_v1";
    public const string ActivateEventName = "Local\\Metrolist_Activate_Dev_v1";
#else
    public const bool IsDev = false;
    public const string AppDisplayName = "Metrolist";
    public const string AppDataFolderName = "Metrolist";
    public const string SingleInstanceMutexName = "Local\\Metrolist_SingleInstance_v1";
    public const string ActivateEventName = "Local\\Metrolist_Activate_v1";
#endif
}
