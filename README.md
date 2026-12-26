# MobileConcept.Maui.Core

Essential core library for .NET MAUI applications. Provides utilities, base classes, and extension methods for cross-platform mobile development on Android and iOS.

## Packages in this repository

| Package | Version | Purpose | Documentation |
|---|---|---|---|
| `MobileConcept.Core` | 1.0.6 | MVVM base classes, lifecycle, navigation, bootstrapper, tasks, image helpers (this page) | this README |
| `MobileConcept.Core.FCMPushNotifications` | 1.0.0 | Native Firebase Cloud Messaging push for iOS and Android | [README](https://github.com/maui-plaroche/MobileConcept.Maui.Core/blob/develop/MobileConcept.Core.FCMPushNotifications/README.md) |
| `MobileConcept.Core.Maps` | 0.1.0 | Native map without `Microsoft.Maui.Controls.Maps` (MapKit on iOS, Google Maps on Android): fly-over navigation, pins drawn by the app with clustering, tile layer, map taps, iOS edge-to-edge map | [README](https://github.com/maui-plaroche/MobileConcept.Maui.Core/blob/develop/MobileConcept.Core.Maps/README.md) |
| `MobileConcept.Core.Toolkit` | 1.0.0 | UI building blocks for .NET MAUI 11: `NativePopup` shows any MAUI view in a native modal window | [README](https://github.com/maui-plaroche/MobileConcept.Maui.Core/blob/develop/MobileConcept.Core.Toolkit/README.md) |
| `MobileConcept.Core.GameEngine` | 0.1.0 | 2.5D game engine core on SkiaSharp (scene contract, projection, sprites, particles, texture cache) | [README (French)](https://github.com/maui-plaroche/MobileConcept.Maui.Core/blob/develop/MobileConcept.Core.GameEngine/README.md) |
| `MobileConcept.Core.GameEngine.Maui` | 0.1.0 | MAUI host for the engine: display-synced loop up to 120 Hz, GPU rendering (Metal on iOS, OpenGL or Vulkan on Android), native overlays | [README (French)](https://github.com/maui-plaroche/MobileConcept.Maui.Core/blob/develop/MobileConcept.Core.GameEngine.Maui/README.md) |

## Installation
```bash
dotnet add package MobileConcept.Core
```
Or via NuGet Package Manager:
```powershell
Install-Package MobileConcept.Core
```
The samples below use `[ObservableProperty]` and `[RelayCommand]`. Add `CommunityToolkit.Mvvm` to your app as well: a dependency brings the library, not its source generators.
```bash
dotnet add package CommunityToolkit.Mvvm
```
## Features

- **ViewModel Lifecycle Management** - Automatic handling of page appearing/disappearing events
- **Application Lifecycle Events** - React to app foreground/background transitions, in ViewModels or through the `IAppLifecycle` service
- **Async Utilities** - `TaskPool` (bounded concurrency) and `Debouncer`
- **Railway-Oriented Results** - `Result<T>` with `Map` / `Bind`
- **Navigation by Page Type** - `NavigateToAsync<TPage>()` on a `NavigationPage` or a `Shell`, pages resolved from dependency injection
- **Parameter Passing** - Pass multiple parameters during navigation
- **Bootstrapper Pattern** - Structured dependency injection with `BootstrapperBase`
- **Image Helpers** - Resize and rotate images with EXIF orientation handling
- **Base Classes** - MVVM foundation classes
- **Runtime Accessors** - `PlatformHelper` gives the MAUI application, window, root page and services

## Requirements

- .NET 10 (targets `net10.0-android` and `net10.0-ios`)
- .NET MAUI 10.0.110 or later. On .NET 10, a workload that brings an older MAUI stops the restore with `NU1605`: set `<MauiVersion>10.0.110</MauiVersion>` in the app's `.csproj`
- Android API 23+, iOS 15+

---

## Installation & Setup

### MauiProgram.cs Configuration

Add `.UseMobileConcept()` to your MAUI app builder and use a bootstrapper for DI:
```csharp
using Microsoft.Extensions.Logging;
using MobileConcept.Core.Extensions;
using MobileConceptSample.Bootstrap;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
        .UseMauiApp<App>()
        .UseMobileConcept()  // 👈 Required: Enable MobileConcept features
        .ConfigureFonts(fonts =>
        {
        fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
        fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
        });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        // -- DI: Use your custom bootstrapper
        var bootstrapper = new SampleDemoBootstrapper(builder.Services);
        bootstrapper.Initialize();
        
        return builder.Build();
    }
}
```
The `.UseMobileConcept()` extension:
- Registers `INavigationService` and `IAppLifecycle` as singletons
- Hooks the Android and iOS lifecycle callbacks for foreground/background detection
- Forwards those transitions to the ViewModel of the page on screen, and to `IAppLifecycle`

---

## Bootstrapper Pattern

### BootstrapperBase

Use `BootstrapperBase` to organize your dependency injection registrations in a clean, structured way. The service collection is available as `Container`:
```csharp
using Microsoft.Extensions.DependencyInjection;
using MobileConcept.Core.Bootstrap;
using MobileConceptSample.ViewModels;

namespace MobileConceptSample.Bootstrap;

public class SampleDemoBootstrapper : BootstrapperBase
{
public SampleDemoBootstrapper(IServiceCollection services) : base(services)
{
}

    protected override void RegisterServices()
    {
        // Register your application services
        Container.AddSingleton<IMyService, MyService>();
        Container.AddTransient<IDataService, DataService>();
    }

    protected override void RegisterViewModels()
    {
        // Register all ViewModels
        Container.AddTransient<MainPageViewModel>();
        Container.AddTransient<SecondPageViewModel>();
    }

    protected override void RegisterViews()
    {
        // Register all Pages/Views
        Container.AddTransient<MainPage>();
        Container.AddTransient<SecondPage>();
    }
}
```
### BootstrapperBase Methods

`Initialize()` (called from MauiProgram.cs) runs ten stages, in this order. Each one is an empty virtual method: override the ones you need.

| Order | Method | Purpose |
|---|--------|---------|
| 1 | `RegisterEssentials()` | Essential platform services: secure storage, device info, preferences |
| 2 | `RegisterPlatformServices()` | Platform-specific services and native implementations |
| 3 | `RegisterServices()` | Application services |
| 4 | `RegisterSerialization()` | JSON serialization |
| 5 | `RegisterApi()` | API clients and their configuration |
| 6 | `RegisterCommonServices()` | Common cross-platform services, such as connectivity |
| 7 | `RegisterRepository()` | Data repositories |
| 8 | `RegisterViewModels()` | All ViewModel classes |
| 9 | `RegisterViews()` | All Page/View classes |
| 10 | `RegisterHandlers()` | Custom handlers |

---

## ViewModel Lifecycle

### ViewModelBase

All ViewModels should inherit from `ViewModelBase` to gain access to lifecycle methods:
```csharp
using System.Diagnostics;
using MobileConcept.Core.ViewModels;

public partial class MainPageViewModel : ViewModelBase
{
    public override Task OnAppearingAsync()
    {
        // Called when the page appears - ideal for loading/refreshing data
        return Task.CompletedTask;
    }

    public override Task OnDisappearingAsync()
    {
        // Called when the page disappears - cleanup resources here
        return Task.CompletedTask;
    }

    public override Task InitializeAsync(params object[] args)
    {
        // Called before the page is shown, when navigation passes parameters
        return Task.CompletedTask;
    }

    public override Task OnAppEnterForegroundAsync()
    {
        // Called when the app becomes active while this page is on screen
        Debug.WriteLine("App entered foreground");
        return Task.CompletedTask;
    }

    public override Task OnAppEnterBackgroundAsync()
    {
        // Called when the app leaves the foreground while this page is on screen
        Debug.WriteLine("App entered background");
        return Task.CompletedTask;
    }
}
```
### Available Lifecycle Methods

| Method | Description |
|--------|-------------|
| `OnAppearingAsync()` | Called when the page appears. Use for data refresh. |
| `OnDisappearingAsync()` | Called when the page disappears. Use for cleanup. |
| `InitializeAsync(params object[] args)` | Called by `NavigateToAsync` before the page is shown, only when at least one parameter is passed. |
| `OnAppEnterForegroundAsync()` | Called when the app becomes active (Android: `OnResume`, iOS: activation), on the ViewModel of the page on screen. |
| `OnAppEnterBackgroundAsync()` | Called when the app leaves the foreground (Android: `OnPause`, iOS: resignation), on the ViewModel of the page on screen. |
| `OnAppStartAsync()` | Part of the contract, but not called by the package in this version. |

Foreground and background reach only the page that is currently displayed, when it derives from `BaseContentPage<T>`. For anything that must react whatever the page, use `IAppLifecycle` below.

### App-wide lifecycle service

Services that are not ViewModels (session refresh, telemetry, sync) can subscribe to the `IAppLifecycle` singleton registered by `.UseMobileConcept()`:
```csharp
using MobileConcept.Core.Services;

public sealed class SessionService
{
    public SessionService(IAppLifecycle lifecycle)
    {
        lifecycle.AppEnterForegroundAsync += RefreshAsync;
        lifecycle.AppEnterBackgroundAsync += SaveAsync;
    }

    private Task RefreshAsync() => Task.CompletedTask;
    private Task SaveAsync() => Task.CompletedTask;
}
```
Handlers are awaited one after the other. An exception in a handler is caught and written to the debug output; the following handlers still run.

The events follow the platform callbacks, with no filter on the first one: a subscriber that exists when the app starts also receives `AppEnterForegroundAsync` at launch. Keep a flag in the handler if the first activation must be ignored.

---

## Navigation Service

### INavigationService

`INavigationService` navigates by page type. It works when the root page of the window is a `NavigationPage` or a `Shell`; any other root makes `NavigateToAsync` throw `InvalidOperationException`. Pages are resolved from dependency injection, so each page (and its ViewModel) must be registered, for instance in your bootstrapper.
```csharp
using CommunityToolkit.Mvvm.Input;
using MobileConcept.Core.Services;
using MobileConcept.Core.ViewModels;

public partial class MainPageViewModel(INavigationService navigationService) : ViewModelBase
{
    [RelayCommand]
    private async Task NavigateAsync()
    {
        // Simple navigation without parameters
        await navigationService.NavigateToAsync<SecondPage>();

        // Navigation with multiple parameters
        await navigationService.NavigateToAsync<SecondPage>(
            "test",                              // string parameter
            1,                                   // int parameter
            new List<object> { "test", 1 }       // complex object
        );
    }
}
```
### Receiving Parameters

In your destination ViewModel, override `InitializeAsync` to receive the parameters. It runs before the page is pushed, and only when the call passes at least one parameter:
```csharp
public partial class SecondPageViewModel : ViewModelBase
{
    public override Task InitializeAsync(params object[] args)
    {
        if (args.Length > 0)
        {
            var firstParam = args[0] as string;    // "test"
            var secondParam = (int)args[1];        // 1
            var thirdParam = args[2] as List<object>;
        }

        return Task.CompletedTask;
    }
}
```
Parameters are plain objects handed over by reference: nothing is serialized, and the ViewModel casts them back.

### Members

| Member | Description |
|--------|-------------|
| `NavigateToAsync<TPage>(bool animated = true)` | Pushes the page, without parameters. |
| `NavigateToAsync<TPage>(params object[] args)` | Pushes the page after `InitializeAsync(args)` on its ViewModel. |
| `NavigateToAsync<TPage>(bool animated, params object[] args)` | Same, choosing the animation. A `bool` given first is always read as `animated`: to pass a `bool` as the first parameter, write `NavigateToAsync<TPage>(true, myFlag)`. |
| `GoBackAsync(bool animated = true)` | Goes back one page. Does nothing when there is no page to go back to. |
| `GetCurrentPage()` / `GetCurrentPage<T>()` | The `ContentPage` on screen, found through a `Shell`, a `NavigationPage`, a `FlyoutPage` or a `TabbedPage`. |
| `IsShellNavigation` / `IsStackNavigation` | The kind of root page. |

---

## Page Setup

### XAML Configuration

Pages should inherit from `BaseContentPage<TViewModel>`:
```xml
<?xml version="1.0" encoding="utf-8"?>
<views:BaseContentPage x:TypeArguments="viewModels:MainPageViewModel"
                       xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
                       xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
                       xmlns:views="clr-namespace:MobileConcept.Core.Views;assembly=MobileConcept.Core"
                       xmlns:viewModels="clr-namespace:MobileConceptSample.ViewModels"
                       x:Class="MobileConceptSample.MainPage">

    <!-- Your page content -->

</views:BaseContentPage>
```
### Code-Behind Configuration

Pass the injected ViewModel to the base constructor; it becomes the `BindingContext`:
```csharp
using MobileConcept.Core.Views;
using MobileConceptSample.ViewModels;

namespace MobileConceptSample;

public partial class MainPage
{
    public MainPage(MainPageViewModel viewModel) : base(viewModel)
    {
        InitializeComponent();
    }
}
```
`OnAppearingAsync` and `OnDisappearingAsync` are always forwarded to the ViewModel. `EnableLifecycleEvents` (`true` by default) covers the app foreground and background calls: set it to `false` on a page that must not receive them.

### AppShell Configuration

With a `Shell`, declare your root pages as usual:
```xml
<?xml version="1.0" encoding="UTF-8" ?>
<Shell x:Class="MobileConceptSample.AppShell"
       xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
       xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
       xmlns:local="clr-namespace:MobileConceptSample"
       Title="MobileConceptSample">

    <ShellContent
        Title="Home"
        ContentTemplate="{DataTemplate local:MainPage}"
        Route="MainPage" />

</Shell>
```
The pages you reach with `NavigateToAsync` need no route of their own: the service registers one under the name of the page type the first time, then pushes the page.

---

## Complete Example

### MainPageViewModel.cs
```csharp
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MobileConcept.Core.Services;
using MobileConcept.Core.ViewModels;

namespace MobileConceptSample.ViewModels;

public partial class MainPageViewModel(INavigationService navigationService) : ViewModelBase
{
    private int count = 0;

    [ObservableProperty] 
    private string _counterBtnText = "Click me";
    
    [RelayCommand]
    private async Task CounterAsync()
    {
        count++;
        
        CounterBtnText = count == 1 
            ? $"Clicked {count} time" 
            : $"Clicked {count} times";
        
        SemanticScreenReader.Announce(CounterBtnText);
        
        // Navigate after 5 clicks with parameters
        if (count >= 5)
        {
            await navigationService.NavigateToAsync<SecondPage>(
                "test", 
                1, 
                new List<object> { "test", 1 }
            );
        }
    }

    public override Task OnAppearingAsync()
    {
        // Load or refresh data when page appears
        return Task.CompletedTask;
    }

    public override Task OnAppEnterForegroundAsync()
    {
        Debug.WriteLine("MainPageViewModel.OnAppEnterForegroundAsync");
        return base.OnAppEnterForegroundAsync();
    }

    public override Task OnAppEnterBackgroundAsync()
    {
        Debug.WriteLine("MainPageViewModel.OnAppEnterBackgroundAsync");
        return base.OnAppEnterBackgroundAsync();
    }
}
```
---

## Async Utilities

Both classes are in the `MobileConcept.Core.Tasks` namespace.

### Debouncer

`Debouncer` runs an action once calls have stopped for a delay (300 ms by default). Each new call cancels the one that was waiting:
```csharp
using MobileConcept.Core.Tasks;

private readonly Debouncer _search = new(delayMilliseconds: 400);

private Task OnSearchTextChangedAsync(string text) =>
    _search.DebounceAsync(async token =>
    {
        var results = await api.SearchAsync(text, token);
        if (!token.IsCancellationRequested)
            Results = results;
    });
```
The action receives a token that is cancelled when a newer call arrives or when `Cancel()` is called. `DebounceAsync` absorbs the `TaskCanceledException` that follows; any other exception thrown by the action reaches the caller. `Cancel()` drops the pending call and leaves the debouncer usable.

### TaskPool

`TaskPool` runs asynchronous work with a bounded number of operations at a time; the rest waits in a queue:
```csharp
using MobileConcept.Core.Tasks;

using var pool = new TaskPool(threadsMaxCount: 2);

_ = pool.EnqueueAsync(() => LoadBrandsAsync());
var stations = await pool.EnqueueAsync(() => LoadStationsAsync());   // returns the result

await pool.WaitForCompletionAsync();
```

| Member | Description |
|--------|-------------|
| `TaskPool(int threadsMaxCount)` | Maximum number of operations running together. Throws `ArgumentException` for 0 or less. |
| `EnqueueAsync(Func<Task> task, Action? onComplete = null)` | Queues work. The returned task ends with the work, or carries its exception. `onComplete` runs when the work ends, even after a failure. |
| `EnqueueAsync<T>(Func<Task<T>> task, Action? onComplete = null)` | Same, with a result. |
| `EnqueueAsync<T>(Func<Task<T>> task, Action<T>? onComplete)` | `onComplete` receives the result, on success only. |
| `WaitForCompletionAsync()` | Completes when nothing is queued or running. |
| `Completed` | Raised each time the pool becomes empty. |
| `Dispose()` | Ends the pool: `EnqueueAsync` then throws `ObjectDisposedException`. Wait for the work to finish before disposing. |

---

## Railway-Oriented Results

`Result<T>` carries either a value or an error message, and `Bind` / `Map` chain operations without `try` / `catch` at every step. A failure passes through the rest of the chain untouched:
```csharp
using MobileConcept.Core.RoP;
using MobileConcept.Core.RoP.Extensions;

Result<int> ParseAge(string text) =>
    int.TryParse(text, out var age)
        ? Result<int>.Success(age)
        : Result<int>.Failure("Not a number");

Result<int> CheckAdult(int age) =>
    age >= 18
        ? Result<int>.Success(age)
        : Result<int>.Failure("Must be 18 or older");

var welcome = ParseAge(input)
    .Bind(age => CheckAdult(age))           // next step returns a Result
    .Map(age => $"Welcome, you are {age}"); // next step returns a plain value

var text = welcome.IsSuccess ? welcome.Value : welcome.Error;
```

---

## Image Helpers

### Image Rotation and Resizing

The `ImageRotationHelper` class helps you handle images from the camera or photo library, automatically managing EXIF rotation and resizing:
```csharp
using MobileConcept.Core.Images.Helpers;

private async Task MediaClickAsync(string mediaType)
{
    var options = new MediaPickerOptions { SelectionLimit = 1 };
    
    if (mediaType == "camera")
    {
        var result = await MediaPicker.CapturePhotoAsync(options);
        if (result is not null)
        {
            // Capture and process photo
            var stream = await result.OpenReadAsync();
            var resizedAndRotatedStream = ImageRotationHelper.ResizeProportionalWithExifRotation(
                stream, 
                maxWidth: 400, 
                maxHeight: 400
            );
            
            // Use the processed stream
            // ...
        }
    }
    else if (mediaType == "library")
    {
        var result = await MediaPicker.PickPhotosAsync(options);
        if (result.Count == 1)
        {
            // Select and process photo from library
            var stream = await result[0].OpenReadAsync();
            var resizedAndRotatedStream = ImageRotationHelper.ResizeProportionalWithExifRotation(
                stream, 
                maxWidth: 400, 
                maxHeight: 400
            );
            
            // Use the processed stream
            // ...
        }
    }
}
```
#### Why use ResizeProportionalWithExifRotation?

- **EXIF Rotation**: Automatically reads and applies the correct orientation from image metadata
- **Proportional Resize**: Maintains aspect ratio while fitting within specified dimensions (1200 × 1200 by default); a smaller image is never enlarged
- **JPEG Output**: Returns a new stream encoded as JPEG, at the `quality` you give (90 by default)
- **Cross-Platform**: Works consistently on both Android and iOS

`ResizeWithExifRotation(stream, targetWidth, targetHeight, quality)` resizes to exactly the size you give, without cropping: keep the proportions of the source, or the image is stretched.

---

## Runtime Accessors

`PlatformHelper` (namespace `MobileConcept.Core.Helpers`) gives static access to the MAUI objects a service sometimes needs. Each method returns `null` when the object does not exist yet.

| Method | Returns |
|--------|---------|
| `GetApplication()` | The MAUI `Application`. |
| `GetCurrentWindow()` | The first window of the application. |
| `GetMainPage()` | The root page of that window. |
| `GetServices()` | The application's `IServiceProvider`. |

---

## Project Structure
```text
MyMauiApp/
├── Bootstrap/
│   └── AppBootstrapper.cs      # Your custom bootstrapper
├── ViewModels/
│   ├── MainPageViewModel.cs
│   └── SecondPageViewModel.cs
├── Views (or root)/
│   ├── MainPage.xaml
│   ├── MainPage.xaml.cs
│   ├── SecondPage.xaml
│   └── SecondPage.xaml.cs
├── Services/
│   └── MyService.cs
├── App.xaml
├── App.xaml.cs
├── AppShell.xaml
├── AppShell.xaml.cs
└── MauiProgram.cs
```
---

## Best Practices

1. **Always call `.UseMobileConcept()`** - This is required for lifecycle events to work
2. **Use the Bootstrapper pattern** - Keep DI registrations organized and maintainable
3. **Register every page and ViewModel** - `NavigateToAsync` resolves pages from dependency injection
4. **Use `OnAppearingAsync` for data loading** - This ensures fresh data when returning to a page
5. **Clean up in `OnDisappearingAsync`** - Cancel subscriptions and release resources
6. **Use `OnAppEnterBackgroundAsync` to save state** - Persist important data before the app is suspended
7. **Keep navigation parameters simple** - They arrive as `object`; the destination casts them by position

---

## Platform Support

| Platform | Foreground Event | Background Event |
|----------|-----------------|------------------|
| Android | `OnResume` | `OnPause` |
| iOS | `OnActivated`, or `SceneOnActivated` for an app on the UIKit scene lifecycle | `OnResignActivation`, or `SceneOnResignActivation` |

---

## Documentation

For more information, visit [Mobile Concept Blog](https://www.mobile-concept.com)

## License

MIT

## Support

For issues and questions, please visit our [GitHub repository](https://github.com/maui-plaroche/MobileConcept.Maui.Core)

---

Part of the **MobileConcept.Core** packages for .NET MAUI development.
