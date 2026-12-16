using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Terceros.Aplicacion.Sincronizacion;

/// <summary>
/// Terceros por el flujo de cambios hacia las sucursales (SPEC-SYN-002 §8.8 y §9.1; IT-668). El cambio es el mismo evento <c>ter.tercero.creado</c> o <c>.actualizado</c>, con
/// el mismo tipo, versión y cuerpo (la foto completa del registro): la sucursal lo escribe con el mismo <see cref="AplicadorDeTerceros"/> que usa el central.
/// <para>Fuera (ficha): unidades, condiciones y línea de crédito como dato del central, saldo consolidado y fusión (no existe en TER, SPEC-TER-001 §2: V1).</para>
/// </summary>
public static class CambiosDeTerceros
{
    public static IReadOnlyList<string> Tipos { get; } = [EventosDeTerceros.TerceroCreado, EventosDeTerceros.TerceroActualizado];

    public static int Version => RegistroDeCambios.VersionDeEvento;

    /// <summary>Entidad y acciones de la bitácora de la sucursal (§9.1: las dos ediciones quedan en bitácora).</summary>
    public const string Entidad = "ter_tercero";

    public const string AccionAplicado = "cambio_del_central";

    public const string AccionDescartado = "cambio_del_central_descartado";

    internal sealed record Encabezado(Guid TerceroId, int Version, DateTime CreadoEn, DateTime? ActualizadoEn);

    /// <summary>Lo que se compara de la foto: identificador, versión y fechas. Nulo si el cuerpo no se puede leer.</summary>
    internal static Encabezado? Leer(string datos)
    {
        try
        {
            var c = JsonElement.Parse(datos);
            var actualizado = c.TryGetProperty("actualizadoEn", out var a) && a.ValueKind != JsonValueKind.Null ? Utiles.Truncar(a.GetDateTimeOffset().ToUniversalTime()).UtcDateTime : (DateTime?)null;
            return new Encabezado(
                c.GetProperty("terceroId").GetGuid(), c.GetProperty("version").GetInt32(), Utiles.Truncar(c.GetProperty("creadoEn").GetDateTimeOffset().ToUniversalTime()).UtcDateTime, actualizado);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    internal sealed record Guardado(Guid Empresa, int Version, DateTime CreadoEn, DateTime? ActualizadoEn);

    /// <summary>La fila guardada del tercero, bloqueada (el mismo orden que el aplicador: el tercero primero); nula si no está.</summary>
    internal static async Task<Guardado?> GuardadoAsync(ComandosSql sql, Guid id, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT empresa_id, version, creado_en, actualizado_en FROM ter_tercero WHERE id = @id FOR UPDATE",
            l => new Guardado(
                l.GetGuid(0), Convert.ToInt32(l.GetValue(1), CultureInfo.InvariantCulture), DateTime.SpecifyKind(l.GetDateTime(2), DateTimeKind.Utc),
                l.IsDBNull(3) ? null : DateTime.SpecifyKind(l.GetDateTime(3), DateTimeKind.Utc)),
            ct, ("@id", id));
        return filas.Count == 0 ? null : filas[0];
    }
}

/// <summary>
/// En el central: aplica los eventos <c>ter.*</c> con <see cref="AplicadorDeTerceros"/> y, si la foto de un tercero quedó escrita (ganó la versión), registra el mismo cambio para
/// cada sucursal de la empresa con enlace no revocado, sin la de origen (§8.8; <see cref="IRegistroDeCambios.DestinosAsync"/>), en la misma transacción: si se revierte, no queda
/// ningún cambio. Una foto vieja o repetida no se reenvía. Otra empresa nunca es destino: los destinos son los de la empresa del sobre.
/// </summary>
public sealed class CambiosDeTercerosEnElCentral(AplicadorDeTerceros aplicador, IRegistroDeCambios registro, ComandosSql sql) : IAplicadorDeEvento
{
    public IReadOnlyList<string> Tipos => aplicador.Tipos;

    public IReadOnlyList<int> Versiones => aplicador.Versiones;

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre) => aplicador.Claves(sobre);

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        var encabezado = CambiosDeTerceros.Tipos.Contains(sobre.Tipo) && sobre.Version == CambiosDeTerceros.Version ? CambiosDeTerceros.Leer(sobre.Datos) : null;
        if (encabezado is null)
        {
            return await aplicador.AplicarAsync(sobre, cancelacion);
        }

