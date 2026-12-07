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

/// <summary>Cuerpo del <c>POST /fin/saldos-favor-proveedor/aplicar</c> (SPEC-FIN-002 §5.2). Ninguna cifra derivada se acepta como entrada.</summary>
public sealed record PeticionDeAplicarSaldoFavor(Guid? OperacionId, Guid? SaldoFavorId, Guid? DocumentoPorPagarId, decimal? Importe);

/// <summary>Cuerpo del <c>POST /fin/saldos-favor-proveedor/aplicaciones/{id}/revertir</c>. La reversa es total, nunca parcial.</summary>
public sealed record PeticionDeReversaDeAplicacion(Guid? OperacionId, Guid? MotivoId, Guid? AutorizacionId);

public sealed record FiltroDeSaldosFavorProveedor(Guid? ProveedorId, bool? ConSaldo);

/// <summary>
/// Una fila de <c>fin_saldo_favor_proveedor_aplicacion</c>: una aplicación (<c>Tipo = aplicacion</c>) o su reversa (<c>reversa</c>, con <see cref="CompensaAId"/>). <see cref="Estado"/> solo vale
/// en la aplicación: <c>vigente</c> o <c>revertida</c>. Los saldos son los de ahora.
/// </summary>
public sealed record AplicacionDeSaldoFavorDto(
    Guid Id, string Tipo, Guid OperacionId, Guid SaldoFavorId, Guid DocumentoPorPagarId, string FolioProveedor, Guid ProveedorId, decimal Importe,
    decimal SaldoFavor, decimal SaldoDocumento, DateTimeOffset CreadoEn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Estado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CompensaAId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReversaId);

public sealed record SaldoFavorProveedorDto(
    Guid Id, Guid ProveedorId, PersonaDto Proveedor, OrigenDeOperacion Origen, decimal Importe, decimal Aplicado, decimal Saldo, string Estado, Guid SucursalId, int Version, DateTimeOffset CreadoEn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AplicacionDeSaldoFavorDto>? Aplicaciones);

/// <summary>Una fila de la aplicación de un saldo a favor tal como está en la base, con el documento y el saldo a favor que une.</summary>
public sealed record AplicacionDeSaldoFavorFila(
    Guid Id, Guid OperacionId, Guid SaldoFavorId, Guid DocumentoPorPagarId, string FolioProveedor, Guid ProveedorId, decimal Importe, Guid? CompensaAId, DateTimeOffset CreadoEn,
    decimal SaldoFavor, decimal SaldoDocumento, Guid? ReversaId, Guid DocumentoSucursalId);

