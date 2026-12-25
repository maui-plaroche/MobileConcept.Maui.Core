#if ANDROID
using Android.Animation;
using Android.Gms.Maps;
using Android.Gms.Maps.Model;
using Android.Graphics.Drawables;
using Android.Views.Animations;
using Android.Widget;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using AView = Android.Views.View;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Handler Android d'une <see cref="NativeMapView"/> : crée la
/// <see cref="MapView"/> Google Maps, pilote son cycle de vie (elle vit hors
/// fragment), attend la carte, applique la région demandée (y compris celle
/// émise avant que la carte soit prête), signale la zone visible et les
/// touchers, affiche les pins et le calque de tuiles. Utilisable tel quel
/// (<see cref="MapsAppBuilderExtensions.UseMobileConceptMaps"/>) ; une app en
/// dérive seulement pour ajouter ce que la carte ne sait pas faire (calques…),
/// dans <see cref="OnMapReady"/> et <see cref="OnCameraIdle"/>.
/// </summary>
/// <typeparam name="TMap">Le contrôle MAUI.</typeparam>
public class GoogleMapHandler<TMap> : ViewHandler<TMap, MapView>
    where TMap : NativeMapView
{
    private const double KmPerDegree = 111.0;
    private const double EarthCircumferenceKm = 40075.0;

    /// <summary>Largeur d'écran supposée, en dp, pour estimer un zoom tant que
    /// la vue n'a pas de taille.</summary>
    private const double AssumedWidthDp = 400.0;

    /// <summary>Écart au-delà duquel une destination est « loin », en degrés.</summary>
    private const double FlyOverThresholdDegrees = 0.5;

    private const int FlyOverZoomOutMs = 600;
    private const int FlyOverZoomInMs = 500;

    /// <summary>Le calque de tuiles passe sous les formes posées sur la carte
    /// (halo de la position à 0,5, formes d'une app à 0 par défaut).</summary>
    private const float TileLayerZIndex = -1f;

    /// <summary>Correspondance des propriétés du contrôle ; à chaîner par une
    /// sous-classe qui en ajoute.</summary>
    public static readonly IPropertyMapper<TMap, GoogleMapHandler<TMap>> MapMapper =
        new PropertyMapper<TMap, GoogleMapHandler<TMap>>(ViewMapper)
        {
            [nameof(NativeMapView.ShowsUserLocation)] = static (handler, _) => handler.UpdateUserLocation(),
            [nameof(NativeMapView.TileLayer)] = static (handler, _) => handler.UpdateTileLayer(),
        };

    private bool _connected;
    private GoogleMapPinLayer? _pinLayer;
    private int _navigation;
    private bool _flyingOver;
    private MapTileLoadWatcher? _tileWatcher;
    private GoogleMapTileProvider? _tileProvider;
    private TileOverlay? _tileOverlay;

    /// <summary>Crée le handler avec la correspondance par défaut.</summary>
    public GoogleMapHandler() : base(MapMapper) { }

    /// <summary>Crée le handler avec une correspondance étendue (chaînée à
    /// <see cref="MapMapper"/>).</summary>
    protected GoogleMapHandler(IPropertyMapper mapper) : base(mapper) { }

    /// <summary>La carte Google. null tant qu'elle n'est pas prête, et après la
    /// déconnexion du handler.</summary>
    protected GoogleMap? Map { get; private set; }

    /// <summary>Options de création de la carte. À redéfinir pour changer le
    /// type de carte, le mode allégé…</summary>
    protected virtual GoogleMapOptions CreateMapOptions() =>
        new GoogleMapOptions().InvokeMapType(GoogleMap.MapTypeNormal);

    /// <inheritdoc />
    protected override MapView CreatePlatformView()
    {
        var mapView = new MapView(Context, CreateMapOptions());
        // MapView hors fragment : son cycle de vie est piloté à la main.
        mapView.OnCreate(null);
        mapView.OnResume();
        return mapView;
    }

    /// <inheritdoc />
    protected override void ConnectHandler(MapView platformView)
    {
        base.ConnectHandler(platformView);
        _connected = true;
        _pinLayer = new GoogleMapPinLayer(VirtualView, platformView, MauiContext!);
        _pinLayer.Attach();
        _tileWatcher = new MapTileLoadWatcher(MainThread.BeginInvokeOnMainThread, OnTilesLoaded);
        VirtualView.NavigationRequested += OnNavigationRequested;
        VirtualView.TileLoadingWatchRequested += OnTileLoadingWatchRequested;
        platformView.GetMapAsync(new MapReadyCallback(HandleMapReady));
    }

    /// <inheritdoc />
    protected override void DisconnectHandler(MapView platformView)
    {
        _connected = false;
        _navigation++;
        _flyingOver = false;
        VirtualView.NavigationRequested -= OnNavigationRequested;
        VirtualView.TileLoadingWatchRequested -= OnTileLoadingWatchRequested;
        _pinLayer?.Detach();
        _pinLayer = null;
        RemoveTileOverlay();
        _tileWatcher?.Cancel();
        _tileWatcher = null;
        VirtualView.SendMapReady(false);
        Map = null;
        platformView.OnPause();
        platformView.OnStop();
        platformView.OnDestroy();
        base.DisconnectHandler(platformView);
    }

    /// <summary>Règle l'interface de la carte dès qu'elle est prête. Par défaut
    /// une carte nue : ni boussole, ni barre d'outils, ni boutons de zoom, ni
    /// bouton de position ; à l'app de poser ses propres commandes.</summary>
    protected virtual void ConfigureMap(GoogleMap map)
    {
        map.UiSettings.CompassEnabled = false;
        map.UiSettings.MapToolbarEnabled = false;
        map.UiSettings.ZoomControlsEnabled = false;
        map.UiSettings.MyLocationButtonEnabled = false;
    }

    /// <summary>La carte est prête, cadrée sur la région demandée, et ses pins
    /// en attente sont en cours de pose : moment d'ajouter ce qui est propre à
    /// l'app.</summary>
    protected virtual void OnMapReady(GoogleMap map) { }

    /// <summary>La caméra vient de se stabiliser ; la zone visible a déjà été
    /// signalée au contrôle.</summary>
    protected virtual void OnCameraIdle(GoogleMap map) { }

    /// <summary>Cadre la carte sur <paramref name="region"/>. Sans effet tant
    /// que la carte n'est pas prête : la région en attente est rejouée à ce
    /// moment-là.</summary>
    protected virtual void ApplyRegion(MapRegion region, bool animated)
    {
        if (Map is not { } map) return;

        var update = CreateRegionUpdate(region);
        if (animated) map.AnimateCamera(update);
        else map.MoveCamera(update);
    }

    /// <summary>Rejoint la destination demandée, selon
    /// <see cref="NativeMapView.NavigationStyle"/>.</summary>
    protected virtual void Navigate(MapNavigationRequest request)
    {
        var token = ++_navigation;
        _flyingOver = false;
        if (Map is not { } map) return;   // carte pas prête : la région en attente sera rejouée

        var region = request.Region;
        var flyOver = request.Animated
                      && VirtualView.NavigationStyle == MapNavigationStyle.FlyOver
                      && !AndroidMotion.IsReduced(Context);
        if (!flyOver)
        {
            ApplyRegion(region, request.Animated);
            return;
        }

        var current = map.CameraPosition.Target;
        var latDiff = Math.Abs(current.Latitude - region.Latitude);
        var lonDiff = Math.Abs(current.Longitude - region.Longitude);
        var arrival = new CameraCallback(onFinish: () =>
        {
            if (request.Ripple && token == _navigation && _connected) AddRipple();
        });

        if (latDiff <= FlyOverThresholdDegrees && lonDiff <= FlyOverThresholdDegrees)
        {
            // Destination proche : pas de recul.
            map.AnimateCamera(CreateRegionUpdate(region), FlyOverZoomInMs, arrival);
            return;
        }

        // Destination lointaine : recul sur un cadre qui contient le départ et
        // l'arrivée, puis descente sur l'arrivée.
        var midLat = (current.Latitude + region.Latitude) / 2;
        var midLon = (current.Longitude + region.Longitude) / 2;
        var outSpan = Math.Min(Math.Max(Math.Max(latDiff, lonDiff) * 1.4, 2.0), 120.0);
        // À 400 dp de large, un zoom z montre environ 562 / 2^z degrés de longitude.
        var outZoom = (float)Math.Max(2, Math.Round(9 - Math.Log2(outSpan)));

        _flyingOver = true;
        map.AnimateCamera(
            CameraUpdateFactory.NewLatLngZoom(new LatLng(midLat, midLon), outZoom),
            FlyOverZoomOutMs,
            new CameraCallback(
                onFinish: () =>
                {
                    // Remplacée par une navigation plus récente, ou handler déconnecté.
                    if (token != _navigation || Map is not { } ready) return;
                    _flyingOver = false;
                    ready.AnimateCamera(CreateRegionUpdate(region), FlyOverZoomInMs, arrival);
                },
                onCancel: () =>
                {
                    // Geste de l'utilisateur pendant le recul : la carte lui appartient.
                    if (token == _navigation) _flyingOver = false;
                }));
    }

    /// <summary>Affiche la position de l'utilisateur si l'app a déjà la
    /// permission de localisation précise. Ne demande rien.</summary>
    /// <returns>true si la position est affichée.</returns>
    protected bool TryEnableMyLocation()
    {
        if (Map is not { } map) return false;
        try
        {
            var granted = AndroidX.Core.Content.ContextCompat.CheckSelfPermission(
                Context, global::Android.Manifest.Permission.AccessFineLocation)
                == global::Android.Content.PM.Permission.Granted;
            if (granted) map.MyLocationEnabled = true;
            return granted;
        }
        catch
        {
            // La position n'est pas critique : la carte reste utilisable sans.
            return false;
        }
    }

    private void UpdateUserLocation()
    {
        if (Map is not { } map) return;   // rejoué quand la carte est prête

        if (VirtualView.ShowsUserLocation)
        {
            TryEnableMyLocation();
        }
        else
        {
            try { map.MyLocationEnabled = false; }
            catch { /* sans permission, la position n'était de toute façon pas affichée */ }
        }
        _pinLayer?.UpdateUserLocation();
    }

    private void HandleMapReady(GoogleMap map)
    {
        // Carte arrivée après la déconnexion du handler : plus personne à servir.
        if (!_connected || ((IElementHandler)this).VirtualView is not TMap view) return;

        Map = map;
        ConfigureMap(map);
        map.SetOnCameraIdleListener(new CameraIdleListener(HandleCameraIdle));

        // Rejoue la navigation émise avant que la carte soit prête, sinon la région initiale.
        if ((view.PendingRegion ?? view.InitialRegion) is { } region)
            ApplyRegion(region, animated: false);

        UpdateUserLocation();
        // Puis les pins émis avant que la carte soit prête.
        _pinLayer?.OnMapReady(map);

        map.SetOnMapClickListener(new MapClickListener(HandleMapClick));
        // Attente demandée avant que la carte soit prête : elle suit la région rejouée ci-dessus.
        if (view.IsWatchingTileLoading) _tileWatcher?.WatchNavigation();
        UpdateTileLayer();

        OnMapReady(map);
        view.SendMapReady(true);
    }

    private void HandleCameraIdle()
    {
        if (Map is not { } map || ((IElementHandler)this).VirtualView is not TMap view) return;
        // Recul d'un survol : la zone intermédiaire n'est pas signalée.
        if (_flyingOver) return;

        var visible = map.Projection.VisibleRegion.LatLngBounds;
        view.SendRegionChanged(new MapBounds(
            visible.Southwest.Latitude, visible.Northeast.Latitude,
            visible.Southwest.Longitude, visible.Northeast.Longitude));
        _tileWatcher?.OnRegionChanged();

        _pinLayer?.OnCameraIdle(map);
        OnCameraIdle(map);
    }

    private void OnNavigationRequested(object? sender, MapNavigationRequest request) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            // Demande arrivée après la déconnexion : plus de carte à déplacer.
            if (!_connected) return;
            Navigate(request);
        });

    private CameraUpdate CreateRegionUpdate(MapRegion region)
    {
        var dLat = region.RadiusKm / KmPerDegree;
        var dLon = region.RadiusKm / (KmPerDegree * Math.Max(0.2, Math.Cos(region.Latitude * Math.PI / 180)));
        var bounds = new LatLngBounds(
            new LatLng(region.Latitude - dLat, region.Longitude - dLon),
            new LatLng(region.Latitude + dLat, region.Longitude + dLon));

        var width = PlatformView.Width;
        var height = PlatformView.Height;
        // NewLatLngBounds sans dimensions lève une exception avant la première
        // mise en page : variante (largeur, hauteur), sinon centre + zoom estimé.
        return width > 0 && height > 0
            ? CameraUpdateFactory.NewLatLngBounds(bounds, width, height, 0)
            : CameraUpdateFactory.NewLatLngZoom(new LatLng(region.Latitude, region.Longitude), EstimateZoom(region));
    }

    /// <summary>Onde au centre de la carte (= la destination) : un disque qui
    /// s'étend et s'efface en 0,75 s.</summary>
    private void AddRipple()
    {
        if (VirtualView.NavigationRippleColor is not { } color) return;

        var parent = PlatformView;
        var density = parent.Context?.Resources?.DisplayMetrics?.Density ?? 1f;
        var size = (int)(36 * density);
        var tint = color.ToPlatform();

        var background = new GradientDrawable();
        background.SetShape(ShapeType.Oval);
        background.SetColor(global::Android.Graphics.Color.Argb(71, tint.R, tint.G, tint.B));
        background.SetStroke((int)(2 * density), global::Android.Graphics.Color.Argb(191, tint.R, tint.G, tint.B));
        var ripple = new AView(parent.Context) { Background = background };

        parent.AddView(ripple, new FrameLayout.LayoutParams(size, size)
        {
            LeftMargin = parent.Width / 2 - size / 2,
            TopMargin = parent.Height / 2 - size / 2,
        });

        var set = new AnimatorSet();
        set.PlayTogether(
            ObjectAnimator.OfFloat(ripple, "scaleX", 1f, 4.5f)!,
            ObjectAnimator.OfFloat(ripple, "scaleY", 1f, 4.5f)!,
            ObjectAnimator.OfFloat(ripple, "alpha", 1f, 0f)!);
        set.SetDuration(750);
        set.SetInterpolator(new DecelerateInterpolator());
        set.AnimationEnd += (_, _) => parent.RemoveView(ripple);
        set.Start();
    }

    // ── Calque de tuiles ───────────────────────────────────────────────────

    /// <summary>Pose, remplace ou retire le calque de
    /// <see cref="NativeMapView.TileLayer"/>.</summary>
    private void UpdateTileLayer()
    {
        // Carte pas prête : rejoué quand elle l'est.
        if (Map is not { } map || _tileWatcher is not { } watcher) return;

        var layer = VirtualView.TileLayer;
        if (ReferenceEquals(layer, _tileProvider?.Layer)) return;

        RemoveTileOverlay();
        watcher.OnLayerChanged(layer is not null);
        if (layer is null) return;

        _tileProvider = new GoogleMapTileProvider(layer, watcher);
        _tileOverlay = map.AddTileOverlay(new TileOverlayOptions()
            .InvokeTileProvider(_tileProvider)
            .InvokeTransparency((float)(1 - Math.Clamp(layer.Opacity, 0, 1)))
            .InvokeZIndex(TileLayerZIndex));
    }

    private void RemoveTileOverlay()
    {
        _tileProvider?.Release();
        _tileProvider = null;
        _tileOverlay?.Remove();
        _tileOverlay = null;
    }

    private void OnTileLoadingWatchRequested(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            // Carte pas prête : l'attente est reprise quand elle l'est.
            if (Map is null) return;
            _tileWatcher?.WatchNavigation();
        });

    private void OnTilesLoaded()
    {
        if (((IElementHandler)this).VirtualView is TMap view) view.SendTilesLoaded();
    }

    private void HandleMapClick(LatLng point)
    {
        if (((IElementHandler)this).VirtualView is TMap view)
            view.SendMapTapped(new MapCoordinate(point.Latitude, point.Longitude));
    }

    /// <summary>Zoom auquel un cercle de rayon donné tient dans une largeur
    /// d'écran typique, à la latitude de la région.</summary>
    private static float EstimateZoom(MapRegion region)
    {
        var cos = Math.Max(0.2, Math.Cos(region.Latitude * Math.PI / 180));
        var tiles = AssumedWidthDp * EarthCircumferenceKm * cos / (256 * 2 * Math.Max(0.01, region.RadiusKm));
        return (float)Math.Clamp(Math.Log2(tiles), 2, 20);
    }
}

// Les interfaces Java exigent un Java.Lang.Object. Ces classes sont hors du
// handler : un type imbriqué dans une classe générique est lui-même générique,
// et un Java.Lang.Object générique n'a pas de classe Java correspondante.

internal sealed class MapReadyCallback(Action<GoogleMap> onReady) : Java.Lang.Object, IOnMapReadyCallback
{
    public void OnMapReady(GoogleMap googleMap) => onReady(googleMap);
}

internal sealed class CameraIdleListener(Action onIdle) : Java.Lang.Object, GoogleMap.IOnCameraIdleListener
{
    public void OnCameraIdle() => onIdle();
}

internal sealed class MapClickListener(Action<LatLng> onClick) : Java.Lang.Object, GoogleMap.IOnMapClickListener
{
    public void OnMapClick(LatLng point) => onClick(point);
}

internal sealed class CameraCallback(Action onFinish, Action? onCancel = null)
    : Java.Lang.Object, GoogleMap.ICancelableCallback
{
    public void OnFinish() => onFinish();
    public void OnCancel() => onCancel?.Invoke();
}
#endif
