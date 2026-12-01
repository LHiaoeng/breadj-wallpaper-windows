<p align="center">
  <img alt="BreadJ Wallpaper" src="resources/breadj-logo-horizontal.svg" width="450" />
  <h2 align="center">面包集壁纸 · BreadJ Wallpaper</h2>
</p>

[![GitHub release](https://img.shields.io/github/v/release/LHiaoeng/breadj-wallpaper-windows)](https://github.com/LHiaoeng/breadj-wallpaper-windows/releases)
[![GitHub downloads](https://img.shields.io/github/downloads/LHiaoeng/breadj-wallpaper-windows/total.svg)](https://github.com/LHiaoeng/breadj-wallpaper-windows/releases)
[![GitHub stars](https://img.shields.io/github/stars/LHiaoeng/breadj-wallpaper-windows.svg)](https://github.com/LHiaoeng/breadj-wallpaper-windows/stargazers)
[![GitHub issues](https://img.shields.io/github/issues/LHiaoeng/breadj-wallpaper-windows.svg)](https://github.com/LHiaoeng/breadj-wallpaper-windows/issues)
[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](LICENSE)

## 目录

- [简介](#简介)
- [核心功能](#核心功能)
- [下载与更新](#下载与更新)
- [本地开发与构建](#本地开发与构建)
- [问题反馈](#问题反馈)
- [开源协议与上游声明（License & Upstream Attribution）](#开源协议与上游声明license--upstream-attribution)

## 简介

**面包集壁纸（BreadJ Wallpaper）** 是一款适用于 Windows 10 / Windows 11 的动态桌面壁纸客户端，采用 WinUI 3 与 Windows App SDK 原生界面框架，支持视频、动图、网页及交互式应用壁纸。

## 核心功能

- **多类型壁纸**：支持视频 / GIF（基于 mpv 硬件加速播放）、网页壁纸（Chromium / WebView2 渲染）及 Unity / Godot 等交互式应用程序与小游戏。
- **屏幕保护程序**：支持将任意已添加壁纸设为 Windows 屏保，支持多显示器配置。
- **性能与功耗保护**：全屏应用或游戏运行时自动暂停壁纸播放（近乎 0% CPU/GPU 占用），支持按前台应用规则、笔记本电池模式及远程桌面会话自动暂停。
- **多显示器与自动化**：支持多显示器独立布局、拖拽快速设置壁纸，以及命令行参数控制。
- **原生 WinUI 3 界面**：适配 Windows 11 视觉风格与系统主题。

## 下载与更新

面包集壁纸 Windows x64 版支持 Windows 10 1903 及以上版本。通过首版验收后，完整安装包将在本仓库的 [GitHub Releases](https://github.com/LHiaoeng/breadj-wallpaper-windows/releases) 发布。正式 Release 会列出系统要求、版本变化、已知问题、签名发布者和安装包 SHA-256。

应用内更新只提示新版本并打开 Releases 下载页；请手动下载包含产品名、版本号和架构的完整安装包，并覆盖安装。为保留既有库和设置，当前版本沿用上游 Lively 的本地数据目录；如果上游 Lively 仍安装，请先关闭它并停用其开机启动。卸载时若检测到上游仍安装，会保留这份共享数据。

## 本地开发与构建

环境要求、MSBuild 命令行构建、Visual Studio `Debug / x64` 调试流程以及代码规范请查看：

- [仓库贡献指南（AGENTS.md）](AGENTS.md)
- [项目启动与问题排查](项目启动与问题排查.md)

## 问题反馈

使用过程中遇到问题或有功能建议，请直接前往本仓库的 [GitHub Issues](https://github.com/LHiaoeng/breadj-wallpaper-windows/issues) 提交反馈（请勿向原上游项目提交本衍生版的问题）。

## 开源协议与上游声明（License & Upstream Attribution）

- **衍生来源与致谢**：**面包集壁纸（BreadJ Wallpaper）** 是基于开源项目 [Lively Wallpaper](https://github.com/rocksdanister/lively)（Copyright © Dani John / rocksdanister and contributors）进行修改与二次开发的衍生作品。
- **开源许可证**：遵循 GNU GPL v3.0 协议要求，本项目继续以 **GNU General Public License v3.0（GPL-3.0）** 开源发布，完整协议文本见本仓库根目录的 [`LICENSE`](LICENSE) 文件，修改后的完整源代码亦在本仓库公开。
- **独立声明**：本软件为独立维护的衍生产品，与原 Lively Wallpaper 项目、Unity Technologies、Godot 及 Shadertoy 无官方从属或背书关系。
- **第三方组件**：随安装包或运行环境一同分发的第三方组件（如 `mpv`、WebView2 等）各自适用其原有的开源或软件许可协议。
