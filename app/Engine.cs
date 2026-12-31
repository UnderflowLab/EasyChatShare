using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace EasyChatShare;

record Options(string mode = "image", int font = 18, string theme = "light", int height = 2400,
               bool numbers = true, bool clean = true)
{
    public Options Checked() => this with {
        font = Math.Clamp(font, 14, 26), height = Math.Clamp(height, 900, 4500),
        mode = mode == "pdf" ? "pdf" : "image", theme = theme == "dark" ? "dark" : "light"
    };
}

sealed class Engine : IDisposable
{
    const string Site = "https://easychatshare.invalid/";
    sealed class Offscreen : Form
    {
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000080; return p; } // no activation or task switcher
        }
    }
    readonly Offscreen host = new() { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None,
        StartPosition = FormStartPosition.Manual, Location = new(-30000, -30000), ClientSize = new(450,900) };
    readonly WebView2 renderer = new() { Dock = DockStyle.Fill };
    readonly Task<CoreWebView2Environment> environment;
    readonly string cache;
    readonly Dictionary<string,(string fingerprint,Options op,string[] files)> recent = new();
    DateTime nextPurge;
    CoreWebView2 core => renderer.CoreWebView2;
    public Task Ready { get; }
    public static readonly string Home = Path.GetFullPath(Environment.GetEnvironmentVariable("EASYCHATSHARE_HOME")
        ?? Path.Combine(AppContext.BaseDirectory, "data"));

    public Engine()
    {
        cache = Directory.CreateDirectory(Path.Combine(Home, "exports")).FullName;
        environment = CoreWebView2Environment.CreateAsync(null, Path.Combine(Home, "browser"),
            new("--disable-background-networking --disable-renderer-backgrounding --disable-background-timer-throttling --disable-backgrounding-occluded-windows --disable-features=CalculateNativeWinOcclusion"));
        host.Controls.Add(renderer);
        host.Show();
        Ready = Prepare();
    }

    async Task Prepare()
    {
        await Load(renderer,"index.html");
        await LayoutAsync("# EasyChatShare\n\n**数学与科学**",new());
        await Dev("Page.captureScreenshot", new { format="png", optimizeForSpeed=true });
    }

    // Retain drafts long enough for WeChat to finish using the referenced files.
    void Purge()
    {
        if(DateTime.UtcNow < nextPurge) return;
        nextPurge=DateTime.UtcNow.AddHours(1);
        _=Task.Run(() => {
            try {
                foreach(var d in new DirectoryInfo(cache).EnumerateDirectories()) {
                    if(d.LastWriteTimeUtc>DateTime.UtcNow.AddDays(-1) || !Guid.TryParseExact(d.Name,"N",out _)
                        || d.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    foreach(var f in d.EnumerateFiles("EasyChatShare*"))
                        if(f.Extension is ".pdf" or ".png") f.Delete();
                    if(!d.EnumerateFileSystemInfos().Any()) d.Delete();
                }
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        });
    }

    public async Task Load(WebView2 view, string file)
    {
        await view.EnsureCoreWebView2Async(await environment);
        var web = view.CoreWebView2;
        web.SetVirtualHostNameToFolderMapping("easychatshare.invalid", Path.Combine(AppContext.BaseDirectory,"web"),
            CoreWebView2HostResourceAccessKind.DenyCors);
        web.Settings.AreDefaultContextMenusEnabled = false;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.AreBrowserAcceleratorKeysEnabled = false;
        web.Settings.IsPinchZoomEnabled = web.Settings.IsZoomControlEnabled = false;
        web.Settings.IsStatusBarEnabled = web.Settings.IsPasswordAutosaveEnabled = web.Settings.IsGeneralAutofillEnabled = false;
        web.Settings.IsWebMessageEnabled = view != renderer;
        web.NavigationStarting += (_, e) => e.Cancel = e.Uri != Site + file;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        web.NavigationCompleted += (_,e) => {
            if (e.IsSuccess) ready.TrySetResult();
            else ready.TrySetException(new Exception("页面载入失败 " + e.WebErrorStatus));
        };
        web.Navigate(Site + file);
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(12));
        if (view == renderer)
            await Dev("Emulation.setDeviceMetricsOverride",new {width=450,height=900,deviceScaleFactor=1,mobile=false});
    }

    record Photo(byte[] data);
    record Page(int x, int y, int width, int height);
    record Layout(Page[] pages, int[] overflow, int ms);
    public record Output(string[] files, int layoutMs, int totalMs);
    Task<string> Dev(string api, object options) => core.CallDevToolsProtocolMethodAsync(api,JsonSerializer.Serialize(options)).WaitAsync(TimeSpan.FromSeconds(6));
    async Task<Layout> LayoutAsync(string text, Options op)
    {
        var json = JsonSerializer.Serialize(new {text,op.mode,op.font,op.theme,op.numbers,op.clean,
            height = op.mode == "pdf" ? 900 : op.height});
        var data = await Dev("Runtime.evaluate", new { expression = $"window.render({json})", awaitPromise=true, returnByValue=true });
        using var r = JsonDocument.Parse(data);
        if (!r.RootElement.GetProperty("result").TryGetProperty("value",out var result))
            throw new Exception("排版失败，请检查原文后重试");
        var layout = result.Deserialize<Layout>()!;
        if (layout.pages.Length == 0) throw new Exception("没有可排版的文字");
        if (layout.overflow.Length != 0) throw new Exception("第 " + string.Join("、",layout.overflow) + " 页内容溢出，请减小字号");
        return layout;
    }

    public async Task<Output> Export(string text, Options options, string? folder = null)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new Exception("请先复制一段文字");
        if (text.Length > 400_000) throw new Exception("内容超过 40 万字符，请分段处理");
        var sw = Stopwatch.StartNew();
        await Ready;
        var op = options.Checked();
        Purge();
        var fingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
        if(folder==null && recent.TryGetValue(op.mode,out var hit) && hit.fingerprint==fingerprint &&
            hit.op==op && hit.files.All(File.Exists) && File.GetCreationTimeUtc(hit.files[0])>DateTime.UtcNow.AddHours(-2))
            return new(hit.files,0,(int)sw.ElapsedMilliseconds);
        var layout = await LayoutAsync(text, op);
        int layoutMs = (int)sw.ElapsedMilliseconds;
        string dir = Directory.CreateDirectory(folder ?? Path.Combine(cache,Guid.NewGuid().ToString("N"))).FullName;
        string[] files;
        if (op.mode == "pdf")
        {
            files = [Path.Combine(dir, "EasyChatShare.pdf")];
            var settings = core.Environment.CreatePrintSettings();
            settings.PageWidth = 450.0/96;
            settings.PageHeight = 900.0/96;
            settings.MarginBottom = settings.MarginTop = settings.MarginLeft = settings.MarginRight = 0;
            settings.ShouldPrintBackgrounds = true;
            if (!await core.PrintToPdfAsync(files[0],settings)) throw new Exception("PDF 生成失败，请重试");
        }
        else
        {
            files = new string[layout.pages.Length];
            var write = Task.CompletedTask;
            for (int i=0; i<files.Length; i++)
            {
                var p = layout.pages[i];
                files[i] = Path.Combine(dir,"EasyChatShare-"+(i+1).ToString(files.Length<100?"D2":"D4")+".png");
                var shot = await Dev("Page.captureScreenshot", new {
                    format="png", captureBeyondViewport=true, optimizeForSpeed=true,
                    clip=new { p.x,p.y,p.width,p.height,scale=2.4 }
                });
                await write;
                string path = files[i];
                write = Task.Run(() => File.WriteAllBytes(path, JsonSerializer.Deserialize<Photo>(shot)!.data));
            }
            await write;
        }
        if(folder==null) recent[op.mode]=(fingerprint,op,files);
        return new(files,layoutMs,(int)sw.ElapsedMilliseconds);
    }

    public void Dispose() => host.Dispose();
}
