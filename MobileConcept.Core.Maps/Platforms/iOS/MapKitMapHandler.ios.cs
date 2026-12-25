#if IOS
using CoreGraphics;
using CoreLocation;
using MapKit;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Handler iOS d'une <see cref="NativeMapView"/> : crée la carte MapKit, lui
/// pose son délégué, applique la région demandée (y compris celle émise avant
/// la connexion), signale la zone visible et les touchers, affiche les pins et
/// le calque de tuiles. Utilisable tel
/// quel (<see cref="MapsAppBuilderExtensions.UseMobileConceptMaps"/>) ; une app
/// en dérive seulement pour ajouter ce que la carte ne sait pas faire :
/// <code>
/// public class MyMapHandler : MapKitMapHandler&lt;MyMap&gt;
/// {
///     protected override MKMapViewDelegate CreateMapDelegate() => new MyDelegate(this);
/// }
/// </code>
/// </summary>
/// <typeparam name="TMap">Le contrôle MAUI.</typeparam>
public class MapKitMapHandler<TMap> : ViewHandler<TMap, MKMapView>, IMapKitMapHost
    where TMap : NativeMapView
{
    /// <summary>Écart au-delà duquel une destination est « loin », en degrés.</summary>
    private const double FlyOverThresholdDegrees = 0.5;

    /// <summary>Durée laissée au recul avant de redescendre, en millisecondes.</summary>
    private const int FlyOverZoomOutMs = 620;

    /// <summary>Correspondance des propriétés du contrôle ; à chaîner par une
    /// sous-classe qui en ajoute.</summary>
    public static readonly IPropertyMapper<TMap, MapKitMapHandler<TMap>> MapMapper =
        new PropertyMapper<TMap, MapKitMapHandler<TMap>>(ViewMapper)
        {
            [nameof(NativeMapView.EdgeToEdge)] = static (handler, _) => handler.UpdateEdgeToEdge(),
            [nameof(NativeMapView.ShowsUserLocation)] = static (handler, view) =>
                handler.PlatformView.ShowsUserLocation = view.ShowsUserLocation,
            [nameof(NativeMapView.TileLayer)] = static (handler, _) => handler.UpdateTileLayer(),
        };

    private MKMapViewDelegate? _delegate;
    private MapKitPinLayer? _pinLayer;
    private int _navigation;
    private bool _flyingOver;
    private bool _regionSkipped;
    private MapTileLoadWatcher? _tileWatcher;
    private MapKitTileOverlay? _tileOverlay;
    private UITapGestureRecognizer? _tap;
    private bool _rendered;

    /// <summary>Crée le handler avec la correspondance par défaut.</summary>
    public MapKitMapHandler() : base(MapMapper) { }

    /// <summary>Crée le handler avec une correspondance étendue (chaînée à
    /// <see cref="MapMapper"/>).</summary>
    protected MapKitMapHandler(IPropertyMapper mapper) : base(mapper) { }

    MapKitPinLayer? IMapKitMapHost.PinLayer => _pinLayer;

    bool IMapKitMapHost.ShouldReportRegion()
    {
        if (!_flyingOver) return true;
        _regionSkipped = true;
        return false;
    }

    void IMapKitMapHost.OnRegionReported() => _tileWatcher?.OnRegionChanged();

    void IMapKitMapHost.OnMapRendered()
    {
        if (_rendered || ((IElementHandler)this).VirtualView is not TMap view) return;
        _rendered = true;

        // Les gestes de MapKit existent à coup sûr une fois la carte rendue.
        if (_tap is { } tap) RequireDoubleTapsToFail(PlatformView, tap);
        view.SendMapReady(true);
    }

    /// <summary>Crée la carte native, sans boussole. À redéfinir pour la régler
    /// autrement.</summary>
    protected virtual EdgeToEdgeMapView CreateMapView() => new() { ShowsCompass = false };

    /// <summary>Crée le délégué de la carte. À redéfinir pour fournir une
    /// sous-classe de <see cref="MapKitMapDelegate"/>.</summary>
    protected virtual MKMapViewDelegate CreateMapDelegate() => new MapKitMapDelegate(this);

    /// <inheritdoc />
    protected override MKMapView CreatePlatformView() => CreateMapView();

    /// <inheritdoc />
    protected override void ConnectHandler(MKMapView platformView)
    {
        base.ConnectHandler(platformView);

        _delegate = CreateMapDelegate();
        platformView.Delegate = _delegate;
        _pinLayer = new MapKitPinLayer(VirtualView, platformView);
        _tileWatcher = new MapTileLoadWatcher(MainThread.BeginInvokeOnMainThread, OnTilesLoaded);
        _tap = CreateTapRecognizer(platformView);
        platformView.AddGestureRecognizer(_tap);

        VirtualView.NavigationRequested += OnNavigationRequested;
        VirtualView.TileLoadingWatchRequested += OnTileLoadingWatchRequested;

        // Attente demandée avant la connexion : elle suit la région rejouée ci-dessous.
        if (VirtualView.IsWatchingTileLoading) _tileWatcher.WatchNavigation();

        // Rejoue la navigation émise avant la connexion, sinon la région initiale.
        if ((VirtualView.PendingRegion ?? VirtualView.InitialRegion) is { } region)
            ApplyRegion(region, animated: false);

        // Puis les pins émis avant la connexion.
        _pinLayer.Attach();
    }

    /// <inheritdoc />
    protected override void DisconnectHandler(MKMapView platformView)
    {
        VirtualView.NavigationRequested -= OnNavigationRequested;
        VirtualView.TileLoadingWatchRequested -= OnTileLoadingWatchRequested;
        _navigation++;
        _flyingOver = false;
        _pinLayer?.Detach();
        _pinLayer = null;
        RemoveTileOverlay();
        _tileWatcher?.Cancel();
        _tileWatcher = null;
        if (_tap is { } tap)
        {
            platformView.RemoveGestureRecognizer(tap);
            tap.Dispose();
            _tap = null;
        }
        _rendered = false;
        VirtualView.SendMapReady(false);
        platformView.Delegate = null!;
        _delegate?.Dispose();
        _delegate = null;
        base.DisconnectHandler(platformView);
    }

    /// <summary>Cadre la carte sur <paramref name="region"/>.</summary>
    protected virtual void ApplyRegion(MapRegion region, bool animated)
    {
        var meters = region.RadiusKm * 2000;
        PlatformView.SetRegion(MKCoordinateRegion.FromDistance(
            new CLLocationCoordinate2D(region.Latitude, region.Longitude), meters, meters), animated);
    }

    /// <summary>Rejoint la destination demandée, selon
    /// <see cref="NativeMapView.NavigationStyle"/>.</summary>
    protected virtual void Navigate(MapNavigationRequest request)
    {
        var token = ++_navigation;
        _flyingOver = false;

        var region = request.Region;
        var flyOver = request.Animated
                      && VirtualView.NavigationStyle == MapNavigationStyle.FlyOver
                      && !UIAccessibility.IsReduceMotionEnabled;
        if (!flyOver)
        {
            ApplyRegion(region, request.Animated);
            return;
        }

        var current = PlatformView.CenterCoordinate;
        var latDiff = Math.Abs(current.Latitude - region.Latitude);
        var lonDiff = Math.Abs(current.Longitude - region.Longitude);
        if (latDiff <= FlyOverThresholdDegrees && lonDiff <= FlyOverThresholdDegrees)
        {
            // Destination proche : pas de recul.
            ApplyRegion(region, animated: true);
            if (request.Ripple) AddRipple();
            return;
        }

        // Destination lointaine : recul sur un cadre qui contient le départ et
        // l'arrivée, puis descente sur l'arrivée.
        var midLat = (current.Latitude + region.Latitude) / 2;
        var midLon = (current.Longitude + region.Longitude) / 2;
        var outSpan = Math.Min(Math.Max(Math.Max(latDiff, lonDiff) * 1.4, 2.0), 120.0);
        // MapKit refuse une région qui déborde des pôles.
        var latSpan = Math.Max(1.0, Math.Min(outSpan, 2 * (85 - Math.Abs(midLat))));
        _flyingOver = true;
        PlatformView.SetRegion(
            new MKCoordinateRegion(
                new CLLocationCoordinate2D(midLat, midLon),
                new MKCoordinateSpan(latSpan, outSpan)),
            animated: true);

        _ = Task.Delay(FlyOverZoomOutMs).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() =>
        {
            // Remplacée par une navigation plus récente, ou handler déconnecté.
            if (token != _navigation || _delegate is null) return;

            // Lancer la descente interrompt le recul, et MapKit signale alors, dans
            // cet appel même, la zone où le recul s'est arrêté : le filtre reste
            // donc en place jusqu'au retour de l'appel.
            _regionSkipped = false;
            ApplyRegion(region, animated: true);
            _flyingOver = false;

            // Cas limite : descente appliquée sans animation. Son signal vient
            // d'être filtré avec celui du recul, il est rejoué ici.
            if (_regionSkipped && IsCenteredOn(region))
            {
                VirtualView.SendRegionChanged(MapKitMapDelegate.BoundsOf(PlatformView));
                _tileWatcher?.OnRegionChanged();
            }

            if (request.Ripple) AddRipple();
        }));
    }

    /// <summary>true si la carte est déjà cadrée sur le centre de
    /// <paramref name="region"/>, à un dixième de la zone visible près.</summary>
    private bool IsCenteredOn(MapRegion region)
    {
        var current = PlatformView.Region;
        return Math.Abs(current.Center.Latitude - region.Latitude) < current.Span.LatitudeDelta * 0.1
            && Math.Abs(current.Center.Longitude - region.Longitude) < current.Span.LongitudeDelta * 0.1;
    }

    private void OnNavigationRequested(object? sender, MapNavigationRequest request) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            // Demande arrivée après la déconnexion : plus de carte à déplacer.
            if (_delegate is null) return;
            Navigate(request);
        });

    /// <summary>Onde au centre de la carte (= la destination) : un disque qui
    /// s'étend et s'efface en 0,75 s.</summary>
    private void AddRipple()
    {
        if (VirtualView.NavigationRippleColor is not { } color) return;

        var map = PlatformView;
        var tint = color.ToPlatform();
        const float radius = 18f;
        var ripple = new UIView(new CGRect(map.Bounds.Width / 2 - radius, map.Bounds.Height / 2 - radius,
                                           radius * 2, radius * 2))
        {
            BackgroundColor = tint.ColorWithAlpha(0.28f),
            UserInteractionEnabled = false,
        };
        ripple.Layer.CornerRadius = radius;
        ripple.Layer.BorderColor = tint.ColorWithAlpha(0.75f).CGColor;
        ripple.Layer.BorderWidth = 2f;
        map.AddSubview(ripple);

        UIView.Animate(0.75, () =>
        {
            ripple.Transform = CGAffineTransform.MakeScale(4.5f, 4.5f);
            ripple.Alpha = 0f;
        }, ripple.RemoveFromSuperview);
    }

    private void UpdateEdgeToEdge()
    {
        if (PlatformView is EdgeToEdgeMapView map)
            map.HidesScrollEdgeEffect = VirtualView.EdgeToEdge;
    }

    // ── Calque de tuiles ───────────────────────────────────────────────────

    /// <summary>Pose, remplace ou retire le calque de
    /// <see cref="NativeMapView.TileLayer"/>.</summary>
    private void UpdateTileLayer()
    {
        if (_tileWatcher is not { } watcher) return;   // handler déconnecté

        var layer = VirtualView.TileLayer;
        if (ReferenceEquals(layer, _tileOverlay?.Layer)) return;

        RemoveTileOverlay();
        watcher.OnLayerChanged(layer is not null);
        if (layer is null) return;

        // Au-dessus des libellés du fond de carte, sous les pins.
        _tileOverlay = new MapKitTileOverlay(layer, watcher);
        PlatformView.AddOverlay(_tileOverlay, MKOverlayLevel.AboveLabels);
    }

    private void RemoveTileOverlay()
    {
        if (_tileOverlay is not { } overlay) return;
        overlay.Release();
        PlatformView.RemoveOverlay(overlay);
        _tileOverlay = null;
    }

    private void OnTileLoadingWatchRequested(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() => _tileWatcher?.WatchNavigation());

    private void OnTilesLoaded()
    {
        if (((IElementHandler)this).VirtualView is TMap view) view.SendTilesLoaded();
    }

    // ── Toucher de la carte ────────────────────────────────────────────────

    private UITapGestureRecognizer CreateTapRecognizer(MKMapView map)
    {
        var tap = new UITapGestureRecognizer(OnTapped)
        {
            CancelsTouchesInView = false,
            // Les gestes de la carte continuent de vivre à côté de celui-ci.
            ShouldRecognizeSimultaneously = static (_, _) => true,
            // Un toucher sur un pin, ou sur la position, appartient à sa vue.
            ShouldReceiveTouch = static (recognizer, touch) => !IsOnAnnotation(touch.View, recognizer.View),
        };
        RequireDoubleTapsToFail(map, tap);
        return tap;
    }

    private void OnTapped(UITapGestureRecognizer recognizer)
    {
        if (recognizer.State != UIGestureRecognizerState.Ended) return;
        if (((IElementHandler)this).VirtualView is not TMap view) return;

        var map = PlatformView;
        var coordinate = map.ConvertPoint(recognizer.LocationInView(map), map);
        view.SendMapTapped(new MapCoordinate(coordinate.Latitude, coordinate.Longitude));
    }

    private static bool IsOnAnnotation(UIView? touched, UIView? map)
    {
        for (var view = touched; view is not null && !ReferenceEquals(view, map); view = view.Superview)
        {
            if (view is MKAnnotationView) return true;
        }
        return false;
    }

    /// <summary>Un double toucher zoome la carte : le toucher simple attend
    /// donc que les doubles touchers de MapKit aient échoué, comme sur Android.</summary>
    private static void RequireDoubleTapsToFail(UIView view, UITapGestureRecognizer tap)
    {
        foreach (var recognizer in view.GestureRecognizers ?? [])
        {
            if (recognizer is UITapGestureRecognizer { NumberOfTapsRequired: 2, NumberOfTouchesRequired: 1 } doubleTap
                && !ReferenceEquals(doubleTap, tap))
            {
                tap.RequireGestureRecognizerToFail(doubleTap);
            }
        }

        foreach (var child in view.Subviews)
            RequireDoubleTapsToFail(child, tap);
    }
}
#endif
