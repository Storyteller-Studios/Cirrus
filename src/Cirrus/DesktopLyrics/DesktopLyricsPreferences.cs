using Cirrus.Base.Services;
using Cirrus.Base.Services.Abstract;

namespace Cirrus.DesktopLyrics;

internal sealed class DesktopLyricsPreferences
{
    private readonly IPreferenceAccessService _preferences = ServicesProvider.GetService<IPreferenceAccessService>()!;

    public SecondRowType SecondRow
    {
        get => (SecondRowType)Get(nameof(SecondRow), (int)SecondRowType.TranslationOrNextLyric);
        set => Set(nameof(SecondRow), (int)value);
    }

    public bool KaraokeEnabled
    {
        get => Get(nameof(KaraokeEnabled), true);
        set => Set(nameof(KaraokeEnabled), value);
    }

    public bool HideOnPaused
    {
        get => Get(nameof(HideOnPaused), false);
        set => Set(nameof(HideOnPaused), value);
    }

    private T Get<T>(string name, T fallback) where T : struct =>
        _preferences.TryGetValue<T>($"DesktopLyrics/{name}", out var value) ? value : fallback;

    private void Set<T>(string name, T value) where T : struct => _preferences.SetValue($"DesktopLyrics/{name}", value);
}

internal enum SecondRowType
{
    Collapsed,
    TranslationOrNextLyric,
    NextLyricOnly
}
