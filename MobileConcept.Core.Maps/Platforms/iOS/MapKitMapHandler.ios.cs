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
/// la connexion), signale la zone visible et affiche les pins. Utilisable tel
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
    /// <summary>Correspondance des propriétés du contrôle ; à chaîner par une
    /// sous-classe qui en ajoute.</summary>
    public static readonly IPropertyMapper<TMap, MapKitMapHandler<TMap>> MapMapper =
        new PropertyMapper<TMap, MapKitMapHandler<TMap>>(ViewMapper)
        {
            [nameof(NativeMapView.EdgeToEdge)] = static (handler, _) => handler.UpdateEdgeToEdge(),
            [nameof(NativeMapView.ShowsUserLocation)] = static (handler, view) =>
                handler.PlatformView.ShowsUserLocation = view.ShowsUserLocation,
        };

    private MKMapViewDelegate? _delegate;
    private MapKitPinLayer? _pinLayer;

    /// <summary>Crée le handler avec la correspondance par défaut.</summary>
    public MapKitMapHandler() : base(MapMapper) { }

    /// <summary>Crée le handler avec une correspondance étendue (chaînée à
    /// <see cref="MapMapper"/>).</summary>
    protected MapKitMapHandler(IPropertyMapper mapper) : base(mapper) { }

    MapKitPinLayer? IMapKitMapHost.PinLayer => _pinLayer;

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

        VirtualView.NavigationRequested += OnNavigationRequested;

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
        _pinLayer?.Detach();
        _pinLayer = null;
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

    private void OnNavigationRequested(object? sender, MapNavigationRequest request) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            // Demande arrivée après la déconnexion : plus de carte à déplacer.
            if (_delegate is null) return;
            ApplyRegion(request.Region, request.Animated);
        });

    private void UpdateEdgeToEdge()
    {
        if (PlatformView is EdgeToEdgeMapView map)
            map.HidesScrollEdgeEffect = VirtualView.EdgeToEdge;
    }
}
#endif
