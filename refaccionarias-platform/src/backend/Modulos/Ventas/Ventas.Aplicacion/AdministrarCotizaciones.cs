using System.Globalization;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

public sealed record LineaDeCotizacionPeticion(Guid LineaId, Guid ConceptoId, decimal Cantidad, decimal? PrecioManual, decimal? DescuentoManual, IReadOnlyList<Guid>? AutorizacionIds);

/// <summary>El contexto de búsqueda que entrega la interfaz (SPEC-VEN-002 §14). El identificador llega como texto para rechazarlo como dato inválido y no como petición mal formada.</summary>
public sealed record ContextoDeBusquedaPeticion(string? Tipo, string? Id, string? Texto);

/// <summary>Cuerpo de <c>POST /ven/cotizaciones</c>. No acepta empresa ni sucursal: salen de la sesión.</summary>
public sealed record CrearCotizacionPeticion(Guid CotizacionId, Guid? ClienteId, Guid? UnidadId, IReadOnlyList<LineaDeCotizacionPeticion>? Lineas, decimal? TotalEsperado, string? Observaciones, ContextoDeBusquedaPeticion? ContextoDeBusqueda = null);

/// <summary>Cuerpo de <c>PUT /ven/cotizaciones/{id}</c>: <c>lineas</c> reemplaza el conjunto; un campo ausente no cambia y <c>null</c> en <c>unidadId</c>, <c>observaciones</c> o <c>contextoDeBusqueda</c> los borra; un contexto nuevo reemplaza al anterior completo.</summary>
public sealed record EditarCotizacionPeticion(Guid? ClienteId, Guid? UnidadId, IReadOnlyList<LineaDeCotizacionPeticion>? Lineas, decimal? TotalEsperado, string? Observaciones, int? Version, ContextoDeBusquedaPeticion? ContextoDeBusqueda = null)
{
    public IReadOnlySet<string>? Presentes { get; init; }
}

public sealed record PerderCotizacionPeticion(Guid? MotivoId, string? Comentario, int? Version);

public sealed record LineaAConvertir(Guid CotizacionLineaId, decimal Cantidad);

public sealed record ConvertirCotizacionPeticion(IReadOnlyList<LineaAConvertir>? Lineas);

public sealed record LineaPorConfirmar(Guid ConceptoId, decimal Cantidad, Guid CotizacionLineaId);

/// <summary>Lo que la pantalla manda al confirmar la venta de una cotización. <see cref="UnidadId"/> es la unidad de la cotización (SPEC-VEN-004; IT-608): el servidor no la hereda al confirmar (IT-598 D3).</summary>
public sealed record VentaPorConfirmar(Guid ClienteId, Guid CotizacionId, IReadOnlyList<LineaPorConfirmar> Lineas, Guid? UnidadId = null);

/// <summary>La preparación sin efecto de una venta desde una cotización (SPEC-VEN-002 §5.1, «Convertir»).</summary>
public sealed record ConversionPreparada(Guid CotizacionId, string Folio, DateOnly VigenteHasta, VentaPorConfirmar Venta, CalculoDePrecios Calculo, IReadOnlyList<AdvertenciaDeCalculo> Advertencias);

