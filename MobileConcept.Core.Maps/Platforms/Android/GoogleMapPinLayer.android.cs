#if ANDROID
using System.Globalization;
using Android.Animation;
using Android.Gms.Maps;
using Android.Gms.Maps.Model;
using MobileConcept.Core.Tasks;
using AColor = Android.Graphics.Color;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Pins d'une carte Google Maps : images préparées hors du thread principal,
/// regroupement par grille écran (Google Maps n'en a pas), rendu différentiel
/// des marqueurs, sélection et halo de la position. Branché sur
/// <see cref="GoogleMapHandler{TMap}"/>.
/// </summary>
internal sealed class GoogleMapPinLayer
{
    private readonly NativeMapView _view;
    private readonly MapView _mapView;
    private readonly IMauiContext _mauiContext;

    // Rendu différentiel : clé → marqueur vivant (pin « p:{id} », groupe « c:… »).
    private readonly Dictionary<string, LiveMarker> _live = [];
    private readonly Dictionary<string, MapPin> _pinsByMarkerId = [];
    private readonly Debouncer _zoomDebouncer = new(250);

    private GoogleMap? _map;
    private IReadOnlyList<MapPin> _pins = [];
    private float _lastRenderZoom = float.MinValue;
    private int _generation;
    private bool _clustered;
    private (MapPinRenderer Renderer, MapPinDrawContext Context)? _draw;

    // Halo de la position.
    private Circle? _pulse;
    private ValueAnimator? _pulseAnimator;
    private double _pulseMetersPerDp = 1;
    private LatLng? _lastLocation;

    private readonly record struct LiveMarker(Marker Marker, MapPin? Pin);

    public GoogleMapPinLayer(NativeMapView view, MapView mapView, IMauiContext mauiContext)
    {
        _view = view;
        _mapView = mapView;
        _mauiContext = mauiContext;
    }

    [System.Diagnostics.Conditional("DEBUG")]
    private static void Trace(string message) => global::Android.Util.Log.Info("MCMAPS", message);

    public void Attach() => _view.PinsRequested += OnPinsRequested;

    public void OnMapReady(GoogleMap map)
    {
        _map = map;
        map.SetOnMarkerClickListener(new MarkerClickListener(OnMarkerClick));
        UpdateUserLocation();

        // Rejoue les pins émis avant que la carte soit prête.
        if (_view.PendingPins is { } pins)
        {
            _pins = pins;
            _ = ApplyPinsAsync(pins);
        }
    }

    public void Detach()
    {
        _view.PinsRequested -= OnPinsRequested;
        _generation++;
        _zoomDebouncer.Cancel();
        StopPulse();
        _map = null;
        _live.Clear();
        _pinsByMarkerId.Clear();
    }

    private void OnPinsRequested(object? sender, IReadOnlyList<MapPin> pins)
    {
        _pins = pins;
        _ = ApplyPinsAsync(pins);
    }

    /// <summary>La caméra s'est stabilisée : si le zoom a changé, la grille de
    /// regroupement n'est plus valable. Debouncer : un pincement produit
    /// plusieurs arrêts, un seul rendu.</summary>
    public void OnCameraIdle(GoogleMap map)
    {
        if (_clustered && _pins.Count > 0 && Math.Abs(map.CameraPosition.Zoom - _lastRenderZoom) >= 0.5f)
            _ = _zoomDebouncer.DebounceAsync(_ => ApplyPinsAsync(_pins));
    }

    /// <summary>Charge les images manquantes, puis regroupe et pose les marqueurs.</summary>
    private async Task ApplyPinsAsync(IReadOnlyList<MapPin> pins)
    {
        var generation = ++_generation;
        var renderer = _view.PinRenderer;
        Trace($"pins demandés : {pins.Count}, carte prête={_map is not null}");
        if (renderer is not null) await renderer.PrepareImagesAsync(pins, _mapView.Context!);
        Trace("images prêtes");

        MainThread.BeginInvokeOnMainThread(() =>
        {
            // Demande dépassée par une plus récente, ou carte déconnectée.
            if (generation != _generation) return;
            try
            {
                if (renderer is not null) RenderMarkers(pins, renderer);
            }
            finally
            {
                Trace("pins posés");
                _view.SendPinsRendered();
            }
        });
    }

