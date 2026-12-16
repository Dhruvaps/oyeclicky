using System.Runtime.InteropServices;
using System.Text;

// A temporary paste is supported for an empty or plain-text clipboard only.
internal sealed class ClipboardPaste : IDisposable
{
    const uint Unicode=13;
    const int MaxSnapshot=1024*1024;
    readonly nint owner;
    readonly (uint Format,nint Data)[] saved;
    readonly uint markerFormat;
    readonly byte[] marker;
    bool active;
    ClipboardPaste(nint owner,(uint,nint)[] saved,uint markerFormat,byte[] marker) =>
        (this.owner,this.saved,this.markerFormat,this.marker)=(owner,saved,markerFormat,marker);

    public bool StillCurrent
    {
        get {
            if(!active || GetClipboardOwner()!=owner || !OpenClipboard(owner)) return false;
            try { return OwnsStagedContent(); }
            finally { CloseClipboard(); }
        }
    }

    bool OwnsStagedContent()
    {
        if(GetClipboardOwner()!=owner) return false;
        nint data=GetClipboardData(markerFormat);
        if(data==0 || GlobalSize(data)<(nuint)marker.Length) return false;
        nint pointer=GlobalLock(data);
        if(pointer==0) return false;
        try {
            for(int index=0;index<marker.Length;index++)
                if(Marshal.ReadByte(pointer,index)!=marker[index]) return false;
            return true;
        } finally { GlobalUnlock(data); }
    }

    public static ClipboardPaste? TrySet(nint owner,string text)
    {
        if(owner==0 || !OpenClipboard(owner)) return null;
        var saved=new List<(uint Format,nint Data)>();
        nint content=0,exclude=0,markerData=0;
        ClipboardPaste? lease=null;
        try {
            uint privacy=RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
            uint markerFormat=RegisterClipboardFormatW("OyeClicky.TemporaryPaste");
            if(privacy==0 || markerFormat==0) return null;
            int total=0;
            for(uint format=EnumClipboardFormats(0);format!=0;format=EnumClipboardFormats(format)) {
                if(format is not (1 or 7 or Unicode or 16) && format!=privacy) return null;
                var source=GetClipboardData(format);
                nuint size=GlobalSize(source);
                if(size==0 || size>(nuint)(MaxSnapshot-total)) return null;
                total+=(int)size;
                nint pointer=GlobalLock(source);
                if(pointer==0) return null;
                var bytes=new byte[(int)size];
                try { Marshal.Copy(pointer,bytes,0,bytes.Length); }
                finally { GlobalUnlock(source); }
                nint backup=Allocate(bytes);
                if(backup==0) return null;
                saved.Add((format,backup));
            }
            if(Marshal.GetLastPInvokeError()!=0) return null;
            content=Allocate(Encoding.Unicode.GetBytes(text+"\0"));
            exclude=Allocate([1,0,0,0]);
            byte[] marker=Guid.NewGuid().ToByteArray();
            markerData=Allocate(marker);
            if(content==0 || exclude==0 || markerData==0 || !EmptyClipboard()) return null;
            lease=new(owner,saved.ToArray(),markerFormat,marker){active=true};
            if(SetClipboardData(markerFormat,markerData)==0) throw new IOException("Could not mark the temporary clipboard content.");
            markerData=0;
            if(SetClipboardData(privacy,exclude)==0) throw new IOException("Could not set clipboard privacy for temporary paste.");
            exclude=0;
            if(SetClipboardData(Unicode,content)==0) throw new IOException("Could not stage verified text for paste.");
            content=0;
            return lease;
        } catch {
            if(lease!=null) {
                try { lease.RestoreOpen(); }
                finally { lease.Release(); }
            }
            throw;
        } finally {
            CloseClipboard();
            if(content!=0) GlobalFree(content);
            if(exclude!=0) GlobalFree(exclude);
            if(markerData!=0) GlobalFree(markerData);
            if(lease==null)
                foreach(var (_,data) in saved) GlobalFree(data);
        }
    }

