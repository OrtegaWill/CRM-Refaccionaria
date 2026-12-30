using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>Reglas de forma que comparten las entradas y las salidas que llegan por contrato en proceso.</summary>
internal static class ValidacionDeMovimientos
{
    public static readonly HashSet<string> TiposDeEntrada =
    [
        TiposDeMovimiento.EntradaCompra, TiposDeMovimiento.EntradaDevolucionCliente, TiposDeMovimiento.EntradaDevolucionTaller, TiposDeMovimiento.EntradaTraspaso, TiposDeMovimiento.EntradaApertura,
    ];

    public static readonly HashSet<string> TiposDeSalida =
    [
        TiposDeMovimiento.SalidaVenta, TiposDeMovimiento.SalidaMerma, TiposDeMovimiento.SalidaDevolucionProveedor, TiposDeMovimiento.SalidaTraspaso, TiposDeMovimiento.SalidaConsumoOrden,
    ];

    public static void Origen(string campo, OrigenDocumento? origen, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (origen is null || string.IsNullOrWhiteSpace(origen.Tipo) || origen.Tipo.Length > 60 || origen.DocumentoId == Guid.Empty || origen.LineaId == Guid.Empty)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio: tipo (60 caracteres como máximo), documento y línea."));
        }
    }

    public static void Tipo(string campo, string? tipo, HashSet<string> admitidos, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(admitidos);
        ArgumentNullException.ThrowIfNull(errores);
        if (tipo is null || !admitidos.Contains(tipo))
        {
            errores.Add(new DetalleError(campo, "El tipo de movimiento no es válido para esta operación."));
        }
    }
}

/// <summary>Los contratos de movimientos por documento (SPEC-INV-001 §5.1). Se llaman dentro de la transacción del documento que los usa.</summary>
public sealed class MovimientosPorDocumento(IContextoOperacion contexto, ComandosSql sql, IConexionOperacion operacion, LibroDeMovimientos libro) : IMovimientosPorDocumento
{
    public async Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> RegistrarEntradasAsync(IReadOnlyList<EntradaDeInventario> entradas, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        var errores = new List<DetalleError>();
        var solicitudes = new List<SolicitudDeMovimiento>();
        for (var i = 0; i < entradas.Count; i++)
        {
            var e = entradas[i];
            ValidacionDeMovimientos.Origen($"entradas[{i}].origen", e.Origen, errores);
            ValidacionDeMovimientos.Tipo($"entradas[{i}].tipo", e.Tipo, ValidacionDeMovimientos.TiposDeEntrada, errores);
            var cantidad = Validacion.CantidadPositiva($"entradas[{i}].cantidad", e.Cantidad, errores);
            var costo = Validacion.Costo($"entradas[{i}].costoUnitario", e.CostoUnitario, errores);
            if (errores.Count == 0)
            {
                solicitudes.Add(new SolicitudDeMovimiento
                {
                    Origen = e.Origen,
                    Tipo = e.Tipo,
                    Sentido = 1,
                    ConceptoId = e.ConceptoId,
                    AlmacenId = e.AlmacenId,
                    Cantidad = cantidad,
                    CostoUnitario = costo,
                });
            }
        }

        return errores.Count > 0 ? Resultado.Fallo<IReadOnlyList<ResultadoMovimiento>>(ErroresInventarios.DatosInvalidos(errores)) : await AplicarAsync(solicitudes, cancelacion);
    }

    public async Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> RegistrarSalidasAsync(IReadOnlyList<SalidaDeInventario> salidas, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(salidas);
        var errores = new List<DetalleError>();
        var solicitudes = new List<SolicitudDeMovimiento>();
        for (var i = 0; i < salidas.Count; i++)
        {
            var s = salidas[i];
            ValidacionDeMovimientos.Origen($"salidas[{i}].origen", s.Origen, errores);
            ValidacionDeMovimientos.Tipo($"salidas[{i}].tipo", s.Tipo, ValidacionDeMovimientos.TiposDeSalida, errores);
            var cantidad = Validacion.CantidadPositiva($"salidas[{i}].cantidad", s.Cantidad, errores);
            if (errores.Count == 0)
            {
                solicitudes.Add(new SolicitudDeMovimiento
                {
                    Origen = s.Origen,
                    Tipo = s.Tipo,
                    Sentido = -1,
                    ConceptoId = s.ConceptoId,
                    AlmacenId = s.AlmacenId,
                    Cantidad = cantidad,
                    AutorizacionId = s.AutorizacionId,
                    PermiteNegativo = s.PermiteNegativo,
                });
            }
        }

        return errores.Count > 0 ? Resultado.Fallo<IReadOnlyList<ResultadoMovimiento>>(ErroresInventarios.DatosInvalidos(errores)) : await AplicarAsync(solicitudes, cancelacion);
    }

