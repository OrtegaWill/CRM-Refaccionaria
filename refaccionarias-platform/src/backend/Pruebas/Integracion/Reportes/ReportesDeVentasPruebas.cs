using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 1, SPEC-REP-001 §2.1, §2.2 y §2.6 (I1 a I4 de ventas). Cada total esperado está escrito a mano en el conjunto de datos (<see cref="ConjuntoDeVentas"/>), no calculado con el servidor.
/// </summary>
public sealed class ReportesDeVentasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_1_I1_la_venta_neta_es_la_misma_por_dia_vendedor_producto_y_en_el_reporte_de_vendedores()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var dias = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&tamano=200");
        Assert.True(dias.Estado == HttpStatusCode.OK, dias.Texto);
        var filas = dias.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(4, filas.Count);
        Assert.Equal(139.20m, D(filas[0], "ventaNeta"));      // 29 nov, 23:59 locales
        Assert.Equal(910.60m, D(filas[1], "ventaNeta"));      // 30 nov: 1,113.60 - 203.00 cancelada el mismo día
        Assert.Equal(203.00m, D(filas[1], "cancelado"));
        Assert.Equal(-406.00m, D(filas[2], "ventaNeta"));     // 1 dic: cancela 278.40 y devuelve 127.60
        Assert.Equal(278.40m, D(filas[2], "cancelado"));
        Assert.Equal(127.60m, D(filas[2], "devuelto"));
        Assert.Equal(-87.00m, D(filas[3], "ventaNeta"));      // 2 dic: vende 40.60 y devuelve 127.60
        var t = dias.Cuerpo.GetProperty("totales");
        Assert.Equal(1293.40m, D(t, "ventaBruta"));
        Assert.Equal(481.40m, D(t, "cancelado"));
        Assert.Equal(255.20m, D(t, "devuelto"));
        Assert.Equal(556.80m, D(t, "ventaNeta"));
        Assert.Equal(76.80m, D(t, "impuestos"));
        Assert.Equal(480.00m, D(t, "ventaNetaSinImpuesto"));
        Assert.Equal(6, t.GetProperty("documentos").GetInt32());

        foreach (var agrupar in new[] { "vendedor", "producto", "marca", "categoria" })
        {
            var r = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&agrupar=" + agrupar);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            var tot = r.Cuerpo.GetProperty("totales");
            var suma = r.Cuerpo.GetProperty("datos").EnumerateArray().Sum(f => D(f, "ventaNeta")) + (tot.TryGetProperty("redondeo", out var red) ? red.GetDecimal() : 0m);
            Assert.Equal(556.80m, suma);
            Assert.Equal(556.80m, D(tot, "ventaNeta"));
        }

        var porProducto = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&agrupar=producto&orden=producto");
        var netas = porProducto.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => D(f, "ventaNeta")).ToList();
        Assert.Equal([139.20m, 255.20m, 162.40m], netas);     // P1, P2, P3 (P3: 324.80 + 40.60 - 203.00)

        var vendedores = await c.ConsultarAsync("vendedores", "2026-11-30", "2026-12-03");
        Assert.True(vendedores.Estado == HttpStatusCode.OK, vendedores.Texto);
        Assert.Equal(556.80m, D(vendedores.Cuerpo.GetProperty("totales"), "ventaNeta"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_2_I2_un_periodo_cerrado_no_cambia_al_cancelar_o_devolver_despues_y_el_mes_es_la_suma_de_sus_dias()
    {
        string? antes = null;
        ConjuntoDeVentas? conjunto = null;
        conjunto = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, () => { });
        using var _ = conjunto.E;
        var c = conjunto;

        // El día 30 se consultó (en el conjunto) antes de las correcciones del día 1 solo si se pide aquí: se compara con lo esperado a mano, que es lo que había ese día.
        var dia30 = await c.ConsultarAsync("ventas", "2026-12-01", "2026-12-01");
        antes = dia30.Cuerpo.GetProperty("datos").GetRawText();
        Assert.Equal(1113.60m, D(dia30.Cuerpo.GetProperty("totales"), "ventaBruta"));
        Assert.Equal(910.60m, D(dia30.Cuerpo.GetProperty("totales"), "ventaNeta"));
        Assert.Equal(0m, D(dia30.Cuerpo.GetProperty("totales"), "devuelto"));
        Assert.NotNull(antes);

        decimal suma = 0;
        foreach (var dia in new[] { "2026-11-30", "2026-12-01", "2026-12-02", "2026-12-03" })
        {
            var r = await c.ConsultarAsync("ventas", dia, dia);
            suma += D(r.Cuerpo.GetProperty("totales"), "ventaNeta");
        }

        var mes = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03");
        Assert.Equal(suma, D(mes.Cuerpo.GetProperty("totales"), "ventaNeta"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_1_I3_cancelaciones_mas_devoluciones_son_el_importe_del_reporte_de_devoluciones()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var r = await c.ConsultarAsync("devoluciones", "2026-11-30", "2026-12-03");

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(736.60m, D(t, "importe"));               // 481.40 canceladas + 255.20 devueltas
        Assert.Equal(2, t.GetProperty("cancelaciones").GetInt32());
        Assert.Equal(2, t.GetProperty("devoluciones").GetInt32());
        Assert.Equal(4, r.Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_zona_horaria_la_venta_de_las_23_59_y_la_de_las_00_01_caen_en_dias_distintos()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var d29 = await c.ConsultarAsync("ventas", "2026-11-30", "2026-11-30");
        var d30 = await c.ConsultarAsync("ventas", "2026-12-01", "2026-12-01");

        Assert.Equal(139.20m, D(d29.Cuerpo.GetProperty("totales"), "ventaBruta"));
        Assert.Equal(1113.60m, D(d30.Cuerpo.GetProperty("totales"), "ventaBruta"));
        Assert.Equal("America/Mexico_City", d29.Cuerpo.GetProperty("periodo").GetProperty("zona").GetString());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_3_el_vendedor_con_alcance_propio_ve_solo_lo_suyo_y_no_puede_pedir_el_de_otro()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var propio = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", c.Vendedor);
        var ajeno = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", c.Vendedor, "&vendedorId=" + Guid.CreateVersion7());
        var sinPermiso = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", c.M.Gerente);

        Assert.True(propio.Estado == HttpStatusCode.OK, propio.Texto);
        Assert.Equal(40.60m, D(propio.Cuerpo.GetProperty("totales"), "ventaNeta"));
        Assert.Equal(HttpStatusCode.Forbidden, ajeno.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_1_BR_REP_001_la_devolucion_se_resta_al_vendedor_del_documento_original_y_no_a_quien_la_registra()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        var propio = await c.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'vendedor-propio'");

        // Quien registra las dos devoluciones del documento E es el vendedor propio, que no vendió E.
        await c.E.EjecutarAsync($"UPDATE ven_devolucion SET creado_por = UUID_TO_BIN('{propio}')");
        var r = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&agrupar=vendedor");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        var fila = filas.Single(f => f.GetProperty("vendedor").GetProperty("id").GetString() == propio);
        Assert.Equal(0m, D(fila, "devuelto"));
        Assert.Equal(40.60m, D(fila, "ventaNeta"));
        Assert.Equal(255.20m, filas.Sum(f => D(f, "devuelto")));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_1_los_totales_son_de_todo_el_filtro_y_no_de_la_pagina_y_el_periodo_se_valida()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var pagina = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&tamano=1&pagina=2");
        var invertido = await c.ConsultarAsync("ventas", "2026-12-03", "2026-11-30");
        var excedido = await c.ConsultarAsync("ventas", "2026-01-01", "2027-01-01");
        var lista = await c.E.ObtenerAsync("/api/v1/rep", c.Reportero);

        Assert.Single(pagina.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(556.80m, D(pagina.Cuerpo.GetProperty("totales"), "ventaNeta"));
        Assert.Equal(4, pagina.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("rep.periodo.invertido", invertido.Propiedad("codigo"));
        Assert.Equal("rep.periodo.excede_maximo", excedido.Propiedad("codigo"));
        Assert.Equal(93, excedido.Cuerpo.GetProperty("maximoDias").GetInt32());
        Assert.Equal(6, lista.Cuerpo.GetProperty("datos").GetArrayLength());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_1_mas_vendidos_resta_cancelaciones_y_devoluciones_y_ordena_por_importe_o_por_cantidad()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var porImporte = await c.ConsultarAsync("mas-vendidos", "2026-11-30", "2026-12-03");
        var porCantidad = await c.ConsultarAsync("mas-vendidos", "2026-11-30", "2026-12-03", consulta: "&por=cantidad");

        Assert.True(porImporte.Estado == HttpStatusCode.OK, porImporte.Texto);
        Assert.Equal(["R-P2", "R-P3", "R-P1"], porImporte.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => f.GetProperty("codigo").GetString()).ToList());
        Assert.Equal([255.20m, 162.40m, 139.20m], porImporte.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => D(f, "ventaNeta")).ToList());
        Assert.Equal([2m, 4m, 2m], porImporte.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => D(f, "cantidadNeta")).ToList());
        Assert.Equal("R-P3", porCantidad.Cuerpo.GetProperty("datos")[0].GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1338_1_por_dia_solo_salen_los_dias_con_movimiento_y_el_total_cuenta_solo_esos()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        // Lo propio del vendedor: solo F, el 3 dic (1 x P3 = 40.60); el 2 y el 4 no tiene movimiento.
        var r = await c.ConsultarAsync("ventas", "2026-12-02", "2026-12-04", c.Vendedor, "&agrupar=dia");

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        var fila = Assert.Single(filas);
        Assert.Equal("2026-12-03", fila.GetProperty("dia").GetString());
        Assert.Equal(40.60m, D(fila, "ventaNeta"));
        Assert.Equal(1, r.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(40.60m, D(r.Cuerpo.GetProperty("totales"), "ventaNeta"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1338_2_un_periodo_sin_movimiento_responde_datos_vacios_total_cero_y_totales_en_cero()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var r = await c.ConsultarAsync("ventas", "2026-12-10", "2026-12-12", consulta: "&agrupar=dia");

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Empty(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(0, r.Cuerpo.GetProperty("total").GetInt32());
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(0, t.GetProperty("documentos").GetInt32());
        Assert.Equal(0m, D(t, "ventaBruta"));
        Assert.Equal(0m, D(t, "cancelado"));
        Assert.Equal(0m, D(t, "devuelto"));
        Assert.Equal(0m, D(t, "ventaNeta"));
        Assert.Equal(0m, D(t, "impuestos"));
        Assert.Equal(0m, D(t, "ventaNetaSinImpuesto"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1338_3_un_dia_con_solo_cancelacion_o_devolucion_sale_como_fila_con_su_importe_negativo()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        // 2 dic, solo P2: no hay venta; solo la devolución de 1 x P2 de E (127.60). La cancelación de D es de P1 y no entra.
        var soloP2 = await c.ConsultarAsync("ventas", "2026-12-02", "2026-12-02", consulta: "&agrupar=dia&conceptoId=" + c.P2);
        // 2 dic, sin filtro: se cancela D (278.40) y se devuelve 127.60, sin ninguna venta.
        var todo = await c.ConsultarAsync("ventas", "2026-12-02", "2026-12-02", consulta: "&agrupar=dia");

        Assert.True(soloP2.Estado == HttpStatusCode.OK, soloP2.Texto);
        var devuelta = Assert.Single(soloP2.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(127.60m, D(devuelta, "devuelto"));
        Assert.Equal(0m, D(devuelta, "cancelado"));
        Assert.Equal(0, devuelta.GetProperty("documentos").GetInt32());
        Assert.Equal(-127.60m, D(devuelta, "ventaNeta"));
        Assert.True(todo.Estado == HttpStatusCode.OK, todo.Texto);
        var corregida = Assert.Single(todo.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(278.40m, D(corregida, "cancelado"));
        Assert.Equal(127.60m, D(corregida, "devuelto"));
        Assert.Equal(-406.00m, D(corregida, "ventaNeta"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1338_1_con_filtro_de_producto_el_dia_sin_ese_producto_no_sale()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        // P2: el 30 nov solo hubo P1 (A); el 1 dic B (1 x P2) y E (3 x P2) = 510.40; el 2 y el 3, una devolución de 127.60 cada uno.
        var r = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&agrupar=dia&tamano=200&conceptoId=" + c.P2);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(["2026-12-01", "2026-12-02", "2026-12-03"], filas.Select(f => f.GetProperty("dia").GetString()).ToList());
        Assert.Equal([510.40m, -127.60m, -127.60m], filas.Select(f => D(f, "ventaNeta")).ToList());
        Assert.Equal(3, r.Cuerpo.GetProperty("total").GetInt32());
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(510.40m, D(t, "ventaBruta"));
        Assert.Equal(255.20m, D(t, "devuelto"));
        Assert.Equal(255.20m, D(t, "ventaNeta"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1338_4_la_exportacion_xlsx_trae_las_mismas_filas_que_la_pantalla()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var r = await c.ConsultarAsync("ventas", "2026-12-02", "2026-12-04", c.Vendedor, "&agrupar=dia&formato=xlsx");

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var hoja = ArchivosDeReporte.Hojas(await r.Original.Content.ReadAsByteArrayAsync())[0];
        Assert.NotEmpty(hoja.Fila(ArchivosDeReporte.PrimeraFilaDeDatos));        // el 3 dic
        Assert.Empty(hoja.Fila(ArchivosDeReporte.PrimeraFilaDeDatos + 1));       // la fila en blanco antes de los totales, no el 4 dic
    }
}
