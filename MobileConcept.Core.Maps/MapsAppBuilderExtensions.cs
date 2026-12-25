namespace MobileConcept.Core.Maps;

/// <summary>Enregistrement du composant carte dans une app MAUI.</summary>
public static class MapsAppBuilderExtensions
{
    /// <summary>
    /// Enregistre les handlers de <see cref="NativeMapView"/> : MapKit sur iOS,
    /// Google Maps sur Android. Une app qui dérive ces handlers enregistre les
    /// siens à la place, pour son propre contrôle.
    /// </summary>
    public static MauiAppBuilder UseMobileConceptMaps(this MauiAppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ConfigureMauiHandlers(handlers =>
        {
#if IOS
            handlers.AddHandler<NativeMapView, MapKitMapHandler<NativeMapView>>();
#elif ANDROID
            handlers.AddHandler<NativeMapView, GoogleMapHandler<NativeMapView>>();
#endif
        });
        return builder;
    }
}