    private async Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> AplicarAsync(List<SolicitudDeMovimiento> solicitudes, CancellationToken cancelacion)
    {
        if (solicitudes.Count == 0)
        {
            return Resultado.Correcto<IReadOnlyList<ResultadoMovimiento>>([]);
        }

        ExigirTransaccion(operacion);
        var unidad = libro.Nueva(Actor.De(contexto.SesionRequerida));
        var bloqueo = await unidad.BloquearAsync(solicitudes.Select(s => (s.ConceptoId, s.AlmacenId)), true, cancelacion);
        if (!bloqueo.EsCorrecto)
        {
            return Resultado.Fallo<IReadOnlyList<ResultadoMovimiento>>(bloqueo.Error!);
        }

        var resultados = new List<ResultadoMovimiento>();
        foreach (var solicitud in solicitudes)
        {
            var aplicado = await unidad.AplicarAsync(solicitud, cancelacion);
            if (!aplicado.EsCorrecto)
            {
                return Resultado.Fallo<IReadOnlyList<ResultadoMovimiento>>(aplicado.Error!);
            }

            resultados.Add(aplicado.Valor.Resultado);
        }

        await unidad.GuardarAsync(cancelacion);
        return Resultado.Correcto<IReadOnlyList<ResultadoMovimiento>>(resultados);
    }

    public async Task<Resultado<ResultadoMovimiento>> CompensarAsync(Guid movimientoOriginalId, OrigenDocumento origenQueCompensa, string tipo, decimal? cantidad, CancellationToken cancelacion, Guid? almacenDestinoId = null)
    {
        ExigirTransaccion(operacion);
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        ValidacionDeMovimientos.Origen("origenQueCompensa", origenQueCompensa, errores);
        if (cantidad is not null)
        {
            _ = Validacion.CantidadPositiva("cantidad", cantidad, errores);
        }

        var sentido = tipo is null ? null : TiposDeMovimiento.SentidoDe(tipo);
        if (sentido is null || tipo == TiposDeMovimiento.AjusteConteo)
        {
            errores.Add(new DetalleError("tipo", "El tipo de movimiento no es válido para compensar."));
        }

        if (almacenDestinoId is not null && sentido != 1)
        {
            errores.Add(new DetalleError("almacenDestinoId", "Solo una compensación que es una entrada puede ir a otro almacén."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.DatosInvalidos(errores));
        }

        var original = await sql.PrimeroAsync(
            "SELECT concepto_id, almacen_id, sentido, cantidad, costo_unitario, tipo FROM inv_movimiento WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            l => new Original(l.GetGuid(0), l.GetGuid(1), l.GetInt32(2), l.GetDecimal(3), l.GetDecimal(4), l.GetString(5)),
            cancelacion, ("@id", movimientoOriginalId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (original is null)
        {
            return Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.MovimientoNoExiste());
        }

        if (sentido != -original.Sentido)
        {
            return Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.DatoInvalido("tipo", "Un movimiento se compensa con uno de sentido contrario."));
        }

        if (!TiposDeMovimiento.CompensaA(original.Tipo, tipo!))
        {
            return Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.DatoInvalido("tipo", $"Un movimiento «{original.Tipo}» no se compensa con «{tipo}»."));
        }

        var unidad = libro.Nueva(actor);
        var destino = almacenDestinoId ?? original.AlmacenId;
        // Hacia otro almacén solo se bloquea (y exige activo) el destino: el original puede haberse desactivado. Sin destino, todo igual.
        var bloqueo = await unidad.BloquearAsync([(original.ConceptoId, destino)], true, cancelacion);
        if (!bloqueo.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoMovimiento>(bloqueo.Error!);
        }

        // Repetir la compensación (con cantidad o sin ella) devuelve el movimiento que ya produjo, antes de volver a medir lo que queda por compensar (BR-INV-009). Si lo que
        // se repite es otro original, otro almacén o otra cantidad, no es la misma operación.
        var previo = await sql.PrimeroAsync(
            "SELECT id, compensa_a_id, almacen_id, cantidad, sentido, costo_unitario, existencia_resultante, costo_promedio_resultante FROM inv_movimiento "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND origen_tipo = @ot AND origen_id = @oi AND origen_linea_id = @ol AND tipo = @t",
            l => new Previo(l.GetGuid(0), Lectura.GuidONulo(l, 1), l.GetGuid(2), l.GetDecimal(3), l.GetInt32(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDecimal(7)),
            cancelacion, ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@ot", origenQueCompensa.Tipo), ("@oi", origenQueCompensa.DocumentoId), ("@ol", origenQueCompensa.LineaId), ("@t", tipo!));
        if (previo is not null)
        {
            return previo.CompensaAId == movimientoOriginalId && previo.AlmacenId == destino && (cantidad is null || cantidad == previo.Cantidad)
                ? Resultado.Correcto(new ResultadoMovimiento(previo.Id, tipo!, previo.Sentido, previo.Cantidad, previo.Costo, previo.Existencia, true, previo.Promedio))
                : Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.OrigenConDatosDistintos());
        }

        var compensado = Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(cantidad), 0) FROM inv_movimiento WHERE empresa_id = @e AND sucursal_id = @s AND compensa_a_id = @id", cancelacion,
                ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@id", movimientoOriginalId)),
            System.Globalization.CultureInfo.InvariantCulture);
        var resto = original.Cantidad - compensado;
        if (resto <= 0 || (cantidad ?? resto) > resto)
        {
            return Resultado.Fallo<ResultadoMovimiento>(ErroresInventarios.CompensacionExcede());
        }

