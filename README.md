# 轻译 QuickTranslate

在 Windows x64 上，选中一段可公开的文字，**按住 Ctrl，快速按两次 C**。也可以完整地按两次 `Ctrl+C`。程序会在鼠标附近打开 Google 翻译，自动识别源语言，默认译为简体中文。可在网页中更换目标语言。

**连按两次 Ctrl+C 会把本次复制的文字发送给 Google。** 部分编辑器会在没有选区时复制整行。请先选定可公开内容，避免在受限代码、客户资料、日志、凭据或个人信息上使用。程序无法判断文字的保密等级。在敏感环境中可从托盘菜单取消勾选“连按两次 Ctrl+C 翻译选中文字”或退出程序。

## 从源码构建

从 GitHub 下载源码 ZIP 并解压，或克隆仓库。在 Windows x64 上准备支持 C# 9 的 .NET SDK 和 .NET Framework 4.7.2 目标包。首次构建需要访问 NuGet 以还原 WebView2 依赖。

使用 Visual Studio 2019 16.11 或更新版本时，请安装“.NET 桌面开发”工作负载，打开 `QuickTranslate.sln`，选择 `Release`，然后生成解决方案。

也可以在包含 `QuickTranslate.sln` 的目录中打开 PowerShell，运行以下命令。

```powershell
dotnet build QuickTranslate.sln -c Release -warnaserror
```

构建成功后，运行 `src\QuickTranslate\bin\Release\net472\QuickTranslate.exe`。如需复制到其他电脑，请复制整个 `net472` 目录，保留其中的 DLL、配置文件和子目录。

## 运行

1. 运行 `QuickTranslate.exe` 需要 .NET Framework 4.7.2 或更高版本、[Microsoft Edge WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/) 和能访问 [Google 翻译](https://translate.google.com/) 的网络。
2. 首次启动显示空白翻译页。若仅需后台运行，可用 `QuickTranslate.exe --tray` 启动。不会修改开机启动设置。
3. 在 Keil 等应用中选中文字，保持同一前台窗口，连按两次 `Ctrl+C`。两次 C 按下的间隔须小于 350 毫秒，每次按住 C 也须小于 350 毫秒。左右 Ctrl 均可，第二次松开 C 后触发。单次复制或单独双击 Ctrl 不弹窗，夹杂其他按键或长按自动重复会取消识别。
4. 弹窗默认使用 720 × 320 的精简布局，窗口可拖动和缩放。点标题栏的“原版”或“精简”可以切换页面布局，保留当前文字和语言选择。底部仅在有异常提示时出现。
5. 按 Esc、点击外部、关闭或最小化弹窗都可返回托盘。标题栏的加号可以打开空白翻译页。左键点击托盘图标或再次启动程序可打开手动输入页。右键菜单可暂停快捷键或退出。

## 取词范围和排查

- Windows Raw Input 不拦截复制。第一次只记录剪贴板序号，第二次才尝试读取。仅接受序号已变化且剪贴板所有者属于原前台进程的文本。应用不会模拟按键或写入剪贴板。原应用的正常复制操作仍会更新剪贴板。
- 若无法确认本次复制的文本，则尝试从原窗口的 UI Automation 控件直接读取选区。两种方式都不使用旧剪贴板文本。文本上限为 5,000 个 UTF-16 代码单元。焦点控件标记为密码输入、取词超过 600 毫秒或没有有效文字时，可以手动输入。取词期间切换前台窗口会取消弹窗。
- 可先用 `Good morning` 测试。提示“未获取到本次复制的文字或有效选区”时，请检查原程序能否正常复制文字。提示“已获取 … 个字符，网页未能自动填入”时，请检查网页是否正常加载，并在确认内容可公开后手动粘贴。
- 精简布局会隐藏 Google 顶栏、翻译类型导航、历史记录和收藏入口。若网页结构不匹配，程序会保留原版网页。若发现某个控件显示异常，可点击“原版”恢复网页布局。
- 只允许直接导航到 HTTPS 的 `translate.google.com`。网页输入框结构变化、网络限制或站点要求跳转时，可能需要手动输入或重试。程序使用独立的 WebView2 InPrivate 会话，不写入原文或译文日志。浏览器运行数据目录为 `%LOCALAPPDATA%\QuickTranslate\WebView2`。隐私模式不阻止 Google 处理在线提交的内容。
