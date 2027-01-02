<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <b>Español</b> · <a href="README.pt-BR.md">Português</a> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="112" alt="OpenTypeless">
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
  <a href="#instalar">Instalar</a> · <a href="#primeros-pasos">Primeros pasos</a> · <a href="#funciones">Funciones</a> · <a href="#privacidad">Privacidad</a> · <a href="docs/FAQ.md">Preguntas frecuentes</a> · <a href="docs/DEVELOPMENT.md">Compilar desde el código</a>
</p>

<p align="center">
  <img src="docs/images/recording.png" width="420" alt="La cápsula de grabación, con tus palabras en vista previa encima">
</p>

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/home.png" alt="Inicio en macOS: tiempo ahorrado, palabras, gasto y actividad"><br><sub>Inicio en macOS</sub></td>
    <td width="50%" align="center"><img src="docs/images/home-windows.png" alt="Inicio en Windows: la misma página, con el aspecto de Windows"><br><sub>Inicio en Windows</sub></td>
  </tr>
</table>

## Por qué OpenTypeless

La mayoría de las apps de dictado van bien con una frase y fallan con dos minutos seguidos de habla: tiempos agotados, resultados vacíos, texto perdido. OpenTypeless está hecho justo para eso.

| | |
|---|---|
| 🎙️ **Habla todo lo que quieras** | El audio se corta en tus pausas y se transcribe mientras hablas, así que hasta un dictado largo está listo un momento después de soltar la tecla. |
| 🛟 **No se pierde ni una palabra** | Cada fragmento se reintenta por separado, un modelo lento tiene respaldo y cada grabación se guarda para poder reintentarla. |
| ✍️ **Como si lo hubieras escrito** | Desaparecen las muletillas y los titubeos, «miércoles, no, jueves» queda en jueves y las listas salen como listas. Tus palabras, cifras e idiomas se mantienen. |
| 🔑 **Usa tu propia clave** | OpenRouter, OpenAI, Groq, Gemini, Anthropic, DeepSeek y más, o modelos locales con Ollama y LM Studio. Sin cuenta y sin servidor propio. |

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
4. **Dicta.** Mantén el atajo, habla y suelta. El texto aparece en el cursor.

<p align="center">
  <img src="docs/images/onboarding.png" width="560" alt="La guía de bienvenida: elige un proveedor y pega una clave, o usa el reconocimiento en el dispositivo">
</p>

> [!TIP]
> En macOS, pon **Ajustes del Sistema → Teclado → «Pulsar la tecla 🌐 para»** en **No hacer nada**, para que tocar Fn no abra el selector de emojis.

### Atajos

| Para | macOS | Windows |
|---|---|---|
| Dictar | Mantén **Fn** | Mantén **Alt derecha** |
| Seguir con manos libres | Toca **Fn** | Toca **Alt derecha** |
| Traducir mientras hablas | Añade **Mayús** | Añade **Mayús** |
| Editar con la voz el texto seleccionado | Añade **Control (⌃)** | Añade **Ctrl** |
| Preguntar | Mantén la tecla que elijas | Mantén la tecla que elijas |
| Usar un modo tuyo | Mantén la tecla que elijas | Mantén la tecla que elijas |
| Dictar con el ratón | Mantén o pulsa el botón que elijas | Mantén o pulsa el botón que elijas |
| Cancelar | **Esc** | **Esc** |

Sirve cualquier tecla o combinación; cámbiala en la página Teclas y modos. También puedes usar un botón del ratón: el lateral, el central o el del pulgar de cualquier ratón, incluido un MX Master, con receptor o Bluetooth.

## Funciones

<p align="center">
  <img src="docs/images/menu-bar.png" height="460" alt="El panel de la barra de menús en macOS: cómo dictar, interruptores rápidos y los dictados recientes">
  <img src="docs/images/tray-windows.png" height="460" alt="El panel de la bandeja en Windows: cómo dictar, interruptores rápidos y los dictados recientes">
</p>

**Hablar**
- **Traduce mientras hablas.** Tus palabras salen en el idioma que elegiste.
- **Edita con la voz.** Selecciona texto y di «hazlo más formal» o «conviértelo en una lista».
- **Preguntar.** Mantén su tecla y pregunta, también sobre el texto seleccionado; la respuesta se abre en una tarjeta.
- **Tus modos.** Escribe una instrucción, como «responde como un correo», y dale una tecla, las apps en las que se ejecuta, la selección o el portapapeles como contexto y su propio modelo.
- **Vista previa en directo (beta).** Ve tus palabras sobre la cápsula mientras hablas.
- **En el dispositivo, sin clave.** La transcripción también puede hacerse en tu ordenador: gratis, sin conexión y privada, algo menos precisa que los modelos en la nube. También toma el relevo cuando no hay conexión.

