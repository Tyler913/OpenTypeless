<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <b>한국어</b> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="96" alt="OpenTypeless">
</p>

<h1 align="center">OpenTypeless</h1>

<p align="center">
  <b>키를 누르고 말하면, 커서 위치에 깔끔한 텍스트가 입력됩니다.</b><br>
  macOS와 Windows용 네이티브 음성 입력. 긴 받아쓰기를 위해 만들었습니다.
</p>

<p align="center">
  <a href="https://github.com/Tyler913/OpenTypeless/releases/latest"><img src="https://img.shields.io/github/v/release/Tyler913/OpenTypeless?label=download" alt="최신 릴리스"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-black" alt="macOS 26 이상">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 또는 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="MIT 라이선스"></a>
</p>

<p align="center">
  <a href="#설치">설치</a> · <a href="#시작하기">시작하기</a> · <a href="docs/FEATURES.md">기능</a> · <a href="#개인정보-보호">개인정보 보호</a> · <a href="docs/FAQ.md">자주 묻는 질문</a> · <a href="docs/DEVELOPMENT.md">소스에서 빌드</a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ko/hero.webp" width="100%" alt="macOS와 Windows의 홈, 위에는 녹음 캡슐">
</p>

<table>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ko/long.webp" width="100%" alt="길게 말해도 끝까지 따라갑니다."><br>말하는 동안 받아쓰기 때문에, 긴 받아쓰기도 키를 놓자마자 완성됩니다. 모든 녹음이 저장되어 실패해도 다시 시도할 수 있습니다.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ko/clean.webp" width="100%" alt="편하게 말하고, 깔끔하게 읽으세요."><br>군말과 말 바꿈은 사라지고 “목요일, 아니 금요일”은 금요일로, 목록은 목록으로 정리됩니다. 표현, 숫자, 언어는 그대로입니다.</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ko/voice.webp" width="100%" alt="질문, 편집, 번역. 말만 하세요."><br>텍스트를 선택하고 “더 격식 있게”라고 말하세요. 질문하면 답이 카드에 나타납니다. 한 언어로 말하고 다른 언어로 쓸 수도 있습니다.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ko/keys.webp" width="100%" alt="내 키로, 내 모델로."><br>OpenRouter, OpenAI, Groq, Gemini, Anthropic 등을 지원하고, 내 컴퓨터의 모델은 무료에 오프라인입니다. 계정도 자체 서버도 없습니다.</td>
  </tr>
</table>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ko/both.webp" width="100%" alt="두 앱의 페이지, 라이트와 다크"><br>
  두 개의 네이티브 앱. 페이지도 기능도 같습니다.
</p>

## 설치

| | macOS | Windows |
|---|---|---|
| **요구 사항** | macOS 26 이상, Apple 실리콘 또는 Intel | Windows 10(2004 이상) 또는 11, x64 또는 ARM64 |
| **받는 방법** | `brew install --cask tyler913/tap/opentypeless`, 또는 [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest)에서 `.dmg` | [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest)에서 `OpenTypeless-<version>-windows-x64-setup.exe` |
| **어떤 파일** | Apple 실리콘은 `arm64`, Intel은 `x64` | `x64`, ARM용 Windows는 `arm64`. `.zip`은 포터블 버전 |

이후에는 앱이 스스로 업데이트됩니다.

<details>
<summary><b>macOS에서 앱이 "손상되었다"거나 열 수 없다고 나올 때</b></summary>

Apple 공증을 받지 않았기 때문입니다. 앱을 응용 프로그램 폴더로 드래그한 뒤, 한 번만 다음을 실행하세요:

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

</details>

<details>
<summary><b>Windows에서 SmartScreen이 나타날 때</b></summary>

**추가 정보 → 실행**을 클릭하세요. 설치에 관리자 권한은 필요 없습니다.

</details>

## 시작하기

1. **OpenTypeless를 엽니다.** 메뉴 막대(macOS)나 알림 영역(Windows)에 있습니다.
2. **키를 입력합니다.** 환영 안내에서 API 키를 입력합니다. [OpenRouter](https://openrouter.ai/keys)가 가장 쉽습니다. 키 하나로 모두 됩니다. ‘온디바이스 인식 사용’을 고르면 키 없이 바로 시작할 수 있습니다.
3. **권한을 허용합니다.** macOS에서는 요청이 뜨면 **마이크**와 **손쉬운 사용**을 허용합니다.
4. **받아쓰기.** **Fn**(macOS) 또는 **오른쪽 Alt**(Windows)를 누른 채 말하고 놓으세요. 커서 위치에 텍스트가 입력됩니다.

> [!TIP]
> macOS에서는 **시스템 설정 → 키보드 → '🌐 키를 눌러 다음 수행'**을 **동작 안 함**으로 설정하면 Fn을 탭해도 이모티콘 선택기가 열리지 않습니다.

## 개인정보 보호

- **설정한 제공업체에만.** 오디오와 텍스트는 설정한 제공업체에만 전송됩니다. 그 밖에는 하루 한 번 GitHub에서 업데이트를 확인하고 OpenRouter의 공개 가격표를 내려받는 것뿐입니다. Windows의 실시간 미리 보기는 Windows 음성 인식을 쓰며, 그 온라인 설정을 따릅니다.
- **내 컴퓨터에 남습니다.** 키, 설정, 기록은 모두 내 컴퓨터에 남습니다. 녹음은 기본 한 달 보관되며 기간은 직접 고를 수 있습니다.
- **민감한 텍스트는 건드리지 않습니다.** 암호 입력란은 읽지 않습니다. 커서 주변 텍스트로 이름 철자를 맞추는 기능은 직접 켜기 전까지 꺼져 있습니다.

## 개발

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

빌드와 테스트는 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md), 동작 방식은 [docs/DESIGN.md](docs/DESIGN.md)를 보세요.

## 감사의 말

Typeless에서 영감을 받았습니다. 마우스 버튼은 [MasterKey](https://github.com/Tyler913/MasterKey)에서 왔고, [OpenWhispr](https://github.com/OpenWhispr/openwhispr)와 [LinearMouse](https://github.com/linearmouse/linearmouse)에서도 아이디어를 얻었습니다. 시스템 연동 방식은 오픈 소스인 [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless), [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless)에서 배웠습니다. 이 프로젝트는 독립적이며 이들 중 어느 것과도 관련이 없습니다. Windows의 온디바이스 인식은 [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice)(FunASR Model License)를 [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)(Apache-2.0)로 실행합니다.

## 라이선스

[MIT](LICENSE)