        var cantidadACompensar = cantidad ?? resto;
        var esEntrada = sentido == 1;
        if (!esEntrada)
        {
            var afecta = await AfectaReservasAsync(actor, original.ConceptoId, destino, cantidadACompensar, cancelacion);
            if (afecta is not null)
            {
                return Resultado.Fallo<ResultadoMovimiento>(afecta);
            }
        }

        var aplicado = await unidad.AplicarAsync(
            new SolicitudDeMovimiento
            {
                Origen = origenQueCompensa,
                Tipo = tipo!,
                Sentido = sentido!.Value,
                ConceptoId = original.ConceptoId,
                AlmacenId = destino,
                Cantidad = cantidadACompensar,

                // Una entrada compensatoria va al costo del original; una salida compensatoria, al promedio vigente (DEC-122 punto 5).
                CostoUnitario = esEntrada ? original.Costo : null,
                CompensaAId = movimientoOriginalId,
                PermiteNegativo = false,
                ValidaExistencia = true,
            },
            cancelacion);
        if (!aplicado.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoMovimiento>(aplicado.Error!);
        }

        await unidad.GuardarAsync(cancelacion);
        return Resultado.Correcto(aplicado.Valor.Resultado);
    }

    /// <summary>
    /// R26-1: una salida compensatoria no deja la existencia debajo de lo reservado (BR-INV-004). Se mide con el saldo bloqueado, que la unidad ya tomó. Lo que dejaría la
    /// existencia debajo de cero no se contesta aquí: sigue siendo BR-INV-006 (R26-5).
    /// </summary>
    private async Task<ErrorRegla?> AfectaReservasAsync(Actor actor, Guid conceptoId, Guid almacenId, decimal cantidad, CancellationToken cancelacion)
    {
        var saldo = await sql.PrimeroAsync(
            "SELECT existencia, reservado FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a FOR UPDATE",
            l => new Apartado(l.GetDecimal(0), l.GetDecimal(1)),
            cancelacion, ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", conceptoId), ("@a", almacenId));
        if (saldo is null || saldo.Reservado <= 0 || cantidad > saldo.Existencia || cantidad <= saldo.Existencia - saldo.Reservado)
        {
            return null;
        }

        var reservas = await sql.ListarAsync(
            "SELECT id, origen_tipo, origen_id, origen_linea_id, cantidad - cantidad_consumida FROM inv_reserva "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a AND estado = 'activa' ORDER BY creado_en DESC, id DESC LIMIT 20",
            l => new ReservaAfectada(l.GetGuid(0), new OrigenDeReservaAfectada(l.GetString(1), l.GetGuid(2), l.GetGuid(3)), l.GetDecimal(4)),
            cancelacion, ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", conceptoId), ("@a", almacenId));
        return ErroresInventarios.CompensacionAfectaReservas(saldo.Existencia, saldo.Reservado, cantidad - (saldo.Existencia - saldo.Reservado), reservas);
    }

    public async Task<IReadOnlyList<ResultadoMovimiento>> PorOrigenAsync(string origenTipo, Guid documentoId, Guid? lineaId, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(origenTipo);
        var sesion = contexto.SesionRequerida;
        return await sql.ListarAsync(
            "SELECT id, tipo, sentido, cantidad, costo_unitario, existencia_resultante, costo_promedio_resultante FROM inv_movimiento "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND origen_tipo = @ot AND origen_id = @oi AND (@ol IS NULL OR origen_linea_id = @ol) ORDER BY secuencia",
            l => new ResultadoMovimiento(l.GetGuid(0), l.GetString(1), l.GetInt32(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), true, l.GetDecimal(6)),
            cancelacion, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@ot", origenTipo), ("@oi", documentoId), ("@ol", lineaId));
    }

    private sealed record Apartado(decimal Existencia, decimal Reservado);

    private sealed record Previo(Guid Id, Guid? CompensaAId, Guid AlmacenId, decimal Cantidad, int Sentido, decimal Costo, decimal Existencia, decimal Promedio);

    private sealed record Original(Guid ConceptoId, Guid AlmacenId, int Sentido, decimal Cantidad, decimal Costo, string Tipo);

    internal static void ExigirTransaccion(IConexionOperacion operacion)
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("El contrato de inventarios se llama dentro de la transacción del documento que lo usa (SPEC-INV-001 §5.1).");
        }
    }
}

