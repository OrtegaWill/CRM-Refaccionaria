using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>Lo que se necesita saber de un cliente para vender a crédito y para mostrar su línea: lo vencido y los días de gracia.</summary>
public sealed class CalculoDeCredito(IParametros parametros, IZonaDeLaSucursal zona, IReloj reloj, LibroDeCobranza libro)
{
    public const string ParametroDiasDeGracia = "fin.dias_gracia";

    /// <summary>Los días de gracia de la empresa; sin valor se toma 0 (SPEC-FIN-001 duda N3).</summary>
    public async Task<int> DiasDeGraciaAsync(CancellationToken cancelacion)
    {
        var p = await parametros.ObtenerAsync(ParametroDiasDeGracia, cancelacion);
        return p.EsCorrecto && int.TryParse(p.Valor.Valor, out var dias) && dias >= 0 ? dias : 0;
    }

    public Task<DateOnly> HoyAsync(CancellationToken cancelacion) => zona.FechaLocalAsync(reloj.Ahora, cancelacion);

    /// <summary>Saldo, vencido y disponible del cliente. Con la línea bloqueada es exacto; sin bloqueo es una lectura para avisar.</summary>
    public async Task<(decimal Saldo, int Documentos, decimal ImporteVencido, int DiasMaximo)> SaldosAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion)
    {
        var gracia = await DiasDeGraciaAsync(cancelacion);
        var hoy = await HoyAsync(cancelacion);
        var abiertos = await libro.ConSaldoAsync(empresaId, terceroId, cancelacion);
        var saldo = abiertos.Sum(d => d.Saldo);
        var vencidos = abiertos.Where(d => ReglasDeFinanzas.EstaVencido(d.Saldo, d.Vence, gracia, hoy)).ToList();
        return (saldo, vencidos.Count, vencidos.Sum(d => d.Saldo), vencidos.Count == 0 ? 0 : vencidos.Max(d => ReglasDeFinanzas.DiasVencido(d.Saldo, d.Vence, hoy)));
    }
}

/// <summary>Valida que el tercero sea un cliente identificado de la empresa (BR-TER-005).</summary>
public sealed class ValidacionDeCliente(ITerceros terceros)
{
    public async Task<TerceroResumen?> ClienteAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion)
    {
        var t = await terceros.ObtenerAsync(empresaId, terceroId, cancelacion);
        return t is { EsPublicoGeneral: false, Estado: "activo" } && t.Roles.Contains("cliente") ? t : null;
    }
}

