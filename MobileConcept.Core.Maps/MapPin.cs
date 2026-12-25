namespace MobileConcept.Core.Maps;

/// <summary>
/// Un pin de la carte : une clé stable et une position. La lib n'en sait pas
/// plus. Une app en dérive pour porter ce que son dessin affiche (libellé, prix,
/// catégorie…) :
/// <code>
/// public sealed record StationPin(int StationId, double Latitude, double Longitude, string? Price)
///     : MapPin(StationId.ToString(), Latitude, Longitude);
/// </code>
/// C'est un record : deux pins de même <see cref="Id"/> mais de contenu
/// différent sont différents, et la carte redessine alors le pin. Un pin
/// identique à celui déjà affiché reste en place, sans animation.
/// </summary>
/// <param name="Id">Clé stable du pin, unique dans la liste passée à
/// <see cref="NativeMapView.SetPins"/>.</param>
/// <param name="Latitude">Latitude, en degrés.</param>
/// <param name="Longitude">Longitude, en degrés.</param>
public record MapPin(string Id, double Latitude, double Longitude)
{
    /// <summary>Nom lu par les technologies d'assistance.</summary>
    public string? Title { get; init; }

    /// <summary>Complément lu par les technologies d'assistance.</summary>
    public string? Subtitle { get; init; }

    /// <summary>Pin mis en avant : affiché au-dessus des autres.</summary>
    public bool IsHighlighted { get; init; }
}
