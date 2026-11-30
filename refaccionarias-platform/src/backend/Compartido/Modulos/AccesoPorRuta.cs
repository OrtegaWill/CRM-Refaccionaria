using Microsoft.AspNetCore.Builder;

namespace Plataforma.Compartido.Modulos;

/// <summary>Metadato que se pega a cada ruta con su acceso. Lo lee el verificador de arranque.</summary>
public sealed record MetadatoAcceso(AccesoRuta Acceso);

/// <summary>Forma de declarar el acceso de una ruta al mapearla. Sin una de las dos, el servidor no arranca.</summary>
public static class AccesoPorRutaExtensiones
{
    public static TBuilder RequierePermiso<TBuilder>(this TBuilder ruta, string permiso)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permiso);
        return ruta.WithMetadata(new MetadatoAcceso(AccesoRuta.ConPermiso(permiso)));
    }

    public static TBuilder SinSesion<TBuilder>(this TBuilder ruta)
        where TBuilder : IEndpointConventionBuilder =>
        ruta.WithMetadata(new MetadatoAcceso(AccesoRuta.SinSesionExpresa));
}
