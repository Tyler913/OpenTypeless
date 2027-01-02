<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <b>日本語</b> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="96" alt="OpenTypeless">
</p>

<h1 align="center">OpenTypeless</h1>

<p align="center">
  <b>キーを押して話すだけで、カーソル位置に整ったテキストが入ります。</b><br>
  macOS と Windows のネイティブ音声入力。長い口述のために作りました。
</p>

<p align="center">
  <a href="https://github.com/Tyler913/OpenTypeless/releases/latest"><img src="https://img.shields.io/github/v/release/Tyler913/OpenTypeless?label=download" alt="最新リリース"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-black" alt="macOS 26 以降">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 または 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT ライセンス"></a>
</p>

<p align="center">
  <a href="#インストール">インストール</a> · <a href="#はじめに">はじめに</a> · <a href="docs/FEATURES.md">機能</a> · <a href="#プライバシー">プライバシー</a> · <a href="docs/FAQ.md">よくある質問</a> · <a href="docs/DEVELOPMENT.md">ソースからビルド</a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ja/hero.webp" width="100%" alt="macOS と Windows のホーム。上に録音カプセル">
</p>

<table>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ja/long.webp" width="100%" alt="好きなだけ話す。ちゃんとついてくる。"><br>話している間に文字起こしするので、長い口述もキーを離せばすぐに完成。録音はすべて保存され、失敗しても再試行できます。</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ja/clean.webp" width="100%" alt="話し方はラフに。文章はきれいに。"><br>フィラーや言い直しは消え、「木曜、いや金曜」は金曜に、箇条書きは箇条書きに。言い回し、数字、言語はそのまま残ります。</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ja/voice.webp" width="100%" alt="質問、編集、翻訳。声だけで。"><br>テキストを選んで「もっと丁寧に」と言うだけ。質問すれば、答えがカードに出ます。話した言葉を別の言語で書くこともできます。</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ja/keys.webp" width="100%" alt="自分のキー。自分のモデル。"><br>OpenRouter、OpenAI、Groq、Gemini、Anthropic など。自分のコンピューター上のモデルなら無料でオフライン。アカウント不要、独自サーバーなし。</td>
  </tr>
</table>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ja/both.webp" width="100%" alt="両方のアプリのページ、ライトとダーク"><br>
  2 つのネイティブアプリ。ページも機能も同じです。
</p>

## インストール

| | macOS | Windows |
|---|---|---|
| **必要環境** | macOS 26 以降、Apple シリコンまたは Intel | Windows 10（2004 以降）または 11、x64 または ARM64 |
| **入手方法** | `brew install --cask tyler913/tap/opentypeless`、または [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) から `.dmg` | [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) から `OpenTypeless-<version>-windows-x64-setup.exe` |
| **どのファイル** | Apple シリコンは `arm64`、Intel は `x64` | `x64`、ARM 版 Windows は `arm64`。`.zip` はポータブル版 |

以降、アプリは自動でアップデートされます。

<details>
<summary><b>macOS で「壊れている」、または開けないと表示される</b></summary>

Apple の公証を受けていないためです。アプリを「アプリケーション」にドラッグしてから、一度だけ次を実行してください：

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

</details>

<details>
<summary><b>Windows で SmartScreen が表示される</b></summary>

**詳細情報 → 実行** をクリックしてください。インストールに管理者権限は不要です。

</details>

## はじめに

1. **OpenTypeless を開く。** メニューバー（macOS）または通知領域（Windows）に常駐します。
2. **キーを入力する。** ようこそガイドで API キーを入力します。[OpenRouter](https://openrouter.ai/keys) が一番簡単で、キー 1 つですべてまかなえます。「オンデバイス認識を使う」を選べば、キーなしで始められます。
3. **アクセスを許可する。** macOS では、求められたら **マイク** と **アクセシビリティ** を許可します。
4. **口述する。** **Fn**（macOS）または **右 Alt**（Windows）を押したまま話し、離します。カーソル位置にテキストが入ります。

> [!TIP]
> macOS では **システム設定 → キーボード →「🌐キーを押して」** を **何もしない** にすると、Fn をタップしても絵文字ピッカーが開きません。

## プライバシー

- **送信先は設定したプロバイダだけ。** 音声とテキストは設定したプロバイダにだけ送られます。それ以外の通信は、1 日 1 回の GitHub でのアップデート確認と、OpenRouter の公開価格表の取得だけです。Windows のライブプレビューは Windows の音声認識を使い、そのオンライン設定に従います。
- **データは手元に。** キー、設定、履歴はすべてお使いのコンピュータに残ります。録音はデフォルトで 1 か月保存され、期間は選べます。
- **機密テキストには触れない。** パスワード欄は読み取りません。カーソル周辺のテキストで名前の綴りを合わせる機能は、オンにしない限り無効です。

## 開発

- [`macos/`](macos)：Swift / SwiftUI
- [`windows/`](windows)：C# / WinUI 3

ビルドとテストは [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)、仕組みは [docs/DESIGN.md](docs/DESIGN.md) を参照してください。

## 謝辞

Typeless に着想を得ています。マウスボタンは [MasterKey](https://github.com/Tyler913/MasterKey) から、アイデアは [OpenWhispr](https://github.com/OpenWhispr/openwhispr) と [LinearMouse](https://github.com/linearmouse/linearmouse) からも得ています。システム連携の手法は、オープンソースの [VoiceInk](https://github.com/Beingpax/VoiceInk)、[OpenLess](https://github.com/Open-Less/openless)、[OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless) から学びました。本プロジェクトは独立しており、これらのいずれとも関係はありません。Windows のオンデバイス認識は [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice)（FunASR Model License）を [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)（Apache-2.0）で動かしています。

## ライセンス

[MIT](LICENSE)
