#if IOS
using CoreGraphics;
using MapKit;
using UIKit;

namespace MobileConcept.Core.Toolkit.Maps;

/// <summary>
/// <see cref="MKMapView"/> qui reste bord à bord sous la barre d'état.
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
/// n'en est pas une). Cette classe masque donc les vues de l'effet après chaque
/// mise en page : masquées une seule fois, la passe de mise en page suivante les
/// réaffiche (constaté sur iOS 27.2).
/// </para>
/// <para>
/// À utiliser à la place de <see cref="MKMapView"/> dans un handler :
/// <c>protected override MKMapView CreatePlatformView() => new EdgeToEdgeMapView();</c>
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
    /// <summary>Crée la carte sans cadre (cas d'un handler MAUI, qui la dimensionne).</summary>
    public EdgeToEdgeMapView() { }

    /// <summary>Crée la carte avec un cadre initial.</summary>
    public EdgeToEdgeMapView(CGRect frame) : base(frame) { }

    /// <inheritdoc />
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        MapScrollEdgeEffect.Hide(this);
    }
}

/// <summary>
/// Masque le « scroll edge effect » qu'une carte MapKit dessine sous la barre
/// d'état quand l'app est compilée avec le SDK iOS 27. Utilisé par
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
    public static int Hide(MKMapView mapView)
    {
        ArgumentNullException.ThrowIfNull(mapView);
        // UIScrollEdgeEffect date d'iOS 26 : rien à chercher avant.
        return OperatingSystem.IsIOSVersionAtLeast(26) ? Hide(mapView, depth: 0) : 0;
    }

    private static int Hide(UIView view, int depth)
    {
        var found = 0;
        foreach (var child in view.Subviews)
        {
            // Les annotations (pins) peuvent être nombreuses : jamais concernées.
            if (child is MKAnnotationView) continue;

            if (child.Class.Name?.Contains(EffectClassMarker, StringComparison.Ordinal) == true)
            {
                child.Hidden = true;
                found++;
            }
            else if (depth < MaxDepth)
            {
                found += Hide(child, depth + 1);
            }
        }
        return found;
    }
}
#endif
