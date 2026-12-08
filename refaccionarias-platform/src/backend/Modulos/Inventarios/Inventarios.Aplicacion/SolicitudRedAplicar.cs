using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Refleja en una sucursal lo que la otra hizo con una solicitud (SPEC-INV-003 §5.2, SC-035 D-T01, D-T03; IT-455). Recibe el sobre de <c>inv.solicitud_red.registrada|cancelada|rechazada</c> y
/// escribe solo documentos de la sucursal receptora, nunca el original de la otra (BR-CORE-002, BR-SYN-005): <c>registrada</c> crea la copia recibida (<c>inv_solicitud_red_recibida</c> y su línea) en el
/// origen; <c>cancelada</c> la marca en el origen; <c>rechazada</c> marca el original del destino. Se llama dentro de la transacción de quien aplica los cambios (INV no abre otra ni conoce a SYN).
/// Idempotente: un evento repetido no duplica la copia, y un evento que llega a un documento que ya no está <c>solicitada</c> se ignora (el primero que resolvió gana en su sucursal).
/// </summary>
public sealed class AplicarSolicitudRed(ComandosSql sql, IConceptos conceptos, IGeneradorIdentificador identificadores, IReloj reloj)
{
    public static IReadOnlyList<string> Tipos { get; } = [EventosDeInventarios.SolicitudRedRegistrada, EventosDeInventarios.SolicitudRedCancelada, EventosDeInventarios.SolicitudRedRechazada];

    public static IReadOnlyList<int> Versiones { get; } = [CargasDeEventosDeRed.Version];

    /// <param name="empresaId">Empresa de la sucursal que recibe.</param>
    /// <param name="sucursalId">Sucursal que recibe (la propia).</param>
    /// <param name="sobre">El sobre del evento tal como lo entrega el central; su <c>EmpresaId</c> y <c>SucursalId</c> son los de quien lo publicó.</param>
    /// <param name="cancelacion">Cancelación de la operación.</param>
    public async Task<ResultadoDeAplicacion> AplicarAsync(Guid empresaId, Guid sucursalId, SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (!Tipos.Contains(sobre.Tipo) || sobre.Version != CargasDeEventosDeRed.Version)
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que INV no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        if (sobre.EmpresaId != empresaId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento("core.sucursal", sobre.SucursalId));
        }

