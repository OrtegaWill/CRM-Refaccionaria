using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

public sealed record VerificacionDto(Guid Id, DateTimeOffset IniciadaEn, DateTimeOffset TerminadaEn, int SaldosRevisados, int Diferencias);

/// <summary>Lo guardado en el saldo y lo que suma su origen.</summary>
public sealed record CifrasDeVerificacion(
    decimal Existencia, decimal SumaDeMovimientos, decimal Reservado, decimal SumaDeReservas, decimal EnTransito, decimal SumaDeTransito)
{
    public bool Coincide => Existencia == SumaDeMovimientos && Reservado == SumaDeReservas && EnTransito == SumaDeTransito;
}

public sealed record DiferenciaConsultadaDto(
    Guid ConceptoId, string Codigo, string Nombre, Guid AlmacenId, string AlmacenNombre, CifrasDeVerificacion Detectado, CifrasDeVerificacion Vigente, bool Persiste);

/// <summary><c>verificacion</c> viaja en <c>null</c> cuando la sucursal nunca se ha verificado.</summary>
public sealed record VerificacionConsultadaDto(
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.Never)] VerificacionDto? Verificacion,
    IReadOnlyList<DiferenciaConsultadaDto> Datos);

public sealed record LineaARecalcular(Guid? ConceptoId, Guid? AlmacenId);

/// <summary>Cuerpo de <c>POST /inv/verificaciones/recalcular</c>. No lleva cantidades: salen del origen (BR-INV-002).</summary>
public sealed record PeticionDeRecalculo(IReadOnlyList<LineaARecalcular?>? Lineas, string? Motivo);

public sealed record CifrasDeSaldoDto(decimal Existencia, decimal Reservado, decimal EnTransito);

public sealed record LineaRecalculadaDto(
    Guid ConceptoId, string Codigo, string Nombre, Guid AlmacenId, bool Recalculado, CifrasDeSaldoDto Antes, CifrasDeSaldoDto Despues, bool DisponibleNegativo);

public sealed record RecalculoDto(IReadOnlyList<LineaRecalculadaDto> Lineas);

/// <summary>Lo que suma el origen de un par producto y almacén. Cada llamada es una sola lectura: con <c>READ COMMITTED</c> ve lo confirmado hasta ese momento.</summary>
internal static class OrigenDeSaldo
{
    public static async Task<CifrasDeSaldoDto> SumarAsync(ComandosSql sql, Guid empresa, Guid sucursal, Guid concepto, Guid almacen, CancellationToken ct) =>
        (await sql.ListarAsync(
            """
            SELECT
              (SELECT COALESCE(SUM(sentido * cantidad), 0) FROM inv_movimiento WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a),
              (SELECT COALESCE(SUM(cantidad - cantidad_consumida), 0) FROM inv_reserva WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a AND estado = 'activa'),
              (SELECT COALESCE(SUM(l.cantidad_enviada - l.cantidad_recibida - l.cantidad_danada - l.cantidad_liberada), 0)
                 FROM inv_traspaso_linea l JOIN inv_traspaso t ON t.id = l.traspaso_id
                 WHERE t.empresa_id = @e AND t.sucursal_id = @s AND t.almacen_destino_id = @a AND l.concepto_id = @c)
            """,
            l => new CifrasDeSaldoDto(l.GetDecimal(0), l.GetDecimal(1), l.GetDecimal(2)),
            ct, ("@e", empresa), ("@s", sucursal), ("@c", concepto), ("@a", almacen)))[0];
}

/// <summary>La última verificación de la sucursal de la sesión y cómo están hoy los pares que detectó (enmienda H-40, FR-INV-005). Sin costos.</summary>
public sealed class ConsultarVerificacion(ComandosSql sql, IConceptos conceptos)
{
    private sealed record Fila(VerificacionDto Verificacion, string? Detalle);

    public async Task<Resultado<VerificacionConsultadaDto>> UltimaAsync(SesionActual sesion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return Resultado.Correcto(await LeerAsync(sesion, null, ct));
    }