    public void Dispose()
    {
        if(!active) return;
        try {
            for(int attempt=0;attempt<12 && GetClipboardOwner()==owner;attempt++) {
                if(OpenClipboard(owner)) {
                    try { if(OwnsStagedContent()) RestoreOpen(); }
                    finally { CloseClipboard(); }
                    return;
                }
                Thread.Sleep(15);
            }
            if(GetClipboardOwner()==owner)
                throw new IOException("The text was staged, but Windows kept the clipboard busy during restoration.");
        } finally { Release(); }
    }

    void RestoreOpen()
    {
        if(!EmptyClipboard()) throw new IOException("Could not restore the clipboard.");
        bool success=true;
        for(int index=0;index<saved.Length;index++) {
            var (format,data)=saved[index];
            if(SetClipboardData(format,data)!=0) saved[index]=(format,0);
            else success=false;
        }
        if(!success) throw new IOException("Windows rejected part of the saved clipboard during restoration.");
    }

    void Release()
    {
        active=false;
        foreach(var (_,data) in saved) if(data!=0) GlobalFree(data);
    }

    // Only called by the disposable hosted Windows integration probe.
    internal static string Probe(nint owner)
    {
        const string sample="Temporary Unicode café पुणे";
        try {
            string? original=ReadText();
            using(var lease=TrySet(owner,sample)) {
                if(lease==null) return "Clipboard probe skipped: clipboard is busy or has unsupported formats";
                if(ReadText()!=sample) throw new IOException("Temporary clipboard text did not round-trip.");
            }
            if(ReadText()!=original) throw new IOException("The clipboard did not match its original content after paste.");
            return "Clipboard stage and restoration verified";
        } catch(IOException ex) { return "Clipboard probe failed: "+ex.Message; }

        string? ReadText()
        {
            if(!OpenClipboard(owner)) throw new IOException("Unable to read the hosted clipboard.");
            try {
                nint data=GetClipboardData(Unicode);
                if(data==0) return null;
                var count=GlobalSize(data);
                if(count==0 || count>MaxSnapshot) throw new IOException("Invalid clipboard data.");
                nint pointer=GlobalLock(data);
                if(pointer==0) throw new IOException("Unable to read clipboard memory.");
                try { return Marshal.PtrToStringUni(pointer,(int)count/2).TrimEnd('\0'); }
                finally { GlobalUnlock(data); }
            } finally { CloseClipboard(); }
        }
    }

    static nint Allocate(byte[] bytes)
    {
        nint data=GlobalAlloc(2,(nuint)bytes.Length);
        if(data==0) return 0;
        nint pointer=GlobalLock(data);
        if(pointer==0) { GlobalFree(data); return 0; }
        try { Marshal.Copy(bytes,0,pointer,bytes.Length); }
        finally { GlobalUnlock(data); }
        return data;
    }

    [DllImport("user32")] static extern bool OpenClipboard(nint owner);
    [DllImport("user32")] static extern bool CloseClipboard();
    [DllImport("user32")] static extern bool EmptyClipboard();
    [DllImport("user32",SetLastError=true)] static extern uint EnumClipboardFormats(uint format);
    [DllImport("user32")] static extern nint GetClipboardData(uint format);
    [DllImport("user32")] static extern nint SetClipboardData(uint format,nint data);
    [DllImport("user32")] static extern nint GetClipboardOwner();
    [DllImport("user32",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint RegisterClipboardFormatW(string format);
    [DllImport("kernel32")] static extern nint GlobalAlloc(uint flags,nuint size);
    [DllImport("kernel32")] static extern nint GlobalLock(nint memory);
    [DllImport("kernel32")] static extern bool GlobalUnlock(nint memory);
    [DllImport("kernel32")] static extern nuint GlobalSize(nint memory);
    [DllImport("kernel32")] static extern nint GlobalFree(nint memory);
}
