<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.es.md">Español</a> · <a href="README.pt-BR.md">Português</a> · <b>Français</b> · <a href="README.de.md">Deutsch</a> · <a href="README.ru.md">Русский</a>
</p>

<p align="center">
  <img src="macos/Resources/AppIcon.png" width="112" alt="OpenTypeless">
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
  <a href="#installer">Installer</a> · <a href="#prise-en-main">Prise en main</a> · <a href="#fonctionnalités">Fonctionnalités</a> · <a href="#confidentialité">Confidentialité</a> · <a href="docs/FAQ.md">FAQ</a> · <a href="docs/DEVELOPMENT.md">Compiler depuis les sources</a>
</p>

<p align="center">
  <img src="docs/images/recording.png" width="420" alt="La capsule d’enregistrement, avec l’aperçu de vos mots au-dessus">
</p>

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/home.png" alt="Accueil sur macOS : temps gagné, mots, dépenses et activité"><br><sub>Accueil sur macOS</sub></td>
    <td width="50%" align="center"><img src="docs/images/home-windows.png" alt="Accueil sur Windows : la même page, avec le style de Windows"><br><sub>Accueil sur Windows</sub></td>
  </tr>
</table>

## Pourquoi OpenTypeless

La plupart des apps de dictée s’en sortent pour une phrase et cèdent sur deux minutes de parole : délais dépassés, résultats vides, texte perdu. OpenTypeless est conçu précisément pour ça.

| | |
|---|---|
| 🎙️ **Parlez aussi longtemps que vous voulez** | L’audio est coupé à vos pauses et transcrit pendant que vous parlez : même une longue dictée est prête un instant après avoir relâché la touche. |
| 🛟 **Aucun mot perdu** | Chaque segment est réessayé à part, un modèle lent a une solution de secours, et chaque enregistrement est conservé pour pouvoir le relancer. |
| ✍️ **Comme si vous l’aviez tapé** | Les tics de langage et les faux départs disparaissent, « mercredi, non, jeudi » devient jeudi, et les listes deviennent des listes. Vos mots, chiffres et langues restent. |
| 🔑 **Votre propre clé** | OpenRouter, OpenAI, Groq, Gemini, Anthropic, DeepSeek et d’autres, ou des modèles locaux avec Ollama et LM Studio. Pas de compte, pas de serveur maison. |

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
4. **Dictez.** Maintenez le raccourci, parlez, relâchez. Le texte apparaît au curseur.

<p align="center">
  <img src="docs/images/onboarding.png" width="560" alt="Le guide de bienvenue : choisissez un fournisseur et collez une clé, ou utilisez la reconnaissance sur l’appareil">
</p>

> [!TIP]
> Sur macOS, réglez **Réglages Système → Clavier → « Appuyer sur la touche 🌐 pour »** sur **Ne rien faire**, pour qu’un appui sur Fn n’ouvre pas le sélecteur d’emoji.

### Raccourcis

| Pour | macOS | Windows |
|---|---|---|
| Dicter | Maintenez **Fn** | Maintenez **Alt droite** |
| Continuer mains libres | Appuyez une fois sur **Fn** | Appuyez une fois sur **Alt droite** |
| Traduire en parlant | Ajoutez **Maj** | Ajoutez **Maj** |
| Modifier à la voix le texte sélectionné | Ajoutez **Control (⌃)** | Ajoutez **Ctrl** |
| Poser une question | Maintenez la touche choisie | Maintenez la touche choisie |
| Utiliser l’un de vos modes | Maintenez la touche choisie | Maintenez la touche choisie |
| Dicter avec la souris | Maintenez ou cliquez le bouton choisi | Maintenez ou cliquez le bouton choisi |
| Annuler | **Échap** | **Échap** |

N’importe quelle touche ou combinaison convient ; changez-la sur la page Touches et modes. Un bouton de souris fonctionne en plus : latéral, central ou de pouce, sur n’importe quelle souris, y compris une MX Master, avec récepteur ou en Bluetooth.

## Fonctionnalités

<p align="center">
  <img src="docs/images/menu-bar.png" height="460" alt="Le panneau de la barre des menus sur macOS : comment dicter, réglages rapides et dictées récentes">
  <img src="docs/images/tray-windows.png" height="460" alt="Le panneau de la zone de notification sur Windows : comment dicter, réglages rapides et dictées récentes">
</p>

**Parler**
- **Traduire en parlant.** Vos mots sortent dans la langue choisie.
- **Modifier à la voix.** Sélectionnez du texte et dites « plus formel » ou « fais-en une liste ».
- **Demander.** Maintenez sa touche et posez une question, sur le texte sélectionné si vous voulez ; la réponse s’ouvre sur une carte.
- **Vos modes.** Écrivez une instruction, comme « réponds par un e-mail », et donnez-lui une touche, les apps où elle s’exécute, la sélection ou le presse-papiers comme contexte et son propre modèle.
- **Aperçu en direct (bêta).** Voyez vos mots au-dessus de la capsule pendant que vous parlez.
- **Sur l’appareil, sans clé.** La transcription peut aussi se faire sur votre ordinateur : gratuite, hors ligne et privée, un peu moins précise que les modèles dans le cloud. Elle prend aussi le relais hors connexion.