    /// <summary>
    /// Différentiel : un marqueur inchangé reste en place, ceux qui sortent sont
    /// retirés, les nouveaux sont posés sans animation (un marqueur posé est
    /// visible tout de suite). Regroupement par grille : deux pins dans la même
    /// cellule de l'écran forment un groupe.
    /// </summary>
    private void RenderMarkers(IReadOnlyList<MapPin> pins, MapPinRenderer renderer)
    {
        if (_map is not { } map) return;
        var context = DrawContextFor(renderer);

        var wanted = new Dictionary<string, (MapPin? Pin, List<MapPin>? Members)>(pins.Count);
        _clustered = _view.ClusterPins && renderer.SupportsClustering;
        if (_clustered)
        {
            var visible = map.Projection.VisibleRegion.LatLngBounds;
            var lonSpan = visible.Northeast.Longitude - visible.Southwest.Longitude;
            var latSpan = visible.Northeast.Latitude - visible.Southwest.Latitude;
            var cell = renderer.ClusterCellSize;
            var cellLon = Math.Max(1e-6, lonSpan * (cell.Width * context.Density) / Math.Max(1, _mapView.Width));
            var cellLat = Math.Max(1e-6, latSpan * (cell.Height * context.Density) / Math.Max(1, _mapView.Height));
            var zoom = map.CameraPosition.Zoom.ToString("F0", CultureInfo.InvariantCulture);

            foreach (var group in pins.GroupBy(p =>
                         ((long)Math.Floor(p.Longitude / cellLon), (long)Math.Floor(p.Latitude / cellLat))))
            {
                var members = group.ToList();
                if (members.Count == 1) wanted[PinKey(members[0])] = (members[0], null);
                // Le nombre fait partie de la clé : un groupe qui gagne ou perd
                // un membre est redessiné.
                else wanted[$"c:{group.Key.Item1}:{group.Key.Item2}:{zoom}:{members.Count}"] = (null, members);
            }
        }
        else
        {
            foreach (var pin in pins) wanted[PinKey(pin)] = (pin, null);
        }

        foreach (var (key, live) in _live.ToList())
        {
            // Gardé s'il est toujours voulu et, pour un pin, si son contenu n'a pas changé.
            if (wanted.TryGetValue(key, out var w) && (w.Pin is null || w.Pin == live.Pin)) continue;
            _pinsByMarkerId.Remove(live.Marker.Id);
            live.Marker.Remove();
            _live.Remove(key);
        }

        foreach (var (key, (pin, members)) in wanted)
        {
            if (_live.ContainsKey(key)) continue;
            var marker = pin is not null
                ? AddPinMarker(map, pin, renderer, context)
                : AddClusterMarker(map, members!, renderer, context);
            if (marker is null) continue;
            _live[key] = new LiveMarker(marker, pin);
            if (pin is not null) _pinsByMarkerId[marker.Id] = pin;
        }

        _lastRenderZoom = map.CameraPosition.Zoom;
        _pulseMetersPerDp = MetersPerDp(map);   // échelle du halo, rafraîchie à chaque rendu
        if (_pulse is null) StartPulse();
    }

    private static string PinKey(MapPin pin) => $"p:{pin.Id}";

    private MapPinDrawContext DrawContextFor(MapPinRenderer renderer)
    {
        if (_draw is { } draw && ReferenceEquals(draw.Renderer, renderer)) return draw.Context;
        var context = new MapPinDrawContext(_mapView.Context!, _mauiContext, renderer.GetImage);
        _draw = (renderer, context);
        return context;
    }

    private static Marker? AddPinMarker(GoogleMap map, MapPin pin, MapPinRenderer renderer, MapPinDrawContext context)
    {
        var icon = renderer.GetPinIcon(pin, context);
        return map.AddMarker(new MarkerOptions()
            .SetPosition(new LatLng(pin.Latitude, pin.Longitude))
            .SetTitle(pin.Title ?? "")
            .SetSnippet(pin.Subtitle ?? "")
            .SetIcon(icon.Descriptor)
            .InvokeZIndex(pin.IsHighlighted ? 10f : 1f)   // un pin mis en avant passe au-dessus
            .Anchor(icon.AnchorX, icon.AnchorY));
    }

    private static Marker? AddClusterMarker(GoogleMap map, List<MapPin> members, MapPinRenderer renderer, MapPinDrawContext context)
    {
        var icon = renderer.GetClusterIcon(members.Count, context);
        return map.AddMarker(new MarkerOptions()
            .SetPosition(new LatLng(members.Average(p => p.Latitude), members.Average(p => p.Longitude)))
            .SetIcon(icon.Descriptor)
            .Anchor(icon.AnchorX, icon.AnchorY));
    }

    private bool OnMarkerClick(Marker marker)
    {
        if (_pinsByMarkerId.TryGetValue(marker.Id, out var pin))
        {
            _view.SendPinSelected(pin);
            return true;   // pas de bulle système : l'app présente ce qu'elle veut
        }

        // Groupe : la carte zoome dessus.
        if (_map is { } map)
        {
            var update = CameraUpdateFactory.NewLatLngZoom(marker.Position, map.CameraPosition.Zoom + 2f);
            if (_view.Animations) map.AnimateCamera(update);
            else map.MoveCamera(update);
        }
        return true;
    }

