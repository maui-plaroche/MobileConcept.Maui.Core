using System.ComponentModel;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Carte native : coquille MAUI portable, sans aucune notion métier. La carte
/// réelle est créée par le handler de la plateforme (MapKit sur iOS, Google Maps
/// sur Android) ; une app en dérive pour ajouter ses propres commandes et
/// événements (pins, tuiles…) et dérive le handler correspondant.
/// <para>
/// Les commandes passent par des événements et un état en attente, pas par des
/// propriétés liables : chaque appel atteint ainsi le handler même si la valeur
/// n'a pas changé, et un appel émis avant la connexion du handler est rejoué à
/// la connexion.
/// </para>
/// </summary>
public class NativeMapView : View
{
    /// <summary>Propriété liable de <see cref="EdgeToEdge"/>.</summary>
    public static readonly BindableProperty EdgeToEdgeProperty = BindableProperty.Create(
        nameof(EdgeToEdge), typeof(bool), typeof(NativeMapView), true);

    /// <summary>
    /// true (défaut) : la carte reste bord à bord sous la barre d'état. Sur iOS,
    /// masque le bandeau flouté que MapKit y pose quand l'app est compilée avec
    /// le SDK iOS 27 ; false laisse ce bandeau au système. Sans effet sur
    /// Android, où la carte n'ajoute rien.
    /// </summary>
    public bool EdgeToEdge
    {
        get => (bool)GetValue(EdgeToEdgeProperty);
        set => SetValue(EdgeToEdgeProperty, value);
    }

    /// <summary>Propriété liable de <see cref="Animations"/>.</summary>
    public static readonly BindableProperty AnimationsProperty = BindableProperty.Create(
        nameof(Animations), typeof(bool), typeof(NativeMapView), true);

    /// <summary>
    /// true (défaut) : les déplacements de caméra demandés par
    /// <see cref="NavigateTo"/> sont animés, sauf appel avec <c>animated: false</c>.
    /// false : tous les déplacements sont immédiats, quel que soit l'appel.
    /// </summary>
    public bool Animations
    {
        get => (bool)GetValue(AnimationsProperty);
        set => SetValue(AnimationsProperty, value);
    }

    /// <summary>Région affichée à la création de la carte tant que
    /// <see cref="NavigateTo"/> n'a pas été appelé. null (défaut) : la région
    /// par défaut de la carte native.</summary>
    public MapRegion? InitialRegion { get; set; }

    /// <summary>Dernière région demandée par <see cref="NavigateTo"/> : le
    /// handler la rejoue quand il se connecte.</summary>
    public MapRegion? PendingRegion { get; private set; }

    /// <summary>Levé par <see cref="NavigateTo"/> à destination du handler.</summary>
    public event EventHandler<MapNavigationRequest>? NavigationRequested;

    /// <summary>Déplace la carte pour que le cercle de centre donné et de rayon
    /// <paramref name="radiusKm"/> tienne à l'écran. Le déplacement est animé si
    /// <paramref name="animated"/> et <see cref="Animations"/> valent tous deux true.</summary>
    public void NavigateTo(double latitude, double longitude, double radiusKm, bool animated = true)
    {
        var region = new MapRegion(latitude, longitude, radiusKm);
        PendingRegion = region;
        NavigationRequested?.Invoke(this, new MapNavigationRequest(region, animated && Animations));
    }

    /// <summary>La zone visible a changé, que ce soit par un geste de
    /// l'utilisateur ou par <see cref="NavigateTo"/>.</summary>
    public event EventHandler<MapBounds>? RegionChanged;

    /// <summary>Réservé aux handlers : signale la nouvelle zone visible.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void SendRegionChanged(MapBounds bounds) => RegionChanged?.Invoke(this, bounds);
}
