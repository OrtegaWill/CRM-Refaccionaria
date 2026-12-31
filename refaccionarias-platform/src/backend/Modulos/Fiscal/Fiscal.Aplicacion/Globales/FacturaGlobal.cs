using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Comprobantes;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Contratos;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Xml;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Globales;

/// <summary>Respuesta de <c>GET /globales/propuesta</c> (SPEC-FIS-001 §6.1 punto 6). <c>documentos</c> + <c>excluidos</c> = ventas del periodo.</summary>
public sealed record PropuestaDeGlobalDto(
    string Periodicidad, DateOnly Desde, DateOnly Hasta, bool Cerrado, int Documentos, decimal Total, int Partes, string? FormaPago, IReadOnlyList<ExcluidoDto> Excluidos,
    IReadOnlyList<FormaDeParteDto> FormasPorParte);

/// <summary>La forma de una parte (DEC-354): con <see cref="FormaPagoPendiente"/>, alguien elige una de las <see cref="OpcionesFormaPago"/> antes de que esa parte se emita.</summary>
public sealed record FormaDeParteDto(int Parte, int Documentos, decimal Total, string? FormaPago, bool FormaPagoPendiente, IReadOnlyList<OpcionDeFormaDePago> OpcionesFormaPago);

/// <summary>La forma que se elige para una parte con empate.</summary>
public sealed record EleccionDeForma(int? Parte, string? FormaPago);

public sealed record ExcluidoDto(Guid DocumentoId, string Folio, string Motivo);

/// <summary>Cuerpo de <c>POST /globales</c>.</summary>
public sealed record PeticionDeGlobal(
    Guid? GlobalId, DateOnly? Desde, DateOnly? Hasta, decimal? TotalEsperado, int? DocumentosEsperados, IReadOnlyList<EleccionDeForma?>? FormasElegidas = null);

/// <summary>La global emitida, con sus partes en orden; <see cref="YaExistia"/> si el identificador ya se había usado.</summary>
public sealed record EmisionDeGlobal(bool YaExistia, Guid GlobalId, IReadOnlyList<ComprobanteDto> Partes);

/// <summary>Una venta del periodo sin comprobante vivo que la ampare. <see cref="Motivo"/> dice por qué no entraría a la global; nulo si entraría.</summary>
public sealed record VentaSinComprobanteDto(Guid DocumentoId, string Folio, DateOnly FechaLocal, decimal Total, string? Motivo);

