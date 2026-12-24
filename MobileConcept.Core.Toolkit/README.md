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

## EdgeToEdgeMapView (iOS)

An `MKMapView` that stays edge to edge under the status bar.

**The problem.** Built with the iOS 27 SDK (Xcode 27), a MapKit map that extends
under the status bar gets a blurred band as tall as the top safe area. It is
UIKit's *scroll edge effect*, added by MapKit inside the map itself. Ignoring the
safe area does not remove it: the map already fills the screen, the band is a
layer drawn over its tiles. The same app built with Xcode 26 does not show it.

**Why a class.** `UIScrollView` has a public switch (`topEdgeEffect.isHidden`),
but `MKMapView` is not a scroll view and exposes none. The effect lives in two
internal views:

```
MKMapView
└─ _MKMapContentView
   ├─ MKBasicMapView                               (tiles)
   ├─ container › ScrollEdgeEffectView.BackdropView (blur, below the pins)
   ├─ MKAnnotationContainerView                     (pins)
   └─ container › ScrollEdgeEffectView              (veil, above the pins)
```

`EdgeToEdgeMapView` hides them after every layout pass. Hiding them once is not
enough: the next layout pass shows them again (observed on iOS 27.2).

**Usage**, in a MAUI handler:

```csharp
using MobileConcept.Core.Toolkit.Maps;

protected override MKMapView CreatePlatformView() => new EdgeToEdgeMapView
{
    ShowsUserLocation = true,
};
```

A map that already derives from another `MKMapView` subclass can call the helper
from its own override:

```csharp
public override void LayoutSubviews()
{
    base.LayoutSubviews();
    MapScrollEdgeEffect.Hide(this);
}
```

- Public APIs only (`Subviews`, `Hidden`); no private selector is called.
- The views are found by their internal class name. If Apple renames it, the band
  comes back and nothing else breaks. `MapScrollEdgeEffect.Hide` returns the
  number of views it found, which makes that case easy to detect.
- Does nothing before iOS 26, or when there is no effect to hide.
