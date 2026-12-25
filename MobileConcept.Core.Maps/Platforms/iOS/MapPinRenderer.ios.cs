#if IOS
using System.Globalization;
using CoreGraphics;
using MapKit;
using UIKit;

namespace MobileConcept.Core.Maps;

/// <summary>Dessin d'un pin ou d'un groupe : l'image, et le point de l'image
/// posé sur la position géographique, en fractions de l'image (0,5 / 0,5 = son
/// centre ; 0,5 / 1 = le milieu de son bord bas).</summary>
public readonly record struct MapPinVisual(UIImage Image, double AnchorX = 0.5, double AnchorY = 0.5);

/// <summary>Ce dont un <see cref="MapPinRenderer"/> dispose pour dessiner.</summary>
public sealed class MapPinDrawContext
{
    private readonly Func<string, UIImage?> _getImage;

    internal MapPinDrawContext(Func<string, UIImage?> getImage) => _getImage = getImage;

    /// <summary>Image chargée par <see cref="MapPinRenderer.LoadImage"/> pour
    /// cette clé ; null si elle n'a pas été demandée ou n'a pas pu être lue.</summary>
    public UIImage? GetImage(string key) => _getImage(key);
}

/// <summary>
/// Dessin des pins d'une <see cref="NativeMapView"/>, fourni par l'app : c'est
/// ici que vivent ses couleurs, ses polices et ses images. La carte s'occupe du
/// reste : charger les images hors du thread principal, garder les dessins en
/// cache, ne redessiner que ce qui change, regrouper, animer.
/// </summary>
public abstract class MapPinRenderer
{
    private readonly MapPinResources<UIImage, MapPinVisual> _resources = new();
    private MapPinDrawContext? _context;

    private MapPinDrawContext Context => _context ??= new MapPinDrawContext(_resources.GetImage);

    /// <summary>Nombre de dessins de pins gardés en cache avant de le vider.</summary>
    protected virtual int MaxCachedVisuals => 600;

    /// <summary>Clés des images dont le dessin de ce pin a besoin (un logo…).
    /// Chaque clé est chargée une seule fois par <see cref="LoadImage"/>.</summary>
    public virtual IEnumerable<string> GetImageKeys(MapPin pin) => [];

    /// <summary>Charge l'image d'une clé. Appelé hors du thread principal, au
    /// plus quatre chargements à la fois.</summary>
    public virtual UIImage? LoadImage(string key) => null;

    /// <summary>Clé d'apparence : deux pins de même clé partagent le même
    /// dessin. null (défaut) : le pin est dessiné à chaque fois.</summary>
    public virtual string? GetVisualKey(MapPin pin) => null;

    /// <summary>Dessine un pin. Thread principal.</summary>
    public abstract MapPinVisual DrawPin(MapPin pin, MapPinDrawContext context);

    /// <summary>true si <see cref="DrawCluster"/> est fourni : les pins proches
    /// peuvent alors être regroupés.</summary>
    public virtual bool SupportsClustering => false;

    /// <summary>Libellé d'un groupe de <paramref name="count"/> pins. Les
    /// groupes de même libellé partagent le même dessin.</summary>
    public virtual string GetClusterLabel(int count) =>
        count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);

    /// <summary>Dessine un groupe. Thread principal. À redéfinir avec
    /// <see cref="SupportsClustering"/>.</summary>
    public virtual MapPinVisual DrawCluster(string label, MapPinDrawContext context) =>
        throw new NotSupportedException($"{GetType().Name} déclare SupportsClustering sans redéfinir DrawCluster.");

    /// <summary>
    /// La vue d'un pin vient d'arriver sur la carte : moment de l'animer. Par
    /// défaut, apparition en cascade (<see cref="MapPinAnimations.PopIn"/>).
    /// N'est pas appelé si <see cref="NativeMapView.Animations"/> vaut false ou
    /// si le système demande de réduire les animations.
    /// </summary>
    /// <param name="view">La vue du pin.</param>
    /// <param name="pin">Le pin.</param>
    /// <param name="order">Rang du pin dans le lot qui vient d'arriver.</param>
    public virtual void OnPinAppeared(MKAnnotationView view, MapPin pin, int order) =>
        MapPinAnimations.PopIn(view, Math.Min(order, 10) * 0.12);

    internal Task PrepareImagesAsync(IReadOnlyList<MapPin> pins) =>
        _resources.PrepareAsync(pins.SelectMany(GetImageKeys), LoadImage);

    internal MapPinVisual GetPinVisual(MapPin pin) =>
        _resources.GetPinVisual(GetVisualKey(pin), MaxCachedVisuals, () => DrawPin(pin, Context));

    internal MapPinVisual GetClusterVisual(int count)
    {
        var label = GetClusterLabel(count);
        return _resources.GetClusterVisual(label, () => DrawCluster(label, Context));
    }
}

/// <summary>Animations d'apparition prêtes à l'emploi pour
/// <see cref="MapPinRenderer.OnPinAppeared"/>.</summary>
public static class MapPinAnimations
{
    /// <summary>La vue apparaît en grossissant avec un léger rebond (0,9 s),
    /// après <paramref name="delay"/> secondes.</summary>
    public static void PopIn(UIView view, double delay)
    {
        ArgumentNullException.ThrowIfNull(view);
        view.Alpha = 0;
        view.Transform = CGAffineTransform.MakeScale(0.5f, 0.5f);
        UIView.AnimateNotify(0.9, delay, 0.55f, 0.6f, UIViewAnimationOptions.AllowUserInteraction, () =>
        {
            view.Alpha = 1;
            view.Transform = CGAffineTransform.MakeIdentity();
        }, _ => { });
    }
}
#endif
