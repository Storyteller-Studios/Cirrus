using Cirrus.Views;
using CommunityToolkit.WinUI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using WinUIEx;

namespace Cirrus.DesktopLyrics;

internal sealed partial class LyricSettingsWindow : WindowEx
{
    private readonly MainWindow _mainWindow;
    private readonly DesktopLyricsPreferences _preferences;

    public LyricSettingsWindow(MainWindow mainWindow, DesktopLyricsPreferences preferences)
    {
        _mainWindow = mainWindow;
        _preferences = preferences;
        InitializeComponent();

        Title = "DesktopLyricsSettings/WindowTitle".GetLocalized()!;
        AppTitleTextBlock.Text = Title;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Titlebar);
        LayoutRoot.RequestedTheme = mainWindow.CurrentTheme;
        SystemBackdrop = MicaController.IsSupported() ? new MicaBackdrop() : new DesktopAcrylicBackdrop();
        IsMaximizable = false;
        MinWidth = 480;
        MinHeight = 320;
        Width = 560;
        Height = 510;
        this.CenterOnScreen();

        RefreshWindowState();
        SecondRowComboBox.SelectedIndex = (int)_preferences.SecondRow;
        KaraokeSwitch.IsOn = _preferences.KaraokeEnabled;
        HideOnPausedSwitch.IsOn = _preferences.HideOnPaused;

        ShowLyricsSwitch.Toggled += (_, _) => _mainWindow.SetDesktopLyricsEnabled(ShowLyricsSwitch.IsOn);
        LockLyricsSwitch.Toggled += (_, _) => _mainWindow.SetDesktopLyricsLocked(LockLyricsSwitch.IsOn);
        SecondRowComboBox.SelectionChanged += (_, _) =>
        {
            _preferences.SecondRow = (SecondRowType)SecondRowComboBox.SelectedIndex;
            _mainWindow.ApplyDesktopLyricsPreferences();
        };
        KaraokeSwitch.Toggled += (_, _) =>
        {
            _preferences.KaraokeEnabled = KaraokeSwitch.IsOn;
            _mainWindow.ApplyDesktopLyricsPreferences();
        };
        HideOnPausedSwitch.Toggled += (_, _) =>
        {
            _preferences.HideOnPaused = HideOnPausedSwitch.IsOn;
            _mainWindow.ApplyDesktopLyricsPreferences();
        };
    }

    internal void RefreshWindowState()
    {
        ShowLyricsSwitch.IsOn = _mainWindow.DesktopLyricsEnabled;
        LockLyricsSwitch.IsEnabled = _mainWindow.DesktopLyricsEnabled;
        LockLyricsSwitch.IsOn = _mainWindow.DesktopLyricsLocked;
        ResetWindowButton.IsEnabled = _mainWindow.DesktopLyricsEnabled;
    }

    private void ResetWindowButton_Click(object sender, RoutedEventArgs args) =>
        _mainWindow.ResetDesktopLyricsBounds();
}
