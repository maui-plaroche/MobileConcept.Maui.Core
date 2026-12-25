# MobileConcept.Core.Toolkit

UI building blocks for .NET MAUI 11 (iOS + Android), built on **public MAUI APIs only**.

```bash
dotnet add package MobileConcept.Core.Toolkit
```

Targets `net11.0-android` and `net11.0-ios`. Android API 24+, iOS 15+. No set-up
call in `MauiProgram.cs`.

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
- Call `Show` on the main thread; the content must not already have a parent.
  Otherwise `Show` throws `InvalidOperationException`.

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
