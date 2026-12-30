<h1 align="center">Lilith Music Bar</h1>

<p align="center">Windows 11 网易云音乐桌面歌词与播放控制<br><sub>NetEase Cloud Music lyrics for Windows · Floating island / Taskbar / PowerToys Dock</sub></p>
<p align="center">
  <a href="https://github.com/ECHOGC/Lilith-Music-Bar/releases/latest"><strong>下载 Windows x64 版</strong></a>
  · <a href="#上手">上手</a>
  · <a href="#歌词与隐私">歌词与隐私</a>
  · <a href="#从源码构建">从源码构建</a>
</p>

<p align="center">
  <img src="./strip.png" width="680" alt="Lilith Music Bar 顶栏，显示曲目、当前歌词、进度和播放控制" />
</p>

Lilith Music Bar 通过 Windows 媒体会话连接网易云音乐。默认以悬浮岛显示，可以自由拖到桌面任意位置。喜欢把桌面留空时，右键切换到 Windows 任务栏或 PowerToys 顶栏。三种模式均使用独立窗口，无需管理员权限。

<p align="center">
  <img src="./panel.png" width="48%" alt="展开歌词，点击当前句即可校准" />
  <img src="./options.png" width="48%" alt="全透明主题的面板透明度、背景模糊、歌词导入与联网开关" />
</p>
<p align="center"><sub>界面预览使用程序生成的唱片图标和虚构曲目。</sub></p>

## 上手

