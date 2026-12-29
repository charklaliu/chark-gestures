# CharkGestures

> 让鼠标手势成为你的第二套浏览器快捷键。

**轻量 · 无需浏览器扩展 · 可自定义 · 本地配置**

[English](README.en.md) · [更新日志](CHANGELOG.md) · [开发与构建](BUILD.md)

CharkGestures 是一个独立的浏览器鼠标手势工具。无需为每个浏览器单独安装扩展；只需在系统托盘运行，就能用手势完成日常浏览操作。当前发布准备版以 Windows x64 为主，macOS 版本正在独立维护。

## ✨ 核心功能

| 功能 | 说明 |
| --- | --- |
| 原生鼠标手势 | 右键拖动执行前进、后退、刷新、切换标签、关闭标签等操作 |
| 超级拖拽 | 拖链接直接打开新标签，可拖动选中文字搜索，无需 Ctrl |
| 标签栏增强 | 右击标签关闭、右击加号按剪贴板内容打开网址或搜索 |
| 手势编辑 | 自定义方向序列、动作、灵敏度及轨迹，恢复默认不删除自定义手势 |
| 划词翻译 | 选中文字后画圈，顺时针或逆时针均可，支持自定义翻译 API |
| 轻量翻译卡片 | 长文本独立滚动、快速复制、点击外部关闭、±10% 缩放 |
| 本地配置 | 更换 EXE 不必重新设置，翻译配置以 Windows DPAPI 加密保存 |

> 浏览器支持为预设或兼容适配，不代表所有增强功能在每个浏览器均已实测。

## 浏览器支持

Chrome、Edge、Firefox、Brave、Vivaldi、Opera/GX、360 安全浏览器、360 极速浏览器、360 极速浏览器 X、QQ 浏览器、搜狗浏览器、Waterfox、LibreWolf、Zen Browser。可在浏览器管理中勾选相应浏览器，并添加兼容程序路径。Chrome/Edge 为主要验证目标；其他浏览器欢迎反馈。

## 快速开始

1. 从 [GitHub Releases](https://github.com/charklaliu/chark-gestures/releases) 获取 Windows x64 版本。预发布版本适合体验和反馈。
2. 退出旧版托盘程序，双击下载的 EXE。需要 Windows x64 与 .NET Framework 4.8。
3. 打开设置，启用需要的浏览器，保存配置。
4. 在浏览器中按住右键拖动并松开；如需保留原生菜单，按住 Shift 再右击。建议先在空白标签页试用。若远程控制软件发送的鼠标事件未触发手势，可尝试开启「兼容远程鼠标输入」。托盘右键的「监听状态」显示匿名计数，「重新启用手势」可手动恢复监听。

### 划词翻译

使用你自己的翻译服务，不绑定某一家云厂商。支持 HTTP/HTTPS、JSON 或纯文本 POST、可选请求头以及 JSON 返回路径。

示例：将 API URL 指向你的翻译服务，JSON 请求体如下：

```json
{"text":"{{text}}","target":"zh"}
```

若返回 `{"data":{"translation":"你好"}}`，提取路径填写 `data.translation`。默认圆圈手势可在设置中修改。请仅向可信服务发送非敏感文本；优先使用 HTTPS。

### 配置与更新

Windows 配置位于 `%LOCALAPPDATA%\CharkGestures`。同一用户、同一电脑更换程序版本通常保留手势与翻译配置，翻译密钥受 DPAPI 保护，不能直接保证跨设备恢复。设置中的「更新源」默认使用 GitHub Releases，也可切换自定义国内 HTTPS 更新接口。国内接口地址加密保存在本地。自动更新仅接受有效 Ed25519 签名；未签名的 GitHub 版本可打开发布页手动查看。

## 隐私与权限

程序使用 Windows 鼠标监听及 UI Automation 识别浏览器控件，不需要安装浏览器插件。触发翻译或主动测试接口时，文本发送到用户配置的翻译服务。自定义远程服务可能按其政策处理文本；请勿提交密码或机密数据。当前候选版尚未 Windows Authenticode 签名，不建议绕过系统安全警告。

## 预览

![手势轨迹示例](docs/trail-preview.png)

*示意图由程序的合成测试轨迹生成。*

## 开发路线

- [x] Windows 单 EXE、独立手势设置与翻译接口
- [x] JSON/Raw POST 与自定义响应映射
- [ ] 扩展实际浏览器兼容性验证
- [ ] macOS 公开版及独立构建
- [x] GitHub / 国内更新源切换及签名保护
- [ ] 对外发布签名与正式验收

欢迎在 Issue 中提交浏览器、版本、复现步骤及预期结果。请不要提交 API Key、个人配置或私密网页内容。

## 许可证

本项目的 Windows 源码采用 [MIT 许可证](LICENSE)。第三方 Bouncy Castle 组件的 MIT 许可证见 [BouncyCastle-LICENSE.md](BouncyCastle-LICENSE.md)。
