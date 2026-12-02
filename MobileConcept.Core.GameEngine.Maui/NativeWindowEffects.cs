using System.Numerics;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform;
using SkiaSharp;

namespace MobileConcept.Core.GameEngine.Maui;

public interface IWindowEffects
{
    /// <summary>Position normalisée dans la fenêtre [0,1]. Appeler sur le thread UI.</summary>
    void Play(Window window, EffectPreset effect, Vector2 position);
    void Clear(Window window);
    bool ReducedMotion { get; set; }
}

/// <summary>Overlay non interactif attaché à la fenêtre explicitement fournie, jamais à une fenêtre globale.</summary>
public sealed class NativeWindowEffects : IWindowEffects, IDisposable
{
    private readonly Dictionary<Window, Overlay> overlays = new();
    private bool reducedMotion;
    public bool ReducedMotion
    {
        get => reducedMotion;
        set { EnsureMainThread(); reducedMotion = value; if (value) Dispose(); }
    }
    public void Play(Window window, EffectPreset effect, Vector2 position)
    {
        EnsureMainThread();
        if (ReducedMotion) return;
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || position.X < 0 || position.X > 1 || position.Y < 0 || position.Y > 1)
            throw new ArgumentOutOfRangeException(nameof(position));
        // Une salve de plus sur la couche déjà en place : plusieurs effets se superposent (feu d'artifice) au lieu que
        // chacun efface le précédent.
        if (!overlays.TryGetValue(window, out var overlay))
        {
            overlay = new Overlay(window, () => Clear(window));
            overlays.Add(window, overlay);
            try { overlay.Attach(); }
            catch { Clear(window); throw; }
        }
        overlay.Add(effect, position);
    }
    public void Clear(Window window)
    {
        EnsureMainThread();
        if (overlays.Remove(window, out var overlay)) overlay.Dispose();
    }
    public void Dispose()
    {
        EnsureMainThread();
        foreach (var window in overlays.Keys.ToArray()) Clear(window);
    }
    private static void EnsureMainThread()
    {
        if (!MainThread.IsMainThread) throw new InvalidOperationException("Les effets natifs doivent être pilotés sur le thread UI.");
    }

    private sealed class Overlay : IGameScene
    {
        private readonly Window window;
        private readonly Action completed;
        private readonly ParticleSystem particles = new(600);   // six salves de victoire en même temps
        private readonly List<(EffectPreset Effect, Vector2 Position)> pending = new();
        private readonly GameCanvasView view;
        private bool emitted, disposed, completionQueued;
        private float elapsed;
#if IOS
        private UIKit.UIView? native;
#elif ANDROID
        private Android.Views.View? native;
#endif
        public Overlay(Window window, Action completed)
        {
            this.window = window; this.completed = completed;
            view = new GameCanvasView { Scene = this, InputTransparent = true, BackgroundColor = Colors.Transparent };
            view.FrameAdvanced += OnFrame;
        }
        public void Attach()
        {
            var context = window.Handler?.MauiContext ?? throw new InvalidOperationException("La fenêtre doit être attachée.");
#if IOS
            var host = window.Handler!.PlatformView as UIKit.UIWindow
                ?? throw new InvalidOperationException("UIWindow introuvable.");
            native = view.ToPlatform(context);
            native.Frame = host.Bounds;
            native.AutoresizingMask = UIKit.UIViewAutoresizing.FlexibleWidth | UIKit.UIViewAutoresizing.FlexibleHeight;
            native.UserInteractionEnabled = false;
            native.Opaque = false;
            native.BackgroundColor = UIKit.UIColor.Clear;
            host.AddSubview(native);
            Fit(host.Bounds.Width, host.Bounds.Height);
#elif ANDROID
            var activity = window.Handler!.PlatformView as Android.App.Activity
                ?? throw new InvalidOperationException("Activity de la fenêtre introuvable.");
            var host = activity.Window?.DecorView as Android.Views.ViewGroup
                ?? throw new InvalidOperationException("DecorView introuvable.");
            native = view.ToPlatform(context);
            native.Clickable = false; native.Focusable = false;
            native.ImportantForAccessibility = Android.Views.ImportantForAccessibility.NoHideDescendants;
            host.AddView(native, new Android.Views.ViewGroup.LayoutParams(-1, -1));
            double density = Math.Max(1, activity.Resources?.DisplayMetrics?.Density ?? 1);
            Fit(host.Width / density, host.Height / density);
#else
            throw new PlatformNotSupportedException();
#endif
            window.Deactivated += OnHidden;
            window.Stopped += OnHidden;
            window.Destroying += OnHidden;
            view.Start();
        }
        /// <summary>
        /// La vue MAUI n'a pas de parent MAUI pour la mesurer et la placer : sans cet appel, elle garde une taille nulle,
        /// son canevas aussi, et rien n'est dessiné (constaté sur Android le 2 décembre 2026 : aucun confetti).
        /// </summary>
        private void Fit(double width, double height)
        {
            if (width <= 0 || height <= 0) return;
            ((Microsoft.Maui.IView)view).Measure(width, height);
            ((Microsoft.Maui.IView)view).Arrange(new Microsoft.Maui.Graphics.Rect(0, 0, width, height));
        }
        /// <summary>Ajoute une salve, émise à la prochaine image ; le délai de fin repart.</summary>
        public void Add(EffectPreset effect, Vector2 position) { pending.Add((effect, position)); elapsed = 0; }
        private void OnHidden(object? sender, EventArgs e) => completed();
        private void OnFrame(object? sender, EventArgs e)
        {
            // Délai borné même si aucun PaintSurface n'arrive (fenêtre invisible).
            if (!completionQueued && ((emitted && pending.Count == 0 && particles.Count == 0) || elapsed > 4))
            {
                completionQueued = true;
                view.Dispatcher.Dispatch(() => { if (!disposed) completed(); });
            }
        }
        public void Update(float dt) { elapsed += dt; particles.Update(dt); }
        public void Render(SKCanvas canvas, SKSize viewport)
        {
            if (pending.Count > 0 && viewport.Width > 0 && viewport.Height > 0)
            {
                foreach (var (effect, position) in pending) particles.Emit(effect, new(position.X * viewport.Width, position.Y * viewport.Height));
                pending.Clear(); emitted = true;
            }
            particles.Draw(canvas);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            window.Deactivated -= OnHidden; window.Stopped -= OnHidden; window.Destroying -= OnHidden;
            view.FrameAdvanced -= OnFrame;
            view.Stop();
#if IOS
            native?.RemoveFromSuperview();
#elif ANDROID
            if (native?.Parent is Android.Views.ViewGroup parent) parent.RemoveView(native);
#endif
            view.Dispose(); native = null; particles.Dispose();
        }
    }
}
