using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// <c>GET /tablero</c> (SPEC-TAL-001 §6.1 punto 4 «Tablero»; IT-575, OC-20): las órdenes abiertas de la sucursal de la sesión por columna. Dos consultas, ninguna por tarjeta: la primera trae
/// las tarjetas con su técnico, su bahía, el total de su columna y las alertas que salen de TAL; la segunda, las refacciones que se surten de esas órdenes, cuyo faltante se pide a INV en una
/// sola llamada (K2, opcional: sin INV no hay <c>refaccionFaltante</c>). Los nombres de los técnicos, en un lote a CORE. Solo lectura.
/// </summary>
public sealed class ConsultarTablero(ComandosSql sql, IContextoOperacion contexto, IReloj reloj, IZonaDeLaSucursal zona, IUsuarios usuarios, IIntegracionOpcional<IReservas> reservas)
{
    private sealed record Fila(
        Guid Id, string Folio, string Estado, DateTimeOffset EstadoDesde, Guid ClienteId, string ClienteNombre, Guid UnidadId, string UnidadIdentificador, string UnidadDescripcion,
        string? UnidadPlaca, string? Vehiculo, DateTimeOffset? FechaPrometida, bool Complementario, bool SinAceptacion, Guid? TecnicoId, Guid? TecnicoUsuarioId, Guid? BahiaId,
        string? BahiaCodigo, string? BahiaNombre, bool PresupuestoVencido, bool Incidencia, bool TramoAbierto, int Total);

    private static string EstadosAbiertos => string.Join(", ", Tablero.Columnas.Select(c => $"'{c}'"));

    public async Task<TableroRespuesta> ConsultarAsync(FiltroDeTablero filtro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var actor = Actor.De(contexto.SesionRequerida);
        var ahora = Utiles.Truncar(reloj.Ahora);
        var hoy = await zona.FechaLocalAsync(ahora, ct);
        var p = new List<(string, object?)>
        {
            ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@ahora", ahora.UtcDateTime), ("@hoy", hoy.ToDateTime(TimeOnly.MinValue)),
            ("@tramo", ahora.AddHours(-Tablero.HorasDeTramoAbierto).UtcDateTime), ("@tope", Tablero.MaximoDeTarjetas),
        };
        var donde = $"o.empresa_id = @e AND o.sucursal_id = @s AND o.estado IN ({EstadosAbiertos})";
        if (filtro.TecnicoId is { } tecnico)
        {
            donde += " AND EXISTS (SELECT 1 FROM tal_asignacion f WHERE f.orden_id = o.id AND f.hasta IS NULL AND f.tecnico_id = @tec AND f.empresa_id = @e AND f.sucursal_id = @s)";
            p.Add(("@tec", tecnico));
        }

        if (filtro.BahiaId is { } bahia)
        {
            donde += " AND EXISTS (SELECT 1 FROM tal_asignacion f WHERE f.orden_id = o.id AND f.hasta IS NULL AND f.bahia_id = @bah AND f.empresa_id = @e AND f.sucursal_id = @s)";
            p.Add(("@bah", bahia));
        }

        if (filtro.SoloRetrasadas)
        {
            donde += " AND o.fecha_prometida < @ahora";
        }

        // Orden dentro de la columna: fecha prometida (sin fecha, al final), luego estadoDesde y el id para un orden total. Hasta 300 por columna: el tope global se aplica después,
        // así cada columna conserva su total aunque sus tarjetas no quepan.
        var orden = "o.fecha_prometida IS NULL, o.fecha_prometida, o.estado_desde, o.id";
        var filas = await sql.ListarAsync(
            "SELECT * FROM (SELECT o.id, o.folio, o.estado, o.estado_desde, o.cliente_id, o.cliente_nombre, o.unidad_id, o.unidad_identificador, o.unidad_descripcion, o.unidad_placa, "
            + "o.unidad_vehiculo, o.fecha_prometida, o.complementario_pendiente, o.sin_aceptacion, t.id AS tecnico_id, t.usuario_id, b.id AS bahia_id, b.codigo, b.nombre, "
            + "EXISTS (SELECT 1 FROM tal_presupuesto pr WHERE pr.orden_id = o.id AND pr.empresa_id = @e AND pr.sucursal_id = @s AND pr.estado = 'enviado' AND pr.vigente_hasta < @hoy) AS vencido, "
            + "EXISTS (SELECT 1 FROM tal_actividad ac WHERE ac.orden_id = o.id AND ac.empresa_id = @e AND ac.sucursal_id = @s AND ac.clase = 'incidencia') AS incidencia, "
            + "EXISTS (SELECT 1 FROM tal_actividad ac JOIN tal_actividad_tramo tr ON tr.actividad_id = ac.id WHERE ac.orden_id = o.id AND ac.empresa_id = @e AND ac.sucursal_id = @s "
            + "AND tr.empresa_id = @e AND tr.fin IS NULL AND tr.inicio < @tramo) AS tramo, "
            + "COUNT(*) OVER (PARTITION BY o.estado) AS total, "
            + $"ROW_NUMBER() OVER (PARTITION BY o.estado ORDER BY {orden}) AS fila "
            + "FROM tal_orden o "
            + "LEFT JOIN tal_asignacion a ON a.id = (SELECT v.id FROM tal_asignacion v WHERE v.orden_id = o.id AND v.hasta IS NULL AND v.papel IN ('responsable', 'diagnostico') "
            + "AND v.empresa_id = @e AND v.sucursal_id = @s ORDER BY v.papel = 'responsable' DESC, v.desde DESC, v.id LIMIT 1) "
            + "LEFT JOIN tal_tecnico t ON t.id = a.tecnico_id AND t.empresa_id = @e AND t.sucursal_id = @s "
            + "LEFT JOIN tal_bahia b ON b.id = a.bahia_id AND b.empresa_id = @e AND b.sucursal_id = @s "
            + $"WHERE {donde}) x WHERE x.fila <= @tope ORDER BY x.fecha_prometida IS NULL, x.fecha_prometida, x.estado_desde, x.id",
            l => new Fila(
                l.GetGuid(0), l.GetString(1), l.GetString(2), ComandosSql.Fecha(l, 3), l.GetGuid(4), l.GetString(5), l.GetGuid(6), l.GetString(7), l.GetString(8), Utiles.TextoONulo(l, 9),
                Utiles.TextoONulo(l, 10), ComandosSql.FechaONula(l, 11), l.GetBoolean(12), l.GetBoolean(13), Utiles.GuidONulo(l, 14), Utiles.GuidONulo(l, 15), Utiles.GuidONulo(l, 16),
                Utiles.TextoONulo(l, 17), Utiles.TextoONulo(l, 18), l.GetInt64(19) != 0, l.GetInt64(20) != 0, l.GetInt64(21) != 0, (int)l.GetInt64(22)),
            ct, [.. p]);

        // El tope global, por el orden de las columnas.
        var porColumna = filas.GroupBy(f => f.Estado).ToDictionary(g => g.Key, g => g.ToList());
        var elegidas = Tablero.Columnas.SelectMany(c => porColumna.GetValueOrDefault(c) ?? []).Take(Tablero.MaximoDeTarjetas).ToList();
        var truncado = porColumna.Values.Sum(v => v[0].Total) > elegidas.Count;
        var faltantes = await ConFaltanteAsync(actor, [.. elegidas.Select(f => f.Id)], ct);
        var nombres = await usuarios.ObtenerAsync(elegidas.Where(f => f.TecnicoUsuarioId is not null).Select(f => f.TecnicoUsuarioId!.Value).Distinct(), ct);

        var columnas = new List<ColumnaDeTablero>();
        foreach (var estado in Tablero.Columnas)
        {
            var total = porColumna.TryGetValue(estado, out var deEstado) ? deEstado[0].Total : 0;
            if (total == 0 && !Tablero.SiempreVisible(estado))
            {
                continue;
            }

            var tarjetas = elegidas.Where(f => f.Estado == estado).Select(f => new TarjetaDeTablero(
                f.Id, f.Folio, new UnidadDeTarjeta(f.UnidadId, f.UnidadIdentificador, f.UnidadDescripcion, f.UnidadPlaca), f.Vehiculo, new ReferenciaDeTercero(f.ClienteId, f.ClienteNombre),
                f.TecnicoId is { } t ? new ReferenciaDeTercero(t, f.TecnicoUsuarioId is { } u && nombres.TryGetValue(u, out var n) ? n.Nombre : string.Empty) : null,
                f.BahiaId is { } b ? new BahiaDeTarjeta(b, f.BahiaCodigo ?? string.Empty, f.BahiaNombre ?? string.Empty) : null, f.FechaPrometida, Tablero.DiasEnEstado(ahora, f.EstadoDesde),
                Tablero.Alertas(
                    Tablero.Retrasada(ahora, f.FechaPrometida), f.Complementario, f.SinAceptacion, f.PresupuestoVencido, faltantes.Contains(f.Id), f.Incidencia, f.TramoAbierto))).ToList();
            columnas.Add(new ColumnaDeTablero(EstadosDeOrden.ACamelCase(estado), total, tarjetas));
        }

        return new TableroRespuesta(ahora, truncado, columnas);
    }

