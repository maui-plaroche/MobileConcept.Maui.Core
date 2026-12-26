# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

**MobileConcept.Core** is a .NET MAUI library distributed as a NuGet package that provides essential utilities, base classes, and patterns for building cross-platform mobile applications. The library targets .NET 10 on Android (API 23+) and iOS (15.0+).

**Current Version:** 1.0.6
**Package ID:** MobileConcept.Core
**Repository:** `maui-plaroche/MobileConcept.Maui.Core`, working branch `develop`

### Projects in the solution

| Project | Package / version | Targets | Purpose |
|---|---|---|---|
| `MobileConcept.Core` | `MobileConcept.Core` 1.0.6 | `net10.0-android`, `net10.0-ios` | MVVM base classes, lifecycle, navigation, bootstrapper, tasks, RoP, image helpers |
| `MobileConcept.Core.FCMPushNotifications` | `MobileConcept.Core.FCMPushNotifications` 1.0.0 | `net10.0-android`, `net10.0-ios` | Native Firebase Cloud Messaging push (see its README) |
| `MobileConcept.Core.Maps` | `MobileConcept.Core.Maps` 0.1.0 | `net10.0-android`, `net10.0-ios` | Native map control and handlers (MapKit, Google Maps): navigation with fly-over, pins drawn by an app-supplied `MapPinRenderer`, clustering, tile layer (`MapTileLayer`), map taps, iOS edge-to-edge map (see its README) |
| `MobileConcept.Core.GameEngine` | `MobileConcept.Core.GameEngine` 0.1.0 | `net10.0` | 2.5D game engine core: scene contract, isometric projection, sprite animation, particles, bounded texture cache, swipe gestures |
| `MobileConcept.Core.GameEngine.Maui` | 0.1.0 | `net10.0-android`, `net10.0-ios` | MAUI host for the engine: `GameCanvasView` (display-synced loop, GPU rendering: Metal on iOS, OpenGL or opt-in Vulkan on Android, up to 120 Hz), native overlays, frame diagnostics |
| `MobileConcept.Core.GameEngine.Tests` | not packed | `net10.0` | xUnit tests for the engine core |

`GameEngine.props` pins .NET, MAUI and SkiaSharp versions for the game-engine projects only (.NET 10, MAUI 10.0.20, SkiaSharp 3.119.1); `MobileConcept.Core` keeps its own versions for its other consumers. The engine is documented in French in `MobileConcept.Core.GameEngine/README.md`; its first consumer is the SokobanWorld app.

## Build & Development Commands

### Building the Project
```bash
# Build for all target frameworks (Android + iOS)
dotnet build MobileConcept.Core.sln

# Build for specific target framework
dotnet build MobileConcept.Core/MobileConcept.Core.csproj -f net10.0-android
dotnet build MobileConcept.Core/MobileConcept.Core.csproj -f net10.0-ios

# Game engine: tests and MAUI host
dotnet test MobileConcept.Core.GameEngine.Tests/MobileConcept.Core.GameEngine.Tests.csproj
dotnet build MobileConcept.Core.GameEngine.Maui/MobileConcept.Core.GameEngine.Maui.csproj -f net10.0-android
dotnet build MobileConcept.Core.GameEngine.Maui/MobileConcept.Core.GameEngine.Maui.csproj -f net10.0-ios

# Build in Release mode
dotnet build MobileConcept.Core.sln -c Release
```

### Creating NuGet Package
```bash
# Create NuGet package (outputs to nupkgs/ directory)
dotnet pack MobileConcept.Core/MobileConcept.Core.csproj -c Release -o nupkgs/

# The package includes:
# - Multi-targeted DLLs (Android + iOS)
# - XML documentation (from <GenerateDocumentationFile>)
# - README.md and icon.png from parent directory
```

### SDK Version
`global.json` requests SDK 9.0.305 with `rollForward: latestMajor`, so the installed .NET 10 SDK is used; all projects target .NET 10 and need the .NET 10 MAUI workloads (Android, iOS).

