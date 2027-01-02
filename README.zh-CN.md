<p align="center">
  <a href="README.md">English</a> · <b>简体中文</b> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="96" alt="OpenTypeless">
</p>

<h1 align="center">OpenTypeless</h1>

<p align="center">
  <b>按住一个键，说话，光标处就出现整理好的文字。</b><br>
  macOS 和 Windows 的原生语音输入，专为长段口述打造。
</p>

<p align="center">
  <a href="https://github.com/Tyler913/OpenTypeless/releases/latest"><img src="https://img.shields.io/github/v/release/Tyler913/OpenTypeless?label=download" alt="最新版本"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-black" alt="macOS 26 或更高版本">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 或 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT 许可证"></a>
</p>

<p align="center">
  <a href="#安装">安装</a> · <a href="#开始使用">开始使用</a> · <a href="docs/FEATURES.md">功能</a> · <a href="#隐私">隐私</a> · <a href="docs/FAQ.md">常见问题</a> · <a href="docs/DEVELOPMENT.md">从源码构建</a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/zh-CN/hero.webp" width="100%" alt="macOS 和 Windows 的首页，上方是录音胶囊">
</p>

<table>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/zh-CN/long.webp" width="100%" alt="想说多久，就说多久。"><br>边说边转写，再长的口述，松开按键后片刻就好。每段录音都会保存，失败了也能重试。</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/zh-CN/clean.webp" width="100%" alt="说得随意，写得漂亮。"><br>口头禅和重说都去掉，“周四，不对，周五”只留周五，该分条的分条。你的措辞、数字和中英混说都原样保留。</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/zh-CN/voice.webp" width="100%" alt="提问、修改、翻译，开口就行。"><br>选中文字，说“改正式一点”。提个问题，回答显示在卡片上。说一种语言，写出另一种。</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/zh-CN/keys.webp" width="100%" alt="你的 Key，你的模型。"><br>支持 OpenRouter、OpenAI、Groq、Gemini、Anthropic 等，也能用你电脑上的模型，免费、离线。无需账号，没有自己的服务器。</td>
  </tr>
</table>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/zh-CN/both.webp" width="100%" alt="两个应用的各个页面，浅色和深色"><br>
  两个原生应用，页面一样，功能也一样。
</p>

## 安装

| | macOS | Windows |
|---|---|---|
| **系统要求** | macOS 26 或更高版本，Apple 芯片或 Intel | Windows 10（2004 或更高版本）或 11，x64 或 ARM64 |
| **获取方式** | `brew install --cask tyler913/tap/opentypeless`，或从 [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) 下载 `.dmg` | 从 [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) 下载 `OpenTypeless-<version>-windows-x64-setup.exe` |
| **选哪个文件** | Apple 芯片选 `arm64`，Intel 选 `x64` | 选 `x64`，ARM 设备选 `arm64`；`.zip` 是免安装版 |

之后应用会自动更新。

<details>
<summary><b>macOS 提示应用“已损坏”或无法打开</b></summary>

应用没有经过 Apple 公证。把应用拖进“应用程序”，然后运行一次：

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

</details>

<details>
<summary><b>Windows 弹出 SmartScreen</b></summary>

点 **更多信息 → 仍要运行**。安装不需要管理员权限。

</details>

## 开始使用

1. **打开 OpenTypeless。** 它在菜单栏（macOS）或通知区域（Windows）里。
2. **填一个 Key。** 欢迎引导会让你填 API Key。[OpenRouter](https://openrouter.ai/keys) 最省事：一个 Key 全部搞定。也可以选「使用设备端识别」，不填 Key 直接开始。
3. **允许权限。** 在 macOS 上，按提示允许 **麦克风** 和 **辅助功能**。
4. **开始听写。** 按住 **Fn**（macOS）或 **右 Alt**（Windows），说话，松开。文字就出现在光标处。

> [!TIP]
> 在 macOS 上，把 **系统设置 → 键盘 → “按下 🌐 键时”** 设为 **不执行任何操作**，这样轻点 Fn 不会弹出表情面板。

## 隐私

- **只发给你的服务商。** 音频和文字只发给你配置的服务商。除此之外，应用只会每天到 GitHub 检查一次更新，并下载 OpenRouter 公开的价格表。Windows 上的实时预览使用 Windows 语音识别，是否联网取决于它自己的在线设置。
- **留在你的电脑上。** Key、设置和历史都存在本地。录音默认保留一个月，时长由你决定。
- **不碰敏感文字。** 从不读取密码框。用光标附近的文字校正名字拼写默认关闭，需要你自己打开。

## 开发

- [`macos/`](macos)：Swift / SwiftUI
- [`windows/`](windows)：C# / WinUI 3

构建和测试见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)，工作原理见 [docs/DESIGN.md](docs/DESIGN.md)。

## 致谢

灵感来自 Typeless。鼠标按键来自 [MasterKey](https://github.com/Tyler913/MasterKey)，也参考了 [OpenWhispr](https://github.com/OpenWhispr/openwhispr) 和 [LinearMouse](https://github.com/linearmouse/linearmouse)。系统集成的做法借鉴了开源的 [VoiceInk](https://github.com/Beingpax/VoiceInk)、[OpenLess](https://github.com/Open-Less/openless) 和 [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless)。本项目独立开发，与它们均无关联。Windows 上的本机识别使用 [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice)（FunASR Model License）和 [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)（Apache-2.0）。

## 许可证

[MIT](LICENSE)
