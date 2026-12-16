using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using System.Runtime.InteropServices;

internal sealed class TrayIntegration(nint window,Action show,Action exit) : IDisposable
{
    const uint Callback=0x8000+27;
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly uint TaskbarCreated=RegisterWindowMessageW("TaskbarCreated");
    static readonly string RunCommand=$"\"{Environment.ProcessPath}\" --startup";
    bool installed;

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Icon
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Callback;
        public nint Handle;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [DllImport("shell32",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern bool Shell_NotifyIconW(uint command,ref Icon data);
    [DllImport("user32",ExactSpelling=true)] static extern nint LoadIconW(nint instance,nint resource);
    [DllImport("user32",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint RegisterWindowMessageW(string message);
    [DllImport("user32")] static extern nint CreatePopupMenu();
    [DllImport("user32",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern bool AppendMenuW(nint menu,uint flags,nuint id,string text);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32")] static extern uint TrackPopupMenuEx(nint menu,uint flags,int x,int y,nint owner,nint parameters);
    [DllImport("user32")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32",ExactSpelling=true)] static extern bool PostMessageW(nint window,uint message,nint word,nint other);

    Icon IconData() => new() {
        Size=(uint)Marshal.SizeOf<Icon>(),Window=window,Id=1,Flags=7,Callback=Callback,
        Handle=LoadIconW(0,32512),Tip="OyeClicky",Info="",InfoTitle="",Version=4
    };

    public bool Install()
    {
        if(installed) return true;
        var data=IconData();
        if(!Shell_NotifyIconW(0,ref data)) return false;
        installed=true;
        Shell_NotifyIconW(4,ref data);
        return true;
    }

    void Remove()
    {
        if(!installed) return;
        var data=IconData();
        Shell_NotifyIconW(2,ref data);
        installed=false;
    }

    public bool Handle(uint message,nint argument)
    {
        if(installed && TaskbarCreated!=0 && message==TaskbarCreated) {
            installed=false;
            if(!Install()) show();
            return true;
        }
        if(message!=Callback || !installed) return false;
        int action=unchecked((int)argument)&0xffff;
        if(action is 0x400 or 0x401 or 0x203 or 0x202) show();
        else if(action is 0x7b or 0x205) Menu();
        return true;
    }

    void Menu()
    {
        if(!GetCursorPos(out var point)) return;
        nint menu=CreatePopupMenu();
        if(menu==0) return;
        try {
            AppendMenuW(menu,0,1,"Show OyeClicky");
            AppendMenuW(menu,0,2,"Quit OyeClicky");
            SetForegroundWindow(window);
            uint selected=TrackPopupMenuEx(menu,0x180,point.X,point.Y,window,0);
            PostMessageW(window,0,0,0);
            if(selected==1) show();
            if(selected==2) exit();
        } finally { DestroyMenu(menu); }
    }

    public static CheckBox StartupControl(TextBlock status)
    {
        var setting=new CheckBox{Content="Open OyeClicky when I sign in to Windows"};
        try {
            using var key=Registry.CurrentUser.OpenSubKey(RunKey);
            setting.IsChecked=key?.GetValue("OyeClicky") is string existing && existing==RunCommand;
        } catch(Exception ex) when(ex is UnauthorizedAccessException or System.Security.SecurityException) {
            setting.IsEnabled=false;
        }
        setting.Click+=(_,_)=>{
            try {
                using var key=Registry.CurrentUser.CreateSubKey(RunKey);
                if(setting.IsChecked==true) key.SetValue("OyeClicky",RunCommand,RegistryValueKind.String);
                else if(key.GetValue("OyeClicky") is string current && current==RunCommand)
                    key.DeleteValue("OyeClicky",false);
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) {
                setting.IsEnabled=false;
                status.Text="Windows could not change the startup setting.";
            }
        };
        return setting;
    }

    public void Dispose() => Remove();
}
