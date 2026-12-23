#if ANDROID
using Android.Graphics.Drawables;
using Android.Views;
using Microsoft.Maui.Platform;
using ADialog = Android.App.Dialog;
using AColor = Android.Graphics.Color;

namespace MobileConcept.Core.Toolkit.Popups;

public static partial class NativePopup
{
    private static partial PopupBase PlatformShow(Page host, Grid root, IMauiContext mauiContext, NativePopupOptions options)
    {
        var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        if (activity is null || activity.IsFinishing || activity.IsDestroyed)
            throw new InvalidOperationException("Aucune activité Android active pour afficher la popup.");

        var native = root.ToPlatform(mauiContext);

        var dialog = new ADialog(activity);
        dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
        dialog.SetContentView(native, new ViewGroup.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        // Non annulable = ni tap extérieur ni bouton retour (le tap extérieur
        // autorisé est géré par la racine MAUI, la fenêtre couvrant tout l'écran).
        dialog.SetCancelable(options.DismissOnOutsideTap);
        dialog.SetCanceledOnTouchOutside(false);

        if (dialog.Window is { } window)
        {
            window.SetBackgroundDrawable(new ColorDrawable(AColor.Transparent));
            window.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent);
            // Voile système : il couvre aussi la barre d'état et la barre de navigation.
            window.AddFlags(WindowManagerFlags.DimBehind);
            window.SetDimAmount((float)Math.Clamp(options.OverlayOpacity, 0, 1));
        }

        var popup = new AndroidPopup(root, dialog);
        dialog.Show();
        return popup;
    }

    private sealed class AndroidPopup : PopupBase
    {
        private readonly ADialog _dialog;

        public AndroidPopup(Grid root, ADialog dialog) : base(root)
        {
            _dialog = dialog;
            _dialog.DismissEvent += OnDismissed;
        }

        public override Task CloseAsync()
        {
            if (IsOpen)
            {
                try { if (_dialog.IsShowing) _dialog.Dismiss(); }
                catch (Exception) { /* activité déjà détruite : la fenêtre n'existe plus */ }
                OnDismissed(this, EventArgs.Empty);
            }
            return Task.CompletedTask;
        }

        private void OnDismissed(object? sender, EventArgs e)
        {
            _dialog.DismissEvent -= OnDismissed;
            NotifyClosed();
        }
    }
}
#endif
