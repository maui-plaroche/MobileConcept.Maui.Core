# MobileConcept.Core.Toolkit

UI building blocks for .NET MAUI 11 (iOS + Android), built on **public MAUI APIs only**.

```bash
dotnet add package MobileConcept.Core.Toolkit
```

## Requirements and set-up

| | |
|---|---|
| .NET / MAUI | .NET 11 and MAUI 11. The package targets `net11.0-android` and `net11.0-ios` only: on a .NET 10 app the restore stops with `NU1202`. |
| Android | API 24+ |
| iOS | 15+ |

There is nothing to configure: no call in `MauiProgram.cs`, no handler to
register, no platform file to edit. Install the package and call
`NativePopup.Show`.

## Why public APIs only

.NET 11 runs MAUI apps on CoreCLR by default, and CoreCLR enforces member access
where Mono did not. A library compiled against members of MAUI that are not public
can then fail at run time with `MethodAccessException`, on the first call that
reaches them. Everything in this package goes through `ToPlatform()` and MAUI's
own layout, so it does not depend on what MAUI keeps internal.

## NativePopup

Shows any MAUI view in a native modal window: an Android `Dialog`, an iOS view
controller presented over the full screen.

```csharp
using MobileConcept.Core.Toolkit.Popups;

var popup = NativePopup.Show(currentPage, myCardView, new NativePopupOptions
{
    DismissOnOutsideTap = false,   // blocking: closed by code only
    OverlayOpacity = 0.45,
});
popup.Closed += (_, _) => { /* left the screen, whatever the cause */ };
await popup.CloseAsync();
```

- Not part of MAUI navigation: the page underneath gets no `OnDisappearing` / `OnAppearing`.
- Shows above modal pages and bottom sheets that are already presented.
- Layout is done by MAUI itself (the content is hosted in a full-screen `Grid`),
  so `WidthRequest`, `HorizontalOptions`, shadows, gestures and animations behave as in a page.
- The content is attached to the page you pass: it resolves that page's resources
  and the app's, styles included.
- Call `Show` on the main thread; the content must not already have a parent.

### Example: a confirmation that returns its answer

The content is an ordinary MAUI view. Here the card closes itself from its
buttons, and an outside tap (or the Android back button) counts as "no":

```csharp
using MobileConcept.Core.Toolkit.Popups;

public static class Confirm
{
    public static async Task<bool> AskAsync(Page page, string question)
    {
        var answer = new TaskCompletionSource<bool>();
        INativePopup? popup = null;

        var yes = new Button { Text = "Yes" };
        var no = new Button { Text = "No" };
        yes.Clicked += async (_, _) => { answer.TrySetResult(true); await popup!.CloseAsync(); };
        no.Clicked += async (_, _) => { answer.TrySetResult(false); await popup!.CloseAsync(); };

        var card = new Border
        {
            WidthRequest = 300,
            Padding = 20,
            BackgroundColor = Colors.White,
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children = { new Label { Text = question }, yes, no },
            },
        };

        popup = NativePopup.Show(page, card, new NativePopupOptions { DismissOnOutsideTap = true });
        popup.Closed += (_, _) => answer.TrySetResult(false);   // outside tap, back button
        return await answer.Task;
    }
}
```

```csharp
if (await Confirm.AskAsync(this, "Delete this favourite?"))
    await DeleteAsync();
```

### Example: a blocking progress popup

```csharp
var popup = NativePopup.Show(this, new ActivityIndicator { IsRunning = true },
    new NativePopupOptions { OverlayOpacity = 0.6 });
try
{
    await SaveAsync();
}
finally
{
    await popup.CloseAsync();
}
```

### How it closes

| What happens | `DismissOnOutsideTap = false` | `DismissOnOutsideTap = true` |
|---|---|---|
| `CloseAsync()` | closes | closes |
| Tap outside the content | nothing | closes |
| Android back button | nothing | closes |
| iOS: the modal page or the sheet under the popup is dismissed | closes | closes |

`Closed` is raised once, after the popup has left the screen. The content is then
detached: it has no parent any more.

### Reference

| `NativePopupOptions` | Default | Description |
|---|---|---|
| `DismissOnOutsideTap` | `false` | `true`: a tap outside the content, or the Android back button, closes the popup. `false`: only `CloseAsync()` closes it. |
| `OverlayOpacity` | `0.45` | Opacity of the black veil behind the content, from 0 (none) to 1 (opaque). |
| `Margin` | `16` | Minimum margin between the content and the edges of the screen. |

`Show` returns an `INativePopup`:

| Member | Description |
|---|---|
| `IsOpen` | `true` while the popup is on screen. |
| `Closed` | Raised once when the popup has left the screen, whatever the cause. |
| `CloseAsync()` | Closes the popup. Does nothing when it is already closed. |

`Show` throws `InvalidOperationException` when it cannot display the popup:

| Message | Cause |
|---|---|
| `NativePopup.Show must be called on the main thread.` | Called from a background thread. |
| `The popup content already has a parent.` | The view is already in a page or in another popup. |
| `No MAUI context: the host page is not displayed.` | The page passed as host is not on screen. |
| `No active Android activity to show the popup.` | Android: the activity is finishing or destroyed. |
| `No iOS view controller to present the popup from.` | iOS: no window to present from. |

### What it does not do

- It shows one view. A title, buttons or a result are yours to build, as in the
  confirmation example.
- It has no setting for the transition: Android uses its dialog transition, iOS a
  cross-dissolve.

## License

MIT
