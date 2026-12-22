using Microsoft.Graphics.Canvas;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Zinc.Pty;

namespace Zinc.Terminal;

/// <summary>Reads the display adapter that the terminals draw with, for the memory text.</summary>
internal static class GraphicsAdapterReader
{
    /// <summary>
    /// Whether Win2D's shared device has been created. <see cref="Read"/> creates the device when there is none, so a
    /// reading that mustn't add the device's memory checks this first.
    /// </summary>
    public static bool IsDeviceCreated { get; private set; }

    /// <summary>
    /// Call where Win2D's shared device gets created: a swap chain surface, which asks for it at once, or a canvas,
    /// which asks for it when it loads.
    /// </summary>
    public static void NoteDeviceCreated() => IsDeviceCreated = true;

    /// <summary>
    /// The adapter under Win2D's shared device, with how much of its memory this process uses. Null when the device
    /// can't be read, such as while the device is lost.
    /// </summary>
    public static GraphicsAdapter? Read()
    {
        try
        {
            var canvasDevice = CanvasDevice.GetSharedDevice(CanvasLifetime.SoftwareRendering);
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
