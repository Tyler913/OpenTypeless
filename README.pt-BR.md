<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <b>Português</b> · <a href="README.fr.md">Français</a> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="112" alt="OpenTypeless">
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
  <a href="#instalar">Instalar</a> · <a href="#primeiros-passos">Primeiros passos</a> · <a href="#recursos">Recursos</a> · <a href="#privacidade">Privacidade</a> · <a href="docs/FAQ.md">Perguntas frequentes</a> · <a href="docs/DEVELOPMENT.md">Compilar do código-fonte</a>
</p>

<p align="center">
  <img src="docs/images/recording.png" width="420" alt="A cápsula de gravação, com a prévia das suas palavras acima dela">
</p>

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/home.png" alt="Início no macOS: tempo economizado, palavras, gasto e atividade"><br><sub>Início no macOS</sub></td>
    <td width="50%" align="center"><img src="docs/images/home-windows.png" alt="Início no Windows: a mesma página, com a aparência do Windows"><br><sub>Início no Windows</sub></td>
  </tr>
</table>

## Por que OpenTypeless

A maioria dos apps de ditado vai bem com uma frase e falha em dois minutos de fala: tempo esgotado, resultado vazio, texto perdido. O OpenTypeless foi feito exatamente para isso.

| | |
|---|---|
| 🎙️ **Fale o quanto quiser** | O áudio é cortado nas suas pausas e transcrito enquanto você fala, então até um ditado longo fica pronto logo depois de soltar a tecla. |
| 🛟 **Nenhuma palavra se perde** | Cada trecho tenta de novo por conta própria, um modelo lento ganha um reserva e toda gravação é salva para poder ser refeita. |
| ✍️ **Parece digitado por você** | Vícios de linguagem e recomeços somem, “quarta, não, quinta” vira quinta e listas viram listas. Suas palavras, números e idiomas ficam. |
| 🔑 **Use sua própria chave** | OpenRouter, OpenAI, Groq, Gemini, Anthropic, DeepSeek e outros, ou modelos locais com Ollama e LM Studio. Sem conta e sem servidor próprio. |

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
4. **Dite.** Segure o atalho, fale e solte. O texto aparece no cursor.

<p align="center">
  <img src="docs/images/onboarding.png" width="560" alt="O guia de boas-vindas: escolha um provedor e cole uma chave, ou use o reconhecimento no dispositivo">
</p>

> [!TIP]
> No macOS, defina **Ajustes do Sistema → Teclado → "Pressionar a tecla 🌐 para"** como **Não Fazer Nada**, para que tocar em Fn não abra o seletor de emojis.

### Atalhos

| Para | macOS | Windows |
|---|---|---|
| Ditar | Segure **Fn** | Segure **Alt direito** |
| Continuar com mãos livres | Toque em **Fn** | Toque em **Alt direito** |
| Traduzir enquanto fala | Adicione **Shift** | Adicione **Shift** |
| Editar com a voz o texto selecionado | Adicione **Control (⌃)** | Adicione **Ctrl** |
| Fazer uma pergunta | Segure a tecla que você definir | Segure a tecla que você definir |
| Usar um modo seu | Segure a tecla que você definir | Segure a tecla que você definir |
| Ditar com o mouse | Segure ou clique o botão que você definir | Segure ou clique o botão que você definir |
| Cancelar | **Esc** | **Esc** |

Qualquer tecla ou combinação serve; mude na página Teclas e modos. Um botão do mouse também funciona: lateral, do meio ou do polegar, em qualquer mouse, inclusive um MX Master, pelo receptor ou por Bluetooth.

## Recursos

<p align="center">
  <img src="docs/images/menu-bar.png" height="460" alt="O painel da barra de menus no macOS: como ditar, atalhos rápidos e os ditados recentes">
  <img src="docs/images/tray-windows.png" height="460" alt="O painel da bandeja no Windows: como ditar, atalhos rápidos e os ditados recentes">
</p>

**Falar**
- **Traduza enquanto fala.** Suas palavras saem no idioma escolhido.
- **Edite com a voz.** Selecione um texto e diga “deixe mais formal” ou “transforme numa lista”.
- **Perguntar.** Segure a tecla e pergunte, também sobre o texto selecionado; a resposta abre em um cartão.
- **Seus modos.** Escreva uma instrução, como “responda como um e-mail”, e dê a ela uma tecla, os apps em que roda, a seleção ou a área de transferência como contexto e um modelo próprio.
- **Prévia ao vivo (beta).** Veja suas palavras acima da cápsula enquanto fala.
- **No dispositivo, sem chave.** A transcrição também pode rodar no seu computador: gratuita, offline e privada, um pouco menos precisa que os modelos na nuvem. Também assume quando você está offline.

