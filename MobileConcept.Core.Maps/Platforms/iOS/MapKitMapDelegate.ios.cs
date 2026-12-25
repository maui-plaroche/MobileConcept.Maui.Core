#if IOS
using MapKit;

namespace MobileConcept.Core.Maps;

/// <summary>Ce que le délégué attend du handler qui l'a créé.</summary>
internal interface IMapKitMapHost
{
    /// <summary>Pins de la carte ; null quand le handler est déconnecté.</summary>
    MapKitPinLayer? PinLayer { get; }

    /// <summary>false pendant le recul d'un survol : la zone intermédiaire ne
    /// doit pas être signalée.</summary>
    bool ShouldReportRegion();

    /// <summary>La zone visible vient d'être signalée à la carte MAUI.</summary>
    void OnRegionReported();

    /// <summary>La carte vient de terminer un rendu.</summary>
    void OnMapRendered();
}

/// <summary>
/// Délégué MapKit de base : signale la zone visible à la carte MAUI, sert les
/// pins (vues, animations d'arrivée, sélection), rend le calque de tuiles et
/// signale la carte prête. Une carte MapKit n'a qu'un
/// délégué ; une app qui a besoin d'autres rappels (rendu de calques…) dérive
/// donc de cette classe et la fournit par
/// <see cref="MapKitMapHandler{TMap}.CreateMapDelegate"/>. Une sous-classe qui
/// redéfinit une méthode ci-dessous doit appeler la base.
/// </summary>
public class MapKitMapDelegate : MKMapViewDelegate
{
    private readonly IViewHandler _handler;

    /// <summary>Crée le délégué du handler donné.</summary>
    public MapKitMapDelegate(IViewHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handler = handler;
    }

    /// <summary>La carte MAUI du handler, ou null s'il est déconnecté.</summary>
    protected NativeMapView? VirtualView => _handler.VirtualView as NativeMapView;

    private IMapKitMapHost? Host => _handler as IMapKitMapHost;

    /// <summary>Tout changement de région, geste ou déplacement programmé, est
    /// signalé : c'est à l'app de filtrer les doublons si elle en a besoin.</summary>
    public override void RegionChanged(MKMapView mapView, bool animated)
    {
        if (Host is { } host && !host.ShouldReportRegion()) return;
        VirtualView?.SendRegionChanged(BoundsOf(mapView));
        Host?.OnRegionReported();
    }

    /// <summary>Zone visible de la carte, en degrés.</summary>
    internal static MapBounds BoundsOf(MKMapView mapView)
    {
        var r = mapView.Region;
        return new MapBounds(
            r.Center.Latitude - r.Span.LatitudeDelta / 2,
            r.Center.Latitude + r.Span.LatitudeDelta / 2,
            r.Center.Longitude - r.Span.LongitudeDelta / 2,
            r.Center.Longitude + r.Span.LongitudeDelta / 2);
    }

    /// <summary>Vue d'un pin ; null (vue par défaut de MapKit) pour toute autre
    /// annotation.</summary>
    public override MKAnnotationView GetViewForAnnotation(MKMapView mapView, IMKAnnotation annotation) =>
        Host?.PinLayer?.GetView(mapView, annotation)!;

    /// <summary>Animations d'arrivée des pins et halo de la position.</summary>
    public override void DidAddAnnotationViews(MKMapView mapView, MKAnnotationView[] views) =>
        Host?.PinLayer?.OnViewsAdded(views);

    /// <summary>Pin touché : signalé à la carte MAUI.</summary>
    public override void DidSelectAnnotationView(MKMapView mapView, MKAnnotationView view) =>
        Host?.PinLayer?.OnViewSelected(mapView, view);

    /// <summary>Rendu d'un calque : les tuiles de
    /// <see cref="NativeMapView.TileLayer"/>, avec leur opacité. Une sous-classe
    /// qui ajoute ses propres calques redéfinit cette méthode pour les siens et
    /// appelle la base pour les autres.</summary>
    public override MKOverlayRenderer OverlayRenderer(MKMapView mapView, IMKOverlay overlay) => overlay switch
    {
        MapKitTileOverlay tiles => new MKTileOverlayRenderer(tiles)
        {
            Alpha = (nfloat)Math.Clamp(tiles.Layer.Opacity, 0, 1),
        },
        MKTileOverlay tiles => new MKTileOverlayRenderer(tiles),
        _ => new MKOverlayRenderer(overlay),
    };

    /// <summary>Fin d'un rendu de la carte : le premier la déclare prête
    /// (<see cref="NativeMapView.MapReady"/>).</summary>
    public override void DidFinishRenderingMap(MKMapView mapView, bool fullyRendered) =>
        Host?.OnMapRendered();
}
#endif
