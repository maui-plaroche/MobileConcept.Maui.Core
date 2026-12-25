namespace MobileConcept.Core.Maps;

/// <summary>Façon dont la caméra rejoint une destination demandée par
/// <see cref="NativeMapView.NavigateTo"/>, quand le déplacement est animé.</summary>
public enum MapNavigationStyle
{
    /// <summary>Déplacement animé standard de la carte native (défaut).</summary>
    Direct,

    /// <summary>
    /// Survol : si la destination est loin, la caméra recule sur un cadre qui
    /// contient le départ et l'arrivée, puis redescend sur l'arrivée. Une
    /// destination proche est rejointe directement. La zone survolée pendant
    /// le recul n'est pas signalée par <see cref="NativeMapView.RegionChanged"/>.
    /// </summary>
    FlyOver,
}
