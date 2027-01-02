<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <b>日本語</b> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="112" alt="OpenTypeless">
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
  <a href="#インストール">インストール</a> · <a href="#はじめに">はじめに</a> · <a href="#機能">機能</a> · <a href="#プライバシー">プライバシー</a> · <a href="docs/FAQ.md">よくある質問</a> · <a href="docs/DEVELOPMENT.md">ソースからビルド</a>
</p>

<p align="center">
  <img src="docs/images/recording.png" width="420" alt="録音カプセルと、その上に表示される話した言葉のプレビュー">
</p>

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/home.png" alt="macOS のホーム：節約した時間、語数、費用、アクティビティ"><br><sub>macOS のホーム</sub></td>
    <td width="50%" align="center"><img src="docs/images/home-windows.png" alt="Windows のホーム：同じページを Windows の見た目で"><br><sub>Windows のホーム</sub></td>
  </tr>
</table>

## OpenTypeless を選ぶ理由

多くの音声入力アプリは一文なら問題なくても、2 分の長い口述になるとタイムアウト、空の結果、テキストの消失で崩れます。OpenTypeless はまさにそのために作られています。

| | |
|---|---|
| 🎙️ **好きなだけ話せる** | 音声は話の区切りで分割され、話している間に文字起こしされるので、長い口述でもキーを離してすぐに完成します。 |
| 🛟 **一語も失わない** | 区間ごとに個別に再試行し、遅いモデルにはバックアップを用意。録音はすべて保存され、失敗しても後から再試行できます。 |
| ✍️ **自分でタイプしたように** | フィラーや言い直しは消え、「水曜、いや木曜」は木曜に、箇条書きは箇条書きに。言い回し、数字、言語はそのまま残ります。 |
| 🔑 **自分のキーで使える** | OpenRouter、OpenAI、Groq、Gemini、Anthropic、DeepSeek など。Ollama や LM Studio でローカルモデルも使えます。アカウント不要、独自サーバーなし。 |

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
4. **口述する。** ショートカットを押したまま話し、離します。カーソル位置にテキストが入ります。

<p align="center">
  <img src="docs/images/onboarding.png" width="560" alt="ようこそガイド：プロバイダを選んでキーを貼り付けるか、オンデバイス認識を使う">
</p>

> [!TIP]
> macOS では **システム設定 → キーボード →「🌐キーを押して」** を **何もしない** にすると、Fn をタップしても絵文字ピッカーが開きません。

### ショートカット

| 操作 | macOS | Windows |
|---|---|---|
| 口述する | **Fn** を押したまま | **右 Alt** を押したまま |
| ハンズフリーで続ける | **Fn** をタップ | **右 Alt** をタップ |
| 話しながら翻訳 | **Shift** も押す | **Shift** も押す |
| 選択したテキストを声で編集 | **Control (⌃)** も押す | **Ctrl** も押す |
| 質問する | 設定したキーを押したまま | 設定したキーを押したまま |
| 自分のモードを使う | 設定したキーを押したまま | 設定したキーを押したまま |
| マウスで口述する | 設定したボタンを押したまま、またはクリック | 設定したボタンを押したまま、またはクリック |
| キャンセル | **Esc** | **Esc** |

どのキーや組み合わせでも設定できます。「キーとモード」ページで変更してください。マウスのボタンも一緒に使えます。どのマウスのサイドボタン、中ボタン、親指ボタンでも使え、MX Master はレシーバーでも Bluetooth でも動きます。

## 機能

<p align="center">
  <img src="docs/images/menu-bar.png" height="460" alt="macOS のメニューバーパネル：口述の方法、クイック切り替え、最近の口述">
  <img src="docs/images/tray-windows.png" height="460" alt="Windows のトレイパネル：口述の方法、クイック切り替え、最近の口述">
</p>

**話す**
- **話しながら翻訳。** 選んだ言語で入力されます。
- **声で編集。** テキストを選択して、「もっと丁寧に」「箇条書きにして」と話します。
- **質問する。** 専用のキーを押したまま質問します。選択したテキストについても聞けます。答えはカードに表示されます。
- **自分のモード。** 「メールの返信にして」のような指示を書き、キー、使うアプリ、文脈にする選択テキストやクリップボード、専用のモデルを決められます。
- **ライブプレビュー（ベータ）。** 話している間、カプセルの上に言葉が表示されます。
- **オンデバイス、キー不要。** 音声の文字起こしをこのコンピュータ上で行うこともできます。無料・オフラインで録音は外に出ません。精度はクラウドのモデルより少し低めです。オフラインのときは自動で切り替わります。