**Nettoyer**
- **Le nettoyage à votre goût.** Désactivé, Légère, Standard ou Soignée, déjà réglé pour les apps de discussion, de mail et de code. Par app, vous pouvez aussi appuyer sur Entrée après l’insertion, comme dans Slack.
- **Un vocabulaire qui apprend.** Ajoutez noms et jargon ; les mots corrigés après le collage sont appris tout seuls.
- **Apprend votre façon d’écrire (facultatif).** Votre ponctuation et votre ton, tirés de vos dictées et corrections dans une courte note modifiable.
- **Extraits.** Dites « mon e-mail » et le texte enregistré est inséré, mot pour mot. `{date}`, `{time}`, `{clipboard}` et `{cursor}` se remplissent tout seuls.
- **Refaire.** Nettoyez à nouveau une dictée passée ou appliquez-lui un mode. Les versions précédentes sont conservées.

**Garder une trace**
- **Historique et fichiers.** Chaque dictée se recherche, s’exporte et se réécoute, et les fichiers audio ou vidéo se transcrivent aussi.
- **Sous-titres et horodatage.** Enregistrez un fichier transcrit en SRT ou en VTT, ou en texte horodaté.
- **Bloc-notes.** Un bloc-notes où dicter, qui garde aussi une dictée qui n’avait nulle part où aller.
- **Maîtrisez vos dépenses.** Mots, temps gagné et coût sur l’Accueil, avec une limite mensuelle facultative.
- **Dossier de synchronisation.** Vos mots, extraits, modes et réglages sont les mêmes sur tous les ordinateurs qui partagent un dossier, comme iCloud Drive ou OneDrive. Les clés API n’y vont jamais.
- **Liens.** Les liens `opentypeless://` lancent une dictée, refont la dernière ou ouvrent une page, depuis Raccourcis, un lanceur ou un script.
- **Neuf langues, mises à jour automatiques.** English, 简体中文, 日本語, 한국어, Español, Português, Français, Deutsch, Русский.

<table>
  <tr>
    <td width="50%" align="center"><img src="docs/images/history.png" alt="Historique sur macOS : ce que le nettoyage a changé dans une dictée"><br><sub>Historique : ce que le nettoyage a changé dans une dictée</sub></td>
    <td width="50%" align="center"><img src="docs/images/history-windows.png" alt="Historique sur Windows : chaque dictée, avec recherche"><br><sub>Historique sur Windows : chaque dictée, avec recherche</sub></td>
  </tr>
  <tr>
    <td width="50%" align="center"><img src="docs/images/models.png" alt="Fournisseurs d’IA : un fournisseur et un modèle par étape"><br><sub>Fournisseurs d’IA : un fournisseur et un modèle par étape</sub></td>
    <td width="50%" align="center"><img src="docs/images/vocabulary.png" alt="Style : comment le nettoyage écrit votre texte"><br><sub>Style : comment le nettoyage écrit votre texte</sub></td>
  </tr>
</table>

<sub>Les images sans plateforme indiquée viennent de macOS. Windows a les mêmes pages.</sub>

## Confidentialité

- **Uniquement vers vos fournisseurs.** L’audio et le texte ne vont qu’aux fournisseurs que vous configurez. À part ça, l’app vérifie les mises à jour sur GitHub une fois par jour et télécharge la liste de prix publique d’OpenRouter. L’aperçu en direct sur Windows utilise la reconnaissance vocale de Windows, qui suit son propre réglage en ligne.
- **Tout reste chez vous.** Clés, réglages et historique restent sur votre ordinateur. Les enregistrements sont gardés un mois par défaut ; vous choisissez la durée.
- **Pas touche au texte sensible.** Les champs de mot de passe ne sont jamais lus. Utiliser le texte autour du curseur pour orthographier les noms est désactivé tant que vous ne l’activez pas.

<details>
<summary><b>Ce que garde le journal</b></summary>

OpenTypeless garde un journal sur votre ordinateur (un fichier par jour dans le dossier `logs`, conservé 7 jours, 5 Mo par jour au plus) de ce qui s’est passé : durées, codes d’erreur et réglages par leur nom, jamais ce que vous avez dit, votre presse-papiers ni vos clés. Le journal n’est envoyé nulle part ; **Copier le diagnostic** dans Général → À propos et diagnostic place un rapport dans le presse-papiers, à coller dans un rapport de bug si vous le souhaitez.

</details>

## Développement

Deux apps natives dans un même dépôt, avec le même traitement, le même prompt de nettoyage et les mêmes réglages :

- [`macos/`](macos) : Swift / SwiftUI
- [`windows/`](windows) : C# / WinUI 3

Voir [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) pour les compiler et les tester, et [docs/DESIGN.md](docs/DESIGN.md) pour leur fonctionnement.

## Remerciements

Inspiré par Typeless. L’approche de l’intégration au système a été apprise des projets libres [VoiceInk](https://github.com/Beingpax/VoiceInk), [OpenLess](https://github.com/Open-Less/openless) et [OpenTypeless (tover0314-w)](https://github.com/tover0314-w/opentypeless). Ce projet est indépendant et n’est affilié à aucun d’entre eux. La reconnaissance sur l’appareil sous Windows utilise [SenseVoice Small](https://github.com/FunAudioLLM/SenseVoice) (FunASR Model License) avec [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache-2.0).

## Licence

[MIT](LICENSE)
