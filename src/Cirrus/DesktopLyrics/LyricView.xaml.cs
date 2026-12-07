using System.ComponentModel;
using System.Runtime.InteropServices;
using Cirrus.Base.Services;
using Cirrus.DesktopLyrics.Controls;
using Cirrus.Interops;
using Cirrus.LiveModels;
using Cirrus.Models.Business.Playback;
using Cirrus.Playback.EventArgs;
using Cirrus.Playback.Extensions;
using Cirrus.Playback.Primitives;
using Cirrus.Services;
using Cirrus.Views;
using CommunityToolkit.WinUI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using WinUIEx;

namespace Cirrus.DesktopLyrics;

internal sealed partial class LyricView : WindowEx
{
    private readonly PlaybackServiceBridge _playback = PlaybackServiceBridge.Current;
    private readonly IPlaybackService<ulong> _playbackService = ServicesProvider.GetService<IPlaybackService<ulong>>()!;
    private readonly DesktopLyricsPreferences _preferences;
    private readonly WindowAcrylicController _acrylicController;
    private bool _playerTranslationVisible;
    private bool _closed;
    private Pointer? _dragPointer;
    private DragResizeEdge? _dragEdge;
    private PointInt32 _dragStart;
    private RectInt32 _dragBounds;

    internal bool IsLocked { get; private set; }

    internal bool IsTranslationVisible
    {
        set
        {
            _playerTranslationVisible = value;
            UpdateTranslation();
        }
    }

    public LyricView(DesktopLyricsPreferences preferences)
    {
        _preferences = preferences;
        InitializeComponent();
        Title = "Views/SettingsView/Interaction/DesktopLyrics/Header".GetLocalized()!;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
        }
        IsMaximizable = false;
        IsMinimizable = false;
        IsResizable = false;
        IsShownInSwitchers = false;
        IsAlwaysOnTop = true;
        this.SetWindowStyle((this.GetWindowStyle() & ~(WindowStyle.OverlappedWindow | WindowStyle.Border))
                            | WindowStyle.Popup);
        this.SetExtendedWindowStyle((this.GetExtendedWindowStyle()
                                    & ~(ExtendedWindowStyle.AppWindow | ExtendedWindowStyle.WindowEdge | ExtendedWindowStyle.ClientEdge))
                                    | ExtendedWindowStyle.ToolWindow | ExtendedWindowStyle.NoActivate);
        SystemBackdrop = new TransparentTintBackdrop();
        WindowingInterop.DwmSetWindowAttribute(this.GetWindowHandle(), 33u, 1u, sizeof(uint));
        _acrylicController = (WindowAcrylicController)LayoutRoot.Resources["AcrylicController"];
        _acrylicController.PlacementTarget = ContentRoot;
        _acrylicController.Window = this;
        PersistenceId = nameof(LyricView);
        MinWidth = 360;
        MinHeight = 100;
        ResetWindowBounds();

