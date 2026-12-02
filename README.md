# DlutTimetable

一个贴在桌面上的大工周课表小组件：可以帮助高强度使用电脑的你随时关注课程安排，以免错过上课。

<p align="center">
  <img src="src/DlutTimetable.Desktop/Assets/DlutTimetable.png" alt="大工课表图标" width="128" />
</p>

## 实际效果

使用当前课表与桌面壁纸实录。

**桌面常驻**：半透明周课表融入桌面，当前日期和课程安排一眼可见。

![半透明周课表固定在桌面上的实际显示效果](docs/images/desktop-resident.png)

**收起为悬浮球**：点击收起按钮缩成悬浮球，再点击悬浮球展开，回到原来的位置。

![周课表收起为悬浮球并恢复展开的动画](docs/images/minimize-to-ball.gif)

**侧边隐藏**：课表收进屏幕边缘，鼠标移到侧边条时展开，移开后自动收回。

![鼠标移入侧边条展开课表、移出后自动收回的动画](docs/images/edge-docking.gif)

## 能做什么

- 自动跟随当前教学周，点击「今天」可从其他周返回
- 手动刷新本科课表，优先直连学校，连接失败时尝试校外 WebVPN。登录后自动读取，已保存的课表可离线查看
- 固定时可点穿课表操作桌面，解锁后可拖动。也可贴边隐藏或收成悬浮球
- 可调整缩放、玻璃材质和前后景透明度，也可在系统节电时切换为实色背景
- 支持 JSON 导入和导出，可从系统托盘打开，便携版可手动开启登录启动
- 更多功能可以参考release中的`使用说明.md`

## 下载与打开

Windows 11 x64 开发预览从 0.26.2-dev 起提供便携包。下载 `DlutTimetable.zip`，选择「全部解压缩」，打开 `DlutTimetable` 文件夹里的 `Timetable.exe`。也可以为它创建桌面快捷方式。

0.26.1-dev 及更早的发布包不建议使用（如使用，解压后运行 `DlutTimetable.Desktop.exe`。需要安装时运行 `Install.cmd`。）

首次打开后，在「设置 → 数据与账号」里选择从学校刷新或导入 JSON。学校刷新需要 WebView2 Runtime，完成登录后会自动读取课表。手动导入及查看缓存课表可离线使用。
> 一般微软自带WebView2,如果明确提示缺少 WebView2，再从[ 微软官方下载页 ](https://developer.microsoft.com/microsoft-edge/webview2/#download-section)安装 Evergreen Bootstrapper 即可。
> 这是未签名的版本，登录启动使用当前 Windows 用户的启动项，可能被 Windows 设置或组织策略禁用。

## 自己构建

需要仓库固定版本的 .NET SDK 10.0.402。首次可运行 `scripts/bootstrap.ps1`，然后：

```powershell
dotnet build DlutTimetable.slnx -c Release
```

生成独立 Windows 包：

```powershell
./scripts/publish-windows.ps1
```

更多构建和安装说明见 [`docs/BUILD.md`](docs/BUILD.md) 与 [`docs/PORTABLE.md`](docs/PORTABLE.md)。
