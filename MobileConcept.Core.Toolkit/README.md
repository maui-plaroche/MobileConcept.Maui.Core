# MobileConcept.Core.Toolkit

UI building blocks for .NET MAUI 11 (iOS + Android), built on **public MAUI APIs only**.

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
