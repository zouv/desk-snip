<div align="center">

<img src="docs/icons/desksnip-frosted-256.png" width="128" height="128" alt="DeskSnip 应用图标" />

# DeskSnip

**截图 · 标注 · 钉图 · OCR · 长截图 · 录屏，面向 Windows 的桌面效率工具。**
**本地运行、常驻托盘，用一套快捷键完成从截图到录屏的日常流程。**

[![Release](https://img.shields.io/github/v/release/zouv/desk-snip?label=release&color=2f81f7)](https://github.com/zouv/desk-snip/releases/latest)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20x64-0078D4?logo=windows&logoColor=white)](#系统要求)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?logo=dotnet&logoColor=white)](#系统要求)
[![License](https://img.shields.io/badge/license-not%20chosen-lightgrey)](#许可证)
[![PRs Welcome](https://img.shields.io/badge/PRs-welcome-brightgreen)](#参与贡献)

</div>

DeskSnip 是一款运行在 Windows 10 / 11 x64 上的截图、标注、钉图、OCR / 长截图与区域录屏工具。它独立实现 [PixPin](https://pixpin.cn/docs) 公开手册中的常用操作流程，适合希望自行维护、按日常使用习惯扩展工作流的用户。

> **项目状态**：当前版本 `0.5.4`（2026-11-30）。已交付 B1–B8 常用子集；完整桌面交互、真实设备与具体识别服务质量仍待人工验收。详见 [更新日志](CHANGELOG.md) 与 [路线图](ROADMAP.md)。

## 目录

- [功能特性](#功能特性)
- [快速开始](#快速开始)
- [使用](#使用)
- [命令参考（manager.sh）](#命令参考managersh)
- [Windows 双击脚本](#windows-双击脚本)
- [项目结构](#项目结构)
- [文档](#文档)
- [数据与隐私](#数据与隐私)
- [已知限制](#已知限制)
- [参与贡献](#参与贡献)
- [许可证](#许可证)
- [致谢](#致谢)

## 功能特性

### 截图与标注

- 冻结桌面后矩形、椭圆、自由轮廓或多边形选区；移动鼠标自动识别窗口与 UI 元素，`Tab` 在元素与窗口间切换。
- 八向控制点缩放、方向键 1 px 微调、`Shift` 收缩边 / `Ctrl` 扩展边、宽高与坐标输入、像素放大镜与辅助线。
- 二十种标注工具：形状、箭头、折线、画笔、高亮、文字、序号、马赛克、遮挡、橡皮擦、聚光/放大等；支持选择、复制、撤销/重做、样式重编辑与按工具变化的子操作栏。
- 输出 PNG / JPEG / BMP / TIFF；支持本地隐私遮挡、二维码识别、截图预设与延时截图。
- `C` 复制颜色、`Alt+C` 复制坐标，支持 RGB / BGR / HEX / HSV / HSL 等颜色格式。

### 钉图

- `Ctrl+Alt+P` 钉住剪贴板内容（图片或转为图片的文本）；也可从编辑器、历史记录或图片右键菜单创建钉图。
- 普通滚轮按“滚轮缩放步长”的整数刻度缩放，`Alt` 精细缩放，`Ctrl+滚轮` 调整透明度，中键还原或切回。
- 右键菜单提供复制、保存、继续标注、旋转/镜像、灰度/反色、识别、置顶、锁定与鼠标穿透。
- 支持多选、分组、批量显隐/关闭/恢复、移回屏幕、启动恢复与独立的历史记录。
- `Space` 就地标注，标记列表与主/子工具栏和截图标注保持一致。

### OCR 与长截图

- 使用 Windows 已安装语言的离线 OCR（`Shift+C`），提供校对窗口与 UTF-8 导出。
- 长截图（`L`）在选区旁显示长图面板，滚动时自动采集拼接；支持纵横方向、重叠调整、失败恢复与 `Ctrl+T` 钉图。
- 联网识别通过可配置的 JSON 协议服务处理文字、翻译、表格、公式与文档，结果可结构化编辑和导出。

### 区域录屏

- `Ctrl+Alt+R` 录制 MP4 / GIF / WebP，最高 60 FPS，支持系统声音与麦克风两路音轨、倒计时与暂停。
- 录制前和录制中均可标注；停止后打开紧凑回放编辑器，支持剪辑、倍速、音量、复制与保存。
- 普通模式延迟落盘，快捷模式直接输出；支持录制恢复与最终硬件导出（需本机 FFmpeg）。

### 设置与系统集成

- 15 类设置导航，可配置快捷键、动作、鼠标组合、全局鼠标、忽略进程、主题与可移植配置。
- 界面支持简体中文、English 与跟随系统，保存后立即切换并记住选择。
- 托盘常驻、开机启动、图像文件右键菜单、单实例协作与全局鼠标框选。

## 快速开始

### 系统要求

- Windows 10 / 11 x64。
- .NET Framework 4.8（Windows 10 1903+ 与 Windows 11 通常已自带）。
- 屏幕录制、音频与 WebP 等功能需要本机媒体组件；高级导出需自行安装 FFmpeg。

### 下载运行

1. 打开 [最新 Release](https://github.com/zouv/desk-snip/releases/latest)。
2. 选择下载：
   - `DeskSnip_<version>_win-x64-setup.exe`：安装版，per-user 安装到 `%LOCALAPPDATA%\Programs\DeskSnip`，无需管理员权限，提供开始菜单 / 可选桌面快捷方式与卸载入口。
   - `DeskSnip_<version>_win-x64-unpack.zip`：免安装版，解压后双击 `DeskSnip.exe`。

> [!NOTE]
> 请整体移动或复制解压后的文件夹，不要只移动 exe。程序启动后默认只在托盘运行，可从托盘菜单“打开主界面”打开主窗口。

### 从源码构建

开发环境需要 Windows、[.NET SDK](https://dotnet.microsoft.com/download)、.NET Framework 4.8 Developer Pack、Git Bash，以及 Windows PowerShell 5.1 或 PowerShell 7。

```bash
git clone https://github.com/zouv/desk-snip.git
cd desk-snip

sh manager.sh doctor    # 检查 .NET SDK / PowerShell / 目标框架
sh manager.sh dev       # 构建 Debug 并启动窗口
sh manager.sh verify    # 测试 + 严格编译 + 文档体检
sh manager.sh package   # 打包到 dist/dev 与 dist/release
```

构建与运行仅支持 Windows；其它系统可使用 `sh manager.sh help` 与 `sh manager.sh check-docs`。

## 使用

### 常用快捷键

| 快捷键 | 功能 |
|---|---|
| `Ctrl+Alt+A` | 开始截图 |
| `Ctrl+Alt+P` | 钉住剪贴板内容（图片或文本） |
| `Ctrl+Alt+R` | 开始录屏；录制中暂停 / 继续 |
| `Enter` / 双击选区 | 确认截图并复制 |
| `Ctrl+C` / `Ctrl+S` / `Ctrl+T` | 复制 / 保存 / 钉图 |
| `Esc` | 取消当前操作或退出截图 |
| `C` / `Alt+C` | 复制颜色 / 复制坐标 |
| `Shift+C` | 本地 OCR |
| `L` | 长截图 |
| `G` | 截图与录屏模式切换 |
| `Space` | 钉图就地标注；截图中显隐浮动工具 |
| `Tab` | 在窗口与 UI 元素间切换 |
| `Ctrl+Z` / `Ctrl+Y` | 撤销 / 重做标注 |

快捷键可在“设置”中修改，冲突会提示；输入框聚焦后按组合键即完成，`Esc` / `Backspace` 取消。完整操作说明见 [使用手册](docs/02-使用说明.md)。

### 托盘与主窗口

程序启动后默认只在托盘运行。关闭主窗口默认收起到托盘；从托盘菜单或窗口的“退出”结束程序，并完成正在录制的文件。设置 → 系统 → 界面语言可切换简体中文、English 或跟随系统。

## 命令参考（manager.sh）

项目所有构建、运行、测试与打包命令的唯一来源是 `manager.sh`，在 Windows 的 Git Bash 中通过 `sh manager.sh <命令>` 执行。开关写成 `--kebab-case`（会转成 PowerShell 的 `-PascalCase`）。

| 命令 | 说明 |
|---|---|
| `build` | 构建解决方案（Debug；`--configuration Release` 出 Release） |
| `assets` | 从矢量源重新生成应用图标及 16–256 像素 ICO |
| `dev` | 构建 Debug 并启动窗口 |
| `run` | 启动已构建的应用（没有构建产物时先构建） |
| `start` | 同 `run`，后台启动并记录 `.runtime/app.json` |
| `stop` | 请求应用正常退出并等待最多 30 秒（绝不强杀） |
| `restart` | 先 `stop` 再 `start` |
| `status` | 查看是否在运行（PID、exe、启动时间） |
| `test` | 运行 xunit 测试；`--filter test-expression` 可指定测试 |
| `verify` | 交付前总检：测试 + 严格编译 + 文档体检 |
| `package` | 出包到 `dist/dev` 与 `dist/release`（含免安装 zip、per-user setup 与 SHA256SUMS） |
| `clean` | 清理 bin/obj、`dist/` 与运行时暂存 |
| `doctor` | 检查 .NET SDK / PowerShell / 目标框架 |
| `check-docs` | 文档体系机械体检（同 `sh check-docs.sh`） |
| `help` | 显示帮助 |

## Windows 双击脚本

根目录的 `.bat` 是给资源管理器双击用的快捷入口，直接调用 `scripts\*.ps1`，逻辑与上表命令同源，无需 Git Bash：

| 脚本 | 作用 |
|---|---|
| `dev.bat` | 构建 Debug 并启动窗口；若应用正在运行会先强制关闭 |
| `run.bat [dev\|release]` | 启动已构建的应用（默认 Debug；release 用 Release） |
| `stop.bat` | 请求应用正常退出（等待最多 30 秒，不强杀） |
| `build.bat` | 构建解决方案 |
| `test.bat` | 跑全部测试 |
| `verify.bat` | 交付前总检（测试 + 严格编译 + 文档体检） |
| `ci.bat` | clean → verify → package 一键流水线 |
| `package.bat` | 出包到 `dist/dev` 与 `dist/release`；若应用正在运行会先询问是否强制关闭 |
| `clean.bat` | 清理构建产物 |

设置环境变量 `DESK_SNIP_NO_PAUSE=1` 可跳过失败时的暂停（自动化 / CI 用）；非交互环境需要确认强制关闭运行中的实例时用 `DESK_SNIP_FORCE_CLOSE=1`。

## 项目结构

```text
src/DeskSnip.Core/        # 业务规则、配置、路径与状态机（无 UI，xunit 覆盖）
src/DeskSnip.App/         # WPF 界面与 Windows 适配（薄，只做接线）
tests/DeskSnip.Tests/     # xunit 测试
scripts/                  # PowerShell 构建 / 启停 / 打包 / 清理
manager.sh                # 所有命令的唯一来源
Directory.Build.props     # 版本号与目标框架的唯一出处
docs/                     # 使用、维护与协议文档
arch/                     # 按模块拆分的代码链路图谱
licenses/                 # 随包第三方组件许可证
```

## 文档

| 文档 | 内容 |
|---|---|
| [使用说明](docs/02-使用说明.md) | 运行、操作、数据位置与验证 |
| [技术栈说明](docs/01-技术栈说明.md) | 架构、系统接口与选型理由 |
| [功能对照](docs/03-功能对照.md) | PixPin 官方功能清单、来源及实现状态 |
| [联网服务协议](docs/04-联网服务协议.md) | 可配置服务、请求 / 响应、上限及本地验证 |
| [第三方组件](docs/05-第三方组件.md) | 依赖来源、随包许可证与外部 FFmpeg |
| [设置参考对照](docs/06-设置参考对照.md) | 设置参考图逐项状态与已接入行为 |
| [架构图谱](ARCHITECTURE.md) | 代码导航、接口契约与重点链路 |
| [更新日志](CHANGELOG.md) | 各版本的使用者可感知变更 |
| [开发路线图](ROADMAP.md) | 计划、优先级与完成度 |

参与代码或文档维护前，请先阅读 [AGENTS.md](AGENTS.md) 与 [ARCHITECTURE.md](ARCHITECTURE.md)。

## 数据与隐私

- **数据与程序分离**：用户数据默认保存在 `%LOCALAPPDATA%\DeskSnip`，程序目录保持只读；卸载默认不删除用户数据。
- **不收集遥测**：应用不后台上传截图、录制或使用数据；联网识别只在明确点击请求时发送。
- **密钥本地保护**：识别服务密钥从环境变量或本机配置读取，并使用 Windows DPAPI 按当前账号加密保存。
- **日志最小化**：日志只记录事件与错误类别，不记录消息正文、完整路径或凭据。
- **发布包卫生**：打包排除 `.env`、`.runtime/`、测试结果、用户配置与日志。

## 已知限制

- 本项目是 PixPin 常用流程的独立实现，并非完整复刻；逐项差异见 [功能对照](docs/03-功能对照.md)。
- 混合 DPI、多屏、HDR、受保护窗口与游戏捕获仍需专项实测。
- 应用不下载或打包 FFmpeg；音频、WebP、剪辑、最终硬件导出与恢复需要本机 FFmpeg / ffprobe。
- 本地 OCR 需要 Windows 已安装语言组件；联网识别需要自行配置支持协议的服务地址。
- 长截图当前最多 5000 万像素；MP4 最大单边 4096、829 万像素；GIF 最大 207 万像素、15 FPS、256 色。
- 真实设备同步、长期录制稳定性与具体服务商识别质量仍待验收。

## 参与贡献

欢迎提交 Issue 与 Pull Request。提交前请：

1. 先开 Issue 说明问题或改动范围，避免与既有计划冲突。
2. 在 Windows 上运行 `sh manager.sh verify`，确保测试、严格编译与文档体检通过。
3. 提交信息使用 `新增：` / `修复：` / `变更：` 等类别前缀；一次提交包含多类改动时取主类别。
4. 不要提交 `.env`、`.runtime/`、日志、用户配置，以及包含个人信息或本机路径的截图。

面向 AI 代理的工作规则见 [AGENTS.md](AGENTS.md)，代码链路与常见改动入口见 [ARCHITECTURE.md](ARCHITECTURE.md)。

## 许可证

本仓库目前未包含根目录 `LICENSE` 文件，GitHub 也未识别到开源许可证。在维护者补充许可证之前，请勿将本仓库代码视为已授权复制、修改或再分发。

随包第三方组件遵循各自许可证，清单见 [licenses/](licenses/) 与 [第三方组件说明](docs/05-第三方组件.md)。

## 致谢

- 功能范围参考 [PixPin 官方使用手册](https://pixpin.cn/docs)，本项目独立实现，未使用其代码或资源。
- 感谢 .NET / WPF、NAudio、WpfMath、ZXing.Net 及 Windows Runtime 投影等开源与系统组件。
- 感谢所有提交 Issue、反馈问题与参与测试的贡献者。
