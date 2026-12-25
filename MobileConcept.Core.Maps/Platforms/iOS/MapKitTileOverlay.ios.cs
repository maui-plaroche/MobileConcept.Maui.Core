#if IOS
using CoreGraphics;
using Foundation;
using MapKit;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Calque MapKit d'un <see cref="MapTileLayer"/> : demande chaque tuile au
/// calque de l'app et compte les chargements en cours pour
/// <see cref="NativeMapView.TilesLoaded"/>.
/// </summary>
internal sealed class MapKitTileOverlay : MKTileOverlay
{
    private static readonly NSString ErrorDomain = new("MobileConcept.Core.Maps");

    private readonly MapTileLoadWatcher _watcher;
    private readonly CancellationTokenSource _removed = new();

    public MapKitTileOverlay(MapTileLayer layer, MapTileLoadWatcher watcher)
        : base(layer.UrlTemplate ?? string.Empty)
    {
        Layer = layer;
        _watcher = watcher;
        TileSize = new CGSize(layer.TileSize, layer.TileSize);
        CanReplaceMapContent = false;
    }

    /// <summary>Le calque de l'app que ce calque MapKit affiche.</summary>
    public MapTileLayer Layer { get; }

    /// <summary>Le calque quitte la carte : ses chargements en cours sont abandonnés.</summary>
    public void Release() => _removed.Cancel();

    public override void LoadTileAtPath(MKTileOverlayPath path, MKTileOverlayLoadTileCompletionHandler result)
    {
        var token = _watcher.TileStarted();
        // Jamais sur le thread appelant : le calque de l'app peut travailler
        // avant son premier point d'attente.
        _ = Task.Run(() => LoadAsync((int)path.X, (int)path.Y, (int)path.Z, result, token));
    }

    private async Task LoadAsync(int x, int y, int zoom, MKTileOverlayLoadTileCompletionHandler result, int token)
    {
        byte[]? data = null;
        try
        {
            data = await Layer.LoadTileAsync(x, y, zoom, _removed.Token).ConfigureAwait(false);
        }
        catch
        {
            // Réseau coupé, calque retiré, erreur du calque de l'app : pas de
            // tuile à cet endroit, la carte reste utilisable.
        }

        try
        {
            if (data is { Length: > 0 }) result(NSData.FromArray(data), null!);
            else result(null!, new NSError(ErrorDomain, 1));
        }
        finally
        {
            _watcher.TileFinished(token);
        }
    }
}
#endif