    // ── Position de l'utilisateur ─────────────────────────────────────────────

    /// <summary>Suit la position tant que la carte l'affiche, pour y centrer le halo.</summary>
    public void UpdateUserLocation()
    {
        if (_map is not { } map) return;
        // Écouteur déprécié par Google mais sans équivalent sur la carte elle-même.
#pragma warning disable CS0618, CA1422
        map.SetOnMyLocationChangeListener(
            _view.ShowsUserLocation ? new MyLocationChangeListener(OnLocationChanged) : null);
#pragma warning restore CS0618, CA1422
        if (!_view.ShowsUserLocation) StopPulse();
    }

    private void OnLocationChanged(global::Android.Locations.Location location)
    {
        _lastLocation = new LatLng(location.Latitude, location.Longitude);
        if (_pulse is not null) _pulse.Center = _lastLocation;
        else StartPulse();
    }

    /// <summary>Halo qui s'étend autour de la position (2,8 s, en boucle).
    /// Rayon en mètres recalculé selon le zoom pour une taille écran constante.</summary>
    private void StartPulse()
    {
        if (_map is not { } map || _lastLocation is not { } location) return;
        if (_view.UserLocationPulseColor is not { } color) return;
        if (!_view.Animations || AndroidMotion.IsReduced(_mapView.Context!)) return;

        _pulseAnimator?.Cancel();
        int red = (int)(color.Red * 255), green = (int)(color.Green * 255), blue = (int)(color.Blue * 255);

        var pulse = map.AddCircle(new CircleOptions()
            .InvokeCenter(location)
            .InvokeRadius(1)
            .InvokeStrokeWidth(0)
            .InvokeFillColor(AColor.Argb(115, red, green, blue))
            .InvokeZIndex(0.5f));
        _pulse = pulse;

        var animator = ValueAnimator.OfFloat(0f, 1f)!;
        animator.SetDuration(2800);
        animator.RepeatCount = ValueAnimator.Infinite;
        animator.SetInterpolator(new global::Android.Views.Animations.DecelerateInterpolator());
        // Aucune allocation JNI par image : l'échelle est en cache (rafraîchie à
        // chaque rendu), une image sur deux, et AnimatedFraction évite de boxer
        // AnimatedValue. Sans cela le thread principal sature.
        _pulseMetersPerDp = MetersPerDp(map);
        var frame = 0;
        animator.Update += (_, e) =>
        {
            if (!ReferenceEquals(_pulse, pulse)) return;
            if ((frame++ & 1) != 0) return;
            var t = e.Animation!.AnimatedFraction;
            // 38 dp à l'écran au plus, convertis en mètres.
            pulse.Radius = 4 + 34 * t * _pulseMetersPerDp;
            pulse.FillColor = AColor.Argb((int)(115 * (1 - t)), red, green, blue);
        };
        animator.Start();
        _pulseAnimator = animator;
    }

    private void StopPulse()
    {
        _pulseAnimator?.Cancel();
        _pulseAnimator = null;
        _pulse?.Remove();
        _pulse = null;
    }

    private double MetersPerDp(GoogleMap map)
    {
        var camera = map.CameraPosition;
        var metersPerPixel = 156543.03392 * Math.Cos(camera.Target.Latitude * Math.PI / 180) / Math.Pow(2, camera.Zoom);
        return metersPerPixel * (_mapView.Context?.Resources?.DisplayMetrics?.Density ?? 1f);
    }
}

/// <summary>Réglage système des animations.</summary>
internal static class AndroidMotion
{
    /// <summary>true si l'utilisateur a coupé les animations (échelle de durée à 0).</summary>
    public static bool IsReduced(global::Android.Content.Context context)
    {
        try
        {
            return global::Android.Provider.Settings.Global.GetFloat(
                context.ContentResolver, global::Android.Provider.Settings.Global.AnimatorDurationScale, 1f) == 0f;
        }
        catch
        {
            return false;
        }
    }
}

internal sealed class MarkerClickListener(Func<Marker, bool> onClick) : Java.Lang.Object, GoogleMap.IOnMarkerClickListener
{
    public bool OnMarkerClick(Marker marker) => onClick(marker);
}

#pragma warning disable CS0618, CA1422 // interface dépréciée par Google, voir UpdateUserLocation
internal sealed class MyLocationChangeListener(Action<global::Android.Locations.Location> onChange)
    : Java.Lang.Object, GoogleMap.IOnMyLocationChangeListener
{
    public void OnMyLocationChange(global::Android.Locations.Location location) => onChange(location);
}
#pragma warning restore CS0618, CA1422
#endif