1. 在 Windows 11 x64 上打开网易云音乐桌面版，播放一首歌。使用悬浮岛或任务栏模式时，无需安装 PowerToys。
2. 下载 [LilithMusicBar.exe](https://github.com/ECHOGC/Lilith-Music-Bar/releases/latest/download/LilithMusicBar.exe)，放在固定位置，以普通用户身份运行。发布文件未签名，可用 `Get-FileHash .\LilithMusicBar.exe -Algorithm SHA256` 与发布页校验值核对。
3. 右键音乐条，选择「导入 LRC」。如果没有本地文件，可以点击「歌词来源」并确认开启网易云在线匹配。

## 三种显示位置

| 右键选择 | 位置与行为 |
| --- | --- |
| **悬浮岛** | 拖动封面或文字，松手即停，不吸附窗口或屏幕边缘。重启后恢复位置。 |
| **Windows 任务栏** | 在主屏水平任务栏上寻找空位。如果图标较多或无法确认空位，音乐条改放在任务栏旁。它是独立悬浮窗，不占用系统固定槽位。 |
| **PowerToys 顶栏** | 在 PowerToys 命令面板中启用「快捷栏（预览）」，固定在屏幕顶部并留出一段空位。音乐条会跟随顶栏。 |

任务栏或顶栏持续不可用时会临时切到悬浮岛，原位置恢复后自动返回。三种模式分别记住位置。持续全屏时音乐条会隐藏，退出全屏后恢复。点击 NoSlackPets 桌宠时会保持显示。

## 操作

| 操作 | 效果 |
| --- | --- |
| 单击封面、文字或右侧箭头 | 展开或收起歌词面板 |
| 拖动封面或文字 | 悬浮岛可上下左右移动，另外两种模式可在可用范围内左右移动 |
| 单击上一首、播放或暂停、下一首 | 控制网易云音乐，忽略其他播放器 |
| 单击歌词中的某一句 | 把歌词对齐到这一句，歌曲播放进度保持不变 |
| 在音乐条上滚动滚轮 | 每格校准半秒 |
| 右键音乐条或点面板的「···」 | 切换界面主题、导入歌词、恢复居中或退出 |

### 界面主题

右键音乐条，在「界面主题」上悬停即可预览。点击保存，移开鼠标或关闭面板会撤销未保存的预览。音乐条、歌词面板和设置面板共用主题，播放按钮、当前句高亮和选中标记一起更新。已有专辑封面保持原色。

| 主题 | 音乐条与展开面板 |
| --- | --- |
| 深色胶囊 | 深色渐变搭配珊瑚色控件 |
| 单色透明 / 跟随 Dock | 悬浮岛和任务栏使用单色控件。PowerToys 顶栏模式下随 Dock 切换深浅，展开时也跟随支持的材质 |
| 全透明 | 音乐条无底色，可单独调节展开面板的透明度和背景模糊 |
| 亚克力 / 云母 / 云母 Alt | 使用 Windows 原生材质，分别搭配冰蓝、雾蓝和淡紫色控件 |

系统关闭透明效果、启用高对比度或材质不可用时，原生材质会回退到同色系底纹。升级可沿用旧版的背景偏好。

### 调节全透明面板

右键音乐条，点击「全透明」。主题下方会出现两个滑块。拖动时可以直接看效果，松手后自动保存。点「返回歌词」查看同样的背景。

- **面板透明度**从 0% 的不透明底色到 100% 的透明底色。文字、封面和按钮保持清晰。
- **背景模糊**调节 Windows 原生毛玻璃层的混合比例。0% 关闭模糊，100% 使用完整的磨砂效果。底色太深时，先提高透明度，更容易看出差别。
- **重置**恢复透明度 23%、背景模糊 0%。只重置这两项，保留位置和歌词设置。

切换主题后再选回「全透明」，两项设置会保留。若背景模糊显示「不可用」，仍可调整底色。可以在 Windows 设置的「个性化 → 颜色」中检查透明效果。系统恢复支持后，重新打开面板即可继续使用。

### 歌词同步

同步取决于播放器是否提供有效的媒体时间轴。没有时间轴时，音乐条从连接或切歌开始计时。中途加入或拖动播放进度后，点选当前句即可重新对齐。

## 歌词与隐私

- **默认仅本地匹配**。把 `歌手 - 歌名.lrc`、`歌名 - 歌手.lrc` 或 `歌名.lrc` 放入设置里的「歌词文件夹」，然后点「重新匹配」。也会在当前用户的音乐目录及其 Lyrics、CloudMusic、CloudMusic\Lyric 子目录中按文件名查找。支持 UTF-8 和 GBK，单个文件上限 1 MiB。
- **联网由你开启**。仅在本地歌词缺失时，向 `https://music.163.com` 发送歌名和歌手进行搜索，必要时仅用歌名重试，再用匹配到的歌曲编号查询歌词。服务方会收到连接 IP。专辑名在本地用于匹配。不发送本地歌词、封面或文件路径，不使用账号 Cookie，不下载音频。接口变化或网络受限时仍可导入 LRC。
- **在线歌词只缓存在内存中**。关闭在线匹配会取消待处理的查询并清空缓存，已经发出的请求无法撤回。应用不提供遥测或自动上传日志的功能。
- **窗口定位**只在本机处理。任务栏模式读取系统任务栏控件的布局边界，用于判断空位。顶栏模式读取 PowerToys 外观设置。应用不注入 Explorer 或播放器，不保存桌面截图。
- **本地数据**位于 `%LOCALAPPDATA%\LilithMusicBar`。显示模式、位置、背景和联网偏好保存在 `preferences.ini`，导入的文件和替换备份在 `Lyrics`。启动出错时的 `last-error.txt` 只记录异常类型和错误码。提交问题前请先遮住截图中的个人信息。

## 启动与退出

程序不自行注册登录启动。需要自启时，按 Win + R，输入 `shell:startup`，把程序的**快捷方式**放进去。右键音乐条选择「退出音乐条」可结束运行。移除快捷方式和可执行文件即可卸载，删除本地数据前请先备份导入的歌词。

## 从源码构建

使用 Windows 11 x64、64 位 PowerShell、系统的 .NET Framework 4.x C# 编译器、WPF 和 Windows 元数据。构建脚本不下载依赖。在仓库根目录运行以下命令。

```powershell
.\Build.ps1
.\bin\Release\LilithMusicBar.exe
```

在交互式 Windows 桌面运行界面和行为检查。检查程序使用独立的测试目录，模拟歌词和标题，不会改写正式版偏好。

```powershell
.\Build.ps1 -TestBuild
$test = Start-Process .\bin\Checks\LilithMusicBar.Checks.exe -Wait -PassThru
if ($test.ExitCode -ne 0) { throw 'Checks failed' }
Get-Content .\bin\Checks\TestData\result.txt
```

测试覆盖三种位置的保存与恢复、拖动、任务栏空位、不同缩放下的面板边界、联网默认值、六种主题、全透明面板滑块与重置、模糊降级、预览还原、Dock 深浅切换、面板材质释放、LRC 计时、全屏与快捷栏可见性变化。若没有运行 NoSlackPets，会跳过对应的窗口测试。Windows 或 PowerToys 升级有可能改变窗口布局，影响空位判断或顶栏定位。这时可以先切回悬浮岛。

## 参与项目

欢迎通过 [Issues](https://github.com/ECHOGC/Lilith-Music-Bar/issues) 反馈问题。提交前请参考 [贡献指南](CONTRIBUTING.md)。涉及隐私或安全的问题请先阅读 [安全说明](SECURITY.md)。

[更新记录](CHANGELOG.md) · [MIT 许可证](LICENSE) · [Windows 构建](https://github.com/ECHOGC/Lilith-Music-Bar/actions)

<sub>独立社区项目，与 Microsoft、PowerToys 或网易云音乐无隶属关系。许可证适用于本项目代码和随附原创资源，歌曲、歌词及专辑封面归各自权利人所有。</sub>
