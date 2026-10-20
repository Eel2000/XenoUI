# Visual Studio Code — XenoUI Preview, projets, pages et composants (macOS, Linux, Windows)

[Documentation](README.md) · [Installation](installation.md) · [Visual Studio](visual-studio.md) · [Guide développeur](developer-guide.md)

L’extension **XenoUI** pour Visual Studio Code apporte sur macOS, Linux et Windows ce que l’extension Visual Studio apporte sous Windows :

- **XenoUI Preview** : un panneau qui affiche pendant la frappe les composants et pages marqués `[Preview]`, avec le même serveur de rendu que Visual Studio ;
- **la création de projets, pages et composants** à partir des templates `XenoUI.Templates` ;
- la sélection d’un appareil Android et le lancement de l’application (outil `xeno`).

> **Statut : preview locale `0.1.0-preview.6`.** L’extension n’est pas publiée sur le Marketplace. Prérequis : VS Code 1.95+ et le SDK .NET 10 (l’aperçu compile avec ses assemblies de référence ; la création de projets utilise `dotnet new`). Le serveur, le client du protocole, les templates et la création d’éléments sont testés sur macOS ; l’interface du panneau dans VS Code et Linux restent à valider avant publication.

## Installer

Depuis la racine d’un clone (Node.js 18+ requis pour l’empaquetage) :

```bash
cd tools/vscode-xenoui && npm run package -- --target darwin-arm64
```

Cibles : `darwin-arm64`, `darwin-x64`, `linux-x64`, `linux-arm64`, `alpine-x64`, `win32-x64`, `win32-arm64` ; sans `--target`, toutes sont produites. Chaque `.vsix` contient le serveur de rendu avec les seules bibliothèques natives SkiaSharp de sa plateforme, et le package `XenoUI.Templates`. Avec PowerShell, `./tools/Pack-XenoSdk.ps1 -IncludeVsCode` produit les mêmes fichiers en même temps que les packages.

```bash
code --install-extension artifacts/vscode/xenoui-darwin-arm64-0.1.0-preview.6.vsix
```

Ou *Extensions › … › Installer depuis un VSIX*. Mise à jour : installez le nouveau `.vsix`. Désinstallation : `code --uninstall-extension xenoui.xenoui`.

## Créer un projet, une page, un composant

| Commande (palette **Cmd/Ctrl+Shift+P**) | Effet |
|---|---|
| **XenoUI: New Project…** | Nom, dossier parent, plateformes (Android, iOS), source du package `Xeno.SDK`, puis `dotnet new xenoui` ; propose d’ouvrir le projet ou de l’ajouter à l’espace de travail |
| **XenoUI: New Page…** | `dotnet new xenoui-page` dans le dossier choisi, puis ouvre le fichier ; rappelle d’enregistrer la page avec `Page<T>()` dans `App.OnStart` |
| **XenoUI: New Component…** | `dotnet new xenoui-component` dans le dossier choisi, puis ouvre le fichier |
| **XenoUI: Install Templates** | Réinstalle les templates fournis avec l’extension |

Les commandes de page et de composant sont aussi dans l’explorateur : *clic droit sur un dossier › XenoUI*. Le dossier doit se trouver dans un projet XenoUI. Le namespace suit celui du projet (`RootNamespace`, sinon le nom du `.csproj`) suivi des sous-dossiers, comme dans Visual Studio : une page créée dans `Features/Cart` du projet `Shop` est dans `Shop.Features.Cart`.

Les templates sont installés automatiquement au premier usage s’ils manquent (`dotnet new install`, depuis le package inclus dans l’extension). La version de `Xeno.SDK` inscrite dans `global.json` est celle de l’extension. Source du package `Xeno.SDK` : tant que le SDK n’est pas publié, choisissez le feed local (`artifacts/packages` d’un clone, proposé automatiquement s’il contient `Xeno.SDK`, ou *Browse…*) ; un `NuGet.config` est alors généré.

## Utiliser XenoUI Preview

Ouvrez un fichier C# d’un projet `Xeno.SDK`, puis **XenoUI: Open Preview** (**Cmd+Alt+P** / **Ctrl+Alt+P**, ou l’icône d’aperçu en haut de l’éditeur). Le panneau s’ouvre à côté de l’éditeur et suit le fichier C# actif :

- il affiche les `[Preview]` **déclarés dans ce fichier**, texte non sauvegardé compris ;
- chaque modification relance le rendu après 350 ms d’inactivité ;
- en cas d’erreur de compilation, les erreurs sont listées (un clic ouvre la ligne) et le dernier rendu valide reste affiché ;
- une exception dans un aperçu s’affiche à sa place, avec un indice de correction quand l’échec est typique ;
- `−` / `+` règlent le zoom (100 % = taille du téléphone en dp), **Refresh** force un nouveau rendu.

Rien n’est calculé tant que le panneau est masqué. L’attribut `[Preview]`, les pages en aperçu et `OnPreview()` sont décrits dans [Visual Studio › Écrire des aperçus](visual-studio.md#écrire-des-aperçus) : le comportement est identique.

| Réglage | Défaut | Rôle |
|---|---|---|
| `xenoui.previewScale` | `2` | Pixels par dp des images |
| `xenoui.previewServerPath` | vide | Chemin d’un `XenoUI.PreviewServer.dll` à utiliser à la place du serveur inclus |

## Fonctionnement

```mermaid
flowchart LR
    Code[VS Code] --> Ext[Extension XenoUI<br/>hôte d'extensions]
    Ext -- JSON lignes stdin/stdout --> Srv[XenoUI.PreviewServer<br/>processus .NET 10 dédié]
    Srv -- PNG --> Ext
    Ext -- webview --> Panel[Panneau XenoUI Preview]
```

L’extension parle au **même serveur de rendu** que Visual Studio (`tools/visualstudio/XenoUI.PreviewServer`), avec le même protocole : compilation en mémoire, runtime du projet (sources du clone, packages du cache NuGet, sinon runtime embarqué avec un avertissement), contexte collectible, isolation et redémarrage automatique. Voir [Visual Studio › Fonctionnement et isolation](visual-studio.md#fonctionnement-et-isolation).

Spécificités de VS Code :

- les images sont écrites dans un dossier temporaire propre à la fenêtre (`$TMPDIR/XenoUI.Preview/vscode-<pid>`), seul dossier lisible par le panneau ;
- **dans un clone XenoUI** (développement du framework), le serveur est construit depuis les sources du clone au premier aperçu de la session, puis lancé depuis `bin/Debug` : une modification du serveur est prise en compte au rechargement de la fenêtre ;
- le serveur s’arrête avec la fenêtre VS Code (surveillance du processus parent) ou après 15 minutes d’inactivité.

Mesuré sur le SampleApp (macOS, Intel) : premier rendu ~10 s (runtime compilé depuis les sources du clone), puis ~0,9 s de compilation et ~0,2 s de rendu par modification.

## Limites

- Celles du serveur de rendu : voir [Visual Studio › Limites](visual-studio.md#limites).
- Le serveur est lancé avec la commande `dotnet` du `PATH` ; sans runtime .NET 10, le panneau l’indique.
- Les commandes de création utilisent `dotnet new` : un projet Android se construit ensuite avec le workload Android, un projet iOS exige macOS et Xcode.
- Le lancement sur appareil (barre d’état, **XenoUI: Run on Selected Device**) ne concerne que les projets Android.
