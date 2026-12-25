# MobileConcept.Core.Maps

A native map for .NET MAUI (iOS + Android) without `Microsoft.Maui.Controls.Maps`:
MapKit on iOS, the Google Maps SDK on Android. The package carries everything a
map needs except what an app shows on it: it knows no business notion, no colour,
no font and no image. An app supplies its pins, one drawing class per platform
and, if it has one, its tile layer; it does not write a handler.

| Piece | Role |
|---|---|
| `NativeMapView` | Portable MAUI control: navigation, visible region, pins, tile layer, taps, user location, `EdgeToEdge`, `Animations` |
| `MapPin` | A pin: a stable id and a position. Apps derive it to carry what their drawing shows |
| `MapPinRenderer` (one per platform) | Abstract drawing of pins and clusters, implemented by the app |
| `MapTileLayer` | Tiles drawn over the base map: a URL template, or a class the app derives to produce its own tiles |
| `MapKitMapHandler<TMap>` (iOS) | `MKMapView`, delegate, regions, pins as annotations, native clustering, tile overlay |
| `GoogleMapHandler<TMap>` (Android) | `MapView`, lifecycle, regions, pins as markers, screen-grid clustering, tile overlay |
| `EdgeToEdgeMapView` (iOS) | An `MKMapView` that stays edge to edge under the status bar |

Targets .NET 10, so apps on .NET 10 and .NET 11 can both reference it. The Google
Maps dependency (`Xamarin.GooglePlayServices.Maps`) is the reason this is a
separate package: an app without a map does not pay for it. It references
`MobileConcept.Core` (`TaskPool`, `Debouncer`). The Android app still declares
its own Google Maps API key in its manifest.

## Set up

```csharp
// MauiProgram.cs
builder.UseMobileConceptMaps();   // handlers of NativeMapView on both platforms
```

```xml
<maps:NativeMapView x:Name="Map" />
<!-- xmlns:maps="clr-namespace:MobileConcept.Core.Maps;assembly=MobileConcept.Core.Maps" -->
```

```csharp
Map.InitialRegion = new MapRegion(46.6, 2.4, 480);          // shown until NavigateTo is called
Map.ShowsUserLocation = true;                                // only if the permission is already granted
Map.RegionChanged += (_, bounds) => LoadWhatIsVisible(bounds);
Map.MapReady += (_, _) => HideSplash();                      // the native map can be shown
Map.MapTapped += (_, point) => Inspect(point.Latitude, point.Longitude);
Map.NavigateTo(48.8566, 2.3522, radiusKm: 5);
```

`NavigateTo` and `SetPins` may be called before the handler is connected, or on
Android before the map is ready: the last request of each is replayed as soon as
the map exists, including after Android recreates the activity. `RegionChanged`
fires for every move, user gesture or `NavigateTo`. The map never asks for the
location permission; set `ShowsUserLocation` again after the user grants it.

On Android the map comes bare (no compass, toolbar, zoom buttons or my-location
button): the app brings its own controls.