**整える**
- **整形の強さを選べる。** オフ・ライト・標準・仕上げから選べ、チャット・メール・コード系のアプリには最初から設定済み。アプリごとに、Slack のように入力後 Return を押すこともできます。
- **学習する語彙。** 名前や専門用語を登録できます。ペースト後に直した単語は自動で覚えます。
- **文体を学習（任意）。** 口述と修正から句読点や口調のくせを学び、編集できる短いメモにまとめます。
- **スニペット。** 「私のメール」と言えば、保存したテキストがそのまま入ります。`{date}`、`{time}`、`{clipboard}`、`{cursor}` は自動で置き換わります。
- **やり直し。** 過去の口述をもう一度整形したり、モードで処理したりできます。以前のバージョンも残ります。

**記録する**
- **履歴とファイル。** すべての口述を検索・書き出し・再生でき、音声や動画ファイルの文字起こしもできます。
- **字幕とタイムスタンプ。** 文字起こししたファイルを SRT や VTT、タイムスタンプ付きテキストで保存できます。
- **スクラッチパッド。** 口述で書き込めるメモ帳。入力先がないときの口述もここに残ります。
- **利用額がわかる。** ホームに語数、節約した時間、費用を表示。月の上限も設定できます。
- **同期フォルダ。** iCloud Drive や OneDrive などのフォルダを共有するコンピュータで、語彙、スニペット、モード、設定が同じになります。API キーは入りません。
- **リンク。** `opentypeless://` リンクで、ショートカット App やランチャー、スクリプトから口述の開始、直前の口述のやり直し、ページの表示ができます。
- **9 言語、自動アップデート。** English、简体中文、日本語、한국어、Español、Português、Français、Deutsch、Русский。

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/history.png" alt="macOS の履歴：整形で変わった箇所"><br><sub>履歴：整形で変わった箇所</sub></td>
    <td width="50%" align="center"><img src="docs/images/history-windows.png" alt="Windows の履歴：すべての口述を検索可能"><br><sub>Windows の履歴：すべての口述を検索可能</sub></td>
  </tr>
  <tr>
    <td width="50%" align="center"><img src="docs/images/models.png" alt="AI プロバイダ：手順ごとにプロバイダとモデルを選択"><br><sub>AI プロバイダ：手順ごとにプロバイダとモデルを選択</sub></td>
    <td width="50%" align="center"><img src="docs/images/vocabulary.png" alt="スタイル：整形でのテキストの書き方"><br><sub>スタイル：整形でのテキストの書き方</sub></td>
  </tr>
</table>

<sub>プラットフォームの記載がない画像は macOS のものです。Windows 版にも同じページがあります。</sub>

## プライバシー

- **送信先は設定したプロバイダだけ。** 音声とテキストは設定したプロバイダにだけ送られます。それ以外の通信は、1 日 1 回の GitHub でのアップデート確認と、OpenRouter の公開価格表の取得だけです。Windows のライブプレビューは Windows の音声認識を使い、そのオンライン設定に従います。
- **データは手元に。** キー、設定、履歴はすべてお使いのコンピュータに残ります。録音はデフォルトで 1 か月保存され、期間は選べます。
- **機密テキストには触れない。** パスワード欄は読み取りません。カーソル周辺のテキストで名前の綴りを合わせる機能は、オンにしない限り無効です。

<details>
<summary><b>ログに残る内容</b></summary>

OpenTypeless はパソコン上にログ（`logs` フォルダーに 1 日 1 ファイル、7 日間保存、1 日最大 5 MB）を残します。記録するのは所要時間、エラーコード、設定の名前で、話した内容、クリップボード、キーは記録しません。ログはどこにも送信されません。**一般 → 情報と診断**の**診断情報をコピー**でレポートをクリップボードに置けるので、必要ならバグ報告に貼り付けてください。

</details>

## 開発

1 つのリポジトリに 2 つのネイティブアプリがあり、処理の流れ、整形プロンプト、設定は共通です：

- [`macos/`](macos)：Swift / SwiftUI
- [`windows/`](windows)：C# / WinUI 3

ビルドとテストは [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)、仕組みは [docs/DESIGN.md](docs/DESIGN.md) を参照してください。

## 謝辞

Typeless に着想を得ています。システム連携の手法は、オープンソースの [VoiceInk](https://github.com/Beingpax/VoiceInk)、[OpenLess](https://github.com/Open-Less/openless)、[OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless) から学びました。本プロジェクトは独立しており、これらのいずれとも関係はありません。Windows のオンデバイス認識は [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice)（FunASR Model License）を [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)（Apache-2.0）で動かしています。

## ライセンス

[MIT](LICENSE)
