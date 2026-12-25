using System.Globalization;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Calque de tuiles posé au-dessus du fond de carte par
/// <see cref="NativeMapView.TileLayer"/> : des images carrées rangées par zoom,
/// colonne et ligne (schéma XYZ, celui d'OpenStreetMap). Par défaut chaque
/// tuile est téléchargée à l'adresse <see cref="UrlTemplate"/> ; une app qui
/// produit ses tuiles autrement (cache local, dessin…) dérive de la classe et
/// redéfinit <see cref="LoadTileAsync"/>.
/// <para>
/// Un calque ne change pas une fois posé. Pour afficher d'autres tuiles (autre
/// adresse, autre année…), affecter un nouveau calque à la carte.
/// </para>
/// </summary>
public class MapTileLayer
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    /// <summary>Crée un calque téléchargé à l'adresse donnée.</summary>
    /// <param name="urlTemplate">Adresse d'une tuile, où <c>{z}</c>, <c>{x}</c> et
    /// <c>{y}</c> sont remplacés par le zoom, la colonne et la ligne, par
    /// exemple <c>https://example.com/tiles/{z}/{x}/{y}.png</c>.</param>
    public MapTileLayer(string urlTemplate)
    {
        ArgumentException.ThrowIfNullOrEmpty(urlTemplate);
        UrlTemplate = urlTemplate;
    }

    /// <summary>Crée un calque sans adresse, pour une classe dérivée qui
    /// redéfinit <see cref="LoadTileAsync"/>.</summary>
    protected MapTileLayer() { }

    /// <summary>Adresse d'une tuile, avec ses jalons <c>{z}</c>, <c>{x}</c> et
    /// <c>{y}</c> ; null pour un calque qui produit ses tuiles lui-même.</summary>
    public string? UrlTemplate { get; }

    /// <summary>En-têtes ajoutés à chaque téléchargement, par exemple un jeton
    /// d'accès. Appelé à chaque tuile, hors du thread principal : un jeton
    /// renouvelé entre-temps est donc pris en compte sans reposer le calque.
    /// null (défaut) : aucun en-tête.</summary>
    public Func<IReadOnlyDictionary<string, string>?>? RequestHeaders { get; init; }

    /// <summary>Côté d'une tuile, en pixels. 256 par défaut.</summary>
    public int TileSize { get; init; } = 256;

    /// <summary>Opacité du calque, de 0 (invisible) à 1 (défaut, opaque là où
    /// les tuiles le sont).</summary>
    public double Opacity { get; init; } = 1.0;

    /// <summary>
    /// Fournit l'image d'une tuile (PNG, JPEG…), ou null s'il n'y en a pas à cet
    /// endroit. Appelé hors du thread principal, plusieurs tuiles à la fois. Une
    /// exception est traitée comme une tuile absente.
    /// </summary>
    /// <param name="x">Colonne de la tuile, 0 à l'ouest.</param>
    /// <param name="y">Ligne de la tuile, 0 au nord.</param>
    /// <param name="zoom">Niveau de zoom : 0 pour le monde en une tuile.</param>
    /// <param name="cancellationToken">Annulé quand le calque est retiré de la carte.</param>
    public virtual async Task<byte[]?> LoadTileAsync(int x, int y, int zoom, CancellationToken cancellationToken)
    {
        if (UrlTemplate is null) return null;

        var url = UrlTemplate
            .Replace("{z}", zoom.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{x}", x.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{y}", y.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (RequestHeaders?.Invoke() is { } headers)
        {
            foreach (var (name, value) in headers)
                request.Headers.TryAddWithoutValidation(name, value);
        }

        using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;

        var data = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return data.Length == 0 ? null : data;
    }
}
