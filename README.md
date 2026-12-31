# EasyChatShare

**让国外 AI 的回答，也能轻松分享给家人和朋友。**

在 ChatGPT 里复制一段回答，切到电脑微信按 **Ctrl + Alt + V**。标题、加粗和表格会排成适合手机阅读的图片，太长就分成几张。你检查好再发送，家人点开图片就能读。

**[下载 Windows x64 版](https://github.com/UnderflowLab/EasyChatShare/releases/latest)** · [查看长图示例](docs/example.png) · [反馈问题](https://github.com/UnderflowLab/EasyChatShare/issues)

*From ChatGPT to WeChat.* Copy an AI answer and paste it into WeChat as phone-friendly images or a PDF. Formatting runs locally on Windows. You decide when to send.

也可以粘贴 Claude、Gemini、Grok 等应用复制出的 Markdown 或纯文本。能还原哪些格式，取决于复制出来的内容。

## 第一次使用

1. 在 GitHub 的 **Releases** 页面下载文件名以 `win-x64.zip` 结尾的程序包。GitHub 自动生成的 `Source code` 压缩包供开发者使用。
2. 完整解压到可写文件夹，双击 `EasyChatShare.exe`。关闭预览后，程序留在系统托盘。
3. 在 AI 应用里复制一段回答，点进 Windows 微信的聊天输入框，按 **Ctrl + Alt + V**，松开按键。看到图片后检查内容，自己决定是否发送。

| 快捷键 | 用途 |
| --- | --- |
| **Ctrl + Alt + V** | 在微信粘贴长图。过长的回答按段落、表格行和列表项分图，依次粘贴 |
| **Ctrl + Alt + P** | 在微信粘贴一份 PDF，适合保留可点击的网页链接 |
| **Ctrl + Alt + E** | 在任意窗口预览剪贴板，编辑原文，调整字号、深浅色、页码和分图长度 |

普通 Ctrl + V 保持原有功能。双击托盘图标可打开预览，右上角可以换快捷键。右键托盘图标可退出。默认不开机自启。

## 家人在微信里看到的长图

下面是一份虚构的家庭野餐计划。原文里的时间表、重点和雨天备选都保留在同一张图里。点击图片可查看原尺寸。

<a href="docs/example.png"><img src="docs/example.png" width="348" alt="聊天长图示例，含集合时间、行程表、分工和雨天备选"></a>

## 排版与隐私

- **按手机宽度排版。** 输出图片宽 1080 像素。过宽的表格会转成逐项排列，跨页时尽量保留完整段落。支持标题、加粗、清单、引用、代码高亮和常见 LaTeX 公式。
- **按需读取剪贴板。** 按快捷键或主动选择预览时才读取。自动粘贴后恢复可备份的原始剪贴板格式，期间复制的新内容优先保留。手动选择「复制图片」或「复制 PDF」则会把结果留在剪贴板里。
- **本地处理。** 不需要 AI 账号、API 密钥或云服务即可排版。程序目录下的 `data` 存放 WebView2 配置、个人设置和 `exports` 临时文件。可用 `EASYCHATSHARE_HOME` 指定其他数据目录。不要公开分享整个安装目录。
- **临时文件。** 每种格式最近一次导出可复用两小时。触发导出时，程序每小时最多检查一次，清理超过 24 小时的临时输出。需要长期保留时请点「保存」。
- **以复制到的文字为准。** 支持 Markdown 和纯文本。源应用复制时丢失的结构无法完全恢复。默认清理部分 AI 内部引用、会话附件链接和网址跟踪参数。远程图片仅显示说明或链接，原附件需单独发送。
- **发送前请核对。** 快捷键只执行粘贴，不会自动发送。请保持目标聊天不变。若快捷键冲突、剪贴板正被占用，或原内容含无法备份的对象，可用预览窗口另存或手动复制。

## 兼容性

适用 Windows x64、桌面版微信和 Edge WebView2 运行时。自包含程序包不要求单独安装 .NET。当前测试版没有数字签名，请核对下载来源与校验值。

开发期间曾用 Windows 微信 4.2.1.57 的文件传输助手验证多图与 PDF 试贴。未测试手机收到图片后的压缩效果。不同 AI 客户端的复制格式可能不同，建议先预览。

## 开源许可

原创部分使用 [MIT 许可](LICENSE)。第三方组件和字体保留各自的[许可与署名](THIRD-PARTY-NOTICES.md)。

## 源码与复测

使用 .NET 10 SDK 和 PowerShell，从仓库根目录执行。首次构建需要访问 NuGet。

```powershell
.\tools\build.ps1 -Package
```

命令会在 `work/package` 下新建独立目录，输出 Windows ZIP 路径和同名的 `.sha256` 校验文件。发布时仅附上 ZIP 与校验文件。第三方组件保留各自许可，前端许可在 `app/web/vendor`，运行时许可在程序包的 `licenses`。

开发时执行以下命令可在 `dist/EasyChatShare` 生成程序，并用内置示例检查长图、公式、表格和 PDF。如果正在使用该目录中的程序，请先从托盘退出。

```powershell
.\tools\build.ps1 -Publish
$exe = (Resolve-Path .\dist\EasyChatShare\EasyChatShare.exe).Path
Start-Process -FilePath $exe -WindowStyle Hidden -Wait -ArgumentList '--bench test\cases.md work\check image pdf'
Get-Content work\check\timings.jsonl
python test\verify.py work\check\EasyChatShare.pdf test\cases.md
```

- `--bench` 使用 UTF-8 文件，不读写剪贴板，跳过导出缓存。重复写入 `image`、`pdf` 可连续计时。PDF 文本检查需要 Python 3 和 pypdf，公式布局及分页另做视觉核对。
- 在交互式桌面执行 `dotnet run -c Release --project test\Bridge.csproj -- work\check` 可验证剪贴板。测试程序会在自己的窗口内短暂替换并恢复剪贴板，运行时需让该窗口保持前台。
- `app/Hotkeys.cs` 和 `app/Paste.cs` 负责快捷键和剪贴板，`app/Engine.cs` 导出文件，`app/web/layout.js` 排版，`app/web/studio.*` 提供预览。离线资源已附带，可用 `python tools/vendor.py` 重新下载并校验。

遇到问题时，欢迎在 Issues 提供系统和微信版本、复现步骤及脱敏的最小示例。请勿上传私人对话、个人联系方式或整个数据目录。