    /// <summary>Las órdenes con alguna refacción por surtir (modelo común B): pendiente mayor que lo reservado en INV. Sin INV, ninguna.</summary>
    private async Task<HashSet<Guid>> ConFaltanteAsync(Actor actor, IReadOnlyList<Guid> ordenes, CancellationToken ct)
    {
        var conFaltante = new HashSet<Guid>();
        var inv = ordenes.Count == 0 ? null : await reservas.ObtenerAsync(ct);
        if (inv is null)
        {
            return conFaltante;
        }

        var nombres = ordenes.Select((_, i) => $"@o{i}").ToList();
        var lineas = await sql.ListarAsync(
            "SELECT id, orden_id, cantidad_autorizada, cantidad_consumida, cantidad_no_requerida FROM tal_orden_linea "
            + $"WHERE empresa_id = @e AND sucursal_id = @s AND orden_id IN ({string.Join(", ", nombres)}) AND estado = 'autorizada' AND tipo = 'refaccion' AND maneja_existencias = 1 "
            + "AND almacen_id IS NOT NULL",
            l => (Id: l.GetGuid(0), Orden: l.GetGuid(1), Pendiente: SurtidoDeOrden.Pendiente(l.GetDecimal(2), l.GetDecimal(3), l.GetDecimal(4))),
            ct, [("@e", actor.EmpresaId), ("@s", actor.SucursalId), .. ordenes.Select((o, i) => (nombres[i], (object?)o))]);
        var conPendiente = lineas.Where(l => l.Pendiente > 0m).ToList();
        if (conPendiente.Count == 0)
        {
            return conFaltante;
        }

        var consultadas = await inv.ConsultarDeDocumentosAsync(EsperaDeRefacciones.OrigenDeReserva, [.. conPendiente.Select(l => l.Orden).Distinct()], ct);
        foreach (var l in conPendiente)
        {
            var reservada = consultadas.GetValueOrDefault(l.Id) is { Estado: EsperaDeRefacciones.EstadoActiva } r ? r.Pendiente : 0m;
            if (SurtidoDeOrden.Faltante(l.Pendiente, reservada) > 0m)
            {
                _ = conFaltante.Add(l.Orden);
            }
        }

        return conFaltante;
    }
}
