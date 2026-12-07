using Cirrus.DesktopLyrics.Utils;
using Microsoft.Graphics.Canvas;
using Windows.UI;
using Windows.UI.Composition;

namespace Cirrus.DesktopLyrics.BackgroundHelpers;

internal sealed class CompositionSurfaceLoader
{
    private readonly CanvasSwapChain _swapChain;

    public ICompositionSurface Surface { get; }

    private CompositionSurfaceLoader(Uri uri)
    {
        var device = CanvasDevice.GetSharedDevice(forceSoftwareRenderer: true);
        _swapChain = new CanvasSwapChain(device, 256, 256, 96);
        Surface = CompositionInterop.CreateCompositionSurface(WindowsCompositionHelper.Compositor, _swapChain);

        WindowsCompositionHelper.DispatcherQueue.TryEnqueue(Windows.System.DispatcherQueuePriority.Low, async () =>
        {
            try
            {
                using var bitmap = await CanvasBitmap.LoadAsync(device, uri);
                using (var drawingSession = _swapChain.CreateDrawingSession(Color.FromArgb(0, 0, 0, 0)))
                {
                    drawingSession.DrawImage(bitmap);
                }
                _swapChain.Present();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        });
    }

    public static CompositionSurfaceLoader StartLoadFromUri(Uri uri) => new(uri);
}
