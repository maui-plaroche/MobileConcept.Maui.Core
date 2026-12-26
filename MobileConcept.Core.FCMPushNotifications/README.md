# MobileConcept.Core.FCMPushNotifications

Native FCM push notifications for .NET MAUI (iOS + Android), with backend-agnostic
token registration and topic management. **Transport-only** abstraction: the
consuming app defines its own categories and payload conventions.

```bash
dotnet add package MobileConcept.Core.FCMPushNotifications
```

## What the package does

- **One service for both platforms**, `IPushNotificationService`: permission, FCM
  token, registration with your backend, topics, and three events (message received
  in the foreground, notification tapped, app started by a tap).
- **Android**: receives the messages, builds the notification itself and puts it in
  one of the channels your app declared.
- **iOS**: wires the notification-centre and Firebase delegates, and hands the APNs
  token to Firebase.
- **Build**: declares your Firebase configuration files, one per build
  configuration if you want.

It does not know what your notifications mean. Apart from `title` and `body`, every
key of a message reaches your app untouched.

## Requirements

| | |
|---|---|
| .NET | The package targets `net10.0-android` and `net10.0-ios`: apps on .NET 10 and .NET 11 can reference it. |
| MAUI | 10.0.110 or later (see the note below). |
| Android | API 24+ (see the note below). |
| iOS | 15+ |
| Firebase | A Firebase project with an Android app and an iOS app (step 1). |
| Apple | The Push Notifications capability and an APNs key (step 2). |
| Backend | Two endpoints that store and remove a device token (see [Backend conventions](#backend-conventions)). Not needed for a first test (step 8). |

Two settings of a new .NET 10 project are below these minimums. Both go in the
app's `.csproj`:

```xml
<PropertyGroup>
    <!-- A MAUI workload older than 10.0.110 stops the restore with NU1605
         (package downgrade of Microsoft.Maui.Controls). -->
    <MauiVersion>10.0.110</MauiVersion>

    <!-- The .NET 10 template targets API 21: the Android build then stops with
         "uses-sdk:minSdkVersion 21 cannot be smaller than version 24". -->
    <SupportedOSPlatformVersion Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'android'">24.0</SupportedOSPlatformVersion>
</PropertyGroup>
```

A new .NET 11 project needs neither.

On .NET 10, the restore also prints `NU1608` warnings about `Xamarin.AndroidX.Lifecycle.*`:
AndroidX Fragment 1.9 needs Lifecycle 2.11, while MAUI 10 references three Lifecycle
packages at 2.9. The build succeeds with them. To align the versions, which removes the
warnings, add this to the app's `.csproj` (these are the versions a .NET 11 app gets):

```xml
<ItemGroup Condition="$([MSBuild]::GetTargetPlatformIdentifier('$(TargetFramework)')) == 'android'">
    <PackageReference Include="Xamarin.AndroidX.Lifecycle.LiveData" Version="2.11.0.1" />
    <PackageReference Include="Xamarin.AndroidX.Lifecycle.LiveData.Core.Ktx" Version="2.11.0.1" />
    <PackageReference Include="Xamarin.AndroidX.Lifecycle.Process" Version="2.11.0.1" />
</ItemGroup>
```

## Set up, step by step

### 1. Firebase console

In the [Firebase console](https://console.firebase.google.com):

1. Create a project, or open yours.
2. Add an **Android app**. Its package name is the `<ApplicationId>` of your
   `.csproj`. Download `google-services.json`.
3. Add an **iOS app**. Its bundle ID is the identifier your iOS app is signed with.
   Download `GoogleService-Info.plist`.
4. For iOS, open *Project settings → Cloud Messaging* and upload your APNs
   authentication key (step 2). Without it Firebase cannot reach an iPhone.

### 2. Apple Developer account

1. Enable the **Push Notifications** capability on your App ID, and use a
   provisioning profile that contains it.
2. Create an **APNs authentication key** (a `.p8` file, with its Key ID and your
   Team ID). This is the key that Firebase asks for in step 1.

### 3. Add the Firebase files to the project

```
Platforms/Android/google-services.json
Platforms/iOS/GoogleService-Info.plist
```

Installed from NuGet, the package declares these two files for you: there is
nothing to add to the `.csproj`. On iOS the file is bundled at the root of the
app under the name `GoogleService-Info.plist`, where Firebase reads it. The build
warns when a file is missing.

**One Firebase project per configuration.** A file named after the build
configuration is used in place of the plain one when it exists:

```
Platforms/Android/google-services.Debug.json      Platforms/Android/google-services.Release.json
Platforms/iOS/GoogleService-Info.Debug.plist      Platforms/iOS/GoogleService-Info.Release.plist
```

The file is chosen when the project is evaluated. Nothing is copied or rewritten
in your folder, so a Release build cannot pick up the file of a previous Debug
build.

**With a project reference** in place of the NuGet package, the package's build
file is not imported. Declare the files yourself:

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

### 4. Register the service in `MauiProgram.cs`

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
    opts.ChannelIdDataField = "category";        // key of the message that names the channel
    opts.FallbackChannelId  = "general";         // used when that key is absent or unknown
    opts.ShowNotificationInForeground = true;    // false by default: only the event is raised
#if ANDROID
    opts.DefaultSmallIconResourceId = Resource.Drawable.ic_notif;   // see step 5
#endif
});

var app = builder.Build();

// Create the service at startup: taps and token rotation are handled from then on,
// and on Android a message that starts the process can be displayed.
app.Services.GetRequiredService<IPushNotificationService>();
return app;
```

| Option | Default | Role |
|---|---|---|
| `RegisterTokenEndpoint` | required | Receives the device token (`POST`). |
| `UnregisterTokenEndpoint` | required | Removes it (`DELETE`). |
| `AccessTokenProvider` | required | Returns the bearer token of the signed-in user, or `null`. Called before each request; nothing is sent while it returns `null` or an empty string. |
| `AndroidChannels` | none | The channels created at startup: id, name shown in the system settings, importance, optional description. |
| `ChannelIdDataField` | `"channelId"` | The key of a message that names its channel. |
| `FallbackChannelId` | `"default"` | The channel used when that key is absent or names an unknown channel. |
| `DefaultSmallIconResourceId` | `0` | The Android notification icon. Set it: Android requires a small icon. |
| `ShowNotificationInForeground` | `false` | `false`: a message received in the foreground only raises `NotificationReceived`. `true`: it is also displayed. |
| `HttpClientName` | `"FCMPush"` | Name of the `IHttpClientFactory` client used for the two requests. Configure it under that name to add a timeout or a handler. |

The three required options are checked at startup: `UseFCMPushNotifications`
throws `InvalidOperationException` when one is missing.

On Android the package creates your channels at startup. `FallbackChannelId` may be
the id of one of them; if it is not, the package also creates a channel with that
id, named "Notifications". On a channel that already exists, only the name and the
description are brought up to date: its importance and the user's own settings are
kept.

### 5. Android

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

**The notification icon.** Add a monochrome drawable, white on transparent (Android
only uses its alpha channel), for instance
`Platforms/Android/Resources/drawable/ic_notif.xml`, and pass it as
`DefaultSmallIconResourceId` (step 4):

```xml
<vector xmlns:android="http://schemas.android.com/apk/res/android"
    android:width="24dp" android:height="24dp"
    android:viewportWidth="24" android:viewportHeight="24">
    <!-- Replace this disc with your own pictogram. -->
    <path android:fillColor="#FFFFFFFF"
        android:pathData="M12,4a8,8 0 1,0 0,16a8,8 0 1,0 0,-16z" />
</vector>
```

**The manifest.** Nothing to add to `AndroidManifest.xml`: the message service
comes with the package, and the `POST_NOTIFICATIONS` permission with the Firebase
library.

### 6. iOS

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

// Required: the Firebase proxy is disabled (below), so the APNs token is handed
// to Firebase by the app. Without it, RegisterDeviceAsync ends in "token_timeout".
[Export("application:didRegisterForRemoteNotificationsWithDeviceToken:")]
public void RegisteredForRemoteNotifications(UIApplication application, NSData deviceToken)
    => FcmPlatformInit.SetApnsToken(deviceToken);
```

**`Platforms/iOS/Info.plist`**

```xml
<key>FirebaseAppDelegateProxyEnabled</key><false/>
<key>UIBackgroundModes</key><array><string>remote-notification</string></array>
```

**`Platforms/iOS/Entitlements.plist`**

```xml
<key>aps-environment</key>
<string>development</string>   <!-- "production" for TestFlight and the App Store -->
```

### 7. Ask for the permission and register the device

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

What to call, and when:

- **`RequestPermissionAsync`** shows the system popup (iOS, and Android 13+). Ask
  when the user turns a notification on, not at first launch: a refusal is hard to
  undo.
- **`RegisterDeviceAsync`** needs the permission. It fetches the FCM token and
  sends it to your backend. Call it again after sign-in: the token is only sent
  while `AccessTokenProvider` returns a bearer token.
- **`UnregisterDeviceAsync`** also needs the bearer token: call it at sign-out
  *before* you clear the session.
- When Firebase rotates the token, the package raises `TokenRefreshed` and sends
  the new token to your backend by itself.

Topics, and clearing what is already displayed:

```csharp
await _push.SubscribeToTopicAsync("news");
await _push.UnsubscribeFromTopicAsync("news");

// For instance when the app comes back to the foreground:
// removes the displayed notifications, and the badge on iOS.
await _push.ClearBadgesAndNotificationsAsync();
```

### 8. Send a first message

**The token of your device.** You do not need a backend yet: `RegisterDeviceAsync`
returns the token even when the request to your backend fails.

```csharp
var result = await push.RegisterDeviceAsync();
Debug.WriteLine($"FCM token: {result.Token} (error: {result.Error ?? "none"})");
```

**The message.** Send it with the Firebase Admin SDK, or with the HTTP v1 API
(`POST https://fcm.googleapis.com/v1/projects/<project-id>/messages:send`):

```jsonc
{
  "message": {
    "token": "<FCM token of the device>",
    "data": {
      "title":    "Hello",
      "body":     "World",
      "category": "orders",               // the key named by ChannelIdDataField
      "deepLink": "myapp://orders/123"
    },
    "android": { "priority": "high" },
    "apns": {
      "headers": { "apns-priority": "10" },
      "payload": { "aps": { "alert": { "title": "Hello", "body": "World" }, "sound": "default" } }
    }
  }
}
```

The two platforms do not display a message the same way, which is why it has two
parts:

- **Android**: the package builds the notification itself from `data.title` and
  `data.body`, in the channel named by `data[ChannelIdDataField]`.
- **iOS**: the system displays the `aps.alert` part; the package does not build a
  notification. It reads the other keys of the message for the events.

A test message sent from the Firebase console carries a `notification` part: on
Android, in the background, the system then displays it without calling the
package (see the FAQ).

### 9. When something is wrong

| What you see | What to check |
|---|---|
| Build warning "no Firebase configuration file" | The file names and folders of step 3. |
| Restore stops with `NU1605` on `Microsoft.Maui.Controls` | `<MauiVersion>` (see [Requirements](#requirements)). |
| Android build: `uses-sdk:minSdkVersion … cannot be smaller than version 24` | `<SupportedOSPlatformVersion>` (see [Requirements](#requirements)). |
| Restore warnings `NU1608` on `Xamarin.AndroidX.Lifecycle.*` (.NET 10) | The three package references of [Requirements](#requirements). |
| Android build: `Type androidx.fragment.app.FragmentKt is defined multiple times` | You use a project reference, or your app holds `Xamarin.AndroidX.Fragment.Ktx` back: reference version 1.9.1 or later. The NuGet package already does it. |
| iOS: the app stops at launch, "could not find a valid GoogleService-Info.plist" | The file is not in the app bundle: step 3. |
| `RegisterDeviceAsync` returns `permission_denied` | Call `RequestPermissionAsync` first. |
| `RegisterDeviceAsync` returns `token_timeout` (iOS) | The `SetApnsToken` hand-over of step 6, the capability and the profile of step 2, `aps-environment`, the APNs key of step 1. |
| `no_auth_token` (iOS) or `backend_register_failed` (Android) | `AccessTokenProvider` returned nothing, or your backend refused the request. |
| Android: nothing is displayed in the background | The icon of step 5, the notification permission, and whether the message has a `notification` part. |
| A tap opens the app but your code is not called | Subscribe to `NotificationTapped` and read `GetInitialNotification()` when your coordinator is created, and create the service at startup (step 4). |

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
step 6), `no_auth_token` (iOS: `AccessTokenProvider` returned nothing),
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

The package only knows about `title` and `body` in `data`. All other keys are
pass-through: your app defines what `category`, `type` or `deepLink` mean. The
message of step 8 shows the two parts to send to reach both platforms.

## FAQ

**Q. Why data-only payloads (no `notification` field) on Android?**
A. With a `notification` field, Android displays the message itself while the app
is in the background, and the package is not called: no channel routing, no
payload on the tap. With data-only messages, `FcmAndroidService` is called in the
foreground and in the background, and the package builds the notification.

**Q. Why create the service at startup?**
A. The package receives the platform's callbacks (a new token, a tap, a message)
and forwards them to the service. Until the service exists there is nobody to
forward to. On Android this matters most when a message starts the process: the
service must be created in `CreateMauiApp`, not by the first page.

**Q. Why doesn't `RequestPermissionAsync` re-show the popup when I call it twice?**
A. On iOS, once the user has refused, the OS never shows the popup again. On
Android 13+, the OS stops showing it after repeated refusals. In both cases the
package returns `PermissionResult(Granted: false, ShouldShowSettings: true)` so
you can route the user to the OS settings.

**Q. AOT-compatible?**
A. The package sets `<IsAotCompatible>true</IsAotCompatible>`, and the requests to
your backend use source-generated JSON.

**Q. Multi-env Firebase (dev/prod)?**
A. Name the files after your build configurations (step 3). The package picks the
file of the configuration being built.

## What the package brings with it

| Platform | Package | Version |
|---|---|---|
| both | `Microsoft.Maui.Controls` | 10.0.110 |
| both | `Microsoft.Extensions.Http` | 10.0.0 |
| Android | `Xamarin.Firebase.Messaging` | 124.1.2 |
| Android | `Xamarin.GooglePlayServices.Base` | 118.11.1.1 |
| Android | `Xamarin.AndroidX.Fragment.Ktx` | 1.9.1 |
| iOS | `AdamE.Firebase.iOS.CloudMessaging`, `AdamE.Firebase.iOS.Core` | 12.10.0 |

The package does not depend on `MobileConcept.Core`: you can install push on its
own. `Xamarin.AndroidX.Fragment.Ktx` is there for alignment only: Google Play services
asks for AndroidX Fragment 1.9, where the `fragment-ktx` classes moved into
`fragment`, while MAUI still brings `Fragment.Ktx` 1.8 with the same classes. The
iOS bindings follow Firebase iOS 12, whose frameworks ship their privacy manifests.

## License

MIT
