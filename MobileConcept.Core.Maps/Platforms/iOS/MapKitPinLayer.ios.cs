#if IOS
using CoreAnimation;
using CoreGraphics;
using CoreLocation;
using Foundation;
using MapKit;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Pins d'une carte MapKit : images préparées hors du thread principal, rendu
/// différentiel des annotations, regroupement natif, sélection, animations
/// d'arrivée et halo de la position. Branché sur <see cref="MapKitMapHandler{TMap}"/>.
/// </summary>
internal sealed class MapKitPinLayer
{
    private const string PinReuseId = "mc-map-pin";
    private const string ClusteringId = "mc-map-pins";
    private const string PulseLayerName = "mc-map-pulse";

    /// <summary>Couches en service, pour qu'une vue de groupe (créée par MapKit,
    /// sans paramètre) retrouve le dessin de sa carte.</summary>
    private static readonly List<WeakReference<MapKitPinLayer>> Active = [];

    private readonly NativeMapView _view;
    private readonly MKMapView _mapView;
    private bool _attached;
    private int _generation;

    public MapKitPinLayer(NativeMapView view, MKMapView mapView)
    {
        _view = view;
        _mapView = mapView;
    }

    private bool AnimationsEnabled => _view.Animations && !UIAccessibility.IsReduceMotionEnabled;

    public void Attach()
    {
        _attached = true;
        Active.RemoveAll(static w => !w.TryGetTarget(out _));
        Active.Add(new WeakReference<MapKitPinLayer>(this));

        // Vue de groupe : classe ENREGISTRÉE auprès de la carte. C'est la voie
        // MapKit : le délégué n'est pas consulté pour les MKClusterAnnotation.
        _mapView.Register(new Class(typeof(MapClusterAnnotationView)),
            MKMapViewDefault.ClusterAnnotationViewReuseIdentifier);

        _view.PinsRequested += OnPinsRequested;
        if (_view.PendingPins is { } pins) _ = ApplyPinsAsync(pins);
    }

    public void Detach()
    {
        _attached = false;
        _generation++;
        _view.PinsRequested -= OnPinsRequested;
        Active.RemoveAll(w => !w.TryGetTarget(out var layer) || ReferenceEquals(layer, this));
    }

    private void OnPinsRequested(object? sender, IReadOnlyList<MapPin> pins) => _ = ApplyPinsAsync(pins);

    /// <summary>Charge les images manquantes, puis ajuste les annotations.</summary>
    private async Task ApplyPinsAsync(IReadOnlyList<MapPin> pins)
    {
        var generation = ++_generation;
        var renderer = _view.PinRenderer;
        if (renderer is not null) await renderer.PrepareImagesAsync(pins);

        MainThread.BeginInvokeOnMainThread(() =>
        {
            // Demande dépassée par une plus récente, ou carte déconnectée.
            if (generation != _generation || !_attached) return;
            try
            {
                if (renderer is not null) RenderAnnotations(pins);
            }
            finally
            {
                _view.SendPinsRendered();
            }
        });
    }

    /// <summary>Différentiel : une annotation inchangée (même id, même contenu)
    /// reste en place sans animation ; les autres sont retirées ou ajoutées.</summary>
    private void RenderAnnotations(IReadOnlyList<MapPin> pins)
    {
        var wanted = new Dictionary<string, MapPin>(pins.Count);
        foreach (var pin in pins) wanted[pin.Id] = pin;

        var current = _mapView.Annotations.OfType<MapPinAnnotation>().ToList();
        var kept = new HashSet<string>();
        var toRemove = new List<IMKAnnotation>();
        foreach (var annotation in current)
        {
            if (wanted.TryGetValue(annotation.Pin.Id, out var pin) && pin == annotation.Pin && kept.Add(pin.Id))
                continue;
            toRemove.Add(annotation);
        }

        if (toRemove.Count > 0) _mapView.RemoveAnnotations(toRemove.ToArray());

        var added = new HashSet<string>();
        var toAdd = pins.Where(p => !kept.Contains(p.Id) && added.Add(p.Id))
                        .Select(p => (IMKAnnotation)new MapPinAnnotation(wanted[p.Id])).ToArray();
        if (toAdd.Length > 0) _mapView.AddAnnotations(toAdd);
    }

    // ── Rappels du délégué ────────────────────────────────────────────────────

    public MKAnnotationView? GetView(MKMapView mapView, IMKAnnotation annotation)
    {
        if (annotation is not MapPinAnnotation pinAnnotation || _view.PinRenderer is not { } renderer)
            return null;

        var view = mapView.DequeueReusableAnnotation(PinReuseId)
                   ?? new MKAnnotationView(annotation, PinReuseId);
        view.Annotation = annotation;

        var pin = pinAnnotation.Pin;
        var visual = renderer.GetPinVisual(pin);
        view.Image = visual.Image;
        view.CanShowCallout = false;   // pas de bulle système : l'app présente ce qu'elle veut
        view.CenterOffset = CenterOffset(visual);
        view.ClusteringIdentifier = _view.ClusterPins && renderer.SupportsClustering ? ClusteringId : null;
        // Un pin mis en avant n'est jamais masqué et passe au-dessus des autres.
        view.DisplayPriority = pin.IsHighlighted ? MKFeatureDisplayPriority.Required : MKFeatureDisplayPriority.DefaultHigh;
        view.ZPriority = pin.IsHighlighted ? 1000f : 500f;
        return view;
    }

