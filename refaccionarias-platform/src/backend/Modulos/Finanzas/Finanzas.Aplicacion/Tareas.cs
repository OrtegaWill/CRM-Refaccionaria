using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>Una diferencia que encontró la verificación: un saldo derivado que no es lo que suma su libro.</summary>
public sealed record DiferenciaDeCobranza(string Tipo, Guid Id, decimal Saldo, decimal SaldoSegunElLibro);

public sealed record ResultadoDeVerificacionDeCobranza(Guid Id, Guid EmpresaId, int SaldosRevisados, int Diferencias);

/// <summary>Un cliente cuyo aviso de vencidos falló; su transacción se revirtió y se reintenta en la siguiente vuelta.</summary>
public sealed record FalloDeAviso(Guid EmpresaId, Guid TerceroId, Exception Error);

/// <summary>Lo que dejó una vuelta del aviso de vencidos: cuántos clientes avisó y cuáles fallaron.</summary>
public sealed record ResultadoDeAvisoDeVencidos(int Avisados, IReadOnlyList<FalloDeAviso> Fallos)
{
    /// <summary>El detalle de la ejecución de la tarea: conteos y tipos de error, sin mensajes que puedan llevar datos.</summary>
    public string Detalle => Fallos.Count == 0
        ? $"{Avisados} clientes avisados"
        : $"{Avisados} clientes avisados, {Fallos.Count} con falla ({string.Join(", ", Fallos.Select(f => f.Error.GetType().Name).Distinct())})";
}

/// <summary>
/// Tareas programadas de FIN (SPEC-FIN-001 §5.1, «Eventos publicados»): la verificación diaria de saldos y el aviso <c>fin.credito.bloqueado</c> por vencido. Corren sin sesión, por
/// empresa. La verificación detecta y reporta en <c>fin_verificacion</c>; nunca corrige un saldo ni toca el libro (BR-FIN-004).
/// </summary>
public sealed class TareasDeFinanzas(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, IParametros parametros, RegistroDeCambios registro, LibroDeCobranza libro)
{
    public const string TareaDeVerificacion = "fin.saldos.verificar";

    public const string TareaDeVencidos = "fin.credito.avisar_vencidos";

