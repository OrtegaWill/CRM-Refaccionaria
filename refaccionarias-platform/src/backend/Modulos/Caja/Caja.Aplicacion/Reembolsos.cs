using Plataforma.Caja.Contratos;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>Una línea a devolver en <c>POST /pos/reembolsos</c> con <c>tipo: devolucion</c>. <c>destino</c> viaja como texto: <c>vendible</c>, <c>noVendible</c> o <c>noReingresa</c>.</summary>
public sealed record LineaDeReembolsoPeticion(Guid LineaId, decimal Cantidad, string? Destino, Guid? AlmacenId);

/// <summary>Un renglón de <c>reembolsos</c>: el pago negativo que se registra y el pago original que compensa. <c>importe</c> es positivo (lo que se devuelve).</summary>
public sealed record RenglonDeReembolsoPeticion(Guid? PagoId, Guid? CompensaAPagoId, string? FormaPagoId, decimal? Importe, string? Referencia);

/// <summary>Cuerpo de <c>POST /pos/reembolsos</c> (SPEC-VEN-003 §5.1). Ni empresa, ni sucursal, ni turno, ni cajero: salen de la sesión.</summary>
public sealed record ReembolsoPeticion(
    string? Tipo, Guid? OperacionId, Guid? DocumentoId, Guid? MotivoId, string? Observaciones, IReadOnlyList<LineaDeReembolsoPeticion>? Lineas, int? Version,
    IReadOnlyList<RenglonDeReembolsoPeticion>? Reembolsos, IReadOnlyList<Guid>? AutorizacionIds, Guid? AnticipoId = null, Guid? AbonoId = null);

public sealed record ReembolsoDto(Guid PagoId, Guid CompensaAPagoId, string FormaPagoId, decimal Importe, string? Referencia);

/// <summary>La respuesta 201. <see cref="Resultado"/> es la de VEN (200 de cancelar o 201 de devolver).</summary>
public sealed record ReembolsoRegistradoDto(
    string Tipo, Guid OperacionId, Guid DocumentoId, string Folio, decimal ImporteAReembolsar, IReadOnlyList<ReembolsoDto> Reembolsos, Guid TurnoId, object Resultado);

