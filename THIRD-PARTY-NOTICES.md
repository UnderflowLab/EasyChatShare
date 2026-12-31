# EasyChatShare 第三方组件与许可

以下组件保留各自的版权和许可。随附的英文许可文件包含完整条款、署名和免责声明。

## 离线排版

源码中的 `app/web/vendor/` 对应 Windows 压缩包中的 `web/vendor/`。表中的文件名均相对于该目录。

| 组件 | 用途和打包方式 | 许可及随附文件 |
| --- | --- | --- |
| [Marked 18.4.5](https://www.npmjs.com/package/marked/v/18.4.5) | 解析 Markdown。将 UMD 文件改名为 `marked.min.js`，移除调试映射注释 | MIT，另含 Markdown 的 BSD 声明。`marked-LICENSE.txt` |
| [DOMPurify 3.5.2](https://www.npmjs.com/package/dompurify/v/3.5.2) | 清理 HTML。原样分发 `dist/purify.min.js` | 上游提供 Apache-2.0 或 MPL-2.0 任选。本项目按 Apache-2.0 分发，保留 `dompurify-LICENSE.txt` 和 `dompurify-LICENSE-MPL.txt` |
| [highlight.js 11.13.0](https://www.npmjs.com/package/@highlightjs/cdn-assets/v/11.13.0) | 代码高亮。将核心模块导出到 `window.hljs`，合并 11 种语言的语法定义 | BSD-3-Clause，`highlight-LICENSE.txt` |
| [KaTeX 0.19.6](https://www.npmjs.com/package/katex/v/0.19.6) | 数学公式。保留原版脚本，样式表只引用 WOFF2 字体 | MIT，`katex-LICENSE.txt` |
| KaTeX 数学字体 | `fonts/` 下 20 个原版 WOFF2 文件。版权归 Design Science, Inc. 和 Khan Academy 所有 | [SIL Open Font License 1.1](https://openfontlicense.org/open-font-license-official-text/)，`katex-fonts-LICENSE.txt` 列出保留字体名和完整许可 |

源码中的 `tools/vendor.py` 固定了上述资源的版本和 SHA-512 校验值，可重新生成前端文件和许可。

## Windows 程序包

自包含版本在 `licenses/` 下按 NuGet 包名保存随附声明。

| 组件 | 许可 | 压缩包中的目录和文件 |
| --- | --- | --- |
| [Microsoft.Web.WebView2 SDK 1.0.4402.50](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4402.50) | BSD 三条款 | `Microsoft.Web.WebView2/` 下的 `LICENSE.txt`、`NOTICE.txt` |
| [.NET 10 运行时](https://www.nuget.org/packages/Microsoft.NETCore.App.Runtime.win-x64) | MIT 及随附第三方声明 | `Microsoft.NETCore.App.Runtime.win-x64/` 下的 `LICENSE.TXT`、`THIRD-PARTY-NOTICES.TXT` |
| [.NET 10 Windows 桌面运行时](https://www.nuget.org/packages/Microsoft.WindowsDesktop.App.Runtime.win-x64) | MIT | `Microsoft.WindowsDesktop.App.Runtime.win-x64/` 下的 `LICENSE` |

程序包随附 WebView2 SDK 的控件和加载器。运行时使用电脑上单独安装的 [Microsoft Edge WebView2 Runtime](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution)。
