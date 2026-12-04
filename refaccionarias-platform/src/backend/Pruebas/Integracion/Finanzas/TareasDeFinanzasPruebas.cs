using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-001 §5.1, tareas diarias (IT-043): la verificación de saldos detecta sin corregir y el aviso de vencidos sale una sola vez por cambio de estado.</summary>
public sealed class TareasDeFinanzasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task BR_FIN_004_la_verificacion_detecta_un_saldo_que_no_suma_su_libro_y_no_corrige_nada()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        await e.SerieDeAbonosAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente verificado"), 10_000m, 30);
        var doc = await e.VentaConFolioAsync(admin, cliente, 500m, 1);
        _ = await e.AbonarAsync(admin, cliente, 700m, excedente: ExcedenteDeAbono.SaldoFavor);

        var limpia = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().VerificarSaldosAsync(CancellationToken.None));
        Assert.Equal(0, limpia.Sum(v => v.Diferencias));
        Assert.Equal(2, limpia.Sum(v => v.SaldosRevisados));

        await e.EjecutarAsync($"UPDATE fin_documento_cobrar SET saldo = 40 WHERE id = UUID_TO_BIN('{doc.DocumentoPorCobrarId}')");
        await e.EjecutarAsync("UPDATE fin_saldo_favor SET saldo = saldo - 5");
        var sucia = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().VerificarSaldosAsync(CancellationToken.None));

        Assert.Equal(2, sucia.Sum(v => v.Diferencias));
        Assert.Equal(2, await e.ContarAsync("fin_verificacion"));
        Assert.Equal(1, await e.ContarAsync("fin_verificacion", "diferencias = 2 AND detalle IS NOT NULL"));
        Assert.Equal(40m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        Assert.Equal(195m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_saldo_favor"));
        Assert.Equal(1, await e.ContarAsync("fin_abono_aplicacion"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_FIN_002_el_aviso_de_credito_bloqueado_por_vencido_sale_una_vez_por_cambio_de_estado()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        await e.SerieDeAbonosAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente moroso"), 10_000m, 10);
        var ahora = e.Reloj.Ahora;
        var vencido = await e.VentaConFolioAsync(admin, cliente, 800m, 1, fecha: ahora.AddDays(-40));
        async Task<int> Avisar() => (await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().AvisarClientesVencidosAsync(CancellationToken.None))).Avisados;
        Task<long> Avisos() => e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.credito.bloqueado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.motivo')) = 'vencido'");

        Assert.Equal(1, await Avisar());
        Assert.Equal(0, await Avisar());
        Assert.Equal(1, await Avisos());
        Assert.Equal(800m, await e.ConsultarEscalarAsync<decimal>("SELECT CAST(JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.saldo')) AS DECIMAL(14,2)) FROM syn_bandeja_salida WHERE tipo = 'fin.credito.bloqueado'"));

        // Al pagarlo deja de estar bloqueado, sin evento; si vuelve a vencer, avisa otra vez.
        Assert.True((await e.AbonarAsync(admin, cliente, 800m)).EsCorrecto);
        Assert.Equal(0, await Avisar());
        Assert.Equal(0, await e.ContarAsync("fin_linea_credito", "bloqueo_vencido = 1"));
        _ = await e.VentaConFolioAsync(admin, cliente, 100m, 2, fecha: ahora.AddDays(-40));
        Assert.Equal(1, await Avisar());
        Assert.Equal(2, await Avisos());
        Assert.Equal(0m, await e.SaldoAsync(vencido.DocumentoPorCobrarId));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_FIN_002_un_cliente_que_falla_no_detiene_el_aviso_de_los_siguientes_y_la_ejecucion_lo_reporta()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        await e.SerieDeAbonosAsync(admin);
        var clientes = new List<string>();
        foreach (var numero in Enumerable.Range(1, 3))
        {
            var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, $"Cliente moroso {numero}"), 10_000m, 10);
            _ = await e.VentaConFolioAsync(admin, cliente, 100m, numero, fecha: e.Reloj.Ahora.AddDays(-40));
            clientes.Add(cliente);
        }

        // El primero que se recorre (orden de identificador) no puede marcarse: su transacción falla en la base.
        var primero = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(tercero_id) FROM fin_linea_credito ORDER BY empresa_id, tercero_id LIMIT 1");
        await e.EjecutarAsync($"ALTER TABLE fin_linea_credito ADD CONSTRAINT ck_prueba_aviso CHECK (bloqueo_vencido = 0 OR tercero_id <> UUID_TO_BIN('{primero}'))");

        var resultado = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().EjecutarAvisoDeVencidosAsync(s.GetRequiredService<ITareasProgramadas>(), CancellationToken.None));

        Assert.NotNull(resultado);
        Assert.Equal(2, resultado.Avisados);
        Assert.Equal(Guid.Parse(primero), Assert.Single(resultado.Fallos).TerceroId);
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.credito.bloqueado'"));
        Assert.Equal(2, await e.ContarAsync("fin_linea_credito", "bloqueo_vencido = 1"));
        Assert.Equal(1, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'fin.credito.avisar_vencidos' AND resultado = 'fallido' AND detalle LIKE '2 clientes avisados, 1 con falla (%'"));

        // Corregida la causa, la siguiente vuelta avisa solo al que faltaba y queda correcta.
        await e.EjecutarAsync("ALTER TABLE fin_linea_credito DROP CHECK ck_prueba_aviso");
        var despues = await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().EjecutarAvisoDeVencidosAsync(s.GetRequiredService<ITareasProgramadas>(), CancellationToken.None));
        Assert.Equal(1, despues!.Avisados);
        Assert.Empty(despues.Fallos);
        Assert.Equal(1, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'fin.credito.avisar_vencidos' AND resultado = 'correcto' AND detalle = '1 clientes avisados'"));
    }
}
