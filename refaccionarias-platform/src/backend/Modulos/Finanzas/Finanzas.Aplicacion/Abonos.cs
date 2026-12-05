using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>Un abono tal como está en la base.</summary>
public sealed record AbonoFila(
    Guid Id, string FolioSerie, long FolioNumero, Guid TerceroId, decimal Importe, string? ExcedenteTipo, Guid? SaldoFavorId, string Estado, Guid? TurnoId, Guid? ReversaId, Guid? ReversaMotivoId,
    Guid? ReversaAutorizacionId, DateTimeOffset? RevertidoEn, DateTimeOffset CreadoEn, Guid? CreadoPor, int Version, string Folio, decimal Cambio, decimal SaldoRestanteDelCliente);

/// <summary><see cref="IAbonos"/> (SPEC-FIN-001 §5.1, «Abono» y «Reversa de un abono»): POS abre la transacción; FIN bloquea y aplica sobre los saldos ya bloqueados.</summary>
public sealed class Abonos(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LibroDeCobranza libro, ValidacionDeCliente clientes, IFolios folios, RegistroDeCambios registro, IReloj reloj,
    IGeneradorIdentificador identificadores, IMotivos motivos, IAutorizaciones autorizaciones, ITerceros terceros) : IAbonos
{
    public const string TipoDeFolio = "fin.abono";
    public const string OrigenDeAbono = "fin.abono";

    public const string SeleccionDeAbono =
        "SELECT id, folio_serie, folio_numero, tercero_id, importe, excedente_tipo, saldo_favor_id, estado, turno_id, reversa_id, reversa_motivo_id, reversa_autorizacion_id, revertido_en, creado_en, creado_por, version, folio, cambio, saldo_restante_cliente "
        + "FROM fin_abono WHERE empresa_id = @e";

    public static AbonoFila MapaDeAbono(DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetInt64(2), l.GetGuid(3), l.GetDecimal(4), Lectura.TextoONulo(l, 5), Lectura.GuidONulo(l, 6), l.GetString(7), Lectura.GuidONulo(l, 8), Lectura.GuidONulo(l, 9),
            Lectura.GuidONulo(l, 10), Lectura.GuidONulo(l, 11), Lectura.FechaONula(l, 12), ComandosSql.Fecha(l, 13), Lectura.GuidONulo(l, 14), l.GetInt32(15), l.GetString(16), l.GetDecimal(17), l.GetDecimal(18));

    public async Task<Resultado<AbonoRegistrado>> RegistrarAsync(RegistrarAbonoComando comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        ExigirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var explicito = comando.Aplicaciones is { Count: > 0 };
        var errores = new List<DetalleError>();
        if (comando.AbonoId == Guid.Empty)
        {
            errores.Add(new DetalleError("abonoId", "Es obligatorio."));
        }

        if (comando.TerceroId == Guid.Empty)
        {
            errores.Add(new DetalleError("terceroId", "Es obligatorio."));
        }

        if (comando.ImporteAbonado <= 0 || !ReglasDeFinanzas.EsImporteValido(comando.ImporteAbonado))
        {
            errores.Add(new DetalleError("importeAbonado", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        if (comando.ImporteEnEfectivo < 0 || comando.ImporteEnEfectivo > comando.ImporteAbonado || !ReglasDeFinanzas.EsImporteValido(comando.ImporteEnEfectivo))
        {
            errores.Add(new DetalleError("importeEnEfectivo", "Debe estar entre cero y el importe abonado."));
        }

        if (comando.Observaciones is { Length: > 500 })
        {
            errores.Add(new DetalleError("observaciones", "No puede pasar de 500 caracteres."));
        }

        if (explicito)
        {
            for (var i = 0; i < comando.Aplicaciones!.Count; i++)
            {
                var a = comando.Aplicaciones[i];
                if (a.DocumentoPorCobrarId == Guid.Empty || a.Importe <= 0 || !ReglasDeFinanzas.EsImporteValido(a.Importe))
                {
                    errores.Add(new DetalleError($"aplicaciones[{i}]", "Debe indicar el documento y un importe mayor que cero de dos decimales como máximo."));
                }
            }

            if (comando.Aplicaciones.Select(a => a.DocumentoPorCobrarId).Distinct().Count() != comando.Aplicaciones.Count)
            {
                errores.Add(new DetalleError("aplicaciones", "Un documento solo puede aparecer una vez."));
            }

            if (comando.Aplicaciones.Sum(a => a.Importe) > comando.ImporteAbonado)
            {
                errores.Add(new DetalleError("aplicaciones", "Lo aplicado no puede pasar del importe del abono."));
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.DatosInvalidos(errores));
        }

        var datosDelCliente = await clientes.ClienteAsync(actor.EmpresaId, comando.TerceroId, cancelacion);
        if (datosDelCliente is null)
        {
            return Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.AbonoClienteInvalido());
        }

        // Todo lo que decide se lee con la línea del cliente y los documentos ya bloqueados: una venta o un abono simultáneos esperan su turno.
        var cliente = await libro.BloquearClienteAsync(actor.EmpresaId, comando.TerceroId, cancelacion);
        var previo = await LeerAsync(actor.EmpresaId, comando.AbonoId, cancelacion);
        if (previo is not null)
        {
            return Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.AbonoYaRegistradoConRegistro(await ArmarAsync(actor.EmpresaId, previo, cancelacion)));
        }

        IReadOnlyList<ParteDeAbono> partes;
        IReadOnlyList<DocumentoFila> abiertos = [];
        IReadOnlyList<DocumentoFila> tomados;
        if (explicito)
        {
            tomados = await libro.BloquearDocumentosAsync(cliente, [.. comando.Aplicaciones!.Select(a => a.DocumentoPorCobrarId)], cancelacion);
            var porId = tomados.ToDictionary(d => d.Id);
            foreach (var pedida in comando.Aplicaciones!)
            {
                if (!porId.TryGetValue(pedida.DocumentoPorCobrarId, out var d))
                {
                    return Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.NoExiste());
                }

                if (d.TerceroId != comando.TerceroId)
                {
                    return Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.DocumentoDeOtroCliente(d.Id));
                }

                if (d.Estado != "abierto" || pedida.Importe > d.Saldo)
                {
                    return Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.AbonoMayorQueElSaldo(d.Id, d.Estado == "abierto" ? d.Saldo : 0m));
                }
            }

            partes = [.. comando.Aplicaciones.Select(a => new ParteDeAbono(a.DocumentoPorCobrarId, a.Importe))];
        }
        else
        {
            abiertos = await libro.BloquearAbiertosAsync(cliente, cancelacion);
            tomados = abiertos;
            partes = ReglasDeFinanzas.RepartirPorAntiguedad(abiertos.Select(d => new DocumentoAbierto(d.Id, d.Saldo)), comando.ImporteAbonado);
        }

        var aplicado = partes.Sum(p => p.Importe);
        var sobrante = comando.ImporteAbonado - aplicado;
        var cambio = 0m;
        var aFavor = 0m;
        if (sobrante > 0m)
        {
            switch (comando.Excedente)
            {
                case null:
                    return Resultado.Fallo<AbonoRegistrado>(
                        aplicado == 0m && !explicito ? ErroresFinanzas.AbonoSinDeuda() : ErroresFinanzas.AbonoMayorQueLaDeuda(await libro.SaldoDelClienteAsync(actor.EmpresaId, comando.TerceroId, cancelacion), sobrante));
                case ExcedenteDeAbono.Cambio:
                    if (aplicado == 0m)
                    {
                        return Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.AbonoSinDeuda());
                    }

                    if (sobrante > comando.ImporteEnEfectivo)
                    {
                        return Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.CambioMayorQueElEfectivo(sobrante, comando.ImporteEnEfectivo));
                    }

                    cambio = sobrante;
                    break;
                default:
                    aFavor = sobrante;
                    break;
            }
        }

        var folio = await folios.SiguienteAsync(actor.SucursalId, TipoDeFolio, cancelacion);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<AbonoRegistrado>(folio.Error!);
        }

        var abonoId = comando.AbonoId;
        var importe = comando.ImporteAbonado - cambio;
        var restanteDelCliente = await libro.SaldoDelClienteAsync(actor.EmpresaId, comando.TerceroId, cancelacion) - aplicado;
        Guid? favorId = null;
        if (aFavor > 0m)
        {
            var favor = await SaldosFavorInternos.RegistrarAsync(sql, registro, identificadores, reloj, actor, cliente, new OrigenDeOperacion(OrigenDeAbono, abonoId), aFavor, null, cancelacion);
            if (!favor.EsCorrecto)
            {
                return Resultado.Fallo<AbonoRegistrado>(favor.Error!);
            }

            favorId = favor.Valor.SaldoFavorId;
        }

        var observaciones = string.IsNullOrWhiteSpace(comando.Observaciones) ? null : comando.Observaciones.Trim();
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fin_abono (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, tercero_id, importe, excedente_tipo, saldo_favor_id, estado, turno_id, observaciones, cambio, saldo_restante_cliente, " + Utiles.ColumnasDeCreacion + ") "
                + "VALUES (@id, @e, @s, @fs, @fn, @fo, @t, @imp, @ex, @sf, 'vigente', @turno, @obs, @cambio, @restante, " + Utiles.ValoresDeCreacion + ")",
                cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(
                    ("@id", abonoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@fs", folio.Valor.Prefijo), ("@fn", folio.Valor.Numero), ("@fo", folio.Valor.Texto), ("@t", comando.TerceroId), ("@imp", importe),
                    ("@ex", aFavor > 0m ? "saldoFavor" : cambio > 0m ? "cambio" : null), ("@sf", favorId), ("@turno", comando.TurnoId), ("@obs", observaciones), ("@cambio", cambio), ("@restante", restanteDelCliente)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            var otro = await LeerAsync(actor.EmpresaId, abonoId, cancelacion);
            return otro is null
                ? Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.DatoInvalido("abonoId", "El folio o el identificador ya existen."))
                : Resultado.Fallo<AbonoRegistrado>(ErroresFinanzas.AbonoYaRegistradoConRegistro(await ArmarAsync(actor.EmpresaId, otro, cancelacion)));
        }

        var porDocumento = tomados.ToDictionary(d => d.Id);
        var aplicaciones = new List<AplicacionDeEvento>();
        var documentos = new List<SaldoPorCobrar>();
        var respuesta = new List<AplicacionDeAbono>();
        foreach (var parte in partes)
        {
            var documento = porDocumento[parte.DocumentoId];
            var (aplicacion, estado) = await libro.AplicarAsync(actor, documento, new OrigenDeOperacion(OrigenDeAbono, abonoId), "abono", parte.Importe, null, cancelacion);
            aplicaciones.Add(aplicacion);
            documentos.Add(estado);
            respuesta.Add(new AplicacionDeAbono(documento.Id, documento.Folio, parte.Importe, estado.Saldo));
        }

        var restante = restanteDelCliente;
        await registro.BitacoraAsync(
            "fin_abono", abonoId, "crear", null,
            new Dictionary<string, object?>
            {
                ["tercero_id"] = comando.TerceroId,
                ["folio"] = folio.Valor.Texto,
                ["importe"] = importe,
                ["excedente_tipo"] = aFavor > 0m ? "saldoFavor" : cambio > 0m ? "cambio" : null,
                ["aplicado"] = aplicado,
                ["cambio"] = cambio,
            },
            cancelacion);
        await registro.EventoAsync(
            actor, EventosDeFinanzas.AbonoRegistrado,
            new
            {
                abonoId,
                folio = folio.Valor.Texto,
                folioSerie = folio.Valor.Prefijo,
                folioNumero = folio.Valor.Numero,
                terceroId = comando.TerceroId,
                importe,
                excedenteTipo = aFavor > 0m ? "saldoFavor" : cambio > 0m ? "cambio" : null,
                excedenteSaldoFavor = aFavor,
                saldoFavorId = favorId,
                estado = "vigente",
                turnoId = comando.TurnoId,
                creadoEn = Utiles.Truncar(reloj.Ahora),
                aplicaciones,
                documentos,
            },
            cancelacion);
        return Resultado.Correcto(new AbonoRegistrado(
            abonoId, folio.Valor.Texto, comando.TerceroId, importe, respuesta, favorId is { } f ? new SaldoFavorGenerado(f, aFavor) : null, cambio, restante, datosDelCliente.Nombre));
    }

    public async Task<Resultado<AbonoRevertido>> RevertirAsync(
        Guid abonoId, Guid motivoId, Guid? autorizacionId, OrigenDeOperacion origen, DateTimeOffset fechaOperacion, CancellationToken cancelacion, int? version = null)
    {
        ExigirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (abonoId == Guid.Empty)
        {
            errores.Add(new DetalleError("abonoId", "Es obligatorio."));
        }

        if (motivoId == Guid.Empty)
        {
            errores.Add(new DetalleError("motivoId", "Es obligatorio."));
        }

        if (origen is null || origen.Id == Guid.Empty)
        {
            errores.Add(new DetalleError("origen", "El identificador de la reversa es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AbonoRevertido>(ErroresFinanzas.DatosInvalidos(errores));
        }

        var visto = await LeerAsync(actor.EmpresaId, abonoId, cancelacion);
        if (visto is null)
        {
            return Resultado.Fallo<AbonoRevertido>(ErroresFinanzas.NoExiste());
        }

        if (!await motivos.ExisteActivoAsync(actor.EmpresaId, motivoId, cancelacion))
        {
            return Resultado.Fallo<AbonoRevertido>(ErroresFinanzas.DatoInvalido("motivoId", "El motivo no existe o no está activo."));
        }

        var cliente = await libro.BloquearClienteAsync(actor.EmpresaId, visto.TerceroId, cancelacion);
        var abono = await sql.PrimeroAsync(SeleccionDeAbono + " AND id = @id FOR UPDATE", MapaDeAbono, cancelacion, ("@e", actor.EmpresaId), ("@id", abonoId)) ?? visto;
        var filas = await sql.ListarAsync(
            LibroDeCobranza.SeleccionDeAplicacion + " AND origen_tipo = @ot AND origen_id = @oi ORDER BY creado_en, id", LibroDeCobranza.MapaDeAplicacion, cancelacion,
            ("@e", actor.EmpresaId), ("@ot", OrigenDeAbono), ("@oi", abonoId));
        if (abono.Estado == "revertido")
        {
            if (abono.ReversaId != origen!.Id)
            {
                return Resultado.Fallo<AbonoRevertido>(ErroresFinanzas.AbonoRevertidoYa(abonoId));
            }

            var reabiertos = filas.Where(f => f.Tipo == "reversa").Select(f => f.DocumentoCobrarId).Distinct().ToList();
            var saldos = new List<DocumentoReabierto>();
            foreach (var d in await libro.BloquearDocumentosAsync(cliente, reabiertos, cancelacion))
            {
                saldos.Add(new DocumentoReabierto(d.Id, d.Saldo));
            }

            return Resultado.Correcto(new AbonoRevertido(abonoId, "revertido", abono.Importe, saldos));
        }

        if (version is not null && version != abono.Version)
        {
            return Resultado.Fallo<AbonoRevertido>(ErroresFinanzas.VersionObsoleta());
        }

        var originales = filas.Where(f => f.Tipo == "abono").ToList();
        var documentosTomados = await libro.BloquearDocumentosAsync(cliente, [.. originales.Select(f => f.DocumentoCobrarId)], cancelacion);
        var porDocumento = documentosTomados.ToDictionary(d => d.Id);

        // Qué aplicaciones siguen vigentes y cuáles ya se movieron a saldo a favor porque se canceló la venta.
        var compensadasPor = new Dictionary<Guid, AplicacionFila>();
        foreach (var d in documentosTomados)
        {
            foreach (var f in (await libro.AplicacionesDeAsync(actor.EmpresaId, d.Id, cancelacion)).Where(x => x.Tipo == "reversa" && x.CompensaAId is not null))
            {
                compensadasPor[f.CompensaAId!.Value] = f;
            }
        }

        var vigentes = originales.Where(f => !compensadasPor.ContainsKey(f.Id)).ToList();
        var porCancelacion = originales.Where(f => compensadasPor.ContainsKey(f.Id)).GroupBy(f => f.DocumentoCobrarId).ToList();

        // Lo que impide la reversa se decide antes de escribir nada.
        // Si una devolución convirtió en saldo a favor lo abonado a alguno de sus documentos, revertir volvería a cobrar mercancía devuelta (DEC-219, H-45 A). Con varios abonos
        // en el documento no se distingue cuál se convirtió: se bloquean todos (DEC-228).
        if (documentosTomados.Count > 0)
        {
            var devuelto = Convert.ToDecimal(
                await sql.EscalarAsync(
                    "SELECT COALESCE(SUM(importe), 0) FROM fin_devolucion_de_abono WHERE empresa_id = @e AND documento_cobrar_id IN (" + Utiles.Lista("@d", documentosTomados.Count) + ")", cancelacion,
                    [("@e", actor.EmpresaId), .. documentosTomados.Select((d, i) => ($"@d{i}", (object?)d.Id))]),
                System.Globalization.CultureInfo.InvariantCulture);
            if (devuelto > 0m)
            {
                return Resultado.Fallo<AbonoRevertido>(ErroresFinanzas.AbonoDevueltoASaldoFavorPor(devuelto));
            }
        }

        // Los saldos a favor que la reversa toca se bloquean juntos, por identificador y en una sola lectura (después de la línea y de los documentos).
        var idsDeFavor = new List<Guid>();
        if (abono.SaldoFavorId is { } sf)
        {
            idsDeFavor.Add(sf);
        }

        if (porCancelacion.Count > 0)
        {
            var llaves = porCancelacion.Select(g => g.Key).ToList();
            idsDeFavor.AddRange(
                await sql.ListarAsync(
                    "SELECT id FROM fin_saldo_favor WHERE empresa_id = @e AND origen_tipo = 'fin.documento_cobrar' AND origen_id IN (" + Utiles.Lista("@o", llaves.Count) + ")", l => l.GetGuid(0), cancelacion,
                    [("@e", actor.EmpresaId), .. llaves.Select((d, i) => ($"@o{i}", (object?)d))]));
        }

        var bloqueados = await SaldosFavorInternos.BloquearAsync(sql, cliente, idsDeFavor, cancelacion);
        var favoresDeCancelacion = new Dictionary<Guid, SaldoFavorFila>();
        foreach (var grupo in porCancelacion)
        {
            var f = bloqueados.FirstOrDefault(x => x.OrigenTipo == "fin.documento_cobrar" && x.OrigenId == grupo.Key);
            var necesario = grupo.Sum(x => x.Importe);
            if (f is null || f.Saldo < necesario)
            {
                return Resultado.Fallo<AbonoRevertido>(ErroresFinanzas.SaldoFavorDelAbonoUsado(f is null ? necesario : necesario - f.Saldo));
            }

            favoresDeCancelacion[grupo.Key] = f;
        }

        var favorDelAbono = abono.SaldoFavorId is { } favorId ? bloqueados.FirstOrDefault(x => x.Id == favorId) : null;
        if (favorDelAbono is not null && favorDelAbono.Saldo < favorDelAbono.Importe)
        {
            return Resultado.Fallo<AbonoRevertido>(ErroresFinanzas.SaldoFavorDelAbonoUsado(favorDelAbono.Importe - favorDelAbono.Saldo));
        }

        // La autorización se valida y se consume aquí, siempre y en esta transacción, ligada a la acción, a este abono y a su importe, de un solo uso (BR-CORE-004). Con un identificador
        // que no sirve (al azar, de otro abono, de otro importe o ya usada) la reversa no ocurre; sin identificador, deja la solicitud pendiente.
        var exigida = await autorizaciones.ExigirAsync(
            new PeticionDeAutorizacion(
                PermisosDeFinanzas.AbonoAutorizarReversa, "fin.abono", abonoId, abono.Importe, UnidadDeValor.Importe, 0m, true, autorizacionId,
                Descripcion: "Reversa de un abono",
                Detalles: [new DetalleDeAutorizacion("Folio", abono.Folio), new DetalleDeAutorizacion("Importe", abono.Importe.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))]),
            cancelacion);
        if (!exigida.EsCorrecto)
        {
            return Resultado.Fallo<AbonoRevertido>(exigida.Error!);
        }

        var autorizacionUsada = exigida.Valor;

        var destino = new OrigenDeOperacion(OrigenDeAbono, abonoId);
        var eventos = new List<AplicacionDeEvento>();
        var estados = new Dictionary<Guid, SaldoPorCobrar>();
        foreach (var original in vigentes)
        {
            var (reversa, estado) = await libro.AplicarAsync(actor, porDocumento[original.DocumentoCobrarId], destino, "reversa", original.Importe, original.Id, cancelacion);
            eventos.Add(reversa);
            estados[original.DocumentoCobrarId] = estado;
        }

        var movimientos = new List<object>();
        var usos = new List<object>();
        if (favorDelAbono is not null)
        {
            var (uso, nuevo) = await SaldosFavorInternos.UsarAsync(sql, registro, identificadores, reloj, actor, favorDelAbono, destino, favorDelAbono.Importe, null, "revertir_abono", cancelacion, autorizacionUsada);
            movimientos.Add(SaldosFavorInternos.CuerpoDeSaldo(nuevo));
            usos.Add(SaldosFavorInternos.CuerpoDeUso(uso));
        }

        foreach (var grupo in porCancelacion)
        {
            var (uso, nuevo) = await SaldosFavorInternos.UsarAsync(sql, registro, identificadores, reloj, actor, favoresDeCancelacion[grupo.Key], destino, grupo.Sum(x => x.Importe), null, "revertir_abono", cancelacion, autorizacionUsada);
            movimientos.Add(SaldosFavorInternos.CuerpoDeSaldo(nuevo));
            usos.Add(SaldosFavorInternos.CuerpoDeUso(uso));
        }

        try
        {
            _ = await sql.EjecutarAsync(
                "UPDATE fin_abono SET estado = 'revertido', reversa_id = @r, reversa_motivo_id = @m, reversa_autorizacion_id = @a, revertido_en = @en, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@r", origen!.Id), ("@m", motivoId), ("@a", autorizacionUsada), ("@en", Utiles.Truncar(fechaOperacion)), ("@id", abonoId), ("@e", actor.EmpresaId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<AbonoRevertido>(ErroresFinanzas.DatoInvalido("operacionId", "Ese identificador ya se usó en la reversa de otro abono."));
        }

        await registro.BitacoraAsync(
            "fin_abono", abonoId, "revertir", new Dictionary<string, object?> { ["estado"] = "vigente" },
            new Dictionary<string, object?> { ["estado"] = "revertido", ["reversa_id"] = origen.Id, ["motivo_id"] = motivoId, ["importe"] = abono.Importe }, cancelacion, autorizacionUsada);
        if (usos.Count > 0)
        {
            await registro.EventoAsync(actor, EventosDeFinanzas.SaldoFavorMovido, new { terceroId = abono.TerceroId, movimiento = "aplicacion", saldos = movimientos, aplicaciones = usos }, cancelacion);
        }

        await registro.EventoAsync(
            actor, EventosDeFinanzas.AbonoRevertido,
            new { abonoId, folio = abono.Folio, terceroId = abono.TerceroId, importe = abono.Importe, estado = "revertido", motivoId, autorizacionId = autorizacionUsada, aplicaciones = eventos, documentos = estados.Values.ToList() },
            cancelacion);
        return Resultado.Correcto(new AbonoRevertido(abonoId, "revertido", abono.Importe, [.. estados.Values.Select(s => new DocumentoReabierto(s.DocumentoPorCobrarId, s.Saldo))]));
    }

    /// <summary>El abono con lo que aplicó, para responder el 409 de un identificador repetido (con el registro) y el detalle.</summary>
    public async Task<AbonoRegistrado> ArmarAsync(Guid empresaId, AbonoFila abono, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT a.documento_cobrar_id, a.importe, d.folio, a.saldo_despues FROM fin_abono_aplicacion a JOIN fin_documento_cobrar d ON d.id = a.documento_cobrar_id AND d.empresa_id = a.empresa_id "
            + "WHERE a.empresa_id = @e AND a.origen_tipo = @ot AND a.origen_id = @oi AND a.tipo = 'abono' ORDER BY a.creado_en, a.id",
            l => new AplicacionDeAbono(l.GetGuid(0), Lectura.TextoONulo(l, 2) ?? string.Empty, l.GetDecimal(1), l.GetDecimal(3)), cancelacion,
            ("@e", empresaId), ("@ot", OrigenDeAbono), ("@oi", abono.Id));
        var favorImporte = abono.SaldoFavorId is null
            ? 0m
            : Convert.ToDecimal(await sql.EscalarAsync("SELECT importe FROM fin_saldo_favor WHERE id = @id AND empresa_id = @e", cancelacion, ("@id", abono.SaldoFavorId), ("@e", empresaId)), System.Globalization.CultureInfo.InvariantCulture);
        return new AbonoRegistrado(
            abono.Id, abono.Folio, abono.TerceroId, abono.Importe, filas, abono.SaldoFavorId is { } f ? new SaldoFavorGenerado(f, favorImporte) : null, abono.Cambio, abono.SaldoRestanteDelCliente,
            (await terceros.ObtenerAsync(empresaId, abono.TerceroId, cancelacion))?.Nombre ?? string.Empty);
    }

    public Task<AbonoFila?> LeerAsync(Guid empresaId, Guid abonoId, CancellationToken cancelacion) =>
        sql.PrimeroAsync(SeleccionDeAbono + " AND id = @id", MapaDeAbono, cancelacion, ("@e", empresaId), ("@id", abonoId));

    private void ExigirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("El contrato de abonos se llama dentro de la transacción del cobro o del reembolso que lo usa (SPEC-FIN-001 §5.1).");
        }
    }
}
