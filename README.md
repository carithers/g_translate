# 轻译 QuickTranslate

在 Windows x64 上，选中一段可公开的文字，**按住 Ctrl，快速按两次 C**。也可以完整地按两次 `Ctrl+C`。程序会在鼠标附近打开 Google 翻译，自动识别源语言，默认译为简体中文。可在网页中更换目标语言。

**连按两次 Ctrl+C 会把本次复制的文字发送给 Google。** 部分编辑器会在没有选区时复制整行。请先选定可公开内容，避免在受限代码、客户资料、日志、凭据或个人信息上使用。程序无法判断文字的保密等级。在敏感环境中可从托盘菜单取消勾选“连按两次 Ctrl+C 翻译选中文字”或退出程序。

## 运行

1. 将压缩包完整解压到本地目录，保留所有 DLL 和子目录，运行 `QuickTranslate.exe`。需要 .NET Framework 4.7.2 或更高版本、[Microsoft Edge WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/) 和能访问 [Google 翻译](https://translate.google.com/) 的网络。
2. 首次启动显示空白翻译页。若仅需后台运行，可用 `QuickTranslate.exe --tray` 启动。不会修改开机启动设置。
3. 在 Keil 等应用中选中文字，保持同一前台窗口，连按两次 `Ctrl+C`。两次 C 按下的间隔须小于 350 毫秒，每次按住 C 也须小于 350 毫秒。左右 Ctrl 均可，第二次松开 C 后触发。单次复制或单独双击 Ctrl 不弹窗，夹杂其他按键或长按自动重复会取消识别。
4. 按 Esc、点击外部、关闭或最小化弹窗都可返回托盘。标题栏的加号可以打开空白翻译页。左键点击托盘图标或再次启动程序可打开手动输入页。右键菜单可暂停快捷键或退出。

## 取词范围和排查

- Windows Raw Input 不拦截复制。第一次只记录剪贴板序号，第二次才尝试读取。仅接受序号已变化且剪贴板所有者属于原前台进程的文本。应用不会模拟按键或写入剪贴板。原应用的正常复制操作仍会更新剪贴板。
- 若无法确认本次复制的文本，则尝试从原窗口的 UI Automation 控件直接读取选区。两种方式都不使用旧剪贴板文本。文本上限为 5,000 个 UTF-16 代码单元。焦点控件标记为密码输入、取词超过 600 毫秒或没有有效文字时，可以手动输入。取词期间切换前台窗口会取消弹窗。
- 可先用 `Good morning` 测试。提示“未获取到本次复制的文字或有效选区”时，请检查原程序能否正常复制文字。提示“已获取 … 个字符，网页未能自动填入”时，请检查网页是否正常加载，并在确认内容可公开后手动粘贴。
- 只允许直接导航到 HTTPS 的 `translate.google.com`。网页输入框结构变化、网络限制或站点要求跳转时，可能需要手动输入或重试。程序使用独立的 WebView2 InPrivate 会话，不写入原文或译文日志。浏览器运行数据目录为 `%LOCALAPPDATA%\QuickTranslate\WebView2`。隐私模式不阻止 Google 处理在线提交的内容。

## 构建与测试

使用 Visual Studio 2019 16.11 或更新版本，安装 .NET 桌面开发工作负载、.NET Framework 4.7.2 目标包和支持 C# 9 的 .NET SDK，打开 `QuickTranslate.sln`。在项目根目录也可用 PowerShell 执行以下命令。

```powershell
dotnet build QuickTranslate.sln -c Release -warnaserror
$tests = '.\tests\QuickTranslate.Tests\bin\Release\net472\QuickTranslate.Tests.exe'
& $tests
```

构建输出在 `src\QuickTranslate\bin\Release\net472`。无参数测试检查手势判定、剪贴板序号和来源校验、受限长度的文本读取与导航限制。剪贴板测试使用进程内样本，不读写系统剪贴板。下列测试会创建窗口并使用网络，请先退出已运行的轻译。

| 命令 | 检查内容 |
| --- | --- |
| `& $tests --tray` | 后台启动、托盘可见属性、Raw Input 注册、二次唤起信号和关闭后常驻 |
| `& $tests --components` | 从测试控件的真实 UIA 提供程序读取选区，验证空选区、长度边界、密码框、网页翻译、隐藏再打开和多行文字。无需取得系统前台 |
| `& $tests --online` | 额外要求示例窗口取得系统前台，经实际焦点路径取词，再验证网页翻译。测试时保持示例窗口处于前台 |

网页测试仅提交固定的公开示例。上述测试不模拟全局物理按键。交互验收时请在常用应用中验证按住 Ctrl 连按两次 C、两次完整 Ctrl+C、单次复制不误触发、Esc 和点击外部隐藏、托盘退出以及多屏缩放。
