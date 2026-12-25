namespace MobileConcept.Core.Services;

/// <summary>
/// App-wide lifecycle events fired when the application enters foreground or
/// background. Subscribe from any DI-resolved component (services, ViewModels,
/// AppShell) for cross-cutting concerns like session refresh, telemetry, etc.
/// The events follow the platform callbacks with no filter on the first one: a
/// subscriber that exists when the app starts is also called at launch.
/// </summary>
public interface IAppLifecycle
{
    /// <summary>Fired when the app passes from background to foreground.</summary>
    event Func<Task>? AppEnterForegroundAsync;

    /// <summary>Fired when the app passes from foreground to background.</summary>
    event Func<Task>? AppEnterBackgroundAsync;
}
