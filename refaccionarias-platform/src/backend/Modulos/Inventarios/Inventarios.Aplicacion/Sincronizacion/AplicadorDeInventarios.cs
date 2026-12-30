using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen los eventos de INV (SPEC-SYN-002 §7.2 y §6; IT-507). El central copia, no recalcula: las filas salen del evento y la secuencia de
/// cada movimiento la asigna el central al aplicarlo en orden. Corre en la transacción que abre SYN; no abre otra ni publica eventos.
/// <para><b>Idempotente.</b> Un movimiento ya escrito no se repite ni toca el saldo, y nunca se edita ni se borra (BR-INV-001, BR-INV-009); un documento o maestro solo avanza
/// de versión; lo reservado y el tránsito se vuelven a sumar de su origen (BR-INV-002).</para>
/// <para>En los traspasos y solicitudes entre sucursales escribe las dos copias que el central guarda: la de quien publicó y, con los mismos casos de uso de la sucursal
/// receptora (SPEC-INV-003 §5.2), la de la otra. <c>inv.saldo.bajo_minimo</c> es aviso: no hay fila que copiar. <c>inv.existencia.publicada</c> tampoco tiene fila: registra un cambio
/// para cada otra sucursal (<see cref="CambioDeExistenciaEnRed"/>, IT-617). El envío, la recepción y el cierre entre sucursales y las solicitudes de red, ya escritas las copias,
/// registran un cambio para la otra sucursal (<see cref="CambiosDeTraspasosEnRed"/>, IT-686).</para>
/// Orden de bloqueos: el del libro (<c>inv_costo</c> y después <c>inv_saldo</c>); en un documento, su fila y luego sus líneas.
/// </summary>
public sealed class AplicadorDeEventosDeInventarios(
    ComandosSql sql, IConceptos conceptos, IGeneradorIdentificador identificadores, AplicarSolicitudRed solicitudes, AplicarTraspasoEntrante entrantes,
    ReflejarRecepcion recepciones, AplicarTraspasoCerrado cierres, IRegistroDeCambios cambios) : IAplicadorDeEvento
{
    private static readonly string[] Avisos = [EventosDeInventarios.SaldoBajoMinimo];

    public IReadOnlyList<string> Tipos { get; } =
    [
        EventosDeInventarios.MovimientoRegistrado, EventosDeInventarios.ReservaCreada, EventosDeInventarios.ReservaConsumida, EventosDeInventarios.ReservaLiberada,
        EventosDeInventarios.SaldoBajoMinimo, EventosDeInventarios.SaldoRecalculado, EventosDeInventarios.ExistenciaPublicada,
        EventosDeInventarios.AlmacenRegistrado, EventosDeInventarios.AlmacenActualizado, EventosDeInventarios.UbicacionRegistrada, EventosDeInventarios.UbicacionActualizada,
        EventosDeInventarios.ProductoAlmacenActualizado,
        EventosDeInventarios.TraspasoSolicitado, EventosDeInventarios.TraspasoAutorizado, EventosDeInventarios.TraspasoRechazado, EventosDeInventarios.TraspasoEnviado,
        EventosDeInventarios.TraspasoRecibido, EventosDeInventarios.TraspasoCerrado,
        EventosDeInventarios.AjusteSolicitado, EventosDeInventarios.AjusteAutorizado, EventosDeInventarios.AjusteRechazado,
        EventosDeInventarios.ConteoCerrado, EventosDeInventarios.ConteoAutorizado, EventosDeInventarios.ConteoCancelado,
        EventosDeInventarios.SolicitudRedRegistrada, EventosDeInventarios.SolicitudRedCancelada, EventosDeInventarios.SolicitudRedRechazada,
        .. LotesDeInventarios.TiposDeLote,
    ];

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeCambios.VersionDeEvento];

    /// <summary>
    /// Lo que toca el evento: el documento y los productos. El producto ordena entre sí a los movimientos y reservas del mismo saldo y costo, de modo que si una operación se
    /// detiene, las posteriores del mismo producto esperan. Un cuerpo ilegible no declara nada: el aplicador responde <c>Error</c>.
    /// </summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        var claves = new HashSet<ReferenciaDeEvento>();
        try
        {
            var raiz = JsonElement.Parse(sobre.Datos);
            foreach (var (propiedad, tipo) in new[]
            {
                ("movimientoId", "inv.movimiento"), ("reservaId", "inv.reserva"), ("traspasoId", "inv.traspaso"), ("ajusteId", "inv.ajuste"), ("conteoId", "inv.conteo"),
                ("solicitudId", "inv.solicitud_red"), ("almacenId", "inv.almacen"), ("ubicacionId", "inv.ubicacion"), ("productoAlmacenId", "inv.producto_almacen"), ("conceptoId", "inv.concepto"),
            })
            {
                // El almacén y la ubicación de un movimiento o de un documento no son lo que la operación cambia: no detienen a todo el almacén.
                var propia = tipo is not ("inv.almacen" or "inv.ubicacion") || sobre.Tipo.StartsWith(tipo + ".", StringComparison.Ordinal);
                if (propia && Opcional(raiz, propiedad) is { } id)
                {
                    _ = claves.Add(new ReferenciaDeEvento(tipo, id));
                }
            }

            if (raiz.TryGetProperty("lineas", out var lineas) && lineas.ValueKind == JsonValueKind.Array)
            {
                foreach (var linea in lineas.EnumerateArray())
                {
                    if (Opcional(linea, "conceptoId") is { } concepto)
                    {
                        _ = claves.Add(new ReferenciaDeEvento("inv.concepto", concepto));
                    }
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return [];
        }

        return [.. claves];
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (!Tipos.Contains(sobre.Tipo) || !Versiones.Contains(sobre.Version))
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que INV no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        if (Avisos.Contains(sobre.Tipo))
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        // La existencia publicada no tiene fila en el central: baja a las demás sucursales por el flujo de cambios (IT-617).
        if (sobre.Tipo == EventosDeInventarios.ExistenciaPublicada)
        {
            return await CambioDeExistenciaEnRed.RegistrarAsync(cambios, sobre, cancelacion);
        }

        try
        {
            var raiz = JsonElement.Parse(sobre.Datos);

            // SPEC-SYN-002 §7.3 (IT-840): las filas del evento, solo si coinciden con su cuerpo y no traen tablas ajenas; si no, la ruta de siempre.
            var filas = CoherenciaDeInventariosConFilas.Coherentes(sobre.Tipo, raiz);
            return sobre.Tipo switch
            {
                _ when LotesDeInventarios.EsLote(sobre.Tipo) => await LoteAsync(sobre, raiz, cancelacion),
                EventosDeInventarios.MovimientoRegistrado => await MovimientoAsync(sobre, raiz, filas, cancelacion),
                EventosDeInventarios.ReservaCreada or EventosDeInventarios.ReservaConsumida or EventosDeInventarios.ReservaLiberada => await ReservaAsync(sobre, raiz, filas, cancelacion),
                EventosDeInventarios.SaldoRecalculado => await SaldoRecalculadoAsync(sobre, raiz, cancelacion),
                EventosDeInventarios.AlmacenRegistrado or EventosDeInventarios.AlmacenActualizado => await MaestroAsync(sobre, raiz, TablasReplicadas.Almacen, "almacenId", cancelacion),
                EventosDeInventarios.UbicacionRegistrada or EventosDeInventarios.UbicacionActualizada => await MaestroAsync(sobre, raiz, TablasReplicadas.Ubicacion, "ubicacionId", cancelacion),
                EventosDeInventarios.ProductoAlmacenActualizado => await MaestroAsync(sobre, raiz, TablasReplicadas.ProductoAlmacen, "productoAlmacenId", cancelacion),

                // El envío, la recepción y el cierre entre sucursales tienen su propio cuerpo; entre almacenes viaja la foto del documento, que trae el almacén de origen.
                EventosDeInventarios.TraspasoEnviado or EventosDeInventarios.TraspasoRecibido or EventosDeInventarios.TraspasoCerrado when !raiz.TryGetProperty("almacenOrigenId", out _) =>
                    await CambiosDeTraspasosEnRed.RegistrarAsync(
                        cambios,
                        sobre,
                        raiz,
                        sobre.Tipo switch
                        {
                            EventosDeInventarios.TraspasoEnviado => await EnvioEnRedAsync(sobre, raiz, filas, cancelacion),
                            EventosDeInventarios.TraspasoRecibido => await RecepcionEnRedAsync(sobre, raiz, cancelacion),
                            _ => await CierreEnRedAsync(sobre, raiz, filas, cancelacion),
                        },
                        cancelacion),
                EventosDeInventarios.TraspasoSolicitado or EventosDeInventarios.TraspasoAutorizado or EventosDeInventarios.TraspasoRechazado or EventosDeInventarios.TraspasoEnviado
                    or EventosDeInventarios.TraspasoRecibido or EventosDeInventarios.TraspasoCerrado => await TraspasoAsync(sobre, raiz, filas, cancelacion),
                EventosDeInventarios.AjusteSolicitado or EventosDeInventarios.AjusteAutorizado or EventosDeInventarios.AjusteRechazado =>
                    await DocumentoAsync(sobre, raiz, TablasReplicadas.Ajuste, TablasReplicadas.AjusteLinea, "ajusteId", "ajuste_id", filas, cancelacion),
                EventosDeInventarios.ConteoCerrado or EventosDeInventarios.ConteoAutorizado or EventosDeInventarios.ConteoCancelado =>
                    await DocumentoAsync(sobre, raiz, TablasReplicadas.Conteo, TablasReplicadas.ConteoLinea, "conteoId", "conteo_id", filas, cancelacion),
                _ => await CambiosDeTraspasosEnRed.RegistrarAsync(cambios, sobre, raiz, await SolicitudAsync(sobre, raiz, filas, cancelacion), cancelacion),
            };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
        catch (DbException ex) when (ex.SqlState == "23000" && ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal))
        {
            // Una referencia que el central aún no tiene (un usuario, un documento anterior): el evento espera. SYN revierte lo escrito.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.referencia", sobre.Id));
        }
    }

    private static Guid? Opcional(JsonElement e, string propiedad) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetGuid() : null;

    private static Guid Id(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetGuid();

    private static string? Texto(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static ResultadoDeAplicacion Ajena(string tipo, Guid id) => ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, id));

    private static bool Propia((Guid Empresa, Guid Sucursal) dueno, SobreDeEvento sobre) => dueno.Empresa == sobre.EmpresaId && dueno.Sucursal == sobre.SucursalId;

    /// <summary>Nulo si la fila de INV que se nombra existe y es de la sucursal del evento.</summary>
    private async Task<ResultadoDeAplicacion?> RequiereAsync(SobreDeEvento sobre, Tabla tabla, string referencia, Guid id, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(tabla.Leer("empresa_id, sucursal_id") + " WHERE id = @id", l => (l.GetGuid(0), l.GetGuid(1)), ct, ("@id", id));
        return filas.Count == 0 ? ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(referencia, id)) : Propia(filas[0], sobre) ? null : Ajena(referencia, id);
    }

    /// <summary>Nulo si todos los productos son de la empresa; si no, falta el primero que el central no conoce.</summary>
    private async Task<ResultadoDeAplicacion?> RequiereConceptosAsync(SobreDeEvento sobre, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var conocidos = await conceptos.ObtenerVariosAsync(sobre.EmpresaId, [.. ids.Distinct()], ct);
        return ids.Where(i => !conocidos.ContainsKey(i)).Select(i => ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("cat.concepto", i))).FirstOrDefault();
    }

    // ---- el libro ----

    private async Task<ResultadoDeAplicacion> MovimientoAsync(SobreDeEvento sobre, JsonElement c, JsonElement? filas, CancellationToken ct)
    {
        var id = Id(c, "movimientoId");
        var concepto = Id(c, "conceptoId");
        var almacen = Id(c, "almacenId");
        var sentido = c.GetProperty("sentido").GetInt32();
        var cantidad = c.GetProperty("cantidad").GetDecimal();
        var tipo = Filas.Serpiente(c.GetProperty("tipo").GetString()!);
        var promedio = c.GetProperty("costoPromedioResultante").GetDecimal();
        var origen = c.GetProperty("origen");
        if (sentido is not (1 or -1) || cantidad <= 0)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }

        if (await RequiereAsync(sobre, TablasReplicadas.Almacen, "inv.almacen", almacen, ct) is { } sinAlmacen)
        {
            return sinAlmacen;
        }

        if (await RequiereConceptosAsync(sobre, [concepto], ct) is { } sinConcepto)
        {
            return sinConcepto;
        }

        var costoId = await AsegurarCostoAsync(sobre, concepto, ct);
        var saldoId = await AsegurarSaldoAsync(sobre, concepto, almacen, ct);

        // BR-INV-001 y BR-INV-009: con el saldo bloqueado, un movimiento que ya está no se vuelve a sumar ni se toca.
        // IT-961: la lectura lleva empresa y sucursal en el SQL (BR-CORE-001/002). El id es clave única global: si no aparece en el alcance
        // pero existe en otro, es ajeno (una segunda lectura solo por id que devuelve únicamente la existencia, sin datos); no se intenta insertar.
        var escrito = await sql.ListarAsync(
            "SELECT concepto_id, almacen_id, tipo, sentido, cantidad FROM inv_movimiento WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            l => (Concepto: l.GetGuid(0), Almacen: l.GetGuid(1), Tipo: l.GetString(2), Sentido: Convert.ToInt32(l.GetValue(3), CultureInfo.InvariantCulture), Cantidad: l.GetDecimal(4)),
            ct, ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        if (escrito.Count > 0)
        {
            var m = escrito[0];
            return m.Concepto == concepto && m.Almacen == almacen && m.Tipo == tipo && m.Sentido == sentido && m.Cantidad == cantidad ? ResultadoDeAplicacion.Aplicado
                : ResultadoDeAplicacion.Error($"El movimiento {id} ya existe con otros datos: el libro no se edita.");
        }

        var enOtroAlcance = await sql.ListarAsync("SELECT 1 FROM inv_movimiento WHERE id = @id", l => l.GetInt32(0), ct, ("@id", id));
        if (enOtroAlcance.Count > 0)
        {
            return Ajena("inv.movimiento", id);
        }

        var compensa = Opcional(c, "compensaAId");
        if (compensa is { } original && await RequiereAsync(sobre, TablasReplicadas.Movimiento, "inv.movimiento", original, ct) is { } sinOriginal)
        {
            return sinOriginal;
        }

        var reserva = Opcional(c, "reservaId");
        if (reserva is { } consumida && await RequiereAsync(sobre, TablasReplicadas.Reserva, "inv.reserva", consumida, ct) is { } sinReserva)
        {
            return sinReserva;
        }

        // IT-522 (§7.3): los negativos que esta entrada regulariza deben estar antes de escribir nada; un cuerpo anterior sin la propiedad no regulariza.
        var regularizados = new List<JsonElement>();
        if (c.TryGetProperty("negativosRegularizados", out var r) && r.ValueKind == JsonValueKind.Array)
        {
            regularizados.AddRange(r.EnumerateArray());
        }

        foreach (var negativo in regularizados)
        {
            var nid = Id(negativo, "negativoId");
            var dueno = await sql.ListarAsync(
                "SELECT empresa_id, sucursal_id FROM inv_negativo_pendiente WHERE id = @id FOR UPDATE", l => (l.GetGuid(0), l.GetGuid(1)), ct, ("@id", nid));
            if (dueno.Count == 0)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.negativo_pendiente", nid));
            }

            if (!Propia(dueno[0], sobre))
            {
                return Ajena("inv.negativo_pendiente", nid);
            }
        }

        var creadoEn = Utiles.Truncar(c.GetProperty("creadoEn").GetDateTimeOffset().ToUniversalTime());
        var valores = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["empresa_id"] = sobre.EmpresaId,
            ["sucursal_id"] = sobre.SucursalId,
            ["concepto_id"] = concepto,
            ["almacen_id"] = almacen,
            ["tipo"] = tipo,
            ["sentido"] = sentido,
            ["cantidad"] = cantidad,
            ["costo_unitario"] = c.GetProperty("costoUnitario").GetDecimal(),
            ["origen_tipo"] = origen.GetProperty("tipo").GetString(),
            ["origen_id"] = Id(origen, "documentoId"),
            ["origen_linea_id"] = Id(origen, "lineaId"),
            ["compensa_a_id"] = compensa,
            ["reserva_id"] = reserva,
            ["existencia_resultante"] = c.GetProperty("existenciaResultante").GetDecimal(),
            ["costo_promedio_resultante"] = promedio,
            ["autorizacion_id"] = Opcional(c, "autorizacionId"),
            ["motivo_id"] = Opcional(c, "motivoId"),
            ["observaciones"] = Texto(c, "observaciones"),
            ["creado_en"] = creadoEn,
            ["creado_por"] = sobre.UsuarioId,
            ["dispositivo_id"] = sobre.DispositivoId,
        };

        // IT-840: la fila de la sucursal, tal cual (quién y desde qué terminal, y la hora), sin recalcular nada. La existencia sigue sumándose una sola vez, solo si el movimiento se insertó.
        if (filas is { } deLaSucursal && CoherenciaDeInventariosConFilas.Lista(deLaSucursal, TablasReplicadas.Libro) is [var filaDelMovimiento]
            && CoherenciaDeInventariosConFilas.DelSobre(filaDelMovimiento, sobre))
        {
            valores = TablasDeInventariosConFilas.Valores(TablasReplicadas.Movimiento, filaDelMovimiento, sobre);
            creadoEn = (DateTimeOffset)valores["creado_en"]!;
        }

        _ = await Filas.InsertarAsync(sql, TablasReplicadas.Movimiento, valores, ct);
        _ = await sql.EjecutarAsync(
            "UPDATE inv_saldo SET existencia = existencia + @q, ultimo_movimiento_id = @m, actualizado_en = @en, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@q", sentido * cantidad), ("@m", id), ("@en", creadoEn), ("@id", saldoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));

        // Como en la sucursal, solo una entrada cambia el costo promedio (BR-INV-008).
        if (sentido > 0)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE inv_costo SET costo_promedio = @c, actualizado_en = @en, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@c", promedio), ("@en", creadoEn), ("@id", costoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        }

        await NegativosAsync(sobre, c, id, concepto, almacen, regularizados, filas, ct);
        if (reserva is { } deLaReserva && c.TryGetProperty("reservaTrasConsumo", out var tras) && tras.ValueKind == JsonValueKind.Object)
        {
            await ConsumoDeReservaAsync(sobre, deLaReserva, concepto, almacen, tras, creadoEn, ct);
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>
    /// IT-522 (§7.3): el consumo cambia la fila de la reserva (lo consumido, el estado y la versión). Corre solo al insertar el movimiento y solo avanza de versión; el
    /// <c>inv.reserva.consumida</c> que la agota trae la misma versión y no la vuelve a escribir.
    /// </summary>
    private async Task ConsumoDeReservaAsync(SobreDeEvento sobre, Guid reserva, Guid concepto, Guid almacen, JsonElement tras, DateTimeOffset en, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "UPDATE inv_reserva SET cantidad_consumida = @c, estado = @est, actualizado_en = @en, actualizado_por = @u, version = @v "
            + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND version < @v",
            ct, ("@c", tras.GetProperty("cantidadConsumida").GetDecimal()), ("@est", tras.GetProperty("estado").GetString()), ("@en", en), ("@u", sobre.UsuarioId), ("@v", tras.GetProperty("version").GetInt32()),
            ("@id", reserva), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        _ = await sql.EjecutarAsync(
            "UPDATE inv_saldo SET reservado = (SELECT COALESCE(SUM(cantidad - cantidad_consumida), 0) FROM inv_reserva WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a AND estado = 'activa') "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a",
            ct, ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@c", concepto), ("@a", almacen));
    }

    /// <summary>
    /// IT-522 (§7.3): la fila de <c>inv_negativo_pendiente</c> que creó una salida sin disponible y las que regularizó una entrada. Corre solo cuando el movimiento se insertó,
    /// así que no se repite; la regularización además solo avanza de versión.
    /// </summary>
    private async Task NegativosAsync(SobreDeEvento sobre, JsonElement c, Guid movimiento, Guid concepto, Guid almacen, IReadOnlyList<JsonElement> regularizados, JsonElement? filas, CancellationToken ct)
    {
        if (c.TryGetProperty("negativoPendiente", out var n) && n.ValueKind == JsonValueKind.Object)
        {
            var valoresDelNegativo = new Dictionary<string, object?>
            {
                ["id"] = Id(n, "negativoId"),
                ["empresa_id"] = sobre.EmpresaId,
                ["sucursal_id"] = sobre.SucursalId,
                ["concepto_id"] = concepto,
                ["almacen_id"] = almacen,
                ["cantidad"] = n.GetProperty("cantidad").GetDecimal(),
                ["cantidad_regularizada"] = 0m,
                ["movimiento_id"] = movimiento,
                ["autorizacion_id"] = Opcional(n, "autorizacionId"),
                ["estado"] = n.GetProperty("estado").GetString(),
                ["creado_en"] = Utiles.Truncar(n.GetProperty("creadoEn").GetDateTimeOffset().ToUniversalTime()),
                ["creado_por"] = sobre.UsuarioId,
                ["regularizado_en"] = null,
                ["version"] = n.GetProperty("version").GetInt32(),
            };
            if (filas is { } deLaSucursal && CoherenciaDeInventariosConFilas.Lista(deLaSucursal, TablasReplicadas.Negativo.Nombre)
                    .SingleOrDefault(f => f.GetProperty("id").GetGuid() == Id(n, "negativoId")) is { ValueKind: JsonValueKind.Object } filaDelNegativo
                && TablasDeInventariosConFilas.Valores(TablasReplicadas.Negativo, filaDelNegativo, sobre) is var copia
                && Equals(copia["cantidad"], valoresDelNegativo["cantidad"]) && Equals(copia["movimiento_id"], movimiento))
            {
                // La fila de la sucursal, con sus campos que el cuerpo no trae (quién la creó). Una fila que no dice lo mismo que el cuerpo no se usa.
                valoresDelNegativo = copia;
            }

            _ = await Filas.InsertarAsync(sql, TablasReplicadas.Negativo, valoresDelNegativo, ct);
        }

        foreach (var r in regularizados)
        {
            var en = r.TryGetProperty("regularizadoEn", out var f) && f.ValueKind == JsonValueKind.String ? Utiles.Truncar(f.GetDateTimeOffset().ToUniversalTime()) : (DateTimeOffset?)null;
            _ = await sql.EjecutarAsync(
                "UPDATE inv_negativo_pendiente SET cantidad_regularizada = @r, estado = @est, regularizado_en = @en, version = @v WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND version < @v",
                ct, ("@r", r.GetProperty("cantidadRegularizada").GetDecimal()), ("@est", r.GetProperty("estado").GetString()), ("@en", en), ("@v", r.GetProperty("version").GetInt32()),
                ("@id", Id(r, "negativoId")), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        }
    }

    private async Task<Guid> AsegurarCostoAsync(SobreDeEvento sobre, Guid concepto, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "INSERT INTO inv_costo (id, empresa_id, sucursal_id, concepto_id, costo_promedio, actualizado_en, version) VALUES (@id, @e, @s, @c, NULL, @en, 1) ON DUPLICATE KEY UPDATE version = version",
            ct, ("@id", identificadores.Nuevo()), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@c", concepto), ("@en", Utiles.Truncar(sobre.Ocurrio)));
        return (await sql.ListarAsync(
            "SELECT id FROM inv_costo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c FOR UPDATE", l => l.GetGuid(0), ct,
            ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@c", concepto))).Single();
    }

    private async Task<Guid> AsegurarSaldoAsync(SobreDeEvento sobre, Guid concepto, Guid almacen, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en, version) VALUES (@id, @e, @s, @c, @a, 0, 0, 0, @en, 1) "
            + "ON DUPLICATE KEY UPDATE version = version",
            ct, ("@id", identificadores.Nuevo()), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@c", concepto), ("@a", almacen), ("@en", Utiles.Truncar(sobre.Ocurrio)));
        return (await sql.ListarAsync(
            "SELECT id FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a FOR UPDATE", l => l.GetGuid(0), ct,
            ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@c", concepto), ("@a", almacen))).Single();
    }

    // ---- reservas y saldos ----

    private async Task<ResultadoDeAplicacion> ReservaAsync(SobreDeEvento sobre, JsonElement c, JsonElement? filas, CancellationToken ct)
    {
        var id = Id(c, "reservaId");
        var concepto = Id(c, "conceptoId");
        var almacen = Id(c, "almacenId");
        var origen = c.GetProperty("origen");
        if (await RequiereAsync(sobre, TablasReplicadas.Almacen, "inv.almacen", almacen, ct) is { } sinAlmacen)
        {
            return sinAlmacen;
        }

        if (await RequiereConceptosAsync(sobre, [concepto], ct) is { } sinConcepto)
        {
            return sinConcepto;
        }

        _ = await AsegurarSaldoAsync(sobre, concepto, almacen, ct);
        var ocurrio = Utiles.Truncar(sobre.Ocurrio);
        var actual = await sql.ListarAsync(
            "SELECT empresa_id, sucursal_id, COALESCE(actualizado_en, creado_en), version, creado_en, creado_por, vigente_hasta FROM inv_reserva WHERE id = @id FOR UPDATE",
            l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1), Cambio: ComandosSql.Fecha(l, 2), Version: l.GetInt32(3), CreadoEn: ComandosSql.Fecha(l, 4),
                CreadoPor: Lectura.GuidONulo(l, 5), Vigente: l.IsDBNull(6) ? (DateTime?)null : l.GetDateTime(6)),
            ct, ("@id", id));
        if (actual.Count > 0 && !Propia((actual[0].Empresa, actual[0].Sucursal), sobre))
        {
            return Ajena("inv.reserva", id);
        }

        // Un evento más viejo que lo guardado no la regresa: por versión si el cuerpo la trae (IT-522), si no por la hora.
        var version = c.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : (int?)null;
        if (actual.Count == 0 || (version is { } nueva ? actual[0].Version < nueva : actual[0].Cambio <= ocurrio))
        {
            var estado = c.GetProperty("estado").GetString();
            var valores = new Dictionary<string, object?>
            {
                ["id"] = id,
                ["empresa_id"] = sobre.EmpresaId,
                ["sucursal_id"] = sobre.SucursalId,
                ["concepto_id"] = concepto,
                ["almacen_id"] = almacen,
                ["cantidad"] = c.GetProperty("cantidad").GetDecimal(),
                ["cantidad_consumida"] = c.GetProperty("cantidadConsumida").GetDecimal(),
                // IT-522: la vigencia viaja en el evento; un cuerpo anterior sin la propiedad conserva la guardada.
                ["vigente_hasta"] = c.TryGetProperty("vigenteHasta", out var vigencia)
                    ? (vigencia.ValueKind == JsonValueKind.String ? (object?)Utiles.Truncar(vigencia.GetDateTimeOffset().ToUniversalTime()) : null)
                    : (actual.Count == 0 ? null : actual[0].Vigente),
                ["estado"] = estado,
                ["origen_tipo"] = origen.GetProperty("tipo").GetString(),
                ["origen_id"] = Id(origen, "documentoId"),
                ["origen_linea_id"] = Id(origen, "lineaId"),
                ["liberada_motivo"] = estado == "liberada" ? Texto(c, "motivo") : null,
                ["creado_en"] = actual.Count == 0 ? ocurrio : actual[0].CreadoEn,
                ["creado_por"] = actual.Count == 0 ? sobre.UsuarioId : actual[0].CreadoPor,
                ["dispositivo_id"] = sobre.DispositivoId,
                ["actualizado_en"] = ocurrio,
                ["actualizado_por"] = sobre.UsuarioId,
                ["version"] = version ?? (actual.Count == 0 ? 1 : actual[0].Version + 1),
            };
            // IT-840: la fila de la sucursal, tal cual; la guardada solo se reemplaza si la versión es más nueva (la guarda de arriba).
            if (filas is { } deLaSucursal && CoherenciaDeInventariosConFilas.Lista(deLaSucursal, TablasReplicadas.Reserva.Nombre) is [var filaDeLaReserva])
            {
                valores = TablasDeInventariosConFilas.Valores(TablasReplicadas.Reserva, filaDeLaReserva, sobre);
            }

            _ = actual.Count == 0
                ? await Filas.InsertarAsync(sql, TablasReplicadas.Reserva, valores, ct)
                : await Filas.ActualizarAsync(sql, TablasReplicadas.Reserva, valores, ct);
        }

        _ = await sql.EjecutarAsync(
            "UPDATE inv_saldo SET reservado = (SELECT COALESCE(SUM(cantidad - cantidad_consumida), 0) FROM inv_reserva WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a AND estado = 'activa'), "
            + "actualizado_en = @en, version = version + 1 WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a",
            ct, ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@c", concepto), ("@a", almacen), ("@en", ocurrio));
        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task<ResultadoDeAplicacion> SaldoRecalculadoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var concepto = Id(c, "conceptoId");
        var almacen = Id(c, "almacenId");
        var despues = c.GetProperty("despues");
        if (await RequiereAsync(sobre, TablasReplicadas.Almacen, "inv.almacen", almacen, ct) is { } sinAlmacen)
        {
            return sinAlmacen;
        }

        if (await RequiereConceptosAsync(sobre, [concepto], ct) is { } sinConcepto)
        {
            return sinConcepto;
        }

        var id = await AsegurarSaldoAsync(sobre, concepto, almacen, ct);
        _ = await sql.EjecutarAsync(
            "UPDATE inv_saldo SET existencia = @x, reservado = @r, en_transito = @t, ultimo_movimiento_id = @m, actualizado_en = @en, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@x", despues.GetProperty("existencia").GetDecimal()), ("@r", despues.GetProperty("reservado").GetDecimal()), ("@t", despues.GetProperty("enTransito").GetDecimal()),
            ("@m", Opcional(c, "ultimoMovimientoId")), ("@en", Utiles.Truncar(sobre.Ocurrio)), ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        return ResultadoDeAplicacion.Aplicado;
    }

    // ---- maestros ----

    /// <summary>El registro completo después del cambio, con su versión (SPEC-SYN-002 §7.3): solo se escribe si es más nueva que la guardada.</summary>
    private async Task<ResultadoDeAplicacion> MaestroAsync(SobreDeEvento sobre, JsonElement c, Tabla tabla, string propiedadId, CancellationToken ct)
    {
        var id = Id(c, propiedadId);
        var valores = new Dictionary<string, object?> { ["id"] = id, ["empresa_id"] = sobre.EmpresaId, ["sucursal_id"] = sobre.SucursalId };
        foreach (var columna in tabla.Columnas)
        {
            if (!valores.ContainsKey(columna.Nombre) && c.TryGetProperty(Nombres.Camel(columna.Nombre), out var v))
            {
                valores[columna.Nombre] = Filas.Valor(columna, v);
            }
        }

        if (tabla == TablasReplicadas.Almacen)
        {
            valores["tipo"] = Filas.Serpiente((string)valores["tipo"]!);
        }

        if (valores.GetValueOrDefault("concepto_id") is Guid concepto && await RequiereConceptosAsync(sobre, [concepto], ct) is { } sinConcepto)
        {
            return sinConcepto;
        }

        var actual = await sql.ListarAsync(
            $"SELECT empresa_id, sucursal_id, version, creado_en, creado_por, dispositivo_id FROM {tabla.Nombre} WHERE id = @id FOR UPDATE",
            l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1), Version: l.GetInt32(2), CreadoEn: ComandosSql.Fecha(l, 3), CreadoPor: Lectura.GuidONulo(l, 4), Dispositivo: Lectura.GuidONulo(l, 5)),
            ct, ("@id", id));
        if (actual.Count > 0)
        {
            if (!Propia((actual[0].Empresa, actual[0].Sucursal), sobre))
            {
                return Ajena(tabla.Nombre.Replace("inv_", "inv.", StringComparison.Ordinal), id);
            }

            if (actual[0].Version >= (int)Convert.ToInt64(valores["version"], CultureInfo.InvariantCulture))
            {
                return ResultadoDeAplicacion.Aplicado;
            }

            (valores["creado_en"], valores["creado_por"], valores["dispositivo_id"]) = (actual[0].CreadoEn, actual[0].CreadoPor, actual[0].Dispositivo);
            valores["actualizado_en"] ??= Utiles.Truncar(sobre.Ocurrio);
            valores["actualizado_por"] = sobre.UsuarioId;
            _ = await Filas.ActualizarAsync(sql, tabla, valores, ct);
        }
        else
        {
            valores["creado_en"] = valores.GetValueOrDefault("creado_en") ?? valores.GetValueOrDefault("actualizado_en") ?? Utiles.Truncar(sobre.Ocurrio);
            (valores["creado_por"], valores["dispositivo_id"]) = (sobre.UsuarioId, sobre.DispositivoId);
            _ = await Filas.InsertarAsync(sql, tabla, valores, ct);
        }

        return await Filas.ApuntaAFueraAsync(sql, tabla, [id], sobre.EmpresaId, sobre.SucursalId, ct)
            ? Ajena(tabla.Nombre.Replace("inv_", "inv.", StringComparison.Ordinal), id)
            : ResultadoDeAplicacion.Aplicado;
    }

    // ---- documentos (la foto completa: cabecera y todas las líneas) ----

    private static Dictionary<string, object?> Fila(SobreDeEvento sobre, Tabla tabla, JsonElement e, string propiedadId)
    {
        var fila = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var columna in tabla.Columnas)
        {
            var propiedad = columna.Nombre == "id" ? propiedadId : Nombres.Camel(columna.Nombre);
            if (e.TryGetProperty(propiedad, out var v))
            {
                fila[columna.Nombre] = Filas.Valor(columna, v);
            }
        }

        (fila["empresa_id"], fila["sucursal_id"]) = (sobre.EmpresaId, sobre.SucursalId);
        return fila;
    }

    private async Task<ResultadoDeAplicacion> DocumentoAsync(
        SobreDeEvento sobre, JsonElement c, Tabla cabecera, Tabla detalle, string propiedadId, string columnaPadre, JsonElement? filas, CancellationToken ct)
    {
        var id = Id(c, propiedadId);
        var referencia = cabecera.Nombre.Replace("inv_", "inv.", StringComparison.Ordinal);

        // IT-840: con filas, el documento y sus líneas se copian tal cual (quién, cuándo, desde qué terminal); sin ellas, se arman del cuerpo como siempre.
        var deLaSucursal = filas is { } f && CoherenciaDeInventariosConFilas.Lista(f, cabecera.Nombre) is [var filaDeCabecera]
            ? (Cabecera: TablasDeInventariosConFilas.Valores(cabecera, filaDeCabecera, sobre),
                Lineas: CoherenciaDeInventariosConFilas.Lista(f, detalle.Nombre).Select(l => TablasDeInventariosConFilas.Valores(detalle, l, sobre)).ToList())
            : ((Dictionary<string, object?> Cabecera, List<Dictionary<string, object?>> Lineas)?)null;
        var lineas = deLaSucursal?.Lineas.Select(l => new Dictionary<string, object?>(l)).ToList() ?? c.GetProperty("lineas").EnumerateArray().Select(l => Fila(sobre, detalle, l, "lineaId")).ToList();
        if (await RequiereConceptosAsync(sobre, [.. lineas.Select(l => (Guid)l["concepto_id"]!)], ct) is { } sinConcepto)
        {
            return sinConcepto;
        }

        var fila = deLaSucursal?.Cabecera ?? Fila(sobre, cabecera, c, propiedadId);
        var actual = await sql.ListarAsync(
            $"SELECT empresa_id, sucursal_id, version FROM {cabecera.Nombre} WHERE id = @id FOR UPDATE",
            l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1), Version: l.GetInt32(2)), ct, ("@id", id));
        if (actual.Count > 0)
        {
            if (!Propia((actual[0].Empresa, actual[0].Sucursal), sobre))
            {
                return Ajena(referencia, id);
            }

            // Repetido o más viejo que lo guardado: no cambia nada.
            if (actual[0].Version >= (int)(long)fila["version"]!)
            {
                return ResultadoDeAplicacion.Aplicado;
            }

            _ = await Filas.ActualizarAsync(sql, cabecera, fila, ct);
        }
        else
        {
            _ = await Filas.InsertarAsync(sql, cabecera, fila, ct);
        }

        var ids = new List<Guid>(lineas.Count);
        foreach (var linea in lineas)
        {
            linea[columnaPadre] = id;
            var lineaId = (Guid)linea["id"]!;
            ids.Add(lineaId);
            var dueno = await Filas.DuenoAsync(sql, detalle, lineaId, ct);
            if (dueno is { } d && !Propia(d, sobre))
            {
                return Ajena(referencia, lineaId);
            }

            _ = dueno is null ? await Filas.InsertarAsync(sql, detalle, linea, ct) : await Filas.ActualizarAsync(sql, detalle, linea, ct);
        }

        // IT-876b: el principal de un conteo o de un ajuste que viajó en lotes guarda cuántas líneas espera el hecho (el de uno que no viajó en lotes queda en nulo).
        if (LotesDeInventarios.EsLotificable(sobre.Tipo))
        {
            int? totales = c.TryGetProperty("lineasTotales", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt32() : null;
            await LotesDeInventarios.RegistrarEsperadasAsync(sql, sobre.EmpresaId, sobre.SucursalId, sobre.Tipo, id, totales, ct);
            if (totales is not null)
            {
                await LotesDeInventarios.MarcarCompletoSiAlcanzaAsync(sql, sobre.EmpresaId, sobre.SucursalId, sobre.Tipo, id, Utiles.Truncar(sobre.Ocurrio), ct);
            }
        }

        // Lo escrito no puede apuntar a filas de otra empresa o sucursal; SYN revierte la operación completa.
        return await Filas.ApuntaAFueraAsync(sql, cabecera, [id], sobre.EmpresaId, sobre.SucursalId, ct)
            || await Filas.ApuntaAFueraAsync(sql, detalle, ids, sobre.EmpresaId, sobre.SucursalId, ct)
            ? Ajena(referencia, id)
            : ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>
    /// Un lote complementario de un conteo o de un ajuste (IT-876): copia las líneas del lote por identificador (insertar o actualizar, nunca duplicar). Si la cabecera aún no está (el evento
    /// principal no ha llegado) espera; si el central ya tiene una versión posterior del documento, el lote es viejo y no cambia nada. El hecho se da por completo cuando las líneas del
    /// central alcanzan <c>lineasTotales</c> (<see cref="LotesDeInventarios.EstadoAsync"/>).
    /// </summary>
    private async Task<ResultadoDeAplicacion> LoteAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var (cabecera, detalle, propiedadId, columnaPadre) = LotesDeInventarios.TablasDe(sobre.Tipo);
        var id = Id(c, propiedadId);
        var referencia = cabecera.Nombre.Replace("inv_", "inv.", StringComparison.Ordinal);
        var version = c.GetProperty("version").GetInt32();
        var (lote, lotes) = (c.GetProperty("lote").GetInt32(), c.GetProperty("lotes").GetInt32());
        if (lote < 2 || lote > lotes)
        {
            return ResultadoDeAplicacion.Error($"El lote {lote} de {lotes} de {sobre.Tipo} no es válido.");
        }

        var filas = c.GetProperty("filas").GetProperty(detalle.Nombre).EnumerateArray().ToList();
        var actual = await sql.ListarAsync(
            $"SELECT empresa_id, sucursal_id, version FROM {cabecera.Nombre} WHERE id = @id FOR UPDATE",
            l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1), Version: l.GetInt32(2)), ct, ("@id", id));
        if (actual.Count == 0 || actual[0].Version < version)
        {
            // El evento principal de este hecho aún no se aplica: el lote espera (puede llegar antes, SYN lo reintenta).
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(referencia, id));
        }

        if (!Propia((actual[0].Empresa, actual[0].Sucursal), sobre))
        {
            return Ajena(referencia, id);
        }

        if (actual[0].Version > version)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        var lineas = filas.Select(f => TablasDeInventariosConFilas.Valores(detalle, f, sobre)).ToList();
        if (lineas.Any(l => l[columnaPadre] is not Guid padre || padre != id))
        {
            return ResultadoDeAplicacion.Error($"Una línea del lote {lote} de {sobre.Tipo} no es del documento del evento.");
        }

        // IT-876b: el total del hecho lo fijó el principal; un lote que trae otro no lo sobrescribe (se rechaza). Sin total guardado (principal anterior a la migración), el del lote lo fija.
        var totales = c.GetProperty("lineasTotales").GetInt32();
        if (await LotesDeInventarios.EsperadasAsync(sql, sobre.EmpresaId, sobre.SucursalId, sobre.Tipo, id, ct) is { } guardadas && guardadas != totales)
        {
            return ResultadoDeAplicacion.Error($"El lote {lote} de {sobre.Tipo} trae {totales} líneas totales y el hecho espera {guardadas}.");
        }

        if (await RequiereConceptosAsync(sobre, [.. lineas.Select(l => (Guid)l["concepto_id"]!)], ct) is { } sinConcepto)
        {
            return sinConcepto;
        }

        var ids = new List<Guid>(lineas.Count);
        foreach (var linea in lineas)
        {
            var lineaId = (Guid)linea["id"]!;
            ids.Add(lineaId);
            var dueno = await Filas.DuenoAsync(sql, detalle, lineaId, ct);
            if (dueno is { } d && !Propia(d, sobre))
            {
                return Ajena(referencia, lineaId);
            }

            _ = dueno is null ? await Filas.InsertarAsync(sql, detalle, linea, ct) : await Filas.ActualizarAsync(sql, detalle, linea, ct);
        }

        if (await Filas.ApuntaAFueraAsync(sql, detalle, ids, sobre.EmpresaId, sobre.SucursalId, ct))
        {
            return Ajena(referencia, id);
        }

        if (await LotesDeInventarios.EsperadasAsync(sql, sobre.EmpresaId, sobre.SucursalId, sobre.Tipo, id, ct) is null)
        {
            await LotesDeInventarios.RegistrarEsperadasAsync(sql, sobre.EmpresaId, sobre.SucursalId, sobre.Tipo, id, totales, ct);
        }

        await LotesDeInventarios.MarcarCompletoSiAlcanzaAsync(sql, sobre.EmpresaId, sobre.SucursalId, sobre.Tipo, id, Utiles.Truncar(sobre.Ocurrio), ct);
        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task<ResultadoDeAplicacion> TraspasoAsync(SobreDeEvento sobre, JsonElement c, JsonElement? filas, CancellationToken ct)
    {
        // La solicitud que atiende llega con los eventos de la otra sucursal: sin su copia, el traspaso espera.
        if (Opcional(c, "solicitudId") is { } pedida && await sql.ContarAsync(
            "SELECT COUNT(*) FROM inv_solicitud_red_recibida WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct, ("@id", pedida), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId)) == 0)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.solicitud_red", pedida));
        }

        var resultado = await DocumentoAsync(sobre, c, TablasReplicadas.Traspaso, TablasReplicadas.TraspasoLinea, "traspasoId", "traspaso_id", filas, ct);
        if (resultado.Tipo != TipoDeAplicacion.Aplicado)
        {
            return resultado;
        }

        // El tránsito del almacén destino es derivado de las líneas (BR-INV-002): se vuelve a sumar.
        if (Opcional(c, "almacenDestinoId") is { } destino)
        {
            foreach (var concepto in c.GetProperty("lineas").EnumerateArray().Select(l => Id(l, "conceptoId")).Distinct().Order())
            {
                _ = await AsegurarSaldoAsync(sobre, concepto, destino, ct);
                _ = await sql.EjecutarAsync(
                    "UPDATE inv_saldo SET en_transito = (SELECT COALESCE(SUM(l.cantidad_enviada - l.cantidad_recibida - l.cantidad_danada - l.cantidad_liberada), 0) FROM inv_traspaso_linea l "
                    + "JOIN inv_traspaso t ON t.id = l.traspaso_id WHERE t.empresa_id = @e AND t.sucursal_id = @s AND t.almacen_destino_id = @a AND l.concepto_id = @c), "
                    + "actualizado_en = @en, version = version + 1 WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a",
                    ct, ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@c", concepto), ("@a", destino), ("@en", Utiles.Truncar(sobre.Ocurrio)));
            }
        }

        // Un traspaso creado desde una solicitud deja atendida la copia que el origen recibió.
        if (Opcional(c, "solicitudId") is { } solicitud)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE inv_solicitud_red_recibida SET estado = 'atendida', traspaso_id = @t, actualizado_en = @en, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'solicitada'",
                ct, ("@t", Id(c, "traspasoId")), ("@en", Utiles.Truncar(sobre.Ocurrio)), ("@id", solicitud), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    // ---- entre sucursales (SPEC-INV-003 §5.2) ----

    /// <summary>Nulo si el traspaso es de quien publica; devuelve su estado en <c>Estado</c>.</summary>
    private async Task<(ResultadoDeAplicacion? Falla, string Estado)> TraspasoPropioAsync(SobreDeEvento sobre, Guid id, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT empresa_id, sucursal_id, estado FROM inv_traspaso WHERE id = @id FOR UPDATE", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1), Estado: l.GetString(2)), ct, ("@id", id));
        return filas.Count == 0 ? (ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.traspaso", id)), string.Empty)
            : Propia((filas[0].Empresa, filas[0].Sucursal), sobre) ? (null, filas[0].Estado)
            : (Ajena("inv.traspaso", id), string.Empty);
    }

    private async Task<ResultadoDeAplicacion> EnvioEnRedAsync(SobreDeEvento sobre, JsonElement c, JsonElement? filas, CancellationToken ct)
    {
        var carga = c.Deserialize<CargaTraspasoEnviadoRed>(RespuestasApi.OpcionesJson)!;
        var (falla, estado) = await TraspasoPropioAsync(sobre, carga.TraspasoId, ct);
        if (falla is not null)
        {
            return falla;
        }

        if (estado is "solicitado" or "autorizado" && filas is { } delEmisor)
        {
            if (await CopiarTraspasoAsync(sobre, delEmisor, ct) is { } ajeno)
            {
                return ajeno;
            }
        }
        else if (estado is "solicitado" or "autorizado")
        {
            var enviadoEn = Utiles.Truncar(carga.EnviadoEn);
            _ = await sql.EjecutarAsync(
                "UPDATE inv_traspaso SET estado = 'enviado', enviado_por = @u, enviado_en = @en, actualizado_en = @en, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@u", sobre.UsuarioId), ("@en", enviadoEn), ("@id", carga.TraspasoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
            foreach (var l in carga.Lineas)
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE inv_traspaso_linea SET cantidad_enviada = @q, costo_envio = @k WHERE id = @l AND traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s",
                    ct, ("@q", l.CantidadEnviada), ("@k", l.CostoEnvio), ("@l", l.LineaId), ("@t", carga.TraspasoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
            }
        }

        return await entrantes.AplicarAsync(sobre.EmpresaId, carga.SucursalDestinoId, sobre, ct);
    }

    /// <summary>
    /// IT-840: el traspaso del emisor y sus líneas, tal como los publicó su sucursal (envío y cierre entre sucursales). Escribe solo en la sucursal del sobre: la copia de la otra sucursal
    /// la escribe, como siempre, su propio caso de uso.
    /// </summary>
    private async Task<ResultadoDeAplicacion?> CopiarTraspasoAsync(SobreDeEvento sobre, JsonElement filas, CancellationToken ct)
    {
        var cabecera = TablasDeInventariosConFilas.Valores(TablasReplicadas.Traspaso, CoherenciaDeInventariosConFilas.Lista(filas, TablasReplicadas.Traspaso.Nombre).Single(), sobre);
        var id = (Guid)cabecera["id"]!;

        // Lo que el central ya reflejó de una recepción posterior no se pierde: la versión no baja y las cantidades recibidas y dañadas solo suben (como el GREATEST de la ruta anterior).
        var actuales = await sql.ListarAsync(
            "SELECT version FROM inv_traspaso WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => Convert.ToInt64(l.GetValue(0), CultureInfo.InvariantCulture), ct,
            ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        if (actuales.Count > 0)
        {
            cabecera["version"] = Math.Max(actuales[0], Convert.ToInt64(cabecera["version"], CultureInfo.InvariantCulture));
        }

        var recibidas = (await sql.ListarAsync(
            "SELECT id, cantidad_recibida, cantidad_danada FROM inv_traspaso_linea WHERE traspaso_id = @id AND empresa_id = @e AND sucursal_id = @s", l => (Id: l.GetGuid(0), Recibida: l.GetDecimal(1), Danada: l.GetDecimal(2)), ct,
            ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId))).ToDictionary(x => x.Id);
        _ = await Filas.ActualizarAsync(sql, TablasReplicadas.Traspaso, cabecera, ct);
        var ids = new List<Guid>();
        foreach (var linea in CoherenciaDeInventariosConFilas.Lista(filas, TablasReplicadas.TraspasoLinea.Nombre))
        {
            var valores = TablasDeInventariosConFilas.Valores(TablasReplicadas.TraspasoLinea, linea, sobre);
            var lineaId = (Guid)valores["id"]!;
            ids.Add(lineaId);
            if (recibidas.TryGetValue(lineaId, out var antes))
            {
                valores["cantidad_recibida"] = Math.Max(antes.Recibida, valores["cantidad_recibida"] as decimal? ?? 0m);
                valores["cantidad_danada"] = Math.Max(antes.Danada, valores["cantidad_danada"] as decimal? ?? 0m);
            }

            _ = await Filas.ActualizarAsync(sql, TablasReplicadas.TraspasoLinea, valores, ct);
        }

        // Lo copiado no puede apuntar a filas de otra empresa o sucursal; SYN revierte la operación completa.
        return await Filas.ApuntaAFueraAsync(sql, TablasReplicadas.Traspaso, [id], sobre.EmpresaId, sobre.SucursalId, ct)
            || await Filas.ApuntaAFueraAsync(sql, TablasReplicadas.TraspasoLinea, ids, sobre.EmpresaId, sobre.SucursalId, ct)
            ? Ajena("inv.traspaso", id)
            : null;
    }

    /// <summary>La publica el destino: se refleja en el traspaso del origen y en las líneas de la copia del destino, con las cantidades acumuladas (repetirla no suma).</summary>
    private async Task<ResultadoDeAplicacion> RecepcionEnRedAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var carga = c.Deserialize<CargaTraspasoRecibidoRed>(RespuestasApi.OpcionesJson)!;

        // En el central las dos sucursales se aplican por separado: la recepción puede llegar antes que el envío del origen, y entonces espera.
        var enOrigen = await sql.ListarAsync(
            "SELECT estado FROM inv_traspaso WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => l.GetString(0), ct,
            ("@id", carga.TraspasoId), ("@e", sobre.EmpresaId), ("@s", carga.SucursalOrigenId));
        if (enOrigen.Count > 0 && enOrigen[0] is "solicitado" or "autorizado")
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.traspaso", carga.TraspasoId));
        }

        var reflejo = await recepciones.AplicarAsync(sobre.EmpresaId, carga.SucursalOrigenId, sobre, ct);
        if (reflejo.Tipo != TipoDeAplicacion.Aplicado)
        {
            return reflejo;
        }

        var filas = await sql.ListarAsync(
            "SELECT estado FROM inv_traspaso_entrante WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => l.GetString(0), ct,
            ("@id", carga.TraspasoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        if (filas.Count == 0)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.traspaso_entrante", carga.TraspasoId));
        }

        foreach (var l in carga.Lineas)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE inv_traspaso_entrante_linea SET cantidad_recibida = GREATEST(cantidad_recibida, @r), cantidad_danada = GREATEST(cantidad_danada, @d) "
                + "WHERE traspaso_entrante_id = @t AND concepto_id = @c AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@r", l.AcumuladaRecibida), ("@d", l.AcumuladaDanada), ("@t", carga.TraspasoId), ("@c", l.ConceptoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        }

        if (await RecepcionAsync(sobre, carga, ct) is { } sinReferencia)
        {
            return sinReferencia;
        }

        // Un entrante cerrado o ya completo no regresa a parcial.
        _ = await sql.EjecutarAsync(
            "UPDATE inv_traspaso_entrante SET estado = @est, actualizado_en = @en, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado IN ('enviado', 'recibido_parcial') AND estado <> @est",
            ct, ("@est", Filas.Serpiente(carga.Estado)), ("@en", Utiles.Truncar(carga.RecibidoEn)), ("@id", carga.TraspasoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>
    /// IT-522 (§7.3): la recepción del destino y sus líneas, una sola vez por identificador, y el almacén que fijó en su entrante. La línea del entrante se busca por producto
    /// (único por entrante): en el central sus identificadores no son los del destino. Un cuerpo anterior sin almacén o sin identificadores de línea no escribe la recepción.
    /// </summary>
    private async Task<ResultadoDeAplicacion?> RecepcionAsync(SobreDeEvento sobre, CargaTraspasoRecibidoRed carga, CancellationToken ct)
    {
        if (carga.AlmacenId is not { } almacen || carga.Lineas.Any(l => l.RecepcionLineaId is null))
        {
            return null;
        }

        // Toda referencia se comprueba antes de escribir: la que falta es Falta, no una excepción.
        if (await RequiereAsync(sobre, TablasReplicadas.Almacen, "inv.almacen", almacen, ct) is { } sinAlmacen)
        {
            return sinAlmacen;
        }

        var lineasDelEntrante = new Dictionary<Guid, Guid>();
        foreach (var l in carga.Lineas)
        {
            if (l.MovimientoId is { } m && await RequiereAsync(sobre, TablasReplicadas.Movimiento, "inv.movimiento", m, ct) is { } sinMovimiento)
            {
                return sinMovimiento;
            }

            var linea = await sql.ListarAsync(
                "SELECT id FROM inv_traspaso_entrante_linea WHERE traspaso_entrante_id = @t AND concepto_id = @c AND empresa_id = @e AND sucursal_id = @s",
                f => f.GetGuid(0), ct, ("@t", carga.TraspasoId), ("@c", l.ConceptoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
            if (linea.Count == 0)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.traspaso_entrante", carga.TraspasoId));
            }

            lineasDelEntrante[l.ConceptoId] = linea[0];
        }

        _ = await sql.EjecutarAsync(
            "UPDATE inv_traspaso_entrante SET almacen_destino_id = @a WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND (almacen_destino_id IS NULL OR almacen_destino_id <> @a)",
            ct, ("@a", almacen), ("@id", carga.TraspasoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        if (await sql.ContarAsync("SELECT COUNT(*) FROM inv_recepcion_red WHERE id = @id", ct, ("@id", carga.RecepcionId)) > 0)
        {
            return null;
        }

        var recibidoEn = Utiles.Truncar(carga.RecibidoEn);
        _ = await Filas.InsertarAsync(
            sql, TablasReplicadas.Recepcion,
            new Dictionary<string, object?>
            {
                ["id"] = carga.RecepcionId,
                ["empresa_id"] = sobre.EmpresaId,
                ["sucursal_id"] = sobre.SucursalId,
                ["traspaso_entrante_id"] = carga.TraspasoId,
                ["almacen_id"] = almacen,
                ["recibido_por"] = sobre.UsuarioId ?? throw new InvalidOperationException("Una recepción sin usuario."),
                ["recibido_en"] = recibidoEn,
                ["creado_en"] = recibidoEn,
                ["creado_por"] = sobre.UsuarioId,
                ["dispositivo_id"] = sobre.DispositivoId,
                ["version"] = 1,
            },
            ct);
        foreach (var l in carga.Lineas)
        {
            var lineaDelEntrante = lineasDelEntrante[l.ConceptoId];
            _ = await Filas.InsertarAsync(
                sql, TablasReplicadas.RecepcionLinea,
                new Dictionary<string, object?>
                {
                    ["id"] = l.RecepcionLineaId,
                    ["empresa_id"] = sobre.EmpresaId,
                    ["sucursal_id"] = sobre.SucursalId,
                    ["recepcion_id"] = carga.RecepcionId,
                    ["traspaso_entrante_linea_id"] = lineaDelEntrante,
                    ["concepto_id"] = l.ConceptoId,
                    ["cantidad_recibida"] = l.CantidadRecibida,
                    ["cantidad_danada"] = l.CantidadDanada,
                    ["movimiento_id"] = l.MovimientoId,
                    ["creado_en"] = recibidoEn,
                },
                ct);
        }

        return null;
    }

    private async Task<ResultadoDeAplicacion> CierreEnRedAsync(SobreDeEvento sobre, JsonElement c, JsonElement? filas, CancellationToken ct)
    {
        var carga = c.Deserialize<CargaTraspasoCerradoRed>(RespuestasApi.OpcionesJson)!;
        var (falla, estado) = await TraspasoPropioAsync(sobre, carga.TraspasoId, ct);
        if (falla is not null)
        {
            return falla;
        }

        if (estado != "cerrado" && filas is { } delOrigen)
        {
            if (await CopiarTraspasoAsync(sobre, delOrigen, ct) is { } ajeno)
            {
                return ajeno;
            }
        }
        else if (estado != "cerrado")
        {
            var cerradoEn = Utiles.Truncar(carga.CerradoEn);
            _ = await sql.EjecutarAsync(
                "UPDATE inv_traspaso SET estado = 'cerrado', cerrado_por = @u, cerrado_en = @en, ajuste_id = @a, actualizado_en = @en, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@u", sobre.UsuarioId), ("@en", cerradoEn), ("@a", carga.AjusteId), ("@id", carga.TraspasoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
            foreach (var l in carga.Lineas)
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE inv_traspaso_linea SET cantidad_recibida = GREATEST(cantidad_recibida, @r), cantidad_danada = GREATEST(cantidad_danada, @d) WHERE id = @l AND traspaso_id = @t AND empresa_id = @e AND sucursal_id = @s",
                    ct, ("@r", l.CantidadRecibida), ("@d", l.CantidadDanada), ("@l", l.LineaId), ("@t", carga.TraspasoId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
            }
        }

        return await cierres.AplicarAsync(sobre.EmpresaId, carga.SucursalDestinoId, sobre, ct);
    }

    /// <summary>
    /// Registrar y cancelar las publica el destino (se escribe su original y la copia del origen); rechazar, el origen (su copia y el original del destino).
    /// </summary>
    private async Task<ResultadoDeAplicacion> SolicitudAsync(SobreDeEvento sobre, JsonElement c, JsonElement? filas, CancellationToken ct)
    {
        var carga = c.Deserialize<CargaSolicitudRed>(RespuestasApi.OpcionesJson)!;
        var rechazo = sobre.Tipo == EventosDeInventarios.SolicitudRedRechazada;
        var (emisor, receptor) = rechazo ? (carga.SucursalOrigenId, carga.SucursalDestinoId) : (carga.SucursalDestinoId, carga.SucursalOrigenId);
        if (sobre.SucursalId != emisor || emisor == receptor || carga.Lineas is null || carga.Lineas.Count == 0)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }

        var destino = rechazo ? TablasReplicadas.SolicitudRecibida : TablasReplicadas.SolicitudRed;
        var dueno = await Filas.DuenoAsync(sql, destino, carga.SolicitudId, ct);
        if (dueno is { } d && d.Empresa != sobre.EmpresaId)
        {
            return Ajena("inv.solicitud_red", carga.SolicitudId);
        }

        var ocurrio = Utiles.Truncar(carga.Ocurrio);
        var motivo = carga.Motivo is { Length: > 0 } m ? m[..Math.Min(m.Length, sobre.Tipo == EventosDeInventarios.SolicitudRedRegistrada ? 500 : 200)] : null;
        if (sobre.Tipo == EventosDeInventarios.SolicitudRedRegistrada)
        {
            if (dueno is null && await RegistrarSolicitudAsync(sobre, carga, motivo, ocurrio, filas, ct) is { } falla)
            {
                return falla;
            }
        }
        else
        {
            if (dueno is null)
            {
                return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("inv.solicitud_red", carga.SolicitudId));
            }

            if (!rechazo && filas is { } delDestino)
            {
                // IT-840: la solicitud cancelada tal como la publicó su sucursal; solo avanza si sigue solicitada.
                var estadoGuardado = await sql.ListarAsync(
                    "SELECT estado FROM inv_solicitud_red WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => l.GetString(0), ct,
                    ("@id", carga.SolicitudId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
                if (estadoGuardado.Count == 1 && estadoGuardado[0] == "solicitada")
                {
                    _ = await Filas.ActualizarAsync(
                        sql, TablasReplicadas.SolicitudRed,
                        TablasDeInventariosConFilas.Valores(TablasReplicadas.SolicitudRed, CoherenciaDeInventariosConFilas.Lista(delDestino, TablasReplicadas.SolicitudRed.Nombre).Single(), sobre), ct);
                }

                return await solicitudes.AplicarAsync(sobre.EmpresaId, receptor, sobre, ct);
            }

            var asignacion = rechazo ? "estado = 'rechazada', rechazo_motivo = @m" : "estado = 'cancelada', cancelacion_motivo = @m, resuelto_en = @en";
            _ = await sql.EjecutarAsync(
                $"UPDATE {destino.Nombre} SET {asignacion}, actualizado_en = @en, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'solicitada'",
                ct, ("@m", motivo), ("@en", ocurrio), ("@id", carga.SolicitudId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        }

        return await solicitudes.AplicarAsync(sobre.EmpresaId, receptor, sobre, ct);
    }

    private async Task<ResultadoDeAplicacion?> RegistrarSolicitudAsync(SobreDeEvento sobre, CargaSolicitudRed carga, string? motivo, DateTimeOffset ocurrio, JsonElement? filas, CancellationToken ct)
    {
        if (await RequiereAsync(sobre, TablasReplicadas.Almacen, "inv.almacen", carga.AlmacenDestinoId, ct) is { } sinAlmacen)
        {
            return sinAlmacen;
        }

        if (await RequiereConceptosAsync(sobre, [.. carga.Lineas.Select(l => l.ConceptoId)], ct) is { } sinConcepto)
        {
            return sinConcepto;
        }

        if (filas is { } delDestino)
        {
            // IT-840: la solicitud y sus líneas con los identificadores y los campos de la sucursal que la hizo.
            _ = await Filas.InsertarAsync(
                sql, TablasReplicadas.SolicitudRed,
                TablasDeInventariosConFilas.Valores(TablasReplicadas.SolicitudRed, CoherenciaDeInventariosConFilas.Lista(delDestino, TablasReplicadas.SolicitudRed.Nombre).Single(), sobre), ct);
            var lineasIds = new List<Guid>();
            foreach (var linea in CoherenciaDeInventariosConFilas.Lista(delDestino, TablasReplicadas.SolicitudRedLinea.Nombre))
            {
                var valores = TablasDeInventariosConFilas.Valores(TablasReplicadas.SolicitudRedLinea, linea, sobre);
                lineasIds.Add((Guid)valores["id"]!);
                _ = await Filas.InsertarAsync(sql, TablasReplicadas.SolicitudRedLinea, valores, ct);
            }

            return await Filas.ApuntaAFueraAsync(sql, TablasReplicadas.SolicitudRed, [carga.SolicitudId], sobre.EmpresaId, sobre.SucursalId, ct)
                || await Filas.ApuntaAFueraAsync(sql, TablasReplicadas.SolicitudRedLinea, lineasIds, sobre.EmpresaId, sobre.SucursalId, ct)
                ? Ajena("inv.solicitud_red", carga.SolicitudId)
                : null;
        }

        var actor = carga.ActorId ?? sobre.UsuarioId;
        _ = await Filas.InsertarAsync(
            sql, TablasReplicadas.SolicitudRed,
            new Dictionary<string, object?>
            {
                ["id"] = carga.SolicitudId,
                ["empresa_id"] = sobre.EmpresaId,
                ["sucursal_id"] = sobre.SucursalId,
                ["folio"] = carga.Folio,
                ["sucursal_origen_id"] = carga.SucursalOrigenId,
                ["almacen_destino_id"] = carga.AlmacenDestinoId,
                ["estado"] = "solicitada",
                ["motivo"] = motivo,
                ["solicitado_por"] = actor,
                ["solicitado_en"] = ocurrio,
                ["creado_en"] = ocurrio,
                ["creado_por"] = actor,
                ["dispositivo_id"] = sobre.DispositivoId,
                ["version"] = 1,
            },
            ct);
        foreach (var l in carga.Lineas)
        {
            _ = await Filas.InsertarAsync(
                sql, TablasReplicadas.SolicitudRedLinea,
                new Dictionary<string, object?>
                {
                    ["id"] = identificadores.Nuevo(),
                    ["empresa_id"] = sobre.EmpresaId,
                    ["sucursal_id"] = sobre.SucursalId,
                    ["solicitud_id"] = carga.SolicitudId,
                    ["concepto_id"] = l.ConceptoId,
                    ["cantidad"] = l.Cantidad,
                    ["creado_en"] = ocurrio,
                },
                ct);
        }

        return null;
    }
}