/// <summary>
/// <see cref="ICredito"/> (SPEC-FIN-001 §5.1): se llama dentro de la transacción de VEN, que es su dueña; FIN no abre ni cierra ninguna. El bloqueo de la línea del cliente
/// serializa todas las ventas a crédito y toda reducción de saldo del mismo cliente.
/// </summary>
public sealed class Credito(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LibroDeCobranza libro, CalculoDeCredito calculo, ValidacionDeCliente clientes,
    RegistroDeCambios registro, IAutorizaciones autorizaciones, IZonaDeLaSucursal zona, IReloj reloj, IGeneradorIdentificador identificadores) : ICredito
{
    public const string AccionExcedente = PermisosDeFinanzas.CreditoAutorizarExcedente;
    public const string TipoDocumentoDeVenta = "ven.documento";

    /// <summary>
    /// El documento al que se liga la autorización de excedente: huella del documento de venta y del cliente (BR-CORE-004, DEC-219; como DEC-147). CORE no ve al cliente:
    /// si cambia cualquiera de los dos, la huella es otra y la aprobación anterior ya no sirve.
    /// </summary>
    private static Guid DocumentoDeAutorizacion(Guid documentoVentaId, Guid terceroId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{AccionExcedente}|{documentoVentaId}|{terceroId}"))[..16]);

    public async Task<CreditoConsultado?> ConsultarDisponibleAsync(Guid terceroId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var linea = await libro.LeerLineaAsync(sesion.EmpresaId, terceroId, cancelacion);
        if (linea is null)
        {
            return null;
        }

        var (saldo, documentos, vencido, dias) = await calculo.SaldosAsync(sesion.EmpresaId, terceroId, cancelacion);
        return new CreditoConsultado(
            linea.Limite, saldo, ReglasDeFinanzas.Disponible(linea.Limite, saldo), ReglasDeFinanzas.Excedido(linea.Limite, saldo),
            new VencidoDeCliente(documentos > 0, vencido, dias), linea.Estado == "activa" ? EstadoDeLineaDeCredito.Activa : EstadoDeLineaDeCredito.Cancelada);
    }

    public async Task<Resultado<DocumentoPorCobrarCreado>> ValidarYCrearDocumentoAsync(
        Guid terceroId, Guid documentoVentaId, decimal importe, DateTimeOffset fechaOperacion, Guid? autorizacionId, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        var errores = new List<DetalleError>();
        if (documentoVentaId == Guid.Empty)
        {
            errores.Add(new DetalleError("documentoVentaId", "Es obligatorio."));
        }

        if (importe <= 0 || !ReglasDeFinanzas.EsImporteValido(importe))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<DocumentoPorCobrarCreado>(ErroresFinanzas.DatosInvalidos(errores));
        }

        var cliente = await clientes.ClienteAsync(actor.EmpresaId, terceroId, cancelacion);
        if (cliente is null)
        {
            return Resultado.Fallo<DocumentoPorCobrarCreado>(ErroresFinanzas.ClienteDeCreditoNoValido());
        }

        // El candado del cliente es lo primero: todo lo que sigue se lee y se escribe con las ventas, las líneas y las reducciones de este cliente en fila.
        var bloqueado = await libro.BloquearClienteAsync(actor.EmpresaId, terceroId, cancelacion);
        var linea = bloqueado.Linea;
        var existente = await libro.LeerPorVentaAsync(actor.EmpresaId, documentoVentaId, cancelacion);
        if (existente is not null)
        {
            if (existente.TerceroId != terceroId || existente.Importe != importe)
            {
                return Resultado.Fallo<DocumentoPorCobrarCreado>(ErroresFinanzas.DocumentoYaRegistrado(existente.Id));
            }

            var l = linea;
            var s = await libro.SaldoDelClienteAsync(actor.EmpresaId, terceroId, cancelacion);
            return Resultado.Correcto(new DocumentoPorCobrarCreado(existente.Id, existente.Vence, existente.Saldo, ReglasDeFinanzas.Disponible(l?.Limite ?? 0m, s)));
        }

        if (linea is null)
        {
            return Resultado.Fallo<DocumentoPorCobrarCreado>(ErroresFinanzas.SinLineaDeCredito());
        }

        if (linea.Estado != "activa")
        {
            return Resultado.Fallo<DocumentoPorCobrarCreado>(ErroresFinanzas.LineaCancelada());
        }

        var (saldo, documentosVencidos, importeVencido, _) = await calculo.SaldosAsync(actor.EmpresaId, terceroId, cancelacion);
        var disponible = ReglasDeFinanzas.Disponible(linea.Limite, saldo);
        var porVencido = documentosVencidos > 0;
        var sinDisponible = importe > disponible;
        Guid? autorizacionUsada = null;
        if (porVencido || sinDisponible)
        {
            var limiteUsuario = porVencido ? 0m : disponible;
            var peticion = new PeticionDeAutorizacion(
                AccionExcedente, TipoDocumentoDeVenta, DocumentoDeAutorizacion(documentoVentaId, terceroId), importe, UnidadDeValor.Importe, limiteUsuario, true, autorizacionId,
                Descripcion: porVencido ? "Venta a crédito a un cliente con saldo vencido" : "Venta a crédito por encima del crédito disponible",
                Detalles:
                [
                    new DetalleDeAutorizacion("Cliente", cliente.Nombre),
                    new DetalleDeAutorizacion("Importe a crédito", importe.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)),
                    new DetalleDeAutorizacion("Crédito disponible", disponible.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)),
                    new DetalleDeAutorizacion("Saldo vencido", importeVencido.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)),
                ]);
            var exigida = await autorizaciones.ExigirAsync(peticion, cancelacion);
            if (!exigida.EsCorrecto)
            {
                return Resultado.Fallo<DocumentoPorCobrarCreado>(exigida.Error!);
            }

            autorizacionUsada = exigida.Valor;
        }

        var fechaDocumento = await zona.FechaLocalAsync(fechaOperacion, cancelacion);
        var vence = ReglasDeFinanzas.Vence(fechaDocumento, linea.DiasPlazo);
        var id = identificadores.Nuevo();
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fin_documento_cobrar (id, empresa_id, sucursal_id, tercero_id, documento_venta_id, origen_tipo, fecha_documento, importe, saldo, vence, estado, " + Utiles.ColumnasDeCreacion + ") "
                + "VALUES (@id, @e, @s, @t, @v, 'ven.documento', @f, @imp, @imp, @vence, 'abierto', " + Utiles.ValoresDeCreacion + ")",
                cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(
                    ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@t", terceroId), ("@v", documentoVentaId), ("@f", fechaDocumento), ("@imp", importe), ("@vence", vence)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            var otro = await libro.LeerPorVentaAsync(actor.EmpresaId, documentoVentaId, cancelacion);
            return Resultado.Fallo<DocumentoPorCobrarCreado>(ErroresFinanzas.DocumentoYaRegistrado(otro?.Id ?? Guid.Empty));
        }

        await registro.BitacoraAsync(
            "fin_documento_cobrar", id, "crear", null,
            new Dictionary<string, object?> { ["tercero_id"] = terceroId, ["documento_venta_id"] = documentoVentaId, ["importe"] = importe, ["vence"] = vence.ToString("O", System.Globalization.CultureInfo.InvariantCulture) },
            cancelacion, autorizacionUsada);
        var despues = ReglasDeFinanzas.Disponible(linea.Limite, saldo + importe);
        if (despues == 0m && disponible > 0m)
        {
            await registro.EventoAsync(actor, EventosDeFinanzas.CreditoBloqueado, new { terceroId, motivo = "limite", saldo = saldo + importe, limite = linea.Limite }, cancelacion);
        }

        return Resultado.Correcto(new DocumentoPorCobrarCreado(id, vence, importe, despues));
    }

    public async Task FijarFolioAsync(Guid documentoVentaId, string serie, long numero, DateTimeOffset fecha, string folio, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        ArgumentException.ThrowIfNullOrWhiteSpace(serie);
        ArgumentException.ThrowIfNullOrWhiteSpace(folio);
        var actor = Actor.De(contexto.SesionRequerida);
        var previo = await libro.LeerPorVentaAsync(actor.EmpresaId, documentoVentaId, cancelacion)
            ?? throw new InvalidOperationException("FijarFolioAsync se llama después de ValidarYCrearDocumentoAsync, en la misma transacción (SPEC-FIN-001 duda T3).");
        if (previo.FolioSerie is not null)
        {
            return;
        }

        var cliente = await libro.BloquearClienteAsync(actor.EmpresaId, previo.TerceroId, cancelacion);
        var documento = await libro.BloquearPorVentaAsync(cliente, documentoVentaId, cancelacion) ?? previo;
        if (documento.FolioSerie is not null)
        {
            return;
        }

        _ = await sql.EjecutarAsync(
            "UPDATE fin_documento_cobrar SET folio_serie = @fs, folio_numero = @fn, folio = @fo, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
            cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@fs", serie), ("@fn", numero), ("@fo", folio), ("@id", documento.Id), ("@e", actor.EmpresaId)));
        await registro.EventoAsync(
            actor, EventosDeFinanzas.DocumentoCobrarRegistrado,
            new
            {
                documentoPorCobrarId = documento.Id,
                terceroId = documento.TerceroId,
                documentoVentaId,
                folio,
                folioSerie = serie,
                folioNumero = numero,
                fechaDocumento = documento.FechaDocumento,
                importe = documento.Importe,
                saldo = documento.Saldo,
                vence = documento.Vence,
                estado = "abierto",
                creadoEn = Utiles.Truncar(reloj.Ahora),
                origenTipo = documento.OrigenTipo,
                referenciaAnterior = (string?)null,
            },
            cancelacion, RegistroDeCambios.VersionDeDocumentoRegistrado);
    }

    public async Task<SaldoDeDocumento?> SaldoDeDocumentoAsync(Guid documentoVentaId, CancellationToken cancelacion)
    {
        var d = await libro.LeerPorVentaAsync(contexto.SesionRequerida.EmpresaId, documentoVentaId, cancelacion);
        return d is null ? null : new SaldoDeDocumento(d.Importe, d.Saldo);
    }

    public async Task<Resultado<SaldoReducido>> ReducirSaldoDeDocumentoAsync(Guid documentoVentaId, decimal importeMaximo, OrigenDeOperacion origen, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (importeMaximo <= 0 || !ReglasDeFinanzas.EsImporteValido(importeMaximo))
        {
            errores.Add(new DetalleError("importeMaximo", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        if (origen is null || string.IsNullOrWhiteSpace(origen.Tipo) || origen.Id == Guid.Empty)
        {
            errores.Add(new DetalleError("origen", "Es obligatorio: tipo e identificador."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<SaldoReducido>(ErroresFinanzas.DatosInvalidos(errores));
        }

        var previo = await libro.LeerPorVentaAsync(actor.EmpresaId, documentoVentaId, cancelacion);
        if (previo is null)
        {
            return Resultado.Fallo<SaldoReducido>(ErroresFinanzas.DocumentoPorCobrarNoExiste());
        }

        var cliente = await libro.BloquearClienteAsync(actor.EmpresaId, previo.TerceroId, cancelacion);
        var documento = await libro.BloquearPorVentaAsync(cliente, documentoVentaId, cancelacion) ?? previo;
        var yaAplicado = await sql.EscalarAsync(
            "SELECT COALESCE(SUM(importe), 0) FROM fin_abono_aplicacion WHERE empresa_id = @e AND documento_cobrar_id = @d AND origen_tipo = @ot AND origen_id = @oi AND tipo = 'devolucion'",
            cancelacion, ("@e", actor.EmpresaId), ("@d", documento.Id), ("@ot", origen!.Tipo), ("@oi", origen.Id));
        var repetido = Convert.ToDecimal(yaAplicado, System.Globalization.CultureInfo.InvariantCulture);
        if (repetido > 0m)
        {
            return Resultado.Correcto(new SaldoReducido(repetido, documento.Saldo));
        }

        var reducido = Math.Min(importeMaximo, documento.Saldo);
        if (reducido <= 0m)
        {
            return Resultado.Correcto(new SaldoReducido(0m, documento.Saldo));
        }

        var (aplicacion, estado) = await libro.AplicarAsync(actor, documento, origen, "devolucion", reducido, null, cancelacion);
        await registro.BitacoraAsync(
            "fin_documento_cobrar", documento.Id, "devolucion", new Dictionary<string, object?> { ["saldo"] = documento.Saldo, ["estado"] = documento.Estado },
            new Dictionary<string, object?> { ["saldo"] = estado.Saldo, ["estado"] = estado.Estado, ["importe"] = reducido, ["origen_tipo"] = origen.Tipo, ["origen_id"] = origen.Id }, cancelacion);
        await registro.EventoAsync(
            actor, EventosDeFinanzas.AplicacionRegistrada, new { terceroId = documento.TerceroId, origen, aplicaciones = new[] { aplicacion }, documentos = new[] { estado } }, cancelacion);
        return Resultado.Correcto(new SaldoReducido(reducido, estado.Saldo));
    }

    public async Task<Resultado<AbonosDeclarados>> DeclararAbonosASaldoFavorAsync(Guid documentoVentaId, decimal importe, OrigenDeOperacion origen, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (importe <= 0 || !ReglasDeFinanzas.EsImporteValido(importe))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        if (origen is null || string.IsNullOrWhiteSpace(origen.Tipo) || origen.Tipo.Length > 60 || origen.Id == Guid.Empty)
        {
            errores.Add(new DetalleError("origen", "Es obligatorio: tipo (60 caracteres como máximo) e identificador."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AbonosDeclarados>(ErroresFinanzas.DatosInvalidos(errores));
        }

        var previo = await libro.LeerPorVentaAsync(actor.EmpresaId, documentoVentaId, cancelacion);
        if (previo is null)
        {
            return Resultado.Fallo<AbonosDeclarados>(ErroresFinanzas.DocumentoPorCobrarNoExiste());
        }

        // El mismo candado que toma la reversa de un abono: una de las dos espera y ve lo que dejó la otra.
        var cliente = await libro.BloquearClienteAsync(actor.EmpresaId, previo.TerceroId, cancelacion);
        var documento = await libro.BloquearPorVentaAsync(cliente, documentoVentaId, cancelacion) ?? previo;
        var declarada = await sql.PrimeroAsync(
            "SELECT documento_cobrar_id, importe FROM fin_devolucion_de_abono WHERE empresa_id = @e AND origen_tipo = @ot AND origen_id = @oi",
            l => new AbonosDeclarados(l.GetGuid(0), l.GetDecimal(1)), cancelacion, ("@e", actor.EmpresaId), ("@ot", origen!.Tipo), ("@oi", origen.Id));
        if (declarada is not null)
        {
            return declarada.DocumentoPorCobrarId == documento.Id && declarada.Importe == importe
                ? Resultado.Correcto(declarada)
                : Resultado.Fallo<AbonosDeclarados>(ErroresFinanzas.DatoInvalido("origen", "Ese origen ya declaró otro documento u otro importe."));
        }

        var abonado = (await libro.AplicacionesDeAsync(actor.EmpresaId, documento.Id, cancelacion)).ToList();
        var compensadas = abonado.Where(f => f.CompensaAId is not null).Select(f => f.CompensaAId!.Value).ToHashSet();
        var vigente = abonado.Where(f => f.Tipo == "abono" && !compensadas.Contains(f.Id)).Sum(f => f.Importe);
        var yaDeclarado = Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(importe), 0) FROM fin_devolucion_de_abono WHERE empresa_id = @e AND documento_cobrar_id = @d", cancelacion, ("@e", actor.EmpresaId), ("@d", documento.Id)),
            System.Globalization.CultureInfo.InvariantCulture);
        var porDescuentos = abonado.Where(f => f.Tipo == Abonos.TipoDescuento && !compensadas.Contains(f.Id)).Sum(f => f.Importe);
        var convertible = vigente - yaDeclarado;
        if (documento.Saldo == 0m && importe > convertible && importe <= convertible + porDescuentos)
        {
            // Lo que falta fue un descuento por liquidación, no dinero (SPEC-FIN-001 §15.7): repetir la devolución no lo cambia.
            return Resultado.Fallo<AbonosDeclarados>(ErroresFinanzas.DescuentoNoConvertible(convertible));
        }

        if (documento.Saldo != 0m || importe > convertible)
        {
            // VEN calculó lo abonado con una lectura sin candado y otro movimiento lo cambió: no se declara ni se ajusta en silencio.
            throw new OperacionGanadaPorOtraException("Los abonos del documento por cobrar cambiaron durante la devolución; se repite completa.");
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO fin_devolucion_de_abono (empresa_id, origen_tipo, origen_id, sucursal_id, documento_cobrar_id, importe, " + Utiles.ColumnasDeCreacion + ") VALUES (@e, @ot, @oi, @s, @d, @imp, " + Utiles.ValoresDeCreacion + ")",
            cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@e", actor.EmpresaId), ("@ot", origen.Tipo), ("@oi", origen.Id), ("@s", actor.SucursalId), ("@d", documento.Id), ("@imp", importe)));
        await registro.BitacoraAsync(
            "fin_documento_cobrar", documento.Id, "abonos_a_saldo_favor", null,
            new Dictionary<string, object?> { ["importe"] = importe, ["origen_tipo"] = origen.Tipo, ["origen_id"] = origen.Id }, cancelacion);
        return Resultado.Correcto(new AbonosDeclarados(documento.Id, importe));
    }

    public async Task<Resultado<DocumentoPorCobrarCancelado>> CancelarDocumentoPorCobrarAsync(Guid documentoVentaId, OrigenDeOperacion origen, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        if (origen is null || string.IsNullOrWhiteSpace(origen.Tipo) || origen.Id == Guid.Empty)
        {
            return Resultado.Fallo<DocumentoPorCobrarCancelado>(ErroresFinanzas.DatoInvalido("origen", "Es obligatorio: tipo e identificador."));
        }

        var previo = await libro.LeerPorVentaAsync(actor.EmpresaId, documentoVentaId, cancelacion);
        if (previo is null)
        {
            return Resultado.Fallo<DocumentoPorCobrarCancelado>(ErroresFinanzas.DocumentoPorCobrarNoExiste());
        }

        var cliente = await libro.BloquearClienteAsync(actor.EmpresaId, previo.TerceroId, cancelacion);
        var documento = await libro.BloquearPorVentaAsync(cliente, documentoVentaId, cancelacion) ?? previo;
        var filas = await libro.AplicacionesDeAsync(actor.EmpresaId, documento.Id, cancelacion);
        if (documento.Estado == "cancelado")
        {
            var cancelacionPrevia = filas.FirstOrDefault(f => f.Tipo == "cancelacion");
            if (cancelacionPrevia is null)
            {
                // Se canceló cuando ya estaba devuelto por completo: no hubo saldo que cancelar ni nada que pasar a saldo a favor.
                return Resultado.Correcto(new DocumentoPorCobrarCancelado(0m, 0m));
            }

            var reversasPrevias = filas.Where(f => f.Tipo == "reversa" && f.OrigenTipo == cancelacionPrevia.OrigenTipo && f.OrigenId == cancelacionPrevia.OrigenId).ToList();
            var descuentosPrevios = filas.Where(f => f.Tipo == Abonos.TipoDescuento).Select(f => f.Id).ToHashSet();
            return Resultado.Correcto(new DocumentoPorCobrarCancelado(
                cancelacionPrevia.Importe - reversasPrevias.Sum(f => f.Importe), reversasPrevias.Where(f => !descuentosPrevios.Contains(f.CompensaAId!.Value)).Sum(f => f.Importe)));
        }

        var compensadas = filas.Where(f => f.CompensaAId is not null).Select(f => f.CompensaAId!.Value).ToHashSet();
        var porRevertir = filas.Where(f => f.Tipo is "abono" or "saldoFavor" or Abonos.TipoDescuento && !compensadas.Contains(f.Id)).ToList();
        var saldoAntes = documento.Saldo;
        var aplicaciones = new List<AplicacionDeEvento>();
        var actual = documento;
        SaldoPorCobrar estado = new(documento.Id, documento.Saldo, documento.Estado);
        foreach (var fila in porRevertir)
        {
            (var a, estado) = await libro.AplicarAsync(actor, actual, origen, "reversa", fila.Importe, fila.Id, cancelacion);
            aplicaciones.Add(a);
        }

        // El descuento por liquidación se revierte pero nunca fue dinero del cliente: no pasa a saldo a favor (SPEC-FIN-001 §15.7).
        var aFavor = porRevertir.Where(f => f.Tipo != Abonos.TipoDescuento).Sum(f => f.Importe);
        var restante = documento.Importe - filas.Where(f => f.Tipo == "devolucion").Sum(f => f.Importe);
        if (restante > 0m)
        {
            (var a, estado) = await libro.AplicarAsync(actor, actual, origen, "cancelacion", restante, null, cancelacion);
            aplicaciones.Add(a);
        }
        else
        {
            // Ya devuelto por completo: no hay saldo que cancelar, pero el documento queda cancelado (no hay fila del libro con importe cero que lo marque).
            estado = await libro.MarcarCanceladoAsync(actor, actual, cancelacion);
        }

        if (aFavor > 0m)
        {
            var favor = await RegistrarSaldoDeCancelacionAsync(actor, cliente, documento, aFavor, cancelacion);
            if (!favor.EsCorrecto)
            {
                return Resultado.Fallo<DocumentoPorCobrarCancelado>(favor.Error!);
            }
        }

        await registro.EventoAsync(
            actor, EventosDeFinanzas.AplicacionRegistrada, new { terceroId = documento.TerceroId, origen, aplicaciones, documentos = new[] { estado } }, cancelacion);
        await registro.BitacoraAsync(
            "fin_documento_cobrar", documento.Id, "cancelar",
            new Dictionary<string, object?> { ["saldo"] = saldoAntes, ["estado"] = documento.Estado }, new Dictionary<string, object?> { ["saldo"] = 0m, ["estado"] = "cancelado", ["a_saldo_favor"] = aFavor }, cancelacion);
        return Resultado.Correcto(new DocumentoPorCobrarCancelado(saldoAntes, aFavor));
    }

    private async Task<Resultado<SaldoFavorRegistrado>> RegistrarSaldoDeCancelacionAsync(Actor actor, ClienteBloqueado cliente, DocumentoFila documento, decimal importe, CancellationToken cancelacion) =>
        await SaldosFavorInternos.RegistrarAsync(sql, registro, identificadores, reloj, actor, cliente, new OrigenDeOperacion("fin.documento_cobrar", documento.Id), importe, null, cancelacion);

    private void ExigirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("El contrato de crédito se llama dentro de la transacción de la venta o de la caja que lo usa (SPEC-FIN-001 §5.1).");
        }
    }
}
