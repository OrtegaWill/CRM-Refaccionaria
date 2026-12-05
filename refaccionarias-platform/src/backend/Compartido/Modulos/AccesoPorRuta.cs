using Microsoft.AspNetCore.Builder;

namespace Plataforma.Compartido.Modulos;

/// <summary>Metadato que se pega a cada ruta con su acceso. Lo lee el verificador de arranque.</summary>
public sealed record MetadatoAcceso(AccesoRuta Acceso);

/// <summary>
/// El módulo al que pertenece una ruta, declarado por el anfitrión en el grupo donde la mapea (<c>/api/v1/{modulo}</c>). El canal lo lee
/// de aquí y no del texto de la URL (SC-011). Una ruta sin este metadato no pasa el paso de tipo de PC.
/// </summary>
public sealed record MetadatoDeModulo(string Codigo);

/// <summary>
/// Marca de lectura histórica (SPEC-CORE-002, D-12; DEC-212, N-13): con el módulo de la ruta deshabilitado, el canal deja pasar solo las
/// rutas <c>GET</c> con esta marca. No sustituye al acceso: la ruta sigue declarando <c>ConPermiso</c> o <c>ConSesion</c>, y la marca solo
/// salta la comprobación del módulo. El arranque la rechaza en una ruta que no sea <c>GET</c> y en las de CORE y SYN.
/// </summary>
public sealed record MetadatoLecturaHistorica;

/// <summary>Forma de declarar el acceso de una ruta al mapearla. Sin una de las dos, el servidor no arranca.</summary>
public static class AccesoPorRutaExtensiones
{
    public static TBuilder ConPermiso<TBuilder>(this TBuilder ruta, string permiso)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permiso);
        return ruta.WithMetadata(new MetadatoAcceso(AccesoRuta.ConPermiso(permiso)));
    }

    /// <summary>
    /// La ruta exige una sesión válida y ningún permiso concreto. Con <paramref name="permiteConCambioDeContrasenaPendiente"/>
    /// sigue disponible mientras el usuario deba cambiar su contraseña (cambiarla, cerrar sesión, ver sus permisos).
    /// </summary>
    public static TBuilder ConSesion<TBuilder>(this TBuilder ruta, bool permiteConCambioDeContrasenaPendiente = false)
        where TBuilder : IEndpointConventionBuilder =>
        ruta.WithMetadata(new MetadatoAcceso(AccesoRuta.ConSesionSola(permiteConCambioDeContrasenaPendiente)));

    /// <summary>
    /// La ruta <c>GET</c> sigue disponible con su módulo deshabilitado, para consultar lo ya registrado (lista aprobada por DEC-212).
    /// Una ruta nueva nace sin esta marca y, por tanto, negada con el módulo apagado.
    /// </summary>
    public static TBuilder LecturaHistorica<TBuilder>(this TBuilder ruta)
        where TBuilder : IEndpointConventionBuilder =>
        ruta.WithMetadata(new MetadatoLecturaHistorica());

    public static TBuilder SinSesion<TBuilder>(this TBuilder ruta)
        where TBuilder : IEndpointConventionBuilder =>
        ruta.WithMetadata(new MetadatoAcceso(AccesoRuta.SinSesionExpresa));
}

/// <summary>
/// Marca una ruta que crea o cambia un documento y por eso acepta el encabezado <c>Idempotency-Key</c> (regla dura 11; SPEC-CORE-002 §6.3).
/// El filtro del anfitrión la ejecuta dentro de una transacción y guarda la primera respuesta definitiva bajo la clave.
/// </summary>
public sealed record MetadatoIdempotente;

public static class IdempotenciaPorRutaExtensiones
{
    /// <summary>La ruta acepta <c>Idempotency-Key</c>: misma clave y mismo cuerpo devuelven la misma respuesta; otro cuerpo, 422.</summary>
    public static TBuilder Idempotente<TBuilder>(this TBuilder ruta)
        where TBuilder : IEndpointConventionBuilder =>
        ruta.WithMetadata(new MetadatoIdempotente());
}
