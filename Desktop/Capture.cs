using OyeClicky;
using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static System.Runtime.InteropServices.Marshal;

internal static class Capture
{
    [DllImport("d3d11")] static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint device);
    [DllImport("combase")] static extern int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [DllImport("combase")] static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string text, int length, out nint name);
    [DllImport("combase")] static extern int WindowsDeleteString(nint name);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int CreateMonitor(nint factory, nint monitor, in Guid iid, out nint item);

    static GraphicsCaptureItem Item(nint monitor)
    {
        const string type = "Windows.Graphics.Capture.GraphicsCaptureItem";
        ThrowExceptionForHR(WindowsCreateString(type, type.Length, out var name));
        try {
            ThrowExceptionForHR(RoGetActivationFactory(name, new Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"), out var factory));
            try {
                // IGraphicsCaptureItemInterop follows IUnknown and CreateForWindow.
                var create = GetDelegateForFunctionPointer<CreateMonitor>(ReadIntPtr(ReadIntPtr(factory), 4 * IntPtr.Size));
                ThrowExceptionForHR(create(factory, monitor, new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760"), out var item));
                try { return GraphicsCaptureItem.FromAbi(item); }
                finally { Release(item); }
            } finally { Release(factory); }
        } finally { WindowsDeleteString(name); }
    }

    static readonly object DeviceLock = new();
    static ID3D11Device? cachedDevice;
    static IDirect3DDevice? cachedProjected;

    static IDirect3DDevice GetProjectedDevice()
    {
        lock (DeviceLock) {
            if (cachedDevice != null && cachedProjected != null && cachedDevice.DeviceRemovedReason.Success)
                return cachedProjected;
            cachedProjected?.Dispose();
            cachedDevice?.Dispose();
            cachedDevice = CreateDevice();
            using var dxgi = cachedDevice.QueryInterface<IDXGIDevice>();
            ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out var ptr));
            try { cachedProjected = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(ptr); }
            finally { Release(ptr); }
            return cachedProjected;
        }
    }

    static ID3D11Device CreateDevice()
    {
        try { return D3D11.D3D11CreateDevice(DriverType.Hardware, DeviceCreationFlags.BgraSupport); }
        catch (SharpGen.Runtime.SharpGenException) {
            return D3D11.D3D11CreateDevice(DriverType.Warp, DeviceCreationFlags.BgraSupport);
        }
    }

    public static async Task<(SoftwareBitmap Frame,string Backend)> Snapshot(nint monitor, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try {
            if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException();
            var projected = GetProjectedDevice();
            var item = Item(monitor);
            using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(projected,
                DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, item.Size);
            using var session = pool.CreateCaptureSession(item);
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Arrived(Direct3D11CaptureFramePool _,object __) => signal.TrySetResult();
            pool.FrameArrived += Arrived;
            try {
                session.StartCapture();
                await signal.Task.WaitAsync(TimeSpan.FromSeconds(2), token);
                using var frame = pool.TryGetNextFrame() ?? throw new InvalidOperationException("No frame");
                using var surface = frame.Surface;
                return (await SoftwareBitmap.CreateCopyFromSurfaceAsync(surface, BitmapAlphaMode.Ignore), "WGC");
            } finally { pool.FrameArrived -= Arrived; }
        } catch (Exception ex) when (ex is not (OperationCanceledException or UnauthorizedAccessException)
                                     && ex.HResult != unchecked((int)0x80070005)) {
            token.ThrowIfCancellationRequested();
            return (Duplicate(monitor, token), $"DXGI (WGC {ex.HResult:X8})");
        }
    }

    internal static SoftwareBitmap Duplicate(nint monitor, CancellationToken token)
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint i = 0; factory.EnumAdapters1(i, out var adapter).Success; i++)
        using (adapter)
        for (uint j = 0; adapter.EnumOutputs(j, out var output).Success; j++)
        using (output) {
            if (output.Description.Monitor != monitor) continue;
            using var display = output.QueryInterface<IDXGIOutput1>();
            D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport,
                [FeatureLevel.Level_11_0,FeatureLevel.Level_10_1], out var device, out ID3D11DeviceContext context).CheckError();
            using (device)
            using (context)
            using (var copy = display.DuplicateOutput(device)) {
                token.ThrowIfCancellationRequested();
                copy.AcquireNextFrame(1000, out _, out var resource).CheckError();
                try {
                    using var source = resource.QueryInterface<ID3D11Texture2D>();
                    var desc = source.Description;
                    desc.Usage = ResourceUsage.Staging;
                    desc.BindFlags = BindFlags.None;
                    desc.CPUAccessFlags = CpuAccessFlags.Read;
                    desc.MiscFlags = ResourceOptionFlags.None;
                    using var staging = device.CreateTexture2D(desc);
                    context.CopyResource(staging, source);
                    var mapped = context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
                    try {
                        int w = (int)desc.Width, h = (int)desc.Height;
                        var pixels = new int[checked(w*h)];
                        for (int row=0; row<h; row++) {
                            token.ThrowIfCancellationRequested();
                            Copy(mapped.DataPointer + row*(int)mapped.RowPitch, pixels, row*w, w);
                        }
                        (w,h) = Diagnostics.Rotate(pixels,w,h,Math.Max(0,(int)output.Description.Rotation-1));
                        var bytes = new byte[checked(pixels.Length*4)];
                        Buffer.BlockCopy(pixels,0,bytes,0,bytes.Length);
                        var buffer = System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(bytes);
                        return SoftwareBitmap.CreateCopyFromBuffer(buffer, BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore);
                    } finally { context.Unmap(staging, 0); }
                } finally { resource.Dispose(); copy.ReleaseFrame(); }
            }
        }
        throw new InvalidOperationException("Display disconnected");
    }
}
