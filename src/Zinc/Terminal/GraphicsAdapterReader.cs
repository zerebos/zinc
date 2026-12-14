using Microsoft.Graphics.Canvas;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Zinc.Pty;

namespace Zinc.Terminal;

/// <summary>Reads the display adapter that the terminals draw with, for the memory text.</summary>
internal static class GraphicsAdapterReader
{
    /// <summary>
    /// Whether a device to draw with has been created. <see cref="Read"/> creates one when there is none, so a
    /// reading that mustn't add the device's memory checks this first.
    /// </summary>
    public static bool IsDeviceCreated { get; private set; }

    /// <summary>
    /// Call where a device gets created: a swap chain surface, which asks for Zinc's own at once, or a canvas,
    /// which asks for Win2D's shared one when it loads.
    /// </summary>
    public static void NoteDeviceCreated() => IsDeviceCreated = true;

    /// <summary>
    /// The adapter under the device that the panes draw with, with how much of its memory this process uses. Null
    /// when the device can't be read, such as while the device is lost.
    /// </summary>
    public static GraphicsAdapter? Read()
    {
        try
        {
            // Read Zinc's own device when a pane has made it, or when new panes would draw with it because low-latency
            // drawing is on. Otherwise read Win2D's shared device, which the canvases draw with. Both are on the same
            // adapter, so the choice only avoids making a device that no pane uses.
            var software = CanvasLifetime.SoftwareRendering;
            var canvasDevice = SwapChainSurface.Enabled || GraphicsDevice.IsCreated(software)
                ? GraphicsDevice.Get(software)
                : CanvasDevice.GetSharedDevice(software);
            using var device = new ID3D11Device(ShaderPass.DxgiInterface(canvasDevice, typeof(ID3D11Device).GUID));
            using var dxgiDevice = device.QueryInterface<IDXGIDevice>();
            using var adapter = dxgiDevice.GetAdapter();
            var description = adapter.Description;
            var sharesSystemMemory = device.CheckFeatureSupport<FeatureDataD3D11Options2>(Vortice.Direct3D11.Feature.D3D11Options2).UnifiedMemoryArchitecture;
            long? local = null, nonLocal = null;
            using (var adapter3 = adapter.QueryInterfaceOrNull<IDXGIAdapter3>())
            {
                if (adapter3 != null)
                {
                    local = (long)adapter3.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local).CurrentUsage;
                    nonLocal = (long)adapter3.QueryVideoMemoryInfo(0, MemorySegmentGroup.NonLocal).CurrentUsage;
                }
            }

            return new GraphicsAdapter(description.Description.Trim(), (long)(ulong)description.DedicatedVideoMemory, sharesSystemMemory, local, nonLocal);
        }
        catch (Exception ex)
        {
            Log.Write($"memory: the display adapter can't be read: {ex.Message}");
            return null;
        }
    }
}
