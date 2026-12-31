using System.Diagnostics;
using System.Text.Json;

namespace EasyChatShare;

static class App
{
    [STAThread] static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if(args.Length>=3 && args[0]=="--bench") {
            Application.Idle += Start;
            Application.Run();
            async void Start(object? s,EventArgs e) {
                Application.Idle-=Start;
                string dir=Directory.CreateDirectory(args[2]).FullName;
                string log=Path.Combine(dir,"timings.jsonl");
                try {
                    string text=File.ReadAllText(args[1]);
                    var sw=Stopwatch.StartNew();
                    using var engine=new Engine();
                    await engine.Ready;
                    File.WriteAllText(log,JsonSerializer.Serialize(new { ready=sw.ElapsedMilliseconds })+"\n");
                    foreach(var mode in args.Length>3 ? args[3..] : new[]{"image","pdf"}) {
                        var res=await engine.Export(text,new Options(mode),dir);
                        File.AppendAllText(log,JsonSerializer.Serialize(new {mode,res.layoutMs,res.totalMs,count=res.files.Length})+"\n");
                    }
                } catch(Exception ex) {File.AppendAllText(log,ex.ToString());Environment.ExitCode=1;}
                finally { Application.ExitThread(); }
            }
            return;
        }
        using var mutex=new Mutex(true,@"Local\EasyChatShare.Desktop",out bool first);
        if(!first) { Hotkeys.ActivateExisting(); return; }
        Desktop? desktop=null;
        Application.Idle+=Boot;
        Application.Run();
        desktop?.Dispose();
        async void Boot(object? s,EventArgs e)
        {
            Application.Idle-=Boot;
            try {
                desktop=new Desktop();
                string? text=args.Length>1 && args[0]=="--preview" ? File.ReadAllText(args[1]) : null;
                await desktop.Run(args.Contains("--tray"),text);
            } catch(Exception ex) {
                MessageBox.Show(ex.Message,"EasyChatShare 启动失败",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                Application.ExitThread();
            }
        }
    }
}
