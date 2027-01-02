<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <b>한국어</b> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="112" alt="OpenTypeless">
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
  <a href="#설치">설치</a> · <a href="#시작하기">시작하기</a> · <a href="#기능">기능</a> · <a href="#개인정보-보호">개인정보 보호</a> · <a href="docs/FAQ.md">자주 묻는 질문</a> · <a href="docs/DEVELOPMENT.md">소스에서 빌드</a>
</p>

<p align="center">
  <img src="docs/images/recording.png" width="420" alt="녹음 캡슐과 그 위에 미리 보이는 말한 내용">
</p>

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/home.png" alt="macOS 홈: 절약한 시간, 단어 수, 비용, 활동"><br><sub>macOS 홈</sub></td>
    <td width="50%" align="center"><img src="docs/images/home-windows.png" alt="Windows 홈: 같은 페이지, Windows 모양"><br><sub>Windows 홈</sub></td>
  </tr>
</table>

## 왜 OpenTypeless인가

대부분의 음성 입력 앱은 한 문장은 잘 받아쓰지만 2분짜리 긴 말에서는 시간 초과, 빈 결과, 텍스트 유실로 무너집니다. OpenTypeless는 바로 그 상황을 위해 만들었습니다.

| | |
|---|---|
| 🎙️ **원하는 만큼 말하세요** | 오디오를 말이 멈추는 곳에서 나누고 말하는 동안 받아쓰기 때문에, 긴 받아쓰기도 키를 놓자마자 완성됩니다. |
| 🛟 **한 단어도 잃지 않습니다** | 구간마다 따로 재시도하고, 느린 모델에는 백업이 붙으며, 모든 녹음이 저장되어 실패한 것도 나중에 다시 시도할 수 있습니다. |
| ✍️ **직접 타이핑한 것처럼** | 군말과 말 바꿈은 사라지고 "수요일, 아니 목요일"은 목요일로, 목록은 목록으로 정리됩니다. 표현, 숫자, 언어는 그대로입니다. |
| 🔑 **내 키로 사용** | OpenRouter, OpenAI, Groq, Gemini, Anthropic, DeepSeek 등을 지원하고, Ollama와 LM Studio로 로컬 모델도 쓸 수 있습니다. 계정도 자체 서버도 없습니다. |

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
4. **받아쓰기.** 단축키를 누른 채 말하고 놓으세요. 커서 위치에 텍스트가 입력됩니다.

<p align="center">
  <img src="docs/images/onboarding.png" width="560" alt="환영 가이드: 제공업체를 고르고 키를 붙여 넣거나, 온디바이스 인식 사용">
</p>

> [!TIP]
> macOS에서는 **시스템 설정 → 키보드 → '🌐 키를 눌러 다음 수행'**을 **동작 안 함**으로 설정하면 Fn을 탭해도 이모티콘 선택기가 열리지 않습니다.

### 단축키

| 하려는 일 | macOS | Windows |
|---|---|---|
| 받아쓰기 | **Fn** 누른 채로 | **오른쪽 Alt** 누른 채로 |
| 핸즈프리로 계속 | **Fn** 탭 | **오른쪽 Alt** 탭 |
| 말하면서 번역 | **Shift**도 누르기 | **Shift**도 누르기 |
| 선택한 텍스트를 음성으로 편집 | **Control (⌃)**도 누르기 | **Ctrl**도 누르기 |
| 질문하기 | 설정한 키를 누른 채로 | 설정한 키를 누른 채로 |
| 내 모드 쓰기 | 설정한 키를 누른 채로 | 설정한 키를 누른 채로 |
| 마우스로 받아쓰기 | 설정한 버튼을 누른 채로 또는 클릭 | 설정한 버튼을 누른 채로 또는 클릭 |
| 취소 | **Esc** | **Esc** |

어떤 키나 조합도 쓸 수 있으며, 키와 모드 페이지에서 바꿀 수 있습니다. 마우스 버튼도 함께 쓸 수 있습니다. 어떤 마우스든 옆 버튼, 가운데 버튼, 엄지 버튼을 쓸 수 있고, MX Master는 수신기와 블루투스 모두 됩니다.

## 기능

<p align="center">
  <img src="docs/images/menu-bar.png" height="460" alt="macOS 메뉴 막대 패널: 받아쓰기 방법, 빠른 전환, 최근 받아쓰기">
  <img src="docs/images/tray-windows.png" height="460" alt="Windows 트레이 패널: 받아쓰기 방법, 빠른 전환, 최근 받아쓰기">
</p>

**말하기**
- **말하면서 번역.** 선택한 언어로 입력됩니다.
- **음성으로 편집.** 텍스트를 선택하고 "더 격식 있게", "목록으로 바꿔 줘"라고 말하세요.
- **질문하기.** 전용 키를 누른 채로 물어보세요. 선택한 텍스트에 대해서도 물을 수 있고, 답은 카드에 표시됩니다.
- **내 모드.** "메일 답장으로 써 줘" 같은 지시를 쓰고 키, 실행할 앱, 맥락으로 쓸 선택 텍스트나 클립보드, 전용 모델을 정하세요.
- **실시간 미리 보기(베타).** 말하는 동안 캡슐 위에 내용이 표시됩니다.
- **온디바이스, 키 없이.** 음성 인식을 컴퓨터에서 직접 할 수도 있습니다. 무료이고 오프라인이며 녹음이 밖으로 나가지 않습니다. 정확도는 클라우드 모델보다 조금 낮습니다. 오프라인일 때는 자동으로 대신 처리합니다.

