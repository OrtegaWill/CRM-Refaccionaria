using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Refleja en el origen la recepción que hizo el destino (SPEC-INV-003 §5.2 y §6.6, SC-035 D-T01; IT-459). Recibe el sobre de <c>inv.traspaso.recibido</c> y actualiza solo documentos de la sucursal receptora
/// (BR-CORE-002, BR-SYN-005): las cantidades recibidas y dañadas de las líneas de su <c>inv_traspaso</c> y su estado (<c>recibido_parcial</c> o <c>recibido</c>). Es un reflejo, no una acción del origen: no mueve
/// inventario (la salida ya ocurrió al enviar). Idempotente y tolerante al desorden **sin tabla de eventos vistos**: aplica el máximo entre lo guardado y lo acumulado que trae el evento, así que repetirlo o
/// recibir uno viejo después de uno nuevo no cambia nada ni duplica. Se llama dentro de la transacción de quien aplica los cambios (INV no abre otra ni conoce a SYN).
/// </summary>
public sealed class ReflejarRecepcion(ComandosSql sql, IReloj reloj, RegistroDeCambios registro)
{
    private sealed record Cabecera(string Estado, Guid? Destino, int Version);

    private sealed record Linea(Guid Id, Guid ConceptoId, decimal Enviada, decimal Recibida, decimal Danada);

    public static IReadOnlyList<string> Tipos { get; } = [EventosDeInventarios.TraspasoRecibido];

    public static IReadOnlyList<int> Versiones { get; } = [CargasDeEventosDeRed.Version];

    /// <param name="empresaId">Empresa de la sucursal que recibe el reflejo (el origen del traspaso).</param>
    /// <param name="sucursalId">Sucursal que recibe el reflejo (la propia).</param>
    /// <param name="sobre">El sobre del evento tal como lo entrega el central; su <c>SucursalId</c> es la del destino que recibió la mercancía.</param>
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

        CargaTraspasoRecibidoRed? carga;
        try
        {
            // La recepción entre almacenes de una sucursal usa el mismo tipo de evento y su foto no lleva sucursal de origen: no es de red y aquí no hay nada que reflejar.
            var raiz = JsonElement.Parse(sobre.Datos);
            if (raiz.ValueKind == JsonValueKind.Object && (!raiz.TryGetProperty("sucursalOrigenId", out var origen) || origen.ValueKind == JsonValueKind.Null))
            {
                return ResultadoDeAplicacion.Aplicado;
            }

            carga = raiz.Deserialize<CargaTraspasoRecibidoRed>(RespuestasApi.OpcionesJson);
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

        if (carga.SucursalOrigenId != sucursalId)
        {
            return ResultadoDeAplicacion.Error($"El evento {sobre.Tipo} no es para esta sucursal.");
        }

        if (carga.Estado is not ("recibidoParcial" or "recibido") || carga.Lineas is null || carga.Lineas.Count == 0
            || carga.Lineas.Any(l => l.CantidadRecibida < 0 || l.CantidadDanada < 0 || l.AcumuladaRecibida < l.CantidadRecibida || l.AcumuladaDanada < l.CantidadDanada)
            || carga.Lineas.Select(l => l.ConceptoId).Distinct().Count() != carga.Lineas.Count)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }

