using System;

interface IUiComponent
{
    void OnThemeChanged();
    void OnScaleChanged();
}

interface IOverlayComponent : IUiComponent
{
    bool IsOpen { get; }
    bool HandleEscape();
    void Dismiss();
}

interface IMemoryTrimmable
{
    void TrimMemory(bool aggressive);
}
