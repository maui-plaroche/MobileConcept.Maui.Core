# MobileConcept.Core.Maps

A native map for .NET MAUI (iOS + Android) without `Microsoft.Maui.Controls.Maps`:
MapKit on iOS, the Google Maps SDK on Android. The package carries the plumbing
that every map needs and knows nothing about what an app draws on it.

| Piece | Role |
|---|---|
| `NativeMapView` | Portable MAUI control: `NavigateTo`, `InitialRegion`, `RegionChanged`, `EdgeToEdge`, `Animations` |
| `MapKitMapHandler<TMap>` (iOS) | Creates the `MKMapView`, owns its delegate, applies regions, reports the visible area |
| `GoogleMapHandler<TMap>` (Android) | Creates the `MapView`, drives its lifecycle, waits for the map, applies regions, reports the visible area |
| `EdgeToEdgeMapView` (iOS) | An `MKMapView` that stays edge to edge under the status bar |

Targets .NET 10, so apps on .NET 10 and .NET 11 can both reference it. The Google
Maps dependency (`Xamarin.GooglePlayServices.Maps`) is the reason this is a
separate package: an app without a map does not pay for it. The Android app still
declares its own Google Maps API key in its manifest.

## Use it as is

```csharp
// MauiProgram.cs
builder.ConfigureMauiHandlers(handlers =>
{
#if IOS
    handlers.AddHandler<NativeMapView, MapKitMapHandler<NativeMapView>>();
#elif ANDROID
    handlers.AddHandler<NativeMapView, GoogleMapHandler<NativeMapView>>();
#endif
});
```

```xml
<maps:NativeMapView x:Name="Map" EdgeToEdge="True" />
```

```csharp
Map.InitialRegion = new MapRegion(46.6, 2.4, 480);          // shown until NavigateTo is called
Map.RegionChanged += (_, bounds) => LoadWhatIsVisible(bounds);
Map.NavigateTo(48.8566, 2.3522, radiusKm: 5);
```

`NavigateTo` may be called before the handler is connected, or on Android before
the map is ready: the last request is replayed as soon as the map exists.
`RegionChanged` fires for every move, user gesture or `NavigateTo`.

Camera moves are animated by default. `NavigateTo(…, animated: false)` skips the
animation for one call; `Animations="False"` on the control skips it for all of
them. A request replayed at connection is never animated.

## Add your own drawing

Derive the control for your commands and events, and the handlers for your
drawing. Colours, images, pins and overlays stay in the app.

```csharp
public class StationMap : NativeMapView
{
    public event EventHandler<IReadOnlyList<Station>>? PinsRequested;
    public void SetPins(IReadOnlyList<Station> pins) => PinsRequested?.Invoke(this, pins);
}
```

```csharp
// iOS
public class StationMapHandler : MapKitMapHandler<StationMap>
{
    protected override EdgeToEdgeMapView CreateMapView() => new() { ShowsUserLocation = true };

    // MapKit has a single delegate: derive MapKitMapDelegate to keep RegionChanged.
    protected override MKMapViewDelegate CreateMapDelegate() => new StationDelegate(this);

    protected override void ConnectHandler(MKMapView platformView)
    {
        base.ConnectHandler(platformView);
        VirtualView.PinsRequested += OnPinsRequested;
    }
}
```

```csharp
// Android
public class StationMapHandler : GoogleMapHandler<StationMap>
{
    protected override void OnMapReady(GoogleMap map)
    {
        map.UiSettings.CompassEnabled = false;
        TryEnableMyLocation();                    // only if the permission is already granted
        map.SetOnMarkerClickListener(/* … */);
    }

    protected override void OnCameraIdle(GoogleMap map) { /* re-cluster, … */ }
}
```

On Android, `Map` (the `GoogleMap`) is null until `OnMapReady` and after the
handler is disconnected. Java listener wrappers must not be nested in a generic
class: a generic `Java.Lang.Object` has no Java counterpart.

## EdgeToEdge (iOS)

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

**The switch.** `NativeMapView.EdgeToEdge` (default `true`) drives
`EdgeToEdgeMapView.HidesScrollEdgeEffect`. Set it to `false` to give the band
back to the system. It has no effect on Android, where the map adds nothing
under the status bar.

**Outside this package's handler**, the class works on its own:

```csharp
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

## Not in the package yet

Pins (image preparation off the main thread, cache, differential rendering,
clustering), tile overlays, `MapTapped` and `MapReady`: each arrives with the
first app that uses it.