        var cabecera = await sql.PrimeroAsync(
            "SELECT estado, sucursal_destino_id, version FROM inv_traspaso WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new Cabecera(l.GetString(0), Lectura.GuidONulo(l, 1), l.GetInt32(2)), cancelacion,
            ("@id", carga.TraspasoId), ("@e", empresaId), ("@s", sucursalId));
        if (cabecera is null)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.traspaso", carga.TraspasoId));
        }

        // Quien recibe debe ser el destino de ese traspaso: otro emisor con el mismo id es una colisión o un evento mal dirigido, no un repetido.
        if (cabecera.Destino != sobre.SucursalId)
        {
            return ResultadoDeAplicacion.Error($"El traspaso {carga.TraspasoId} no es para la sucursal que publicó {sobre.Tipo}.");
        }

        var cerrado = cabecera.Estado == "cerrado";
        if (!cerrado && cabecera.Estado is not ("enviado" or "recibido_parcial" or "recibido"))
        {
            return ResultadoDeAplicacion.Error($"El traspaso {carga.TraspasoId} no estaba enviado: no puede tener una recepción.");
        }

        var lineas = await sql.ListarAsync(
            "SELECT id, concepto_id, cantidad_enviada, cantidad_recibida, cantidad_danada FROM inv_traspaso_linea WHERE traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s AND cantidad_enviada > 0 ORDER BY id FOR UPDATE",
            l => new Linea(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2), l.GetDecimal(3), l.GetDecimal(4)), cancelacion, ("@t", carga.TraspasoId), ("@e", empresaId), ("@s", sucursalId));
        var nuevos = lineas.ToDictionary(l => l.Id, l => (l.Recibida, l.Danada));
        foreach (var r in carga.Lineas)
        {
            var linea = lineas.FirstOrDefault(l => l.ConceptoId == r.ConceptoId);
            if (linea is null)
            {
                return ResultadoDeAplicacion.Error($"El concepto {r.ConceptoId} no es una línea enviada del traspaso {carga.TraspasoId}.");
            }

            var (recibida, danada) = (Math.Max(linea.Recibida, r.AcumuladaRecibida), Math.Max(linea.Danada, r.AcumuladaDanada));
            if (recibida + danada > linea.Enviada)
            {
                return ResultadoDeAplicacion.Error($"Lo recibido más lo dañado del concepto {r.ConceptoId} pasa de lo enviado del traspaso {carga.TraspasoId}.");
            }

            nuevos[linea.Id] = (recibida, danada);
        }

        var cambio = lineas.Where(l => nuevos[l.Id] != (l.Recibida, l.Danada)).ToList();
        if (cerrado)
        {
            // IT-461 ciclo 2 (B1): una recepción posterior al cierre no reabre ni cambia el cierre (estado, ajuste y evento quedan), pero deja rastro y sus cantidades en las líneas,
            // de modo que autorizar el ajuste merma, que dio por perdido lo que ya llegó, se bloquea hasta que alguien lo concilie.
            if (cambio.Count == 0)
            {
                return ResultadoDeAplicacion.Aplicado;
            }

            var ahoraTardia = Utiles.Truncar(reloj.Ahora);
            foreach (var l in cambio)
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE inv_traspaso_linea SET cantidad_recibida = @b, cantidad_danada = @d WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", cancelacion,
                    ("@b", nuevos[l.Id].Recibida), ("@d", nuevos[l.Id].Danada), ("@id", l.Id), ("@e", empresaId), ("@s", sucursalId));
            }

            _ = await sql.EjecutarAsync(
                "UPDATE inv_traspaso SET actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", cancelacion,
                ("@ahora", ahoraTardia), ("@id", carga.TraspasoId), ("@e", empresaId), ("@s", sucursalId));
            await registro.BitacoraAsync(
                "inv_traspaso", carga.TraspasoId, "recepcion_posterior_al_cierre", null,
                new Dictionary<string, object?>
                {
                    ["aviso"] = "Recepción posterior al cierre: el ajuste merma puede estar sobrevaluado.",
                    ["lineas"] = cambio.Select(l => new Dictionary<string, object?> { ["conceptoId"] = l.ConceptoId, ["acumuladaRecibida"] = nuevos[l.Id].Recibida, ["acumuladaDanada"] = nuevos[l.Id].Danada }).ToList(),
                },
                cancelacion);
            return ResultadoDeAplicacion.Aplicado;
        }

        var completo = lineas.All(l => nuevos[l.Id].Recibida + nuevos[l.Id].Danada >= l.Enviada);
        var estado = completo ? "recibido" : "recibido_parcial";
        if (cambio.Count == 0 && estado == cabecera.Estado)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        foreach (var l in cambio)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE inv_traspaso_linea SET cantidad_recibida = @b, cantidad_danada = @d WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", cancelacion,
                ("@b", nuevos[l.Id].Recibida), ("@d", nuevos[l.Id].Danada), ("@id", l.Id), ("@e", empresaId), ("@s", sucursalId));
        }

        _ = await sql.EjecutarAsync(
            "UPDATE inv_traspaso SET estado = @est, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", cancelacion,
            ("@est", estado), ("@ahora", ahora), ("@id", carga.TraspasoId), ("@e", empresaId), ("@s", sucursalId));
        return ResultadoDeAplicacion.Aplicado;
    }
}
