using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 8, recuperación de la cola contra el simulador: corte (CP-FIS-62), base restaurada (CP-FIS-63), nuevo armado a las 70 horas solo con prueba (CP-FIS-64) y rechazo por
/// fecha una sola vez. Estados, resultados y plazos escritos aquí (L4).
/// </summary>
public sealed class RecuperacionDeLaColaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MundoDeTimbrado> MundoAsync() => MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static string Ahora(MundoDeTimbrado m) => m.E.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);

    private static string Donde(Guid id) => $"comprobante_id = UUID_TO_BIN('{id}')";

    private static Task<int> ArmadoAsync(MundoDeTimbrado m, Guid id) =>
        m.E.ConsultarEscalarAsync<int>($"SELECT armado_numero FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");

    /// <summary>El proceso murió con la entrada tomada: queda «enviando» con su constancia, como la deja el paso 1.</summary>
    private static async Task TomadaYCortadaAsync(MundoDeTimbrado m, Guid id)
    {
        await m.E.EjecutarAsync($"UPDATE fis_cola SET estado = 'enviando', enviado_en = '{Ahora(m)}', intentos = 1 WHERE {Donde(id)}");
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(61));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_62_muere_tras_enviar_y_antes_de_anotar_al_volver_hay_un_solo_timbre()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        await m.TimbrarPorFueraAsync(id);
        await TomadaYCortadaAsync(m, id);

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(await m.UuidDelProveedorAsync(id), await m.UuidAsync(id));
        Assert.Empty(m.Espia.Enviadas);
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'recuperar' AND resultado = 'corte'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_62_muere_antes_de_enviar_al_volver_se_envia_y_hay_un_solo_timbre()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        await TomadaYCortadaAsync(m, id);

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Single(m.Espia.Enviadas);
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_62_un_envio_de_menos_de_dos_veces_el_tiempo_maximo_no_se_toca()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        await m.E.EjecutarAsync($"UPDATE fis_cola SET estado = 'enviando', enviado_en = '{Ahora(m)}' WHERE {Donde(id)}");
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(59));

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("enviando", await m.ColaAsync(id));
        Assert.Empty(m.Espia.Enviadas);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_63_base_restaurada_antes_del_timbre_al_arrancar_se_busca_y_no_se_timbra_otra_vez()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();

        // El respaldo no alcanzó a guardar el timbre: la base dice «pendiente» y el proveedor ya lo timbró.
        await m.TimbrarPorFueraAsync(id);
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        m.Arranque.Reiniciar();

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(await m.UuidDelProveedorAsync(id), await m.UuidAsync(id));
        Assert.Empty(m.Espia.Enviadas);
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_63_sin_busqueda_por_referencia_lo_anterior_al_arranque_se_reenvia_igual_y_el_proveedor_no_timbra_dos_veces()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        await m.TimbrarPorFueraAsync(id);
        m.Simulador.ConsultaPorReferencia = false;
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        m.Arranque.Reiniciar();

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Single(m.Espia.Enviadas);
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_64_ochenta_horas_sin_red_y_ningun_envio_se_vuelve_a_fechar_y_timbra_una_vez()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        var fecha = await m.E.ConsultarEscalarAsync<DateTime>($"SELECT fecha FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");
        m.Simulador.SinRed = true;
        Assert.Equal(VueltaDeCola.Detener, await m.ProcesarAsync());

        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        m.Simulador.SinRed = false;
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(2, await ArmadoAsync(m, id));
        Assert.Equal(fecha.AddHours(80), await m.E.ConsultarEscalarAsync<DateTime>($"SELECT fecha FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(2, await m.E.ContarAsync("fis_comprobante_xml", $"{Donde(id)} AND tipo = 'sellado'"));
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
        Assert.Equal(1, await m.E.ConsultarEscalarAsync<long>("SELECT siguiente - 1 FROM core_serie_folio WHERE tipo_documento = 'fis.ingreso'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_64_con_un_envio_incierto_y_sin_prueba_no_se_vuelve_a_armar_y_pide_atencion()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.CodigoDesconocido);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());

        m.Simulador.ConsultaPorReferencia = false;
        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal(1, await m.E.ConsultarEscalarAsync<int>($"SELECT requiere_atencion FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await ArmadoAsync(m, id));
        Assert.Single(m.Espia.Enviadas);

        // La atención detiene ese comprobante, no la cola: más vueltas no lo tocan.
        m.E.Reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Single(m.Espia.Enviadas);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_64_no_existe_dos_veces_con_diez_minutos_entre_una_y_otra_basta_para_volver_a_armar()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.CodigoDesconocido);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());

        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(1, await ArmadoAsync(m, id));
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'buscar' AND resultado = 'noExiste'"));

        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(9));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'buscar'"));

        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(2, await ArmadoAsync(m, id));
        Assert.Equal(2, m.Espia.Enviadas.Count);
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_107_rechazo_por_fecha_se_vuelve_a_fechar_una_sola_vez_y_con_rechazo_definitivo_la_segunda_queda_rechazado_y_libera_la_venta()
    {
        using var m = await MundoAsync();

        // D-07 (SPEC-FIS-002 §6.8): solo libera si el proveedor declara definitivos sus rechazos y no hubo envío incierto.
        m.Simulador.RechazoDefinitivo = true;
        var documento = await m.VentaCobradaAsync();
        var id = Guid.CreateVersion7();
        Assert.Equal(System.Net.HttpStatusCode.Created, (await m.FacturarAsync(documento, id)).Estado);
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.RechazaPorFecha, GuionDeTimbrado.RechazaPorFecha);
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(1));

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        // Gastado el único nuevo fechado rige la regla general (punto 8): rechazado, sin atención, cola terminada y el documento libre.
        Assert.Equal(2, await ArmadoAsync(m, id));
        Assert.Equal(2, m.Espia.Enviadas.Count);
        Assert.Equal("rechazado", await m.EstadoAsync(id));
        Assert.Equal("terminada", await m.ColaAsync(id));
        Assert.Equal(0, await m.E.ConsultarEscalarAsync<int>($"SELECT requiere_atencion FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(0, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante_documento", $"{Donde(id)} AND activo = 1"));
        Assert.Equal(1, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.rechazado'"));
        Assert.False((await m.E.ObtenerAsync($"/api/v1/fis/documentos/{documento}", m.F.Admin)).Cuerpo.GetProperty("amparado").GetBoolean());

        // La venta se resuelve: se vuelve a facturar y la nueva factura se timbra.
        var nuevo = Guid.CreateVersion7();
        var otra = await m.FacturarAsync(documento, nuevo);
        Assert.True(otra.Estado == System.Net.HttpStatusCode.Created, otra.Texto);
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("timbrado", await m.EstadoAsync(nuevo));
        var estado = (await m.E.ObtenerAsync($"/api/v1/fis/documentos/{documento}", m.F.Admin)).Cuerpo;
        Assert.True(estado.GetProperty("amparado").GetBoolean());
        Assert.Equal(nuevo, estado.GetProperty("comprobanteId").GetGuid());
        Assert.Equal("timbrado", estado.GetProperty("estado").GetString());
    }
}
