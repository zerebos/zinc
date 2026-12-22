using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.DirectX.Direct3D11;

namespace Zinc.Terminal;

/// <summary>
/// The Direct3D device that panes with a swap chain draw with. There's one for the graphics card and one for the
/// processor (WARP), each made when it's first asked for and shared by every pane after that.
/// <para>
/// Zinc makes the device itself, instead of taking Win2D's shared one, so that it can ask the graphics driver to
/// start no worker threads of its own. A driver may otherwise start dozens of them when a device first draws text,
/// and each thread holds memory. A pane that draws into a CanvasControl still uses Win2D's shared device, which
/// Win2D makes again by itself after a loss.
/// </para>
/// Everything here runs on the UI thread.
/// </summary>
internal static partial class GraphicsDevice
{
    // The graphics card's device, then the processor's.
    private static readonly CanvasDevice?[] Devices = new CanvasDevice?[2];

    /// <summary>
    /// The device to draw with. It's made now when there is none yet, or when the one from before was lost. A lost
    /// device then raises its <see cref="CanvasDevice.DeviceLost"/> event, as Win2D's shared device does, so every
    /// pane that still draws with it asks again and gets the new one.
    /// </summary>
    public static CanvasDevice Get(bool software)
    {
        ref var device = ref DeviceFor(software);
        if (device == null)
        {
            device = Create(software);
        }
        else if (device.IsDeviceLost())
        {
            var lost = device;
            device = Create(software);
            lost.RaiseDeviceLost(); // after the new device is in place, because a handler may ask for it
        }

        return device;
    }

    /// <summary>
    /// Whether <see cref="Get"/> has made this device yet. When it has, <see cref="Get"/> makes no new one unless that
    /// device was lost.
    /// </summary>
    public static bool IsCreated(bool software) => DeviceFor(software) != null;

    private static ref CanvasDevice? DeviceFor(bool software) => ref Devices[software ? 1 : 0];

    private static CanvasDevice Create(bool software)
    {
        ID3D11Device? device = null;
        if (!software)
        {
            var result = D3D11.D3D11CreateDevice(null, DriverType.Hardware,
                DeviceCreationFlags.BgraSupport | DeviceCreationFlags.PreventInternalThreadingOptimizations, null!, out device);
            if (result.Failure)
            {
                Log.Write($"graphics: no device on the graphics card ({result.Code:X8}), so the processor draws");
                device = null;
            }
        }

        // The WARP device doesn't get the flag that stops worker threads, because WARP does its drawing on them. A
        // machine with no usable graphics card gets WARP too, as it does from Win2D's shared device.
        var hardware = device != null;
        if (device == null)
        {
            D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport, null!, out device).CheckError();
        }

        using (device)
        using (var dxgiDevice = device!.QueryInterface<IDXGIDevice>())
        {
            Log.Write($"graphics: new device ({(hardware ? "graphics card" : "processor")}, feature level {device.FeatureLevel})");
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.NativePointer, out var winrtDevice));
            try
            {
                return CanvasDevice.CreateFromDirect3D11Device(WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(winrtDevice));
            }
            finally
            {
                Marshal.Release(winrtDevice);
            }
        }
    }

    [LibraryImport("d3d11.dll")]
    private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);
}