    /// <summary>
    /// Corre el aviso de vencidos y deja su ejecución: fallida si algún cliente falló, con los conteos en el detalle. Como <see cref="ITareasProgramadas.EjecutarAsync"/>, no propaga fallas;
    /// devuelve nulo si la vuelta entera falló.
    /// </summary>
    public async Task<ResultadoDeAvisoDeVencidos?> EjecutarAvisoDeVencidosAsync(ITareasProgramadas tareas, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(tareas);
        var inicio = reloj.Ahora;
        ResultadoDeAvisoDeVencidos resultado;
#pragma warning disable CA1031 // La falla queda registrada en la ejecución de la tarea; solo la parada del servidor se propaga.
        try
        {
            resultado = await AvisarClientesVencidosAsync(cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancelacion.IsCancellationRequested)
        {
            await tareas.RegistrarAsync(TareaDeVencidos, false, ex.GetType().Name, inicio, reloj.Ahora, cancelacion);
            return null;
        }
#pragma warning restore CA1031

        await tareas.RegistrarAsync(TareaDeVencidos, resultado.Fallos.Count == 0, resultado.Detalle, inicio, reloj.Ahora, cancelacion);
        return resultado;
    }

    /// <summary>Compara el saldo de cada documento por cobrar y de cada saldo a favor con la suma de su libro y deja el resultado en <c>fin_verificacion</c>.</summary>
    public async Task<IReadOnlyList<ResultadoDeVerificacionDeCobranza>> VerificarSaldosAsync(CancellationToken cancelacion)
    {
        var empresas = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT empresa_id FROM fin_documento_cobrar UNION SELECT empresa_id FROM fin_saldo_favor UNION SELECT empresa_id FROM fin_documento_pagar UNION SELECT empresa_id FROM fin_saldo_favor_proveedor", l => l.GetGuid(0), ct)),
            cancelacion)).Valor;
        var resultados = new List<ResultadoDeVerificacionDeCobranza>();
        foreach (var empresa in empresas)
        {
            var inicio = Utiles.Truncar(reloj.Ahora);
            var resultado = await operacion.EjecutarAsync(
                async ct =>
                {
                    var (revisados, diferencias) = await CompararSaldosAsync(empresa, ct);
                    var id = identificadores.Nuevo();
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO fin_verificacion (id, empresa_id, iniciada_en, terminada_en, saldos_revisados, diferencias, detalle) VALUES (@id, @e, @i, @t, @r, @d, @det)",
                        ct, ("@id", id), ("@e", empresa), ("@i", inicio), ("@t", Utiles.Truncar(reloj.Ahora)), ("@r", revisados), ("@d", diferencias.Count),
                        ("@det", diferencias.Count == 0 ? null : JsonSerializer.Serialize(diferencias)));
                    return Resultado.Correcto(new ResultadoDeVerificacionDeCobranza(id, empresa, revisados, diferencias.Count));
                },
                cancelacion);
            resultados.Add(resultado.Valor);
        }

        return resultados;
    }

    /// <summary>La parte de la verificación que solo lee: los saldos de una empresa que no son lo que suma su libro. Se llama dentro de una transacción.</summary>
    internal async Task<(int Revisados, IReadOnlyList<DiferenciaDeCobranza> Diferencias)> CompararSaldosAsync(Guid empresa, CancellationToken ct)
    {
        var revisados = (int)(await sql.ContarAsync("SELECT COUNT(*) FROM fin_documento_cobrar WHERE empresa_id = @e", ct, ("@e", empresa))
            + await sql.ContarAsync("SELECT COUNT(*) FROM fin_saldo_favor WHERE empresa_id = @e", ct, ("@e", empresa))
            + await sql.ContarAsync("SELECT COUNT(*) FROM fin_documento_pagar WHERE empresa_id = @e", ct, ("@e", empresa))
            + await sql.ContarAsync("SELECT COUNT(*) FROM fin_saldo_favor_proveedor WHERE empresa_id = @e", ct, ("@e", empresa)));
        var documentos = await sql.ListarAsync(
            "SELECT d.id, d.saldo, d.importe - COALESCE(a.suma, 0) FROM fin_documento_cobrar d "
            + "LEFT JOIN (SELECT documento_cobrar_id, SUM(CASE WHEN tipo = 'reversa' THEN -importe ELSE importe END) AS suma FROM fin_abono_aplicacion WHERE empresa_id = @e GROUP BY documento_cobrar_id) a "
            + "ON a.documento_cobrar_id = d.id WHERE d.empresa_id = @e AND d.saldo <> d.importe - COALESCE(a.suma, 0) LIMIT 100",
            l => new DiferenciaDeCobranza("documento_cobrar", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa));
        var favores = await sql.ListarAsync(
            "SELECT f.id, f.saldo, f.importe - COALESCE(a.suma, 0) FROM fin_saldo_favor f "
            + "LEFT JOIN (SELECT saldo_favor_id, SUM(CASE WHEN compensa_a_id IS NOT NULL THEN -importe ELSE importe END) AS suma FROM fin_saldo_favor_aplicacion WHERE empresa_id = @e GROUP BY saldo_favor_id) a "
            + "ON a.saldo_favor_id = f.id WHERE f.empresa_id = @e AND f.saldo <> f.importe - COALESCE(a.suma, 0) LIMIT 100",
            l => new DiferenciaDeCobranza("saldo_favor", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa));
        var diferencias = documentos.Concat(favores).Concat(await CompararSaldosInicialesAsync(empresa, ct)).Concat(await CompararPorPagarAsync(empresa, ct)).ToList();
        return (revisados, diferencias);
    }

    /// <summary>
    /// Por pagar (SPEC-FIN-002 §8 «Verificación diaria», IT-407): el saldo de cada documento es su importe menos su libro (la reversa resta), su estado es el que dice el libro, el saldo de cada saldo a favor de
    /// proveedor es su importe menos sus aplicaciones (cero si está cancelado) y cada aplicación de saldo a favor tiene su fila en el libro del documento con el mismo importe. Solo lee: nunca corrige (BR-FIN-004).
    /// En una diferencia, el primer importe es el guardado y el segundo el esperado.
    /// </summary>
    private async Task<IReadOnlyList<DiferenciaDeCobranza>> CompararPorPagarAsync(Guid empresa, CancellationToken ct)
    {
        var documentos = await sql.ListarAsync(
            "SELECT d.id, d.saldo, d.importe - COALESCE(a.suma, 0) FROM fin_documento_pagar d "
            + "LEFT JOIN (SELECT documento_pagar_id, SUM(CASE WHEN tipo = 'reversa' THEN -importe ELSE importe END) AS suma FROM fin_pago_proveedor_aplicacion WHERE empresa_id = @e GROUP BY documento_pagar_id) a "
            + "ON a.documento_pagar_id = d.id WHERE d.empresa_id = @e AND d.saldo <> d.importe - COALESCE(a.suma, 0) LIMIT 100",
            l => new DiferenciaDeCobranza("documento_pagar", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa));
        var estados = await sql.ListarAsync(
            "SELECT d.id, d.saldo, d.saldo FROM fin_documento_pagar d WHERE d.empresa_id = @e AND d.estado <> CASE "
            + "WHEN EXISTS (SELECT 1 FROM fin_pago_proveedor_aplicacion c WHERE c.documento_pagar_id = d.id AND c.empresa_id = d.empresa_id AND c.tipo = 'cancelacion') THEN 'cancelado' WHEN d.saldo = 0 THEN 'saldado' ELSE 'abierto' END LIMIT 100",
            l => new DiferenciaDeCobranza("documento_pagar_estado", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa));
        var favores = await sql.ListarAsync(
            "SELECT f.id, f.saldo, CASE WHEN f.estado = 'cancelado' THEN 0 ELSE f.importe - COALESCE(a.suma, 0) END FROM fin_saldo_favor_proveedor f "
            + "LEFT JOIN (SELECT saldo_favor_id, SUM(CASE WHEN compensa_a_id IS NOT NULL THEN -importe ELSE importe END) AS suma FROM fin_saldo_favor_proveedor_aplicacion WHERE empresa_id = @e GROUP BY saldo_favor_id) a "
            + "ON a.saldo_favor_id = f.id WHERE f.empresa_id = @e AND f.saldo <> CASE WHEN f.estado = 'cancelado' THEN 0 ELSE f.importe - COALESCE(a.suma, 0) END LIMIT 100",
            l => new DiferenciaDeCobranza("saldo_favor_proveedor", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa));
        var sinLibro = await sql.ListarAsync(
            "SELECT s.id, COALESCE(l.importe, 0), s.importe FROM fin_saldo_favor_proveedor_aplicacion s "
            + "LEFT JOIN fin_pago_proveedor_aplicacion l ON l.empresa_id = s.empresa_id AND l.origen_tipo = @ot AND l.origen_id = s.id AND l.documento_pagar_id = s.documento_pagar_id "
            + "AND l.tipo = CASE WHEN s.compensa_a_id IS NULL THEN 'saldoFavor' ELSE 'reversa' END "
            + "WHERE s.empresa_id = @e AND (l.id IS NULL OR l.importe <> s.importe) LIMIT 100",
            l => new DiferenciaDeCobranza("saldo_favor_proveedor_aplicacion", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa), ("@ot", SaldosFavorProveedor.OrigenDeAplicacion));
        var sinAplicacion = await sql.ListarAsync(
            "SELECT l.id, l.importe, CAST(0 AS DECIMAL(14,2)) FROM fin_pago_proveedor_aplicacion l WHERE l.empresa_id = @e AND l.origen_tipo = @ot AND NOT EXISTS "
            + "(SELECT 1 FROM fin_saldo_favor_proveedor_aplicacion s WHERE s.empresa_id = l.empresa_id AND s.id = l.origen_id AND s.documento_pagar_id = l.documento_pagar_id) LIMIT 100",
            l => new DiferenciaDeCobranza("libro_saldo_favor_sin_aplicacion", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa), ("@ot", SaldosFavorProveedor.OrigenDeAplicacion));
        return [.. documentos, .. estados, .. favores, .. sinLibro, .. sinAplicacion];
    }

    /// <summary>
    /// Saldos iniciales (SPEC-FIN-001 §14.8, caso 19): la suma de las partidas de cada carga aplicada o revertida es igual a sus totales, y cada partida concuerda con su
    /// documento o su saldo a favor (origen, cliente, importe y, si está revertida, sin saldo). En una diferencia, el primer importe es el guardado y el segundo el esperado.
    /// </summary>
    private async Task<IReadOnlyList<DiferenciaDeCobranza>> CompararSaldosInicialesAsync(Guid empresa, CancellationToken ct)
    {
        var cargas = await sql.ListarAsync(
            "SELECT c.id, c.importe_por_cobrar + c.importe_a_favor, COALESCE(SUM(p.importe), 0) FROM fin_saldo_inicial_carga c "
            + "LEFT JOIN fin_saldo_inicial_partida p ON p.carga_id = c.id AND p.empresa_id = c.empresa_id WHERE c.empresa_id = @e AND c.estado IN ('aplicada', 'revertida') "
            + "GROUP BY c.id, c.importe_por_cobrar, c.importe_a_favor, c.partidas_cargo, c.partidas_favor "
            + "HAVING c.importe_por_cobrar <> COALESCE(SUM(CASE WHEN p.tipo = 'cargo' THEN p.importe ELSE 0 END), 0) OR c.importe_a_favor <> COALESCE(SUM(CASE WHEN p.tipo = 'favor' THEN p.importe ELSE 0 END), 0) "
            + "OR c.partidas_cargo <> COALESCE(SUM(p.tipo = 'cargo'), 0) OR c.partidas_favor <> COALESCE(SUM(p.tipo = 'favor'), 0) LIMIT 100",
            l => new DiferenciaDeCobranza("saldo_inicial_carga", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa));
        var documentos = await sql.ListarAsync(
            "SELECT p.id, d.saldo, p.importe FROM fin_saldo_inicial_partida p JOIN fin_documento_cobrar d ON d.id = p.documento_cobrar_id AND d.empresa_id = p.empresa_id "
            + "WHERE p.empresa_id = @e AND (d.origen_tipo <> 'fin.saldo_inicial' OR d.documento_venta_id IS NOT NULL OR d.tercero_id <> p.tercero_id OR d.importe <> p.importe "
            + "OR (p.revertida = 1 AND (d.saldo <> 0 OR d.estado <> 'cancelado'))) LIMIT 100",
            l => new DiferenciaDeCobranza("saldo_inicial_partida", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa));
        var favores = await sql.ListarAsync(
            "SELECT p.id, f.saldo, p.importe FROM fin_saldo_inicial_partida p JOIN fin_saldo_favor f ON f.id = p.saldo_favor_id AND f.empresa_id = p.empresa_id "
            + "WHERE p.empresa_id = @e AND (f.origen_tipo <> 'fin.saldo_inicial' OR f.origen_id <> p.id OR f.tercero_id <> p.tercero_id OR f.importe <> p.importe OR (p.revertida = 1 AND f.saldo <> 0)) LIMIT 100",
            l => new DiferenciaDeCobranza("saldo_inicial_partida", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa));
        var sinPartida = await sql.ListarAsync(
            "SELECT d.id, d.saldo, d.importe FROM fin_documento_cobrar d WHERE d.empresa_id = @e AND d.origen_tipo = 'fin.saldo_inicial' "
            + "AND NOT EXISTS (SELECT 1 FROM fin_saldo_inicial_partida p WHERE p.documento_cobrar_id = d.id AND p.empresa_id = d.empresa_id) "
            + "UNION ALL SELECT f.id, f.saldo, f.importe FROM fin_saldo_favor f WHERE f.empresa_id = @e AND f.origen_tipo = 'fin.saldo_inicial' "
            + "AND NOT EXISTS (SELECT 1 FROM fin_saldo_inicial_partida p WHERE p.saldo_favor_id = f.id AND p.empresa_id = f.empresa_id) LIMIT 100",
            l => new DiferenciaDeCobranza("saldo_inicial_sin_partida", l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), ct, ("@e", empresa));
        return [.. cargas, .. documentos, .. favores, .. sinPartida];
    }

    /// <summary>
    /// Publica <c>fin.credito.bloqueado</c> (motivo <c>vencido</c>) una sola vez cuando un cliente pasa a tener un documento vencido; al dejar de tenerlo, la marca se limpia sin evento.
    /// «Hoy» es la fecha universal de ayer: sin sesión no hay zona de la sucursal que consultar (pendiente de CORE), y la fecha más conservadora nunca adelanta un aviso. Cada cliente va en su
    /// transacción: si uno falla se revierte solo el suyo, se anota y se sigue con los demás.
    /// </summary>
    public async Task<ResultadoDeAvisoDeVencidos> AvisarClientesVencidosAsync(CancellationToken cancelacion)
    {
        var hoy = DateOnly.FromDateTime(reloj.Ahora.UtcDateTime.AddDays(-1));
        var lineas = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT l.empresa_id, l.tercero_id FROM fin_linea_credito l WHERE l.bloqueo_vencido = 1 OR EXISTS "
                + "(SELECT 1 FROM fin_documento_cobrar d WHERE d.empresa_id = l.empresa_id AND d.tercero_id = l.tercero_id AND d.saldo > 0) ORDER BY l.empresa_id, l.tercero_id",
                l => (Empresa: l.GetGuid(0), Tercero: l.GetGuid(1)), ct)),
            cancelacion)).Valor;
        var avisados = 0;
        var fallos = new List<FalloDeAviso>();
        foreach (var (empresa, tercero) in lineas)
        {
#pragma warning disable CA1031 // Un cliente que falla no deja sin aviso a los siguientes: se cuenta y se reporta en la ejecución de la tarea.
            try
            {
                var avisado = await operacion.EjecutarAsync(
                    async ct =>
                    {
                        // El candado del cliente se toma primero, como en toda operación suya: nadie más mueve su dinero mientras se decide el aviso.
                        var cliente = await libro.BloquearClienteAsync(empresa, tercero, ct);
                        if (cliente.Linea is null)
                        {
                            return Resultado.Correcto(false);
                        }

                        var marcas = await sql.ListarAsync(
                            "SELECT limite, bloqueo_vencido FROM fin_linea_credito WHERE empresa_id = @e AND tercero_id = @t", l => (Limite: l.GetDecimal(0), Marca: l.GetBoolean(1)), ct, ("@e", empresa), ("@t", tercero));
                        var linea = marcas[0];

                        var abiertos = await sql.ListarAsync(
                            "SELECT sucursal_id, vence, saldo FROM fin_documento_cobrar WHERE empresa_id = @e AND tercero_id = @t AND saldo > 0 ORDER BY vence, id",
                            l => (Sucursal: l.GetGuid(0), Vence: Lectura.Dia(l, 1), Saldo: l.GetDecimal(2)), ct, ("@e", empresa), ("@t", tercero));
                        var gracia = 0;
                        if (abiertos.Count > 0)
                        {
                            var p = await parametros.ObtenerAsync(CalculoDeCredito.ParametroDiasDeGracia, abiertos[0].Sucursal, ct);
                            gracia = p.EsCorrecto && int.TryParse(p.Valor.Valor, out var dias) && dias >= 0 ? dias : 0;
                        }

                        var vencidos = abiertos.Where(d => ReglasDeFinanzas.EstaVencido(d.Saldo, d.Vence, gracia, hoy)).ToList();
                        if (vencidos.Count > 0 && !linea.Marca)
                        {
                            _ = await sql.EjecutarAsync("UPDATE fin_linea_credito SET bloqueo_vencido = 1 WHERE empresa_id = @e AND tercero_id = @t", ct, ("@e", empresa), ("@t", tercero));
                            await registro.EventoAsync(
                                new Actor(empresa, vencidos[0].Sucursal, null, null), EventosDeFinanzas.CreditoBloqueado,
                                new { terceroId = tercero, motivo = "vencido", saldo = abiertos.Sum(d => d.Saldo), limite = linea.Limite }, ct);
                            return Resultado.Correcto(true);
                        }

                        if (vencidos.Count == 0 && linea.Marca)
                        {
                            _ = await sql.EjecutarAsync("UPDATE fin_linea_credito SET bloqueo_vencido = 0 WHERE empresa_id = @e AND tercero_id = @t", ct, ("@e", empresa), ("@t", tercero));
                        }

                        return Resultado.Correcto(false);
                    },
                    cancelacion);
                avisados += avisado.Valor ? 1 : 0;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancelacion.IsCancellationRequested)
            {
                // Lo que el intento dejó en memoria no pasa al cliente siguiente.
                operacion.PrepararReintento();
                fallos.Add(new FalloDeAviso(empresa, tercero, ex));
            }
#pragma warning restore CA1031
        }

        return new ResultadoDeAvisoDeVencidos(avisados, fallos);
    }
}
