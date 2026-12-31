using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Cobro complementario (SPEC-TAL-004 §6.1 punto 6, «Después del cierre»; DEC-266; IT-539, OC-18b): cobra después lo consumido que el cierre no cobró, con un documento de clase
/// <c>complementario</c>, antes o después de entregar. No sirve para trabajo nuevo. Uno vigente por orden (T3): si está mal, se cancela en VEN y se emite otro, que reemplaza al anterior.
/// Siempre pide <c>tal.consumo_no_cobrado.autorizar</c> (DEC-266 (4)). No aplica anticipos (D5). Mismo orden de bloqueo que el cierre: orden, líneas, autorización, folio (VEN).
/// </summary>
public sealed partial class CierreTecnico
{
    public async Task<Resultado<CobroComplementarioRespuesta>> CobroComplementarioAsync(Guid ordenId, CobroComplementarioPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("El cobro complementario se ejecuta dentro de la transacción de la operación.");
        }

        var actor = Actor.De(contexto.SesionRequerida);
        var pedidas = p.Lineas ?? [];
        var errores = new List<DetalleError>();
        if (p.CierreId is null || p.CierreId == Guid.Empty)
        {
            errores.Add(new DetalleError("cierreId", "Es obligatorio: lo genera la terminal."));
        }

        if (pedidas.Count == 0)
        {
            errores.Add(new DetalleError("lineas", "Indica al menos una línea."));
        }

        for (var i = 0; i < pedidas.Count; i++)
        {
            if (pedidas[i] is not { LineaId: { } l } || l == Guid.Empty)
            {
                errores.Add(new DetalleError($"lineas[{i}].lineaId", "Es obligatorio."));
            }

            if (pedidas[i]?.Cantidad is not > 0m)
            {
                errores.Add(new DetalleError($"lineas[{i}].cantidad", "Debe ser mayor que cero."));
            }
        }

        if (p.TotalEsperado is not { } esperado || esperado < 0m)
        {
            errores.Add(new DetalleError("totalEsperado", "Es obligatorio: el total que se mostró."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        // La orden bloqueada; el cierreId que ya existe responde lo guardado sin comparar versión ni cuerpo; el de otra orden, sucursal o clase, 409.
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var cierreId = p.CierreId!.Value;
        var existente = (await sql.ListarAsync(
            "SELECT orden_id = @o AND sucursal_id = @s AND clase = 'complementario' FROM tal_cierre WHERE id = @c AND empresa_id = @e",
            l => Convert.ToInt64(l.GetValue(0), CultureInfo.InvariantCulture) == 1, ct, ("@c", cierreId), ("@o", ordenId), ("@s", actor.SucursalId), ("@e", actor.EmpresaId))).ToList();
        if (existente.Count > 0)
        {
            return existente[0]
                ? Resultado.Correcto(await ComplementarioGuardadoAsync(actor, orden, cierreId, importes, ct))
                : Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.CierreDeOtraOrden(cierreId));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Cierre.AdmiteComplementario(orden.Estado))
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        // El principal vigente no puede estar cancelado (primero se vuelve a cerrar); un complementario vigente sin cancelar impide otro (DEC-266 (2)).
        var vigentes = await VigentesAsync(actor, ordenId, ct);
        if (vigentes.FirstOrDefault(c => c.Clase == Cierre.Principal) is not { } principal)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        if (await CanceladoAsync(principal.DocumentoId, ct))
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.PrincipalCancelado());
        }

