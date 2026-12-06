using System.Data.Common;
using System.Globalization;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

public sealed record AplicacionDePagoSolicitada(Guid? DocumentoPorPagarId, decimal? Importe);

/// <summary>Cuerpo del <c>POST /fin/pagos-proveedor</c> (SPEC-FIN-002 §5.2). Ninguna cifra derivada (saldo) se acepta como entrada.</summary>
public sealed record PeticionDePago(
    Guid? PagoId, Guid? ProveedorId, DateOnly? FechaPago, Guid? FormaPagoId, string? Referencia, decimal? Importe, IReadOnlyList<AplicacionDePagoSolicitada>? Aplicaciones, string? Observaciones);

/// <summary>Cuerpo del <c>POST /fin/pagos-proveedor/{id}/revertir</c>. La reversa es total, nunca parcial.</summary>
public sealed record PeticionDeReversaDePago(Guid? OperacionId, Guid? MotivoId, int? Version, Guid? AutorizacionId);

public sealed record FormaDePagoDto(Guid Id, string Descripcion);

public sealed record AplicacionDePagoDto(Guid DocumentoPorPagarId, string FolioProveedor, decimal Importe, decimal SaldoDespues);

public sealed record PagoProveedorDto(
    Guid Id, string Folio, Guid ProveedorId, PersonaDto Proveedor, DateOnly FechaPago, FormaDePagoDto FormaPago, string? Referencia, decimal Importe, string Estado, string? Observaciones, Guid SucursalId,
    int Version, DateTimeOffset CreadoEn, DateTimeOffset? RevertidoEn, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? MotivoDeReversaId,
    IReadOnlyList<AplicacionDePagoDto> Aplicaciones, decimal SaldoProveedor);

public sealed record FiltroDePagos(Guid? ProveedorId, DateOnly? Desde, DateOnly? Hasta, string? Folio);

/// <summary>Un pago tal como esta en la base.</summary>
public sealed record PagoProveedorFila(
    Guid Id, Guid SucursalId, string FolioSerie, long FolioNumero, string Folio, Guid ProveedorId, DateOnly FechaPago, Guid FormaPagoId, string? Referencia, decimal Importe, string Estado, string? Observaciones,
    Guid? ReversaOperacionId, Guid? ReversaMotivoId, Guid? ReversaAutorizacionId, DateTimeOffset? RevertidoEn, DateTimeOffset CreadoEn, int Version);

