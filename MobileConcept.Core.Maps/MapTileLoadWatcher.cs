namespace MobileConcept.Core.Maps;

/// <summary>
/// Dit quand la carte a fini de charger les tuiles qu'on attend d'elle, pour
/// <see cref="NativeMapView.TilesLoaded"/>. Deux attentes possibles :
/// <list type="bullet">
/// <item>un calque vient d'être posé : ses tuiles vont être demandées sans que
/// la carte bouge ; l'attente se termine quand plus aucune n'est en cours ;</item>
/// <item>la carte va se déplacer (<see cref="NativeMapView.WatchTileLoading"/>) :
/// on attend que la zone se stabilise, puis que plus aucune tuile ne soit en
/// cours, sans dépasser <see cref="TimeoutMs"/> après l'arrivée.</item>
/// </list>
/// Les tuiles sont comptées de n'importe quel thread ; tout le reste vit sur le
/// thread principal, rejoint par le <c>post</c> fourni.
/// </summary>
internal sealed class MapTileLoadWatcher
{
    /// <summary>Calme exigé avant de conclure : zone immobile, puis plus aucune
    /// tuile en cours. Aussi le temps laissé au dessin des dernières tuiles.</summary>
    internal const int QuietMs = 200;

    /// <summary>Attente maximale : d'un déplacement après la demande, des tuiles
    /// après l'arrivée, d'une première tuile après la pose d'un calque.</summary>
    internal const int TimeoutMs = 3000;

    private enum Wait { None, Layer, Navigation }

    private readonly Action<Action> _post;
    private readonly Action _loaded;
    private readonly Lock _gate = new();

    // Sous _gate : compté par les threads de chargement.
    private int _pending;
    private int _requests;
    private int _generation;

    // Thread principal.
    private Wait _wait;
    private bool _regionSettled;
    private readonly Deadline _region = new();
    private readonly Deadline _quiet = new();
    private readonly Deadline _timeout = new();
    private readonly Deadline _drawn = new();

    /// <param name="post">Exécute une action sur le thread principal.</param>
    /// <param name="loaded">Appelé sur le thread principal quand l'attente se termine.</param>
    public MapTileLoadWatcher(Action<Action> post, Action loaded)
    {
        _post = post;
        _loaded = loaded;
    }

    /// <summary>Le calque vient de changer. Les tuiles de l'ancien ne comptent
    /// plus ; s'il y en a un nouveau, on attend les siennes.</summary>
    public void OnLayerChanged(bool hasLayer)
    {
        lock (_gate)
        {
            _generation++;
            _pending = 0;
        }

        if (_wait == Wait.Navigation)
        {
            // En route : c'est l'arrivée qui conclura, quel que soit le calque.
            if (!_regionSettled) return;

            // Arrivée, calque retiré : plus rien à attendre.
            if (!hasLayer)
            {
                Evaluate();
                return;
            }
            // Arrivée, nouveau calque : on attend ses tuiles, comme ci-dessous.
        }

        StopTimers();
        if (!hasLayer)
        {
            _wait = Wait.None;
            return;
        }

        lock (_gate) _requests = 0;
        _wait = Wait.Layer;
        // Carte masquée ou hors des zooms du calque : aucune tuile ne viendra.
        _timeout.Start(TimeoutMs, _post, () =>
        {
            if (_wait == Wait.Layer && Requests == 0) Complete();
        });
    }

    /// <summary>La carte va se déplacer : conclure quand les tuiles de la zone
    /// d'arrivée seront chargées.</summary>
    public void WatchNavigation()
    {
        StopTimers();
        lock (_gate) _requests = 0;
        _wait = Wait.Navigation;
        _regionSettled = false;
        // La carte est peut-être déjà sur place : sans mouvement, on fait comme
        // si la zone venait de se stabiliser.
        _timeout.Start(TimeoutMs, _post, OnRegionSettled);
    }

    /// <summary>La zone visible vient de changer (fin d'un geste ou d'un
    /// déplacement ; pas le recul d'un survol).</summary>
    public void OnRegionChanged()
    {
        if (_wait != Wait.Navigation) return;
        // Deux changements rapprochés : seul le dernier compte.
        _region.Start(QuietMs, _post, OnRegionSettled);
    }

    /// <summary>Une tuile commence à charger. Appelable de tout thread.</summary>
    /// <returns>Jeton à rendre à <see cref="TileFinished"/>.</returns>
    public int TileStarted()
    {
        lock (_gate)
        {
            _pending++;
            _requests++;
            return _generation;
        }
    }

    /// <summary>La tuile a fini de charger, avec ou sans image. Appelable de
    /// tout thread.</summary>
    public void TileFinished(int token)
    {
        lock (_gate)
        {
            // Tuile d'un calque remplacé entre-temps.
            if (token != _generation) return;
            if (--_pending > 0) return;
        }
        _post(Evaluate);
    }

    /// <summary>Abandonne l'attente en cours, sans rien signaler.</summary>
    public void Cancel()
    {
        StopTimers();
        _wait = Wait.None;
        lock (_gate)
        {
            _generation++;
            _pending = 0;
        }
    }

    private int Pending { get { lock (_gate) return _pending; } }

    private int Requests { get { lock (_gate) return _requests; } }

    private void OnRegionSettled()
    {
        if (_wait != Wait.Navigation) return;
        _regionSettled = true;
        // Filet : une tuile qui n'en finit pas ne retient pas l'app indéfiniment.
        _timeout.Start(TimeoutMs, _post, Complete);
        Evaluate();
    }

    private bool CanConclude() => _wait switch
    {
        // Un calque tout juste posé n'a encore rien demandé : on attend sa première tuile.
        Wait.Layer => Pending == 0 && Requests > 0,
        Wait.Navigation => _regionSettled && Pending == 0,
        _ => false,
    };

    private void Evaluate()
    {
        if (!CanConclude()) return;
        // Plus rien en cours : on ne conclut que si ça dure, la carte demande
        // ses tuiles par vagues.
        _quiet.Start(QuietMs, _post, () =>
        {
            if (CanConclude()) Complete();
        });
    }

    private void Complete()
    {
        if (_wait == Wait.None) return;

        var drawing = Requests > 0;
        _wait = Wait.None;
        StopTimers();

        if (!drawing)
        {
            // Aucune tuile demandée : tout était déjà à l'écran.
            _loaded();
            return;
        }

        // Les dernières tuiles viennent d'arriver : le temps de les dessiner.
        // Une attente relancée entre-temps annule ce signal, la sienne suivra.
        _drawn.Start(QuietMs, _post, _loaded);
    }

    private void StopTimers()
    {
        _region.Cancel();
        _quiet.Cancel();
        _timeout.Cancel();
        _drawn.Cancel();
    }

    /// <summary>Minuterie relançable : la relancer ou l'annuler rend sans effet
    /// l'échéance précédente.</summary>
    private sealed class Deadline
    {
        private int _version;

        public void Cancel() => Interlocked.Increment(ref _version);

        public void Start(int delayMs, Action<Action> post, Action action)
        {
            var mine = Interlocked.Increment(ref _version);
            _ = Task.Delay(delayMs).ContinueWith(
                _ =>
                {
                    if (mine != Volatile.Read(ref _version)) return;
                    post(() =>
                    {
                        if (mine == Volatile.Read(ref _version)) action();
                    });
                },
                TaskScheduler.Default);
        }
    }
}
