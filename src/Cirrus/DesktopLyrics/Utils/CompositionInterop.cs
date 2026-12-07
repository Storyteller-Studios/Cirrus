using System;
using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;
using WinRT.Interop;

namespace Cirrus.DesktopLyrics.Utils;

internal static class CompositionInterop
{
    private static readonly Guid CompositorDesktopInteropId = new("29E691FA-4567-4DCA-B319-D0F207EB6807");
    private static readonly Guid CompositorInteropId = new("25297D5C-3AD4-4C9C-B5CF-E36A38512330");
    private static readonly Guid CanvasResourceWrapperId = new("5F10688D-EA55-4D55-A3B0-4DDB55C0C20A");
    private static readonly Guid DxgiSwapChainId = new("790A45F7-0D42-4876-983A-0A55CFE6F4AA");

    internal static DesktopWindowTarget CreateDesktopWindowTarget(Compositor compositor, nint windowHandle)
    {
        using var interop = ((IWinRTObject)compositor).NativeObject.As<IUnknownVftbl>(CompositorDesktopInteropId);
        var createTarget = GetMethod<CreateWindowTarget>(interop.ThisPtr, 3);
        Marshal.ThrowExceptionForHR(createTarget(interop.ThisPtr, windowHandle, 0, out var target));
        try
        {
            return DesktopWindowTarget.FromAbi(target);
        }
        finally
        {
            Marshal.Release(target);
        }
    }

    internal static ICompositionSurface CreateCompositionSurface(Compositor compositor, CanvasSwapChain swapChain)
    {
        using var nativeWrapper = ((IWinRTObject)swapChain).NativeObject.As<IUnknownVftbl>(CanvasResourceWrapperId);
        var getResource = GetMethod<GetNativeResource>(nativeWrapper.ThisPtr, 3);
        Marshal.ThrowExceptionForHR(getResource(nativeWrapper.ThisPtr, 0, 96, in DxgiSwapChainId, out var resource));
        try
        {
            using var interop = ((IWinRTObject)compositor).NativeObject.As<IUnknownVftbl>(CompositorInteropId);
            var createSurface = GetMethod<CreateSurfaceForSwapChain>(interop.ThisPtr, 4);
            Marshal.ThrowExceptionForHR(createSurface(interop.ThisPtr, resource, out var surface));
            try
            {
                return MarshalInterface<ICompositionSurface>.FromAbi(surface);
            }
            finally
            {
                Marshal.Release(surface);
            }
        }
        finally
        {
            Marshal.Release(resource);
        }
    }

    private static T GetMethod<T>(nint instance, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateWindowTarget(nint instance, nint hwnd, int isTopmost, out nint target);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetNativeResource(nint instance, nint device, float dpi, in Guid iid, out nint resource);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateSurfaceForSwapChain(nint instance, nint swapChain, out nint surface);
}