**다듬기**
- **다듬기 정도 선택.** 끔, 가볍게, 표준, 매끄럽게 중에서 고르고, 채팅·메일·코드 앱에는 미리 맞춰 두었습니다. 앱별로 Slack처럼 입력 후 Return을 누르게 할 수도 있습니다.
- **학습하는 어휘.** 이름과 전문 용어를 추가하세요. 붙여넣은 뒤 고친 단어는 자동으로 학습합니다.
- **글쓰기 스타일 학습(선택).** 받아쓰기와 수정에서 문장 부호와 어조 습관을 배워, 고칠 수 있는 짧은 메모로 정리합니다.
- **스니펫.** "내 이메일"이라고 말하면 저장한 텍스트가 그대로 들어갑니다. `{date}`, `{time}`, `{clipboard}`, `{cursor}`는 자동으로 채워집니다.
- **다시 하기.** 지난 받아쓰기를 다시 다듬거나 모드로 처리할 수 있습니다. 이전 버전도 남습니다.

**기록하기**
- **기록과 파일.** 모든 받아쓰기를 검색하고 내보내고 다시 들을 수 있으며, 오디오와 동영상 파일도 받아쓸 수 있습니다.
- **자막과 타임스탬프.** 받아쓴 파일을 SRT나 VTT, 또는 타임스탬프가 있는 텍스트로 저장하세요.
- **스크래치패드.** 받아써 넣을 수 있는 메모장. 입력할 곳이 없을 때의 받아쓰기도 여기에 남습니다.
- **비용을 한눈에.** 홈에 단어 수, 절약한 시간, 비용을 보여 주고 월 한도도 설정할 수 있습니다.
- **동기화 폴더.** iCloud Drive나 OneDrive 같은 폴더를 함께 쓰는 컴퓨터에서 어휘, 스니펫, 모드, 설정이 똑같이 유지됩니다. API 키는 들어가지 않습니다.
- **링크.** `opentypeless://` 링크로 단축어, 런처, 스크립트에서 받아쓰기를 시작하고, 마지막 받아쓰기를 다시 하고, 페이지를 열 수 있습니다.
- **9개 언어, 자동 업데이트.** English, 简体中文, 日本語, 한국어, Español, Português, Français, Deutsch, Русский.

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/history.png" alt="macOS 기록: 받아쓰기에서 정리로 바뀐 부분"><br><sub>기록: 받아쓰기에서 정리로 바뀐 부분</sub></td>
    <td width="50%" align="center"><img src="docs/images/history-windows.png" alt="Windows 기록: 모든 받아쓰기를 검색"><br><sub>Windows 기록: 모든 받아쓰기를 검색</sub></td>
  </tr>
  <tr>
    <td width="50%" align="center"><img src="docs/images/models.png" alt="AI 제공업체: 단계마다 제공업체와 모델 선택"><br><sub>AI 제공업체: 단계마다 제공업체와 모델 선택</sub></td>
    <td width="50%" align="center"><img src="docs/images/vocabulary.png" alt="스타일: 다듬을 때 글을 쓰는 방식"><br><sub>스타일: 다듬을 때 글을 쓰는 방식</sub></td>
  </tr>
</table>

<sub>플랫폼 표시가 없는 스크린샷은 macOS입니다. Windows에도 같은 페이지가 있습니다.</sub>

## 개인정보 보호

- **설정한 제공업체에만.** 오디오와 텍스트는 설정한 제공업체에만 전송됩니다. 그 밖에는 하루 한 번 GitHub에서 업데이트를 확인하고 OpenRouter의 공개 가격표를 내려받는 것뿐입니다. Windows의 실시간 미리 보기는 Windows 음성 인식을 쓰며, 그 온라인 설정을 따릅니다.
- **내 컴퓨터에 남습니다.** 키, 설정, 기록은 모두 내 컴퓨터에 남습니다. 녹음은 기본 한 달 보관되며 기간은 직접 고를 수 있습니다.
- **민감한 텍스트는 건드리지 않습니다.** 암호 입력란은 읽지 않습니다. 커서 주변 텍스트로 이름 철자를 맞추는 기능은 직접 켜기 전까지 꺼져 있습니다.

<details>
<summary><b>로그에 남는 내용</b></summary>

OpenTypeless는 컴퓨터에 로그(`logs` 폴더에 하루 한 파일, 7일 동안 보관, 하루 최대 5 MB)를 남깁니다. 소요 시간, 오류 코드, 설정 이름만 기록하고, 말한 내용, 클립보드, 키는 기록하지 않습니다. 로그는 어디에도 전송되지 않습니다. **일반 → 정보 및 진단**의 **진단 정보 복사**를 누르면 보고서가 클립보드에 복사되어, 원하면 버그 보고에 붙여 넣을 수 있습니다.

</details>

## 개발

한 저장소에 두 개의 네이티브 앱이 있으며, 처리 과정, 다듬기 프롬프트, 설정이 같습니다:

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

빌드와 테스트는 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md), 동작 방식은 [docs/DESIGN.md](docs/DESIGN.md)를 보세요.

## 감사의 말

Typeless에서 영감을 받았습니다. 시스템 연동 방식은 오픈 소스인 [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless), [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless)에서 배웠습니다. 이 프로젝트는 독립적이며 이들 중 어느 것과도 관련이 없습니다. Windows의 온디바이스 인식은 [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice)(FunASR Model License)를 [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)(Apache-2.0)로 실행합니다.

## 라이선스

[MIT](LICENSE)
