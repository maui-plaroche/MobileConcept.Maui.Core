#if ANDROID
using Android.Gms.Maps;
using Android.Gms.Maps.Model;
using Microsoft.Maui.Handlers;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Handler Android de base d'une <see cref="NativeMapView"/> : crée la
/// <see cref="MapView"/> Google Maps, pilote son cycle de vie (elle vit hors
/// fragment), attend la carte, applique la région demandée (y compris celle
/// émise avant que la carte soit prête) et signale la zone visible. Une app en
/// dérive pour son propre contrôle et ajoute son dessin (marqueurs, calques)
/// dans <see cref="OnMapReady"/> et <see cref="OnCameraIdle"/>.
/// </summary>
/// <typeparam name="TMap">Le contrôle MAUI de l'app.</typeparam>
public class GoogleMapHandler<TMap> : ViewHandler<TMap, MapView>
    where TMap : NativeMapView
{
    private const double KmPerDegree = 111.0;
    private const double EarthCircumferenceKm = 40075.0;

    /// <summary>Largeur d'écran supposée, en dp, pour estimer un zoom tant que
    /// la vue n'a pas de taille.</summary>
    private const double AssumedWidthDp = 400.0;

    /// <summary>Correspondance des propriétés du contrôle ; à chaîner par une
    /// sous-classe qui en ajoute.</summary>
    public static readonly IPropertyMapper<TMap, GoogleMapHandler<TMap>> MapMapper =
        new PropertyMapper<TMap, GoogleMapHandler<TMap>>(ViewMapper);

    private bool _connected;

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
        VirtualView.NavigationRequested += OnNavigationRequested;
        platformView.GetMapAsync(new MapReadyCallback(HandleMapReady));
    }

    /// <inheritdoc />
    protected override void DisconnectHandler(MapView platformView)
    {
        _connected = false;
        VirtualView.NavigationRequested -= OnNavigationRequested;
        Map = null;
        platformView.OnPause();
        platformView.OnStop();
        platformView.OnDestroy();
        base.DisconnectHandler(platformView);
    }

    /// <summary>La carte est prête et cadrée sur la région demandée : moment de
    /// régler son interface, poser ses écouteurs et rejouer l'état de l'app.</summary>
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

        var dLat = region.RadiusKm / KmPerDegree;
        var dLon = region.RadiusKm / (KmPerDegree * Math.Max(0.2, Math.Cos(region.Latitude * Math.PI / 180)));
        var bounds = new LatLngBounds(
            new LatLng(region.Latitude - dLat, region.Longitude - dLon),
            new LatLng(region.Latitude + dLat, region.Longitude + dLon));

        var width = PlatformView.Width;
        var height = PlatformView.Height;
        // NewLatLngBounds sans dimensions lève une exception avant la première
        // mise en page : variante (largeur, hauteur), sinon centre + zoom estimé.
        var update = width > 0 && height > 0
            ? CameraUpdateFactory.NewLatLngBounds(bounds, width, height, 0)
            : CameraUpdateFactory.NewLatLngZoom(new LatLng(region.Latitude, region.Longitude), EstimateZoom(region));

        if (animated) map.AnimateCamera(update);
        else map.MoveCamera(update);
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

    private void HandleMapReady(GoogleMap map)
    {
        // Carte arrivée après la déconnexion du handler : plus personne à servir.
        if (!_connected || ((IElementHandler)this).VirtualView is not TMap view) return;

        Map = map;
        map.SetOnCameraIdleListener(new CameraIdleListener(HandleCameraIdle));

        // Rejoue la navigation émise avant que la carte soit prête, sinon la région initiale.
        if ((view.PendingRegion ?? view.InitialRegion) is { } region)
            ApplyRegion(region, animated: false);

        OnMapReady(map);
    }

    private void HandleCameraIdle()
    {
        if (Map is not { } map || ((IElementHandler)this).VirtualView is not TMap view) return;

        var visible = map.Projection.VisibleRegion.LatLngBounds;
        view.SendRegionChanged(new MapBounds(
            visible.Southwest.Latitude, visible.Northeast.Latitude,
            visible.Southwest.Longitude, visible.Northeast.Longitude));

        OnCameraIdle(map);
    }

    private void OnNavigationRequested(object? sender, MapNavigationRequest request) =>
        MainThread.BeginInvokeOnMainThread(() => ApplyRegion(request.Region, request.Animated));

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
#endif
