using MobileConcept.Core.Tasks;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Ressources d'un <c>MapPinRenderer</c>, communes aux deux plateformes :
/// images chargées hors du thread principal, et dessins déjà composés.
/// </summary>
/// <typeparam name="TImage">Image de la plateforme (UIImage, Bitmap).</typeparam>
/// <typeparam name="TVisual">Dessin composé d'un pin ou d'un groupe.</typeparam>
internal sealed class MapPinResources<TImage, TVisual> where TImage : class
{
    /// <summary>Au plus quatre chargements d'image à la fois, toutes cartes confondues.</summary>
    private static readonly TaskPool ImagePool = new(4);

    private readonly Dictionary<string, TImage?> _images = [];
    private readonly Dictionary<string, Task> _loads = [];
    private readonly Dictionary<string, TVisual> _pinVisuals = [];
    private readonly Dictionary<string, TVisual> _clusterVisuals = [];

    /// <summary>Charge les images qui ne l'ont pas encore été, puis rend la main
    /// quand toutes celles demandées sont là. <paramref name="load"/> s'exécute
    /// hors du thread principal : TaskPool borne le nombre de chargements
    /// simultanés mais lance le travail sur le thread de l'appelant, d'où le
    /// Task.Run.</summary>
    public Task PrepareAsync(IEnumerable<string> keys, Func<string, TImage?> load)
    {
        var pending = new List<Task>();
        lock (_images)
        {
            foreach (var key in keys.Distinct())
            {
                if (!_loads.TryGetValue(key, out var loading))
                {
                    loading = ImagePool.EnqueueAsync(() => Task.Run(() =>
                    {
                        TImage? image = null;
                        try { image = load(key); }
                        catch { /* image illisible : le dessin fera sans */ }
                        lock (_images) _images[key] = image;
                    }));
                    _loads[key] = loading;
                }
                if (!loading.IsCompleted) pending.Add(loading);
            }
        }
        return pending.Count == 0 ? Task.CompletedTask : Task.WhenAll(pending);
    }

    /// <summary>Image chargée par <see cref="PrepareAsync"/>, ou null.</summary>
    public TImage? GetImage(string key)
    {
        lock (_images) return _images.GetValueOrDefault(key);
    }

    /// <summary>Dessin d'un pin. Deux pins de même <paramref name="visualKey"/>
    /// partagent le même dessin ; sans clé, le pin est dessiné à chaque fois. Le
    /// cache est vidé quand il dépasse <paramref name="maxCount"/> (déplacement
    /// sur une grande zone).</summary>
    public TVisual GetPinVisual(string? visualKey, int maxCount, Func<TVisual> draw)
    {
        if (visualKey is null) return draw();
        if (_pinVisuals.TryGetValue(visualKey, out var cached)) return cached;

        var visual = draw();
        if (_pinVisuals.Count > maxCount) _pinVisuals.Clear();
        _pinVisuals[visualKey] = visual;
        return visual;
    }

    /// <summary>Dessin d'un groupe, par libellé (les libellés se répètent beaucoup).</summary>
    public TVisual GetClusterVisual(string label, Func<TVisual> draw)
    {
        if (_clusterVisuals.TryGetValue(label, out var cached)) return cached;
        return _clusterVisuals[label] = draw();
    }
}
