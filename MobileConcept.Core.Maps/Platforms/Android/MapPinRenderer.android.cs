#if ANDROID
using System.Globalization;
using Android.Content;
using Android.Gms.Maps.Model;
using Bitmap = Android.Graphics.Bitmap;
using Typeface = Android.Graphics.Typeface;

namespace MobileConcept.Core.Maps;

/// <summary>Dessin d'un pin ou d'un groupe : l'image, et le point de l'image
/// posé sur la position géographique, en fractions de l'image (0,5 / 0,5 = son
/// centre ; 0,5 / 1 = le milieu de son bord bas).</summary>
public readonly record struct MapPinVisual(Bitmap Image, float AnchorX = 0.5f, float AnchorY = 0.5f);

/// <summary>Ce dont un <see cref="MapPinRenderer"/> dispose pour dessiner.</summary>
public sealed class MapPinDrawContext
{
    private readonly IMauiContext _mauiContext;
    private readonly Func<string, Bitmap?> _getImage;

    internal MapPinDrawContext(Context context, IMauiContext mauiContext, Func<string, Bitmap?> getImage)
    {
        Context = context;
        Density = context.Resources?.DisplayMetrics?.Density ?? 1f;
        _mauiContext = mauiContext;
        _getImage = getImage;
    }

    /// <summary>Contexte Android de la carte.</summary>
    public Context Context { get; }

    /// <summary>Pixels par dp de l'écran.</summary>
    public float Density { get; }

    /// <summary>Image chargée par <see cref="MapPinRenderer.LoadImage"/> pour
    /// cette clé ; null si elle n'a pas été demandée ou n'a pas pu être lue.</summary>
    public Bitmap? GetImage(string key) => _getImage(key);

    /// <summary>Police enregistrée dans l'app MAUI sous cet alias (ConfigureFonts) ;
    /// null si elle est introuvable.</summary>
    public Typeface? GetTypeface(string fontAlias)
    {
        try
        {
            return _mauiContext.Services.GetService<IFontManager>()
                ?.GetTypeface(Microsoft.Maui.Font.OfSize(fontAlias, 16));
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>Icône de marqueur prête à poser : le descripteur Google Maps d'un
/// dessin, créé une fois puis partagé.</summary>
internal readonly record struct MapPinIcon(BitmapDescriptor Descriptor, float AnchorX, float AnchorY);

/// <summary>
/// Dessin des pins d'une <see cref="NativeMapView"/>, fourni par l'app : c'est
/// ici que vivent ses couleurs, ses polices et ses images. La carte s'occupe du
/// reste : charger les images hors du thread principal, garder les dessins en
/// cache, ne redessiner que ce qui change, regrouper.
/// </summary>
public abstract class MapPinRenderer
{
    private readonly MapPinResources<Bitmap, MapPinIcon> _resources = new();

    /// <summary>Nombre de dessins de pins gardés en cache avant de le vider.</summary>
    protected virtual int MaxCachedVisuals => 600;

    /// <summary>Clés des images dont le dessin de ce pin a besoin (un logo…).
    /// Chaque clé est chargée une seule fois par <see cref="LoadImage"/>.</summary>
    public virtual IEnumerable<string> GetImageKeys(MapPin pin) => [];

    /// <summary>Charge l'image d'une clé. Appelé hors du thread principal, au
    /// plus quatre chargements à la fois.</summary>
    public virtual Bitmap? LoadImage(string key, Context context) => null;

    /// <summary>Clé d'apparence : deux pins de même clé partagent le même
    /// dessin. null (défaut) : le pin est dessiné à chaque fois.</summary>
    public virtual string? GetVisualKey(MapPin pin) => null;

    /// <summary>Dessine un pin. Thread principal.</summary>
    public abstract MapPinVisual DrawPin(MapPin pin, MapPinDrawContext context);

    /// <summary>true si <see cref="DrawCluster"/> est fourni : les pins proches
    /// peuvent alors être regroupés.</summary>
    public virtual bool SupportsClustering => false;

    /// <summary>Taille de la cellule de regroupement, en dp : deux pins qui
    /// tombent dans la même cellule de l'écran forment un groupe. À régler sur
    /// l'encombrement d'un pin.</summary>
    public virtual Size ClusterCellSize => new(96, 64);

    /// <summary>Libellé d'un groupe de <paramref name="count"/> pins. Les
    /// groupes de même libellé partagent le même dessin.</summary>
    public virtual string GetClusterLabel(int count) =>
        count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);

    /// <summary>Dessine un groupe. Thread principal. À redéfinir avec
    /// <see cref="SupportsClustering"/>.</summary>
    public virtual MapPinVisual DrawCluster(string label, MapPinDrawContext context) =>
        throw new NotSupportedException($"{GetType().Name} déclare SupportsClustering sans redéfinir DrawCluster.");

    internal Task PrepareImagesAsync(IReadOnlyList<MapPin> pins, Context context) =>
        _resources.PrepareAsync(pins.SelectMany(GetImageKeys), key => LoadImage(key, context));

    internal Bitmap? GetImage(string key) => _resources.GetImage(key);

    internal MapPinIcon GetPinIcon(MapPin pin, MapPinDrawContext context) =>
        _resources.GetPinVisual(GetVisualKey(pin), MaxCachedVisuals, () => ToIcon(DrawPin(pin, context)));

    internal MapPinIcon GetClusterIcon(int count, MapPinDrawContext context)
    {
        var label = GetClusterLabel(count);
        return _resources.GetClusterVisual(label, () => ToIcon(DrawCluster(label, context)));
    }

    private static MapPinIcon ToIcon(MapPinVisual visual) =>
        new(BitmapDescriptorFactory.FromBitmap(visual.Image)!, visual.AnchorX, visual.AnchorY);
}
#endif
