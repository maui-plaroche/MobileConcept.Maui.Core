#if IOS
using CoreGraphics;
using MapKit;
using UIKit;

namespace MobileConcept.Core.Maps;

/// <summary>
/// <see cref="MKMapView"/> qui peut rester bord à bord sous la barre d'état.
/// <para>
/// Compilée avec le SDK iOS 27 (Xcode 27), une carte MapKit qui passe sous la
/// barre d'état reçoit un bandeau flouté de la hauteur de la zone sûre : le
/// « scroll edge effect » d'UIKit, que MapKit pose lui-même à l'intérieur de la
/// carte. Ignorer la zone sûre ne l'enlève pas : la carte est bien en plein
/// écran, c'est un calque dessiné par-dessus ses tuiles.
/// </para>
/// <para>
/// Aucune API publique ne règle cet effet sur <see cref="MKMapView"/>
/// (<c>topEdgeEffect</c> n'existe que sur <see cref="UIScrollView"/>, et la carte
/// n'en est pas une). Tant que <see cref="HidesScrollEdgeEffect"/> vaut true,
/// cette classe masque donc les vues de l'effet après chaque mise en page :
/// masquées une seule fois, la passe de mise en page suivante les réaffiche
/// (constaté sur iOS 27.2).
/// </para>
/// </summary>
/// <remarks>
/// Les vues sont repérées par leur nom de classe interne (voir
/// <see cref="MapScrollEdgeEffect"/>). Si Apple le renomme, le bandeau revient,
/// sans autre effet. Sans objet avant iOS 26 et pour une app compilée avec un
/// SDK antérieur à iOS 27 : il n'y a alors rien à masquer.
/// </remarks>
public class EdgeToEdgeMapView : MKMapView
{
    private bool _hidesScrollEdgeEffect = true;

    /// <summary>Crée la carte sans cadre (cas d'un handler MAUI, qui la dimensionne).</summary>
    public EdgeToEdgeMapView() { }

    /// <summary>Crée la carte avec un cadre initial.</summary>
    public EdgeToEdgeMapView(CGRect frame) : base(frame) { }

    /// <summary>true (défaut) : le bandeau sous la barre d'état est masqué.
    /// false : il est rendu au système, la carte se comporte comme une
    /// <see cref="MKMapView"/> ordinaire.</summary>
    public bool HidesScrollEdgeEffect
    {
        get => _hidesScrollEdgeEffect;
        set
        {
            if (_hidesScrollEdgeEffect == value) return;
            _hidesScrollEdgeEffect = value;
            if (value) MapScrollEdgeEffect.Hide(this);
            else MapScrollEdgeEffect.Show(this);
        }
    }

    /// <inheritdoc />
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (_hidesScrollEdgeEffect) MapScrollEdgeEffect.Hide(this);
    }
}

/// <summary>
/// Masque ou réaffiche le « scroll edge effect » qu'une carte MapKit dessine
/// sous la barre d'état quand l'app est compilée avec le SDK iOS 27. Utilisé par
/// <see cref="EdgeToEdgeMapView"/> ; exposé pour les cartes qui dérivent déjà
/// d'une autre sous-classe de <see cref="MKMapView"/>.
/// </summary>
public static class MapScrollEdgeEffect
{
    /// <summary>Fragment commun aux noms de classe des deux vues de l'effet
    /// (<c>UIKit.ScrollEdgeEffectView</c> et sa <c>BackdropView</c>).</summary>
    private const string EffectClassMarker = "ScrollEdgeEffect";

    /// <summary>Profondeur de recherche : MKMapView › vue de contenu › conteneur ›
    /// vue d'effet.</summary>
    private const int MaxDepth = 2;

    /// <summary>
    /// Masque les vues de l'effet présentes dans <paramref name="mapView"/>.
    /// À appeler après chaque mise en page de la carte (dans
    /// <c>LayoutSubviews</c>, après <c>base.LayoutSubviews()</c>) : un appel
    /// unique ne tient pas. N'appelle que des API publiques.
    /// </summary>
    /// <returns>Le nombre de vues d'effet trouvées (0 : rien à masquer, ou nom de
    /// classe changé par Apple).</returns>
    public static int Hide(MKMapView mapView) => SetHidden(mapView, true);

    /// <summary>Réaffiche les vues de l'effet masquées par <see cref="Hide"/>.</summary>
    /// <returns>Le nombre de vues d'effet trouvées.</returns>
    public static int Show(MKMapView mapView) => SetHidden(mapView, false);

    private static int SetHidden(MKMapView mapView, bool hidden)
    {
        ArgumentNullException.ThrowIfNull(mapView);
        // UIScrollEdgeEffect date d'iOS 26 : rien à chercher avant.
        return OperatingSystem.IsIOSVersionAtLeast(26) ? SetHidden(mapView, hidden, depth: 0) : 0;
    }

    private static int SetHidden(UIView view, bool hidden, int depth)
    {
        var found = 0;
        foreach (var child in view.Subviews)
        {
            // Les annotations (pins) peuvent être nombreuses : jamais concernées.
            if (child is MKAnnotationView) continue;

            if (child.Class.Name?.Contains(EffectClassMarker, StringComparison.Ordinal) == true)
            {
                child.Hidden = hidden;
                found++;
            }
            else if (depth < MaxDepth)
            {
                found += SetHidden(child, hidden, depth + 1);
            }
        }
        return found;
    }
}
#endif
