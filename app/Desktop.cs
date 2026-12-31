using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;

namespace EasyChatShare;

sealed class Desktop : IDisposable
{
    const string Name = "EasyChatShare";
    readonly Engine engine = new();
    readonly NotifyIcon tray = new() { Text=Name, Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath) };
    readonly Hotkeys keys;
    readonly string prefs = Path.Combine(Engine.Home, "settings.json");
    record Settings(Options options, string[] keys);
    Options options = new();
    Form? editor;
    Action<string,nint>? refresh;
    bool busy, quitting;

    public Desktop()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开预览与设置",null,(_,_)=>Command(3));
        menu.Items.Add("预览剪贴板",null,(_,_)=>Command(2));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出 EasyChatShare",null,(_,_)=>{ quitting=true; if(!busy) Application.ExitThread(); });
        tray.ContextMenuStrip=menu;
        tray.DoubleClick+=(_,_)=>Command(3);
        tray.Visible=true;
        keys=new Hotkeys(Command,Message);
        Settings? saved=null;
        try { if(File.Exists(prefs)) saved=JsonSerializer.Deserialize<Settings>(File.ReadAllText(prefs)); }
        catch { Message("设置文件无法读取，已恢复默认值"); }
        options=saved?.options?.Checked() ?? options;
        keys.Configure(saved?.keys ?? keys.Letters);
        Tip();
    }

    void Message(string s) => tray.ShowBalloonTip(2500,Name,s,ToolTipIcon.Info);
    void Tip() => tray.Text=$"{Name}\nCtrl+Alt+{string.Join(" / ",keys.Letters)}　长图 / PDF / 预览";
    public async Task Run(bool silent, string? initial)
    {
        await engine.Ready;
        if(!silent) await Studio(initial ?? "",0);
    }

    async void Command(int op)
    {
        if(busy || quitting) return;
        busy=true;
        try {
            var target=Paste.GetForegroundWindow();
            if(!Hotkeys.WeChat(target)) target=0;
            if(op==3) { await Studio("",0); return; }
            if(op is <0 or >2 || (op<2 && target==0)) return;
            uint seq=Paste.GetClipboardSequenceNumber();
            string text=Clipboard.GetText();
            if(seq!=Paste.GetClipboardSequenceNumber()) { text=Clipboard.GetText(); seq=Paste.GetClipboardSequenceNumber(); }
            if(op==2) { await Studio(text,target); return; }
            if(string.IsNullOrWhiteSpace(text)) { Message("请先复制一段 AI 回答或其他文字"); return; }
            tray.Text="EasyChatShare 正在排版…";
            var output=await engine.Export(text, options with {mode=op==0?"image":"pdf"});
            await keys.PasteTo.Into(target,seq,output.files);
        } catch(Exception e) {Message(e.Message);}
        finally { Finish(); }
    }
    void Finish()
    {
        busy=false;
        Tip();
        if(quitting) Application.ExitThread();
    }

    async Task Studio(string text,nint target)
    {
        if(editor!=null) {
            if(editor.WindowState==FormWindowState.Minimized) editor.WindowState=FormWindowState.Normal;
            editor.Show();
            editor.Activate();
            if(text!="" || target!=0) refresh?.Invoke(text,target);
            return;
        }
        var window = editor = new Form { Text=Name, Icon=tray.Icon, StartPosition=FormStartPosition.CenterScreen, BackColor=Color.White };
        float scale=window.DeviceDpi/96f;
        window.MinimumSize=new((int)(790*scale),(int)(610*scale));
        window.ClientSize=new((int)(980*scale),(int)(732*scale));
        var web = new WebView2 { Dock=DockStyle.Fill };
        window.Controls.Add(web);
        window.FormClosed+=(_,_)=>{editor=null; refresh=null;};
        window.Show();
        Hotkeys.ShowEditor(window.Handle);
        try { await engine.Load(web,"studio.html"); }
        catch {window.Close();throw;}
        if(window.IsDisposed) return;
        void Post(object data) {
            if(!window.IsDisposed) web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(data));
        }
        void Status(string message,bool error=false)=>Post(new {type="status",message,error});
        void Dispatch(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var obj=doc.RootElement;
            string? kind=obj.GetProperty("type").GetString();
            var op=obj.GetProperty("options").Deserialize<Options>()!.Checked();
            if(kind=="settings") {
                var next=obj.GetProperty("keys").Deserialize<string[]>()!;
                if(!next.SequenceEqual(keys.Letters) && !keys.Configure(next)) {
                    Post(new {type="keys", keys=keys.Letters});
                    Status("快捷键重复或已被占用，请换一个字母",true);
                    return;
                }
                options=op;
                File.WriteAllText(prefs,JsonSerializer.Serialize(new Settings(options,keys.Letters)));
                Tip();
            } else if(kind is "copy" or "save" or "paste") {
                Output(kind,op,obj.GetProperty("text").GetString()!);
            }
        }
        web.CoreWebView2.WebMessageReceived+=(_,e)=>{
            var data=e.WebMessageAsJson;
            window.BeginInvoke(() => { try{Dispatch(data);}catch(Exception ex){Status(ex.Message,true);} });
        };
        refresh=(newText,newTarget)=>{
            target=newTarget;
            Post(new {type="refresh",text=newText,target=target!=0,options,keys=keys.Letters});
        };
        Post(new {type="init",text,target=target!=0,options,keys=keys.Letters});
        async void Output(string kind,Options op,string source)
        {
            if(busy) { Status("上一项还在处理中，请稍后再试",true); return; }
            busy=true;
            try {
                uint seq=Paste.GetClipboardSequenceNumber();
                var result=await engine.Export(source,op);
                if(window.IsDisposed) return;
                string label=op.mode=="pdf" ? "PDF" : $"{result.files.Length} 张图片";
                if(kind=="save") {
                    Status(Save(window,result.files) ? "已保存 "+label : "已取消保存");
                } else if(kind=="copy") {
                    if(seq!=Paste.GetClipboardSequenceNumber()) throw new Exception("剪贴板已更新，取消复制");
                    Paste.Copy(result.files);
                    Status($"已复制 {label}，用 Ctrl + V 粘贴");
                } else {
                    if(Paste.GetForegroundWindow()!=window.Handle || !Hotkeys.WeChat(target)) throw new Exception("微信窗口已变化，请重新打开预览");
                    if(!Hotkeys.SetForegroundWindow(target)) throw new Exception("无法切回微信，请重新打开预览");
                    await Task.Delay(185); // let the chat editor regain keyboard focus
                    await keys.PasteTo.Into(target,seq,result.files);
                    window.Close();
                }
            } catch(Exception ex) {
                Status(ex.Message,true);
                if(!window.ContainsFocus) Message(ex.Message);
            } finally { Finish(); }
        }
    }

    static bool Save(Form window,string[] files)
    {
        var ext=Path.GetExtension(files[0]);
        using var dlg=new SaveFileDialog { Title=files.Length>1?"选择多张图片的文件名前缀":"另存为",
            InitialDirectory=Directory.GetParent(Engine.Home)!.FullName,
            Filter=$"{ext[1..].ToUpper()}|*{ext}", FileName=$"EasyChatShare-{DateTime.Now:yyyyMMdd-HHmmss}{ext}" };
        if(dlg.ShowDialog(window)!=DialogResult.OK) return false;
        if(files.Length==1) File.Copy(files[0],dlg.FileName,true);
        else {
            var names=files.Select((_,i)=>Path.ChangeExtension(dlg.FileName,null)+$"-{i+1:00}.png").ToArray();
            if(names.Any(File.Exists)) throw new Exception("存在同名图片，请换一个名称保存");
            for(int i=0;i<files.Length;i++) File.Copy(files[i],names[i]);
        }
        return true;
    }

    public void Dispose()
    {
        tray.Visible=false;
        tray.Dispose();
        keys.Dispose();
        editor?.Dispose();
        engine.Dispose();
    }
}
