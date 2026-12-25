using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    LoadedPluginInfo FindPluginById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        List<LoadedPluginInfo> snap = PluginManager.GetDiscoveredPluginsSnapshot();
        for (int i = 0; i < snap.Count; i++)
        {
            if (string.Equals(snap[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return snap[i];
        }
        return null;
    }

    void OpenPluginSettingsPage(LoadedPluginInfo plugin)
    {
        if (plugin == null) return;
        activePluginSettingsId = plugin.Id ?? "";
        OpenSettingsSub(SettingsSub.PluginDetail);
    }

    System.Windows.Forms.Timer EnsurePluginApplyDebounceTimer()
    {
        if (pluginApplyDebounceTimer == null)
        {
            pluginApplyDebounceTimer = new System.Windows.Forms.Timer();
            pluginApplyDebounceTimer.Interval = 100;
            pluginApplyDebounceTimer.Tick += delegate { FlushDebouncedPluginToggles(); };
        }
        return pluginApplyDebounceTimer;
    }

    void SchedulePluginMasterToggle(bool enabled)
    {
        if (pluginApplyBusy) return;
        pendingPluginsMasterEnabled = enabled;
        System.Windows.Forms.Timer t = EnsurePluginApplyDebounceTimer();
        t.Stop();
        t.Start();
    }

    void SchedulePluginEnabledToggle(string pluginId, bool enabled, bool returnToListOnDisable)
    {
        if (pluginApplyBusy || string.IsNullOrEmpty(pluginId)) return;
        pendingPluginEnabledChanges[pluginId] = enabled;
        if (returnToListOnDisable) pendingPluginDisableReturnId = enabled ? "" : pluginId;
        System.Windows.Forms.Timer t = EnsurePluginApplyDebounceTimer();
        t.Stop();
        t.Start();
    }

    void FlushDebouncedPluginToggles()
    {
        if (pluginApplyDebounceTimer != null) pluginApplyDebounceTimer.Stop();
        if (IsDisposed || pluginApplyBusy) return;

        bool anyChange = pendingPluginsMasterEnabled.HasValue && pendingPluginsMasterEnabled.Value != PluginManager.PluginsEnabled;
        if (!anyChange && pendingPluginEnabledChanges.Count > 0)
        {
            foreach (KeyValuePair<string, bool> kv in pendingPluginEnabledChanges)
            {
                LoadedPluginInfo p = FindPluginById(kv.Key);
                if (p != null && p.Enabled != kv.Value) { anyChange = true; break; }
            }
        }
        if (!anyChange)
        {
            pendingPluginsMasterEnabled = null;
            pendingPluginEnabledChanges.Clear();
            pendingPluginDisableReturnId = "";
            RefreshSettings();
            return;
        }
        RunPluginApplyAsync(null, null);
    }

    void RunPluginApplyAsync(Action backgroundWork, Action onUiAfterHydrate)
    {
        if (pluginApplyBusy) return;
        if (pluginApplyDebounceTimer != null) pluginApplyDebounceTimer.Stop();
        bool? pendingMaster = pendingPluginsMasterEnabled;
        pendingPluginsMasterEnabled = null;
        Dictionary<string, bool> pendingChanges = pendingPluginEnabledChanges.Count > 0
            ? new Dictionary<string, bool>(pendingPluginEnabledChanges, StringComparer.OrdinalIgnoreCase)
            : null;
        pendingPluginEnabledChanges.Clear();
        string pendingReturnId = pendingPluginDisableReturnId;
        pendingPluginDisableReturnId = "";
        string appDir = AppDir();

        pluginApplyBusy = true;
        int hostW = Math.Max(1, ClientSize.Width);
        int hostH = Math.Max(1, ClientSize.Height);
        PluginApplyOverlay overlay = EnsurePluginApplyOverlay();
        overlay.ShowApplying(this);

        ThreadPool.QueueUserWorkItem(delegate
        {
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (pendingMaster.HasValue && pendingMaster.Value != PluginManager.PluginsEnabled)
                {
                    PluginManager.PluginsEnabled = pendingMaster.Value;
                    if (!pendingMaster.Value) PluginManager.UnloadAll();
                    PluginManager.Reload(appDir);
                }
                if (pendingChanges != null && PluginManager.PluginsEnabled)
                {
                    foreach (KeyValuePair<string, bool> kv in pendingChanges)
                        PluginManager.SetPluginEnabled(kv.Key, kv.Value, appDir);
                }
                if (backgroundWork != null) backgroundWork();
            }
            catch { }

            string fam = "";
            float sc = 1.0f;
            string bgPath = "";
            float bgOp = 0.25f;
            int bgBlur = 2;
            Bitmap preparedBg = null;
            try
            {
                Metrolist.Plugins.PluginThemeOverrides ov = PluginManager.GetActiveThemeOverrides();
                if (ov != null)
                {
                    fam = ov.FontFamily ?? "";
                    sc = ov.FontScale > 0.1f ? ov.FontScale : 1.0f;
                    bgPath = ov.BackgroundImagePath ?? "";
                    bgOp = ov.BackgroundOpacity;
                    bgBlur = ov.BackgroundBlur;
                }
                if (!string.IsNullOrEmpty(bgPath))
                    preparedBg = Theme.BuildCustomBgBitmapOffThread(bgPath, bgBlur, hostW, hostH);
            }
            catch
            {
                if (preparedBg != null) { try { preparedBg.Dispose(); } catch { } preparedBg = null; }
            }

            int rem = 260 - (int)sw.ElapsedMilliseconds;
            if (rem > 0) Thread.Sleep(rem);

            Bitmap capBg = preparedBg;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed)
                    {
                        if (capBg != null) { try { capBg.Dispose(); } catch { } }
                        pluginApplyBusy = false;
                        return;
                    }
                    overlay.EnsureOpaqueBeforeMutate();
                    bool fontChanged = Theme.SetCustomFont(fam, sc);
                    bool bgChanged = Theme.SetCustomBackground(bgPath, bgOp, bgBlur, capBg);
                    if (searchFilterChip >= GetSearchFilterLabels().Length)
                        searchFilterChip = 0;
                    bool shouldSaveSettings = pendingMaster.HasValue || pendingChanges != null;
                    if (pendingMaster.HasValue && !pendingMaster.Value)
                    {
                        activePluginSearchProvider = null;
                        pluginSearchSections.Clear();
                    }
                    if (onUiAfterHydrate != null)
                    {
                        onUiAfterHydrate();
                    }
                    else if (!string.IsNullOrEmpty(pendingReturnId) && view == ViewKind.Settings && settingsSub == SettingsSub.PluginDetail &&
                             string.Equals(activePluginSettingsId, pendingReturnId, StringComparison.OrdinalIgnoreCase))
                    {
                        OpenSettingsSub(SettingsSub.Plugins);
                    }
                    else
                    {
                        RefreshSettings();
                    }
                    HydratePluginThemeUi(fontChanged, bgChanged);
                    // Yield one frame so the spinner steps cleanly before offscreen host capture & settings save.
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) { pluginApplyBusy = false; return; }
                        overlay.FinishAndClose(this, delegate
                        {
                            pluginApplyBusy = false;
                            if (shouldSaveSettings && !IsDisposed) SaveSettings();
                        });
                    }));
                }));
            }
            catch
            {
                if (capBg != null) { try { capBg.Dispose(); } catch { } }
                pluginApplyBusy = false;
            }
        });
    }

    List<SItem> BuildPluginsSettingsItems(SettingsSub targetSub)
    {
        List<SItem> l = new List<SItem>();
        string appDir = AppDir();
        if (targetSub == SettingsSub.Plugins)
        {
            l.Add(SecItem("Plugin Host"));
            l.Add(SwItem("discover_tune", "Enable plugins",
                "Load external .dll plugins from the plugins folder (only enable plugins you trust)", PluginManager.PluginsEnabled,
                delegate(bool v) { SchedulePluginMasterToggle(v); }));
            string userPluginsDir = PluginManager.UserPluginsDir(appDir);
            l.Add(BtnItem("storage", "Open plugins folder", userPluginsDir, "Open",
                delegate
                {
                    try
                    {
                        Directory.CreateDirectory(userPluginsDir);
                        System.Diagnostics.Process.Start("explorer.exe", userPluginsDir);
                    }
                    catch { }
                }, false));
            l.Add(BtnItem("refresh", "Reload plugins", "Rescan portable and user plugins folders", "Reload",
                delegate
                {
                    RunPluginApplyAsync(delegate
                    {
                        PluginManager.Reload(appDir);
                    }, delegate
                    {
                        RefreshSettings();
                    });
                }, false));
            l.Add(BtnItem("language", "Plugin developer guide", "How to install or create your own plugins on GitHub", "Guide",
                delegate { try { System.Diagnostics.Process.Start("https://github.com/" + BuildInfo.GitHubRepo + "/tree/main/plugins"); } catch { } }, false));

            l.Add(SecItem("Installed Plugins"));
            List<LoadedPluginInfo> installed = PluginManager.GetDiscoveredPluginsSnapshot();
            if (installed.Count == 0)
            {
                l.Add(StatItem("info", "No plugins installed",
                    "Place plugin folders containing plugin.json in the plugins folder", "0", false, false));
                return l;
            }
            for (int pi = 0; pi < installed.Count; pi++)
            {
                LoadedPluginInfo p = installed[pi];
                string pTitle = p.Name + (string.IsNullOrEmpty(p.Version) ? "" : (" v" + p.Version));
                string pSub;
                if (!string.IsNullOrEmpty(p.ManifestError))
                    pSub = "Error: " + p.ManifestError;
                else if (!string.IsNullOrEmpty(p.RuntimeError))
                    pSub = "Failed to load: " + p.RuntimeError;
                else if (!PluginManager.PluginsEnabled)
                    pSub = "Enable plugins above to activate" + (string.IsNullOrEmpty(p.Description) ? "" : (" \u2022 " + p.Description));
                else
                    pSub = (string.IsNullOrEmpty(p.Description) ? "Plugin loaded" : p.Description) +
                           (string.IsNullOrEmpty(p.Author) ? "" : (" \u2022 " + p.Author));

                string capId = p.Id;
                SItem toggleItem = SwItem("discover_tune", pTitle, pSub,
                    p.Enabled && PluginManager.PluginsEnabled,
                    delegate(bool v) { SchedulePluginEnabledToggle(capId, v, false); });
                toggleItem.Disabled = !PluginManager.PluginsEnabled || !string.IsNullOrEmpty(p.ManifestError);
                if (p.IsLoaded && p.SettingsSchema != null && p.SettingsSchema.Count > 0)
                {
                    LoadedPluginInfo capPlugin = p;
                    toggleItem.Click = delegate { OpenPluginSettingsPage(capPlugin); };
                }
                l.Add(toggleItem);
            }
            return l;
        }

        LoadedPluginInfo det = FindPluginById(activePluginSettingsId);
        if (det == null)
        {
            l.Add(SecItem("Plugin"));
            l.Add(StatItem("info", "Plugin not found", "Return to Plugins and reload", "", false, false));
            return l;
        }

        l.Add(SecItem("Overview"));
        l.Add(StatItem("discover_tune", det.Name,
            string.IsNullOrEmpty(det.Description) ? "External plugin" : det.Description,
            string.IsNullOrEmpty(det.Version) ? "" : ("v" + det.Version), false, true));
        string detId = det.Id;
        l.Add(SwItem("discover_tune", "Enabled",
            string.IsNullOrEmpty(det.Author) ? "Toggle this plugin on or off" : ("By " + det.Author),
            det.Enabled && PluginManager.PluginsEnabled,
            delegate(bool v) { SchedulePluginEnabledToggle(detId, v, true); }));

        l.Add(SecItem("Settings"));
        IList<Metrolist.Plugins.PluginSettingField> schema = det.SettingsSchema;
        if (!det.IsLoaded || schema == null || schema.Count == 0)
        {
            l.Add(StatItem("info", "No configurable settings",
                !string.IsNullOrEmpty(det.RuntimeError) ? ("Failed to load: " + det.RuntimeError) : "Enable this plugin to edit its options", "", false, false));
            return l;
        }

        for (int fi = 0; fi < schema.Count; fi++)
        {
            Metrolist.Plugins.PluginSettingField f = schema[fi];
            if (f == null || string.IsNullOrEmpty(f.Key)) continue;
            Metrolist.Plugins.PluginSettingField capField = f;
            bool isSecret = f.Kind == Metrolist.Plugins.PluginSettingKind.Secret;
            string curVal = PluginManager.GetPluginSetting(appDir, det.Id, f.Key, f.DefaultValue ?? "", isSecret);

            if (f.Kind == Metrolist.Plugins.PluginSettingKind.Bool)
            {
                bool chk = string.Equals(curVal, "true", StringComparison.OrdinalIgnoreCase) || curVal == "1";
                l.Add(SwItem("tune", f.Label, f.Description ?? "", chk,
                    delegate(bool v)
                    {
                        RunPluginApplyAsync(delegate
                        {
                            PluginManager.SetPluginSetting(appDir, detId, capField.Key, v ? "true" : "false", false);
                        }, delegate
                        {
                            RefreshSettings();
                        });
                    }));
            }
            else if (f.Kind == Metrolist.Plugins.PluginSettingKind.Choice && f.Options != null && f.Options.Length > 0)
            {
                int selIdx = 0;
                for (int oi = 0; oi < f.Options.Length; oi++)
                {
                    if (string.Equals(f.Options[oi], curVal, StringComparison.OrdinalIgnoreCase))
                    {
                        selIdx = oi;
                        break;
                    }
                }
                l.Add(ChoiceItem("palette", f.Label, f.Options, null, selIdx,
                    delegate(int k)
                    {
                        if (k >= 0 && k < capField.Options.Length)
                        {
                            string pickedVal = capField.Options[k];
                            RunPluginApplyAsync(delegate
                            {
                                PluginManager.SetPluginSetting(appDir, detId, capField.Key, pickedVal, false);
                            }, delegate
                            {
                                RefreshSettings();
                            });
                        }
                    }));
            }
            else if (f.Kind == Metrolist.Plugins.PluginSettingKind.File)
            {
                string filePreview = string.IsNullOrEmpty(curVal) ? "No file selected" : Path.GetFileName(curVal);
                string fileSub = string.IsNullOrEmpty(f.Description)
                    ? filePreview
                    : (filePreview + " \u2022 " + f.Description);
                l.Add(BtnItem("image", f.Label, fileSub, string.IsNullOrEmpty(curVal) ? "Choose" : "Change",
                    delegate
                    {
                        using (OpenFileDialog ofd = new OpenFileDialog())
                        {
                            ofd.Title = "Select " + capField.Label;
                            ofd.Filter = !string.IsNullOrEmpty(capField.FileFilter) ? capField.FileFilter : "All files (*.*)|*.*";
                            if (!string.IsNullOrEmpty(curVal))
                            {
                                try
                                {
                                    string dir = Path.GetDirectoryName(curVal);
                                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) ofd.InitialDirectory = dir;
                                }
                                catch { }
                            }
                            if (ofd.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(ofd.FileName))
                            {
                                string chosenFile = ofd.FileName;
                                RunPluginApplyAsync(delegate
                                {
                                    PluginManager.SetPluginSetting(appDir, detId, capField.Key, chosenFile, false);
                                }, delegate
                                {
                                    RefreshSettings();
                                });
                            }
                        }
                    }, false));
                if (!string.IsNullOrEmpty(curVal))
                {
                    l.Add(BtnItem("delete", "Clear " + f.Label.ToLowerInvariant(), Path.GetFileName(curVal), "Clear",
                        delegate
                        {
                            RunPluginApplyAsync(delegate
                            {
                                PluginManager.SetPluginSetting(appDir, detId, capField.Key, "", false);
                            }, delegate
                            {
                                RefreshSettings();
                            });
                        }, true));
                }
            }
            else
            {
                string valPreview = isSecret
                    ? (string.IsNullOrEmpty(curVal) ? "Not set" : "Configured")
                    : (string.IsNullOrEmpty(curVal) ? "Not set" : curVal);
                string subText = string.IsNullOrEmpty(f.Description)
                    ? valPreview
                    : (valPreview + " \u2022 " + f.Description);
                l.Add(BtnItem(isSecret ? "security" : "edit", f.Label, subText, "Edit",
                    delegate
                    {
                        string latest = PluginManager.GetPluginSetting(appDir, detId, capField.Key, capField.DefaultValue ?? "", isSecret);
                        EnsurePluginFieldEditOverlay().ShowFieldOverlay(
                            this, capField.Label, capField.Description ?? "", latest, capField.DefaultValue ?? "", isSecret,
                            delegate(string newVal)
                            {
                                RunPluginApplyAsync(delegate
                                {
                                    PluginManager.SetPluginSetting(appDir, detId, capField.Key, newVal, isSecret);
                                }, delegate
                                {
                                    RefreshSettings();
                                });
                            });
                    }, false));
            }
        }
        return l;
    }
}
