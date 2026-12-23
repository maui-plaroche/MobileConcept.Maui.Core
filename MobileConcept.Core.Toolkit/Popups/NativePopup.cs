namespace MobileConcept.Core.Toolkit.Popups;

/// <summary>Réglages d'affichage d'une <see cref="NativePopup"/>.</summary>
public sealed class NativePopupOptions
{
    /// <summary>true : un tap en dehors du contenu (et le bouton retour Android)
    /// ferme la popup. false (défaut) : popup bloquante, fermée uniquement par
    /// <see cref="INativePopup.CloseAsync"/>.</summary>
    public bool DismissOnOutsideTap { get; init; }

    /// <summary>Opacité du voile noir posé derrière le contenu (0 = aucun, 1 = opaque).</summary>
    public double OverlayOpacity { get; init; } = 0.45;

    /// <summary>Marge minimale entre le contenu et les bords de l'écran.</summary>
    public Thickness Margin { get; init; } = new(16);
}

/// <summary>Popup affichée par <see cref="NativePopup.Show"/>.</summary>
public interface INativePopup
{
    /// <summary>true tant que la popup est à l'écran.</summary>
    bool IsOpen { get; }

    /// <summary>Levé une seule fois quand la popup a quitté l'écran, quelle qu'en
    /// soit la cause (<see cref="CloseAsync"/>, tap extérieur, retour Android,
    /// fermeture de l'écran qui la portait).</summary>
    event EventHandler? Closed;

    /// <summary>Ferme la popup. Sans effet si elle est déjà fermée.</summary>
    Task CloseAsync();
}

/// <summary>
/// Affiche une vue MAUI quelconque dans une fenêtre modale native : un
/// <c>Dialog</c> sur Android, un contrôleur présenté par-dessus tout l'écran sur iOS.
///
/// La popup n'entre PAS dans la navigation MAUI : la page en dessous ne reçoit ni
/// OnDisappearing ni OnAppearing, et l'affichage fonctionne aussi au-dessus d'une
/// page modale ou d'une feuille du bas déjà présentée. Seules des API publiques
/// de MAUI sont utilisées (ToPlatform + mise en page par un Grid), ce qui évite
/// la dépendance à une version précise de MAUI.
///
/// Le contenu est centré ou aligné selon ses propres HorizontalOptions /
/// VerticalOptions ; il garde sa taille demandée (WidthRequest, etc.).
/// </summary>
public static partial class NativePopup
{
    /// <summary>Affiche <paramref name="content"/> au-dessus de l'écran courant.
    /// À appeler sur le thread principal.</summary>
    /// <param name="host">Page courante : fournit le contexte MAUI, la fenêtre et
    /// les ressources (styles, thème) héritées par le contenu.</param>
    /// <param name="content">Vue à afficher ; elle ne doit pas déjà avoir de parent.</param>
    /// <param name="options">Réglages ; valeurs par défaut si null.</param>
    /// <exception cref="InvalidOperationException">Appel hors thread principal,
    /// contenu déjà attaché, ou aucun écran sur lequel présenter la popup.</exception>
    public static INativePopup Show(Page host, View content, NativePopupOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(content);
        if (!MainThread.IsMainThread)
            throw new InvalidOperationException("NativePopup.Show doit être appelé sur le thread principal.");
        if (content.Parent is not null)
            throw new InvalidOperationException("Le contenu de la popup a déjà un parent.");

        options ??= new NativePopupOptions();
        var mauiContext = host.Handler?.MauiContext
            ?? Application.Current?.Windows.FirstOrDefault()?.Handler?.MauiContext
            ?? throw new InvalidOperationException("Aucun contexte MAUI : la page n'est pas affichée.");

        // Racine MAUI plein écran : c'est le moteur de mise en page de MAUI qui
        // mesure et place le contenu, exactement comme dans une page.
        var root = new Grid { Padding = options.Margin };
        root.Children.Add(content);
        root.Parent = host;

        PopupBase popup;
        try
        {
            popup = PlatformShow(host, root, mauiContext, options);
        }
        catch
        {
            PopupBase.Detach(root);
            throw;
        }

        if (options.DismissOnOutsideTap)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, e) =>
            {
                // Le tap remonte aussi depuis le contenu : on ne ferme que s'il est en dehors.
                if (e.GetPosition(content) is { } p
                    && p.X >= 0 && p.Y >= 0 && p.X <= content.Width && p.Y <= content.Height)
                    return;
                _ = popup.CloseAsync();
            };
            root.GestureRecognizers.Add(tap);
        }
        return popup;
    }

    private static partial PopupBase PlatformShow(Page host, Grid root, IMauiContext mauiContext, NativePopupOptions options);

    /// <summary>Partie commune aux deux plateformes : état, événement, nettoyage.</summary>
    internal abstract class PopupBase(Grid root) : INativePopup
    {
        private bool _closed;

        public bool IsOpen => !_closed;

        public event EventHandler? Closed;

        public abstract Task CloseAsync();

        /// <summary>À appeler quand la fenêtre native a disparu (une ou plusieurs fois).</summary>
        protected void NotifyClosed()
        {
            if (_closed) return;
            _closed = true;
            Detach(root);
            Closed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Libère les vues natives et rend le contenu à l'appelant.</summary>
        internal static void Detach(Grid root)
        {
            try { root.DisconnectHandlers(); } catch (Exception) { /* vues déjà libérées */ }
            root.Children.Clear();
            root.Parent = null;
        }
    }
}
