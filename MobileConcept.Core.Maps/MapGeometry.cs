namespace MobileConcept.Core.Maps;

/// <summary>Région à afficher : un centre et un rayon. Le rayon est la
/// demi-largeur de la zone qui doit tenir à l'écran, en kilomètres.</summary>
public readonly record struct MapRegion(double Latitude, double Longitude, double RadiusKm);

/// <summary>Un point de la carte, en degrés.</summary>
public readonly record struct MapCoordinate(double Latitude, double Longitude);

/// <summary>Zone réellement visible à l'écran, en degrés.</summary>
public sealed record MapBounds(double LatMin, double LatMax, double LonMin, double LonMax)
{
    /// <summary>Latitude du centre de la zone.</summary>
    public double CenterLat => (LatMin + LatMax) / 2;

    /// <summary>Longitude du centre de la zone.</summary>
    public double CenterLon => (LonMin + LonMax) / 2;

    /// <summary>Hauteur de la zone, en degrés de latitude.</summary>
    public double LatSpan => LatMax - LatMin;

    /// <summary>Largeur de la zone, en degrés de longitude.</summary>
    public double LonSpan => LonMax - LonMin;
}

/// <summary>Demande de déplacement de la carte émise par
/// <see cref="NativeMapView.NavigateTo"/>.</summary>
/// <param name="Region">Région à cadrer.</param>
/// <param name="Animated">true si le déplacement est animé.</param>
/// <param name="Ripple">true si l'arrivée peut être marquée d'une onde.</param>
public sealed record MapNavigationRequest(MapRegion Region, bool Animated, bool Ripple = true);
