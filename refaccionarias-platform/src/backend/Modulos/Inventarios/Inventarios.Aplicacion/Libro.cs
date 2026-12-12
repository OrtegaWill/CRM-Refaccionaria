using System.Data.Common;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Un movimiento por registrar en el libro. El signo no viaja: lo da <see cref="Sentido"/>. Una salida sin disponible pide la excepción de existencia
/// negativa salvo que <see cref="PermiteNegativo"/> sea falso (traspaso, compensación y consumo de reserva por existencia).
/// </summary>
public sealed class SolicitudDeMovimiento
{
    public required OrigenDocumento Origen { get; init; }

    public required string Tipo { get; init; }

    public required int Sentido { get; init; }

    public required Guid ConceptoId { get; init; }

    public required Guid AlmacenId { get; init; }

    public required decimal Cantidad { get; init; }

    /// <summary>Costo de la entrada (obligatorio en una entrada); en una salida se ignora: sale al promedio vigente.</summary>
    public decimal? CostoUnitario { get; init; }

    /// <summary>Autorización de existencia negativa con que se reenvía la operación.</summary>
    public Guid? AutorizacionId { get; init; }

    /// <summary>
    /// Lo que respalda la autorización de existencia negativa cuando el origen no se repite entre reenvíos (movimiento manual). Nulo, se arma con el origen, el tipo,
    /// el producto y el almacén.
    /// </summary>
    public Guid? DocumentoDeNegativo { get; init; }

    /// <summary>Autorización ya consumida por quien llama (por ejemplo la del ajuste); se guarda en el movimiento.</summary>
    public Guid? AutorizacionConsumidaId { get; init; }

    public Guid? CompensaAId { get; init; }

    /// <summary>La reserva que este movimiento consume (BR-INV-009, H-37). Repetir el origen con otra reserva, o sin ella, es otra operación.</summary>
    public Guid? ReservaId { get; init; }

    /// <summary>
    /// Cómo queda la reserva tras este consumo (lo consumido acumulado, su estado y su versión). Viaja en el evento del movimiento, que es el hecho que cambia la fila de la reserva
    /// (SPEC-SYN-002 §7.3, IT-522): un consumo parcial no cambia el estado y no publica <c>inv.reserva.consumida</c>.
    /// </summary>
    public (decimal Consumida, string Estado, int Version)? ReservaTrasConsumo { get; set; }

    public Guid? MotivoId { get; init; }

    public string? Observaciones { get; init; }

    public bool PermiteNegativo { get; init; } = true;

    /// <summary>Valida la existencia y no el disponible: lo reservado ya es de quien consume (SPEC-INV-001 §5.1).</summary>
    public bool ValidaExistencia { get; init; }

    /// <summary>Lo que este movimiento libera de <c>reservado</c> en el saldo (consumo de una reserva).</summary>
    public decimal LiberaReservado { get; init; }

    /// <summary>Código del error cuando no hay disponible y no se ofrece autorización; por omisión <c>BR-INV-006</c>.</summary>
    public Func<decimal, ErrorRegla>? ErrorSinDisponible { get; init; }
}

/// <summary>Un movimiento ya aplicado y el costo promedio de la sucursal que quedó.</summary>
public sealed record MovimientoAplicado(ResultadoMovimiento Resultado, decimal CostoPromedioResultante, Guid? NegativoId);

/// <summary>El saldo de un producto en un almacén, leído con su fila bloqueada. Los cambios se guardan al final de la unidad.</summary>
public sealed class SaldoEnMemoria(Guid id, Guid conceptoId, Guid almacenId, decimal existencia, decimal reservado, decimal enTransito, Guid? ultimoMovimientoId)
{
    public Guid Id { get; } = id;

    public Guid ConceptoId { get; } = conceptoId;

    public Guid AlmacenId { get; } = almacenId;

    public decimal Existencia { get; set; } = existencia;

    public decimal Reservado { get; set; } = reservado;

    public decimal EnTransito { get; set; } = enTransito;

    public Guid? UltimoMovimientoId { get; set; } = ultimoMovimientoId;

    public decimal Disponible => Saldos.Disponible(Existencia, Reservado);

    public bool Sucio { get; set; }
}