/// <summary>
/// Crear, editar, convertir (preparación) y perder cotizaciones (SPEC-VEN-002 §5.1). Cotizar usa el mismo cálculo de la venta (<see cref="CalcularPrecios.PrepararAsync"/>) y las mismas
/// autorizaciones; la cotización no reserva ni valida existencia. Cada escritura es una sola operación: la abre su ruta (o el filtro de idempotencia) y, si otra petición con el mismo
/// identificador gana, aborta entera (<see cref="OperacionGanadaPorOtraException"/>) y su dueño la repite.
/// </summary>
public sealed class AdministrarCotizaciones(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, CalcularPrecios calculo, ConfirmarVenta confirmacion, CotizacionDeOrigen origen, ConsultarCotizaciones consulta,
    IParametros parametros, IUnidades unidades, IMotivos motivos, IFolios folios, IAutorizaciones autorizaciones, RegistroDeVentas registro, IReloj reloj, IGeneradorIdentificador identificadores,
    ITerceros terceros)
{
    public const string TipoDeFolio = "ven.cotizacion";
    public const string DocumentoDeAutorizacion = "ven.cotizacion_linea";
    public const string ParametroDeVigencia = "ven.cotizacion_vigencia_dias";
    public const string ParametroDePublicoGeneral = "ven.cotizacion_publico_general";
    public const int ObservacionesMaximo = 2000;
    public const int ComentarioMaximo = 300;
    public const int TipoDeContextoMaximo = 60;
    public const int TextoDeContextoMaximo = 200;

    private sealed record Cotizada(VentaPreparada Venta, IReadOnlyList<ConfirmarVenta.ExcepcionAutorizada> Autorizadas, IReadOnlyDictionary<Guid, ResolucionDeAutorizacion> Resoluciones, DateOnly VigenteHasta, ContextoDeBusqueda? Contexto,
        ConfirmarVenta.UnidadDeLaVenta? Unidad);

    // ---------- Crear ----------

    public async Task<Resultado<CotizacionDetalle>> CrearAsync(CrearCotizacionPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        if (peticion.CotizacionId == Guid.Empty)
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.DatoInvalido("cotizacionId", "Es obligatorio: lo genera la terminal."));
        }

        // Repetir el identificador con el mismo contenido devuelve la misma cotización; con otro, 409. Nunca dos folios.
        var huella = Huella(peticion);
        var existentes = await sql.ListarAsync(
            "SELECT huella, folio FROM ven_cotizacion WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", l => (Huella: l.GetString(0), Folio: l.GetString(1)), cancelacion,
            ("@i", peticion.CotizacionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (existentes.Count > 0)
        {
            var ya = existentes[0];
            return ya.Huella == huella && await consulta.ObtenerAsync(peticion.CotizacionId, cancelacion) is { } igual
                ? Resultado.Correcto(igual)
                : Resultado.Fallo<CotizacionDetalle>(ErroresVentas.CotizacionRepetida(peticion.CotizacionId, ya.Folio));
        }

        var cotizada = await CotizarAsync(peticion.CotizacionId, peticion.ClienteId, peticion.UnidadId, peticion.Lineas, peticion.TotalEsperado, peticion.Observaciones, peticion.ContextoDeBusqueda, cancelacion);
        if (!cotizada.EsCorrecto)
        {
            return Resultado.Fallo<CotizacionDetalle>(cotizada.Error!);
        }

        var folio = await folios.SiguienteAsync(actor.SucursalId, TipoDeFolio, cancelacion);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<CotizacionDetalle>(folio.Error!);
        }

        var venta = cotizada.Valor.Venta;
        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, unidad_id, unidad_identificador, unidad_descripcion, estado, vigente_hasta, moneda, "
                + $"precios_con_impuesto, subtotal, descuento_total, impuestos, total, observaciones, contexto_tipo, contexto_id, contexto_texto, huella, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @serie, @numero, @folio, @cli, @nombre, @unidad, @uident, @udesc, 'abierta', @vig, "
                + $"@moneda, @con, @sub, @desc, @imp, @total, @obs, @ctipo, @cid, @ctexto, @huella, {Utiles.ValoresDeCreacion})",
                cancelacion,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", peticion.CotizacionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@serie", folio.Valor.Prefijo), ("@numero", folio.Valor.Numero), ("@folio", folio.Valor.Texto),
                    ("@cli", venta.Cliente.Id), ("@nombre", venta.Cliente.Nombre), ("@unidad", cotizada.Valor.Unidad?.Id), ("@uident", cotizada.Valor.Unidad?.Identificador),
                    ("@udesc", cotizada.Valor.Unidad?.Descripcion), ("@vig", cotizada.Valor.VigenteHasta.ToDateTime(TimeOnly.MinValue)), ("@moneda", venta.Moneda),
                    ("@con", venta.PreciosConImpuesto), ("@sub", venta.Totales.Subtotal), ("@desc", venta.Totales.DescuentoTotal), ("@imp", venta.Totales.Impuestos), ("@total", venta.Totales.Total),
                    ("@obs", Limpio(peticion.Observaciones)), ("@ctipo", cotizada.Valor.Contexto?.Tipo), ("@cid", cotizada.Valor.Contexto?.Id), ("@ctexto", cotizada.Valor.Contexto?.Texto), ("@huella", huella)));
        }
        catch (Exception ex) when (Plataforma.Compartido.Rutas.RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otra petición con el mismo cotizacionId se confirmó mientras esta trabajaba: esta aborta entera (sin folio ni autorización consumidos) y se repite.
            if ((await sql.ListarAsync("SELECT 1 FROM ven_cotizacion WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", l => l.GetInt32(0), cancelacion, ("@i", peticion.CotizacionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).Count > 0)
            {
                throw new OperacionGanadaPorOtraException("Otra petición creó esta cotización.", ex);
            }

            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.CotizacionRepetida(peticion.CotizacionId, null));
        }

        if (await GuardarLineasAsync(actor, peticion.CotizacionId, cotizada.Valor, ahora, cancelacion) is { } error)
        {
            return Resultado.Fallo<CotizacionDetalle>(error);
        }

        var guardada = (await origen.CargarAsync(peticion.CotizacionId, bloquear: false, cancelacion))!;
        await registro.BitacoraAsync("ven_cotizacion", guardada.Id, "crear", null, Resumen(guardada), cancelacion);
        await BitacoraDeAutorizacionesAsync(guardada.Id, cotizada.Valor, cancelacion);
        await registro.EventoAsync(actor, EventosDeVentas.CotizacionCreada, CuerpoDeEvento(guardada), cancelacion);
        return Resultado.Correcto(await consulta.ADetalleAsync(guardada, cancelacion));
    }

    // ---------- Editar ----------

    public async Task<Resultado<CotizacionDetalle>> EditarAsync(Guid id, EditarCotizacionPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var actual = await origen.CargarAsync(id, bloquear: true, cancelacion);
        if (actual is null)
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.NoExiste("La cotización"));
        }

        // Todo se decide después de bloquear: el estado, las conversiones y la versión son los de ahora.
        if (peticion.Version is not { } version)
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.DatoInvalido("version", "Es obligatoria: la que se consultó."));
        }

        if (actual.Estado != "abierta")
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.SinTransicion(actual.Estado));
        }

        if (actual.Lineas.Any(l => l.CantidadConvertida > 0))
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.ConConversiones());
        }

        if (version != actual.Version)
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.VersionObsoleta("La cotización"));
        }

        bool Presente(string campo) => peticion.Presentes?.Contains(campo) == true;
        var unidad = Presente("unidadId") ? peticion.UnidadId : actual.UnidadId;
        var observaciones = Presente("observaciones") ? peticion.Observaciones : actual.Observaciones;
        var cambiaContexto = Presente("contextoDeBusqueda");
        var cotizada = await CotizarAsync(id, peticion.ClienteId ?? actual.ClienteId, unidad, peticion.Lineas, peticion.TotalEsperado, observaciones, cambiaContexto ? peticion.ContextoDeBusqueda : null, cancelacion);
        if (!cotizada.EsCorrecto)
        {
            return Resultado.Fallo<CotizacionDetalle>(cotizada.Error!);
        }

        var venta = cotizada.Valor.Venta;
        var contextoNuevo = cambiaContexto ? cotizada.Valor.Contexto : actual.ContextoDeBusqueda;
        var ahora = Utiles.Truncar(reloj.Ahora);
        (string, object?)[] k = [("@k", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)];
        const string Hijas = "(SELECT id FROM ven_cotizacion_linea WHERE cotizacion_id = @k AND empresa_id = @e AND sucursal_id = @s)";
        _ = await sql.EjecutarAsync($"DELETE FROM ven_cotizacion_linea_autorizacion WHERE empresa_id = @e AND linea_id IN {Hijas}", cancelacion, k);
        _ = await sql.EjecutarAsync($"DELETE FROM ven_cotizacion_linea_impuesto WHERE empresa_id = @e AND linea_id IN {Hijas}", cancelacion, k);
        _ = await sql.EjecutarAsync("DELETE FROM ven_cotizacion_linea WHERE cotizacion_id = @k AND empresa_id = @e AND sucursal_id = @s", cancelacion, k);
        _ = await sql.EjecutarAsync(
            "UPDATE ven_cotizacion SET cliente_id = @cli, cliente_nombre = @nombre, unidad_id = @unidad, unidad_identificador = @uident, unidad_descripcion = @udesc, vigente_hasta = @vig, moneda = @moneda, "
            + $"precios_con_impuesto = @con, subtotal = @sub, descuento_total = @desc, impuestos = @imp, total = @total, observaciones = @obs, contexto_tipo = @ctipo, contexto_id = @cid, contexto_texto = @ctexto, {Utiles.AsignacionDeCambio} WHERE id = @k AND empresa_id = @e AND sucursal_id = @s",
            cancelacion,
            Utiles.Origen(actor, ahora).Con(
                ("@cli", venta.Cliente.Id), ("@nombre", venta.Cliente.Nombre), ("@unidad", cotizada.Valor.Unidad?.Id), ("@uident", cotizada.Valor.Unidad?.Identificador),
                ("@udesc", cotizada.Valor.Unidad?.Descripcion), ("@vig", cotizada.Valor.VigenteHasta.ToDateTime(TimeOnly.MinValue)), ("@moneda", venta.Moneda),
                ("@con", venta.PreciosConImpuesto), ("@sub", venta.Totales.Subtotal), ("@desc", venta.Totales.DescuentoTotal), ("@imp", venta.Totales.Impuestos), ("@total", venta.Totales.Total),
                ("@obs", Limpio(observaciones)), ("@ctipo", contextoNuevo?.Tipo), ("@cid", contextoNuevo?.Id), ("@ctexto", contextoNuevo?.Texto), ("@k", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        if (await GuardarLineasAsync(actor, id, cotizada.Valor, ahora, cancelacion) is { } error)
        {
            return Resultado.Fallo<CotizacionDetalle>(error);
        }

        var guardada = (await origen.CargarAsync(id, bloquear: false, cancelacion))!;
        await registro.BitacoraAsync("ven_cotizacion", id, "editar", Resumen(actual), Resumen(guardada), cancelacion);
        await BitacoraDeAutorizacionesAsync(id, cotizada.Valor, cancelacion);
        await registro.EventoAsync(actor, EventosDeVentas.CotizacionActualizada, CuerpoDeEvento(guardada), cancelacion);
        return Resultado.Correcto(await consulta.ADetalleAsync(guardada, cancelacion));
    }

    // ---------- Perder ----------

    public async Task<Resultado<CotizacionDetalle>> PerderAsync(Guid id, PerderCotizacionPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var actual = await origen.CargarAsync(id, bloquear: true, cancelacion);
        if (actual is null)
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.NoExiste("La cotización"));
        }

        if (peticion.Version is not { } version)
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.DatoInvalido("version", "Es obligatoria: la que se consultó."));
        }

        if (actual.Estado is not ("abierta" or "vencida"))
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.SinTransicion(actual.Estado));
        }

        if (version != actual.Version)
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.VersionObsoleta("La cotización"));
        }

        if (peticion.Comentario is { Length: > ComentarioMaximo })
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.DatoInvalido("comentario", $"Admite hasta {ComentarioMaximo} caracteres."));
        }

        if (peticion.MotivoId is not { } motivo || motivo == Guid.Empty || !await motivos.ExisteActivoDeTipoAsync(actor.EmpresaId, motivo, "perdidaCotizacion", cancelacion))
        {
            return Resultado.Fallo<CotizacionDetalle>(ErroresVentas.MotivoRequerido());
        }

        var comentario = Limpio(peticion.Comentario);
        _ = await sql.EjecutarAsync(
            $"UPDATE ven_cotizacion SET estado = 'perdida', perdida_motivo_id = @m, perdida_comentario = @c, {Utiles.AsignacionDeCambio} WHERE id = @k AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@m", motivo), ("@c", comentario), ("@k", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        await registro.BitacoraAsync(
            "ven_cotizacion", id, "perder", new Dictionary<string, object?> { ["estado"] = actual.Estado, ["version"] = actual.Version },
            new Dictionary<string, object?> { ["estado"] = "perdida", ["motivoId"] = motivo, ["comentario"] = comentario, ["version"] = actual.Version + 1 }, cancelacion);
        await registro.EventoAsync(
            actor, EventosDeVentas.CotizacionPerdida,
            new { cotizacionId = id, folio = actual.Folio, clienteId = actual.ClienteId, motivoId = motivo, comentario, estado = "perdida", version = actual.Version + 1 }, cancelacion);
        return Resultado.Correcto((await consulta.ObtenerAsync(id, cancelacion))!);
    }

    // ---------- Convertir: preparación sin efecto ----------

    /// <summary>No cambia la cotización ni crea documento y no pide idempotencia: la cotización cambia solo cuando la venta se confirma (<see cref="CotizacionDeOrigen.AplicarConversionAsync"/>).</summary>
    public async Task<Resultado<ConversionPreparada>> PrepararConversionAsync(Guid id, ConvertirCotizacionPeticion? peticion, CancellationToken cancelacion)
    {
        var cotizacion = await origen.CargarAsync(id, bloquear: false, cancelacion);
        if (cotizacion is null)
        {
            return Resultado.Fallo<ConversionPreparada>(ErroresVentas.NoExiste("La cotización"));
        }

        var pedidas = peticion?.Lineas is { Count: > 0 } dadas
            ? dadas
            : [.. cotizacion.Lineas.Where(l => l.Pendiente > 0).Select(l => new LineaAConvertir(l.Id, l.Pendiente))];
        var solicitadas = pedidas
            .Select(l => new LineaSolicitada(
                identificadores.Nuevo(), cotizacion.Lineas.FirstOrDefault(x => x.Id == l.CotizacionLineaId)?.ConceptoId ?? Guid.Empty, l.Cantidad, null, null, null, false, l.CotizacionLineaId))
            .ToList();
        var resuelta = await origen.ResolverAsync(cotizacion, null, solicitadas, cancelacion);
        if (!resuelta.EsCorrecto)
        {
            return Resultado.Fallo<ConversionPreparada>(resuelta.Error!);
        }

        var preparada = await calculo.PrepararAsync(resuelta.Valor.ClienteId, resuelta.Valor.Lineas, paraConfirmar: false, cancelacion);
        if (!preparada.EsCorrecto)
        {
            return Resultado.Fallo<ConversionPreparada>(preparada.Error!);
        }

        var venta = new VentaPorConfirmar(
            cotizacion.ClienteId, cotizacion.Id, [.. resuelta.Valor.Lineas.Select(l => new LineaPorConfirmar(l.ConceptoId, l.Cantidad, l.CotizacionLineaId!.Value))], cotizacion.UnidadId);
        return Resultado.Correcto(new ConversionPreparada(cotizacion.Id, cotizacion.Folio, cotizacion.VigenteHasta, venta, preparada.Valor.ACalculo(incluirExistencia: true), []));
    }

    // ---------- Lo común de crear y editar ----------

    private async Task<Resultado<Cotizada>> CotizarAsync(
        Guid cotizacionId, Guid? clienteId, Guid? unidadId, IReadOnlyList<LineaDeCotizacionPeticion>? lineas, decimal? totalEsperado, string? observaciones, ContextoDeBusquedaPeticion? contextoPedido,
        CancellationToken cancelacion)
    {
        var errores = new List<DetalleError>();
        if (totalEsperado is not { } esperado || esperado < 0 || Utiles.PasaDe(esperado, 2))
        {
            errores.Add(new DetalleError("totalEsperado", "Es obligatorio: el total que se vio, con dos decimales como máximo."));
        }

        if (observaciones is { Length: > ObservacionesMaximo })
        {
            errores.Add(new DetalleError("observaciones", $"Admite hasta {ObservacionesMaximo} caracteres."));
        }

        if (clienteId is null || clienteId == Guid.Empty)
        {
            errores.Add(new DetalleError("clienteId", "Es obligatorio."));
        }

        if (lineas is null)
        {
            errores.Add(new DetalleError("lineas", "Es obligatorio."));
        }

        var deBusqueda = contextoPedido is null ? null : ValidarContexto(contextoPedido, errores);

        if (errores.Count > 0)
        {
            return Resultado.Fallo<Cotizada>(ErroresVentas.DatosInvalidos(errores));
        }

        if (lineas!.Count == 0)
        {
            return Resultado.Fallo<Cotizada>(ErroresVentas.SinLineas());
        }

        // Sin vigencia configurada no se cotiza: nada se inventa (duda N1).
        var dias = await parametros.ObtenerAsync(ParametroDeVigencia, cancelacion);
        if (!dias.EsCorrecto || !int.TryParse(dias.Valor.Valor, NumberStyles.None, CultureInfo.InvariantCulture, out var vigencia) || vigencia is <= 0 or > 3650)
        {
            return Resultado.Fallo<Cotizada>(ErroresVentas.VigenciaNoConfigurada());
        }

        var solicitadas = lineas.Select(l => new LineaSolicitada(l.LineaId, l.ConceptoId, l.Cantidad, null, l.PrecioManual, l.DescuentoManual, false)).ToList();
        var preparada = await calculo.PrepararAsync(clienteId, solicitadas, paraConfirmar: false, cancelacion, paraCotizar: true);
        if (!preparada.EsCorrecto)
        {
            return Resultado.Fallo<Cotizada>(preparada.Error!);
        }

        var venta = preparada.Valor;
        var sesion = contexto.SesionRequerida;
        if (venta.Cliente.EsPublicoGeneral)
        {
            var permitido = await parametros.ObtenerAsync(ParametroDePublicoGeneral, cancelacion);
            if (!permitido.EsCorrecto || !permitido.Valor.EsVerdadero)
            {
                return Resultado.Fallo<Cotizada>(ErroresVentas.PublicoGeneralNoPermitido());
            }
        }

        // SPEC-VEN-004 §5 y §7 (BR-VEN-014; IT-608): sin unidad, solo si el cliente no la exige (ven.unidad.requerida); con unidad, activa y del cliente a la fecha, con el código que ya
        // usa la pantalla (ven.cotizacion.unidad_no_valida, D1). Se guarda la copia (BR-VEN-007), no la unidad viva.
        ConfirmarVenta.UnidadDeLaVenta? copia = null;
        if (unidadId is { } unidad)
        {
            if (await unidades.ObtenerAsync(sesion.EmpresaId, unidad, cancelacion) is not { Estado: "activa" } resumen
                || await unidades.PropietarioEnAsync(sesion.EmpresaId, unidad, venta.Fecha, cancelacion) != venta.Cliente.Id)
            {
                return Resultado.Fallo<Cotizada>(ErroresVentas.UnidadNoValida());
            }

            copia = new ConfirmarVenta.UnidadDeLaVenta(resumen.Id, resumen.Identificador, resumen.Descripcion);
        }
        else if (!venta.Cliente.EsPublicoGeneral && (await terceros.CondicionesDeClienteAsync(sesion.EmpresaId, venta.Cliente.Id, cancelacion))?.ExigeUnidad == true)
        {
            return Resultado.Fallo<Cotizada>(ErroresVentas.UnidadDelClienteRequerida());
        }

        if (totalEsperado != venta.Totales.Total)
        {
            return Resultado.Fallo<Cotizada>(ErroresVentas.Desactualizado(venta.ACalculo(incluirExistencia: false)));
        }

        // Las autorizaciones del paso 8 de la venta, con el documento ven.cotizacion_linea. Las que trae cada línea (autorizacionIds) se prueban como la raíz de la venta.
        var raices = lineas.SelectMany(l => l.AutorizacionIds ?? []).Distinct().ToList();
        var (autorizadas, error, _) = await confirmacion.ExigirAutorizacionesAsync(cotizacionId, DocumentoDeAutorizacion, venta, raices, hayExcepcionesDeOtros: false, cancelacion);
        if (error is not null)
        {
            return Resultado.Fallo<Cotizada>(error);
        }

        var resoluciones = await autorizaciones.ResolucionesAsync([.. autorizadas.Select(a => a.AutorizacionId).Distinct()], cancelacion);
        if (autorizadas.Any(a => !resoluciones.ContainsKey(a.AutorizacionId)))
        {
            return Resultado.Fallo<Cotizada>(ErroresVentas.AutorizacionNoValida());
        }

        var vigenteHasta = (await origen.HoyAsync(cancelacion)).AddDays(vigencia);
        return Resultado.Correcto(new Cotizada(venta, autorizadas, resoluciones, vigenteHasta, deBusqueda, copia));
    }

    /// <summary>
    /// SPEC-VEN-002 §14.3: los tres datos son obligatorios si el objeto viene. VEN no interpreta el tipo ni el identificador y no los verifica contra ningún módulo (§14.2, regla 1); solo
    /// comprueba su forma. El texto es la copia que se guarda, recortada.
    /// </summary>
    private static ContextoDeBusqueda? ValidarContexto(ContextoDeBusquedaPeticion pedido, List<DetalleError> errores)
    {
        var antes = errores.Count;
        if (pedido.Tipo is not { Length: > 0 and <= TipoDeContextoMaximo } tipo || !char.IsAsciiLetterLower(tipo[0]) || !tipo.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '_'))
        {
            errores.Add(new DetalleError("contextoDeBusqueda.tipo", $"Es obligatorio: hasta {TipoDeContextoMaximo} minúsculas, dígitos, puntos o guiones bajos, empezando con letra."));
        }

        if (!Guid.TryParseExact(pedido.Id, "D", out var id) || id == Guid.Empty)
        {
            errores.Add(new DetalleError("contextoDeBusqueda.id", "Es obligatorio: un identificador distinto de cero."));
        }

        var texto = pedido.Texto?.Trim();
        if (texto is not { Length: > 0 and <= TextoDeContextoMaximo } || texto.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'))
        {
            errores.Add(new DetalleError("contextoDeBusqueda.texto", $"Es obligatorio: de 1 a {TextoDeContextoMaximo} caracteres, sin saltos de línea ni caracteres de control."));
        }

        return errores.Count > antes ? null : new ContextoDeBusqueda(pedido.Tipo!, id, texto!);
    }

    private async Task<ErrorRegla?> GuardarLineasAsync(Actor actor, Guid cotizacionId, Cotizada cotizada, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        _ = ahora;
        var numero = 0;
        try
        {
            foreach (var l in cotizada.Venta.Lineas)
            {
                numero++;
                var i = l.Importes;
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_cotizacion_linea (id, empresa_id, sucursal_id, cotizacion_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, "
                    + "lista_precio_id, precio_lista, precio_manual, precio_aplicado, descuento_tipo, descuento_porcentaje, descuento_monto, descuento_regla_id, base, importe, precio_origen) VALUES "
                    + "(@id, @e, @s, @k, @n, @c, @tipo, @codigo, @desc, @uc, @un, @cant, @lista, @pl, @pm, @pa, @dt, @dp, @dm, @regla, @base, @imp, @porigen)",
                    cancelacion,
                    ("@id", l.Solicitud.LineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@k", cotizacionId), ("@n", numero), ("@c", l.Copia.ConceptoId), ("@tipo", l.Copia.Tipo),
                    ("@codigo", l.Copia.Codigo), ("@desc", l.Copia.Nombre), ("@uc", l.Copia.UnidadClave), ("@un", l.Copia.UnidadNombre), ("@cant", i.Cantidad), ("@lista", l.Copia.Precio.ListaPrecioId),
                    ("@pl", i.PrecioLista), ("@pm", i.PrecioEsManual ? i.PrecioUsado : null), ("@pa", i.PrecioAplicado), ("@dt", i.Descuento.Tipo), ("@dp", i.Descuento.Porcentaje),
                    ("@dm", i.Descuento.Monto), ("@regla", l.ReglaId), ("@base", i.Base), ("@imp", i.Importe), ("@porigen", l.Copia.Precio.Origen));
                for (var n = 0; n < i.Impuestos.Count; n++)
                {
                    var impuesto = i.Impuestos[n];
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO ven_cotizacion_linea_impuesto (id, empresa_id, linea_id, numero, clave, nombre, tasa, monto) VALUES (@id, @e, @l, @n, @clave, @nombre, @tasa, @monto)",
                        cancelacion, ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@l", l.Solicitud.LineaId), ("@n", n + 1), ("@clave", impuesto.Clave), ("@nombre", impuesto.Nombre),
                        ("@tasa", impuesto.Tasa), ("@monto", impuesto.Monto));
                }
            }

            foreach (var a in cotizada.Autorizadas)
            {
                foreach (var l in a.Lineas)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO ven_cotizacion_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id) VALUES (@id, @e, @l, @accion, @x, @aut, @quien)",
                        cancelacion, ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@l", l.Solicitud.LineaId), ("@accion", a.Excepcion.Accion),
                        ("@x", a.Excepcion.Tipo switch { TipoDeExcepcion.Descuento => "descuento", TipoDeExcepcion.Precio => "precio", _ => "margen" }),
                        ("@aut", a.AutorizacionId), ("@quien", cotizada.Resoluciones[a.AutorizacionId].AutorizadorId));
                }
            }
        }
        catch (Exception ex) when (Plataforma.Compartido.Rutas.RespuestasApi.EsLlaveRepetida(ex))
        {
            return ErroresVentas.DatoInvalido("lineas", "Un lineaId ya pertenece a otra cotización.");
        }

        return null;
    }

    /// <summary>Cada autorización usada al cotizar queda en la bitácora de la cotización, con quien la resolvió y sin secretos (BR-CORE-003).</summary>
    private async Task BitacoraDeAutorizacionesAsync(Guid cotizacionId, Cotizada cotizada, CancellationToken cancelacion)
    {
        foreach (var a in cotizada.Autorizadas)
        {
            await registro.BitacoraAsync(
                "ven_cotizacion", cotizacionId, "excepcion_autorizada", null,
                new Dictionary<string, object?> { ["accion"] = a.Excepcion.Accion, ["valor"] = a.Excepcion.Valor, ["lineas"] = a.Lineas.Select(l => l.Solicitud.LineaId).ToList() }, cancelacion, a.AutorizacionId);
        }
    }

    private static Dictionary<string, object?> Resumen(CotizacionGuardada c) => new()
    {
        ["folio"] = c.Folio,
        ["clienteId"] = c.ClienteId,
        ["unidadId"] = c.UnidadId,
        ["vigenteHasta"] = c.VigenteHasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["total"] = c.Total,
        ["contextoDeBusqueda"] = c.ContextoDeBusqueda,
        ["version"] = c.Version,
        ["lineas"] = c.Lineas.Select(l => new { lineaId = l.Id, conceptoId = l.ConceptoId, cantidad = l.Cantidad, precioLista = l.PrecioLista, descuento = l.DescuentoPorcentaje, precioAplicado = l.PrecioAplicado, importe = l.Importe }).ToList(),
    };

    /// <summary>
    /// Cuerpo de <c>ven.cotizacion.creada</c> y <c>.actualizada</c> (SPEC-VEN-002 §5.1, «Eventos publicados»): el conjunto completo de líneas, sin costo. <c>unidadIdentificador</c> y
    /// <c>unidadDescripcion</c> son opcionales, sin subir la versión (SPEC-VEN-004; IT-608).
    /// </summary>
    private static object CuerpoDeEvento(CotizacionGuardada c) => new
    {
        cotizacionId = c.Id,
        folio = c.Folio,
        folioSerie = c.FolioSerie,
        folioNumero = c.FolioNumero,
        estado = c.Estado,
        clienteId = c.ClienteId,
        clienteNombre = c.ClienteNombre,
        unidadId = c.UnidadId,
        unidadIdentificador = c.UnidadIdentificador,
        unidadDescripcion = c.UnidadDescripcion,
        vigenteHasta = c.VigenteHasta,
        moneda = c.Moneda,
        preciosConImpuesto = c.PreciosConImpuesto,
        subtotal = c.Subtotal,
        descuentoTotal = c.DescuentoTotal,
        impuestos = c.Impuestos,
        total = c.Total,
        observaciones = c.Observaciones,
        contextoDeBusqueda = c.ContextoDeBusqueda,
        creadaPor = c.CreadoPor,
        version = c.Version,
        creadoEn = c.CreadoEn,
        lineas = c.Lineas.Select(l => new
        {
            lineaId = l.Id,
            conceptoId = l.ConceptoId,
            tipo = l.Tipo,
            codigo = l.Codigo,
            descripcion = l.Descripcion,
            unidad = new UnidadCopiada(l.UnidadClave, l.UnidadNombre),
            cantidad = l.Cantidad,
            cantidadConvertida = l.CantidadConvertida,
            listaPrecioId = l.ListaPrecioId,
            precioLista = l.PrecioLista,
            origenPrecio = l.PrecioOrigen,
            precioAplicado = l.PrecioAplicado,
            descuento = new DescuentoElegido(l.DescuentoTipo, l.DescuentoPorcentaje, l.DescuentoMonto),
            @base = l.Base,
            impuestos = l.Impuestos,
            importe = l.Importe,
            autorizaciones = l.Autorizaciones.Select(a => new { accion = a.Accion, autorizacionId = a.AutorizacionId, autorizadorId = a.AutorizadorId, heredada = false }).ToList(),
        }).ToList(),
    };

    private static string Huella(CrearCotizacionPeticion c)
    {
        var texto = new StringBuilder();
        _ = texto.Append(CultureInfo.InvariantCulture, $"{c.CotizacionId}|{c.ClienteId}|{c.UnidadId}|{Utiles.Texto(c.TotalEsperado)}|{Limpio(c.Observaciones)}");
        foreach (var l in c.Lineas ?? [])
        {
            _ = texto.Append(CultureInfo.InvariantCulture, $"\n{l.LineaId}|{l.ConceptoId}|{Utiles.Texto(l.Cantidad)}|{Utiles.Texto(l.PrecioManual)}|{Utiles.Texto(l.DescuentoManual)}");
        }

        // El contexto entra en la huella solo cuando viene: las huellas guardadas antes de existir siguen valiendo (SPEC-VEN-002 §14.3).
        if (c.ContextoDeBusqueda is { } deBusqueda)
        {
            var id = Guid.TryParseExact(deBusqueda.Id, "D", out var valido) ? valido.ToString() : deBusqueda.Id;
            _ = texto.Append(CultureInfo.InvariantCulture, $"\ncontextoDeBusqueda|{deBusqueda.Tipo}|{id}|{deBusqueda.Texto?.Trim()}");
        }

        return Utiles.Sha256(texto.ToString());
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La cotización se escribe dentro de la transacción de su ruta (ADR-005).");
        }
    }
}