        CargaSolicitudRed? carga;
        try
        {
            carga = JsonSerializer.Deserialize<CargaSolicitudRed>(sobre.Datos, RespuestasApi.OpcionesJson);
        }
        catch (JsonException ex)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no se puede leer: " + ex.Message);
        }

        if (carga is null || string.IsNullOrWhiteSpace(carga.Folio) || carga.Lineas is null || carga.Lineas.Count == 0 || carga.Lineas.Any(l => l.Cantidad <= 0) || carga.SucursalOrigenId == carga.SucursalDestinoId)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }

        // Registrar y cancelar las publica el destino y las aplica el origen; rechazar, al revés. Un sobre que no cuadra con esa dirección no es para esta sucursal.
        var hechoDelDestino = sobre.Tipo != EventosDeInventarios.SolicitudRedRechazada;
        var emisor = hechoDelDestino ? carga.SucursalDestinoId : carga.SucursalOrigenId;
        var receptor = hechoDelDestino ? carga.SucursalOrigenId : carga.SucursalDestinoId;
        if (sobre.SucursalId != emisor)
        {
            return ResultadoDeAplicacion.Error($"El sobre de {sobre.Tipo} no viene de la sucursal que lo debe publicar.");
        }

        if (receptor != sucursalId)
        {
            return emisor == sucursalId ? ResultadoDeAplicacion.Aplicado : ResultadoDeAplicacion.Error($"El evento {sobre.Tipo} no es para esta sucursal.");
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        return sobre.Tipo switch
        {
            EventosDeInventarios.SolicitudRedRegistrada => await RegistrarAsync(empresaId, sucursalId, carga, ahora, cancelacion),
            EventosDeInventarios.SolicitudRedCancelada => await CambiarAsync(
                "inv_solicitud_red_recibida", "estado = 'cancelada', actualizado_en = @ahora, version = version + 1, version_origen = 2", empresaId, sucursalId, carga.SolicitudId, "inv.solicitud_red", ahora, null, cancelacion),
            _ => await CambiarAsync(
                "inv_solicitud_red", "estado = 'rechazada', rechazo_motivo = @motivo, resuelto_en = @ahora, actualizado_en = @ahora, version = version + 1", empresaId, sucursalId, carga.SolicitudId, "inv.solicitud_red", ahora,
                carga.Motivo is { Length: > 0 } m ? m[..Math.Min(m.Length, 200)] : null, cancelacion),
        };
    }

    private async Task<ResultadoDeAplicacion> RegistrarAsync(Guid empresaId, Guid sucursalId, CargaSolicitudRed carga, DateTimeOffset ahora, CancellationToken ct)
    {
        // Una copia que ya existe (evento repetido) no se toca: ni su estado ni sus líneas.
        var existe = await sql.PrimeroAsync(
            "SELECT estado FROM inv_solicitud_red_recibida WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => l.GetString(0), ct, ("@id", carga.SolicitudId), ("@e", empresaId), ("@s", sucursalId));
        if (existe is not null)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        var porConcepto = carga.Lineas.GroupBy(l => l.ConceptoId).Select(g => g.Last()).ToList();
        var conocidos = await conceptos.ObtenerVariosAsync(empresaId, [.. porConcepto.Select(l => l.ConceptoId)], ct);
        var falta = porConcepto.FirstOrDefault(l => !conocidos.ContainsKey(l.ConceptoId));
        if (falta is not null)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("cat.concepto", falta.ConceptoId));
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO inv_solicitud_red_recibida (id, empresa_id, sucursal_id, sucursal_destino_id, folio_destino, almacen_destino_id, estado, motivo, solicitada_en, recibido_en, version_origen, creado_en) "
            + "VALUES (@id, @e, @s, @d, @f, @a, 'solicitada', @m, @sol, @ahora, 1, @ahora)",
            ct, ("@id", carga.SolicitudId), ("@e", empresaId), ("@s", sucursalId), ("@d", carga.SucursalDestinoId), ("@f", carga.Folio), ("@a", carga.AlmacenDestinoId == Guid.Empty ? null : carga.AlmacenDestinoId),
            ("@m", carga.Motivo is { Length: > 0 } m ? m[..Math.Min(m.Length, 500)] : null), ("@sol", Utiles.Truncar(carga.Ocurrio)), ("@ahora", ahora));
        foreach (var l in porConcepto)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO inv_solicitud_red_recibida_linea (id, empresa_id, sucursal_id, solicitud_recibida_id, concepto_id, cantidad, creado_en) VALUES (@i, @e, @s, @r, @c, @q, @ahora)", ct,
                ("@i", identificadores.Nuevo()), ("@e", empresaId), ("@s", sucursalId), ("@r", carga.SolicitudId), ("@c", l.ConceptoId), ("@q", l.Cantidad), ("@ahora", ahora));
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>Marca el documento propio (<paramref name="tabla"/>) como resuelto si sigue <c>solicitada</c>; si aún no llega su registro, el evento espera (<c>Falta</c>).</summary>
    private async Task<ResultadoDeAplicacion> CambiarAsync(
        string tabla, string asignaciones, Guid empresaId, Guid sucursalId, Guid solicitudId, string referencia, DateTimeOffset ahora, string? motivo, CancellationToken ct)
    {
        var estado = await sql.PrimeroAsync($"SELECT estado FROM {tabla} WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => l.GetString(0), ct, ("@id", solicitudId), ("@e", empresaId), ("@s", sucursalId));
        if (estado is null)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(referencia, solicitudId));
        }

        if (estado == "solicitada")
        {
            _ = await sql.EjecutarAsync(
                $"UPDATE {tabla} SET {asignaciones} WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'solicitada'", ct,
                ("@id", solicitudId), ("@e", empresaId), ("@s", sucursalId), ("@ahora", ahora), ("@motivo", motivo));
        }

        return ResultadoDeAplicacion.Aplicado;
    }
}
