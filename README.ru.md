<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <b>Русский</b>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="96" alt="OpenTypeless">
</p>

<h1 align="center">OpenTypeless</h1>

<p align="center">
  <b>Удерживайте клавишу, говорите — и у курсора появляется чистый текст.</b><br>
  Нативный голосовой ввод для macOS и Windows, созданный для длинной диктовки.
</p>

<p align="center">
  <a href="https://github.com/Tyler913/OpenTypeless/releases/latest"><img src="https://img.shields.io/github/v/release/Tyler913/OpenTypeless?label=download" alt="Последняя версия"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-black" alt="macOS 26 или новее">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 или 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="Лицензия MIT"></a>
</p>

<p align="center">
  <a href="#установка">Установка</a> · <a href="#начало-работы">Начало работы</a> · <a href="docs/FEATURES.md">Возможности</a> · <a href="#конфиденциальность">Конфиденциальность</a> · <a href="docs/FAQ.md">Вопросы и ответы</a> · <a href="docs/DEVELOPMENT.md">Сборка из исходников</a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ru/hero.webp" width="100%" alt="Главная в macOS и Windows, над ней капсула записи">
</p>

<table>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ru/long.webp" width="100%" alt="Говорите долго. Он успевает."><br>Речь распознаётся, пока вы говорите, поэтому даже длинная диктовка готова через мгновение после того, как вы отпустите клавишу. Каждая запись сохраняется, и неудачную можно повторить.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ru/clean.webp" width="100%" alt="Сказано сумбурно. Написано чисто."><br>Слова-паразиты и оговорки исчезают, «в четверг, нет, в пятницу» превращается в пятницу, а списки становятся списками. Ваши формулировки, числа и языки остаются.</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ru/voice.webp" width="100%" alt="Спросить, исправить, перевести. Голосом."><br>Выделите текст и скажите «сделай официальнее». Задайте вопрос, и ответ откроется на карточке. Говорите на одном языке, пишите на другом.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ru/keys.webp" width="100%" alt="Ваш ключ. Ваши модели."><br>OpenRouter, OpenAI, Groq, Gemini, Anthropic и другие или модели на вашем компьютере, бесплатно и без интернета. Без аккаунта и без собственного сервера.</td>
  </tr>
</table>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/ru/both.webp" width="100%" alt="Страницы обоих приложений, светлые и тёмные"><br>
  Два нативных приложения: те же страницы и те же возможности.
</p>

## Установка

| | macOS | Windows |
|---|---|---|
| **Требования** | macOS 26 или новее, Apple silicon или Intel | Windows 10 (2004 или новее) или 11, x64 или ARM64 |
| **Где взять** | `brew install --cask tyler913/tap/opentypeless` или `.dmg` со страницы [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) | `OpenTypeless-<version>-windows-x64-setup.exe` со страницы [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) |
| **Какой файл** | `arm64` для Apple silicon, `x64` для Intel | `x64` или `arm64` для Windows на ARM; `.zip` — портативная версия |

Дальше приложение обновляется само.

<details>
<summary><b>macOS пишет, что приложение «повреждено» или его нельзя открыть</b></summary>

Приложение не нотаризовано Apple. Перетащите его в «Программы» и выполните один раз:

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

</details>

<details>
<summary><b>Windows показывает SmartScreen</b></summary>

Нажмите **Подробнее → Выполнить в любом случае**. Права администратора для установки не нужны.

</details>

## Начало работы

1. **Откройте OpenTypeless.** Оно живёт в строке меню (macOS) или в области уведомлений (Windows).
2. **Добавьте ключ.** Приветственный мастер попросит API-ключ. Проще всего [OpenRouter](https://openrouter.ai/keys): одного ключа хватает на всё. Или выберите **Распознавать на устройстве**, чтобы начать вообще без ключа.
3. **Дайте доступ.** В macOS разрешите доступ к **Микрофону** и **Универсальному доступу**, когда появится запрос.
4. **Диктуйте.** Удерживайте **Fn** (macOS) или **правый Alt** (Windows), говорите и отпустите. Текст появится у курсора.

> [!TIP]
> В macOS установите **Системные настройки → Клавиатура → «Нажатие клавиши 🌐»** в **Ничего не делать**, чтобы нажатие Fn не открывало панель эмодзи.

## Конфиденциальность

- **Только вашим провайдерам.** Звук и текст уходят только выбранным вами провайдерам. Кроме этого, приложение раз в день проверяет обновления на GitHub и скачивает публичный прайс-лист OpenRouter. Живой предпросмотр в Windows использует распознавание речи Windows, которое следует её собственной сетевой настройке.
- **Всё остаётся у вас.** Ключи, настройки и история остаются на вашем компьютере. Записи по умолчанию хранятся месяц; срок выбираете вы.
- **Чувствительный текст не трогается.** Поля паролей никогда не читаются. Использование текста рядом с курсором для написания имён выключено, пока вы его не включите.

## Разработка

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

Сборка и тесты — в [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md), устройство — в [docs/DESIGN.md](docs/DESIGN.md).

## Благодарности

Вдохновлено Typeless. Кнопки мыши взяты из [MasterKey](https://github.com/Tyler913/MasterKey), с идеями из [OpenWhispr](https://github.com/OpenWhispr/openwhispr) и [LinearMouse](https://github.com/linearmouse/linearmouse). Подход к интеграции с системой взят из открытых проектов [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) и [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). Этот проект независим и не связан ни с одним из них. Распознавание на устройстве в Windows использует [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) и [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## Лицензия

[MIT](LICENSE)