/// <summary>
/// Pagos a proveedores y su reversa autorizada (SPEC-FIN-002 §5.2; BR-FIN-003, BR-FIN-004, BR-CORE-004). Un pago es un registro administrativo: no mueve caja ni banco (DN-18 A).
/// Orden de bloqueos: 1. candado del proveedor, 2. documentos por identificador (o, en el reparto automatico, por antiguedad). El saldo de un documento solo lo mueve el libro.
/// </summary>
public sealed class PagosProveedor(
    IConexionOperacion operacion, ComandosSql sql, LibroDePorPagar libro, ITerceros terceros, IFolios folios, IMotivos motivos, IAutorizaciones autorizaciones,
    RegistroDeCambios registro, IZonaDeLaSucursal zona, IReloj reloj)
{
    public const string TipoDeFolio = "fin.pago_proveedor";
    public const string OrigenDePago = "fin.pago_proveedor";
    public const string TipoDeFormaDePago = "formaPagoProveedor";
    public const string TipoDeMotivoDeReversa = "reversaPagoProveedor";

    public const string SeleccionDePago =
        "SELECT id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, fecha_pago, forma_pago_id, referencia, importe, estado, observaciones, reversa_operacion_id, reversa_motivo_id, reversa_autorizacion_id, "
        + "reversa_en, creado_en, version FROM fin_pago_proveedor WHERE empresa_id = @e";

    public static PagoProveedorFila MapaDePago(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetInt64(3), l.GetString(4), l.GetGuid(5), Lectura.Dia(l, 6), l.GetGuid(7), Lectura.TextoONulo(l, 8), l.GetDecimal(9), l.GetString(10), Lectura.TextoONulo(l, 11),
            Lectura.GuidONulo(l, 12), Lectura.GuidONulo(l, 13), Lectura.GuidONulo(l, 14), Lectura.FechaONula(l, 15), ComandosSql.Fecha(l, 16), l.GetInt32(17));

    // ---- Registrar ----

    public async Task<Resultado<PagoProveedorDto>> RegistrarAsync(SesionActual sesion, PeticionDePago peticion, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(peticion);
        ArgumentNullException.ThrowIfNull(campos);
        var permitidos = new[] { "pagoId", "proveedorId", "fechaPago", "formaPagoId", "referencia", "importe", "aplicaciones", "observaciones" };
        var ajenos = campos.Where(c => !permitidos.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        if (ajenos.Count > 0)
        {
            // BR-FIN-004: ninguna ruta acepta saldo ni otra cifra derivada; el lector JSON ignora lo desconocido, asi que se rechaza por nombre.
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.DatosInvalidos([.. ajenos.Select(c => new DetalleError(c, "No se acepta este campo."))]));
        }

        var errores = new List<DetalleError>();
        if (peticion.PagoId is null || peticion.PagoId == Guid.Empty)
        {
            errores.Add(new DetalleError("pagoId", "Es obligatorio."));
        }

        if (peticion.ProveedorId is null || peticion.ProveedorId == Guid.Empty)
        {
            errores.Add(new DetalleError("proveedorId", "Es obligatorio."));
        }

        if (peticion.FormaPagoId is null || peticion.FormaPagoId == Guid.Empty)
        {
            errores.Add(new DetalleError("formaPagoId", "Es obligatoria."));
        }

        if (peticion.Importe is not { } importe || importe <= 0m || !ReglasDeFinanzas.EsImporteValido(importe))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        var hoy = await zona.FechaLocalAsync(reloj.Ahora, cancelacion);
        var fechaPago = peticion.FechaPago ?? hoy;
        if (fechaPago > hoy)
        {
            errores.Add(new DetalleError("fechaPago", "No puede ser posterior a hoy."));
        }

        var referencia = string.IsNullOrWhiteSpace(peticion.Referencia) ? null : peticion.Referencia.Trim();
        if (referencia is { Length: > 100 })
        {
            errores.Add(new DetalleError("referencia", "No puede pasar de 100 caracteres."));
        }

        var observaciones = string.IsNullOrWhiteSpace(peticion.Observaciones) ? null : peticion.Observaciones.Trim();
        if (observaciones is { Length: > 500 })
        {
            errores.Add(new DetalleError("observaciones", "No puede pasar de 500 caracteres."));
        }

        var explicito = peticion.Aplicaciones is { Count: > 0 };
        if (explicito)
        {
            var lista = peticion.Aplicaciones!;
            for (var i = 0; i < lista.Count; i++)
            {
                var a = lista[i];
                if (a is null || a.DocumentoPorPagarId is null || a.DocumentoPorPagarId == Guid.Empty || a.Importe is not { } ai || ai <= 0m || !ReglasDeFinanzas.EsImporteValido(ai))
                {
                    errores.Add(new DetalleError($"aplicaciones[{i}]", "Debe indicar el documento y un importe mayor que cero de dos decimales como máximo."));
                }
            }

            if (errores.Count == 0 && lista.Select(a => a.DocumentoPorPagarId).Distinct().Count() != lista.Count)
            {
                errores.Add(new DetalleError("aplicaciones", "Un documento solo puede aparecer una vez."));
            }

            if (errores.Count == 0 && peticion.Importe is { } total && lista.Sum(a => a.Importe!.Value) != total)
            {
                errores.Add(new DetalleError("aplicaciones", "La suma de lo aplicado debe ser igual al importe del pago."));
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.DatosInvalidos(errores));
        }

        return await ReintentoDeOperacion.EjecutarAsync(
            operacion, "fin.pago_proveedor.registrar", (_, ct) => operacion.EjecutarAsync(c => RegistrarEnTransaccionAsync(sesion, peticion, fechaPago, referencia, observaciones, c), ct), null, cancelacion);
    }

    private async Task<Resultado<PagoProveedorDto>> RegistrarEnTransaccionAsync(
        SesionActual sesion, PeticionDePago peticion, DateOnly fechaPago, string? referencia, string? observaciones, CancellationToken ct)
    {
        var actor = Actor.De(sesion);
        var pagoId = peticion.PagoId!.Value;
        var proveedorId = peticion.ProveedorId!.Value;
        var importe = peticion.Importe!.Value;
        var explicito = peticion.Aplicaciones is { Count: > 0 };

        if (!await motivos.ExisteActivoDeTipoAsync(actor.EmpresaId, peticion.FormaPagoId!.Value, TipoDeFormaDePago, ct))
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.FormaDePagoNoValida());
        }

        var tercero = await terceros.ObtenerAsync(actor.EmpresaId, proveedorId, ct);
        if (tercero is not { EsPublicoGeneral: false, Estado: "activo" } || !tercero.Roles.Contains("proveedor"))
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.PagoProveedorInvalido());
        }

        // 1. El candado del proveedor: todo lo que decide se lee con el, y dos pagos al mismo proveedor se serializan aqui.
        var proveedor = await libro.BloquearProveedorAsync(actor.EmpresaId, proveedorId, ct);
        var previo = await LeerAsync(actor.EmpresaId, pagoId, ct);
        if (previo is not null)
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.PagoYaRegistradoConRegistro(await ArmarAsync(actor, previo, ct)));
        }

        // 2. Los documentos, ya con el candado: por identificador (explicito) o por antiguedad (automatico). Lo leido es lo ultimo confirmado.
        IReadOnlyList<DocumentoPagarFila> tomados;
        IReadOnlyList<(Guid DocumentoId, decimal Importe)> partes;
        if (explicito)
        {
            var pedidas = peticion.Aplicaciones!.Select(a => (Id: a.DocumentoPorPagarId!.Value, Importe: a.Importe!.Value)).OrderBy(a => a.Id, Comparer<Guid>.Create(Utiles.Comparar)).ToList();
            var lista = new List<DocumentoPagarFila>();
            foreach (var pedida in pedidas)
            {
                var d = await libro.BloquearDocumentoAsync(proveedor, pedida.Id, ct);
                if (d is null || d.SucursalId != actor.SucursalId)
                {
                    return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.DocumentoDeOtroProveedor(pedida.Id));
                }

                if (d.Estado != "abierto" || pedida.Importe > d.Saldo)
                {
                    return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.PagoMayorQueElSaldo(d.Id, d.Estado == "abierto" ? d.Saldo : 0m));
                }

                lista.Add(d);
            }

            tomados = lista;
            partes = [.. peticion.Aplicaciones!.Select(a => (a.DocumentoPorPagarId!.Value, a.Importe!.Value))];
        }
        else
        {
            tomados = await libro.BloquearAbiertosAsync(proveedor, actor.SucursalId, ct);
            var adeudo = tomados.Sum(d => d.Saldo);
            if (adeudo == 0m)
            {
                return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.PagoSinAdeudo());
            }

            if (importe > adeudo)
            {
                return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.PagoMayorQueElAdeudo(adeudo));
            }

            partes = [.. ReglasDeFinanzas.RepartirPorAntiguedad(tomados.Select(d => new DocumentoAbierto(d.Id, d.Saldo)), importe).Select(p => (p.DocumentoId, p.Importe))];
        }

        var folio = await folios.SiguienteAsync(actor.SucursalId, TipoDeFolio, ct);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<PagoProveedorDto>(folio.Error!);
        }

        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fin_pago_proveedor (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, fecha_pago, forma_pago_id, referencia, importe, estado, observaciones, " + Utiles.ColumnasDeCreacion + ") "
                + "VALUES (@id, @e, @s, @fs, @fn, @fo, @p, @f, @fp, @ref, @imp, 'vigente', @obs, " + Utiles.ValoresDeCreacion + ")",
                ct, Utiles.Origen(actor, reloj.Ahora).Con(
                    ("@id", pagoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@fs", folio.Valor.Prefijo), ("@fn", folio.Valor.Numero), ("@fo", folio.Valor.Texto), ("@p", proveedorId), ("@f", fechaPago),
                    ("@fp", peticion.FormaPagoId), ("@ref", referencia), ("@imp", importe), ("@obs", observaciones)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            var otro = await LeerAsync(actor.EmpresaId, pagoId, ct);
            return otro is null
                ? Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.DatoInvalido("pagoId", "El folio o el identificador ya existen."))
                : Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.PagoYaRegistradoConRegistro(await ArmarAsync(actor, otro, ct)));
        }

        var porDocumento = tomados.ToDictionary(d => d.Id);
        var origen = new OrigenDeOperacion(OrigenDePago, pagoId);
        var eventos = new List<object>();
        foreach (var (documentoId, parte) in partes)
        {
            var documento = porDocumento[documentoId];
            var (aplicacionId, saldo, estado) = await libro.AplicarAsync(actor, documento, origen, "pago", parte, null, ct);
            eventos.Add(new { aplicacionId, documentoPorPagarId = documentoId, folioProveedor = documento.FolioProveedor, importe = parte, saldoDespues = saldo, estadoDocumento = estado });
        }

        await registro.BitacoraAsync(
            "fin_pago_proveedor", pagoId, "crear", null,
            new Dictionary<string, object?>
            {
                ["proveedor_id"] = proveedorId,
                ["folio"] = folio.Valor.Texto,
                ["importe"] = importe,
                ["forma_pago_id"] = peticion.FormaPagoId,
                ["fecha_pago"] = fechaPago.ToString("O", CultureInfo.InvariantCulture),
                ["documentos"] = partes.Count,
            },
            ct);
        await registro.EventoAsync(
            actor, EventosDeFinanzas.PagoProveedorRegistrado,
            new
            {
                pagoId,
                folio = folio.Valor.Texto,
                folioSerie = folio.Valor.Prefijo,
                folioNumero = folio.Valor.Numero,
                proveedorId,
                fechaPago,
                formaPagoId = peticion.FormaPagoId,
                referencia,
                importe,
                estado = "vigente",
                aplicaciones = eventos,
            },
            ct);
        var creado = await LeerAsync(actor.EmpresaId, pagoId, ct);
        return Resultado.Correcto(await ArmarAsync(actor, creado!, ct));
    }

    // ---- Reversa ----

    public async Task<Resultado<PagoProveedorDto>> RevertirAsync(SesionActual sesion, Guid pagoId, PeticionDeReversaDePago peticion, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(peticion);
        ArgumentNullException.ThrowIfNull(campos);
        var ajenos = campos.Where(c => !new[] { "operacionId", "motivoId", "version", "autorizacionId" }.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        var errores = new List<DetalleError>([.. ajenos.Select(c => new DetalleError(c, "No se acepta este campo (la reversa es total)."))]);
        if (peticion.OperacionId is null || peticion.OperacionId == Guid.Empty)
        {
            errores.Add(new DetalleError("operacionId", "Es obligatorio."));
        }

        if (peticion.MotivoId is null || peticion.MotivoId == Guid.Empty)
        {
            errores.Add(new DetalleError("motivoId", "Es obligatorio."));
        }

        if (peticion.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.DatosInvalidos(errores));
        }

        return await ReintentoDeOperacion.EjecutarAsync(
            operacion, "fin.pago_proveedor.revertir", (_, ct) => operacion.EjecutarAsync(c => RevertirEnTransaccionAsync(sesion, pagoId, peticion, c), ct), null, cancelacion);
    }

    private async Task<Resultado<PagoProveedorDto>> RevertirEnTransaccionAsync(SesionActual sesion, Guid pagoId, PeticionDeReversaDePago peticion, CancellationToken ct)
    {
        var actor = Actor.De(sesion);
        var motivoId = peticion.MotivoId!.Value;
        var operacionId = peticion.OperacionId!.Value;
        var visto = await LeerDeSucursalAsync(actor, pagoId, ct);
        if (visto is null)
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.NoExiste());
        }

        if (!await motivos.ExisteActivoDeTipoAsync(actor.EmpresaId, motivoId, TipoDeMotivoDeReversa, ct))
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.DatoInvalido("motivoId", "El motivo no existe, no está activo o no es de reversa de pago a proveedor."));
        }

        // Primero el candado del proveedor y despues el pago y los documentos por identificador: el mismo orden de todas las operaciones sobre el dinero del proveedor.
        var proveedor = await libro.BloquearProveedorAsync(actor.EmpresaId, visto.ProveedorId, ct);
        var pago = await sql.PrimeroAsync(SeleccionDePago + " AND id = @id FOR UPDATE", MapaDePago, ct, ("@e", actor.EmpresaId), ("@id", pagoId)) ?? visto;
        if (pago.Estado == "revertido")
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.PagoYaRevertidoConRegistro(await ArmarAsync(actor, pago, ct)));
        }

        if (peticion.Version != pago.Version)
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.VersionObsoleta());
        }

        var originales = await sql.ListarAsync(
            LibroDePorPagar.SeleccionDeAplicacion + " AND origen_tipo = @ot AND origen_id = @oi AND tipo = 'pago' ORDER BY documento_pagar_id, id", LibroDePorPagar.MapaDeAplicacion, ct,
            ("@e", actor.EmpresaId), ("@ot", OrigenDePago), ("@oi", pagoId));
        var documentos = new Dictionary<Guid, DocumentoPagarFila>();
        foreach (var id in originales.Select(a => a.DocumentoPagarId).Distinct().OrderBy(i => i, Comparer<Guid>.Create(Utiles.Comparar)))
        {
            var d = await libro.BloquearDocumentoAsync(proveedor, id, ct);
            if (d is null)
            {
                return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.NoExiste());
            }

            documentos[id] = d;
        }

        // La autorizacion se valida y se consume aqui, en esta transaccion, ligada a la accion, a este pago y a su importe, de un solo uso y resuelta por otra persona (BR-CORE-004, BR-CORE-011).
        // Sin identificador queda una solicitud pendiente (428) y no se escribe nada.
        var exigida = await autorizaciones.ExigirAsync(
            new PeticionDeAutorizacion(
                PermisosDeFinanzas.CxpAutorizarReversa, OrigenDePago, pagoId, pago.Importe, UnidadDeValor.Importe, 0m, true, peticion.AutorizacionId,
                Descripcion: "Reversa de un pago a proveedor",
                Detalles: [new DetalleDeAutorizacion("Folio", pago.Folio), new DetalleDeAutorizacion("Importe", pago.Importe.ToString("0.00", CultureInfo.InvariantCulture))]),
            ct);
        if (!exigida.EsCorrecto)
        {
            return Resultado.Fallo<PagoProveedorDto>(exigida.Error!);
        }

        var autorizacion = exigida.Valor;
        var origen = new OrigenDeOperacion(OrigenDePago, pagoId);
        var reversas = new List<object>();
        foreach (var original in originales)
        {
            var (aplicacionId, saldo, estado) = await libro.AplicarAsync(actor, documentos[original.DocumentoPagarId], origen, "reversa", original.Importe, original.Id, ct);
            reversas.Add(new { aplicacionId, compensaAId = original.Id, documentoPorPagarId = original.DocumentoPagarId, importe = original.Importe, saldoDespues = saldo, estadoDocumento = estado });
        }

        try
        {
            _ = await sql.EjecutarAsync(
                "UPDATE fin_pago_proveedor SET estado = 'revertido', reversa_operacion_id = @op, reversa_motivo_id = @m, reversa_autorizacion_id = @a, reversa_en = @ahora, " + Utiles.AsignacionDeCambio
                + " WHERE id = @id AND empresa_id = @e",
                ct, Utiles.Origen(actor, reloj.Ahora).Con(("@op", operacionId), ("@m", motivoId), ("@a", autorizacion), ("@id", pagoId), ("@e", actor.EmpresaId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.DatoInvalido("operacionId", "Ese identificador ya se usó en la reversa de otro pago."));
        }

        await registro.BitacoraAsync(
            "fin_pago_proveedor", pagoId, "revertir", new Dictionary<string, object?> { ["estado"] = "vigente" },
            new Dictionary<string, object?> { ["estado"] = "revertido", ["operacion_id"] = operacionId, ["motivo_id"] = motivoId, ["importe"] = pago.Importe }, ct, autorizacion);
        await registro.EventoAsync(
            actor, EventosDeFinanzas.PagoProveedorRevertido,
            new { pagoId, folio = pago.Folio, proveedorId = pago.ProveedorId, importe = pago.Importe, estado = "revertido", operacionId, motivoId, autorizacionId = autorizacion, aplicaciones = reversas }, ct);
        var nuevo = await LeerAsync(actor.EmpresaId, pagoId, ct);
        return Resultado.Correcto(await ArmarAsync(actor, nuevo!, ct));
    }

    // ---- Lectura ----

    public Task<PagoProveedorFila?> LeerAsync(Guid empresaId, Guid pagoId, CancellationToken cancelacion) =>
        sql.PrimeroAsync(SeleccionDePago + " AND id = @id", MapaDePago, cancelacion, ("@e", empresaId), ("@id", pagoId));

    private Task<PagoProveedorFila?> LeerDeSucursalAsync(Actor actor, Guid pagoId, CancellationToken cancelacion) =>
        sql.PrimeroAsync(SeleccionDePago + " AND id = @id AND sucursal_id = @s", MapaDePago, cancelacion, ("@e", actor.EmpresaId), ("@id", pagoId), ("@s", actor.SucursalId));

    public async Task<Resultado<PagoProveedorDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var actor = Actor.De(sesion);
        var pago = await LeerDeSucursalAsync(actor, id, cancelacion);
        return pago is null ? Resultado.Fallo<PagoProveedorDto>(ErroresFinanzas.NoExiste()) : Resultado.Correcto(await ArmarAsync(actor, pago, cancelacion));
    }

    public async Task<Resultado<PaginaDeDatos<PagoProveedorDto>>> ListarAsync(SesionActual sesion, FiltroDePagos filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        var actor = Actor.De(sesion);
        const string Filtro = " AND sucursal_id = @s AND (@p IS NULL OR proveedor_id = @p) AND (@d IS NULL OR fecha_pago >= @d) AND (@h IS NULL OR fecha_pago <= @h) AND (@fo IS NULL OR folio = @fo)";
        (string, object?)[] p = [("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@p", filtro.ProveedorId), ("@d", filtro.Desde), ("@h", filtro.Hasta), ("@fo", string.IsNullOrWhiteSpace(filtro.Folio) ? null : filtro.Folio.Trim())];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM fin_pago_proveedor WHERE empresa_id = @e" + Filtro, cancelacion, p);
        var filas = await sql.ListarAsync(
            SeleccionDePago + Filtro + " ORDER BY fecha_pago DESC, creado_en DESC, id LIMIT @n OFFSET @o", MapaDePago, cancelacion, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var datos = new List<PagoProveedorDto>();
        foreach (var f in filas)
        {
            datos.Add(await ArmarAsync(actor, f, cancelacion));
        }

        return Resultado.Correcto(new PaginaDeDatos<PagoProveedorDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    private async Task<PagoProveedorDto> ArmarAsync(Actor actor, PagoProveedorFila pago, CancellationToken cancelacion)
    {
        var aplicaciones = await sql.ListarAsync(
            "SELECT a.documento_pagar_id, d.folio_proveedor, a.importe, a.saldo_despues FROM fin_pago_proveedor_aplicacion a JOIN fin_documento_pagar d ON d.id = a.documento_pagar_id AND d.empresa_id = a.empresa_id "
            + "WHERE a.empresa_id = @e AND a.origen_tipo = @ot AND a.origen_id = @oi AND a.tipo = 'pago' ORDER BY a.creado_en, a.id",
            l => new AplicacionDePagoDto(l.GetGuid(0), l.GetString(1), l.GetDecimal(2), l.GetDecimal(3)), cancelacion, ("@e", actor.EmpresaId), ("@ot", OrigenDePago), ("@oi", pago.Id));
        var nombre = (await terceros.NombresAsync(actor.EmpresaId, [pago.ProveedorId], cancelacion)).GetValueOrDefault(pago.ProveedorId, string.Empty);
        var forma = await motivos.DescripcionAsync(actor.EmpresaId, pago.FormaPagoId, cancelacion) ?? string.Empty;
        var saldoProveedor = Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(saldo), 0) FROM fin_documento_pagar WHERE empresa_id = @e AND proveedor_id = @p AND sucursal_id = @s AND estado = 'abierto'", cancelacion,
                ("@e", actor.EmpresaId), ("@p", pago.ProveedorId), ("@s", pago.SucursalId)),
            CultureInfo.InvariantCulture);
        return new PagoProveedorDto(
            pago.Id, pago.Folio, pago.ProveedorId, new PersonaDto(pago.ProveedorId, nombre), pago.FechaPago, new FormaDePagoDto(pago.FormaPagoId, forma), pago.Referencia, pago.Importe, pago.Estado, pago.Observaciones,
            pago.SucursalId, pago.Version, pago.CreadoEn, pago.RevertidoEn, pago.ReversaMotivoId, aplicaciones, saldoProveedor);
    }
}