**Limpar**
- **Limpeza do seu jeito.** Desligada, Leve, Normal ou Polida, já ajustada para apps de chat, e-mail e código. Por app você também pode apertar Enter depois de inserir, como no Slack.
- **Vocabulário que aprende.** Adicione nomes e jargões; palavras que você corrige depois de colar são aprendidas sozinhas.
- **Aprende como você escreve (opcional).** Sua pontuação e seu tom, aprendidos dos seus ditados e correções numa nota curta que você pode editar.
- **Trechos prontos.** Diga “meu e-mail” e o texto salvo entra, palavra por palavra. `{date}`, `{time}`, `{clipboard}` e `{cursor}` se preenchem sozinhos.
- **Refazer.** Limpe de novo um ditado antigo ou passe um modo nele. As versões anteriores ficam guardadas.

**Acompanhar**
- **Histórico e arquivos.** Todo ditado pode ser buscado, exportado e ouvido de novo, e arquivos de áudio ou vídeo também podem ser transcritos.
- **Legendas e marcações de tempo.** Salve um arquivo transcrito como SRT ou VTT, ou como texto com marcações de tempo.
- **Bloco de notas.** Um bloco para ditar, onde também fica guardado um ditado que não tinha onde entrar.
- **Saiba quanto gasta.** Palavras, tempo economizado e custo na tela Início, com um limite mensal opcional.
- **Pasta de sincronização.** Suas palavras, trechos, modos e ajustes ficam iguais em todos os computadores que compartilham uma pasta, como iCloud Drive ou OneDrive. As chaves de API nunca entram.
- **Links.** Links `opentypeless://` começam um ditado, refazem o último ou abrem uma página, a partir de Atalhos, de um launcher ou de um script.
- **Nove idiomas, atualizações automáticas.** English, 简体中文, 日本語, 한국어, Español, Português, Français, Deutsch, Русский.

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/history.png" alt="Histórico no macOS: o que a limpeza mudou em um ditado"><br><sub>Histórico: o que a limpeza mudou em um ditado</sub></td>
    <td width="50%" align="center"><img src="docs/images/history-windows.png" alt="Histórico no Windows: todo ditado, com busca"><br><sub>Histórico no Windows: todo ditado, com busca</sub></td>
  </tr>
  <tr>
    <td width="50%" align="center"><img src="docs/images/models.png" alt="Provedores de IA: um provedor e um modelo para cada etapa"><br><sub>Provedores de IA: um provedor e um modelo para cada etapa</sub></td>
    <td width="50%" align="center"><img src="docs/images/vocabulary.png" alt="Estilo: como a limpeza escreve seu texto"><br><sub>Estilo: como a limpeza escreve seu texto</sub></td>
  </tr>
</table>

<sub>As imagens sem plataforma indicada são do macOS. O Windows tem as mesmas páginas.</sub>

## Privacidade

- **Só para os seus provedores.** Áudio e texto vão só para os provedores que você configurar. Fora isso, o app só procura atualizações no GitHub uma vez por dia e baixa a lista pública de preços do OpenRouter. A prévia ao vivo no Windows usa o reconhecimento de fala do Windows, que segue a configuração online dele.
- **Fica no seu computador.** Chaves, ajustes e histórico ficam no seu computador. As gravações ficam guardadas por um mês por padrão; você escolhe por quanto tempo.
- **Texto sensível fica de fora.** Campos de senha nunca são lidos. Usar o texto perto do cursor para acertar nomes fica desligado até você ativar.

<details>
<summary><b>O que o log guarda</b></summary>

O OpenTypeless mantém um log no seu computador (um arquivo por dia na pasta `logs`, guardado por 7 dias, no máximo 5 MB por dia) do que aconteceu: tempos, códigos de erro e ajustes pelo nome, nunca o que você disse, sua área de transferência ou suas chaves. O log não é enviado para lugar nenhum; **Copiar diagnóstico** em Geral → Sobre e diagnóstico coloca um relatório na área de transferência para você colar em um relato de bug, se quiser.

</details>

## Desenvolvimento

Dois apps nativos em um repositório, com o mesmo processamento, o mesmo prompt de limpeza e os mesmos ajustes:

- [`macos/`](macos): Swift / SwiftUI
- [`windows/`](windows): C# / WinUI 3

Veja [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) para compilar e testar, e [docs/DESIGN.md](docs/DESIGN.md) para saber como funcionam.

## Agradecimentos

Inspirado no Typeless. A abordagem de integração com o sistema foi aprendida com os projetos livres [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) e [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). Este projeto é independente e não tem vínculo com nenhum deles. O reconhecimento no dispositivo do Windows usa [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) com [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## Licença

[MIT](LICENSE)
