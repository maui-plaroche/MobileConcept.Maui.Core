#if IOS
using Microsoft.Maui.Platform;
using UIKit;

namespace MobileConcept.Core.Toolkit.Popups;

public static partial class NativePopup
{
    private static partial PopupBase PlatformShow(Page host, Grid root, IMauiContext mauiContext, NativePopupOptions options)
    {
        var presenter = TopViewController(host)
            ?? throw new InvalidOperationException("Aucun contrôleur iOS sur lequel présenter la popup.");

        var native = root.ToPlatform(mauiContext);
        var controller = new PopupViewController(native, options.OverlayOpacity);
        var popup = new IosPopup(root, controller);
        presenter.PresentViewController(controller, true, null);
        return popup;
    }

    /// <summary>Contrôleur le plus haut de la fenêtre de la page (ou de la scène
    /// active) : la popup passe ainsi au-dessus d'une page modale ou d'une
    /// feuille du bas déjà présentée.</summary>
    private static UIViewController? TopViewController(Page host)
    {
        var window = (host.Handler?.PlatformView as UIView)?.Window ?? ActiveWindow();
        var controller = window?.RootViewController;
        while (controller?.PresentedViewController is { IsBeingDismissed: false } presented)
            controller = presented;
        return controller;
    }

    private static UIWindow? ActiveWindow()
    {
        var scenes = UIApplication.SharedApplication.ConnectedScenes.ToArray();
        UIWindowScene? scene = null;
        foreach (var s in scenes)
            if (s is UIWindowScene { ActivationState: UISceneActivationState.ForegroundActive } active)
            {
                scene = active;
                break;
            }
        if (scene is null)
            foreach (var s in scenes)
                if (s is UIWindowScene any)
                {
                    scene = any;
                    break;
                }
        return scene?.KeyWindow ?? scene?.Windows.FirstOrDefault();
    }

    private sealed class PopupViewController : UIViewController
    {
        private readonly UIView _content;
        private readonly double _overlayOpacity;

        public PopupViewController(UIView content, double overlayOpacity)
        {
            _content = content;
            _overlayOpacity = Math.Clamp(overlayOpacity, 0, 1);
            // Par-dessus tout l'écran, sans retirer ce qui est en dessous.
            ModalPresentationStyle = UIModalPresentationStyle.OverFullScreen;
            ModalTransitionStyle = UIModalTransitionStyle.CrossDissolve;
        }

        /// <summary>Appelé quand le contrôleur a quitté l'écran.</summary>
        public Action? Dismissed { get; set; }

        public override void ViewDidLoad()
        {
            base.ViewDidLoad();
            if (View is not { } view) return;
            view.BackgroundColor = UIColor.Black.ColorWithAlpha((nfloat)_overlayOpacity);
            // La racine MAUI suit la taille de l'écran ; sa mise en page se fait
            // dans LayoutSubviews (mesure + placement par MAUI).
            _content.Frame = view.Bounds;
            _content.AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
            view.AddSubview(_content);
        }

        public override void ViewDidDisappear(bool animated)
        {
            base.ViewDidDisappear(animated);
            // Fermeture directe, ou fermeture de l'écran qui portait la popup.
            if (IsBeingDismissed || PresentingViewController is null || ViewIfLoaded?.Window is null)
                Dismissed?.Invoke();
        }
    }

    private sealed class IosPopup : PopupBase
    {
        private readonly PopupViewController _controller;

        public IosPopup(Grid root, PopupViewController controller) : base(root)
        {
            _controller = controller;
            _controller.Dismissed = NotifyClosed;
        }

        public override async Task CloseAsync()
        {
            if (!IsOpen) return;
            if (_controller.PresentingViewController is not null && !_controller.IsBeingDismissed)
                await _controller.DismissViewControllerAsync(true);
            NotifyClosed();
        }
    }
}
#endif
