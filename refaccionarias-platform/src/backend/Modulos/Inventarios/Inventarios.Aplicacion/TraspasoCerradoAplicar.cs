using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Aplica en el destino el cierre que hizo el origen (SPEC-INV-003 §5.2 y §6.6, SC-035 D-T01; IT-461). Recibe el sobre de <c>inv.traspaso.cerrado</c> y cierra solo el documento de la sucursal receptora
/// (BR-CORE-002, BR-SYN-005): su copia <c>inv_traspaso_entrante</c> pasa a <c>cerrado</c> con la fecha del cierre y el ajuste que lo documenta, y deja de esperar lo que no llegó. **No toca saldos, ni
/// movimientos, ni <c>inv_saldo.en_transito</c>** (BR-INV-001; el tránsito es derivado, D-T06: un entrante cerrado vale cero). Idempotente por el estado: repetir el evento no cambia nada. Se llama dentro
/// de la transacción de quien aplica los cambios (INV no abre otra ni conoce a SYN).
/// </summary>
public sealed class AplicarTraspasoCerrado(ComandosSql sql, IReloj reloj)
{
    private sealed record Cabecera(string Estado, Guid Origen);

    private sealed record Linea(Guid ConceptoId, decimal Enviada, decimal Recibida, decimal Danada);

    public static IReadOnlyList<string> Tipos { get; } = [EventosDeInventarios.TraspasoCerrado];

    public static IReadOnlyList<int> Versiones { get; } = [CargasDeEventosDeRed.Version];

    /// <param name="empresaId">Empresa de la sucursal que recibe el cierre (el destino del traspaso).</param>
    /// <param name="sucursalId">Sucursal que recibe el cierre (la propia).</param>
    /// <param name="sobre">El sobre del evento tal como lo entrega el central; su <c>SucursalId</c> es la del origen que cerró el traspaso.</param>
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

        CargaTraspasoCerradoRed? carga;
        try
        {
            // El cierre entre almacenes de una sucursal usa el mismo tipo de evento y su foto no lleva sucursal de destino: no es de red y aquí no hay nada que cerrar.
            var raiz = JsonElement.Parse(sobre.Datos);
            if (raiz.ValueKind == JsonValueKind.Object && (!raiz.TryGetProperty("sucursalDestinoId", out var destino) || destino.ValueKind == JsonValueKind.Null))
            {
                return ResultadoDeAplicacion.Aplicado;
            }

            carga = raiz.Deserialize<CargaTraspasoCerradoRed>(RespuestasApi.OpcionesJson);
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

        if (carga.Estado != "cerrado" || carga.Lineas is null || carga.Lineas.Any(l => l.CantidadEnviada <= 0 || l.CantidadRecibida < 0 || l.CantidadDanada < 0 || l.Diferencia < 0)
            || carga.Lineas.Select(l => l.ConceptoId).Distinct().Count() != carga.Lineas.Count)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }

        var entrante = await sql.PrimeroAsync(
            "SELECT estado, sucursal_origen_id FROM inv_traspaso_entrante WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new Cabecera(l.GetString(0), l.GetGuid(1)), cancelacion,
            ("@id", carga.TraspasoId), ("@e", empresaId), ("@s", sucursalId));
        if (entrante is null)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.traspaso", carga.TraspasoId));
        }

        // Quien cierra debe ser el origen de esa copia: otro emisor con el mismo id es una colisión o un evento mal dirigido, no un repetido.
        if (entrante.Origen != sobre.SucursalId)
        {
            return ResultadoDeAplicacion.Error($"El traspaso {carga.TraspasoId} no es de la sucursal que publicó {sobre.Tipo}.");
        }

        if (entrante.Estado == "cerrado")
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        // Lo enviado de cada línea debe coincidir con lo que el destino conoce: si no, el cierre es de otro documento.
        var lineas = await sql.ListarAsync(
            "SELECT concepto_id, cantidad_enviada, cantidad_recibida, cantidad_danada FROM inv_traspaso_entrante_linea WHERE traspaso_entrante_id = @t AND empresa_id = @e AND sucursal_id = @s ORDER BY id FOR UPDATE",
            l => new Linea(l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2), l.GetDecimal(3)), cancelacion, ("@t", carga.TraspasoId), ("@e", empresaId), ("@s", sucursalId));
        foreach (var l in carga.Lineas)
        {
            var propia = lineas.FirstOrDefault(x => x.ConceptoId == l.ConceptoId);
            if (propia is null || propia.Enviada != l.CantidadEnviada)
            {
                return ResultadoDeAplicacion.Error($"La línea del concepto {l.ConceptoId} no coincide con lo enviado del traspaso {carga.TraspasoId}.");
            }
        }

        // IT-461 ciclo 2 (B1): lo que el origen da por recibido y dañado debe ser lo que el destino ya tiene. Si no, el ajuste merma del origen declara una pérdida que no ocurrió:
        // no se cierra la copia en silencio, el sobre va a revisión humana y el destino conserva su recepción.
        foreach (var propia in lineas)
        {
            var dada = carga.Lineas.FirstOrDefault(x => x.ConceptoId == propia.ConceptoId);
            if ((dada?.CantidadRecibida ?? 0m) != propia.Recibida || (dada?.CantidadDanada ?? 0m) != propia.Danada)
            {
                return ResultadoDeAplicacion.Error(
                    $"Discrepancia de recepción al cerrar el traspaso {carga.TraspasoId}: el origen cerró con {dada?.CantidadRecibida ?? 0m} recibidas y {dada?.CantidadDanada ?? 0m} dañadas del concepto {propia.ConceptoId} "
                    + $"y el destino tiene {propia.Recibida} y {propia.Danada}. Revise el ajuste del origen (puede estar sobrevaluado).");
            }
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            "UPDATE inv_traspaso_entrante SET estado = 'cerrado', cerrado_en = @cerrado, ajuste_origen_id = @aj, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, ("@cerrado", Utiles.Truncar(carga.CerradoEn)), ("@aj", carga.AjusteId), ("@ahora", ahora), ("@id", carga.TraspasoId), ("@e", empresaId), ("@s", sucursalId));
        return ResultadoDeAplicacion.Aplicado;
    }
}
