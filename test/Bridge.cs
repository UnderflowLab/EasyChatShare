using System.Diagnostics;

namespace EasyChatShare;

sealed partial class Paste
{
    public async Task<Dictionary<uint,byte[]>> Save()
    {
        await Open();
        try {return Capture();}finally {CloseClipboard();}
    }
    public async Task Reset(Dictionary<uint,byte[]> saved, uint expected)
    {
        await Open();
        try {
            if(GetClipboardSequenceNumber()==expected && EmptyClipboard())
                foreach(var (f,d) in saved) Put(f,d);
        } finally { CloseClipboard(); }
    }
}

// Disposable local recipient. Only our own window can be the target of the test.
sealed class Bridge : Form
{
    [STAThread] static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Bridge(args[0]));
    }
    readonly Paste paste;
    string[] pasted=[];
    bool interrupt;
    uint seq;
    const string Incoming="EasyChatShare test: new copy";
    Stopwatch since=new();
    public Bridge(string folder)
    {
        StartPosition=FormStartPosition.CenterScreen;
        Text="EasyChatShare local paste test";
        ClientSize=new(370,110);
        Controls.Add(new Label { Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleCenter,
            Text="EasyChatShare · 本地剪贴板测试\n\n激活窗口后验证粘贴和恢复，完成后自动关闭" });
        paste=new(Handle);
        Shown+=async(_,_)=>{
            try {
                Activate();
                for(int i=0;i<450 && !IsDisposed && Paste.GetForegroundWindow()!=Handle;i++) await Task.Delay(100);
                await Task.Delay(420);
                if (!IsDisposed) { Focus(); await Check(folder); }
            }catch(Exception ex){ Console.WriteLine(ex);Environment.ExitCode=1; }
            finally{Close();}
        };
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x305){paste.OnRead(m.WParam);return;}
        base.WndProc(ref m);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key)
    {
        if(key!=(Keys.Control|Keys.V)) return base.ProcessCmdKey(ref msg,key);
        pasted=Clipboard.GetFileDropList().Cast<string>().ToArray();
        Console.WriteLine($"Received {pasted.Length} files after {since.ElapsedMilliseconds} ms");
        if(interrupt) BeginInvoke(()=>{ Clipboard.SetText(Incoming);seq=Paste.GetClipboardSequenceNumber(); });
        return true;
    }

    async Task Check(string folder)
    {
        static void Require(bool value,string message){if(!value)throw new Exception(message);}
        Require(Paste.GetForegroundWindow()==Handle,"Test window is not active. Cancelled before clipboard access.");
        var saved=await paste.Save();
        string text=File.ReadAllText("test/cases.md");
        string[] png=Directory.GetFiles(Path.GetFullPath(folder),"EasyChatShare-*.png").Order().ToArray();
        string[] pdf=[Path.GetFullPath(Path.Combine(folder,"EasyChatShare.pdf"))];
        Require(png.Length>0 && File.Exists(pdf[0]),"Missing sample files");
        var rich=new DataObject();
        rich.SetText(text);
        rich.SetText("<b>EasyChatShare</b>",TextDataFormat.Html);
        rich.SetText(@"{\rtf1 hello}",TextDataFormat.Rtf);
        Clipboard.SetDataObject(rich,true);
        seq=Paste.GetClipboardSequenceNumber();
        try {
            foreach(string[] expected in new[]{png,pdf,png}) {
                Require(Clipboard.GetText()==text,"Unicode mismatch");
                pasted=[];
                since.Restart();
                await paste.Into(Handle,seq,expected);
                Require(expected.SequenceEqual(pasted),$"Expected {expected.Length} files in order, received {pasted.Length}");
                if(!interrupt) {
                    Require(Clipboard.GetText()==text && Clipboard.GetText(TextDataFormat.Html)=="<b>EasyChatShare</b>" &&
                        Clipboard.GetText(TextDataFormat.Rtf)==@"{\rtf1 hello}", "Clipboard formats");
                    seq=Paste.GetClipboardSequenceNumber();
                } else Require(Clipboard.GetText()==Incoming,"New copy clobbered");
                if(expected==pdf) interrupt=true;
            }
            try { await paste.Into(Handle,seq-1,pdf); throw new Exception("sequence guard"); }
            catch (Exception ex) when (ex.Message.StartsWith("你复制")) {}
            try { await paste.Into(0,seq,pdf); throw new Exception("target guard"); }
            catch (Exception ex) when (ex.Message.StartsWith("窗口已切换")) {}
            Console.WriteLine("PASS: file order / Unicode / HTML / RTF / new copy wins / focus guard / sequence guard");
        } finally {
            if(Clipboard.GetText()==text)seq=Paste.GetClipboardSequenceNumber();
            await paste.Reset(saved,seq);
        }
    }
}
