#if ANDROID
using Android.Gms.Maps.Model;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Fournisseur de tuiles Google Maps d'un <see cref="MapTileLayer"/> : demande
/// chaque tuile au calque de l'app et compte les chargements en cours pour
/// <see cref="NativeMapView.TilesLoaded"/>. Hors du handler : un
/// <c>Java.Lang.Object</c> ne peut pas être imbriqué dans une classe générique.
/// </summary>
internal sealed class GoogleMapTileProvider(MapTileLayer layer, MapTileLoadWatcher watcher)
    : Java.Lang.Object, ITileProvider
{
    private readonly CancellationTokenSource _removed = new();

    /// <summary>Le calque de l'app que ce fournisseur sert.</summary>
    public MapTileLayer Layer => layer;

    /// <summary>Le calque quitte la carte : ses chargements en cours sont abandonnés.</summary>
    public void Release() => _removed.Cancel();

    /// <summary>Appelé par Google Maps sur ses propres threads de chargement :
    /// y attendre la tuile ne bloque rien d'autre.</summary>
    public Tile? GetTile(int x, int y, int zoom)
    {
        var token = watcher.TileStarted();
        try
        {
            var data = layer.LoadTileAsync(x, y, zoom, _removed.Token).GetAwaiter().GetResult();
            return data is { Length: > 0 }
                ? new Tile(layer.TileSize, layer.TileSize, data)
                : TileProvider.NoTile;
        }
        catch
        {
            // Réseau coupé, calque retiré, erreur du calque de l'app : pas de
            // tuile à cet endroit, la carte reste utilisable.
            return TileProvider.NoTile;
        }
        finally
        {
            watcher.TileFinished(token);
        }
    }
}
#endif