        InitBorderAndTitleOpacityAnimation();
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _acrylicController.Visible = true;
            LayoutRoot.Opacity = 1;
        });

        _playback.PropertyChanged += Playback_PropertyChanged;
        _playback.PlaybackPositionChanged += Playback_PositionChanged;
        Closed += LyricView_Closed;

        IsTranslationVisible = UserPreferenceService.GetService()!.Appearance.IsLyricsTranslationVisible;
        UpdatePlaybackControls();
        UpdatePosition();
    }

    public void ShowLyrics()
    {
        ApplySettings();
        _ = RefreshLyricsAsync(_playback.CurrentTrack);
    }

    internal void ApplySettings()
    {
        LyricControl.LineMode = _preferences.SecondRow == SecondRowType.Collapsed
            ? LyricControlLineMode.SingleLine : LyricControlLineMode.DoubleLine;
        LyricControl.ProgressAnimationMode = _preferences.KaraokeEnabled
            ? LyricControlProgressAnimationMode.Karaoke : LyricControlProgressAnimationMode.Disabled;
        UpdateTranslation();
        UpdateVisibility();
    }

    internal void ResetWindowBounds()
    {
        Width = 500;
        Height = 150;
        var area = DisplayArea.GetFromWindowId(MainWindow.Current!.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var size = AppWindow.Size;
        AppWindow.Move(new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + area.Height - size.Height - 20));
    }

    private void UpdateTranslation() => LyricControl.IsLyricTranslateEnabled =
        _playerTranslationVisible && _preferences.SecondRow == SecondRowType.TranslationOrNextLyric;

    private void UpdateVisibility()
    {
        var visible = !_preferences.HideOnPaused || _playback.IsPlaying;
        if (AppWindow.IsVisible == visible) return;

        if (visible)
        {
            AppWindow.Show(activateWindow: false);
        }
        else
        {
            SetHoverVisible(false);
            AppWindow.Hide();
        }
    }

    private void LyricView_Closed(object sender, WindowEventArgs args)
    {
        _closed = true;
        _playback.PropertyChanged -= Playback_PropertyChanged;
        _playback.PlaybackPositionChanged -= Playback_PositionChanged;
        _acrylicController.Window = null;
        LyricControl.ReleaseResources();
    }

    private void Playback_PropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        switch (args.PropertyName)
        {
            case nameof(PlaybackServiceBridge.CurrentTrack):
                _ = RefreshLyricsAsync(_playback.CurrentTrack);
                break;
            case nameof(PlaybackServiceBridge.IsPlaying):
                UpdatePlaybackControls();
                UpdateVisibility();
                break;
            case nameof(PlaybackServiceBridge.IsControlAvailable):
            case nameof(PlaybackServiceBridge.IsPreviousAvailable):
            case nameof(PlaybackServiceBridge.IsNextAvailable):
                UpdatePlaybackControls();
                break;
        }
    }

    private void Playback_PositionChanged(object? sender, PlaybackPositionChangedEventArgs args) => UpdatePosition();

    private void UpdatePosition()
    {
        var (position, duration) = _playbackService.PlaybackPosition ?? (TimeSpan.Zero, TimeSpan.Zero);
        LyricControl.MediaDuration = duration;
        LyricControl.Position = position;
    }

    private void UpdatePlaybackControls()
    {
        LyricControl.Paused = !_playback.IsPlaying;
        PlayPauseIcon.Glyph = _playback.IsPlaying ? "\uE103" : "\uE102";
        PlayPauseButton.IsEnabled = _playback.IsControlAvailable;
        PreviousButton.IsEnabled = _playback.IsPreviousAvailable;
        NextButton.IsEnabled = _playback.IsNextAvailable;
    }

    private async Task RefreshLyricsAsync(IAudioTrack<ulong>? track)
    {
        var title = track?.Title ?? "DesktopLyrics/NothingPlaying".GetLocalized()!;
        var artists = track?.DisplayArtist ?? string.Empty;
        TrackTitle.Text = title;
        LyricControl.SetLyrics(null, title, artists);
        UpdatePosition();
        if (track is null) return;

        var lyrics = await TrackLyricsService.GetLyricsAsync(track, saveToCache: false);
        if (!_closed && ReferenceEquals(track, _playback.CurrentTrack))
        {
            LyricControl.SetLyrics(lyrics, title, artists);
        }
    }

    internal void SetLocked(bool locked)
    {
        IsLocked = locked;
        this.ToggleExtendedWindowStyle(locked, ExtendedWindowStyle.Layered | ExtendedWindowStyle.Transparent);
        if (locked) SetHoverVisible(false);
    }

    private void SetHoverVisible(bool visible)
    {
        visible &= !IsLocked;
        _acrylicController.VisualOpacity = NonContentPanel.Opacity = visible ? 1 : 0;
        NonContentPanel.IsHitTestVisible = visible;
        LyricControl.ClipToPadding = visible;
    }

    private void LayoutRoot_PointerEntered(object sender, PointerRoutedEventArgs args) => SetHoverVisible(true);

    private void LayoutRoot_PointerExited(object sender, PointerRoutedEventArgs args)
    {
        if (_dragPointer is null) SetHoverVisible(false);
    }

    private void ContentRoot_PointerPressed(object sender, PointerRoutedEventArgs args) => BeginDrag(args, null);

    private void ResizePanel_DraggerPointerPressed(ResizePanel sender, ResizePanelDraggerPressedEventArgs args) =>
        BeginDrag(args.PointerEventArgs, args.Edge);

    private void BeginDrag(PointerRoutedEventArgs args, DragResizeEdge? edge)
    {
        var point = args.GetCurrentPoint(LayoutRoot);
        if (!point.Properties.IsPrimary || !point.Properties.IsLeftButtonPressed || !LayoutRoot.CapturePointer(args.Pointer))
        {
            return;
        }

        _dragPointer = args.Pointer;
        _dragEdge = edge;
        _dragStart = GetScreenPosition(args);
        var position = AppWindow.Position;
        var size = AppWindow.Size;
        _dragBounds = new RectInt32(position.X, position.Y, size.Width, size.Height);
        args.Handled = true;
    }

    private void LayoutRoot_PointerMoved(object sender, PointerRoutedEventArgs args)
    {
        if (args.Pointer.PointerId != _dragPointer?.PointerId) return;

        var point = GetScreenPosition(args);
        var dx = point.X - _dragStart.X;
        var dy = point.Y - _dragStart.Y;
        var bounds = _dragBounds;
        if (_dragEdge is null)
        {
            AppWindow.Move(new PointInt32(bounds.X + dx, bounds.Y + dy));
            return;
        }

        var scale = LayoutRoot.XamlRoot.RasterizationScale;
        var minWidth = (int)Math.Ceiling(MinWidth * scale);
        var minHeight = (int)Math.Ceiling(MinHeight * scale);

        if (_dragEdge is DragResizeEdge.Left or DragResizeEdge.TopLeft or DragResizeEdge.BottomLeft)
        {
            dx = Math.Min(dx, bounds.Width - minWidth);
            bounds.X += dx;
            bounds.Width -= dx;
        }
        if (_dragEdge is DragResizeEdge.Right or DragResizeEdge.TopRight or DragResizeEdge.BottomRight)
            bounds.Width = Math.Max(bounds.Width + dx, minWidth);
        if (_dragEdge is DragResizeEdge.Top or DragResizeEdge.TopLeft or DragResizeEdge.TopRight)
        {
            dy = Math.Min(dy, bounds.Height - minHeight);
            bounds.Y += dy;
            bounds.Height -= dy;
        }
        if (_dragEdge is DragResizeEdge.Bottom or DragResizeEdge.BottomLeft or DragResizeEdge.BottomRight)
            bounds.Height = Math.Max(bounds.Height + dy, minHeight);

        AppWindow.MoveAndResize(bounds);
    }

    private void LayoutRoot_PointerReleased(object sender, PointerRoutedEventArgs args)
    {
        if (args.Pointer.PointerId == _dragPointer?.PointerId)
            LayoutRoot.ReleasePointerCapture(args.Pointer);
    }

    private void LayoutRoot_PointerCaptureLost(object sender, PointerRoutedEventArgs args)
    {
        if (args.Pointer.PointerId != _dragPointer?.PointerId) return;
        _dragPointer = null;
        var point = GetScreenPosition(args);
        var position = AppWindow.Position;
        var size = AppWindow.Size;
        SetHoverVisible(point.X >= position.X && point.X < position.X + size.Width
                     && point.Y >= position.Y && point.Y < position.Y + size.Height);
    }

    private PointInt32 GetScreenPosition(PointerRoutedEventArgs args)
    {
        if (args.Pointer.PointerDeviceType == PointerDeviceType.Mouse && GetCursorPos(out var cursor))
            return cursor;

        var point = args.GetCurrentPoint(LayoutRoot).Position;
        var scale = LayoutRoot.XamlRoot.RasterizationScale;
        var position = AppWindow.Position;
        return new PointInt32(position.X + (int)(point.X * scale), position.Y + (int)(point.Y * scale));
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out PointInt32 point);

    private async void PreviousButton_Click(object sender, RoutedEventArgs args) => await _playbackService.TryPreviousAsync();

    private async void PlayPauseButton_Click(object sender, RoutedEventArgs args) => await _playbackService.PlayPauseAsync();

    private async void NextButton_Click(object sender, RoutedEventArgs args) => await _playbackService.TryNextAsync();

    private void LockButton_Click(object sender, RoutedEventArgs args) => MainWindow.Current!.SetDesktopLyricsLocked(true);

    private void SettingsButton_Click(object sender, RoutedEventArgs args) => MainWindow.Current!.ShowDesktopLyricsSettings();

    private void HideButton_Click(object sender, RoutedEventArgs args) => Close();

    private void InitBorderAndTitleOpacityAnimation()
    {
        var scaleAnimationSize = "32f";
        var visual = ElementCompositionPreview.GetElementVisual(NonContentPanel);
        var compositor = visual.Compositor;
        var animations = compositor.CreateImplicitAnimationCollection();

        var animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertExpressionKeyFrame(1, "this.FinalValue");
        animation.Duration = WindowAcrylicContext.opacityAnimationDuration;
        animation.Target = "Opacity";
        animations[animation.Target] = animation;
        visual.ImplicitAnimations = animations;

        var centerPointBind = compositor.CreateExpressionAnimation("Vector3(this.Target.Size.X / 2, this.Target.Size.Y / 2, 0)");
        visual.StartAnimation("CenterPoint", centerPointBind);

        var scaleBind = compositor.CreateExpressionAnimation($"Vector3(({scaleAnimationSize} / this.Target.Size.X) * (1 - this.Target.Opacity) + 1, ({scaleAnimationSize} / this.Target.Size.Y) * (1 - this.Target.Opacity) + 1, 1)");
        visual.StartAnimation("Scale", scaleBind);
    }
}