        var anterior = vigentes.FirstOrDefault(c => c.Clase == Cierre.Complementario);
        if (anterior is not null && !await CanceladoAsync(anterior.DocumentoId, ct))
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.ComplementarioVigente(anterior.Id, anterior.Folio));
        }

        // Líneas bloqueadas. Lo cobrado es la suma de los cierres vigentes: sin el complementario que se reemplaza (su documento está cancelado).
        var filas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        var porId = filas.ToDictionary(l => l.Id);
        var cobradoAnterior = anterior is null ? [] : await LineasDelCierreAsync(actor, anterior.Id, ct);
        var lineas = filas.ToDictionary(
            l => l.Id, l => new LineaParaComplementario(l.Id, l.Tipo, l.Estado, l.Consumida, l.Cobrada - cobradoAnterior.GetValueOrDefault(l.Id)));
        var (ajenas, exceden) = Cierre.ValidarComplementario(lineas, [.. pedidas.Select(x => (x.LineaId!.Value, x.Cantidad!.Value))]);
        if (ajenas.Count > 0)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.DatosInvalidos(ajenas));
        }

        if (exceden.Count > 0)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.ComplementarioExcedeLoNoCobrado(exceden));
        }

        // El total de VEN con la copia firme de cada línea, comparado con lo que se mostró (nunca se ajusta solo).
        var cantidades = pedidas.ToDictionary(x => x.LineaId!.Value, x => x.Cantidad!.Value);
        var firmes = await CopiasFirmes.DeLaOrdenAsync(sql, actor, ordenId, filas, ct);
        var cobrar = PorCalcular(cantidades, porId, firmes);
        var calculado = await calculo.CalcularAsync(new CalcularPorOrigenPeticion(orden.ClienteId, cobrar, false), ct);
        if (!calculado.EsCorrecto)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(calculado.Error!);
        }

        var total = calculado.Valor.Totales.Total;
        if (total <= 0m)
        {
            // DEC-265: sin importe no se pide ni se consume autorización, ni se emite documento.
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.ComplementarioSinImporteQueCobrar());
        }

        if (p.TotalEsperado != total)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(ErroresTaller.TotalCambio(importes ? calculado.Valor : null));
        }

        // Siempre 428: cobrar lo que se autorizó no cobrar también lo decide quien autoriza (DEC-266 (4)); valor Σ precio × cantidad, límite 0.
        var valor = decimal.Round(pedidas.Sum(x => (porId[x.LineaId!.Value].PrecioAplicado ?? 0m) * x.Cantidad!.Value), 4, MidpointRounding.AwayFromZero);
        var detalles = new List<DetalleDeAutorizacion> { new("Folio", orden.Folio) };
        detalles.AddRange(pedidas.Take(11).Select(x =>
        {
            var l = porId[x.LineaId!.Value];
            return new DetalleDeAutorizacion(Recortar($"{l.Codigo} {l.Descripcion}", 120), Cantidad(x.Cantidad!.Value));
        }));
        var autorizada = await autorizaciones.ExigirAsync(
            new PeticionDeAutorizacion(
                PermisosDeTaller.ConsumoNoCobradoAutorizar, Cancelacion.DocumentoDeAutorizacion, ordenId, valor, UnidadDeValor.Importe, 0m, MotivoRequerido: true, AutorizacionId: p.AutorizacionId,
                Descripcion: "Cobrar después refacciones consumidas que no se cobraron al cerrar", Detalles: detalles, ReservadoParaQuienAutoriza: !importes), ct);
        if (!autorizada.EsCorrecto)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(autorizada.Error!);
        }

        var numero = (int)await sql.ContarAsync(
            "SELECT COALESCE(MAX(numero), 0) + 1 FROM tal_cierre WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var lineasDeDocumento = new Dictionary<Guid, Guid>();
        var creado = await documentos.CrearAsync(
            new CrearDocumentoPorOrigenComando(
                identificadores.Nuevo(), orden.ClienteId, new OrigenDeDocumento(Cierre.OrigenDeDocumento, ordenId), ClaseDeDocumento.Complementario,
                LineasDelDocumento(cobrar, porId, firmes, await CostosAsync(actor, ordenId, ct), lineasDeDocumento), [], total,
                $"{Cierre.OrigenDeDocumento}:{ordenId}:{Cierre.Complementario}:{numero}", CierreTecnico.UnidadParaElDocumento(orden)), ct);
        if (!creado.EsCorrecto)
        {
            return Resultado.Fallo<CobroComplementarioRespuesta>(creado.Error!);
        }

        if (creado.Valor.YaExistia)
        {
            // VEN ya tenía un complementario vigente de la orden: otra petición lo emitió; se repite la operación y se responde según lo guardado.
            throw new OperacionGanadaPorOtraException("Otra petición emitió el cobro complementario.");
        }

        var documento = creado.Valor;
        var ahora = Utiles.Truncar(reloj.Ahora);
        if (anterior is not null)
        {
            await ReemplazarAsync(actor, [anterior.Id], ahora, ct);
        }

        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_cierre (id, empresa_id, sucursal_id, orden_id, numero, clase, estado, documento_id, documento_folio, total, autorizacion_id, cerro_id, momento, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @n, 'complementario', 'vigente', @d, @f, @t, @a, @u, @ahora, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", cierreId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", numero), ("@d", documento.DocumentoId), ("@f", documento.Folio),
                    ("@t", documento.Total), ("@a", autorizada.Valor)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición emitió el cobro complementario.", ex);
        }

        foreach (var (lineaId, documentoLinea) in lineasDeDocumento)
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_cierre_linea (id, empresa_id, sucursal_id, cierre_id, orden_linea_id, documento_linea_id, cantidad, {Utiles.ColumnasDeCreacion}) "
                + $"VALUES (@id, @e, @s, @c, @l, @dl, @q, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", cierreId), ("@l", lineaId), ("@dl", documentoLinea), ("@q", cantidades[lineaId])));
        }

        // cantidad_cobrada = suma de los cierres vigentes (SPEC-TAL-004 §6.1 punto 3).
        _ = await sql.EjecutarAsync(
            "UPDATE tal_orden_linea l LEFT JOIN (SELECT cl.orden_linea_id, SUM(cl.cantidad) AS q FROM tal_cierre_linea cl INNER JOIN tal_cierre c ON c.id = cl.cierre_id "
            + "WHERE c.orden_id = @o AND c.estado = 'vigente' AND c.empresa_id = @e AND c.sucursal_id = @s GROUP BY cl.orden_linea_id) x ON x.orden_linea_id = l.id "
            + "SET l.cantidad_cobrada = COALESCE(x.q, 0), l.actualizado_en = @ahora, l.actualizado_por = @u, l.version = l.version + 1 "
            + "WHERE l.orden_id = @o AND l.empresa_id = @e AND l.sucursal_id = @s AND l.cantidad_cobrada <> COALESCE(x.q, 0)", ct,
            Utiles.Origen(actor, ahora).Con(("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));

        var cobradas = pedidas.Select(x => new LineaComplementariaDto(x.LineaId!.Value, x.Cantidad!.Value)).ToList();
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar(
            "cobro_complementario",
            new ContextoDeCambio(
                actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null,
                JsonSerializer.Serialize(new { cierreId, documentoId = documento.DocumentoId, folio = documento.Folio, reemplazaA = anterior?.Id }), autorizada.Valor));
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        await registro.BitacoraAsync(
            "tal_orden", ordenId, "cobro_complementario", null,
            new Dictionary<string, object?>
            {
                ["cierreId"] = cierreId,
                ["reemplazaA"] = anterior?.Id,
                ["documentoId"] = documento.DocumentoId,
                ["folio"] = documento.Folio,
                ["autorizacionId"] = autorizada.Valor,
                ["lineas"] = cobradas,
            }, ct);
        await registro.EventoAsync(
            actor, EventosDeTaller.CobroComplementarioGenerado,
            new
            {
                ordenId,
                folio = orden.Folio,
                clienteId = orden.ClienteId,
                cierre = new { id = cierreId, numero, clase = Cierre.Complementario, estado = Cierre.Vigente, autorizacionId = autorizada.Valor },
                lineas = cobradas,
                documento = new { id = documento.DocumentoId, folio = documento.Folio, total = documento.Total },
                reemplazaA = anterior?.Id,
                version = orden.Version + 1,
            }, ct);

        return Resultado.Correcto(new CobroComplementarioRespuesta(
            cierreId, EstadosDeOrden.ACamelCase(orden.Estado),
            new DocumentoDeCierreDto(documento.DocumentoId, documento.Folio, importes ? documento.Total : null, importes ? documento.SaldoPorPagar : null),
            cobradas, await AvisoDeAnticiposAsync(orden, ct), orden.Version + 1));
    }

    /// <summary>Lo cobrado por un cierre, por línea de la orden.</summary>
    private async Task<Dictionary<Guid, decimal>> LineasDelCierreAsync(Actor actor, Guid cierreId, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT orden_linea_id, cantidad FROM tal_cierre_linea WHERE cierre_id = @c AND empresa_id = @e AND sucursal_id = @s",
            l => (Linea: l.GetGuid(0), Cantidad: l.GetDecimal(1)), ct, ("@c", cierreId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)))
        .ToDictionary(x => x.Linea, x => x.Cantidad);

    /// <summary>El aviso de anticipos de la orden con saldo: el complementario no los aplica (D5) y se devuelven por caja.</summary>
    private async Task<IReadOnlyList<string>> AvisoDeAnticiposAsync(FilaDeOrden orden, CancellationToken ct) =>
        (await anticipos.ConsultarAsync(orden.ClienteId, new OrigenDeDocumento(Cierre.OrigenDeDocumento, orden.Id), ct)).Any(a => a.Saldo > 0m) ? [AnticipoPorDevolver] : [];

    /// <summary>La respuesta de un complementario que ya existe (repetición): sale de lo guardado; el saldo, de VEN.</summary>
    private async Task<CobroComplementarioRespuesta> ComplementarioGuardadoAsync(Actor actor, FilaDeOrden orden, Guid cierreId, bool importes, CancellationToken ct)
    {
        var c = (await sql.ListarAsync(
            "SELECT documento_id, documento_folio, total FROM tal_cierre WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
            l => (Documento: l.GetGuid(0), Folio: l.GetString(1), Total: l.GetDecimal(2)), ct, ("@c", cierreId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)))[0];
        var saldo = importes ? (await lecturaDeDocumentos.ObtenerAsync(c.Documento, ct))?.SaldoPorPagar : null;
        var lineas = (await sql.ListarAsync(
            "SELECT cl.orden_linea_id, cl.cantidad FROM tal_cierre_linea cl INNER JOIN tal_orden_linea l ON l.id = cl.orden_linea_id "
            + "WHERE cl.cierre_id = @c AND cl.empresa_id = @e AND cl.sucursal_id = @s ORDER BY l.numero",
            l => new LineaComplementariaDto(l.GetGuid(0), l.GetDecimal(1)), ct, ("@c", cierreId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToList();
        return new CobroComplementarioRespuesta(
            cierreId, EstadosDeOrden.ACamelCase(orden.Estado), new DocumentoDeCierreDto(c.Documento, c.Folio, importes ? c.Total : null, saldo), lineas,
            await AvisoDeAnticiposAsync(orden, ct), orden.Version);
    }
}