**Limpiar**
- **Limpieza a tu medida.** Desactivada, Ligera, Estándar o Pulida, ya ajustada para apps de chat, correo y código. Por app también puedes pulsar Intro tras insertar, como en Slack.
- **Un vocabulario que aprende.** Añade nombres y jerga; las palabras que corriges tras pegar se aprenden solas.
- **Aprende cómo escribes (opcional).** Tu puntuación y tu tono, aprendidos de tus dictados y correcciones en una nota breve que puedes editar.
- **Fragmentos.** Di «mi correo» y entra el texto que guardaste, palabra por palabra. `{date}`, `{time}`, `{clipboard}` y `{cursor}` se rellenan solos.
- **Rehacer.** Limpia de nuevo un dictado anterior o pásale un modo. Las versiones anteriores se conservan.

**Llevar la cuenta**
- **Historial y archivos.** Cada dictado se puede buscar, exportar y volver a escuchar, y también puedes transcribir archivos de audio o vídeo.
- **Subtítulos y marcas de tiempo.** Guarda un archivo transcrito como SRT o VTT, o como texto con marcas de tiempo.
- **Bloc de notas.** Un bloc en el que dictar, donde también se guarda un dictado que no tiene dónde ir.
- **Controla el gasto.** Palabras, tiempo ahorrado y coste en Inicio, con un límite mensual opcional.
- **Carpeta de sincronización.** Tus palabras, fragmentos, modos y ajustes son los mismos en todos los ordenadores que comparten una carpeta, como iCloud Drive u OneDrive. Las claves API nunca se incluyen.
- **Enlaces.** Los enlaces `opentypeless://` empiezan un dictado, rehacen el último o abren una página, desde Atajos, un lanzador o un script.
- **Nueve idiomas, actualizaciones automáticas.** English, 简体中文, 日本語, 한국어, Español, Português, Français, Deutsch, Русский.

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/history.png" alt="Historial en macOS: lo que cambió la limpieza en un dictado"><br><sub>Historial: lo que cambió la limpieza en un dictado</sub></td>
    <td width="50%" align="center"><img src="docs/images/history-windows.png" alt="Historial en Windows: cada dictado, con búsqueda"><br><sub>Historial en Windows: cada dictado, con búsqueda</sub></td>
  </tr>
  <tr>
    <td width="50%" align="center"><img src="docs/images/models.png" alt="Proveedores de IA: un proveedor y un modelo para cada paso"><br><sub>Proveedores de IA: un proveedor y un modelo para cada paso</sub></td>
    <td width="50%" align="center"><img src="docs/images/vocabulary.png" alt="Estilo: cómo escribe la limpieza tu texto"><br><sub>Estilo: cómo escribe la limpieza tu texto</sub></td>
  </tr>
</table>

<sub>Las imágenes sin plataforma indicada son de macOS. Windows tiene las mismas páginas.</sub>

## Privacidad

- **Solo a tus proveedores.** El audio y el texto solo van a los proveedores que configures. Aparte de eso, la app solo busca actualizaciones en GitHub una vez al día y descarga la lista pública de precios de OpenRouter. La vista previa en directo de Windows usa el reconocimiento de voz de Windows, que sigue su propio ajuste en línea.
- **Se queda en tu ordenador.** Las claves, los ajustes y el historial se quedan en tu ordenador. Las grabaciones se guardan un mes por defecto; tú eliges cuánto.
- **Nada de texto sensible.** Los campos de contraseña nunca se leen. Usar el texto junto al cursor para escribir bien los nombres está desactivado salvo que lo actives.

<details>
<summary><b>Qué guarda el registro</b></summary>

OpenTypeless guarda un registro en tu ordenador (un archivo al día en la carpeta `logs`, que se guarda 7 días, 5 MB al día como máximo) de lo que pasó: tiempos, códigos de error y ajustes por nombre, nunca lo que dijiste, tu portapapeles ni tus claves. El registro no se envía a ningún sitio; **Copiar diagnóstico** en General → Acerca de y diagnóstico pone un informe en tu portapapeles para que lo pegues en un informe de error si quieres.

</details>

## Desarrollo

Dos apps nativas en un repositorio, con el mismo proceso, el mismo prompt de limpieza y los mismos ajustes:

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

Consulta [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) para compilarlas y probarlas, y [docs/DESIGN.md](docs/DESIGN.md) para saber cómo funcionan.

## Agradecimientos

Inspirado en Typeless. El enfoque de integración con el sistema se aprendió de los proyectos libres [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) y [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). Este proyecto es independiente y no está afiliado a ninguno de ellos. El reconocimiento en el dispositivo de Windows usa [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) con [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## Licencia

[MIT](LICENSE)
