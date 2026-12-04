using System.Net;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 18: la solicitud y la cola contra el simulador (CP-FIS-60, 61, 65, 66 y 67) y las mutaciones 1, 2, 3, 5, 7 y 8 de la lista. Estados y códigos escritos aquí (L4).
/// La recuperación de lo que queda por confirmar es de otro encargo: aquí se comprueba que no se vuelve a enviar.
/// </summary>
public sealed class ColaDeTimbradoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MundoDeTimbrado> MundoAsync() => MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_60_diez_peticiones_simultaneas_de_la_misma_venta_dan_un_comprobante_y_un_timbre()
    {
        using var m = await MundoAsync();
        var documento = await m.VentaCobradaAsync();
        var version = await m.VersionAsync(documento);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => m.FacturarAsync(documento, Guid.CreateVersion7(), Guid.NewGuid().ToString(), version)));

        Assert.All(respuestas, r => Assert.True(r.Estado is HttpStatusCode.Created or HttpStatusCode.OK, r.Texto));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante"));
        Assert.Equal(1, await m.E.ContarAsync("fis_cola"));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_documento", "activo = 1"));
        Assert.Equal(1, await m.E.ConsultarEscalarAsync<long>("SELECT siguiente - 1 FROM core_serie_folio WHERE tipo_documento = 'fis.ingreso'"));
        var id = Guid.Parse(await m.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_comprobante"));
        Assert.All(respuestas, r => Assert.Contains(id.ToString(), r.Texto, StringComparison.OrdinalIgnoreCase));

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
        Assert.Single(m.Espia.Enviadas);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_61_el_proveedor_timbra_y_la_respuesta_se_pierde_queda_por_confirmar_con_un_solo_timbre_y_ya_se_tomo_antes_de_enviar()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.TimbraYCorta);
        m.Espia.Observador = () => m.E.ConsultarEscalarAsync<string>(
            $"SELECT CONCAT(c.estado, '|', (SELECT COUNT(*) FROM fis_bitacora b WHERE b.comprobante_id = c.comprobante_id AND b.operacion = 'enviar' AND b.resultado = 'enviando')) FROM fis_cola c WHERE c.comprobante_id = UUID_TO_BIN('{id}')");

        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());

        // Mutación 2: cuando el proveedor recibe la petición, la toma ya está confirmada en otra conexión.
        Assert.Equal(["enviando|1"], m.Espia.Observado);

        // Mutación 3: lo que no se sabe nunca se trata como no enviado.
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal("porConfirmar", await m.ColaAsync(id));
        Assert.Equal("noSeSabe", await m.E.ConsultarEscalarAsync<string>($"SELECT ultima_falla FROM fis_cola WHERE comprobante_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));

        // Recuperación: se busca por referencia y se guarda el mismo folio fiscal, sin enviar otra vez.
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal("terminada", await m.ColaAsync(id));
        Assert.Equal(await m.UuidDelProveedorAsync(id), await m.UuidAsync(id));
        Assert.Single(m.Espia.Enviadas);
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_61_un_codigo_desconocido_queda_por_confirmar_y_al_no_aparecer_se_reenvian_los_mismos_bytes()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.CodigoDesconocido);

        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal("porConfirmar", await m.ColaAsync(id));

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(2, m.Espia.Enviadas.Count);
        var recibidos = m.Simulador.Recibidos(MundoDeTimbrado.Referencia(id));
        Assert.Equal(recibidos[0], recibidos[1]);
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
        Assert.Equal(1, await m.E.ConsultarEscalarAsync<int>($"SELECT armado_numero FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
    }

    [Fact(Timeout = 600_000)]
    public async Task CP_FIS_65_sin_red_veinte_facturas_salen_en_orden_al_volver_y_una_rechazada_en_medio_no_detiene_a_las_demas()
    {
        using var m = await MundoAsync();
        var ids = new List<Guid>();
        for (var i = 0; i < 20; i++)
        {
            ids.Add(await m.ComprobanteAsync());
        }

        m.Simulador.Programar(MundoDeTimbrado.Referencia(ids[9]), GuionDeTimbrado.Rechaza);
        m.Simulador.SinRed = true;

        Assert.Equal(VueltaDeCola.Detener, await m.ProcesarAsync());
        Assert.Single(m.Espia.Enviadas);
        Assert.Equal(20, await m.E.ContarAsync("fis_comprobante", "estado = 'pendiente'"));

        m.Simulador.SinRed = false;
        m.E.Reloj.Avanzar(TimeSpan.FromHours(2));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal(ids.Select(i => MundoDeTimbrado.Referencia(i).Valor), m.Espia.Enviadas.Skip(1));
        Assert.Equal("rechazado", await m.EstadoAsync(ids[9]));
        Assert.Equal(19, await m.E.ContarAsync("fis_comprobante", "estado = 'timbrado'"));
        Assert.Equal(0, await m.E.ContarAsync("fis_cola", "estado <> 'terminada'"));
        Assert.All(ids, i => Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(i)) + (i == ids[9] ? 1 : 0)));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_66_cuenta_sin_timbres_detiene_la_cola_sin_rechazar_y_al_reanudar_siguen_con_el_proveedor_del_comprobante()
    {
        using var m = await MundoAsync();
        var ids = new[] { await m.ComprobanteAsync(), await m.ComprobanteAsync(), await m.ComprobanteAsync() };
        m.Simulador.CuentaSinTimbres = true;

        Assert.Equal(VueltaDeCola.Detener, await m.ProcesarAsync());
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        // Mutación 7: nada pasa a rechazado y el documento sigue amparado.
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante", "estado = 'rechazado'"));
        Assert.Equal(3, await m.E.ContarAsync("fis_comprobante", "estado = 'pendiente'"));
        Assert.Equal(3, await m.E.ContarAsync("fis_comprobante_documento", "activo = 1"));
        Assert.Equal(3, await m.E.ContarAsync("fis_cola", "estado = 'pendiente'"));
        Assert.Equal(1, await m.E.ContarAsync("fis_emisor", "cola_detenida = 1"));
        Assert.Single(m.Espia.Enviadas);

        // Mutación 5: el emisor cambia hoy de proveedor; lo ya armado se envía con el suyo.
        m.Simulador.CuentaSinTimbres = false;
        await m.E.EjecutarAsync("UPDATE fis_emisor SET proveedor = 'otro-proveedor'");
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Single(m.Espia.Enviadas);

        // Reanudar por la API (punto 6): fis.emisor.administrar, versión del emisor e idempotente.
        const string Reanudar = "/api/v1/fis/cola/reanudar";
        var version = (await m.E.ObtenerAsync("/api/v1/fis/emisor", m.F.Admin)).Cuerpo.GetProperty("version").GetInt32();
        var soloConsulta = await EscenarioFiscal.UsuarioAsync(m.E, "solo-consulta", "fis.comprobante.consultar", "fis.factura.emitir");
        Assert.Equal(HttpStatusCode.Unauthorized, (await m.E.EnviarAsync(HttpMethod.Post, Reanudar, null, new { version })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.E.ConClaveAsync(HttpMethod.Post, Reanudar, soloConsulta, new { version }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(HttpStatusCode.Conflict, (await m.E.ConClaveAsync(HttpMethod.Post, Reanudar, m.F.Admin, new { version = version - 1 }, Guid.NewGuid().ToString())).Estado);
        Assert.Equal(1, await m.E.ContarAsync("fis_emisor", "cola_detenida = 1"));

        var clave = Guid.NewGuid().ToString();
        var reanudada = await m.E.ConClaveAsync(HttpMethod.Post, Reanudar, m.F.Admin, new { version }, clave);
        Assert.True(reanudada.Estado == HttpStatusCode.OK, reanudada.Texto);
        Assert.False(reanudada.Cuerpo.GetProperty("colaDetenida").GetBoolean());
        Assert.Equal(version + 1, reanudada.Cuerpo.GetProperty("version").GetInt32());
        var repetida = await m.E.ConClaveAsync(HttpMethod.Post, Reanudar, m.F.Admin, new { version }, clave);
        Assert.Equal((HttpStatusCode.OK, reanudada.Texto), (repetida.Estado, repetida.Texto));
        Assert.Equal(1, await m.E.ContarAsync("core_bitacora", "accion = 'reanudarCola'"));
        Assert.Equal(0, await m.E.ContarAsync("fis_emisor", "cola_detenida = 1 OR cola_motivo IS NOT NULL"));

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());

        Assert.Equal(3, await m.E.ContarAsync("fis_comprobante", "estado = 'timbrado'"));
        Assert.All(ids, i => Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(i))));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_67_el_xml_devuelto_con_otro_sello_no_se_acepta_como_timbrado()
    {
        using var m = await MundoAsync();
        var id = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.DevuelveOtroSello);

        await m.ProcesarAsync();

        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante", "uuid IS NULL AND requiere_atencion = 1"));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_xml", "tipo = 'noReconocido'"));
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante_xml", "tipo = 'timbrado'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task Mutacion_8_si_la_venta_se_cancela_antes_de_confirmar_no_queda_comprobante()
    {
        using var m = await MundoAsync();
        var documento = await m.VentaCobradaAsync();
        var version = await m.VersionAsync(documento);
        m.Relectura.CancelarEnLaRelectura = true;

        var r = await m.FacturarAsync(documento, version: version);

        Assert.Equal("fis.documento.cancelado", r.Codigo);
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante"));
        Assert.Equal(0, await m.E.ContarAsync("fis_cola"));
    }
}
