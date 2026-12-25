# Hôte MAUI du moteur 2.5D

**Statut :** validé — version 0.1.0, .NET 10 / MAUI 10.0.20 / SkiaSharp 3.119.1. Cibles `net10.0-android` et `net10.0-ios`, Android API 23 et iOS 15 au minimum (Vulkan : Android API 24).

Voir [le guide du moteur](https://github.com/maui-plaroche/MobileConcept.Maui.Core/blob/develop/MobileConcept.Core.GameEngine/README.md) pour l'architecture, les mesures, les budgets mémoire, le cycle de vie et les overlays UIWindow/DecorView.

## Intégration

Référencer ce projet, puis appeler `UseMobileConceptGameEngine()` : il enregistre SkiaSharp, le service d'effets (`IWindowEffects`, singleton), la surface Metal sur iOS et la surface Vulkan sur Android. `UseMobileConcept()` n'est utile que si l'application se sert aussi de `MobileConcept.Core` (navigation, cycle de vie) ; le moteur n'en dépend pas. Les règles métier et les assets du jeu appartiennent à l'application consommatrice.

```csharp
// MauiProgram.cs
using MobileConcept.Core.GameEngine.Maui;

builder.UseMauiApp<App>()
       .UseMobileConceptGameEngine();
```

## Exemples

### La vue de jeu

`GameCanvasView` fait tourner une `IGameScene` au rythme de l'écran. La vue ne possède pas la scène : celui qui les a créées les libère.

```csharp
using MobileConcept.Core.GameEngine;
using MobileConcept.Core.GameEngine.Maui;

public sealed class GamePage : ContentPage
{
    private readonly GameCanvasView canvas;

    public GamePage(IGameScene scene)
    {
        // gpu: true = Metal sur iOS, OpenGL sur Android, en pleine résolution.
        // Sans argument : mode processeur, surface bornée agrandie par le compositeur.
        canvas = new GameCanvasView(gpu: true) { Scene = scene, MaximumFramesPerSecond = 120 };
        Content = canvas;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        canvas.Start();     // page visible et active
    }

    protected override void OnDisappearing()
    {
        canvas.Stop();      // page masquée ou application désactivée
        base.OnDisappearing();
    }
}
```

Réglages statiques, à poser avant de créer la vue :

```csharp
GameCanvasView.AndroidGpu = AndroidGpuApi.Vulkan;   // essai de Vulkan, repli sur OpenGL en cas d'échec
GameCanvasView.FrameDiagnostics = true;             // une ligne [FrameStats] toutes les 5 s, pour mesurer
```

`canvas.RenderingApi` donne ensuite l'API utilisée (« Metal », « Vulkan », « OpenGL » ou « processeur »), `canvas.UsesGpu` le mode, `canvas.PresentedFrames` le nombre d'images affichées, et `FrameAdvanced` est levé à chaque image. `InvalidateSurface()` redessine sans faire avancer la scène.

### Les effets au-dessus de la fenêtre

`IWindowEffects` s'obtient par injection. Il se pilote sur le fil d'interface, avec la fenêtre de la page concernée.

```csharp
using System.Numerics;
using MobileConcept.Core.GameEngine;
using MobileConcept.Core.GameEngine.Maui;

public sealed class ResultPage(IWindowEffects effects) : ContentPage
{
    private void OnLevelWon()
    {
        if (Window is not { } window) return;

        // Position dans la fenêtre, de 0 à 1 sur chaque axe. Plusieurs salves se superposent.
        effects.Play(window, EffectPreset.Victory, new Vector2(.5f, .3f));
        effects.Play(window, EffectPreset.Goal, new Vector2(.2f, .5f));
    }

    protected override void OnDisappearing()
    {
        if (Window is { } window) effects.Clear(window);   // sinon retiré seul à la fin des particules
        base.OnDisappearing();
    }
}
```

`effects.ReducedMotion = true` retire les effets en cours et rend `Play` sans effet : à relier au réglage d'accessibilité de l'application. `Play` lève `ArgumentOutOfRangeException` pour une position hors de [0, 1] et `InvalidOperationException` hors du fil d'interface.

### Tout le jeu dans la fenêtre native

`NativeGameLayer` pose une vue MAUI dans la fenêtre native, au-dessus du contenu de la page.

```csharp
// Fil d'interface, fenêtre déjà affichée.
var layer = new NativeGameLayer(Window, gameView);
// ...
layer.Dispose();   // retire la couche ; fait aussi à la destruction de la fenêtre
```

## Fichiers

| Fichier | Rôle |
|---|---|
| `GameCanvasView.cs` | Vue de jeu. Mode processeur (raster borné et couche pleine résolution `IOverlayScene`) ou mode carte graphique (`gpu: true` : scène enregistrée en `SKPicture` sur le fil d'interface, relue en pleine résolution). `Start()`, `Stop()`, `MaximumFramesPerSecond`, `FrameDiagnostics`, `PresentedFrames` (images réellement affichées), `AndroidGpu`, `RenderingApi`. Repli sur OpenGL quand Vulkan échoue. |
| `DisplayFrameSource.cs` | Interne. Images déclenchées par l'écran : Choreographer sur Android, CADisplayLink sur iOS (plage 60 à `MaximumFramesPerSecond`). |
| `MetalSurface.cs` | iOS : composant MAUI et son handler qui hébergent `SKMetalView` (dessin à la demande, pas de boucle propre). |
| `VulkanSurface.cs`, `Vulkan/` | Android : surface Skia sur Vulkan (essai, option `GameCanvasView.AndroidGpu`) — appels natifs `libvulkan.so`, swapchain, fil de rendu. Signale son échec par `RenderingFailed`. |
| `FrameDiagnosticsLog.cs` | Interne. Relevé de cadence et de temps de dessin, une ligne `[FrameStats]` toutes les 5 s, tampons fixes. |
| `NativeGameLayer.cs` | Héberge tout le jeu dans UIWindow (iOS) ou le DecorView (Android). |
| `NativeWindowEffects.cs` | Effets décoratifs (particules) au-dessus de la fenêtre, implémentation de `IWindowEffects`. |
| `AppBuilderExtensions.cs` | `UseMobileConceptGameEngine()`. |

Sur iPhone, dépasser 60 images par seconde demande la clé `CADisableMinimumFrameDurationOnPhone` dans l'`Info.plist` de l'application.
