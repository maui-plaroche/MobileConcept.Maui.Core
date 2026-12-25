using System.ComponentModel;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Carte native : coquille MAUI portable, sans aucune notion métier. La carte
/// réelle est créée par le handler de la plateforme (MapKit sur iOS, Google Maps
/// sur Android). L'app fournit ses pins (<see cref="SetPins"/>) et leur dessin
/// (<see cref="PinRenderer"/>) ; la carte s'occupe du reste.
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

    /// <summary>Propriété liable de <see cref="ShowsUserLocation"/>.</summary>
    public static readonly BindableProperty ShowsUserLocationProperty = BindableProperty.Create(
        nameof(ShowsUserLocation), typeof(bool), typeof(NativeMapView), false);

    /// <summary>
    /// true : la carte affiche la position de l'utilisateur, si l'app a déjà la
    /// permission de localisation. La carte ne demande jamais la permission.
    /// </summary>
    public bool ShowsUserLocation
    {
        get => (bool)GetValue(ShowsUserLocationProperty);
        set => SetValue(ShowsUserLocationProperty, value);
    }

    /// <summary>Couleur du halo animé autour de la position de l'utilisateur.
    /// null (défaut) : pas de halo. Sans effet si <see cref="Animations"/> vaut
    /// false ou si le système demande de réduire les animations.</summary>
    public Color? UserLocationPulseColor { get; set; }

    /// <summary>Propriété liable de <see cref="ClusterPins"/>.</summary>
    public static readonly BindableProperty ClusterPinsProperty = BindableProperty.Create(
        nameof(ClusterPins), typeof(bool), typeof(NativeMapView), true);

    /// <summary>
    /// true (défaut) : les pins trop proches à l'écran sont regroupés, si le
    /// <see cref="PinRenderer"/> sait dessiner un groupe. Pris en compte au
    /// prochain <see cref="SetPins"/>.
    /// </summary>
    public bool ClusterPins
    {
        get => (bool)GetValue(ClusterPinsProperty);
        set => SetValue(ClusterPinsProperty, value);
    }

    /// <summary>Dessin des pins et des groupes, fourni par l'app : c'est lui qui
    /// porte les couleurs, les polices et les images. Sans lui,
    /// <see cref="SetPins"/> n'affiche rien. Le garder en vie tant que la carte
    /// sert : il porte le cache des images et des dessins.</summary>
    public MapPinRenderer? PinRenderer { get; set; }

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

    /// <summary>Derniers pins demandés par <see cref="SetPins"/> : le handler
    /// les rejoue quand la carte est prête.</summary>
    public IReadOnlyList<MapPin>? PendingPins { get; private set; }

    /// <summary>Levé par <see cref="SetPins"/> à destination du handler.</summary>
    public event EventHandler<IReadOnlyList<MapPin>>? PinsRequested;

    /// <summary>Remplace les pins affichés par <paramref name="pins"/>. Les pins
    /// inchangés restent en place ; les autres sont retirés, ajoutés ou
    /// redessinés.</summary>
    public void SetPins(IReadOnlyList<MapPin> pins)
    {
        ArgumentNullException.ThrowIfNull(pins);
        PendingPins = pins;
        PinsRequested?.Invoke(this, pins);
    }

    /// <summary>Les pins demandés par <see cref="SetPins"/> sont posés sur la
    /// carte native. Une demande dépassée par une plus récente ne lève rien :
    /// c'est la plus récente qui le fera.</summary>
    public event EventHandler? PinsRendered;

    /// <summary>Réservé aux handlers : signale la fin du rendu des pins.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void SendPinsRendered() => PinsRendered?.Invoke(this, EventArgs.Empty);

    /// <summary>L'utilisateur a touché un pin. La carte n'affiche pas de bulle :
    /// à l'app de présenter ce qu'elle veut.</summary>
    public event EventHandler<MapPin>? PinSelected;

    /// <summary>Réservé aux handlers : signale le pin touché.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void SendPinSelected(MapPin pin) => PinSelected?.Invoke(this, pin);

    /// <summary>La zone visible a changé, que ce soit par un geste de
    /// l'utilisateur ou par <see cref="NavigateTo"/>.</summary>
    public event EventHandler<MapBounds>? RegionChanged;

    /// <summary>Réservé aux handlers : signale la nouvelle zone visible.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void SendRegionChanged(MapBounds bounds) => RegionChanged?.Invoke(this, bounds);
}