/// <summary>
/// <c>POST /pos/reembolsos</c> (SPEC-POS-001 §5.1, SPEC-VEN-003 §5.1): cancelar o devolver con dinero. POS abre la transacción y VEN nunca llama a POS. Orden de bloqueo: 1) el turno del usuario
/// (<c>FOR UPDATE</c>: un reembolso en efectivo baja el esperado, igual que una salida, y dos no pueden pasarse a la vez; es el mismo primer paso que cobrar y abonar, que lo toman <c>FOR SHARE</c>);
/// 2) el documento (VEN); 3) INV; 4) FIN; 5) folio; 6) los pagos originales, por antigüedad; 7) los pagos negativos. Todo o nada: cualquier falla revierte lo de VEN, INV y FIN.
/// El pago original nunca cambia: el reembolso es un pago nuevo con importe negativo y <c>compensa_a_id</c>. Lo reembolsable de un pago es <c>importe - cambio - lo ya reembolsado</c>;
/// se devuelve en la misma forma y en el orden en que se cobró.
/// </summary>
public sealed class Reembolsar(
    IConexionOperacion operacion, ComandosSql sql, RegistroDePagos pagos, AccesoATurnos acceso, IFormasDePago formas, ICancelacionDeVentas cancelaciones, IDevolucionDeVentas devoluciones,
    IPagosDeDocumento documentosPagados, RegistroDeCambios registro, IReloj reloj, IAnticipos anticipos, IIntegracionOpcional<IAbonos> fin, AbonosCobrados copiasDeAbono)
{
    public const string TipoCancelacion = "cancelacion";
    public const string TipoDevolucion = "devolucion";

    /// <summary>Devolver en dinero un anticipo del que el cliente desiste (SPEC-VEN-003 §5.1, «Devolver»): <c>anticipoId</c> en lugar de <c>documentoId</c>; los pagos son los del anticipo.</summary>
    public const string TipoAnticipo = "anticipo";

    /// <summary>Reversa de un abono (SPEC-FIN-001 §5.1, BR-FIN-003): <c>abonoId</c> en lugar de <c>documentoId</c>; es total y FIN exige la autorización <c>fin.abono.autorizar_reversa</c>.</summary>
    public const string TipoAbono = "abono";
    private const int MaximoDeReembolsos = 20;

    private sealed record Original(Guid Id, Guid TurnoId, string FormaPagoId, decimal Importe, decimal Cambio, DateTime Cobro);

    private sealed record Renglon(Guid PagoId, Guid Compensa, string FormaPagoId, decimal Importe, string? Referencia, bool EsEfectivo);

    public Task<Resultado<ReembolsoRegistradoDto>> ReembolsarAsync(SesionActual sesion, ReembolsoPeticion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var validado = await ValidarAsync(sesion, datos, ct);
                if (!validado.EsCorrecto)
                {
                    return Resultado.Fallo<ReembolsoRegistradoDto>(validado.Error!);
                }

                var renglones = validado.Valor;
                var esAnticipo = datos.Tipo == TipoAnticipo;
                var esAbono = datos.Tipo == TipoAbono;
                var documentoId = esAnticipo ? datos.AnticipoId!.Value : esAbono ? datos.AbonoId!.Value : datos.DocumentoId!.Value;
                var pagadoTipo = esAnticipo ? CobrarAnticipos.DocumentoDeAnticipo : esAbono ? CobrarAbonos.DocumentoDeAbono : RegistroDePagos.DocumentoDeVenta;
                var operacionId = datos.OperacionId!.Value;
                var total = renglones.Sum(r => r.Importe);

                // 1) El turno de quien atiende, aunque el de la venta ya esté cerrado.
                var turno = await pagos.TurnoParaCobrarAsync(sesion, ct, "FOR UPDATE");
                if (!turno.EsCorrecto)
                {
                    return Resultado.Fallo<ReembolsoRegistradoDto>(turno.Error!);
                }

                // Un reintento con otra clave de idempotencia no duplica el dinero: el identificador del pago es su llave primaria.
                var existentes = await pagos.ExistentesAsync(sesion, [.. renglones.Select(r => r.PagoId)], ct);
                if (existentes.Count > 0)
                {
                    var otro = existentes[0];
                    return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.PagoYaRegistrado(otro.Id, otro.DocumentoId, null));
                }

                var esCancelacion = datos.Tipo == TipoCancelacion;
                if (esCancelacion && await sql.ContarAsync(
                    "SELECT COUNT(*) FROM pos_pago WHERE pagado_tipo = @t AND pagado_id = @d AND importe < 0 AND empresa_id = @e AND sucursal_id = @s", ct,
                    ("@t", pagadoTipo), ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0)
                {
                    // Cancelar otra vez con otros pagoId es el mismo error de siempre: ya se reembolsó (VEN responde 200 al repetir, pero el dinero no se devuelve dos veces).
                    var previo = (await sql.ListarAsync(
                        "SELECT id FROM pos_pago WHERE pagado_tipo = @t AND pagado_id = @d AND importe < 0 AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id LIMIT 1", l => l.GetGuid(0), ct,
                        ("@t", pagadoTipo), ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))[0];
                    return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.PagoYaRegistrado(previo, documentoId, null));
                }

                // 2 a 5) VEN bloquea el documento y hace todo lo suyo (INV, FIN, folio, autorizaciones). Si lo reembolsado no es lo que calculó, falla y se revierte todo.
                string folio;
                object resultado;
                decimal? importeDelAbono = null;
                if (esAbono)
                {
                    // El abono es de esta sucursal solo si su copia lo es (FIN no distingue sucursal): uno ajeno es 404 antes de pedir nada a FIN.
                    var copia = await copiasDeAbono.ObtenerAsync(sesion, documentoId, ct);
                    if (copia is null)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.NoExiste());
                    }

                    var abonos = await fin.ObtenerAsync(ct);
                    if (abonos is null)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.ReversaDeAbonoNoDisponible());
                    }

                    // FIN bloquea el abono y sus documentos, exige y consume la autorización y revierte todo (o responde fin.abono.ya_revertido).
                    var revertido = await abonos.RevertirAsync(
                        documentoId, datos.MotivoId ?? Guid.Empty, datos.AutorizacionIds?.Count > 0 ? datos.AutorizacionIds[0] : null, new OrigenDeOperacion(CobrarAbonos.DocumentoDeAbono, operacionId),
                        reloj.Ahora, ct, datos.Version);
                    if (!revertido.EsCorrecto)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(revertido.Error!);
                    }

                    // La misma reversa repetida con otros pagoId: FIN no vuelve a revertir y el dinero ya salió.
                    var previos = await sql.ListarAsync(
                        "SELECT id FROM pos_pago WHERE pagado_tipo = @t AND pagado_id = @d AND importe < 0 AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id LIMIT 1", l => l.GetGuid(0), ct,
                        ("@t", pagadoTipo), ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (previos.Count > 0)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.PagoYaRegistrado(previos[0], documentoId, copia.Folio));
                    }

                    folio = copia.Folio;
                    resultado = revertido.Valor;
                    importeDelAbono = revertido.Valor.ImporteRevertido;
                }
                else if (esCancelacion)
                {
                    var cancelada = await cancelaciones.CancelarAsync(
                        new CancelarVentaComando(documentoId, operacionId, datos.MotivoId ?? Guid.Empty, datos.Observaciones, datos.AutorizacionIds?.Count > 0 ? datos.AutorizacionIds[0] : null, datos.Version!.Value, total, turno.Valor.Id), ct);
                    if (!cancelada.EsCorrecto)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(cancelada.Error!);
                    }

                    if (cancelada.Valor.Reembolsado != total)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(
                            new ErrorRegla("ven.cancelacion.reembolso_distinto", "Lo reembolsado no es lo que se pagó por el documento.") { Datos = new Dictionary<string, object?> { ["importeAReembolsar"] = cancelada.Valor.Reembolsado } });
                    }

                    folio = cancelada.Valor.Folio;
                    resultado = cancelada.Valor;
                }
                else if (esAnticipo)
                {
                    // VEN bloquea el anticipo, exige la autorización y que no se devuelva más de su saldo; lo reembolsado es todo lo devuelto.
                    var devuelto = await anticipos.DevolverAsync(
                        new DevolverAnticipoComando(
                            documentoId, operacionId, total, datos.MotivoId ?? Guid.Empty, datos.Observaciones, datos.AutorizacionIds?.Count > 0 ? datos.AutorizacionIds[0] : null, datos.Version!.Value, total,
                            turno.Valor.Id), ct);
                    if (!devuelto.EsCorrecto)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(devuelto.Error!);
                    }

                    folio = devuelto.Valor.Folio;
                    resultado = devuelto.Valor;
                }
                else
                {
                    var lineas = Lineas(datos.Lineas);
                    var devuelta = await devoluciones.RegistrarAsync(
                        new RegistrarDevolucionComando(
                            operacionId, documentoId, lineas, ResolucionDeDevolucion.Reembolso, datos.MotivoId ?? Guid.Empty, datos.Observaciones, datos.AutorizacionIds, datos.Version!.Value, total, turno.Valor.Id), ct);
                    if (!devuelta.EsCorrecto)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(devuelta.Error!);
                    }

                    folio = devuelta.Valor.DocumentoFolio;
                    resultado = devuelta.Valor;
                }

                // 6) Con el documento ya bloqueado, los pagos originales: cada reembolso no excede lo reembolsable de su pago, en su misma forma y en el orden en que se cobró.
                var originales = await sql.ListarAsync(
                    "SELECT id, turno_id, forma_pago_id, importe, cambio, creado_en FROM pos_pago WHERE pagado_tipo = @t AND pagado_id = @d AND importe > 0 AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id FOR UPDATE",
                    l => new Original(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDateTime(5)), ct,
                    ("@t", pagadoTipo), ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                var yaDevuelto = (await sql.ListarAsync(
                    "SELECT c.compensa_a_id, SUM(-c.importe) FROM pos_pago c JOIN pos_pago o ON o.id = c.compensa_a_id WHERE o.pagado_tipo = @t AND o.pagado_id = @d AND c.importe < 0 AND c.empresa_id = @e AND c.sucursal_id = @s GROUP BY c.compensa_a_id",
                    l => (Pago: l.GetGuid(0), Suma: l.GetDecimal(1)), ct, ("@t", pagadoTipo), ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))
                    .ToDictionary(x => x.Pago, x => x.Suma);
                var reembolsables = originales.Select(o => new PagoReembolsable(o.Id, o.Importe - o.Cambio - yaDevuelto.GetValueOrDefault(o.Id), o.Cobro)).ToList();

                // La reversa de un abono es total (SPEC-FIN-001 §5.1): se devuelve todo lo que entró por caja, que es el importe que FIN revirtió.
                if (importeDelAbono is { } delAbono && (total != delAbono || total != reembolsables.Sum(x => x.Reembolsable)))
                {
                    return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.DatoInvalido("reembolsos", $"La reversa de un abono es total: los reembolsos deben sumar {delAbono:0.00}."));
                }
                for (var i = 0; i < renglones.Count; i++)
                {
                    var r = renglones[i];
                    var original = originales.FirstOrDefault(o => o.Id == r.Compensa);
                    if (original is null)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.DatoInvalido($"reembolsos[{i}].compensaAPagoId", "No es un pago de este documento."));
                    }

                    if (original.FormaPagoId != r.FormaPagoId)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.ReembolsoFormaNoPermitida(i));
                    }
                }

                foreach (var grupo in renglones.GroupBy(r => r.Compensa))
                {
                    var tope = reembolsables.Single(x => x.PagoId == grupo.Key).Reembolsable;
                    if (grupo.Sum(g => g.Importe) > tope)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.ReembolsoExcedePagado(grupo.Key, Math.Max(0m, tope)));
                    }
                }

                // El orden de cobro: lo devuelto a cada cobro (los pagos de una misma venta o cobro no tienen orden entre sí) es lo que dice la regla.
                var esperado = RepartoDeReembolsos.Esperado(reembolsables, total);
                var cobroDe = originales.ToDictionary(o => o.Id, o => o.Cobro);
                var pedido = renglones.GroupBy(r => cobroDe[r.Compensa]).ToDictionary(g => g.Key, g => g.Sum(x => x.Importe));
                if (esperado is null || esperado.Count != pedido.Count || esperado.Any(e => pedido.GetValueOrDefault(e.Cobro) != e.Importe))
                {
                    return Resultado.Fallo<ReembolsoRegistradoDto>(
                        ErroresCaja.ReembolsoOrdenNoValido([.. (esperado ?? []).Select(e => (object)new { cobradoEn = e.Cobro, importe = e.Importe })]));
                }

                // Un reembolso en efectivo no puede exceder el efectivo esperado del turno de quien atiende (sin revelar el monto).
                var enEfectivo = renglones.Where(r => r.EsEfectivo).Sum(r => r.Importe);
                if (enEfectivo > 0m && enEfectivo > await acceso.EfectivoAsync(sesion, turno.Valor, ct))
                {
                    return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.ReembolsoExcedeEfectivo());
                }

                // 7) Los pagos negativos, su bitácora y su evento; después, la nota en VEN (que vuelve a comprobar el tope por documento).
                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                foreach (var r in renglones)
                {
                    try
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, referencia, estado, pagado_tipo, pagado_id, compensa_a_id, " + Utiles.ColumnasDeCreacion
                            + ") VALUES (@id, @e, @s, @t, @f, @imp, 0, @ref, 'confirmado', @pt, @pi, @c, " + Utiles.ValoresDeCreacion + ")",
                            ct,
                            Utiles.Origen(actor, ahora).Con(
                                ("@id", r.PagoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", turno.Valor.Id), ("@f", r.FormaPagoId), ("@imp", -r.Importe), ("@ref", r.Referencia),
                                ("@pt", pagadoTipo), ("@pi", documentoId), ("@c", r.Compensa)));
                    }
                    catch (Exception ex) when (Utiles.EsLlave(ex, "PRIMARY"))
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(ErroresCaja.PagoYaRegistrado(r.PagoId, documentoId, folio));
                    }

                    await registro.BitacoraAsync(
                        "pos_pago", r.PagoId, "devolver", null,
                        new Dictionary<string, object?>
                        {
                            ["turnoId"] = turno.Valor.Id,
                            ["documentoTipo"] = pagadoTipo,
                            ["documentoId"] = documentoId,
                            ["formaPagoId"] = r.FormaPagoId,
                            ["importe"] = -r.Importe,
                            ["compensaAId"] = r.Compensa,
                            ["operacionId"] = operacionId,
                            ["tipo"] = datos.Tipo,
                            ["referencia"] = r.Referencia,
                        }, ct);
                    await registro.EventoAsync(
                        actor, EventosDeCaja.PagoDevuelto,
                        new
                        {
                            pagoId = r.PagoId,
                            turnoId = turno.Valor.Id,
                            cajaId = turno.Valor.CajaId,
                            documentoTipo = pagadoTipo,
                            documentoId,
                            formaPagoId = r.FormaPagoId,
                            importe = -r.Importe,
                            cambio = 0.00m,
                            referencia = r.Referencia,
                            estado = "confirmado",
                            compensaAId = (Guid?)r.Compensa,
                            creadoEn = ahora,
                        }, ct);
                    if (esAnticipo || esAbono)
                    {
                        continue; // Ni un anticipo ni un abono son documentos de venta: VEN (devolución del anticipo) o FIN (reversa del abono) ya guardó lo reembolsado.
                    }

                    var anotado = await documentosPagados.RevertirAsync(documentoId, r.PagoId, r.Importe, ct);
                    if (!anotado.EsCorrecto)
                    {
                        return Resultado.Fallo<ReembolsoRegistradoDto>(anotado.Error!);
                    }
                }

                return Resultado.Correcto(
                    new ReembolsoRegistradoDto(
                        datos.Tipo!, operacionId, documentoId, folio, total + 0.00m,
                        [.. renglones.Select(r => new ReembolsoDto(r.PagoId, r.Compensa, r.FormaPagoId, r.Importe + 0.00m, r.Referencia))], turno.Valor.Id, resultado));
            },
            cancelacion);
    }

    private static List<LineaADevolver> Lineas(IReadOnlyList<LineaDeReembolsoPeticion>? lineas) =>
        [.. (lineas ?? []).Select(l => new LineaADevolver(
            l.LineaId, l.Cantidad,
            l.Destino switch { "vendible" => DestinoDeDevolucion.Vendible, "noVendible" => DestinoDeDevolucion.NoVendible, "noReingresa" => DestinoDeDevolucion.NoReingresa, _ => null }, l.AlmacenId))];

    /// <summary>Forma del cuerpo, formas de pago vigentes y referencias; sin leer nada más.</summary>
    private async Task<Resultado<IReadOnlyList<Renglon>>> ValidarAsync(SesionActual sesion, ReembolsoPeticion datos, CancellationToken ct)
    {
        var errores = new List<DetalleError>();
        if (datos.Tipo is not (TipoCancelacion or TipoDevolucion or TipoAnticipo or TipoAbono))
        {
            errores.Add(new DetalleError("tipo", "Debe ser cancelacion, devolucion, anticipo o abono."));
        }

        if (datos.OperacionId is not { } op || op == Guid.Empty)
        {
            errores.Add(new DetalleError("operacionId", "Es obligatorio: lo genera la terminal."));
        }

        if (datos.Tipo == TipoAnticipo)
        {
            if (datos.AnticipoId is not { } ant || ant == Guid.Empty)
            {
                errores.Add(new DetalleError("anticipoId", "Es obligatorio."));
            }

            if (datos.DocumentoId is not null || datos.Lineas is { Count: > 0 })
            {
                errores.Add(new DetalleError("documentoId", "La devolución de un anticipo no lleva documento ni líneas."));
            }
        }
        else if (datos.Tipo == TipoAbono)
        {
            if (datos.AbonoId is not { } ab || ab == Guid.Empty)
            {
                errores.Add(new DetalleError("abonoId", "Es obligatorio."));
            }

            if (datos.DocumentoId is not null || datos.AnticipoId is not null || datos.Lineas is { Count: > 0 })
            {
                errores.Add(new DetalleError("documentoId", "La reversa de un abono no lleva documento, anticipo ni líneas."));
            }
        }
        else if (datos.DocumentoId is not { } doc || doc == Guid.Empty)
        {
            errores.Add(new DetalleError("documentoId", "Es obligatorio."));
        }

        // También en el abono (SPEC-FIN-001 §5.1, IT-285): la versión del abono que se consultó; FIN la compara (409 core.version_obsoleta).
        if (datos.Version is null)
        {
            errores.Add(new DetalleError("version", datos.Tipo == TipoAbono ? "Es obligatoria: la del abono que se consultó." : "Es obligatoria: la del documento que se consultó."));
        }

        if (datos.Tipo == TipoDevolucion && (datos.Lineas is null || datos.Lineas.Count == 0))
        {
            errores.Add(new DetalleError("lineas", "Una devolución lleva al menos una línea."));
        }

        if (datos.Tipo == TipoCancelacion && datos.Lineas is { Count: > 0 })
        {
            errores.Add(new DetalleError("lineas", "Una cancelación no lleva líneas."));
        }

        var lista = datos.Reembolsos;
        if (lista is null || lista.Count == 0)
        {
            errores.Add(new DetalleError("reembolsos", "Debe llevar al menos un reembolso."));
        }
        else if (lista.Count > MaximoDeReembolsos)
        {
            errores.Add(new DetalleError("reembolsos", $"Máximo {MaximoDeReembolsos} reembolsos."));
        }

        var preparados = new List<(Guid Pago, Guid Compensa, string Forma, decimal Importe, string? Referencia)>();
        var vistos = new HashSet<Guid>();
        for (var i = 0; i < Math.Min(lista?.Count ?? 0, MaximoDeReembolsos); i++)
        {
            var r = lista![i];
            var pago = Validacion.Identificador($"reembolsos[{i}].pagoId", r.PagoId, errores);
            if (pago is { } g && !vistos.Add(g))
            {
                errores.Add(new DetalleError($"reembolsos[{i}].pagoId", "Está repetido."));
            }

            var compensa = Validacion.Identificador($"reembolsos[{i}].compensaAPagoId", r.CompensaAPagoId, errores);
            var forma = Validacion.Texto($"reembolsos[{i}].formaPagoId", r.FormaPagoId, Validacion.MaximoClaveDeForma, true, errores);
            var importe = Validacion.Importe($"reembolsos[{i}].importe", r.Importe, false, errores);
            var referencia = Validacion.Texto($"reembolsos[{i}].referencia", r.Referencia, 50, false, errores);
            if (pago is not null && compensa is not null && forma is not null && importe is not null)
            {
                preparados.Add((pago.Value, compensa.Value, forma, importe.Value, referencia));
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<IReadOnlyList<Renglon>>(ErroresCaja.DatosInvalidos(errores));
        }

        var resultado = new List<Renglon>(preparados.Count);
        var sinReferencia = new List<string>();
        for (var i = 0; i < preparados.Count; i++)
        {
            var (pago, compensa, clave, importe, referencia) = preparados[i];
            var forma = await formas.ObtenerAsync(sesion.EmpresaId, clave, ct);
            if (forma is null || !forma.Activa)
            {
                return Resultado.Fallo<IReadOnlyList<Renglon>>(ErroresCaja.PagoFormaNoValida($"reembolsos[{i}].formaPagoId"));
            }

            if (forma.RequiereReferencia && referencia is null)
            {
                sinReferencia.Add($"reembolsos[{i}].referencia");
            }

            if (referencia is not null && RepartoDePagos.PareceNumeroDeTarjeta(referencia))
            {
                return Resultado.Fallo<IReadOnlyList<Renglon>>(ErroresCaja.PagoReferenciaNoValida($"reembolsos[{i}].referencia"));
            }

            resultado.Add(new Renglon(pago, compensa, clave, importe, referencia, forma.EsEfectivo));
        }

        return sinReferencia.Count > 0
            ? Resultado.Fallo<IReadOnlyList<Renglon>>(ErroresCaja.PagoSinReferencia(sinReferencia))
            : Resultado.Correcto<IReadOnlyList<Renglon>>(resultado);
    }
}