    internal async Task<VerificacionConsultadaDto> LeerAsync(SesionActual sesion, Guid? id, CancellationToken ct)
    {
        var fila = await sql.PrimeroAsync(
            "SELECT id, iniciada_en, terminada_en, saldos_revisados, diferencias, detalle FROM inv_verificacion "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND (@id IS NULL OR id = @id) ORDER BY iniciada_en DESC, id DESC LIMIT 1",
            l => new Fila(new VerificacionDto(l.GetGuid(0), ComandosSql.Fecha(l, 1), ComandosSql.Fecha(l, 2), l.GetInt32(3), l.GetInt32(4)), Lectura.TextoONulo(l, 5)),
            ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@id", id));
        if (fila is null)
        {
            return new VerificacionConsultadaDto(null, []);
        }

        // El detalle lleva los nombres del registro DiferenciaDeSaldo, también en las filas anteriores a la enmienda.
        var detalle = fila.Detalle is null ? [] : JsonSerializer.Deserialize<List<DiferenciaDeSaldo>>(fila.Detalle) ?? [];
        var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. detalle.Select(d => d.ConceptoId).Distinct()], ct);
        var almacenes = (await sql.ListarAsync(
                "SELECT id, nombre FROM inv_almacen WHERE empresa_id = @e AND sucursal_id = @s", l => (Id: l.GetGuid(0), Nombre: l.GetString(1)), ct,
                ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))
            .ToDictionary(a => a.Id, a => a.Nombre);

        var datos = new List<DiferenciaConsultadaDto>(detalle.Count);
        foreach (var d in detalle)
        {
            var guardado = await sql.ListarAsync(
                "SELECT existencia, reservado, en_transito FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a",
                l => new CifrasDeSaldoDto(l.GetDecimal(0), l.GetDecimal(1), l.GetDecimal(2)), ct,
                ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", d.ConceptoId), ("@a", d.AlmacenId));
            var saldo = guardado.Count == 0 ? new CifrasDeSaldoDto(0, 0, 0) : guardado[0];
            var origen = await OrigenDeSaldo.SumarAsync(sql, sesion.EmpresaId, sesion.SucursalId, d.ConceptoId, d.AlmacenId, ct);
            var vigente = new CifrasDeVerificacion(saldo.Existencia, origen.Existencia, saldo.Reservado, origen.Reservado, saldo.EnTransito, origen.EnTransito);
            var concepto = resumenes.GetValueOrDefault(d.ConceptoId);
            datos.Add(new DiferenciaConsultadaDto(
                d.ConceptoId, concepto?.Codigo ?? string.Empty, concepto?.Nombre ?? string.Empty, d.AlmacenId, almacenes.GetValueOrDefault(d.AlmacenId, string.Empty),
                new CifrasDeVerificacion(d.Existencia, d.SumaDeMovimientos, d.Reservado, d.SumaDeReservas, d.EnTransito, d.SumaDeTransito), vigente, !vigente.Coincide));
        }

        return new VerificacionConsultadaDto(fila.Verificacion, datos);
    }
}

/// <summary>Verifica ahora la sucursal de la sesión: guarda la fila y no cambia ningún saldo.</summary>
public sealed class VerificarAhora(IConexionOperacion operacion, TareasDeInventarios tareas, ConsultarVerificacion consulta)
{
    public Task<Resultado<VerificacionConsultadaDto>> EjecutarAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var resultado = await tareas.VerificarSucursalAsync(sesion.EmpresaId, sesion.SucursalId, ct);
                return Resultado.Correcto(await consulta.LeerAsync(sesion, resultado.Id, ct));
            },
            cancelacion);
    }
}