/// <summary>
/// Factura global por periodo y por sucursal (SPEC-FIS-001 §6.1 punto 12; BR-FIS-001 y BR-FIS-002). La propuesta solo lee. Emitir es una transacción: por parte, folio <c>fis.global</c>,
/// armado, sello, comprobante, documentos <c>ampara</c> (con <c>documento_folio</c>), conceptos, XML <c>sellado</c> 1, cola, bitácoras y <c>fis.comprobante.registrado</c>.
/// Si otra petición ampara una de las ventas a la vez, la llave única la detiene y responde 409 con la propuesta nueva. No llama al proveedor.
/// </summary>
public sealed class FacturaGlobal(
    IConexionOperacion operacion,
    ComandosSql sql,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IFolios folios,
    IEventos eventos,
    IParametros parametros,
    RegistroFiscal registro,
    IDocumentosParaIntegracion documentos,
    ConsultaDeCatalogos catalogos,
    AdministrarCertificados certificados,
    IEnumerable<IProveedorTimbrado> proveedores,
    SolicitarComprobante solicitud,
    IConceptos conceptos,
    LecturaDeComprobantes lectura,
    IPermisos permisos)
{
    public const string TipoDeFolio = "fis.global";
    public const string Tipo = "global";

    /// <summary>La acción de bitácora al elegir la forma de una global con empate (DEC-354).</summary>
    public const string AccionFormaElegida = "fis.global.forma_elegida";
    private const int Lote = 500;
    private const string PuntoDeGuardado = "fis_global";
    private static readonly JsonSerializerOptions OpcionesEvento = new(JsonSerializerDefaults.Web);

    public async Task<Resultado<PropuestaDeGlobalDto>> PropuestaAsync(SesionActual sesion, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var calculo = await CalcularAsync(sesion, desde, hasta, cancelacion);
        return calculo.EsCorrecto ? Resultado.Correcto(calculo.Valor.Propuesta) : Resultado.Fallo<PropuestaDeGlobalDto>(calculo.Error!);
    }

    /// <summary>Las ventas del periodo sin comprobante vivo (incluidas las tardías, que no se meten solas en otro periodo, F5), sin las canceladas ni las devueltas por completo.</summary>
    public async Task<IReadOnlyList<VentaSinComprobanteDto>> SinComprobanteAsync(SesionActual sesion, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var docs = await DocumentosAsync(sesion, desde, hasta, cancelacion);
        var amparados = await AmparadosAsync(sesion, docs, cancelacion);
        var version = await catalogos.VigenteAsync(cancelacion);

        // El objeto de impuesto se evalúa al día de la expedición, como en la propuesta y en la individual.
        var nombreDeZona = Utiles.Primero(await sql.ListarAsync(
            "SELECT zona_horaria FROM fis_sucursal WHERE empresa_id = @e AND sucursal_id = @s", l => l.GetString(0), cancelacion, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        var ahora = Utiles.Truncar(reloj.Ahora);
        var local = nombreDeZona is not null && ZonasHorarias.Buscar(nombreDeZona) is { } zona ? TimeZoneInfo.ConvertTime(ahora, zona) : ahora;
        var seleccion = SeleccionDeGlobal.Seleccionar(
            docs, amparados, await ImpuestosAsync(sesion.EmpresaId, cancelacion),
            await ObjetosAsync(sesion.EmpresaId, docs, version?.Id, DateOnly.FromDateTime(local.DateTime), cancelacion));
        var motivos = seleccion.Excluidas.ToDictionary(e => e.DocumentoId, e => e.Motivo);
        return [.. docs
            .Where(d => !amparados.Contains(d.Documento.Id) && string.Equals(d.Documento.Estado, "confirmado", StringComparison.Ordinal) && !d.Documento.Devuelto.Total)
            .OrderBy(d => d.FechaLocal).ThenBy(d => d.Documento.Folio, StringComparer.Ordinal)
            .Select(d => new VentaSinComprobanteDto(d.Documento.Id, d.Documento.Folio, d.FechaLocal, d.Documento.Total, motivos.GetValueOrDefault(d.Documento.Id)))];
    }

    public async Task<Resultado<EmisionDeGlobal>> EmitirAsync(SesionActual sesion, PeticionDeGlobal p, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        var errores = new List<DetalleError>();
        if (p.GlobalId is not { } id || id == Guid.Empty)
        {
            errores.Add(new DetalleError("globalId", "Es obligatorio."));
        }

        if (p.Desde is null)
        {
            errores.Add(new DetalleError("desde", "Es obligatorio."));
        }

        if (p.Hasta is null)
        {
            errores.Add(new DetalleError("hasta", "Es obligatorio."));
        }

        if (p.TotalEsperado is null)
        {
            errores.Add(new DetalleError("totalEsperado", "Es obligatorio."));
        }

        if (p.DocumentosEsperados is null)
        {
            errores.Add(new DetalleError("documentosEsperados", "Es obligatorio."));
        }

        var elecciones = p.FormasElegidas ?? [];
        if (elecciones.Any(e => e is not { Parte: > 0 } || string.IsNullOrWhiteSpace(e.FormaPago)) || elecciones.DistinctBy(e => e?.Parte).Count() != elecciones.Count)
        {
            errores.Add(new DetalleError("formasElegidas", "Cada elección lleva la parte y la forma de pago, una sola vez por parte."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.DatosInvalidos(errores));
        }

        if (elecciones.Count > 0 && !await permisos.TieneAsync(PermisosDeFiscal.GlobalElegirFormaPago, cancelacion))
        {
            return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.PermisoDenegado());
        }

        return await operacion.EjecutarAsync(ct => EmitirEnTransaccionAsync(sesion, p, p.GlobalId!.Value, ct), cancelacion);
    }

    private async Task<Resultado<EmisionDeGlobal>> EmitirEnTransaccionAsync(SesionActual sesion, PeticionDeGlobal p, Guid globalId, CancellationToken ct)
    {
        if (await ExistenteAsync(sesion, globalId, ct) is { } existente)
        {
            return existente;
        }

        var r = await CalcularAsync(sesion, p.Desde!.Value, p.Hasta!.Value, ct);
        if (!r.EsCorrecto)
        {
            return Resultado.Fallo<EmisionDeGlobal>(r.Error!);
        }

        var calculo = r.Valor;
        if (!calculo.Propuesta.Cerrado)
        {
            return Resultado.Fallo<EmisionDeGlobal>(ErroresDeGlobal.PeriodoAbierto());
        }

        if (calculo.Partes.Count == 0)
        {
            return Resultado.Fallo<EmisionDeGlobal>(calculo.TieneCobros ? ErroresDeGlobal.SinDocumentos() : ErroresDeGlobal.SinCobros());
        }

        // Una venta tardía en un periodo con global viva chocaría con sus partes y la propuesta nueva sería la misma: se dice la causa. Cómo ampararla está por definir (F5).
        // Las partes que se retuvieron por un empate no son tardías: se emiten aquí.
        if (calculo.HayGlobalViva && !calculo.SonRetenidas)
        {
            return Resultado.Fallo<EmisionDeGlobal>(ErroresDeGlobal.PeriodoYaEmitido());
        }

        if (calculo.Propuesta.Total != p.TotalEsperado || calculo.Propuesta.Documentos != p.DocumentosEsperados)
        {
            return Resultado.Fallo<EmisionDeGlobal>(ErroresDeGlobal.PropuestaDesactualizada(calculo.Propuesta));
        }

        // La forma (DEC-354): una elección solo vale para una parte con empate y entre sus empatadas. La parte empatada sin elección se retiene; las demás salen.
        var elegidas = new Dictionary<int, string>();
        foreach (var eleccion in p.FormasElegidas ?? [])
        {
            var opciones = calculo.Partes.FirstOrDefault(x => x.Numero == eleccion!.Parte)?.Forma?.Opciones.Select(o => o.Clave).ToList() ?? [];
            if (!opciones.Contains(eleccion!.FormaPago!, StringComparer.Ordinal))
            {
                return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.FormaPagoSeleccionNoValida(opciones));
            }

            elegidas[eleccion.Parte!.Value] = eleccion.FormaPago!;
        }

        var porEmitir = calculo.Partes.Where(x => x.Forma is not { Pendiente: true } || elegidas.ContainsKey(x.Numero)).ToList();
        if (porEmitir.Count == 0)
        {
            var empates = calculo.Propuesta.FormasPorParte.Where(x => x.FormaPagoPendiente).ToList();
            return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.FormaPagoEmpate(
                [.. empates.SelectMany(x => x.OpcionesFormaPago).Select(o => o.Clave).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)], empates));
        }

        if (porEmitir.FirstOrDefault(x => x.SinForma is not null) is { SinForma: { } sinForma })
        {
            return Resultado.Fallo<EmisionDeGlobal>(sinForma);
        }

        var retenidas = PartesRetenidas.Escribir(
            [.. calculo.Partes.Except(porEmitir).Select(x => new ParteRetenida(x.Numero, [.. x.Ventas.Select(v => v.Documento.Documento.Id)]))]);

        if (calculo.Emisor.Proveedor is null || !proveedores.Any(x => string.Equals(x.Clave, calculo.Emisor.Proveedor, StringComparison.Ordinal)))
        {
            return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.ProveedorNoConfigurado());
        }

        var certificado = Utiles.Primero(await sql.ListarAsync(
            "SELECT id, numero, certificado FROM fis_certificado WHERE empresa_id = @e AND estado = 'activo'",
            l => Tuple.Create(l.GetGuid(0), l.GetString(1), Utiles.Bytes(l, 2)), ct, ("@e", sesion.EmpresaId)));
        // Cuando sella el proveedor, el CSD vive en él: el certificado local es opcional (IT-594). Con sello propio se exige.
        var sellaElProveedor = proveedores.First(x => string.Equals(x.Clave, calculo.Emisor.Proveedor, StringComparison.Ordinal)).Capacidades is { SellaElEmisor: false };
        if (certificado is null && !sellaElProveedor)
        {
            return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.CertificadoNoDisponible());
        }

        // Mismo motivo que en la individual (CP-FIS-60): sin el punto de guardado, perder la carrera dentro de la transacción de la idempotencia dejaría folios y partes a medias.
        var transaccion = operacion.Transaccion!;
        await transaccion.SaveAsync(PuntoDeGuardado, ct);
        var ahora = Utiles.Truncar(reloj.Ahora);
        var origen = Utiles.Origen(sesion, ahora);
        var es = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        var ids = new List<Guid>();
        for (var n = 0; n < porEmitir.Count; n++)
        {
            var (numeroDeParte, parte) = (porEmitir[n].Numero, porEmitir[n].Ventas);
            var elegida = elegidas.GetValueOrDefault(numeroDeParte);
            var formaPago = elegida ?? porEmitir[n].Forma!.Forma!;
            var comprobanteId = n == 0 ? globalId : identificadores.Nuevo();
            var folio = await folios.SiguienteAsync(sesion.SucursalId, TipoDeFolio, ct);
            if (!folio.EsCorrecto)
            {
                return Resultado.Fallo<EmisionDeGlobal>(folio.Error!);
            }

            var serie = folio.Valor.Prefijo;
            var numero = folio.Valor.Texto.StartsWith(serie, StringComparison.Ordinal) ? folio.Valor.Texto[serie.Length..].TrimStart('-') : folio.Valor.Texto;
            var armado = ArmadorDeGlobal.Armar(Encabezado(calculo, serie, numero, formaPago), [.. parte.Select(v => v.Venta)]);
            if (armado.Error is { } error || armado.Excluidas.Count > 0)
            {
                // La propuesta ya armó las mismas partes: si el armado cambia, la propuesta está desactualizada.
                await transaccion.RollbackAsync(PuntoDeGuardado, ct);
                return Resultado.Fallo<EmisionDeGlobal>(armado.Error is { } e2 && armado.Excluidas.Count == 0
                    ? ErroresFiscales.DeArmado(e2.Codigo, e2.Mensaje)
                    : ErroresDeGlobal.PropuestaDesactualizada(calculo.Propuesta));
            }

            var comprobante = armado.Comprobante!;
            // Modo «sella el proveedor» (SPEC-FIS-002 §6.1; IT-592): solicitud JSON con informacionGlobal, sin la llave del certificado.
            byte[] xml;
            if (sellaElProveedor)
            {
                var solicitud = ConvertidorDeSolicitud.Convertir(comprobante, await EmisorEnProveedor.LeerAsync(sql, sesion.EmpresaId, calculo.Emisor.Proveedor, calculo.Emisor.Ambiente, ct));
                if (solicitud.Error is { } errorDeSolicitud)
                {
                    return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.DeArmado(errorDeSolicitud.Codigo, errorDeSolicitud.Mensaje));
                }

                xml = solicitud.Bytes!;
            }
            else
            {
                var llave = await certificados.LlaveActivaAsync(sesion.EmpresaId, ct);
                if (!llave.EsCorrecto)
                {
                    return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.CertificadoNoDisponible());
                }

                var sellado = SolicitarComprobante.Sellar(comprobante, certificado!.Item3, llave.Valor);
                if (sellado.Sellado is null)
                {
                    return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.DeArmado(sellado.Errores[0].Codigo, sellado.Errores[0].Mensaje));
                }

                xml = Encoding.UTF8.GetBytes(sellado.Sellado.Xml);
            }

            var sha = SHA256.HashData(xml);
            try
            {
                await InsertarAsync(
                    origen, es, comprobanteId, numeroDeParte, serie, numero, formaPago, calculo, certificado?.Item1, certificado?.Item2, comprobante, parte,
                    elegida is null ? null : sesion.UsuarioId, retenidas, ct);
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                await transaccion.RollbackAsync(PuntoDeGuardado, ct);
                var nueva = await CalcularAsync(sesion, p.Desde!.Value, p.Hasta!.Value, ct);
                return Resultado.Fallo<EmisionDeGlobal>(nueva.EsCorrecto ? ErroresDeGlobal.PropuestaDesactualizada(nueva.Valor.Propuesta) : nueva.Error!);
            }

            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_comprobante_xml (id, empresa_id, sucursal_id, comprobante_id, tipo, numero, contenido, sha256, creado_en, creado_por, dispositivo_id) " +
                "VALUES (@id, @e, @s, @c, @tipoxml, 1, @x, @sha, @ahora, @u, @dsp)",
                ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId), ("@tipoxml", sellaElProveedor ? "solicitud" : "sellado"), ("@x", xml), ("@sha", sha)]);
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_cola (id, empresa_id, sucursal_id, operacion, comprobante_id, estado, intentos, proximo_en, creado_en, creado_por, dispositivo_id, version) " +
                "VALUES (@id, @e, @s, 'timbrar', @c, 'pendiente', 0, @ahora, @ahora, @u, @dsp, 1)",
                ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId)]);
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_bitacora (id, empresa_id, sucursal_id, comprobante_id, operacion, resultado, referencia, xml_sha256, creado_en, creado_por, dispositivo_id) " +
                "VALUES (@id, @e, @s, @c, 'solicitar', 'pendiente', @ref, @sha, @ahora, @u, @dsp)",
                ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId), ("@ref", ReferenciaDeEnvio.De(comprobanteId).Valor), ("@sha", sha)]);
            await registro.BitacoraAsync("fis_comprobante", comprobanteId, "solicitarGlobal", null, new Dictionary<string, object?>
            {
                ["desde"] = calculo.Propuesta.Desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["hasta"] = calculo.Propuesta.Hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["parte"] = numeroDeParte,
                ["serie"] = serie,
                ["folio"] = numero,
                ["documentos"] = parte.Count,
                ["total"] = comprobante.Total,
                ["estado"] = "pendiente",
            }, ct);
            if (elegida is not null)
            {
                await RegistrarEleccionAsync(sesion, origen, es, comprobanteId, porEmitir[n], elegida, ahora, ct);
            }

            _ = await eventos.PublicarAsync(
                new EventoNuevo(sesion.EmpresaId, sesion.SucursalId, EventosFiscales.Registrado, EventosFiscales.Version,
                    await Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas.ConFilasAsync(
                        sql, sesion.EmpresaId, sesion.SucursalId, comprobanteId, EventosFiscales.Registrado, CuerpoRegistrado(comprobanteId, serie, numero, calculo, formaPago, comprobante, parte),
                        ct), ahora),
                ct);
            ids.Add(comprobanteId);
        }

        var partes = new List<ComprobanteDto>();
        foreach (var i in ids)
        {
            partes.Add((await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, i, ct))!);
        }

        return Resultado.Correcto(new EmisionDeGlobal(false, globalId, partes));
    }

    /// <summary>Quién eligió la forma, cuándo, entre qué y de qué comprobantes (DEC-354, BR-CORE-003): bitácora de CORE y la de FIS.</summary>
    private async Task RegistrarEleccionAsync(
        SesionActual sesion, (string, object?)[] origen, (string, object?)[] es, Guid comprobanteId, ParteDeGlobal parte, string elegida, DateTimeOffset ahora, CancellationToken ct)
    {
        var opciones = parte.Forma!.Opciones;
        var claves = opciones.Select(o => o.Clave).ToList();
        await registro.BitacoraAsync("fis_comprobante", comprobanteId, AccionFormaElegida, null, new Dictionary<string, object?>
        {
            ["parte"] = parte.Numero,
            ["opciones"] = claves,
            ["comprobantes"] = opciones.SelectMany(o => o.Comprobantes).Distinct().ToList(),
            ["elegida"] = elegida,
            ["usuarioId"] = sesion.UsuarioId,
            ["momento"] = ahora,
        }, ct);
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_bitacora (id, empresa_id, sucursal_id, comprobante_id, operacion, resultado, mensaje, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, 'elegirForma', 'elegida', @msg, @ahora, @u, @dsp)",
            ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", comprobanteId), ("@msg", $"{AccionFormaElegida}: {elegida} de {string.Join(", ", claves)}")]);
    }

    /// <summary>El identificador ya usado: se responde con las partes vivas de su tramo (o solo él, si ya no está vivo).</summary>
    private async Task<Resultado<EmisionDeGlobal>?> ExistenteAsync(SesionActual sesion, Guid globalId, CancellationToken ct)
    {
        var mismo = await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, globalId, ct);
        if (mismo is null)
        {
            return await sql.ContarAsync("SELECT COUNT(*) FROM fis_comprobante WHERE id = @i AND empresa_id = @e", ct, ("@i", globalId), ("@e", sesion.EmpresaId)) > 0
                ? Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.ComprobanteYaRegistrado())
                : null;
        }

        if (!string.Equals(mismo.Tipo, Tipo, StringComparison.Ordinal))
        {
            return Resultado.Fallo<EmisionDeGlobal>(ErroresFiscales.ComprobanteYaRegistrado());
        }

        var hermanos = await sql.ListarAsync(
            "SELECT h.id FROM fis_comprobante g JOIN fis_comprobante h ON h.empresa_id = g.empresa_id AND h.sucursal_id = g.sucursal_id AND h.tipo = 'global' " +
            "AND h.periodo_desde = g.periodo_desde AND h.periodo_hasta = g.periodo_hasta AND (h.id = g.id OR h.global_viva_sucursal IS NOT NULL) " +
            "WHERE g.id = @i AND g.empresa_id = @e AND g.sucursal_id = @s ORDER BY h.parte, h.creado_en",
            l => l.GetGuid(0), ct, ("@i", globalId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var partes = new List<ComprobanteDto>();
        foreach (var h in hermanos)
        {
            partes.Add((await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, h, ct))!);
        }

        return Resultado.Correcto(new EmisionDeGlobal(true, globalId, partes));
    }

    // ---------- cálculo compartido por la propuesta y la emisión ----------

    private sealed record EmisorLeido(string Rfc, string Nombre, string Regimen, string Ambiente, string? Proveedor);

    /// <summary>Una parte con su número, sus ventas y su forma; <see cref="SinForma"/> dice por qué no se pudo medir (faltan claves o no se conocen los pagos).</summary>
    private sealed record ParteDeGlobal(int Numero, IReadOnlyList<VentaIncluidaEnGlobal> Ventas, FormaDeParte? Forma, ErrorRegla? SinForma);

    private sealed record Calculo(
        PropuestaDeGlobalDto Propuesta, List<ParteDeGlobal> Partes, bool HayGlobalViva, bool SonRetenidas, bool TieneCobros, EmisorLeido Emisor, string CodigoPostal, string Zona,
        Guid CatalogoId, string ClavePeriodicidad, string ClaveMes, string Anio, DateTime Fecha);

    private async Task<Resultado<Calculo>> CalcularAsync(SesionActual sesion, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        var periodicidad = (await parametros.ObtenerAsync(ParametrosDeFiscal.GlobalPeriodicidad, ct)) is { EsCorrecto: true } pp ? pp.Valor.Valor : null;
        if (SeleccionDeGlobal.ValidarPeriodo(periodicidad, desde, hasta) is { } errorDePeriodo)
        {
            return Resultado.Fallo<Calculo>(errorDePeriodo);
        }

        var maximo = (await parametros.ObtenerAsync(ParametrosDeFiscal.GlobalMaximoDocumentos, ct)) is { EsCorrecto: true } pm
            && int.TryParse(pm.Valor.Valor, NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m >= 1 ? m : 1000;
        var emisor = Utiles.Primero(await sql.ListarAsync(
            "SELECT rfc, nombre, regimen_fiscal, ambiente, proveedor FROM fis_emisor WHERE empresa_id = @e",
            l => new EmisorLeido(l.GetString(0), l.GetString(1), l.GetString(2), l.GetString(3), Utiles.TextoONulo(l, 4)), ct, ("@e", sesion.EmpresaId)));
        var sucursal = Utiles.Primero(await sql.ListarAsync(
            "SELECT codigo_postal, zona_horaria FROM fis_sucursal WHERE empresa_id = @e AND sucursal_id = @s",
            l => Tuple.Create(l.GetString(0), l.GetString(1)), ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        if (emisor is null || sucursal is null)
        {
            return Resultado.Fallo<Calculo>(ErroresFiscales.EmisorIncompleto());
        }

        var version = await catalogos.VigenteAsync(ct);
        if (version is null)
        {
            return Resultado.Fallo<Calculo>(ErroresFiscales.CatalogoNoCargado());
        }

        // Las claves de periodicidad y mes salen del catálogo cargado (punto 12); el año es el del periodo.
        var clavePeriodicidad = Utiles.Primero(await sql.ListarAsync(
            "SELECT clave FROM fis_catalogo_valor WHERE version_id = @v AND catalogo = @c AND descripcion = @d ORDER BY clave LIMIT 1",
            l => l.GetString(0), ct, ("@v", version.Id), ("@c", CatalogosDelSat.Periodicidad), ("@d", SeleccionDeGlobal.DescripcionEnCatalogo[periodicidad!])));
        var mes = desde.Month.ToString("D2", CultureInfo.InvariantCulture);
        var claveMes = await catalogos.EvaluarUnaAsync(version.Id, CatalogosDelSat.Meses, mes, desde, ct);
        if (clavePeriodicidad is null || claveMes.Estado != EstadoDeClave.Vigente)
        {
            return Resultado.Fallo<Calculo>(ErroresFiscales.CatalogoNoCargado());
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        if (ZonasHorarias.Buscar(sucursal.Item2) is not { } zona)
        {
            return Resultado.Fallo<Calculo>(ErroresFiscales.EmisorIncompleto());
        }

        var local = TimeZoneInfo.ConvertTime(ahora, zona).DateTime;
        var fecha = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, local.Second, DateTimeKind.Unspecified);

        var docs = await DocumentosAsync(sesion, desde, hasta, ct);
        var seleccion = SeleccionDeGlobal.Seleccionar(
            docs, await AmparadosAsync(sesion, docs, ct), await ImpuestosAsync(sesion.EmpresaId, ct),
            await ObjetosAsync(sesion.EmpresaId, docs, version.Id, DateOnly.FromDateTime(local), ct));
        var excluidas = seleccion.Excluidas.Select(e => new ExcluidoDto(e.DocumentoId, e.Folio, e.Motivo)).ToList();
        var calculo = new Calculo(null!, [], false, false, false, emisor, sucursal.Item1, sucursal.Item2, version.Id, clavePeriodicidad, mes, desde.Year.ToString(CultureInfo.InvariantCulture), fecha);

        // Con una global viva del periodo, lo retenido por un empate conserva su número de parte y solo eso se puede emitir: lo demás llegó tarde (F5).
        var vivas = await sql.ListarAsync(
            "SELECT parte, global_partes_retenidas FROM fis_comprobante WHERE empresa_id = @e AND global_viva_sucursal = @s AND periodo_desde = @desde AND periodo_hasta = @hasta",
            l => (Parte: l.GetInt32(0), Retenidas: Utiles.TextoONulo(l, 1)), ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@desde", Utiles.Dia(desde)), ("@hasta", Utiles.Dia(hasta)));
        var retenidas = PartesRetenidas.Pendientes(vivas);

        // Se arma cada parte para saber qué no pasa el validador (punto 10); lo excluido sale de la parte y se vuelve a partir.
        var incluidas = seleccion.Incluidas.ToList();
        if (retenidas.Count > 0)
        {
            var esperadas = retenidas.SelectMany(r => r.Documentos).ToHashSet();
            excluidas.AddRange(incluidas.Where(v => !esperadas.Contains(v.Documento.Documento.Id))
                .Select(v => new ExcluidoDto(v.Documento.Documento.Id, v.Documento.Documento.Folio, ErroresDeGlobal.CodigoPeriodoYaEmitido)));
            incluidas = [.. incluidas.Where(v => esperadas.Contains(v.Documento.Documento.Id))];
        }

        List<(int Numero, IReadOnlyList<VentaIncluidaEnGlobal> Ventas)> partes;
        while (true)
        {
            partes = retenidas.Count == 0
                ? [.. SeleccionDeGlobal.Partir(incluidas, maximo).Select((ventas, n) => (n + 1, ventas))]
                : [.. retenidas
                    .Select(r => (r.Parte, (IReadOnlyList<VentaIncluidaEnGlobal>)[.. incluidas.Where(v => r.Documentos.Contains(v.Documento.Documento.Id))]))
                    .Where(x => x.Item2.Count > 0)];
            var fuera = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (_, parte) in partes)
            {
                var armado = ArmadorDeGlobal.Armar(Encabezado(calculo, null, null, null), [.. parte.Select(v => v.Venta)]);
                foreach (var x in armado.Excluidas)
                {
                    _ = fuera.Add(x.Folio);
                }

                if (armado.Error is not null && armado.Excluidas.Count == 0)
                {
                    return Resultado.Fallo<Calculo>(ErroresFiscales.DeArmado(armado.Error.Codigo, armado.Error.Mensaje));
                }
            }

            if (fuera.Count == 0)
            {
                break;
            }

            excluidas.AddRange(incluidas.Where(v => fuera.Contains(v.Venta.Folio))
                .Select(v => new ExcluidoDto(v.Documento.Documento.Id, v.Documento.Documento.Folio, ArmadorDeGlobal.MotivoNoPasaElValidador)));
            incluidas = [.. incluidas.Where(v => !fuera.Contains(v.Venta.Folio))];
        }

        // La forma es la que llevará cada parte (la de su comprobante mayor, S4 y DEC-354). Si difieren entre partes, o alguna no se puede determinar, no se anuncia ninguna.
        var calculadas = new List<ParteDeGlobal>();
        foreach (var (numero, ventas) in partes)
        {
            calculadas.Add(await ParteAsync(sesion, numero, ventas, ct));
        }

        var formas = calculadas.Select(p => p.Forma?.Forma).Distinct(StringComparer.Ordinal).ToList();
        var forma = formas.Count == 1 ? formas[0] : null;

        var hoy = DateOnly.FromDateTime(local);
        var propuesta = new PropuestaDeGlobalDto(
            periodicidad!, desde, hasta, SeleccionDeGlobal.EstaCerrado(hasta, hoy), incluidas.Count, incluidas.Sum(v => v.Documento.Documento.Total), calculadas.Count, forma, excluidas,
            [.. calculadas.Select(p => new FormaDeParteDto(
                p.Numero, p.Ventas.Count, p.Ventas.Sum(v => v.Documento.Documento.Total), p.Forma?.Forma, p.Forma is { Pendiente: true }, p.Forma?.Opciones ?? []))]);
        return Resultado.Correcto(calculo with
        {
            Propuesta = propuesta,
            Partes = calculadas,
            HayGlobalViva = vivas.Count > 0,
            SonRetenidas = retenidas.Count > 0,
            TieneCobros = SeleccionDeGlobal.TieneCobros(docs),
        });
    }

    private async Task<ParteDeGlobal> ParteAsync(SesionActual sesion, int numero, IReadOnlyList<VentaIncluidaEnGlobal> ventas, CancellationToken ct)
    {
        var mayores = new List<(ComprobanteEmpatado, IReadOnlyList<string>)>();
        foreach (var v in SeleccionDeGlobal.Mayores(ventas))
        {
            var medidas = await solicitud.MedirFormasAsync(sesion, v.Documento, ct);
            if (!medidas.EsCorrecto)
            {
                return new ParteDeGlobal(numero, ventas, null, medidas.Error);
            }

            if (medidas.Valor.Ganadoras.Count == 0)
            {
                return new ParteDeGlobal(numero, ventas, null, ErroresFiscales.FormaPagoRequerida(medidas.Valor.Configuradas));
            }

            var d = v.Documento.Documento;
            mayores.Add((new ComprobanteEmpatado(d.Id, d.Folio, d.Total), medidas.Valor.Ganadoras));
        }

        return new ParteDeGlobal(numero, ventas, ReglasDeFormaDePago.DeLaParte(mayores), null);
    }

    private static EncabezadoDeComprobante Encabezado(Calculo c, string? serie, string? folio, string? forma) =>
        new(
            ValoresDeLaGlobal.TipoDeComprobante, serie, folio, c.Fecha, forma ?? SolicitarComprobante.FormaPorDefinir, ValoresDeLaGlobal.Metodo, c.CodigoPostal, ValoresDeLaGlobal.Exportacion,
            new Emisor(c.Emisor.Rfc, c.Emisor.Nombre, c.Emisor.Regimen), ValoresDeLaGlobal.Receptor(c.CodigoPostal), null,
            new InformacionGlobal(c.ClavePeriodicidad, c.ClaveMes, c.Anio));

    private async Task<List<DocumentoParaIntegracion>> DocumentosAsync(SesionActual sesion, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        var todos = new List<DocumentoParaIntegracion>();
        Guid? despues = null;
        while (true)
        {
            var lote = await documentos.PorFechaLocalAsync(sesion.EmpresaId, sesion.SucursalId, desde, hasta, despues, Lote, ct);
            todos.AddRange(lote);
            if (lote.Count < Lote)
            {
                return todos;
            }

            despues = lote[^1].Documento.Id;
        }
    }

    /// <summary>Las ventas con comprobante vivo que las ampara, individual o global (<c>ampara_activo</c>, BR-FIS-002).</summary>
    private async Task<HashSet<Guid>> AmparadosAsync(SesionActual sesion, IReadOnlyList<DocumentoParaIntegracion> docs, CancellationToken ct)
    {
        var amparados = new HashSet<Guid>();
        foreach (var lote in docs.Select(d => d.Documento.Id).Chunk(Lote))
        {
            var nombres = lote.Select((_, i) => "@d" + i.ToString(CultureInfo.InvariantCulture)).ToList();
            var ids = await sql.ListarAsync(
                $"SELECT ampara_activo FROM fis_comprobante_documento WHERE empresa_id = @e AND sucursal_id = @s AND ampara_activo IN ({string.Join(", ", nombres)})",
                l => l.GetGuid(0), ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. lote.Select((d, i) => (nombres[i], (object?)d))]);
            amparados.UnionWith(ids);
        }

        return amparados;
    }

    /// <summary>
    /// El <c>objeto_impuesto</c> de cada concepto vendido sin impuestos: el de su renglón de <c>fis_clave_concepto</c> o, si no tiene renglón, el de su categoría (punto 9, como en la
    /// individual). Solo entra una clave vigente en <paramref name="dia"/>; sin ella el concepto no aparece.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, string>> ObjetosAsync(Guid empresaId, IReadOnlyList<DocumentoParaIntegracion> docs, Guid? versionId, DateOnly dia, CancellationToken ct)
    {
        var objetos = new Dictionary<Guid, string>();
        var ids = docs.SelectMany(d => d.Documento.Lineas).Where(l => l.Impuestos.Count == 0).Select(l => l.ConceptoId).Distinct().ToList();
        if (ids.Count == 0 || versionId is not { } version)
        {
            return objetos;
        }

        var claves = await sql.ListarAsync(
            "SELECT concepto_id, categoria_id, objeto_impuesto FROM fis_clave_concepto WHERE empresa_id = @e",
            l => Tuple.Create(Utiles.GuidONulo(l, 0), Utiles.GuidONulo(l, 1), Utiles.TextoONulo(l, 2)), ct, ("@e", empresaId));
        var vigentes = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var lote in ids.Chunk(Lote))
        {
            var resumen = await conceptos.ObtenerVariosAsync(empresaId, lote, ct);
            foreach (var id in lote)
            {
                var categoria = resumen.TryGetValue(id, out var r) ? r.CategoriaId : null;
                var rige = claves.FirstOrDefault(c => c.Item1 == id) ?? (categoria is null ? null : claves.FirstOrDefault(c => c.Item2 == categoria));
                if (rige?.Item3 is not { } objeto)
                {
                    continue;
                }

                if (!vigentes.TryGetValue(objeto, out var vigente))
                {
                    vigente = vigentes[objeto] = (await catalogos.EvaluarUnaAsync(version, CatalogosDelSat.ObjetoImp, objeto, dia, ct)).Estado == EstadoDeClave.Vigente;
                }

                if (vigente)
                {
                    objetos[id] = objeto;
                }
            }
        }

        return objetos;
    }

    private async Task<IReadOnlyList<ImpuestoCorrespondido>> ImpuestosAsync(Guid empresaId, CancellationToken ct) =>
        await sql.ListarAsync(
            "SELECT impuesto_clave, tasa, impuesto_sat, tipo_factor FROM fis_impuesto WHERE empresa_id = @e",
            l => new ImpuestoCorrespondido(l.GetString(0), l.GetDecimal(1), l.GetString(2), l.GetString(3)), ct, ("@e", empresaId));

    private async Task InsertarAsync(
        (string, object?)[] origen, (string, object?)[] es, Guid id, int parte, string serie, string folio, string forma, Calculo c, Guid? certificadoId, string? certificadoNumero,
        Dominio.Armado.Comprobante comprobante, IReadOnlyList<VentaIncluidaEnGlobal> ventas, Guid? elegidaPor, string? retenidas, CancellationToken ct)
    {
        var receptor = comprobante.Encabezado.Receptor;
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_comprobante (id, empresa_id, sucursal_id, tipo, estado, requiere_atencion, ambiente, proveedor, serie, folio, fecha, zona_horaria, emisor_rfc, emisor_nombre, emisor_regimen, " +
            "lugar_expedicion, receptor_tercero_id, receptor_rfc, receptor_nombre, receptor_regimen, receptor_codigo_postal, uso_cfdi, forma_pago, metodo_pago, moneda, subtotal, descuento, impuestos, total, " +
            "ajuste_total, certificado_id, certificado_numero, catalogo_version_id, armado_numero, periodo_desde, periodo_hasta, periodicidad, parte, creado_en, creado_por, dispositivo_id, version, " +
            "forma_pago_origen, forma_pago_elegida_por, forma_pago_elegida_en, global_partes_retenidas) " +
            "VALUES (@id, @e, @s, @tipo, 'pendiente', 0, @amb, @prov, @serie, @folio, @fecha, @zona, @erfc, @enom, @ereg, @lugar, NULL, @rrfc, @rnom, @rreg, @rcp, @uso, @forma, @metodo, @moneda, " +
            "@sub, 0, @imp, @total, 0, @cert, @certnum, @cat, 1, @desde, @hasta, @periodicidad, @parte, @ahora, @u, @dsp, 1, IF(@elegida IS NULL, 'regla', 'elegida'), @elegida, IF(@elegida IS NULL, NULL, @ahora), @retenidas)",
            ct,
            [.. origen, .. es, ("@id", id), ("@tipo", Tipo), ("@amb", c.Emisor.Ambiente), ("@prov", c.Emisor.Proveedor), ("@serie", serie), ("@folio", folio), ("@fecha", c.Fecha), ("@zona", c.Zona),
                ("@erfc", c.Emisor.Rfc), ("@enom", comprobante.Encabezado.Emisor.Nombre), ("@ereg", c.Emisor.Regimen), ("@lugar", c.CodigoPostal), ("@rrfc", receptor.Rfc), ("@rnom", receptor.Nombre),
                ("@rreg", receptor.RegimenFiscal), ("@rcp", receptor.DomicilioFiscal), ("@uso", receptor.UsoCfdi), ("@forma", forma), ("@metodo", ValoresDeLaGlobal.Metodo), ("@moneda", FormatoFiscal.Moneda),
                ("@sub", comprobante.SubTotal), ("@imp", comprobante.TotalImpuestosTrasladados ?? 0m), ("@total", comprobante.Total), ("@cert", certificadoId), ("@certnum", certificadoNumero),
                ("@cat", c.CatalogoId), ("@desde", Utiles.Dia(c.Propuesta.Desde)), ("@hasta", Utiles.Dia(c.Propuesta.Hasta)), ("@periodicidad", c.ClavePeriodicidad), ("@parte", parte),
                ("@elegida", elegidaPor), ("@retenidas", retenidas)]);
        for (var n = 0; n < ventas.Count; n++)
        {
            var d = ventas[n].Documento.Documento;
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_comprobante_documento (id, empresa_id, sucursal_id, comprobante_id, documento_venta_id, documento_folio, papel, total, activo, creado_en, creado_por, dispositivo_id, version) " +
                "VALUES (@id, @e, @s, @c, @d, @dfolio, 'ampara', @total, 1, @ahora, @u, @dsp, 1)",
                ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@c", id), ("@d", d.Id), ("@dfolio", d.Folio), ("@total", d.Total)]);
            var k = comprobante.Conceptos[n];
            var conceptoId = identificadores.Nuevo();
            _ = await sql.EjecutarAsync(
                "INSERT INTO fis_comprobante_concepto (id, empresa_id, sucursal_id, comprobante_id, numero, documento_linea_id, documento_id, clave_producto, no_identificacion, cantidad, clave_unidad, unidad, " +
                "descripcion, valor_unitario, importe, descuento, base, objeto_impuesto, ajuste, creado_en, creado_por, dispositivo_id) VALUES (@id, @e, @s, @c, @n, NULL, @doc, @clave, @noid, @cant, @cu, " +
                "NULL, @descr, @vu, @importe, 0, @importe, @objeto, @ajuste, @ahora, @u, @dsp)",
                ct,
                [.. origen, .. es, ("@id", conceptoId), ("@c", id), ("@n", n + 1), ("@doc", d.Id), ("@clave", k.ClaveProdServ), ("@noid", k.NoIdentificacion ?? string.Empty), ("@cant", k.Cantidad),
                    ("@cu", k.ClaveUnidad), ("@descr", k.Descripcion), ("@vu", k.ValorUnitario), ("@importe", k.Importe), ("@objeto", k.ObjetoImp), ("@ajuste", k.Ajuste)]);
            for (var i = 0; i < k.Traslados.Count; i++)
            {
                var t = k.Traslados[i];
                _ = await sql.EjecutarAsync(
                    "INSERT INTO fis_comprobante_impuesto (id, empresa_id, sucursal_id, concepto_id, numero, base, impuesto_sat, tipo_factor, tasa_o_cuota, importe, creado_en, creado_por, dispositivo_id) " +
                    "VALUES (@id, @e, @s, @k, @n, @base, @imp, @factor, @tasa, @importe, @ahora, @u, @dsp)",
                    ct, [.. origen, .. es, ("@id", identificadores.Nuevo()), ("@k", conceptoId), ("@n", i + 1), ("@base", t.Base), ("@imp", t.Impuesto), ("@factor", t.TipoFactor), ("@tasa", t.Tasa), ("@importe", t.Importe)]);
            }
        }
    }

    private static string CuerpoRegistrado(Guid id, string serie, string folio, Calculo c, string forma, Dominio.Armado.Comprobante k, IReadOnlyList<VentaIncluidaEnGlobal> ventas) =>
        JsonSerializer.Serialize(
            new
            {
                comprobanteId = id,
                tipo = Tipo,
                estado = "pendiente",
                ambiente = c.Emisor.Ambiente,
                serie,
                folio,
                fecha = c.Fecha.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                emisor = new { rfc = c.Emisor.Rfc, nombre = c.Emisor.Nombre, regimenFiscal = c.Emisor.Regimen },
                receptor = new { rfc = ValoresDeLaGlobal.RfcReceptor, nombre = ValoresDeLaGlobal.NombreReceptor, regimenFiscal = ValoresDeLaGlobal.RegimenReceptor, codigoPostal = c.CodigoPostal },
                usoCfdi = ValoresDeLaGlobal.UsoCfdi,
                formaPago = forma,
                metodoPago = ValoresDeLaGlobal.Metodo,
                moneda = FormatoFiscal.Moneda,
                subtotal = k.SubTotal,
                descuento = 0m,
                impuestos = k.TotalImpuestosTrasladados ?? 0m,
                total = k.Total,
                periodo = new { desde = c.Propuesta.Desde, hasta = c.Propuesta.Hasta, periodicidad = c.ClavePeriodicidad },
                documentos = ventas.Select(v => new { documentoId = v.Documento.Documento.Id, papel = "ampara", total = v.Documento.Documento.Total }),
                relaciones = Array.Empty<object>(),
                version = 1,
            },
            OpcionesEvento);
}
