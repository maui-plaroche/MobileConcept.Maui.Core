#if IOS
using MapKit;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Délégué MapKit de base : signale la zone visible à la carte MAUI. Une carte
/// MapKit n'a qu'un délégué ; une app qui a besoin d'autres rappels (vues
/// d'annotation, rendu de calques…) dérive donc de cette classe et la fournit
/// par <see cref="MapKitMapHandler{TMap}.CreateMapDelegate"/>.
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

    /// <summary>Tout changement de région, geste ou déplacement programmé, est
    /// signalé : c'est à l'app de filtrer les doublons si elle en a besoin.
    /// Une sous-classe qui redéfinit cette méthode doit appeler la base.</summary>
    public override void RegionChanged(MKMapView mapView, bool animated)
    {
        var r = mapView.Region;
        VirtualView?.SendRegionChanged(new MapBounds(
            r.Center.Latitude - r.Span.LatitudeDelta / 2,
            r.Center.Latitude + r.Span.LatitudeDelta / 2,
            r.Center.Longitude - r.Span.LongitudeDelta / 2,
            r.Center.Longitude + r.Span.LongitudeDelta / 2));
    }
}
#endif
