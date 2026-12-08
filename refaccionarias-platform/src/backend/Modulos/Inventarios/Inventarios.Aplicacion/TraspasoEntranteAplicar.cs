using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Refleja en el destino el envío que hizo el origen (SPEC-INV-003 §5.2, SC-035 D-T01 y D-T06; IT-456). Recibe el sobre de <c>inv.traspaso.enviado</c> y escribe solo documentos de la sucursal
/// receptora (BR-CORE-002, BR-SYN-005): la copia <c>inv_traspaso_entrante</c> con sus líneas (cantidad y costo de envío, RP-INV-07) y, si trae <c>solicitudId</c>, su propia solicitud pasa a <c>atendida</c>
/// y el entrante hereda el almacén de la solicitud. **No suma <c>inv_saldo.en_transito</c>**: el tránsito del destino es derivado de las líneas abiertas del entrante (BR-INV-002), así que repetir el evento
/// no puede duplicarlo ni el recálculo de saldos lo pierde. Se llama dentro de la transacción de quien aplica los cambios (INV no abre otra ni conoce a SYN). Idempotente por el id del traspaso.
/// </summary>
public sealed class AplicarTraspasoEntrante(ComandosSql sql, IConceptos conceptos, IGeneradorIdentificador identificadores, IReloj reloj)
{
    private sealed record SolicitudPropia(Guid Almacen, string Estado);
    private sealed record CopiaExistente(Guid Origen, string Folio);

    public static IReadOnlyList<string> Tipos { get; } = [EventosDeInventarios.TraspasoEnviado];

    public static IReadOnlyList<int> Versiones { get; } = [CargasDeEventosDeRed.Version];

    /// <param name="empresaId">Empresa de la sucursal que recibe.</param>
    /// <param name="sucursalId">Sucursal que recibe (la propia).</param>
    /// <param name="sobre">El sobre del evento tal como lo entrega el central; su <c>EmpresaId</c> y <c>SucursalId</c> son los de quien lo publicó (el origen).</param>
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

        CargaTraspasoEnviadoRed? carga;
        try
        {
            // El envío entre almacenes de una sucursal usa el mismo tipo de evento y su foto no lleva sucursal de destino (nula): no es de red y aquí no hay nada que reflejar.
            var raiz = JsonElement.Parse(sobre.Datos);
            if (raiz.ValueKind == JsonValueKind.Object && (!raiz.TryGetProperty("sucursalDestinoId", out var destino) || destino.ValueKind == JsonValueKind.Null))
            {
                return ResultadoDeAplicacion.Aplicado;
            }

            carga = raiz.Deserialize<CargaTraspasoEnviadoRed>(RespuestasApi.OpcionesJson);
        }
        catch (JsonException ex)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no se puede leer: " + ex.Message);
        }

        if (carga is null)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }

        if (sobre.SucursalId == sucursalId)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        if (carga.SucursalDestinoId != sucursalId)
        {
            return ResultadoDeAplicacion.Error($"El evento {sobre.Tipo} no es para esta sucursal.");
        }

        if (string.IsNullOrWhiteSpace(carga.Folio) || carga.Lineas is null || carga.Lineas.Count == 0 || carga.Lineas.Any(l => l.CantidadEnviada <= 0 || l.CostoEnvio < 0)
            || carga.Lineas.Select(l => l.ConceptoId).Distinct().Count() != carga.Lineas.Count)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }

        // Una copia que ya existe (evento repetido) no se toca: ni su estado, ni sus líneas, ni el tránsito.
        var existe = await sql.PrimeroAsync(
            "SELECT sucursal_origen_id, folio_origen FROM inv_traspaso_entrante WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new CopiaExistente(l.GetGuid(0), l.GetString(1)), cancelacion,
            ("@id", carga.TraspasoId), ("@e", empresaId), ("@s", sucursalId));
        if (existe is not null)
        {
            // Repetido legítimo: mismo id, mismo origen y mismo folio. Otro origen con el mismo id es una colisión: no se da por aplicado en silencio.
            return existe.Origen == sobre.SucursalId && existe.Folio == carga.Folio
                ? ResultadoDeAplicacion.Aplicado
                : ResultadoDeAplicacion.Error($"El traspaso {carga.TraspasoId} ya existe en esta sucursal con otro origen o folio (colisión de id entre orígenes distintos).");
        }

        var conocidos = await conceptos.ObtenerVariosAsync(empresaId, [.. carga.Lineas.Select(l => l.ConceptoId)], cancelacion);
        var falta = carga.Lineas.FirstOrDefault(l => !conocidos.ContainsKey(l.ConceptoId));
        if (falta is not null)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("cat.concepto", falta.ConceptoId));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        Guid? almacen = null;
        if (carga.SolicitudId is { } solicitudId)
        {
            // La solicitud es de esta sucursal: su almacén es el destino de la mercancía y, si seguía solicitada, queda atendida. Una cancelada o rechazada no cambia (el envío se registra igual).
            var solicitud = await sql.PrimeroAsync(
                "SELECT almacen_destino_id, estado FROM inv_solicitud_red WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new SolicitudPropia(l.GetGuid(0), l.GetString(1)), cancelacion,
                ("@id", solicitudId), ("@e", empresaId), ("@s", sucursalId));
            if (solicitud is null)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.solicitud_red", solicitudId));
            }

            almacen = solicitud.Almacen;
            if (solicitud.Estado == "solicitada")
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE inv_solicitud_red SET estado = 'atendida', traspaso_id = @t, resuelto_en = @ahora, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'solicitada'",
                    cancelacion, ("@t", carga.TraspasoId), ("@ahora", ahora), ("@id", solicitudId), ("@e", empresaId), ("@s", sucursalId));
            }
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO inv_traspaso_entrante (id, empresa_id, sucursal_id, sucursal_origen_id, folio_origen, solicitud_id, almacen_destino_id, estado, motivo, enviado_en, recibido_en, version_origen, creado_en) "
            + "VALUES (@id, @e, @s, @o, @f, @sol, @a, 'enviado', @m, @env, @ahora, 1, @ahora)",
            cancelacion, ("@id", carga.TraspasoId), ("@e", empresaId), ("@s", sucursalId), ("@o", sobre.SucursalId), ("@f", carga.Folio), ("@sol", carga.SolicitudId), ("@a", almacen),
            ("@m", carga.Motivo is { Length: > 0 } m ? m[..Math.Min(m.Length, 500)] : null), ("@env", Utiles.Truncar(carga.EnviadoEn)), ("@ahora", ahora));
        foreach (var l in carga.Lineas)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO inv_traspaso_entrante_linea (id, empresa_id, sucursal_id, traspaso_entrante_id, concepto_id, cantidad_enviada, costo_envio, creado_en) VALUES (@i, @e, @s, @t, @c, @q, @k, @ahora)", cancelacion,
                ("@i", identificadores.Nuevo()), ("@e", empresaId), ("@s", sucursalId), ("@t", carga.TraspasoId), ("@c", l.ConceptoId), ("@q", l.CantidadEnviada), ("@k", l.CostoEnvio), ("@ahora", ahora));
        }

        return ResultadoDeAplicacion.Aplicado;
    }
}
