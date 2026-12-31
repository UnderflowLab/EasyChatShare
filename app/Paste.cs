using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Text;

namespace EasyChatShare;

// A short clipboard transaction. Only the foreground application's Ctrl+V is simulated.
sealed partial class Paste(nint owner)
{
    const uint HDrop = 15;
    static readonly uint Exclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] static extern bool OpenClipboard(nint w);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern uint EnumClipboardFormats(uint f);
    [DllImport("user32.dll")] static extern nint GetClipboardData(uint f);
    [DllImport("user32.dll")] static extern nint SetClipboardData(uint f,nint mem);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClipboardFormatName(uint f,StringBuilder name,int n);
    [DllImport("kernel32.dll")] static extern nint GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll")] static extern nint GlobalFree(nint mem);
    [DllImport("kernel32.dll")] static extern nuint GlobalSize(nint mem);
    [DllImport("kernel32.dll")] static extern nint GlobalLock(nint mem);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(nint mem);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, KeyInput[] keys, int size);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();

    // Native INPUT is 40 bytes on Win64. No Enter, selection or deletion events.
    [StructLayout(LayoutKind.Explicit, Size=40)]
    struct KeyInput(ushort vk, uint flags=0)
    {
        [FieldOffset(0)] public uint type = 1;
        [FieldOffset(8)] public ushort code = vk;
        [FieldOffset(12)] public uint action = flags;
    }

    byte[]? pending;
    TaskCompletionSource? received;
    public static void Copy(string[] paths)
    {
        StringCollection files = [..paths];
        Clipboard.SetFileDropList(files);
    }

    async Task Open(int attempts=35)
    {
        for(int i=0; i<attempts; i++) {
            if(OpenClipboard(owner)) return;
            await Task.Delay(15);
        }
        throw new Exception("剪贴板正被占用，请稍后重试");
    }

    // Keep native text, HTML, RTF and other global-memory formats byte-for-byte.
    static Dictionary<uint,byte[]> Capture()
    {
        var data = new Dictionary<uint,byte[]>();
        var name = new StringBuilder(256);
        for(uint f=EnumClipboardFormats(0); f!=0; f=EnumClipboardFormats(f))
        {
            if(f is 2 or 9) continue; // GDI bitmap/palette are synthesized from DIB.
            if(f is 3 or 14 or >=0x80 and <0x400)
                throw new Exception("剪贴板包含特殊对象，已保留原内容。请在预览中另存");
            if(f >= 0xc000 && GetClipboardFormatName(f,name,name.Capacity)>0 &&
               name.ToString() is "Ole Private Data" or "DataObject" or "DataObjectId") continue;
            nint h = GetClipboardData(f);
            var size = GlobalSize(h);
            var p = size is 0 or > (64*1024*1024) ? 0 : GlobalLock(h);
            if(p==0)
                throw new Exception("无法无损保留剪贴板，请先复制文字");
            try {
                byte[] bytes = new byte[(int)size];
                Marshal.Copy(p, bytes, 0, bytes.Length);
                data.Add(f,bytes);
            } finally { GlobalUnlock(h); }
        }
        return data;
    }

    static void Put(uint format, byte[] bytes)
    {
        var h = GlobalAlloc(0x42,(nuint)bytes.Length);
        var p = GlobalLock(h);
        if (p==0) { GlobalFree(h); throw new OutOfMemoryException(); }
        Marshal.Copy(bytes,0,p,bytes.Length);
        GlobalUnlock(h);
        if(SetClipboardData(format,h)==0) {
            GlobalFree(h);
            throw new Exception("无法写入剪贴板");
        }
    }

    // WM_RENDERFORMAT is the first actual read, not just a timer after sending the shortcut.
    public void OnRead(nint format)
    {
        if (format!=HDrop || pending==null) return;
        try { Put(HDrop,pending); received?.TrySetResult(); }
        catch(Exception ex) { received?.TrySetException(ex); }
        pending=null;
    }

    public async Task Into(nint target, uint original, string[] paths)
    {
        for(int i=0; KeysHeld(); i++) {
            if(i==80) throw new Exception("请松开快捷键后重试");
            await Task.Delay(15);
        }
        var drop = new byte[20].Concat(Encoding.Unicode.GetBytes(string.Join('\0',paths)+"\0\0")).ToArray();
        drop[0]=20; drop[16]=1; // DROPFILES, UTF-16
        Dictionary<uint,byte[]>? backup = null;
        received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try {
            await Open();
            try {
                if(GetClipboardSequenceNumber()!=original) throw new Exception("你复制了新内容，已取消本次粘贴");
                CheckFocus();
                var saved = Capture();
                if(!EmptyClipboard()) throw new Exception("剪贴板正被占用");
                backup=saved;
                pending=drop;
                Put(Exclude,[1,0,0,0]);
                SetClipboardData(HDrop,0);
            } finally { CloseClipboard(); }
            CheckFocus();
            if(GetClipboardOwner()!=owner || KeysHeld() || SendInput(4,[new(17),new(86),new(86,2),new(17,2)],40)!=4)
                throw new Exception("粘贴被取消，请检查窗口与权限");
            try { await received.Task.WaitAsync(TimeSpan.FromSeconds(3)); }
            catch(TimeoutException) { throw new Exception("没有检测到读取，请点进微信输入框再试"); }
            await Task.Delay(320);
        } finally {
            if(backup!=null && GetClipboardOwner()==owner) {
                await Open(250); // Some readers keep a large file list open beyond the initial grace period.
                try {
                    // A new copy in another application always takes priority.
                    if(GetClipboardOwner()==owner && EmptyClipboard())
                        foreach(var (format,bytes) in backup) Put(format,bytes);
                } finally { CloseClipboard(); }
            }
            pending=null;
            received=null;
        }
        void CheckFocus() {
            if (target==0 || GetForegroundWindow()!=target) throw new Exception("窗口已切换，已取消本次粘贴");
        }
        static bool KeysHeld() => new[]{16,17,18,91,92,86}.Any(k=>GetAsyncKeyState(k)<0);
    }
}