/// <summary>
/// Deja el saldo igual a su origen (enmienda H-40 de SPEC-INV-001). No recibe cantidades ni toca movimientos, reservas, traspasos, costo ni negativos
/// (BR-INV-001 y 002). Bloqueo: el almacén compartido (lo mismo que el libro, para no cruzarse con quien abre un conteo) y las filas de saldo por producto y
/// almacén ascendentes; no toma <c>inv_costo</c>. La suma se hace después de bloquear. Todo o nada.
/// </summary>
public sealed class RecalcularSaldos(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public const int LineasMaximas = 100;

    private sealed record Saldo(Guid Id, CifrasDeSaldoDto Cifras);

    public Task<Resultado<RecalculoDto>> EjecutarAsync(SesionActual sesion, PeticionDeRecalculo datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(operacion, ct => AplicarAsync(sesion, datos, ct), cancelacion);
    }

    private async Task<Resultado<RecalculoDto>> AplicarAsync(SesionActual sesion, PeticionDeRecalculo datos, CancellationToken ct)
    {
        var errores = new List<DetalleError>();
        var motivo = Validacion.Texto("motivo", datos.Motivo, 200, errores);
        var pares = new List<(Guid Concepto, Guid Almacen)>();
        if (datos.Lineas is not { Count: > 0 and <= LineasMaximas })
        {
            errores.Add(new DetalleError("lineas", "Debe llevar de 1 a 100 líneas."));
        }
        else
        {
            for (var i = 0; i < datos.Lineas.Count; i++)
            {
                if (datos.Lineas[i] is not { ConceptoId: { } concepto, AlmacenId: { } almacen })
                {
                    errores.Add(new DetalleError($"lineas[{i}]", "Lleva conceptoId y almacenId."));
                }
                else if (pares.Contains((concepto, almacen)))
                {
                    errores.Add(new DetalleError($"lineas[{i}]", "El producto y el almacén ya están en otra línea."));
                }
                else
                {
                    pares.Add((concepto, almacen));
                }
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<RecalculoDto>(ErroresInventarios.DatosInvalidos(errores));
        }

        var porBloqueo = pares.OrderBy(p => p.Concepto, Comparer<Guid>.Create(Utiles.Comparar)).ThenBy(p => p.Almacen, Comparer<Guid>.Create(Utiles.Comparar)).ToList();
        var productos = porBloqueo.Select(p => p.Concepto).Distinct().ToList();
        var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, productos, ct);
        if (productos.Any(p => !resumenes.ContainsKey(p)))
        {
            return Resultado.Fallo<RecalculoDto>(ErroresInventarios.NoExiste());
        }

        // Un almacén desactivado también se recalcula.
        foreach (var almacen in porBloqueo.Select(p => p.Almacen).Distinct().Order(Comparer<Guid>.Create(Utiles.Comparar)))
        {
            var existe = await sql.ListarAsync(
                "SELECT id FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s FOR SHARE", l => l.GetGuid(0), ct,
                ("@a", almacen), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
            if (existe.Count == 0)
            {
                return Resultado.Fallo<RecalculoDto>(ErroresInventarios.NoExiste());
            }
        }

        var saldos = new Dictionary<(Guid, Guid), Saldo?>();
        foreach (var par in porBloqueo)
        {
            var saldo = await BloquearAsync(sesion, par.Concepto, par.Almacen, ct);
            if (saldo is null)
            {
                if (!await TieneOrigenAsync(sesion, par.Concepto, par.Almacen, ct))
                {
                    return Resultado.Fallo<RecalculoDto>(ErroresInventarios.NoExiste());
                }

                // La fila que falta se crea solo si hay algo que escribir en ella.
                var previo = await OrigenDeSaldo.SumarAsync(sql, sesion.EmpresaId, sesion.SucursalId, par.Concepto, par.Almacen, ct);
                if (previo != new CifrasDeSaldoDto(0, 0, 0))
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en, version) "
                        + "VALUES (@id, @e, @s, @c, @a, 0, 0, 0, @ahora, 1) ON DUPLICATE KEY UPDATE version = version",
                        ct, ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", par.Concepto), ("@a", par.Almacen), ("@ahora", Utiles.Truncar(reloj.Ahora)));
                    saldo = await BloquearAsync(sesion, par.Concepto, par.Almacen, ct);
                }
            }

            saldos[par] = saldo;
        }

        // Con los saldos bloqueados se vuelve a sumar y se revisa todo antes de escribir nada.
        var cambios = new List<((Guid Concepto, Guid Almacen) Par, Saldo Saldo, CifrasDeSaldoDto Origen)>();
        foreach (var par in porBloqueo)
        {
            if (saldos[par] is not { } saldo)
            {
                continue;
            }

            var origen = await OrigenDeSaldo.SumarAsync(sql, sesion.EmpresaId, sesion.SucursalId, par.Concepto, par.Almacen, ct);
            if (origen.Reservado < 0 || origen.EnTransito < 0)
            {
                return Resultado.Fallo<RecalculoDto>(ErroresInventarios.VerificacionOrigenInconsistente());
            }

            if (origen != saldo.Cifras)
            {
                cambios.Add((par, saldo, origen));
            }
        }

        foreach (var (par, saldo, origen) in cambios.Where(c => c.Origen.Existencia != c.Saldo.Cifras.Existencia))
        {
            var conteo = await sql.ListarAsync(
                "SELECT c.id, c.folio, c.estado FROM inv_conteo c JOIN inv_conteo_linea l ON l.conteo_id = c.id "
                + "WHERE c.empresa_id = @e AND c.sucursal_id = @s AND c.almacen_id = @a AND c.estado IN ('abierto', 'cerrado') AND l.concepto_id = @c LIMIT 1",
                l => (Id: l.GetGuid(0), Folio: l.GetString(1), Estado: l.GetString(2)), ct,
                ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", par.Almacen), ("@c", par.Concepto));
            if (conteo.Count > 0)
            {
                return Resultado.Fallo<RecalculoDto>(ErroresInventarios.VerificacionProductoEnConteo(conteo[0].Id, conteo[0].Folio, conteo[0].Estado));
            }
        }

        var actor = Actor.De(sesion);
        var ahora = Utiles.Truncar(reloj.Ahora);
        foreach (var (par, saldo, origen) in cambios)
        {
            var ultimo = (await sql.ListarAsync(
                    "SELECT id FROM inv_movimiento WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a ORDER BY secuencia DESC LIMIT 1",
                    l => l.GetGuid(0), ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", par.Concepto), ("@a", par.Almacen)))
                .Select(g => (Guid?)g).FirstOrDefault();
            _ = await sql.EjecutarAsync(
                "UPDATE inv_saldo SET existencia = @x, reservado = @r, en_transito = @t, ultimo_movimiento_id = @m, actualizado_en = @ahora, version = version + 1 "
                + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                ct, ("@x", origen.Existencia), ("@r", origen.Reservado), ("@t", origen.EnTransito), ("@m", ultimo), ("@ahora", ahora), ("@id", saldo.Id),
                ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
            await registro.BitacoraAsync(
                "inv_saldo", saldo.Id, "recalcular",
                new Dictionary<string, object?> { ["existencia"] = saldo.Cifras.Existencia, ["reservado"] = saldo.Cifras.Reservado, ["enTransito"] = saldo.Cifras.EnTransito },
                new Dictionary<string, object?> { ["existencia"] = origen.Existencia, ["reservado"] = origen.Reservado, ["enTransito"] = origen.EnTransito, ["motivo"] = motivo }, ct);
            await registro.EventoAsync(
                actor, EventosDeInventarios.SaldoRecalculado,
                new
                {
                    saldoId = saldo.Id,
                    conceptoId = par.Concepto,
                    almacenId = par.Almacen,
                    antes = ParaEvento(saldo.Cifras),
                    despues = ParaEvento(origen),
                    ultimoMovimientoId = ultimo,
                    motivo,
                    recalculadoEn = ahora,
                },
                ct);
        }

        // La respuesta va en el orden en que se pidió.
        var lineas = pares.Select(par =>
        {
            var cambio = cambios.Where(c => c.Par == par).Select(c => ((CifrasDeSaldoDto Antes, CifrasDeSaldoDto Despues)?)(c.Saldo.Cifras, c.Origen)).FirstOrDefault();
            var igual = saldos[par]?.Cifras ?? new CifrasDeSaldoDto(0, 0, 0);
            var (antes, despues) = cambio ?? (igual, igual);
            return new LineaRecalculadaDto(
                par.Concepto, resumenes[par.Concepto].Codigo, resumenes[par.Concepto].Nombre, par.Almacen, cambio is not null, antes, despues, despues.Existencia - despues.Reservado < 0);
        }).ToList();
        return Resultado.Correcto(new RecalculoDto(lineas));
    }

    private static object ParaEvento(CifrasDeSaldoDto c) =>
        new { existencia = Utiles.Cuatro(c.Existencia), reservado = Utiles.Cuatro(c.Reservado), enTransito = Utiles.Cuatro(c.EnTransito) };

    private Task<Saldo?> BloquearAsync(SesionActual sesion, Guid concepto, Guid almacen, CancellationToken ct) =>
        sql.PrimeroAsync(
            "SELECT id, existencia, reservado, en_transito FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a FOR UPDATE",
            l => new Saldo(l.GetGuid(0), new CifrasDeSaldoDto(l.GetDecimal(1), l.GetDecimal(2), l.GetDecimal(3))), ct,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", concepto), ("@a", almacen));

    private async Task<bool> TieneOrigenAsync(SesionActual sesion, Guid concepto, Guid almacen, CancellationToken ct) =>
        (await sql.ListarAsync(
            """
            SELECT
              EXISTS (SELECT 1 FROM inv_movimiento WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a)
              OR EXISTS (SELECT 1 FROM inv_reserva WHERE empresa_id = @e AND sucursal_id = @s AND concepto_id = @c AND almacen_id = @a)
              OR EXISTS (SELECT 1 FROM inv_traspaso_linea l JOIN inv_traspaso t ON t.id = l.traspaso_id
                         WHERE t.empresa_id = @e AND t.sucursal_id = @s AND t.almacen_destino_id = @a AND l.concepto_id = @c)
            """,
            l => Convert.ToInt64(l.GetValue(0), System.Globalization.CultureInfo.InvariantCulture), ct,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", concepto), ("@a", almacen)))[0] != 0;
}
