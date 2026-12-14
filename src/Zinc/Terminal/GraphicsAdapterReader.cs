using Microsoft.Graphics.Canvas;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Zinc.Pty;

namespace Zinc.Terminal;

/// <summary>Reads the display adapter that the terminals draw with, for the memory text.</summary>
internal static class GraphicsAdapterReader
{
    // Whether a canvas has been made, first for the graphics card and second for the processor. Once one has, Win2D's
    // shared device of the same kind exists, or will once that canvas loads.
    private static readonly bool[] HasCanvas = new bool[2];

    /// <summary>
    /// Whether a device to draw with has been created. <see cref="Read"/> creates one when there is none, so a
    /// reading that mustn't add the device's memory checks this first.
    /// </summary>
    public static bool IsDeviceCreated => HasDevice(software: false) || HasDevice(software: true);

    /// <summary>Call when a canvas is made, because a canvas asks for Win2D's shared device when it loads.</summary>
    public static void NoteCanvasCreated(bool software) => HasCanvasFor(software) = true;

    // Whether a device of this kind exists, or will once a canvas loads. A pane makes one in either drawing mode, and an
    // earlier reading can make Zinc's own device before the first pane.
    private static bool HasDevice(bool software) => HasCanvasFor(software) || GraphicsDevice.IsCreated(software);

    private static ref bool HasCanvasFor(bool software) => ref HasCanvas[software ? 1 : 0];

    /// <summary>
    /// The adapter under the device that the panes draw with, with how much of its memory this process uses. Null
    /// when the device can't be read, such as while the device is lost.
    /// </summary>
    public static GraphicsAdapter? Read()
    {
        try
        {
            // Read a device that a pane already draws with, so that a reading doesn't make a device no pane uses. That's
            // Zinc's own device when a swap chain pane has made it, or else Win2D's shared one when there's a canvas.
            // Before the first pane, the low-latency drawing setting picks the device that the first pane will use.
            // After that, the setting can't tell, because a pane keeps the surface it started with when the setting
            // changes. Either device gives the same reading, because both are on the same adapter.
            //
            // The software rendering setting works the same way. It picks the graphics card or the processor before
            // the first pane, and after that it only chooses between the two when panes draw with both.
            var software = CanvasLifetime.SoftwareRendering;
            if (!HasDevice(software) && HasDevice(!software))
            {
                software = !software;
            }

            var readsOwnDevice = GraphicsDevice.IsCreated(software) || (!HasCanvasFor(software) && SwapChainSurface.Enabled);
            var drawingDevice = readsOwnDevice ? GraphicsDevice.Get(software) : CanvasDevice.GetSharedDevice(software);
            using var device = new ID3D11Device(ShaderPass.DxgiInterface(drawingDevice, typeof(ID3D11Device).GUID));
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