        // Antes de aplicar, con bloqueo: así otra sucursal que escribe el mismo tercero a la vez no hace parecer escrita una foto que perdió.
        var antes = await CambiosDeTerceros.GuardadoAsync(sql, encabezado.TerceroId, cancelacion);
        var resultado = await aplicador.AplicarAsync(sobre, cancelacion);
        if (resultado.Tipo != TipoDeAplicacion.Aplicado || (antes is not null && antes.Version >= encabezado.Version))
        {
            return resultado;
        }

        var despues = await CambiosDeTerceros.GuardadoAsync(sql, encabezado.TerceroId, cancelacion);
        if (despues is null || despues.Empresa != sobre.EmpresaId || despues.Version != encabezado.Version)
        {
            return resultado;
        }

        foreach (var destino in await registro.DestinosAsync(sobre.EmpresaId, sobre.SucursalId, cancelacion))
        {
            _ = await registro.RegistrarAsync(sobre.EmpresaId, destino, sobre.Tipo, sobre.Version, sobre.Datos, cancelacion);
        }

        return resultado;
    }
}

/// <summary>
/// En la sucursal: aplica el tercero que bajó del central (§8.8; IT-668), en la transacción que abre SYN, sin publicar eventos (no hay eco). Escribe la foto con
/// <see cref="AplicadorDeTerceros"/>: gana la versión mayor, los hijos se reescriben por su identificador (aplicar dos veces no duplica) y lo que falta es <c>Falta</c>, que detiene
/// el flujo y se reintenta (D2, nunca se descarta). D1: si la sucursal ya tiene una versión igual o mayor distinta de la foto (una edición local), la local se queda y el cambio
/// queda en bitácora como descartado, con las dos versiones; su evento ya va al central. La misma foto otra vez no cambia nada ni deja bitácora.
/// </summary>
public sealed class AplicadorDeCambiosDeTerceros(AplicadorDeTerceros aplicador, ComandosSql sql, IConexionOperacion operacion, IReloj reloj) : IAplicadorDeCambio
{
    public IReadOnlyList<string> Tipos => CambiosDeTerceros.Tipos;

    public IReadOnlyList<int> Versiones { get; } = [CambiosDeTerceros.Version];

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeCambio cambio, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cambio);
        if (CambiosDeTerceros.Leer(cambio.Datos) is not { } recibido)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo del cambio {cambio.Tipo} no es válido.");
        }

        var local = await CambiosDeTerceros.GuardadoAsync(sql, recibido.TerceroId, cancelacion);
        if (local is not null && local.Empresa != cambio.EmpresaId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento("ter.tercero", recibido.TerceroId));
        }

        if (local is not null && local.Version >= recibido.Version)
        {
            if (local.Version == recibido.Version && local.CreadoEn == recibido.CreadoEn && local.ActualizadoEn == recibido.ActualizadoEn)
            {
                return ResultadoDeAplicacion.Aplicado;
            }

            await BitacoraAsync(cambio, recibido.TerceroId, CambiosDeTerceros.AccionDescartado, local.Version, recibido.Version, cancelacion);
            return ResultadoDeAplicacion.Aplicado;
        }

        var sobre = new SobreDeEvento(
            cambio.Id, cambio.Tipo, cambio.Version, cambio.OrganizacionId, cambio.EmpresaId, cambio.SucursalId, null, null, cambio.Id, 1, cambio.Cursor, cambio.Ocurrio, cambio.Datos);
        var resultado = await aplicador.AplicarAsync(sobre, cancelacion);
        if (resultado.Tipo == TipoDeAplicacion.Aplicado)
        {
            await BitacoraAsync(cambio, recibido.TerceroId, CambiosDeTerceros.AccionAplicado, local?.Version, recibido.Version, cancelacion);
        }

        return resultado;
    }

    private Task BitacoraAsync(SobreDeCambio cambio, Guid terceroId, string accion, int? versionLocal, int versionRecibida, CancellationToken ct) =>
        EscritorDeBitacora.EscribirAsync(
            operacion, CambiosDeTerceros.Entidad, terceroId, accion,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["version"] = versionLocal }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["version"] = versionRecibida, ["cambioId"] = cambio.Id, ["cursor"] = cambio.Cursor }),
            null, null, null, ct, empresaId: cambio.EmpresaId, sucursalId: cambio.SucursalId, ahora: reloj.Ahora);
}
