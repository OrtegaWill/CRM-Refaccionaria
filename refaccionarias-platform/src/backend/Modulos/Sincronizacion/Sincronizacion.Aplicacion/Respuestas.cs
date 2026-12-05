using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Una PC en listas y consultas (SPEC-SYN-001 §5, precisiones del contrato).</summary>
public sealed record DescripcionDto(string? Navegador, string? Sistema);

public sealed record DispositivoDto(
    Guid Id,
    string Nombre,
    string Tipo,
    string Estado,
    Guid SucursalId,
    DescripcionDto Descripcion,
    DateTimeOffset? ActivadaEn,
    DateTimeOffset? UltimaActividadEn,
    int Version)
{
    public static DispositivoDto De(Dispositivo d) => new(
        d.Id,
        d.Nombre,
        d.Tipo,
        Dispositivo.NombreDeEstado(d.Estado),
        d.SucursalId,
        new DescripcionDto(d.Navegador, d.Sistema),
        d.ActivadaEn,
        d.UltimaActividadEn,
        d.Version);
}

/// <summary>El código de activación en claro: se entrega una sola vez.</summary>
public sealed record CodigoGeneradoDto(string Codigo, DateTimeOffset VenceEn);

public sealed record SucursalActivadaDto(Guid Id, string Codigo, string Nombre);

public sealed record ActivacionDto(Guid DispositivoId, SucursalActivadaDto Sucursal, string Tipo);

public sealed record DesafioDto(string Desafio, DateTimeOffset VenceEn);

/// <summary>Resultado de activar: la activación, o el rechazo uniforme. Un rechazo no es un fallo: el intento se guarda.</summary>
public sealed record ResultadoDeActivacion(ActivacionDto? Activacion)
{
    public bool Activada => Activacion is not null;

    public static ResultadoDeActivacion Rechazada { get; } = new((ActivacionDto?)null);
}

/// <summary>Resultado de pedir un desafío: el desafío, o el 403 (con el motivo si la PC está registrada).</summary>
public sealed record ResultadoDeDesafio(DesafioDto? Desafio, string? Motivo)
{
    public bool Emitido => Desafio is not null;

    /// <summary>No se emitió porque el origen llegó al límite de desafíos sin contestar (DEC-212, N-06).</summary>
    public bool Limitado { get; private init; }

    public static ResultadoDeDesafio PorLimite { get; } = new(null, null) { Limitado = true };
}

/// <summary>Estado de la conexión para la barra superior (SPEC-SYN-001 §5). Sin central configurado, <c>central</c> vale <c>no-configurado</c>.</summary>
public sealed record EstadoDeConexionDto(string Internet, string Central);

/// <summary>La PC registrada por el comando del servidor y su código en claro.</summary>
public sealed record PrimeraPcDto(Guid DispositivoId, string Nombre, string Tipo, string SucursalCodigo, string Codigo, DateTimeOffset VenceEn);

/// <summary>Resultado del comando de la primera PC.</summary>
public enum RechazoDePrimeraPc
{
    Ninguno,
    SinSucursal,
    SucursalAmbigua,
    NecesitaConfirmacion,
}

public sealed record ResultadoDePrimeraPc(PrimeraPcDto? Pc, RechazoDePrimeraPc Rechazo, IReadOnlyList<string> Sucursales)
{
    public static ResultadoDePrimeraPc Registrada(PrimeraPcDto pc) => new(pc, RechazoDePrimeraPc.Ninguno, []);

    public static ResultadoDePrimeraPc Rechazada(RechazoDePrimeraPc rechazo, IReadOnlyList<string>? sucursales = null) => new(null, rechazo, sucursales ?? []);
}
