<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <b>Português</b> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="96" alt="OpenTypeless">
</p>

<h1 align="center">OpenTypeless</h1>

<p align="center">
  <b>Segure uma tecla, fale e receba texto limpo no cursor.</b><br>
  Ditado nativo para macOS e Windows, feito para ditados longos.
</p>

<p align="center">
  <a href="https://github.com/Tyler913/OpenTypeless/releases/latest"><img src="https://img.shields.io/github/v/release/Tyler913/OpenTypeless?label=download" alt="Versão mais recente"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-black" alt="macOS 26 ou posterior">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 ou 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="Licença MIT"></a>
</p>

<p align="center">
  <a href="#instalar">Instalar</a> · <a href="#primeiros-passos">Primeiros passos</a> · <a href="docs/FEATURES.md">Recursos</a> · <a href="#privacidade">Privacidade</a> · <a href="docs/FAQ.md">Perguntas frequentes</a> · <a href="docs/DEVELOPMENT.md">Compilar do código-fonte</a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/pt-BR/hero.webp" width="100%" alt="Início no macOS e no Windows, com a cápsula de gravação acima">
</p>

<table>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/pt-BR/long.webp" width="100%" alt="Fale à vontade. Ele acompanha."><br>A transcrição acontece enquanto você fala, então até um ditado longo fica pronto logo depois de soltar a tecla. Toda gravação é salva para poder ser refeita.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/pt-BR/clean.webp" width="100%" alt="Fale do seu jeito. Leia limpo."><br>Vícios de linguagem e recomeços somem, “quinta, não, sexta” vira sexta e listas viram listas. Suas palavras, números e idiomas ficam.</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/pt-BR/voice.webp" width="100%" alt="Pergunte, edite, traduza. É só falar."><br>Selecione um texto e diga “deixe mais formal”. Pergunte, e a resposta abre em um cartão. Fale em um idioma e escreva em outro.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/pt-BR/keys.webp" width="100%" alt="Sua chave. Seus modelos."><br>OpenRouter, OpenAI, Groq, Gemini, Anthropic e outros, ou modelos no seu próprio computador, grátis e offline. Sem conta e sem servidor próprio.</td>
  </tr>
</table>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/pt-BR/both.webp" width="100%" alt="Páginas dos dois apps, no claro e no escuro"><br>
  Dois apps nativos com as mesmas páginas e os mesmos recursos.
</p>

## Instalar

| | macOS | Windows |
|---|---|---|
| **Requer** | macOS 26 ou posterior, Apple silicon ou Intel | Windows 10 (2004 ou posterior) ou 11, x64 ou ARM64 |
| **Como obter** | `brew install --cask tyler913/tap/opentypeless`, ou o `.dmg` em [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) | `OpenTypeless-<version>-windows-x64-setup.exe` em [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) |
| **Qual arquivo** | `arm64` para Apple silicon, `x64` para Intel | `x64`, ou `arm64` para Windows em ARM; o `.zip` é portátil |

Depois disso, o app se atualiza sozinho.

<details>
<summary><b>O macOS diz que o app “está danificado” ou não pode ser aberto</b></summary>

O app não é notarizado pela Apple. Arraste-o para Aplicativos e rode isto uma vez:

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

</details>

<details>
<summary><b>O Windows mostra o SmartScreen</b></summary>

Clique em **Mais informações → Executar assim mesmo**. O instalador não precisa de permissão de administrador.

</details>

## Primeiros passos

1. **Abra o OpenTypeless.** Ele fica na barra de menus (macOS) ou na área de notificação (Windows).
2. **Adicione uma chave.** O guia de boas-vindas pede uma chave de API. O [OpenRouter](https://openrouter.ai/keys) é o mais fácil: uma chave serve para tudo. Ou escolha **Usar o reconhecimento no dispositivo** para começar sem nenhuma chave.
3. **Dê as permissões.** No macOS, permita o **Microfone** e a **Acessibilidade** quando for pedido.
4. **Dite.** Segure **Fn** (macOS) ou **Alt direito** (Windows), fale e solte. O texto aparece no cursor.

> [!TIP]
> No macOS, defina **Ajustes do Sistema → Teclado → "Pressionar a tecla 🌐 para"** como **Não Fazer Nada**, para que tocar em Fn não abra o seletor de emojis.

## Privacidade

- **Só para os seus provedores.** Áudio e texto vão só para os provedores que você configurar. Fora isso, o app só procura atualizações no GitHub uma vez por dia e baixa a lista pública de preços do OpenRouter. A prévia ao vivo no Windows usa o reconhecimento de fala do Windows, que segue a configuração online dele.
- **Fica no seu computador.** Chaves, ajustes e histórico ficam no seu computador. As gravações ficam guardadas por um mês por padrão; você escolhe por quanto tempo.
- **Texto sensível fica de fora.** Campos de senha nunca são lidos. Usar o texto perto do cursor para acertar nomes fica desligado até você ativar.

## Desenvolvimento

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

Veja [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) para compilar e testar, e [docs/DESIGN.md](docs/DESIGN.md) para saber como funcionam.

## Agradecimentos

Inspirado no Typeless. Os botões do mouse vêm do [MasterKey](https://github.com/Tyler913/MasterKey), com ideias do [OpenWhispr](https://github.com/OpenWhispr/openwhispr) e do [LinearMouse](https://github.com/linearmouse/linearmouse). A abordagem de integração com o sistema foi aprendida com os projetos livres [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) e [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). Este projeto é independente e não tem vínculo com nenhum deles. O reconhecimento no dispositivo do Windows usa [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) com [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## Licença

[MIT](LICENSE)