/// <summary>
/// Saldo a favor de proveedor: consultar, aplicar a un documento por pagar y revertir la aplicación con autorización de otra persona (SPEC-FIN-002 §5.2, §12 T6; US-FIN-011c; BR-FIN-003,
/// BR-FIN-004, BR-CORE-004). El saldo del saldo a favor y el del documento se derivan de sus libros y solo se mueven aquí y en <see cref="LibroDePorPagar"/>. Todo se acota a la sucursal de la
/// sesión (DN-22). Orden de bloqueos: 1. candado del proveedor, 2. documento, 3. saldo a favor.
/// </summary>
public sealed class SaldosFavorProveedor(
    IConexionOperacion operacion, ComandosSql sql, LibroDePorPagar libro, ITerceros terceros, IMotivos motivos, IAutorizaciones autorizaciones, IPermisos permisos,
    RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    /// <summary>Origen del libro del documento (y del documento de la autorización): la fila de aplicación o de reversa del saldo a favor.</summary>
    public const string OrigenDeAplicacion = "fin.saldo_favor_proveedor_aplicacion";

    public const string TipoDeMotivoDeReversa = PagosProveedor.TipoDeMotivoDeReversa;

    private const string SeleccionDeSaldoFavor =
        "SELECT f.id, f.proveedor_id, f.origen_tipo, f.origen_id, f.importe, f.saldo, f.estado, f.sucursal_id, f.version, f.creado_en, "
        + "(SELECT COALESCE(SUM(CASE WHEN x.compensa_a_id IS NOT NULL THEN -x.importe ELSE x.importe END), 0) FROM fin_saldo_favor_proveedor_aplicacion x WHERE x.empresa_id = f.empresa_id AND x.saldo_favor_id = f.id) "
        + "FROM fin_saldo_favor_proveedor f WHERE f.empresa_id = @e";

    private const string SeleccionDeAplicacion =
        "SELECT a.id, a.operacion_id, a.saldo_favor_id, a.documento_pagar_id, d.folio_proveedor, f.proveedor_id, a.importe, a.compensa_a_id, a.creado_en, f.saldo, d.saldo, "
        + "(SELECT r.id FROM fin_saldo_favor_proveedor_aplicacion r WHERE r.empresa_id = a.empresa_id AND r.compensa_a_id = a.id), d.sucursal_id "
        + "FROM fin_saldo_favor_proveedor_aplicacion a "
        + "JOIN fin_saldo_favor_proveedor f ON f.id = a.saldo_favor_id AND f.empresa_id = a.empresa_id "
        + "JOIN fin_documento_pagar d ON d.id = a.documento_pagar_id AND d.empresa_id = a.empresa_id "
        + "WHERE a.empresa_id = @e AND f.sucursal_id = @s";

    private static AplicacionDeSaldoFavorFila MapaDeAplicacion(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetString(4), l.GetGuid(5), l.GetDecimal(6), Lectura.GuidONulo(l, 7), ComandosSql.Fecha(l, 8), l.GetDecimal(9), l.GetDecimal(10),
            Lectura.GuidONulo(l, 11), l.GetGuid(12));

    private sealed record SaldoFavorLeido(Guid Id, Guid ProveedorId, string OrigenTipo, Guid OrigenId, decimal Importe, decimal Saldo, string Estado, Guid SucursalId, int Version, DateTimeOffset CreadoEn, decimal Aplicado);

    private static SaldoFavorLeido MapaDeSaldoFavor(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetDecimal(4), l.GetDecimal(5), l.GetString(6), l.GetGuid(7), l.GetInt32(8), ComandosSql.Fecha(l, 9), l.GetDecimal(10));

    private static AplicacionDeSaldoFavorDto Dto(AplicacionDeSaldoFavorFila f) =>
        new(f.Id, f.CompensaAId is null ? "aplicacion" : "reversa", f.OperacionId, f.SaldoFavorId, f.DocumentoPorPagarId, f.FolioProveedor, f.ProveedorId, f.Importe, f.SaldoFavor, f.SaldoDocumento, f.CreadoEn,
            f.CompensaAId is null ? (f.ReversaId is null ? "vigente" : "revertida") : null, f.CompensaAId, f.ReversaId);

    private async Task<bool> PuedeConsultarAsync(CancellationToken cancelacion) =>
        await permisos.TieneAsync(PermisosDeFinanzas.CxpAdministrar, cancelacion) || await permisos.TieneAsync(PermisosDeFinanzas.CxpConsultar, cancelacion);

    // ---- Lectura ----

    public async Task<Resultado<PaginaDeDatos<SaldoFavorProveedorDto>>> ListarAsync(SesionActual sesion, FiltroDeSaldosFavorProveedor filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await PuedeConsultarAsync(cancelacion))
        {
            return Resultado.Fallo<PaginaDeDatos<SaldoFavorProveedorDto>>(ErroresFinanzas.PermisoDenegado());
        }

        const string Filtro = " AND f.sucursal_id = @s AND (@p IS NULL OR f.proveedor_id = @p) AND (@cs IS NULL OR (@cs = 1 AND f.saldo > 0) OR (@cs = 0 AND f.saldo = 0))";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@p", filtro.ProveedorId), ("@cs", filtro.ConSaldo is null ? null : filtro.ConSaldo.Value ? 1 : 0)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM fin_saldo_favor_proveedor f WHERE f.empresa_id = @e" + Filtro, cancelacion, p);
        var filas = await sql.ListarAsync(SeleccionDeSaldoFavor + Filtro + " ORDER BY f.creado_en DESC, f.id LIMIT @n OFFSET @o", MapaDeSaldoFavor, cancelacion, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var nombres = await terceros.NombresAsync(sesion.EmpresaId, [.. filas.Select(f => f.ProveedorId).Distinct()], cancelacion);
        return Resultado.Correcto(new PaginaDeDatos<SaldoFavorProveedorDto>([.. filas.Select(f => Armar(f, nombres, null))], pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<SaldoFavorProveedorDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeConsultarAsync(cancelacion))
        {
            return Resultado.Fallo<SaldoFavorProveedorDto>(ErroresFinanzas.PermisoDenegado());
        }

        var f = await sql.PrimeroAsync(SeleccionDeSaldoFavor + " AND f.id = @id AND f.sucursal_id = @s", MapaDeSaldoFavor, cancelacion, ("@e", sesion.EmpresaId), ("@id", id), ("@s", sesion.SucursalId));
        if (f is null)
        {
            return Resultado.Fallo<SaldoFavorProveedorDto>(ErroresFinanzas.NoExiste());
        }

        var aplicaciones = await sql.ListarAsync(
            SeleccionDeAplicacion + " AND a.saldo_favor_id = @sf ORDER BY a.creado_en, a.id", MapaDeAplicacion, cancelacion, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@sf", id));
        var nombres = await terceros.NombresAsync(sesion.EmpresaId, [f.ProveedorId], cancelacion);
        return Resultado.Correcto(Armar(f, nombres, [.. aplicaciones.Select(Dto)]));
    }

    private static SaldoFavorProveedorDto Armar(SaldoFavorLeido f, IReadOnlyDictionary<Guid, string> nombres, IReadOnlyList<AplicacionDeSaldoFavorDto>? aplicaciones) =>
        new(f.Id, f.ProveedorId, new PersonaDto(f.ProveedorId, nombres.GetValueOrDefault(f.ProveedorId, string.Empty)), new OrigenDeOperacion(f.OrigenTipo, f.OrigenId), f.Importe, f.Aplicado, f.Saldo, f.Estado,
            f.SucursalId, f.Version, f.CreadoEn, aplicaciones);

    private Task<AplicacionDeSaldoFavorFila?> LeerAplicacionAsync(Actor actor, string filtro, CancellationToken cancelacion, params (string, object?)[] parametros) =>
        sql.PrimeroAsync(SeleccionDeAplicacion + filtro, MapaDeAplicacion, cancelacion, [("@e", actor.EmpresaId), ("@s", actor.SucursalId), .. parametros]);

    private Task<SaldoFavorLeido?> LeerSaldoFavorAsync(Actor actor, Guid id, CancellationToken cancelacion) =>
        sql.PrimeroAsync(SeleccionDeSaldoFavor + " AND f.id = @id AND f.sucursal_id = @s", MapaDeSaldoFavor, cancelacion, ("@e", actor.EmpresaId), ("@id", id), ("@s", actor.SucursalId));

    // ---- Aplicar ----

    public async Task<Resultado<AplicacionDeSaldoFavorDto>> AplicarAsync(SesionActual sesion, PeticionDeAplicarSaldoFavor peticion, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(peticion);
        ArgumentNullException.ThrowIfNull(campos);
        // BR-FIN-004: ninguna ruta acepta saldo ni otra cifra derivada; el lector JSON ignora lo desconocido, asi que se rechaza por nombre.
        var errores = new List<DetalleError>([.. campos.Where(c => !new[] { "operacionId", "saldoFavorId", "documentoPorPagarId", "importe" }.Contains(c, StringComparer.OrdinalIgnoreCase))
            .Select(c => new DetalleError(c, "No se acepta este campo."))]);
        if (peticion.OperacionId is null || peticion.OperacionId == Guid.Empty)
        {
            errores.Add(new DetalleError("operacionId", "Es obligatorio."));
        }

        if (peticion.SaldoFavorId is null || peticion.SaldoFavorId == Guid.Empty)
        {
            errores.Add(new DetalleError("saldoFavorId", "Es obligatorio."));
        }

        if (peticion.DocumentoPorPagarId is null || peticion.DocumentoPorPagarId == Guid.Empty)
        {
            errores.Add(new DetalleError("documentoPorPagarId", "Es obligatorio."));
        }

        if (peticion.Importe is not { } importe || importe <= 0m || !ReglasDeFinanzas.EsImporteValido(importe))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.DatosInvalidos(errores));
        }

        return await ReintentoDeOperacion.EjecutarAsync(
            operacion, "fin.saldo_favor_proveedor.aplicar", (_, ct) => operacion.EjecutarAsync(c => AplicarEnTransaccionAsync(sesion, peticion, c), ct), null, cancelacion);
    }

    private async Task<Resultado<AplicacionDeSaldoFavorDto>> AplicarEnTransaccionAsync(SesionActual sesion, PeticionDeAplicarSaldoFavor peticion, CancellationToken ct)
    {
        var actor = Actor.De(sesion);
        var operacionId = peticion.OperacionId!.Value;
        var importe = peticion.Importe!.Value;

        // El saldo a favor, sin bloquear, solo para conocer al proveedor: es de la sucursal de la sesion o no existe para esta operacion.
        var visto = await LeerSaldoFavorAsync(actor, peticion.SaldoFavorId!.Value, ct);
        if (visto is null)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.SaldoFavorNoCoincide());
        }

        // 1. El candado del proveedor: todo lo que decide se lee con el, y dos operaciones sobre su dinero se serializan aqui.
        var proveedor = await libro.BloquearProveedorAsync(actor.EmpresaId, visto.ProveedorId, ct);
        var previa = await LeerAplicacionAsync(actor, " AND a.operacion_id = @op", ct, ("@op", operacionId));
        if (previa is not null)
        {
            return previa.CompensaAId is null
                ? Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.SaldoFavorYaRegistradoConRegistro(Dto(previa)))
                : Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.DatoInvalido("operacionId", "Ese identificador ya se usó en una reversa."));
        }

        // 2. El documento y 3. el saldo a favor, por identificador y ya con el candado: lo leido es lo ultimo confirmado.
        var documento = await libro.BloquearDocumentoAsync(proveedor, peticion.DocumentoPorPagarId!.Value, ct);
        if (documento is null || documento.SucursalId != actor.SucursalId)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.SaldoFavorNoCoincide());
        }

        var favor = await libro.BloquearSaldoFavorAsync(proveedor, visto.Id, ct);
        if (favor is null)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.SaldoFavorNoCoincide());
        }

        var saldoFavor = favor.Estado == "vigente" ? favor.Saldo : 0m;
        if (importe > saldoFavor)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.SaldoFavorDeProveedorInsuficiente(saldoFavor));
        }

        var saldoDocumento = documento.Estado == "abierto" ? documento.Saldo : 0m;
        if (importe > saldoDocumento)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.DocumentoPorPagarExcedeSaldo(documento.Id, saldoDocumento));
        }

        var aplicacionId = identificadores.Nuevo();
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fin_saldo_favor_proveedor_aplicacion (id, empresa_id, saldo_favor_id, documento_pagar_id, importe, compensa_a_id, operacion_id, motivo_id, autorizacion_id, " + Utiles.ColumnasDeCreacion + ") "
                + "VALUES (@id, @e, @sf, @d, @imp, NULL, @op, NULL, NULL, " + Utiles.ValoresDeCreacion + ")",
                ct, Utiles.Origen(actor, reloj.Ahora).Con(("@id", aplicacionId), ("@e", actor.EmpresaId), ("@sf", favor.Id), ("@d", documento.Id), ("@imp", importe), ("@op", operacionId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.DatoInvalido("operacionId", "Ese identificador ya se usó en otra operación."));
        }

        var (_, saldoDespuesDocumento, estadoDocumento) = await libro.AplicarAsync(actor, documento, new OrigenDeOperacion(OrigenDeAplicacion, aplicacionId), "saldoFavor", importe, null, ct);
        var saldoDespuesFavor = await RecalcularSaldoFavorAsync(actor, favor, ct);

        await AnotarAsync(actor, favor, documento, "aplicar", "aplicacion", aplicacionId, operacionId, importe, saldoDespuesFavor, saldoDespuesDocumento, estadoDocumento, null, ct);
        var creada = await LeerAplicacionAsync(actor, " AND a.id = @id", ct, ("@id", aplicacionId));
        return Resultado.Correcto(Dto(creada!));
    }

    // ---- Reversa ----

    public async Task<Resultado<AplicacionDeSaldoFavorDto>> RevertirAsync(SesionActual sesion, Guid aplicacionId, PeticionDeReversaDeAplicacion peticion, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(peticion);
        ArgumentNullException.ThrowIfNull(campos);
        var errores = new List<DetalleError>([.. campos.Where(c => !new[] { "operacionId", "motivoId", "autorizacionId" }.Contains(c, StringComparer.OrdinalIgnoreCase))
            .Select(c => new DetalleError(c, "No se acepta este campo (la reversa es total)."))]);
        if (peticion.OperacionId is null || peticion.OperacionId == Guid.Empty)
        {
            errores.Add(new DetalleError("operacionId", "Es obligatorio."));
        }

        if (peticion.MotivoId is null || peticion.MotivoId == Guid.Empty)
        {
            errores.Add(new DetalleError("motivoId", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.DatosInvalidos(errores));
        }

        return await ReintentoDeOperacion.EjecutarAsync(
            operacion, "fin.saldo_favor_proveedor.revertir", (_, ct) => operacion.EjecutarAsync(c => RevertirEnTransaccionAsync(sesion, aplicacionId, peticion, c), ct), null, cancelacion);
    }

    private async Task<Resultado<AplicacionDeSaldoFavorDto>> RevertirEnTransaccionAsync(SesionActual sesion, Guid aplicacionId, PeticionDeReversaDeAplicacion peticion, CancellationToken ct)
    {
        var actor = Actor.De(sesion);
        var operacionId = peticion.OperacionId!.Value;
        var motivoId = peticion.MotivoId!.Value;
        var visto = await LeerAplicacionAsync(actor, " AND a.id = @id AND a.compensa_a_id IS NULL", ct, ("@id", aplicacionId));
        if (visto is null)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.NoExiste());
        }

        if (!await motivos.ExisteActivoDeTipoAsync(actor.EmpresaId, motivoId, TipoDeMotivoDeReversa, ct))
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.DatoInvalido("motivoId", "El motivo no existe, no está activo o no es de reversa."));
        }

        // Primero el candado del proveedor y despues el documento y el saldo a favor por identificador: el mismo orden de toda operacion sobre su dinero.
        var proveedor = await libro.BloquearProveedorAsync(actor.EmpresaId, visto.ProveedorId, ct);
        var documento = await libro.BloquearDocumentoAsync(proveedor, visto.DocumentoPorPagarId, ct);
        var favor = await libro.BloquearSaldoFavorAsync(proveedor, visto.SaldoFavorId, ct);
        if (documento is null || favor is null)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.NoExiste());
        }

        var aplicacion = await LeerAplicacionAsync(actor, " AND a.id = @id", ct, ("@id", aplicacionId)) ?? visto;
        if (aplicacion.ReversaId is not null)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.SaldoFavorYaRevertidoConRegistro(Dto(aplicacion)));
        }

        if (await LeerAplicacionAsync(actor, " AND a.operacion_id = @op", ct, ("@op", operacionId)) is not null)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.DatoInvalido("operacionId", "Ese identificador ya se usó en otra operación."));
        }

        // La autorizacion se valida y se consume aqui, en esta transaccion, ligada a la accion, a esta aplicacion y a su importe, de un solo uso y resuelta por otra persona (BR-CORE-004, BR-CORE-011).
        // Sin identificador queda una solicitud pendiente (428) y no se escribe nada.
        var exigida = await autorizaciones.ExigirAsync(
            new PeticionDeAutorizacion(
                PermisosDeFinanzas.CxpAutorizarReversa, OrigenDeAplicacion, aplicacionId, aplicacion.Importe, UnidadDeValor.Importe, 0m, true, peticion.AutorizacionId,
                Descripcion: "Reversa de la aplicación de un saldo a favor de proveedor",
                Detalles: [new DetalleDeAutorizacion("Documento del proveedor", aplicacion.FolioProveedor), new DetalleDeAutorizacion("Importe", aplicacion.Importe.ToString("0.00", CultureInfo.InvariantCulture))]),
            ct);
        if (!exigida.EsCorrecto)
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(exigida.Error!);
        }

        var autorizacion = exigida.Valor;
        var reversaId = identificadores.Nuevo();
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fin_saldo_favor_proveedor_aplicacion (id, empresa_id, saldo_favor_id, documento_pagar_id, importe, compensa_a_id, operacion_id, motivo_id, autorizacion_id, " + Utiles.ColumnasDeCreacion + ") "
                + "VALUES (@id, @e, @sf, @d, @imp, @c, @op, @m, @a, " + Utiles.ValoresDeCreacion + ")",
                ct, Utiles.Origen(actor, reloj.Ahora).Con(
                    ("@id", reversaId), ("@e", actor.EmpresaId), ("@sf", favor.Id), ("@d", documento.Id), ("@imp", aplicacion.Importe), ("@c", aplicacionId), ("@op", operacionId), ("@m", motivoId), ("@a", autorizacion)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<AplicacionDeSaldoFavorDto>(ErroresFinanzas.DatoInvalido("operacionId", "Ese identificador ya se usó en otra operación."));
        }

        var original = await sql.PrimeroAsync(
            LibroDePorPagar.SeleccionDeAplicacion + " AND origen_tipo = @ot AND origen_id = @oi AND tipo = 'saldoFavor'", LibroDePorPagar.MapaDeAplicacion, ct,
            ("@e", actor.EmpresaId), ("@ot", OrigenDeAplicacion), ("@oi", aplicacionId));
        if (original is null)
        {
            // Una aplicacion sin su fila en el libro del documento no se revierte a medias: la verificacion diaria la reporta.
            throw new InvalidOperationException("La aplicación del saldo a favor no tiene su fila en el libro del documento por pagar.");
        }

        var (_, saldoDespuesDocumento, estadoDocumento) = await libro.AplicarAsync(actor, documento, new OrigenDeOperacion(OrigenDeAplicacion, reversaId), "reversa", aplicacion.Importe, original.Id, ct);
        var saldoDespuesFavor = await RecalcularSaldoFavorAsync(actor, favor, ct);
        await AnotarAsync(actor, favor, documento, "revertir_aplicacion", "reversa_aplicacion", reversaId, operacionId, aplicacion.Importe, saldoDespuesFavor, saldoDespuesDocumento, estadoDocumento, autorizacion, ct, motivoId);
        var nueva = await LeerAplicacionAsync(actor, " AND a.id = @id", ct, ("@id", aplicacionId));
        return Resultado.Correcto(Dto(nueva!));
    }

    /// <summary>El saldo del saldo a favor es lo que queda de su importe tras su libro (la reversa resta). Se escribe solo aqui y con el saldo a favor bloqueado (BR-FIN-004).</summary>
    private async Task<decimal> RecalcularSaldoFavorAsync(Actor actor, SaldoFavorProveedorFila favor, CancellationToken ct)
    {
        var usado = Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(CASE WHEN compensa_a_id IS NOT NULL THEN -importe ELSE importe END), 0) FROM fin_saldo_favor_proveedor_aplicacion WHERE empresa_id = @e AND saldo_favor_id = @sf", ct,
                ("@e", actor.EmpresaId), ("@sf", favor.Id)),
            CultureInfo.InvariantCulture);
        var saldo = favor.Importe - usado;
        _ = await sql.EjecutarAsync(
            "UPDATE fin_saldo_favor_proveedor SET saldo = @saldo, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e", ct,
            Utiles.Origen(actor, reloj.Ahora).Con(("@saldo", saldo), ("@id", favor.Id), ("@e", actor.EmpresaId)));
        return saldo;
    }

    private async Task AnotarAsync(
        Actor actor, SaldoFavorProveedorFila favor, DocumentoPagarFila documento, string accion, string movimiento, Guid filaId, Guid operacionId, decimal importe, decimal saldoFavor, decimal saldoDocumento,
        string estadoDocumento, Guid? autorizacion, CancellationToken ct, Guid? motivoId = null)
    {
        await registro.BitacoraAsync(
            "fin_saldo_favor_proveedor", favor.Id, accion, new Dictionary<string, object?> { ["saldo"] = favor.Saldo },
            new Dictionary<string, object?> { ["saldo"] = saldoFavor, ["documento_pagar_id"] = documento.Id, ["importe"] = importe, ["operacion_id"] = operacionId, ["motivo_id"] = motivoId }, ct, autorizacion);
        await registro.BitacoraAsync(
            "fin_documento_pagar", documento.Id, accion == "aplicar" ? "aplicar_saldo_favor" : "revertir_saldo_favor", new Dictionary<string, object?> { ["saldo"] = documento.Saldo, ["estado"] = documento.Estado },
            new Dictionary<string, object?> { ["saldo"] = saldoDocumento, ["estado"] = estadoDocumento, ["saldo_favor_id"] = favor.Id, ["importe"] = importe }, ct, autorizacion);
        await registro.EventoAsync(
            actor, EventosDeFinanzas.SaldoFavorProveedorMovido,
            new
            {
                proveedorId = favor.ProveedorId,
                movimiento,
                saldoFavorId = favor.Id,
                aplicacionId = filaId,
                documentoPorPagarId = documento.Id,
                importe,
                saldo = saldoFavor,
                saldoDocumento,
                estadoDocumento,
                operacionId,
                motivoId,
                autorizacionId = autorizacion,
            },
            ct);
    }
}
