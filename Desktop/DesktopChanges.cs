using System.Runtime.InteropServices;

// WinEvents are wake-up hints. Callers always re-read the authoritative state.
internal static class DesktopChanges
{
    static readonly object Gate=new();
    static TaskCompletionSource? next;
    static Thread? worker;

    public static Task Next()
    {
        lock(Gate) {
            if(worker==null) {
                worker=new Thread(Listen){IsBackground=true,Name="Desktop change notifications"};
                worker.Start();
            }
            return (next??=new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }
    }

    static void Listen()
    {
        Change callback=(_,_,_,_,_,_,_)=>{
            TaskCompletionSource? ready;
            lock(Gate) { ready=next; next=null; }
            ready?.TrySetResult();
        };
        var hooks=new[]{SetWinEventHook(3,3,0,callback,0,0,0),
            SetWinEventHook(0x8002,0x8003,0,callback,0,0,0),
            SetWinEventHook(0x8005,0x8005,0,callback,0,0,0),
            SetWinEventHook(0x800C,0x800E,0,callback,0,0,0)};
        try {
            while(GetMessageW(out _,0,0,0)>0) { }
        } finally {
            foreach(var hook in hooks) if(hook!=0) UnhookWinEvent(hook);
            GC.KeepAlive(callback);
        }
    }

    delegate void Change(nint hook,uint eventType,nint window,int objectId,int childId,uint thread,uint time);
    [StructLayout(LayoutKind.Sequential)]
    struct Message { public nint Window; public uint Code; public nint First,Second; public uint Time; public int X,Y; public uint Private; }
    [DllImport("user32")] static extern nint SetWinEventHook(uint first,uint last,nint module,Change callback,uint pid,uint thread,uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32",ExactSpelling=true)] static extern int GetMessageW(out Message message,nint window,uint first,uint last);
}