| Event | Raised when |
|---|---|
| `MapReady` | The native map can be shown: after its first render on iOS, as soon as Google Maps delivers the map on Android. Once per native map, so again after Android recreates the activity. A late subscriber reads `IsMapReady` |
| `RegionChanged` | The visible area changed, by a gesture or by `NavigateTo` |
| `MapTapped` | The user tapped the map, away from a pin and from their own position. A double tap (zoom) raises nothing, so the event comes once the double-tap delay has passed |
| `PinSelected`, `PinsRendered` | See [Pins](#pins) |
| `TilesLoaded` | See [Tile layer](#tile-layer) |

## Camera moves

Moves are animated by default. `NavigateTo(…, animated: false)` skips the
animation for one call; `Animations="False"` on the control skips every
animation of the map (camera, pin pop-in, location halo). A request replayed at
connection is never animated.

`NavigationStyle` chooses how an animated move reaches its destination:

| Style | Behaviour |
|---|---|
| `Direct` (default) | The native animated move |
| `FlyOver` | Far destination (more than 0.5° away): the camera pulls back to a frame that holds both ends, then dives on the destination. Near destination: direct move |

With `FlyOver`, set `NavigationRippleColor` to mark the arrival with a ripple at
the centre of the map; `NavigateTo(…, ripple: false)` skips it for one call (for
instance when a sheet covers the centre). The area crossed while pulling back is
not reported by `RegionChanged`. `FlyOver` falls back to `Direct` when the system
asks for reduced motion.

## Pins

The app describes its pins and how they look; the map does the rest: images
loaded off the main thread (four at a time), drawings cached by appearance,
differential rendering, clustering, selection, arrival animation.

```csharp
// Shared code: what a pin carries. A record: same id + same content = same pin.
public sealed record StationPin(int StationId, double Latitude, double Longitude, string Brand, string? Price)
    : MapPin(StationId.ToString(), Latitude, Longitude);
```

```csharp
Map.PinRenderer = new StationPinRenderer();                  // one class per platform, same name
Map.SetPins(stations.Select(s => (MapPin)new StationPin(s.Id, s.Lat, s.Lon, s.Brand, s.Price)
{
    Title = s.Name,              // read by assistive technologies
    IsHighlighted = s.IsBest,    // drawn above the others
}).ToList());
Map.PinSelected += (_, pin) => ShowStation(((StationPin)pin).StationId);
```

`SetPins` replaces the displayed set. A pin equal to the one already on the map
stays in place; a pin whose content changed (same id, new price) is redrawn. The
map shows no callout: the app presents what it wants on `PinSelected`.
`PinsRendered` fires once the requested pins are on the native map.

```csharp
// Platforms/iOS — the Android class has the same shape with Bitmap and a density-aware context
public sealed class StationPinRenderer : MapPinRenderer
{
    public override IEnumerable<string> GetImageKeys(MapPin pin) => [((StationPin)pin).Brand];
    public override UIImage? LoadImage(string key) => UIImage.FromBundle(key);        // off the main thread

    public override string? GetVisualKey(MapPin pin) =>                                // one drawing per appearance
        pin is StationPin s ? $"{s.Brand}|{s.Price}|{s.IsHighlighted}" : null;

    public override MapPinVisual DrawPin(MapPin pin, MapPinDrawContext context)
    {
        var logo = context.GetImage(((StationPin)pin).Brand);
        UIImage image = /* compose logo + price */;
        return new MapPinVisual(image, AnchorX: 0.5, AnchorY: 1.0);                    // tip on the coordinate
    }

    public override bool SupportsClustering => true;
    public override MapPinVisual DrawCluster(string label, MapPinDrawContext context) => /* circle + label */;
}
```

| Member | Role |
|---|---|
| `GetImageKeys` / `LoadImage` | Images a drawing needs; each key is loaded once, off the main thread |
| `GetVisualKey` | Cache key of a drawing; `null` draws every time. The cache is cleared above `MaxCachedVisuals` (600) |
| `DrawPin` | The image and its anchor, as fractions of the image |
| `SupportsClustering`, `DrawCluster`, `GetClusterLabel` | Clusters; the default label is the count, `99+` above 99. `ClusterPins="False"` on the control turns clustering off |
| `ClusterCellSize` (Android) | Grid cell in dp: two pins in the same cell form a cluster. Tapping a cluster zooms in |
| `OnPinAppeared` (iOS) | Arrival animation of a pin view; default is a staggered pop-in (`MapPinAnimations.PopIn`) |

On Android, `MapPinDrawContext` also gives the screen `Density` and
`GetTypeface(alias)` for a font registered with `ConfigureFonts`.

`UserLocationPulseColor` adds an animated halo around the user's position.

Keep the renderer alive as long as the map is used: it owns the image and drawing
caches.

## Tile layer

A tile layer draws square images over the base map and under the pins, in the
XYZ scheme used by OpenStreetMap (zoom, column, row).

```csharp
Map.TileLayer = new MapTileLayer("https://example.com/tiles/{z}/{x}/{y}.png")
{
    // Read for every tile, off the main thread: a renewed token is picked up
    // without setting the layer again.
    RequestHeaders = () => new Dictionary<string, string>
    {
        ["Authorization"] = $"Bearer {session.AccessToken}",
    },
    Opacity = 0.8,
};
```

A layer does not change once set. To show other tiles (another address, another
year), assign a new `MapTileLayer`; `null` removes the layer. Setting the layer
before the handler is connected, or on Android before the map is ready, is fine:
it is applied as soon as the map exists.

| Member | Role |
|---|---|
| `UrlTemplate` | Address of a tile; `{z}`, `{x}` and `{y}` are replaced wherever they appear |
| `RequestHeaders` | Headers added to every download; `null` for none |
| `TileSize` | Side of a tile in pixels, 256 by default |
| `Opacity` | 0 to 1; 1 by default |
| `LoadTileAsync` | Override it to produce tiles yourself (local cache, drawing): return the image bytes (PNG, JPEG), or `null` where there is no tile |

A tile that fails (network error, non-success status, empty body, exception in
`LoadTileAsync`) is simply not drawn; the map stays usable.

`LoadTileAsync` runs off the main thread, several tiles at a time. On Android it
runs on the loading threads of Google Maps, a few at a time: a slow tile source
delays the tiles that follow.

The two platforms do not stack the layer the same way: on iOS the tiles cover the
labels of the base map, on Android those labels stay above the tiles.

```csharp
public sealed class CachedTiles(ITileStore store) : MapTileLayer
{
    public override Task<byte[]?> LoadTileAsync(int x, int y, int zoom, CancellationToken cancellationToken) =>
        store.ReadAsync(zoom, x, y, cancellationToken);   // cancelled when the layer leaves the map
}
```

### Knowing when the tiles are there

`TilesLoaded` tells the app that the tiles it is waiting for are on screen,
typically to hide a loading indicator. It is raised:

- after a new `TileLayer` is set, once none of its tiles is still loading;
- after `WatchTileLoading()`, once the map has arrived and no tile is loading,
  and at the latest three seconds after the arrival.

```csharp
ShowLoader();
Map.WatchTileLoading();                 // just before the move
Map.NavigateTo(latitude, longitude, radiusKm: 6);
Map.TilesLoaded += (_, _) => HideLoader();
```

`WatchTileLoading` always gets its answer: if the map does not move after all,
`TilesLoaded` comes three seconds later; without a tile layer it simply follows
the arrival. A failed tile counts as loaded. A new layer that is asked for no
tile at all (a map that is not on screen) gets its `TilesLoaded` after three
seconds. Removing the layer raises nothing.

## Beyond the control: derive the handler

An app that needs more than the control offers (shapes, its own overlays, its
own delegate callbacks) derives the handler and registers it for its own control
instead of calling `UseMobileConceptMaps`.

```csharp
// iOS
public class MyMapHandler : MapKitMapHandler<MyMap>
{
    // MapKit has a single delegate: derive MapKitMapDelegate and call the base
    // of every method it implements, so regions, pins, tiles and MapReady keep
    // working. For OverlayRenderer, handle your own overlays and call the base
    // for the others.
    protected override MKMapViewDelegate CreateMapDelegate() => new MyDelegate(this);
}
```

```csharp
// Android
public class MyMapHandler : GoogleMapHandler<MyMap>
{
    protected override void OnMapReady(GoogleMap map) { /* overlays, … */ }
    protected override void OnCameraIdle(GoogleMap map) { /* … */ }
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

## Not in the package

Shapes (polylines, polygons, circles), callouts and map styling: derive the
handler for those. Several tile layers at once: the control carries one.