    public void OnViewsAdded(MKAnnotationView[] views)
    {
        if (!AnimationsEnabled) return;

        var renderer = _view.PinRenderer;
        var order = 0;
        foreach (var view in views)
        {
            if (view is MKUserLocationView || view.Annotation is MKUserLocation)
            {
                if (_view.UserLocationPulseColor is { } color) Pulse(view, color.ToPlatform());
                continue;
            }

            if (view.Annotation is MapPinAnnotation annotation)
                renderer?.OnPinAppeared(view, annotation.Pin, order++);
        }
    }

    public void OnViewSelected(MKMapView mapView, MKAnnotationView view)
    {
        if (view.Annotation is not MapPinAnnotation annotation) return;
        _view.SendPinSelected(annotation.Pin);
        // Désélection immédiate : le pin ne reste pas « enfoncé ».
        mapView.DeselectAnnotation(annotation, animated: false);
    }

    // ── Aides ─────────────────────────────────────────────────────────────────

    /// <summary>Décalage du centre de la vue pour que le point d'ancrage du
    /// dessin tombe sur la position géographique.</summary>
    internal static CGPoint CenterOffset(MapPinVisual visual)
    {
        var size = visual.Image.Size;
        return new CGPoint((nfloat)((0.5 - visual.AnchorX) * size.Width),
                           (nfloat)((0.5 - visual.AnchorY) * size.Height));
    }

    /// <summary>Dessin de la carte qui contient <paramref name="view"/> ; à
    /// défaut (vue pas encore dans une carte), celui de la dernière carte
    /// connectée.</summary>
    internal static MapPinRenderer? FindRenderer(UIView view)
    {
        MKMapView? map = null;
        for (var parent = view.Superview; parent is not null; parent = parent.Superview)
        {
            if (parent is MKMapView found) { map = found; break; }
        }

        MapKitPinLayer? latest = null;
        for (var i = Active.Count - 1; i >= 0; i--)
        {
            if (!Active[i].TryGetTarget(out var layer)) continue;
            if (map is not null && layer._mapView.Handle == map.Handle) return layer._view.PinRenderer;
            latest ??= layer;
        }
        return latest?._view.PinRenderer;
    }

    /// <summary>Halo qui s'étend (2,8 s, en boucle) autour du point de position.</summary>
    private static void Pulse(UIView view, UIColor color)
    {
        if (view.Layer.Sublayers?.Any(l => l.Name == PulseLayerName) == true) return;

        var halo = new CALayer
        {
            Name = PulseLayerName,
            Bounds = new CGRect(0, 0, 22, 22),
            Position = new CGPoint(view.Bounds.GetMidX(), view.Bounds.GetMidY()),
            CornerRadius = 11,
            BackgroundColor = color.CGColor,
            ZPosition = -1,
        };
        var scale = CABasicAnimation.FromKeyPath("transform.scale");
        scale.From = NSNumber.FromDouble(1);
        scale.To = NSNumber.FromDouble(3.4);
        var fade = CABasicAnimation.FromKeyPath("opacity");
        fade.From = NSNumber.FromDouble(0.45);
        fade.To = NSNumber.FromDouble(0);
        var group = new CAAnimationGroup
        {
            Animations = [scale, fade],
            Duration = 2.8,
            RepeatCount = float.PositiveInfinity,
            TimingFunction = CAMediaTimingFunction.FromName(CAMediaTimingFunction.EaseOut),
        };
        halo.AddAnimation(group, "pulse");
        view.Layer.InsertSublayer(halo, 0);
    }
}

/// <summary>Annotation MapKit porteuse d'un <see cref="MapPin"/>.</summary>
internal sealed class MapPinAnnotation(MapPin pin) : MKPointAnnotation
{
    public MapPin Pin { get; } = pin;

    public override CLLocationCoordinate2D Coordinate { get; set; } = new(pin.Latitude, pin.Longitude);
    public override string Title => Pin.Title ?? "";
    public override string Subtitle => Pin.Subtitle ?? "";
}

/// <summary>Vue d'un groupe de pins, instanciée par MapKit pour toute
/// MKClusterAnnotation ; son image vient du <see cref="MapPinRenderer"/> de la carte.</summary>
[Register("MCMapClusterAnnotationView")]
internal sealed class MapClusterAnnotationView : MKAnnotationView
{
    public MapClusterAnnotationView(NativeHandle handle) : base(handle) { }

    [Export("initWithAnnotation:reuseIdentifier:")]
    public MapClusterAnnotationView(IMKAnnotation annotation, string reuseId)
        : base(annotation, reuseId) { }

    public override void PrepareForDisplay()
    {
        base.PrepareForDisplay();
        CanShowCallout = false;

        // Lecture par KVC sur la vue : la propriété managée Annotation peut être
        // null ici (enveloppe .NET de la MKClusterAnnotation pas encore créée).
        var count = 0;
        try
        {
            var members = ValueForKeyPath(new NSString("annotation.memberAnnotations")) as NSArray;
            count = (int)(members?.Count ?? 0);
        }
        catch
        {
            // Annotation pas encore posée : PrepareForDisplay repassera.
        }

        if (MapKitPinLayer.FindRenderer(this) is not { SupportsClustering: true } renderer) return;
        var visual = renderer.GetClusterVisual(count);
        Image = visual.Image;
        CenterOffset = MapKitPinLayer.CenterOffset(visual);
    }
}
#endif
