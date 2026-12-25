# MobileConcept.Core.FCMPushNotifications

Native FCM push notifications for .NET MAUI (iOS + Android), with backend-agnostic
token registration and topic management. **Transport-only** abstraction: the
consuming app defines its own categories and payload conventions.

## Install

```bash
dotnet add package MobileConcept.Core.FCMPushNotifications
```

Multi-target: `net10.0-android` + `net10.0-ios`. Requires MAUI 10+, Android API 23+, iOS 15+.

## Quickstart

### 1. Place Firebase config files

Download from [Firebase Console](https://console.firebase.google.com):

```
Platforms/Android/google-services.json
Platforms/iOS/GoogleService-Info.plist
```

Installed from NuGet, the package's MSBuild `.targets` declares these two files
for you when they exist. With a project reference the `.targets` is not imported:
declare them in your app's `.csproj`.

```xml
<ItemGroup Condition="$(TargetFramework.Contains('-android'))">
    <GoogleServicesJson Include="Platforms\Android\google-services.json" />
</ItemGroup>
<ItemGroup Condition="$(TargetFramework.Contains('-ios'))">
    <BundleResource Include="Platforms\iOS\GoogleService-Info.plist">
        <Link>GoogleService-Info.plist</Link>
    </BundleResource>
</ItemGroup>
```

### 2. Configure in `MauiProgram.cs`

```csharp
using MobileConcept.Core.FCMPushNotifications;

builder.UseFCMPushNotifications(opts =>
{
    opts.RegisterTokenEndpoint   = new Uri("https://api.example.com/api/me/push/token");
    opts.UnregisterTokenEndpoint = new Uri("https://api.example.com/api/me/push/token");
    opts.AccessTokenProvider     = ct => myAuthStorage.GetAccessTokenAsync(ct);
    opts.AndroidChannels = new[]
    {
        new AndroidChannelDescriptor("orders", "Orders", Importance.High),
        new AndroidChannelDescriptor("promos", "Promotions", Importance.Low),
    };
    opts.ChannelIdDataField = "category";        // data key that names the channel ("channelId" by default)
    opts.FallbackChannelId  = "general";         // used when that key is absent or unknown
    opts.ShowNotificationInForeground = true;    // false by default: only the event is raised
#if ANDROID
    opts.DefaultSmallIconResourceId = Resource.Drawable.ic_notif;   // monochrome icon, Android only
#endif
});

var app = builder.Build();

// Create the service at startup: taps and token rotation are handled from then on,
// and on Android a message that starts the process can be displayed.
app.Services.GetRequiredService<IPushNotificationService>();
return app;
```

`RegisterTokenEndpoint`, `UnregisterTokenEndpoint` and `AccessTokenProvider` are
required: `UseFCMPushNotifications` throws `InvalidOperationException` at startup
when one is missing. Without `DefaultSmallIconResourceId`, Android shows a white
square in place of the icon.

On Android the package creates your channels at startup, plus one channel with the
id `FallbackChannelId`, always named "Notifications". Keep that id different from
the ids of `AndroidChannels`: a channel declared under the same id is not created,
and the category shows as "Notifications" in the system settings. An existing
channel is never modified, so the user's own settings are kept.

### 3. Init at platform entry points

**`Platforms/Android/MainActivity.cs`**

```csharp
using MobileConcept.Core.FCMPushNotifications.Platforms.Android;

protected override void OnCreate(Bundle? savedInstanceState)
{
    FcmPlatformInit.Initialize(this);   // BEFORE base.OnCreate
    base.OnCreate(savedInstanceState);
}

protected override void OnNewIntent(Intent? intent)
{
    base.OnNewIntent(intent);
    FcmPlatformInit.HandleIntent(intent);
}
```

**`Platforms/iOS/AppDelegate.cs`**

```csharp
using Foundation;
using MobileConcept.Core.FCMPushNotifications.Platforms.iOS;
using UIKit;

public override bool FinishedLaunching(UIApplication app, NSDictionary? launchOptions)
{
    FcmPlatformInit.Initialize(launchOptions);   // BEFORE base.FinishedLaunching
    return base.FinishedLaunching(app, launchOptions);
}

// Required: the Firebase proxy is disabled (step 4), so the APNs token is handed
// to Firebase by the app. Without it, RegisterDeviceAsync ends in "token_timeout".
[Export("application:didRegisterForRemoteNotificationsWithDeviceToken:")]
public void RegisteredForRemoteNotifications(UIApplication application, NSData deviceToken)
    => FcmPlatformInit.SetApnsToken(deviceToken);
```

### 4. iOS Entitlements + Info.plist

`Platforms/iOS/Entitlements.plist`:

```xml
<key>aps-environment</key>
<string>development</string>   <!-- or "production" for App Store -->
```

`Platforms/iOS/Info.plist`:

```xml
<key>FirebaseAppDelegateProxyEnabled</key><false/>
<key>UIBackgroundModes</key><array><string>remote-notification</string></array>
```

Also enable **Push Notifications capability** in your Apple Developer provisioning profile.

### 5. Use `IPushNotificationService` in your app

```csharp
using System.Diagnostics;
using MobileConcept.Core.FCMPushNotifications;

public class PushCoordinator
{
    private readonly IPushNotificationService _push;

    public PushCoordinator(IPushNotificationService push)
    {
        _push = push;

        push.TokenRefreshed       += (_, token) => Debug.WriteLine($"FCM token: {token[..10]}...");
        push.NotificationReceived += (_, payload) => ShowInAppBanner(payload.Title, payload.Body);
        push.NotificationTapped   += (_, payload) => Navigate(payload.Data.GetValueOrDefault("deepLink"));

        // App started by a tap on a notification
        if (push.GetInitialNotification() is { } cold)
            Navigate(cold.Data.GetValueOrDefault("deepLink"));
    }

    public async Task<bool> ActivateNotificationsAsync()
    {
        var permission = await _push.RequestPermissionAsync();
        if (!permission.Granted)
        {
            // ShouldShowSettings is true once the permission is refused: explain,
            // then offer a button that calls OpenSystemSettingsAsync().
            CanOpenSettings = permission.ShouldShowSettings;
            return false;
        }

        var result = await _push.RegisterDeviceAsync();
        if (!result.Success)
            Debug.WriteLine($"Push registration failed: {result.Error}");
        return result.Success;
    }

    public Task OpenSettingsAsync() => _push.OpenSystemSettingsAsync();

    public Task LogoutAsync() => _push.UnregisterDeviceAsync();
}
```

Topics, and clearing what is already displayed:

```csharp
await _push.SubscribeToTopicAsync("news");
await _push.UnsubscribeFromTopicAsync("news");

// For instance when the app comes back to the foreground:
// removes the displayed notifications, and the badge on iOS.
await _push.ClearBadgesAndNotificationsAsync();
```

## API surface

### `IPushNotificationService`

| Member | Description |
|---|---|
| `IsPermissionGranted` | Live OS check |
| `CurrentToken` | Cached FCM token |
| `RequestPermissionAsync` | Shows the OS popup when the OS still allows it; returns `PermissionResult(Granted, ShouldShowSettings)`. Before Android 13 there is no popup and the result is granted. |
| `OpenSystemSettingsAsync` | Opens the app's page in the OS settings (its notification settings on Android 8+) |
| `RegisterDeviceAsync` | Fetches the token and POSTs it to your backend; returns `RegisterResult(Success, Token, Error)` |
| `UnregisterDeviceAsync` | DELETE on your backend for the token registered in this session, then unsubscribes the topics subscribed in this session. Best effort: failures are logged, not thrown. |
| `SubscribeToTopicAsync(topic)` | FCM topic subscription |
| `UnsubscribeFromTopicAsync(topic)` | |
| `ClearBadgesAndNotificationsAsync()` | Removes the displayed notifications (both platforms) and the icon badge (iOS) |
| `event TokenRefreshed` | A token was issued or rotated; the package also sends it to your backend |
| `event NotificationReceived` | A message arrived while the app is in the foreground |
| `event NotificationTapped` | The user tapped a notification while the app was running |
| `GetInitialNotification()` | The notification whose tap started the app (one-shot) |

`RegisterResult.Error` is `null` on success. Otherwise: `permission_denied`,
`token_empty` (Android), `token_timeout` (iOS: no FCM token within 8 seconds, see
step 3), `no_auth_token` (iOS: `AccessTokenProvider` returned nothing),
`backend_register_failed` (Android) or `http_<status>` (iOS) when the token did
not reach your backend, or the message of the exception.

`NotificationPayload` carries `Title`, `Body` and `Data`, a read-only dictionary
of every key of the message.

### Backend conventions

The package sends to your `RegisterTokenEndpoint`:

```jsonc
POST /api/me/push/token
Authorization: Bearer <jwt>
{
  "token":      "<FCM token>",
  "platform":   "ios" | "android",
  "appVersion": "1.0.0",
  "locale":     "fr-FR"              // iOS sends its locale identifier, e.g. "fr_FR"
}
```

A non-success status makes `RegisterDeviceAsync` return `Success = false`; the
body of the response is not read. Nothing is sent while `AccessTokenProvider`
returns `null` or an empty string.

`UnregisterDeviceAsync` sends `DELETE` to `UnregisterTokenEndpoint`, with the same
`Authorization` header and the body `{ "token": "<FCM token>" }`.

### Payload data convention

The package only knows about `title` and `body` in `data`. All other keys
are pass-through. Define your app's conventions:

```jsonc
{
  "data": {
    "title":      "Hello",
    "body":       "World",
    "category":   "orders",          // → routes to Android channel "orders"
    "type":       "order_shipped",
    "deepLink":   "myapp://orders/123",
    "orderId":    "123"
  },
  "android": { "priority": "high" },
  "apns": {
    "headers": { "apns-priority": "10" },
    "payload": { "aps": { "alert": { "title": "Hello", "body": "World" }, "sound": "default" } }
  }
}
```

The two platforms do not display a message the same way:

- **Android**: the package builds the notification itself from `data.title` and
  `data.body`, in the channel named by `data[ChannelIdDataField]`.
- **iOS**: the system displays the `aps.alert` part; the package does not build a
  notification. It reads the other keys of the payload for the events.

Send both parts, as above, to reach the two platforms with one message.

## FAQ

**Q. Why data-only payloads (no `notification` field) on Android?**
A. With a `notification` field, Android displays the message itself while the app
is in the background, and the package is not called: no channel routing, no
payload on the tap. With data-only messages, `FcmAndroidService` is called in the
foreground and in the background, and the package builds the notification.

**Q. Why doesn't `RequestPermissionAsync` re-show the popup when I call it twice?**
A. On iOS, once the user has refused, the OS never shows the popup again. On
Android 13+, the OS stops showing it after repeated refusals. In both cases the
package returns `PermissionResult(Granted: false, ShouldShowSettings: true)` so
you can route the user to the OS settings.

**Q. AOT-compatible?**
A. The package sets `<IsAotCompatible>true</IsAotCompatible>`, and the requests to
your backend use source-generated JSON.

**Q. Multi-env Firebase (dev/prod)?**
A. The `.targets` copies `google-services.Debug.json` or
`google-services.Release.json` over `google-services.json` according to
`$(Configuration)` (and likewise for the iOS `.plist`). The copy runs late in the
build and has not been validated from a NuGet install: after a change of
configuration, check which Firebase project the build points to before you ship it.

## License

MIT
