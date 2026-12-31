using System.Diagnostics;
using System.Runtime.InteropServices;

namespace EasyChatShare;

// Ctrl+Alt+V/P exist only while WeChat is active. Ctrl+Alt+E opens the editor anywhere.
sealed class Hotkeys : NativeWindow, IDisposable
{
    const string Channel = "EasyChatShare.Clipboard.1";
    const int Show = 0x8032;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint h,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint h,int id);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint h,int cmd);
    public static void ShowEditor(nint h) { ShowWindow(h,1); SetForegroundWindow(h); }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern nint FindWindowEx(nint p,nint prev,string? cls,string caption);
    [DllImport("user32.dll")] static extern bool PostMessage(nint h,int msg,nint w,nint l);
    delegate void Foreground(nint hook,uint evt,nint h,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint first,uint last,nint mod,Foreground cb,uint pid,uint tid,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    readonly Foreground focus;
    readonly nint hook;
    readonly Action<int> action;
    readonly Action<string> warn;
    public Paste PasteTo {get;}
    public string[] Letters { get; private set; } = ["V","P","E"];
    bool active, warned;

    public static bool ActivateExisting()
    {
        nint window = FindWindowEx(-3,0,null,Channel);
        return window!=0 && PostMessage(window,Show,0,0);
    }

    public Hotkeys(Action<int> action, Action<string> warn)
    {
        this.action = action;
        this.warn = warn;
        CreateHandle(new CreateParams { Caption=Channel, Parent=-3 });
        PasteTo=new(Handle);
        focus=(_,_,_,_,_,_,_)=>Follow();
        hook=SetWinEventHook(3,3,0,focus,0,0,0);
        if(hook==0) throw new Exception("无法检测微信窗口");
    }

    public static bool WeChat(nint h)
    {
        if(h==0 || GetWindowThreadProcessId(h,out int pid)==0) return false;
        try {
            using var p=Process.GetProcessById(pid);
            return p.ProcessName is "Weixin" or "WeChat";
        } catch { return false; }
    }
    bool Bind(int i,string key) => RegisterHotKey(Handle,100+i,0x4003,key[0]);
    void Off(int count) { for(int i=0;i<count;i++) UnregisterHotKey(Handle,100+i); }

    public bool Configure(string[] keys)
    {
        if(keys.Length!=3 || keys.Any(k=>k.Length!=1 || k[0] is <'A' or >'Z') || keys.Distinct().Count()!=3)
            return false;
        Off(3);
        active = warned = false;
        for(int i=0;i<3;i++) {
            if(Bind(i,keys[i])) continue;
            Off(3);
            Bind(2,Letters[2]);
            warn($"Ctrl + Alt + {keys[i]} 已被占用，请从托盘打开快捷键设置");
            Follow();
            return false;
        }
        Letters = keys;
        Off(2);
        Follow();
        return true;
    }
    void Follow()
    {
        bool open=WeChat(Paste.GetForegroundWindow());
        if(open==active) return;
        active=open;
        if(!open) { Off(2); return; }
        for(int i=0; i<2; i++)
            if(!Bind(i,Letters[i]) && !warned) {
                warn($"Ctrl + Alt + {Letters[i]} 已被占用，请更换快捷键");
                warned=true;
            }
    }
    protected override void WndProc(ref Message m)
    {
        switch(m.Msg) {
            case 0x312: action((int)m.WParam-100); return; // WM_HOTKEY
            case 0x305: PasteTo.OnRead(m.WParam); return;
            case Show: action(3); return;
        }
        base.WndProc(ref m);
    }
    public void Dispose()
    {
        UnhookWinEvent(hook);
        Off(3);
        DestroyHandle();
    }
}
