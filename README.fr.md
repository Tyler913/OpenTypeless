<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <b>Français</b> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="96" alt="OpenTypeless">
</p>

<h1 align="center">OpenTypeless</h1>

<p align="center">
  <b>Maintenez une touche, parlez, et le texte propre arrive au curseur.</b><br>
  La dictée native pour macOS et Windows, pensée pour les longues dictées.
</p>

<p align="center">
  <a href="https://github.com/Tyler913/OpenTypeless/releases/latest"><img src="https://img.shields.io/github/v/release/Tyler913/OpenTypeless?label=download" alt="Dernière version"></a>
  <img src="https://img.shields.io/badge/macOS-26%2B-black" alt="macOS 26 ou ultérieur">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 ou 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-green" alt="Licence MIT"></a>
</p>

<p align="center">
  <a href="#installer">Installer</a> · <a href="#prise-en-main">Prise en main</a> · <a href="docs/FEATURES.md">Fonctionnalités</a> · <a href="#confidentialité">Confidentialité</a> · <a href="docs/FAQ.md">FAQ</a> · <a href="docs/DEVELOPMENT.md">Compiler depuis les sources</a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/fr/hero.webp" width="100%" alt="L’accueil sur macOS et Windows, la capsule d’enregistrement au-dessus">
</p>

<table>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/fr/long.webp" width="100%" alt="Parlez longtemps. Il suit."><br>La transcription se fait pendant que vous parlez : même une longue dictée est prête un instant après avoir relâché la touche. Chaque enregistrement est conservé pour pouvoir le relancer.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/fr/clean.webp" width="100%" alt="Dites-le en vrac. Lisez-le au propre."><br>Les tics de langage et les faux départs disparaissent, « jeudi, non, vendredi » devient vendredi, et les listes deviennent des listes. Vos mots, chiffres et langues restent.</td>
  </tr>
  <tr>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/fr/voice.webp" width="100%" alt="Demander, modifier, traduire. À la voix."><br>Sélectionnez un texte et dites « rends-le plus formel ». Posez une question, la réponse s’ouvre sur une carte. Parlez dans une langue, écrivez dans une autre.</td>
    <td width="50%" valign="top"><img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/fr/keys.webp" width="100%" alt="Votre clé. Vos modèles."><br>OpenRouter, OpenAI, Groq, Gemini, Anthropic et d’autres, ou des modèles sur votre ordinateur, gratuits et hors ligne. Pas de compte, pas de serveur maison.</td>
  </tr>
</table>

<p align="center">
  <img src="https://raw.githubusercontent.com/Tyler913/OpenTypeless/readme-pictures/fr/both.webp" width="100%" alt="Des pages des deux apps, en clair et en sombre"><br>
  Deux apps natives : mêmes pages, mêmes fonctionnalités.
</p>

## Installer

| | macOS | Windows |
|---|---|---|
| **Nécessite** | macOS 26 ou ultérieur, Apple silicon ou Intel | Windows 10 (2004 ou ultérieur) ou 11, x64 ou ARM64 |
| **Où l’obtenir** | `brew install --cask tyler913/tap/opentypeless`, ou le `.dmg` depuis [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) | `OpenTypeless-<version>-windows-x64-setup.exe` depuis [Releases](https://github.com/Tyler913/OpenTypeless/releases/latest) |
| **Quel fichier** | `arm64` pour Apple silicon, `x64` pour Intel | `x64`, ou `arm64` pour Windows sur ARM ; le `.zip` est portable |

Ensuite, l’app se met à jour toute seule.

<details>
<summary><b>macOS dit que l’app « est endommagée » ou ne peut pas être ouverte</b></summary>

L’app n’est pas notarisée par Apple. Glissez-la dans Applications, puis lancez ceci une fois :

```bash
xattr -dr com.apple.quarantine /Applications/OpenTypeless.app
```

</details>

<details>
<summary><b>Windows affiche SmartScreen</b></summary>

Cliquez sur **Informations complémentaires → Exécuter quand même**. L’installation ne demande aucun droit administrateur.

</details>

## Prise en main

1. **Ouvrez OpenTypeless.** Il se trouve dans la barre des menus (macOS) ou la zone de notification (Windows).
2. **Ajoutez une clé.** Le guide de bienvenue demande une clé API. [OpenRouter](https://openrouter.ai/keys) est le plus simple : une clé suffit pour tout. Ou choisissez **Utiliser la reconnaissance sur l’appareil** pour commencer sans aucune clé.
3. **Autorisez l’accès.** Sur macOS, autorisez le **Micro** et l’**Accessibilité** quand c’est demandé.
4. **Dictez.** Maintenez **Fn** (macOS) ou **Alt droite** (Windows), parlez, relâchez. Le texte apparaît au curseur.

> [!TIP]
> Sur macOS, réglez **Réglages Système → Clavier → « Appuyer sur la touche 🌐 pour »** sur **Ne rien faire**, pour qu’un appui sur Fn n’ouvre pas le sélecteur d’emoji.

## Confidentialité

- **Uniquement vers vos fournisseurs.** L’audio et le texte ne vont qu’aux fournisseurs que vous configurez. À part ça, l’app vérifie les mises à jour sur GitHub une fois par jour et télécharge la liste de prix publique d’OpenRouter. L’aperçu en direct sur Windows utilise la reconnaissance vocale de Windows, qui suit son propre réglage en ligne.
- **Tout reste chez vous.** Clés, réglages et historique restent sur votre ordinateur. Les enregistrements sont gardés un mois par défaut ; vous choisissez la durée.
- **Pas touche au texte sensible.** Les champs de mot de passe ne sont jamais lus. Utiliser le texte autour du curseur pour orthographier les noms est désactivé tant que vous ne l’activez pas.

## Développement

- [`macos/`](macos) : Swift / SwiftUI
- [`windows/`](windows) : C# / WinUI 3

Voir [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) pour les compiler et les tester, et [docs/DESIGN.md](docs/DESIGN.md) pour leur fonctionnement.

## Remerciements

Inspiré par Typeless. Les boutons de souris viennent de [MasterKey](https://github.com/Tyler913/MasterKey), avec des idées d’[OpenWhispr](https://github.com/OpenWhispr/openwhispr) et de [LinearMouse](https://github.com/linearmouse/linearmouse). L’approche de l’intégration au système a été apprise des projets libres [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) et [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). Ce projet est indépendant et n’est affilié à aucun d’entre eux. La reconnaissance sur l’appareil sous Windows utilise [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) avec [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## Licence

[MIT](LICENSE)