### iOS Release builds after an engine change
Delete the Release iOS `bin/` and `obj/` folders of the engine projects and of the consuming app before rebuilding. A stale incremental AOT output was observed to abort at launch (SIGABRT, no managed stack) even though the code was correct.

## High-Level Architecture

### Core Design Patterns

**1. Template Method Pattern (Bootstrapper)**
The `BootstrapperBase` class defines a dependency injection registration pipeline with 10 distinct stages that execute in a fixed order. Applications create a custom bootstrapper by inheriting from `BootstrapperBase` and overriding specific registration methods:

```
Initialize() sequence:
RegisterEssentials() → RegisterPlatformServices() → RegisterServices() →
RegisterSerialization() → RegisterApi() → RegisterCommonServices() →
RegisterRepository() → RegisterViewModels() → RegisterViews() → RegisterHandlers()
```

This ensures consistent initialization order across all applications while allowing customization at each stage.

**2. Three-Tier Lifecycle System**
The library implements a hierarchical lifecycle event system:

- **App Lifecycle** (Platform-specific): Maps Android `OnResume`/`OnPause` and iOS `OnActivated`/`OnResignActivation` (or `SceneOnActivated`/`SceneOnResignActivation` for apps on the UIKit scene lifecycle) to `OnAppEnterForegroundAsync`/`OnAppEnterBackgroundAsync`. No filter on the first activation: the foreground event is also raised at launch (measured on Android, 2026-12-25)
- **Page Lifecycle** (MAUI standard): `OnAppearingAsync`/`OnDisappearingAsync` called when pages appear/disappear
- **Navigation Lifecycle** (Custom): `InitializeAsync(params object[] args)` called when navigating with parameters

All lifecycle events are asynchronous and propagate from the page to its bound ViewModel. `OnAppearingAsync`/`OnDisappearingAsync` are always forwarded; `EnableLifecycleEvents` (`true` by default) only gates the app foreground/background calls. `OnAppStartAsync` is declared but never called by the package.

**3. Type-Safe Generic Base Classes**
- `BaseContentPage<TViewModel>`: Generic page base class enforcing ViewModel type at compile time
- `ViewModelBase`: Inherits from CommunityToolkit's `ObservableObject`, implements all lifecycle interfaces
- Pages receive strongly-typed ViewModel via constructor injection, eliminating runtime casting

**4. Railway-Oriented Programming (RoP)**
The `Result<T>` record type enables functional error handling with composition operators:
- `Map<T,U>`: Transforms successful results
- `Bind<T,U>`: Chains operations that return `Result<U>`

This provides an alternative to exception-based control flow for service layer operations.

### Directory Structure & Responsibilities

