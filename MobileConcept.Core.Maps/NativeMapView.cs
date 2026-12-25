using System.ComponentModel;

namespace MobileConcept.Core.Maps;

/// <summary>
/// Carte native : coquille MAUI portable, sans aucune notion métier. La carte
/// réelle est créée par le handler de la plateforme (MapKit sur iOS, Google Maps
/// sur Android). L'app fournit ses pins (<see cref="SetPins"/>), leur dessin
/// (<see cref="PinRenderer"/>) et, si elle en a, son calque de tuiles
/// (<see cref="TileLayer"/>) ; la carte s'occupe du reste.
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

    /// <summary>Propriété liable de <see cref="NavigationStyle"/>.</summary>
    public static readonly BindableProperty NavigationStyleProperty = BindableProperty.Create(
        nameof(NavigationStyle), typeof(MapNavigationStyle), typeof(NativeMapView), MapNavigationStyle.Direct);

    /// <summary>Façon dont la caméra rejoint une destination. Sans effet sur un
    /// déplacement non animé, ni quand le système demande de réduire les
    /// animations : le déplacement est alors direct.</summary>
    public MapNavigationStyle NavigationStyle
    {
        get => (MapNavigationStyle)GetValue(NavigationStyleProperty);
        set => SetValue(NavigationStyleProperty, value);
    }

    /// <summary>Couleur de l'onde qui marque l'arrivée, au centre de la carte,
    /// avec <see cref="MapNavigationStyle.FlyOver"/>. null (défaut) : pas d'onde.
    /// Un appel à <see cref="NavigateTo"/> peut s'en passer (<c>ripple: false</c>).</summary>
    public Color? NavigationRippleColor { get; set; }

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
    /// <param name="latitude">Latitude du centre, en degrés.</param>
    /// <param name="longitude">Longitude du centre, en degrés.</param>
    /// <param name="radiusKm">Rayon qui doit tenir à l'écran, en kilomètres.</param>
    /// <param name="animated">false : déplacement immédiat.</param>
    /// <param name="ripple">false : pas d'onde à l'arrivée pour ce déplacement, par
    /// exemple quand le centre de la carte est recouvert par un autre élément.</param>
    public void NavigateTo(double latitude, double longitude, double radiusKm, bool animated = true, bool ripple = true)
    {
        var region = new MapRegion(latitude, longitude, radiusKm);
        PendingRegion = region;
        NavigationRequested?.Invoke(this, new MapNavigationRequest(region, animated && Animations, ripple));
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

    /// <summary>true tant qu'une carte native est prête, voir <see cref="MapReady"/>.</summary>
    public bool IsMapReady { get; private set; }

    /// <summary>
    /// La carte native est prête à être montrée : sur iOS après son premier
    /// rendu, sur Android dès que Google Maps a livré la carte. Levé une fois
    /// par carte native, donc de nouveau si Android recrée l'activité. Un
    /// abonné arrivé après coup lit <see cref="IsMapReady"/>.
    /// </summary>
    public event EventHandler? MapReady;

    /// <summary>Réservé aux handlers : signale que la carte native est prête
    /// (true), ou qu'elle vient d'être libérée (false).</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void SendMapReady(bool ready)
    {
        if (IsMapReady == ready) return;
        IsMapReady = ready;
        if (ready) MapReady?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// L'utilisateur a touché la carte, ailleurs que sur un pin ou sur sa
    /// position. Un double toucher (zoom) ne lève rien ; le signal arrive donc
    /// une fois le délai du double toucher passé.
    /// </summary>
    public event EventHandler<MapCoordinate>? MapTapped;

    /// <summary>Réservé aux handlers : signale le point touché.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void SendMapTapped(MapCoordinate coordinate) => MapTapped?.Invoke(this, coordinate);

    /// <summary>Propriété liable de <see cref="TileLayer"/>.</summary>
    public static readonly BindableProperty TileLayerProperty = BindableProperty.Create(
        nameof(TileLayer), typeof(MapTileLayer), typeof(NativeMapView));

    /// <summary>
    /// Calque de tuiles affiché au-dessus du fond de carte et sous les pins ;
    /// null (défaut) : aucun. Affecter un autre calque remplace le précédent,
    /// null le retire. <see cref="TilesLoaded"/> est levé quand les tuiles d'un
    /// calque tout juste posé sont chargées.
    /// </summary>
    public MapTileLayer? TileLayer
    {
        get => (MapTileLayer?)GetValue(TileLayerProperty);
        set => SetValue(TileLayerProperty, value);
    }

    /// <summary>
    /// Les tuiles attendues sont à l'écran : celles d'un <see cref="TileLayer"/>
    /// tout juste posé, ou celles de la zone d'arrivée après
    /// <see cref="WatchTileLoading"/>. Une tuile en échec compte comme chargée.
    /// Sert typiquement à masquer un indicateur de chargement.
    /// </summary>
    public event EventHandler? TilesLoaded;

    /// <summary>true entre <see cref="WatchTileLoading"/> et le
    /// <see cref="TilesLoaded"/> qui lui répond : le handler reprend l'attente
    /// si la carte native n'existait pas encore.</summary>
    public bool IsWatchingTileLoading { get; private set; }

    /// <summary>Levé par <see cref="WatchTileLoading"/> à destination du handler.</summary>
    public event EventHandler? TileLoadingWatchRequested;

    /// <summary>
    /// À appeler juste avant un déplacement (<see cref="NavigateTo"/>) :
    /// <see cref="TilesLoaded"/> sera levé une fois la carte arrivée et les
    /// tuiles de la zone chargées, au plus tard trois secondes après l'arrivée.
    /// Si la carte ne bouge finalement pas, il est levé quand même. Sans calque,
    /// il suit simplement l'arrivée.
    /// </summary>
    public void WatchTileLoading()
    {
        IsWatchingTileLoading = true;
        TileLoadingWatchRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Réservé aux handlers : signale la fin du chargement des tuiles.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void SendTilesLoaded()
    {
        IsWatchingTileLoading = false;
        TilesLoaded?.Invoke(this, EventArgs.Empty);
    }
}