/// <summary>
/// La tarea diaria de vencimiento (SPEC-VEN-002 §5.1): pasa a <c>vencida</c> toda cotización abierta cuya fecha ya pasó, cada una en su propia transacción y en lotes, con su evento.
/// Corre sin sesión. Repetirla no cambia nada. Lo que decide la vigencia al convertir es la fecha local, no esta tarea.
/// </summary>
public sealed class VencerCotizaciones(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, RegistroDeVentas registro, IZonaDeLaSucursal zonas)
{
    public const string Tarea = "ven.cotizaciones.vencer";
    private const int Lote = 200;

    /// <summary>
    /// Vence cada cotización al terminar su vigencia en el día local de SU sucursal (la zona de CORE, sin sesión): primero se buscan las sucursales con candidatas (vigencia anterior
    /// al día UTC de mañana, que cubre cualquier zona hasta UTC+14) y después cada sucursal vence con su propio corte. Sin margen (decisión 2 del coordinador).
    /// </summary>
    public async Task<int> EjecutarAsync(CancellationToken cancelacion)
    {
        var ahora = Utiles.Truncar(reloj.Ahora);
        var preCorte = DateOnly.FromDateTime(ahora.UtcDateTime).AddDays(1);
        var sucursales = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT DISTINCT empresa_id, sucursal_id FROM ven_cotizacion WHERE estado = 'abierta' AND vigente_hasta < @corte",
                l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct, ("@corte", preCorte.ToDateTime(TimeOnly.MinValue)))),
            cancelacion)).Valor;
        var total = 0;
        foreach (var (empresaId, sucursalId) in sucursales)
        {
            var corte = await zonas.FechaLocalDeSucursalAsync(empresaId, sucursalId, ahora, cancelacion);
            total += await VencerDeLaSucursalAsync(empresaId, sucursalId, corte, cancelacion);
        }

        return total;
    }

    private async Task<int> VencerDeLaSucursalAsync(Guid empresaId, Guid sucursalId, DateOnly corte, CancellationToken cancelacion)
    {
        var total = 0;
        while (true)
        {
            var lote = (await operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await sql.ListarAsync(
                    "SELECT id FROM ven_cotizacion WHERE estado = 'abierta' AND empresa_id = @e AND sucursal_id = @s AND vigente_hasta < @corte ORDER BY vigente_hasta, id LIMIT " + Lote,
                    l => l.GetGuid(0), ct, ("@e", empresaId), ("@s", sucursalId), ("@corte", corte.ToDateTime(TimeOnly.MinValue)))),
                cancelacion)).Valor;
            var vencidas = 0;
            foreach (var id in lote)
            {
                var r = await operacion.EjecutarAsync(async ct => Resultado.Correcto(await VencerUnaAsync(id, empresaId, sucursalId, corte, ct)), cancelacion);
                vencidas += r.Valor;
            }

            total += vencidas;
            if (vencidas == 0 || lote.Count < Lote)
            {
                return total;
            }
        }
    }

    private async Task<int> VencerUnaAsync(Guid id, Guid empresa, Guid sucursal, DateOnly corte, CancellationToken cancelacion)
    {
        // Se bloquea la fila y se decide después: si una venta, una edición o una pérdida llegó antes, esta ya no aplica.
        var filas = await sql.ListarAsync(
            "SELECT folio, cliente_id, vigente_hasta, version FROM ven_cotizacion WHERE id = @i AND empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' AND vigente_hasta < @corte FOR UPDATE",
            l => (Folio: l.GetString(0), Cliente: l.GetGuid(1), Vigente: DateOnly.FromDateTime(l.GetDateTime(2)), Version: l.GetInt32(3)), cancelacion,
            ("@i", id), ("@e", empresa), ("@s", sucursal), ("@corte", corte.ToDateTime(TimeOnly.MinValue)));
        if (filas.Count == 0)
        {
            return 0;
        }

        var c = filas[0];

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            "UPDATE ven_cotizacion SET estado = 'vencida', actualizado_en = @ahora, actualizado_por = NULL, version = version + 1 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, ("@ahora", ahora), ("@i", id), ("@e", empresa), ("@s", sucursal));
        await EscritorDeBitacora.EscribirAsync(
            operacion, "ven_cotizacion", id, "vencer", EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = "abierta", ["version"] = c.Version }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = "vencida", ["version"] = c.Version + 1 }), null, null, null, cancelacion, empresa, sucursal, ahora);
        await registro.EventoAsync(
            new Actor(empresa, sucursal, Guid.Empty, null), EventosDeVentas.CotizacionVencida,
            new { cotizacionId = id, folio = c.Folio, clienteId = c.Cliente, vigenteHasta = c.Vigente, estado = "vencida", version = c.Version + 1 }, cancelacion);
        return 1;
    }
}