**Bootstrap/** - DI configuration using Template Method pattern
- `BootstrapperBase.cs`: Abstract base with 10 registration stages
- `Bootstrapper.cs`: Concrete implementation registering core services

**Extensions/** - MAUI integration
- `AppBuilderExtensions.cs`: Contains `UseMobileConcept()` which wires up platform lifecycle events and initializes the bootstrapper

**Services/** - Navigation and app lifecycle
- `NavigationService.cs`: Supports Shell, NavigationPage, FlyoutPage, TabbedPage patterns with type-safe generics
- `IAppLifecycle` / `AppLifecycle`: app-wide `AppEnterForegroundAsync` / `AppEnterBackgroundAsync` events (singleton, raised by `UseMobileConcept()`), for cross-cutting services that are not ViewModels

**ViewModels/** - MVVM foundation
- `ViewModelBase.cs`: Base class with all lifecycle methods as virtual `Task`-returning methods
- Interfaces: `IAppLifeCycleViewModel`, `IViewModelBase`

**Views/** - Page base classes
- `BaseContentPage<T>.cs`: Generic base page with automatic lifecycle event forwarding to ViewModel

**Tasks/** - Advanced async utilities
- `TaskPool.cs`: Bounded concurrent task executor (limits parallel execution, completion callbacks)
- `Debouncer.cs`: Rate-limiting utility with configurable delay (default 300ms)

**RoP/** - Functional programming utilities
- `Result<T>.cs`: Record-based result type
- `ResultExtensions.cs`: Composition operators for method chaining

**Helpers/** - Platform utilities
- `PlatformHelper.cs`: Static accessor for MAUI runtime objects (Application, Window, MainPage, Services)

**Images/Helpers/** - Media processing (namespace `MobileConcept.Core.Images.Helpers`)
- `ImageRotationHelper.shared.cs`: SkiaSharp-based EXIF-aware image rotation/resizing with two methods:
  - `ResizeWithExifRotation()`: Exact dimensions, no cropping (the image is stretched when the ratio differs)
  - `ResizeProportionalWithExifRotation()`: Max bounds preserving aspect ratio (gallery images)

**Handlers/** - Empty directory reserved for custom control handlers

### Platform-Specific Code

Platform code uses preprocessor directives:
```csharp
#if ANDROID
    // Android-specific implementation
#endif

#if IOS
    // iOS-specific implementation
#endif
```

The project multi-targets `net10.0-android` and `net10.0-ios`, producing separate compiled assemblies.

### Service Registration Flow

```
MauiProgram.cs calls .UseMobileConcept()
    ↓
AppBuilderExtensions creates Bootstrapper instance
    ↓
bootstrapper.Initialize() executes 10 registration stages sequentially
    ↓
Platform lifecycle events configured (Android/iOS)
    ↓
Services available via DI throughout app lifetime
```

### Integration Pattern for Consuming Applications

1. Install NuGet package `MobileConcept.Core`
2. Add `.UseMobileConcept()` to `MauiApp.CreateBuilder()` chain in `MauiProgram.cs`
3. Create custom `AppBootstrapper : BootstrapperBase` and call `bootstrapper.Initialize()` after builder setup
4. Create ViewModels inheriting from `ViewModelBase`
5. Create Pages inheriting from `BaseContentPage<TViewModel>`
6. Leave `EnableLifecycleEvents` at its default (`true`), or set it to `false` on a page that must not receive app foreground/background calls
7. Use `INavigationService` for type-safe navigation

### Key Design Decisions

**TaskPool Over Task.Run**: Provides bounded concurrency control to prevent resource exhaustion on mobile devices. Completion callbacks enable UI updates without `Task.ContinueWith` complexity.

**Static PlatformHelper**: Pragmatic trade-off for accessing global MAUI singletons (like `Application.Current`) without excessive DI boilerplate.

**Generic Page Base Class**: Compile-time type safety for ViewModel binding eliminates runtime casting errors.

**Event-Based Lifecycle**: Platform lifecycle events (foreground/background) automatically route to the currently visible page's ViewModel, simplifying state management.

### Package Publishing Notes

- `GeneratePackageOnBuild` is set to `false` - use `dotnet pack` manually
- Package output directory: `nupkgs/` (excluded from git via `.gitignore`)
- Version controlled in `.csproj`: Update `<Version>1.0.6</Version>` before packing
- Package includes XML documentation from `<GenerateDocumentationFile>`
- README.md and icon.png are included from parent directory

### Checking a package before it is published

The apps consume these libraries through project references. A project reference compiles the code and nothing else: the package's dependencies, its `build/*.targets`, its minimum versions and its README steps are not exercised. Before publishing a package, install it the way a stranger would:

1. `dotnet pack` into a local folder, and create an app from the template (`dotnet new maui`), once on .NET 11 and once on .NET 10 for a package that targets `net10.0`.
2. Give that app a `nuget.config` with the local folder and nuget.org as sources, and its own `globalPackagesFolder`. Without it the unpublished build lands in the machine's global cache under the final version number, and the published package is never downloaded afterwards.
3. Follow the package's README in that app, then build Android (Debug and Release) and iOS, and look at what was produced (merged manifest, app bundle).

Found this way in December 2026 on the FCM package, all invisible from the apps: an Android build failure the apps worked around in their own `.csproj`, a Firebase file that did not reach the iOS bundle, a Debug/Release switch that ran too late, a wrong minimum Android version. Package references use exact versions: a floating version is frozen at pack time on the latest release.
