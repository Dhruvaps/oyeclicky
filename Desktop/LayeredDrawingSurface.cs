using System.Runtime.InteropServices;
using OyeClicky;

internal sealed class LayeredDrawingSurface : IDisposable
{
    nint window,dc,bitmap,previous,bits;
    int width,height;
    public nint Handle=>window;
    public bool Visible {get;private set;}

    public LayeredDrawingSurface()
    {
        // A separate per-pixel-alpha surface preserves WinUI's premultiplied transparency.
        window=CreateWindowExW(0x080800A8,"STATIC","OyeClicky annotations",0x80000000,
            0,0,1,1,0,0,0,0);
        if(window==0 || !SetWindowDisplayAffinity(window,0x11)) {
            Dispose();
            throw new IOException("The Windows annotation surface could not be excluded from capture.");
        }
        dc=CreateCompatibleDC(0);
        if(dc==0) {
            Dispose();
            throw new IOException("The Windows annotation surface could not be initialized.");
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    unsafe delegate int BufferPtrFn(nint instance, out byte* value);

    public unsafe void Present(MonitorBounds bounds, Windows.Storage.Streams.IBuffer pixels)
    {
        EnsureSurface(bounds);
        int size = checked(width * height * 4);
        if ((int)pixels.Length != size) throw new IOException("Drawing frame dimensions changed.");
        nint objPtr = ((WinRT.IWinRTObject)pixels).NativeObject.ThisPtr;
        var iid = new Guid("905a0fef-bc53-11df-8c49-001e4fc686da");
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(objPtr, in iid, out nint accessPtr));
        try {
            var fn = Marshal.GetDelegateForFunctionPointer<BufferPtrFn>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(accessPtr), 3 * IntPtr.Size));
            Marshal.ThrowExceptionForHR(fn(accessPtr, out byte* src));
            Buffer.MemoryCopy(src, (void*)bits, size, size);
        } finally { Marshal.Release(accessPtr); }
        Commit(bounds);
    }

    public void Present(MonitorBounds bounds,byte[] pixels)
    {
        EnsureSurface(bounds);
        int size=checked(width*height*4);
        if(pixels.Length!=size) throw new IOException("Drawing frame dimensions changed.");
        Marshal.Copy(pixels,0,bits,size);
        Commit(bounds);
    }

    void EnsureSurface(MonitorBounds bounds)
    {
        if(bounds.Width!=width || bounds.Height!=height) {
            ReleaseBitmap();
            width=bounds.Width; height=bounds.Height;
            var info=new BitmapHeader{Size=40,Width=width,Height=-height,Planes=1,Bits=32};
            bitmap=CreateDIBSection(dc,ref info,0,out bits,0,0);
            if(bitmap==0 || bits==0) throw new IOException("Could not allocate the annotation surface.");
            previous=SelectObject(dc,bitmap);
            if(previous==0 || previous==-1) throw new IOException("Could not bind the annotation surface.");
        }
    }

    void Commit(MonitorBounds bounds)
    {
        var origin=new Point{X=bounds.Left,Y=bounds.Top};
        var extent=new Point{X=width,Y=height};
        var source=new Point();
        var blend=new Blend{Alpha=255,HasAlpha=1};
        if(!UpdateLayeredWindow(window,0,ref origin,ref extent,dc,ref source,0,ref blend,2))
            throw new IOException("Could not present the transparent drawing surface.");
        if(!Visible) {
            ShowWindow(window,4);
            Visible=true;
        }
    }

    public void Hide()
    {
        if(!Visible) return;
        ShowWindow(window,0);
        Visible=false;
        ReleaseBitmap();
    }

    void ReleaseBitmap()
    {
        if(previous!=0 && previous!=-1) SelectObject(dc,previous);
        if(bitmap!=0) DeleteObject(bitmap);
        bitmap=previous=bits=0;
        width=height=0;
    }

    public void Dispose()
    {
        Hide();
        ReleaseBitmap();
        if(dc!=0) { DeleteDC(dc); dc=0; }
        if(window!=0) { DestroyWindow(window); window=0; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Point { public int X,Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct Blend { public byte Operation,Flags,Alpha,HasAlpha; }
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader {
        public int Size,Width,Height;
        public ushort Planes,Bits;
        public int Compression,ImageSize,XResolution,YResolution,Colors,Important;
    }

    [DllImport("user32",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint extra,string kind,string title,uint style,
        int x,int y,int width,int height,nint owner,nint menu,nint instance,nint parameter);
    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(nint window,uint affinity);
    [DllImport("user32")] static extern bool ShowWindow(nint window,int command);
    [DllImport("user32")] static extern bool DestroyWindow(nint window);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] static extern bool DeleteObject(nint bitmap);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc,nint bitmap);
    [DllImport("gdi32")] static extern nint CreateDIBSection(nint dc,ref BitmapHeader header,uint color,out nint bits,nint section,uint offset);
    [DllImport("user32")] static extern bool UpdateLayeredWindow(nint window,nint screen,ref Point position,ref Point extent,
        nint source,ref Point offset,uint key,ref Blend blend,uint flags);
}
