<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <b>Español</b> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="96" alt="OpenTypeless">
</p>

<h1 align="center">OpenTypeless</h1>

<p align="center">
  <b>Mantén pulsada una tecla, habla y obtén texto limpio en el cursor.</b><br>
  Dictado nativo para macOS y Windows, pensado para dictados largos.
</p>

<p align="center">
  <a href="https://github.com/Tyler913/OpenTypeless/releases/latest"><img src="https://img.shields.io/github/v/release/Tyler913/OpenTypeless?label=download" alt="Última versión"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-black" alt="macOS 26 o posterior">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 u 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="Licencia MIT"></a>
</p>

<p align="center">
  <a href="#instalar">Instalar</a> · <a href="#primeros-pasos">Primeros pasos</a> · <a href="docs/FEATURES.md">Funciones</a> · <a href="#privacidad">Privacidad</a> · <a href="docs/FAQ.md">Preguntas frecuentes</a> · <a href="docs/DEVELOPMENT.md">Compilar desde el código</a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/es/hero.webp" width="100%" alt="Inicio en macOS y Windows, con la cápsula de grabación encima">
</p>

<table>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/es/long.webp" width="100%" alt="Habla sin parar. Te sigue el ritmo."><br>Se transcribe mientras hablas, así que hasta un dictado largo está listo un momento después de soltar la tecla. Cada grabación se guarda para poder reintentarla.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/es/clean.webp" width="100%" alt="Dilo a tu aire. Léelo limpio."><br>Desaparecen las muletillas y los titubeos, «jueves, no, viernes» queda en viernes y las listas salen como listas. Tus palabras, cifras e idiomas se mantienen.</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/es/voice.webp" width="100%" alt="Pregunta, edita, traduce. Solo dilo."><br>Selecciona un texto y di «hazlo más formal». Pregunta, y la respuesta se abre en una tarjeta. Habla en un idioma y escribe en otro.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/es/keys.webp" width="100%" alt="Tu clave. Tus modelos."><br>OpenRouter, OpenAI, Groq, Gemini, Anthropic y más, o modelos en tu propio ordenador, gratis y sin conexión. Sin cuenta y sin servidor propio.</td>
  </tr>
</table>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/es/both.webp" width="100%" alt="Páginas de ambas apps, en claro y oscuro"><br>
  Dos apps nativas con las mismas páginas y las mismas funciones.
</p>

## Instalar

| | macOS | Windows |
|---|---|---|
| **Requiere** | macOS 26 o posterior, Apple silicon o Intel | Windows 10 (2004 o posterior) u 11, x64 o ARM64 |
| **Cómo obtenerlo** | `brew install --cask tyler913/tap/opentypeless`, o el `.dmg` de [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) | `OpenTypeless-<version>-windows-x64-setup.exe` de [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) |
| **Qué archivo** | `arm64` para Apple silicon, `x64` para Intel | `x64`, o `arm64` para Windows en ARM; el `.zip` es portable |

Después, la app se actualiza sola.

<details>
<summary><b>macOS dice que la app «está dañada» o que no se puede abrir</b></summary>

La app no está notarizada por Apple. Arrástrala a Aplicaciones y ejecuta esto una vez:

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

</details>

<details>
<summary><b>Windows muestra SmartScreen</b></summary>

Pulsa **Más información → Ejecutar de todas formas**. El instalador no necesita permisos de administrador.

</details>

## Primeros pasos

1. **Abre OpenTypeless.** Vive en la barra de menús (macOS) o en el área de notificación (Windows).
2. **Añade una clave.** La guía de bienvenida te pide una clave de API. [OpenRouter](https://openrouter.ai/keys) es lo más fácil: una clave sirve para todo. O elige **Usar el reconocimiento en el dispositivo** para empezar sin ninguna clave.
3. **Da los permisos.** En macOS, permite el acceso al **Micrófono** y a **Accesibilidad** cuando se te pida.
4. **Dicta.** Mantén **Fn** (macOS) o **Alt derecha** (Windows), habla y suelta. El texto aparece en el cursor.

> [!TIP]
> En macOS, pon **Ajustes del Sistema → Teclado → «Pulsar la tecla 🌐 para»** en **No hacer nada**, para que tocar Fn no abra el selector de emojis.

## Privacidad

- **Solo a tus proveedores.** El audio y el texto solo van a los proveedores que configures. Aparte de eso, la app solo busca actualizaciones en GitHub una vez al día y descarga la lista pública de precios de OpenRouter. La vista previa en directo de Windows usa el reconocimiento de voz de Windows, que sigue su propio ajuste en línea.
- **Se queda en tu ordenador.** Las claves, los ajustes y el historial se quedan en tu ordenador. Las grabaciones se guardan un mes por defecto; tú eliges cuánto.
- **Nada de texto sensible.** Los campos de contraseña nunca se leen. Usar el texto junto al cursor para escribir bien los nombres está desactivado salvo que lo actives.

## Desarrollo

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

Consulta [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) para compilarlas y probarlas, y [docs/DESIGN.md](docs/DESIGN.md) para saber cómo funcionan.

## Agradecimientos

Inspirado en Typeless. Los botones del ratón vienen de [MasterKey](https://github.com/Tyler913/MasterKey), con ideas de [OpenWhispr](https://github.com/OpenWhispr/openwhispr) y [LinearMouse](https://github.com/linearmouse/linearmouse). El enfoque de integración con el sistema se aprendió de los proyectos libres [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) y [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). Este proyecto es independiente y no está afiliado a ninguno de ellos. El reconocimiento en el dispositivo de Windows usa [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) con [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## Licencia

[MIT](LICENSE)
