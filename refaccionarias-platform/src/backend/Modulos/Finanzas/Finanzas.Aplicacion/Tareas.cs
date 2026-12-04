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

/// <summary>
/// Tareas programadas de FIN (SPEC-FIN-001 §5.1, «Eventos publicados»): la verificación diaria de saldos y el aviso <c>fin.credito.bloqueado</c> por vencido. Corren sin sesión, por
/// empresa. La verificación detecta y reporta en <c>fin_verificacion</c>; nunca corrige un saldo ni toca el libro (BR-FIN-004).
/// </summary>
public sealed class TareasDeFinanzas(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, IParametros parametros, RegistroDeCambios registro, LibroDeCobranza libro)
{
    public const string TareaDeVerificacion = "fin.saldos.verificar";

    public const string TareaDeVencidos = "fin.credito.avisar_vencidos";

    /// <summary>Compara el saldo de cada documento por cobrar y de cada saldo a favor con la suma de su libro y deja el resultado en <c>fin_verificacion</c>.</summary>
    public async Task<IReadOnlyList<ResultadoDeVerificacionDeCobranza>> VerificarSaldosAsync(CancellationToken cancelacion)
    {
        var empresas = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT empresa_id FROM fin_documento_cobrar UNION SELECT empresa_id FROM fin_saldo_favor", l => l.GetGuid(0), ct)),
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
            + await sql.ContarAsync("SELECT COUNT(*) FROM fin_saldo_favor WHERE empresa_id = @e", ct, ("@e", empresa)));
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
        var diferencias = documentos.Concat(favores).ToList();
        return (revisados, diferencias);
    }

    /// <summary>
    /// Publica <c>fin.credito.bloqueado</c> (motivo <c>vencido</c>) una sola vez cuando un cliente pasa a tener un documento vencido; al dejar de tenerlo, la marca se limpia sin evento.
    /// «Hoy» es la fecha universal de ayer: sin sesión no hay zona de la sucursal que consultar (pendiente de CORE), y la fecha más conservadora nunca adelanta un aviso. Devuelve cuántos avisó.
    /// </summary>
    public async Task<int> AvisarClientesVencidosAsync(CancellationToken cancelacion)
    {
        var hoy = DateOnly.FromDateTime(reloj.Ahora.UtcDateTime.AddDays(-1));
        var lineas = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT l.empresa_id, l.tercero_id FROM fin_linea_credito l WHERE l.bloqueo_vencido = 1 OR EXISTS "
                + "(SELECT 1 FROM fin_documento_cobrar d WHERE d.empresa_id = l.empresa_id AND d.tercero_id = l.tercero_id AND d.saldo > 0)",
                l => (Empresa: l.GetGuid(0), Tercero: l.GetGuid(1)), ct)),
            cancelacion)).Valor;
        var avisados = 0;
        foreach (var (empresa, tercero) in lineas)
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

        return avisados;
    }
}