/// <summary>
/// El libro de movimientos y el saldo (SPEC-INV-001 §7). Crea una unidad de trabajo por operación: bloquea, aplica y guarda dentro de la transacción de
/// quien la llama (INV nunca abre una propia). Todo usa el reloj del sistema.
/// </summary>
public sealed class LibroDeMovimientos(
    ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, RegistroDeCambios registro, IConceptos conceptos, IParametros parametros, IAutorizaciones autorizaciones)
{
    public UnidadDeLibro Nueva(Actor actor) => new(actor, sql, reloj, identificadores, registro, conceptos, parametros, autorizaciones);
}

/// <summary>
/// Una operación sobre el libro. Orden de bloqueo (SC-013, modelo-fisico §7): primero <c>inv_costo</c> y después <c>inv_saldo</c>, siempre por identificador,
/// de modo que dos operaciones sobre varios productos en orden cruzado nunca se bloquean entre sí. El costo promedio es por producto y sucursal y se calcula
/// con la existencia de todos los almacenes de la sucursal.
/// </summary>
public sealed class UnidadDeLibro(
    Actor actor, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, RegistroDeCambios registro, IConceptos conceptos, IParametros parametros, IAutorizaciones autorizaciones)
{
    private readonly Dictionary<Guid, ConceptoResumen> _conceptos = [];
    private readonly Dictionary<Guid, decimal?> _costos = [];
    private readonly HashSet<Guid> _costosSucios = [];
    private readonly Dictionary<Guid, decimal> _existenciaDeLaSucursal = [];
    private readonly Dictionary<(Guid, Guid), SaldoEnMemoria> _saldos = [];
    private readonly HashSet<Guid> _noVendibles = [];

    public Actor Actor => actor;

    /// <summary>El almacén es no vendible (ya bloqueado en esta unidad).</summary>
    public bool EsNoVendible(Guid almacenId) => _noVendibles.Contains(almacenId);

    public SaldoEnMemoria Saldo(Guid conceptoId, Guid almacenId) =>
        _saldos.TryGetValue((conceptoId, almacenId), out var s) ? s : throw new InvalidOperationException("El saldo no está bloqueado en esta unidad.");

    public decimal? CostoVigente(Guid conceptoId) => _costos.GetValueOrDefault(conceptoId);

    public ConceptoResumen Concepto(Guid conceptoId) => _conceptos[conceptoId];

    /// <summary>Productos que quien llama ya leyó de CAT: no se vuelven a pedir uno por uno al bloquear (una apertura trae miles).</summary>
    public void Precargar(IEnumerable<ConceptoResumen> resumenes)
    {
        ArgumentNullException.ThrowIfNull(resumenes);
        foreach (var r in resumenes)
        {
            _conceptos[r.Id] = r;
        }
    }

    /// <summary>
    /// Valida los productos y almacenes y bloquea, en orden, el costo de cada producto (si <paramref name="conCosto"/>) y después el saldo de cada par. Un producto
    /// inexistente o de otra empresa es <c>core.no_existe</c>; uno que no maneja existencias, <c>BR-CAT-005</c>; un almacén de otra sucursal o inactivo, <c>core.no_existe</c>.
    /// </summary>
    public async Task<Resultado> BloquearAsync(IEnumerable<(Guid ConceptoId, Guid AlmacenId)> claves, bool conCosto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(claves);
        var pares = claves.Distinct().OrderBy(p => p.ConceptoId, Comparer<Guid>.Create(Utiles.Comparar)).ThenBy(p => p.AlmacenId, Comparer<Guid>.Create(Utiles.Comparar)).ToList();
        if (pares.Count == 0)
        {
            return Resultado.Correcto();
        }

        var productos = pares.Select(p => p.ConceptoId).Distinct().ToList();
        foreach (var id in productos.Where(i => !_conceptos.ContainsKey(i)))
        {
            var concepto = await conceptos.ObtenerAsync(actor.EmpresaId, id, cancelacion);
            if (concepto is null)
            {
                return Resultado.Fallo(ErroresInventarios.NoExiste());
            }

            if (!concepto.ManejaExistencias)
            {
                return Resultado.Fallo(ErroresInventarios.SinExistencias());
            }

            _conceptos[id] = concepto;
        }

        var almacenes = pares.Select(p => p.AlmacenId).Distinct().ToList();
        var validos = await sql.ListarAsync(
            "SELECT id, tipo FROM inv_almacen WHERE empresa_id = @e AND sucursal_id = @s AND activo = 1 AND id IN (" + Parametros("@a", almacenes.Count) + ") FOR SHARE",
            l => (Id: l.GetGuid(0), Tipo: l.GetString(1)),
            cancelacion,
            [("@e", actor.EmpresaId), ("@s", actor.SucursalId), .. almacenes.Select((a, i) => ("@a" + i, (object?)a))]);
        if (validos.Count != almacenes.Count)
        {
            return Resultado.Fallo(ErroresInventarios.NoExiste());
        }

        foreach (var (idAlmacen, tipoDeAlmacen) in validos.Where(v => v.Tipo == "no_vendible"))
        {
            _ = _noVendibles.Add(idAlmacen);
            _ = tipoDeAlmacen;
        }

        if (conCosto)
        {
            foreach (var producto in productos.Where(p => !_costos.ContainsKey(p)))
            {
                _costos[producto] = await BloquearCostoAsync(producto, cancelacion);
            }
        }

        foreach (var par in pares.Where(p => !_saldos.ContainsKey(p)))
        {
            _saldos[par] = await BloquearSaldoAsync(par.ConceptoId, par.AlmacenId, cancelacion);
        }

        if (conCosto)
        {
            foreach (var producto in productos.Where(p => !_existenciaDeLaSucursal.ContainsKey(p)))
            {
                var suma = await sql.EscalarAsync(
                    "SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c", cancelacion,
                    ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", producto));
                _existenciaDeLaSucursal[producto] = Convert.ToDecimal(suma, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        return Resultado.Correcto();
    }

    private static string Parametros(string prefijo, int cuantos) => string.Join(", ", Enumerable.Range(0, cuantos).Select(i => prefijo + i));

    private async Task<decimal?> BloquearCostoAsync(Guid conceptoId, CancellationToken cancelacion)
    {
        const string Seleccion = "SELECT costo_promedio FROM inv_costo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c FOR UPDATE";
        (string, object?)[] p = [("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", conceptoId)];
        var filas = await sql.ListarAsync(Seleccion, l => Lectura.DecimalONulo(l, 0), cancelacion, p);
        if (filas.Count == 0)
        {
            // La fila se crea con una inserción que no choca si otra operación la creó a la vez, y se vuelve a leer bloqueada.
            _ = await sql.EjecutarAsync(
                "INSERT INTO inv_costo (id, empresa_id, sucursal_id, concepto_id, costo_promedio, actualizado_en, version) VALUES (@id, @e, @s, @c, NULL, @ahora, 1) "
                + "ON DUPLICATE KEY UPDATE version = version",
                cancelacion, ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", conceptoId), ("@ahora", Utiles.Truncar(reloj.Ahora)));
            filas = await sql.ListarAsync(Seleccion, l => Lectura.DecimalONulo(l, 0), cancelacion, p);
        }

        return filas[0];
    }

    private async Task<SaldoEnMemoria> BloquearSaldoAsync(Guid conceptoId, Guid almacenId, CancellationToken cancelacion)
    {
        const string Seleccion =
            "SELECT id, existencia, reservado, en_transito, ultimo_movimiento_id FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a FOR UPDATE";
        (string, object?)[] p = [("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", conceptoId), ("@a", almacenId)];
        SaldoEnMemoria Mapa(DbDataReader l) => new(l.GetGuid(0), conceptoId, almacenId, l.GetDecimal(1), l.GetDecimal(2), l.GetDecimal(3), Lectura.GuidONulo(l, 4));
        var filas = await sql.ListarAsync(Seleccion, Mapa, cancelacion, p);
        if (filas.Count == 0)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en, version) "
                + "VALUES (@id, @e, @s, @c, @a, 0, 0, 0, @ahora, 1) ON DUPLICATE KEY UPDATE version = version",
                cancelacion, ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", conceptoId), ("@a", almacenId), ("@ahora", Utiles.Truncar(reloj.Ahora)));
            filas = await sql.ListarAsync(Seleccion, Mapa, cancelacion, p);
        }

        return filas[0];
    }

    /// <summary>El movimiento que esa línea de origen ya produjo con ese tipo, si lo hay (BR-INV-009).</summary>
    public async Task<Resultado<MovimientoAplicado>?> BuscarRegistradoAsync(SolicitudDeMovimiento solicitud, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        return await BuscarExistenteAsync(solicitud.Origen, solicitud.Tipo, cancelacion) is { } e ? Existe(e, solicitud) : null;
    }

    private sealed record Existente(Guid Id, Guid ConceptoId, Guid AlmacenId, decimal Cantidad, int Sentido, decimal CostoUnitario, decimal ExistenciaResultante, decimal CostoPromedioResultante, Guid? CompensaAId, Guid? ReservaId);

    private Task<Existente?> BuscarExistenteAsync(OrigenDocumento origen, string tipo, CancellationToken cancelacion) =>
        sql.PrimeroAsync(
            "SELECT id, concepto_id, almacen_id, cantidad, sentido, costo_unitario, existencia_resultante, costo_promedio_resultante, compensa_a_id, reserva_id FROM inv_movimiento "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND origen_tipo = @ot AND origen_id = @oi AND origen_linea_id = @ol AND tipo = @t",
            l => new Existente(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetDecimal(3), l.GetInt32(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDecimal(7), Lectura.GuidONulo(l, 8), Lectura.GuidONulo(l, 9)),
            cancelacion,
            ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@ot", origen.Tipo), ("@oi", origen.DocumentoId), ("@ol", origen.LineaId), ("@t", tipo));

    /// <summary>
    /// Aplica un movimiento con sus saldos ya bloqueados (§7): idempotencia por origen, disponible, costo, inserción, saldo y evento. Una salida sin disponible lanza
    /// <see cref="RequiereAutorizacionException"/> cuando el parámetro de existencia negativa está encendido y no hay autorización válida.
    /// </summary>
    public async Task<Resultado<MovimientoAplicado>> AplicarAsync(SolicitudDeMovimiento solicitud, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        var saldo = Saldo(solicitud.ConceptoId, solicitud.AlmacenId);
        var costoPrevio = _costos.GetValueOrDefault(solicitud.ConceptoId);

        // Paso 2: la línea de origen ya produjo este movimiento.
        var existente = await BuscarExistenteAsync(solicitud.Origen, solicitud.Tipo, cancelacion);
        if (existente is not null)
        {
            return Existe(existente, solicitud);
        }

        // Defensa de INV: lo que se vende o se consume en una orden no sale de un almacén no vendible. Ajuste, merma, traspaso y devolución a proveedor sí.
        if (_noVendibles.Contains(solicitud.AlmacenId) && solicitud.Tipo is TiposDeMovimiento.SalidaVenta or TiposDeMovimiento.SalidaConsumoOrden)
        {
            return Resultado.Fallo<MovimientoAplicado>(ErroresInventarios.AlmacenNoVendible());
        }

        Guid? autorizacionDeNegativo = null;
        decimal faltante = 0;
        if (solicitud.Sentido < 0)
        {
            var disponible = solicitud.ValidaExistencia ? saldo.Existencia : saldo.Disponible;
            faltante = Saldos.Faltante(solicitud.Cantidad, disponible);
            if (faltante > 0)
            {
                var rechazo = await ExcepcionDeNegativoAsync(solicitud, disponible, faltante, cancelacion);
                if (rechazo.Error is not null)
                {
                    return Resultado.Fallo<MovimientoAplicado>(rechazo.Error);
                }

                autorizacionDeNegativo = rechazo.Autorizacion;
            }
        }

        // Paso 4: costo unitario y existencia resultante.
        decimal costoDelMovimiento;
        decimal promedioResultante;
        var existenciaPrevia = _existenciaDeLaSucursal.TryGetValue(solicitud.ConceptoId, out var previa) ? previa : 0m;
        if (solicitud.Sentido > 0)
        {
            costoDelMovimiento = solicitud.CostoUnitario ?? throw new InvalidOperationException("Una entrada sin costo no llega al libro.");
            promedioResultante = CostoPromedio.DespuesDeEntrada(existenciaPrevia, costoPrevio, solicitud.Cantidad, costoDelMovimiento);
            _costos[solicitud.ConceptoId] = promedioResultante;
            _ = _costosSucios.Add(solicitud.ConceptoId);
        }
        else
        {
            // Sin costo conocido (una salida autorizada antes de toda entrada) la salida se anota en cero: no se inventa un costo.
            costoDelMovimiento = costoPrevio ?? 0m;
            promedioResultante = costoDelMovimiento;
        }

        var cantidadConSigno = solicitud.Sentido * solicitud.Cantidad;
        var existenciaResultante = saldo.Existencia + cantidadConSigno;
        var disponibleAntes = saldo.Disponible;
        var id = identificadores.Nuevo();
        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, "
                + "compensa_a_id, reserva_id, existencia_resultante, costo_promedio_resultante, autorizacion_id, motivo_id, observaciones, creado_en, creado_por, dispositivo_id) "
                + "VALUES (@id, @e, @s, @c, @a, @t, @sen, @q, @costo, @ot, @oi, @ol, @comp, @res, @exr, @cpr, @aut, @mot, @obs, @ahora, @u, @dsp)",
                cancelacion,
                ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", solicitud.ConceptoId), ("@a", solicitud.AlmacenId), ("@t", solicitud.Tipo),
                ("@sen", solicitud.Sentido), ("@q", solicitud.Cantidad), ("@costo", costoDelMovimiento), ("@ot", solicitud.Origen.Tipo), ("@oi", solicitud.Origen.DocumentoId),
                ("@ol", solicitud.Origen.LineaId), ("@comp", solicitud.CompensaAId), ("@res", solicitud.ReservaId), ("@exr", existenciaResultante), ("@cpr", promedioResultante),
                ("@aut", autorizacionDeNegativo ?? solicitud.AutorizacionConsumidaId), ("@mot", solicitud.MotivoId), ("@obs", solicitud.Observaciones),
                ("@ahora", ahora), ("@u", actor.UsuarioId), ("@dsp", actor.DispositivoId));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otra operación produjo esa línea de origen a la vez, con otro producto o almacén (con el mismo ya las habría serializado el saldo).
            return Existe(await BuscarExistenteAsync(solicitud.Origen, solicitud.Tipo, cancelacion) ?? throw new InvalidOperationException("La llave de origen chocó y no hay movimiento.", ex), solicitud);
        }

        // Paso 5: el saldo.
        saldo.Existencia = existenciaResultante;
        saldo.Reservado -= solicitud.LiberaReservado;
        saldo.UltimoMovimientoId = id;
        saldo.Sucio = true;
        _existenciaDeLaSucursal[solicitud.ConceptoId] = existenciaPrevia + cantidadConSigno;

        Guid? negativoId = null;
        if (faltante > 0)
        {
            negativoId = identificadores.Nuevo();
            _ = await sql.EjecutarAsync(
                "INSERT INTO inv_negativo_pendiente (id, empresa_id, sucursal_id, concepto_id, almacen_id, cantidad, cantidad_regularizada, movimiento_id, autorizacion_id, estado, creado_en, creado_por, version) "
                + "VALUES (@id, @e, @s, @c, @a, @q, 0, @m, @aut, 'pendiente', @ahora, @u, 1)",
                cancelacion, ("@id", negativoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", solicitud.ConceptoId), ("@a", solicitud.AlmacenId), ("@q", faltante),
                ("@m", id), ("@aut", autorizacionDeNegativo), ("@ahora", ahora), ("@u", actor.UsuarioId));
            await registro.BitacoraAsync(
                "inv_negativo_pendiente", negativoId.Value, "autorizar_negativo", null,
                new Dictionary<string, object?> { ["conceptoId"] = solicitud.ConceptoId, ["almacenId"] = solicitud.AlmacenId, ["cantidad"] = faltante, ["movimientoId"] = id }, cancelacion, autorizacionDeNegativo);
        }

        IReadOnlyList<object> regularizados = solicitud.Sentido > 0 ? await RegularizarNegativosAsync(solicitud, ahora, cancelacion) : [];

        await registro.EventoAsync(
            actor, EventosDeInventarios.MovimientoRegistrado,
            new
            {
                movimientoId = id,
                conceptoId = solicitud.ConceptoId,
                almacenId = solicitud.AlmacenId,
                tipo = Nombres.Camel(solicitud.Tipo),
                sentido = solicitud.Sentido,
                cantidad = Utiles.Cuatro(solicitud.Cantidad),
                costoUnitario = Utiles.Cuatro(costoDelMovimiento),
                existenciaResultante = Utiles.Cuatro(existenciaResultante),
                costoPromedioResultante = Utiles.Cuatro(promedioResultante),
                origen = new { tipo = solicitud.Origen.Tipo, documentoId = solicitud.Origen.DocumentoId, lineaId = solicitud.Origen.LineaId },
                compensaAId = solicitud.CompensaAId,
                reservaId = solicitud.ReservaId,
                reservaTrasConsumo = solicitud.ReservaTrasConsumo is { } tras ? new { cantidadConsumida = Utiles.Cuatro(tras.Consumida), estado = tras.Estado, version = tras.Version } : null,
                autorizacionId = autorizacionDeNegativo ?? solicitud.AutorizacionConsumidaId,
                motivoId = solicitud.MotivoId,
                observaciones = solicitud.Observaciones,
                creadoEn = ahora,

                // SPEC-SYN-002 §7.3 (IT-522): las filas de inv_negativo_pendiente que este hecho insertó o cambió.
                negativoPendiente = negativoId is null
                    ? null
                    : new { negativoId, cantidad = Utiles.Cuatro(faltante), autorizacionId = autorizacionDeNegativo, estado = "pendiente", creadoEn = ahora, version = 1 },
                negativosRegularizados = regularizados,
            },
            cancelacion);

        if (solicitud.Sentido < 0)
        {
            await AvisarSiBajaDelMinimoAsync(solicitud, disponibleAntes, saldo.Disponible, existenciaResultante, cancelacion);
        }

        return Resultado.Correcto(new MovimientoAplicado(
            new ResultadoMovimiento(id, solicitud.Tipo, solicitud.Sentido, solicitud.Cantidad, costoDelMovimiento, existenciaResultante, false, promedioResultante), promedioResultante, negativoId));
    }

    private static Resultado<MovimientoAplicado> Existe(Existente e, SolicitudDeMovimiento s) =>
        e.ConceptoId == s.ConceptoId && e.AlmacenId == s.AlmacenId && e.Cantidad == s.Cantidad && e.Sentido == s.Sentido && e.CompensaAId == s.CompensaAId && e.ReservaId == s.ReservaId
            && (s.Sentido < 0 || s.CostoUnitario is null || e.CostoUnitario == s.CostoUnitario)
            ? Resultado.Correcto(new MovimientoAplicado(
                new ResultadoMovimiento(e.Id, s.Tipo, e.Sentido, e.Cantidad, e.CostoUnitario, e.ExistenciaResultante, true, e.CostoPromedioResultante), e.CostoPromedioResultante, null))
            : Resultado.Fallo<MovimientoAplicado>(ErroresInventarios.OrigenConDatosDistintos());

    private async Task<(ErrorRegla? Error, Guid? Autorizacion)> ExcepcionDeNegativoAsync(SolicitudDeMovimiento s, decimal disponible, decimal faltante, CancellationToken cancelacion)
    {
        ErrorRegla Sin() => s.ErrorSinDisponible?.Invoke(disponible) ?? ErroresInventarios.SinDisponible(disponible);
        if (!s.PermiteNegativo)
        {
            return (Sin(), null);
        }

        var parametro = await parametros.ObtenerAsync(ParametrosDeInventarios.NegativoPermitido, actor.SucursalId, cancelacion);
        if (!parametro.EsCorrecto || !parametro.Valor.EsVerdadero)
        {
            // Apagado: 422 y no se ofrece autorización (AC-INV-06).
            return (Sin(), null);
        }

        var documento = s.DocumentoDeNegativo ?? Utiles.IdentificadorDe($"{s.Origen.Tipo}|{s.Origen.DocumentoId}|{s.Origen.LineaId}|{s.Tipo}|{s.ConceptoId}|{s.AlmacenId}");
        var detalles = await DetallesDeAutorizacion.ArmarAsync(
            conceptos, actor.EmpresaId,
            [
                new DetalleDeAutorizacion("Almacén", await DetallesDeAutorizacion.NombreDeAlmacenAsync(sql, actor.EmpresaId, actor.SucursalId, s.AlmacenId, cancelacion)),
                new DetalleDeAutorizacion("Piezas disponibles", Utiles.Texto(disponible)),
            ],
            [(s.ConceptoId, s.Cantidad)], false, cancelacion);
        var autorizado = await autorizaciones.ExigirAsync(
            new PeticionDeAutorizacion(
                PermisosDeInventarios.NegativoAutorizar, "inv.salida_sin_disponible", documento, faltante, UnidadDeValor.Cantidad, 0m, true, s.AutorizacionId, null,
                "Salida sin existencia disponible", detalles), cancelacion);
        return autorizado.EsCorrecto ? (null, autorizado.Valor) : (autorizado.Error, null);
    }

    /// <summary>Una entrada cubre, de la más antigua a la más nueva, los negativos pendientes del producto en ese almacén (BR-INV-006).</summary>
    private async Task<IReadOnlyList<object>> RegularizarNegativosAsync(SolicitudDeMovimiento s, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var cambiados = new List<object>();
        var pendientes = await sql.ListarAsync(
            "SELECT id, cantidad, cantidad_regularizada, version FROM inv_negativo_pendiente WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a AND estado = 'pendiente' "
            + "ORDER BY creado_en, id FOR UPDATE",
            l => (Id: l.GetGuid(0), Cantidad: l.GetDecimal(1), Regularizada: l.GetDecimal(2), Version: l.GetInt32(3)),
            cancelacion,
            ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", s.ConceptoId), ("@a", s.AlmacenId));
        var cubre = s.Cantidad;
        foreach (var (id, cantidad, regularizada, version) in pendientes)
        {
            if (cubre <= 0)
            {
                break;
            }

            var toma = Math.Min(cantidad - regularizada, cubre);
            cubre -= toma;
            var completo = regularizada + toma >= cantidad;
            _ = await sql.EjecutarAsync(
                "UPDATE inv_negativo_pendiente SET cantidad_regularizada = @r, estado = @est, regularizado_en = @en, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                cancelacion, ("@r", regularizada + toma), ("@est", completo ? "regularizado" : "pendiente"), ("@en", completo ? ahora : null), ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            cambiados.Add(new
            {
                negativoId = id,
                cantidadRegularizada = Utiles.Cuatro(regularizada + toma),
                estado = completo ? "regularizado" : "pendiente",
                regularizadoEn = completo ? ahora : (DateTimeOffset?)null,
                version = version + 1,
            });
        }

        return cambiados;
    }

    private async Task AvisarSiBajaDelMinimoAsync(SolicitudDeMovimiento s, decimal disponibleAntes, decimal disponibleDespues, decimal existencia, CancellationToken cancelacion)
    {
        var minimo = await sql.EscalarAsync(
            "SELECT minimo FROM inv_producto_almacen WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a",
            cancelacion, ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", s.ConceptoId), ("@a", s.AlmacenId));
        if (minimo is decimal m && disponibleAntes > m && disponibleDespues <= m)
        {
            await registro.EventoAsync(
                actor, EventosDeInventarios.SaldoBajoMinimo,
                new { conceptoId = s.ConceptoId, almacenId = s.AlmacenId, minimo = m, disponible = disponibleDespues, existencia }, cancelacion);
        }
    }

    /// <summary>Guarda los saldos y los costos que cambiaron. Va al final de la operación, con todo bloqueado.</summary>
    public async Task GuardarAsync(CancellationToken cancelacion)
    {
        var ahora = Utiles.Truncar(reloj.Ahora);
        foreach (var s in _saldos.Values.Where(s => s.Sucio))
        {
            _ = await sql.EjecutarAsync(
                "UPDATE inv_saldo SET existencia = @x, reservado = @r, en_transito = @t, ultimo_movimiento_id = @m, actualizado_en = @ahora, version = version + 1 "
                + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                cancelacion, ("@x", s.Existencia), ("@r", s.Reservado), ("@t", s.EnTransito), ("@m", s.UltimoMovimientoId), ("@ahora", ahora), ("@id", s.Id),
                ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            s.Sucio = false;
        }

        foreach (var concepto in _costosSucios)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE inv_costo SET costo_promedio = @c, actualizado_en = @ahora, version = version + 1 WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @p",
                cancelacion, ("@c", _costos[concepto]), ("@ahora", ahora), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@p", concepto));
        }

        _costosSucios.Clear();
    }
}

/// <summary>Códigos de los parámetros que lee INV.</summary>
public static class ParametrosDeInventarios
{
    /// <summary>Lógico, nivel sucursal, apagado por omisión (DEC-122 punto 8).</summary>
    public const string NegativoPermitido = "inv.negativo_permitido";
}