/// <summary>Consulta de existencia para VEN, COM y TAL: lectura sin bloqueo (SPEC-INV-001 §5.1).</summary>
public sealed class ConsultaDeExistencias(IContextoOperacion contexto, ComandosSql sql) : IExistencias
{
    public async Task<Resultado<ExistenciaConsultada>> ConsultarAsync(Guid conceptoId, Guid almacenId, CancellationToken cancelacion)
    {
        var varios = await ConsultarVariosAsync(almacenId, [conceptoId], cancelacion);
        return varios.EsCorrecto ? Resultado.Correcto(varios.Valor[0]) : Resultado.Fallo<ExistenciaConsultada>(varios.Error!);
    }

    public async Task<Resultado<IReadOnlyList<ExistenciaConsultada>>> ConsultarVariosAsync(Guid almacenId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptoIds);
        var sesion = contexto.SesionRequerida;
        var existe = await sql.ContarAsync(
            "SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", cancelacion, ("@a", almacenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        if (existe == 0)
        {
            return Resultado.Fallo<IReadOnlyList<ExistenciaConsultada>>(ErroresInventarios.NoExiste());
        }

        var ids = conceptoIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return Resultado.Correcto<IReadOnlyList<ExistenciaConsultada>>([]);
        }

        var filas = await sql.ListarAsync(
            "SELECT c.concepto_id, s.existencia, s.reservado, s.en_transito FROM (SELECT @a AS almacen_id) x "
            + "JOIN inv_saldo s ON s.almacen_id = x.almacen_id AND s.empresa_id = @e AND s.sucursal_id = @s "
            + "JOIN (" + string.Join(" UNION ALL ", ids.Select((_, i) => $"SELECT @c{i} AS concepto_id")) + ") c ON c.concepto_id = s.concepto_id",
            l => (Id: l.GetGuid(0), Existencia: l.GetDecimal(1), Reservado: l.GetDecimal(2), EnTransito: l.GetDecimal(3)),
            cancelacion, [("@a", almacenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((c, i) => ($"@c{i}", (object?)c))]);
        var costos = await sql.ListarAsync(
            "SELECT concepto_id, costo_promedio FROM inv_costo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id IN (" + string.Join(", ", ids.Select((_, i) => $"@c{i}")) + ")",
            l => (Id: l.GetGuid(0), Costo: Lectura.DecimalONulo(l, 1)),
            cancelacion, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((c, i) => ($"@c{i}", (object?)c))]);
        var resultado = ids.Select(id =>
        {
            var f = filas.FirstOrDefault(x => x.Id == id);
            var costo = costos.FirstOrDefault(x => x.Id == id).Costo;
            return new ExistenciaConsultada(id, almacenId, f.Existencia, f.Reservado, Saldos.Disponible(f.Existencia, f.Reservado), f.EnTransito, costo);
        }).ToList();
        return Resultado.Correcto<IReadOnlyList<ExistenciaConsultada>>(resultado);
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> DisponibleVendibleAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptoIds);
        var sesion = contexto.SesionRequerida;
        var ids = conceptoIds.Distinct().ToList();
        var resultado = ids.ToDictionary(id => id, _ => 0m);
        if (ids.Count == 0)
        {
            return resultado;
        }

        var filas = await sql.ListarAsync(
            "SELECT s.concepto_id, SUM(s.existencia - s.reservado) FROM inv_saldo s "
            + "JOIN inv_almacen a ON a.id = s.almacen_id AND a.empresa_id = s.empresa_id AND a.sucursal_id = s.sucursal_id AND a.tipo = 'vendible' AND a.activo = 1 "
            + "WHERE s.empresa_id = @e AND s.sucursal_id = @s AND s.concepto_id IN (" + string.Join(", ", ids.Select((_, i) => $"@c{i}")) + ") GROUP BY s.concepto_id",
            l => (Id: l.GetGuid(0), Disponible: l.GetDecimal(1)),
            cancelacion, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((c, i) => ($"@c{i}", (object?)c))]);
        foreach (var (id, disponible) in filas)
        {
            resultado[id] = disponible;
        }

        return resultado;
    }
}
