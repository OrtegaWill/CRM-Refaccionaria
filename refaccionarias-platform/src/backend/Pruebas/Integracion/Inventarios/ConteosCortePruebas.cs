using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>El corte de los movimientos de un conteo en la captura de cada línea (enmienda H-46 de SPEC-INV-002, DEC-226; AC-INV-10, CP-INV-69 a 76). Datos ficticios.</summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ConteosCortePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, string Admin, string Contador, string Supervisor, string Almacen, string Unidad, string A, string B, string C);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var contador = await e.UsuarioConLimiteAsync("contador", [PermisosDeInventarios.ConteoEjecutar, PermisosDeInventarios.ExistenciaConsultar], null);
        var supervisor = await e.UsuarioConLimiteAsync("supervisor", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        await e.SerieAsync(admin, "inv.conteo");
        await e.SerieAsync(admin, "inv.ajuste");
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var a = await e.ProductoAsync(admin, unidad, "CRT-A");
        var b = await e.ProductoAsync(admin, unidad, "CRT-B");
        var c = await e.ProductoAsync(admin, unidad, "CRT-C");
        foreach (var p in new[] { a, b, c })
        {
            Assert.True((await e.EntradaAsync(admin, p, almacen, 10m, 4m)).EsCorrecto);
        }

        return new Marco(e, admin, contador, supervisor, almacen, unidad, a, b, c);
    }

    /// <summary>Abre un conteo cíclico y adelanta el reloj: lo que se mueva después queda claramente posterior a la apertura.</summary>
    private static async Task<string> AbrirAsync(Marco m, params string[] conceptos)
    {
        var abre = await m.E.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = conceptos });
        Assert.True(abre.Estado == HttpStatusCode.Created, abre.Texto);
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        return abre.Propiedad("id")!;
    }

    private static async Task<int> VersionAsync(Marco m, string conteo) =>
        (await m.E.ObtenerAsync($"/api/v1/inv/conteos/{conteo}", m.Supervisor)).Cuerpo.GetProperty("version").GetInt32();

    private static async Task<RespuestaHttp> CapturarAsync(Marco m, string conteo, params (string Concepto, decimal Cantidad)[] lineas)
    {
        var version = await VersionAsync(m, conteo);
        var r = await m.E.PublicarAsync($"/api/v1/inv/conteos/{conteo}/capturar", m.Contador, new { lineas = lineas.Select(l => new { conceptoId = l.Concepto, cantidad = l.Cantidad }).ToArray(), version });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        return r;
    }

    private static async Task<RespuestaHttp> CerrarAsync(Marco m, string conteo) =>
        await m.E.PublicarAsync($"/api/v1/inv/conteos/{conteo}/cerrar", m.Contador, new { version = await VersionAsync(m, conteo) });

    private static async Task CerrarBienAsync(Marco m, string conteo)
    {
        var r = await CerrarAsync(m, conteo);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    private static async Task SalidaAsync(Marco m, string concepto, decimal cantidad)
    {
        var r = await m.E.SalidaAsync(m.Admin, concepto, m.Almacen, cantidad);
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(1));
    }

    private static async Task<JsonElement> LineaAsync(Marco m, string conteo, string codigo) =>
        (await m.E.ObtenerAsync($"/api/v1/inv/conteos/{conteo}?q={codigo}", m.Supervisor)).Cuerpo.GetProperty("lineas").EnumerateArray()
            .Single(l => l.GetProperty("codigo").GetString() == codigo);

    private static async Task AssertLineaAsync(Marco m, string conteo, string codigo, decimal foto, decimal durante, decimal diferencia)
    {
        var l = await LineaAsync(m, conteo, codigo);
        Assert.Equal((foto, durante, diferencia), (l.GetProperty("existenciaFoto").GetDecimal(), l.GetProperty("movimientosDurante").GetDecimal(), l.GetProperty("diferencia").GetDecimal()));
    }

    private static Task<decimal> ColumnaAsync(Marco m, string conteo, string concepto, string columna) =>
        m.E.ConsultarEscalarAsync<decimal>($"SELECT {columna} FROM inv_conteo_linea WHERE conteo_id = UUID_TO_BIN('{conteo}') AND concepto_id = UUID_TO_BIN('{concepto}')");

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_10_CP_INV_69_70_los_movimientos_posteriores_a_la_captura_no_entran_en_la_diferencia()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = await AbrirAsync(m, m.A, m.B);
        var captura = await CapturarAsync(m, id, (m.A, 10m), (m.B, 10m));
        Assert.DoesNotContain("movimientosDurante", captura.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("existenciaFoto", captura.Texto, StringComparison.Ordinal);
        await SalidaAsync(m, m.A, 2m);
        Assert.True((await e.EntradaAsync(m.Admin, m.B, m.Almacen, 5m, 4m)).EsCorrecto);

        await CerrarBienAsync(m, id);

        await AssertLineaAsync(m, id, "CRT-A", 10m, 0m, 0m);
        await AssertLineaAsync(m, id, "CRT-B", 10m, 0m, 0m);
        Assert.Equal(8m, await e.ExistenciaAsync(m.A, m.Almacen));
        Assert.Equal(15m, await e.ExistenciaAsync(m.B, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_71_un_movimiento_anterior_a_la_captura_se_descuenta_y_la_autorizacion_aplica_la_diferencia()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = await AbrirAsync(m, m.A);
        await SalidaAsync(m, m.A, 2m);
        await CapturarAsync(m, id, (m.A, 7m));

        await CerrarBienAsync(m, id);
        await AssertLineaAsync(m, id, "CRT-A", 10m, -2m, -1m);
        var autoriza = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", m.Supervisor, new { version = await VersionAsync(m, id) });

        Assert.True(autoriza.Estado == HttpStatusCode.OK, autoriza.Texto);
        Assert.Equal(7m, await e.ExistenciaAsync(m.A, m.Almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_72_recapturar_mueve_el_corte_y_la_captura_anterior_queda_en_bitacora()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = await AbrirAsync(m, m.A);
        await CapturarAsync(m, id, (m.A, 10m));
        await SalidaAsync(m, m.A, 2m);
        await CapturarAsync(m, id, (m.A, 8m));

        await CerrarBienAsync(m, id);

        await AssertLineaAsync(m, id, "CRT-A", 10m, -2m, 0m);
        Assert.Contains("\"anterior\": 10", await e.ConsultarEscalarAsync<string>("SELECT valores_nuevos FROM core_bitacora WHERE entidad = 'inv_conteo' AND accion = 'capturar' ORDER BY creado_en DESC, id DESC LIMIT 1"), StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_73_cada_linea_conserva_su_propio_corte_y_la_no_contada_no_lleva_movimientos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = await AbrirAsync(m, m.A, m.B, m.C);
        await CapturarAsync(m, id, (m.A, 10m));
        await SalidaAsync(m, m.A, 2m);
        await SalidaAsync(m, m.B, 2m);
        await SalidaAsync(m, m.C, 2m);
        await CapturarAsync(m, id, (m.B, 8m));

        await CerrarBienAsync(m, id);

        await AssertLineaAsync(m, id, "CRT-A", 10m, 0m, 0m);
        await AssertLineaAsync(m, id, "CRT-B", 10m, -2m, 0m);
        var c = await LineaAsync(m, id, "CRT-C");
        Assert.True(c.GetProperty("noContado").GetBoolean());
        Assert.False(c.TryGetProperty("movimientosDurante", out _), c.ToString());
        Assert.False(c.TryGetProperty("diferencia", out _), c.ToString());
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_74_el_producto_agregado_toma_como_foto_su_existencia_al_abrir()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var x = await e.ProductoAsync(m.Admin, m.Unidad, "CRT-X");
        var y = await e.ProductoAsync(m.Admin, m.Unidad, "CRT-Y");
        Assert.True((await e.EntradaAsync(m.Admin, x, m.Almacen, 6m, 4m)).EsCorrecto);
        var id = await AbrirAsync(m, m.A);
        await SalidaAsync(m, x, 1m);
        var captura = await CapturarAsync(m, id, (x, 5m), (y, 3m));
        Assert.DoesNotContain("existenciaFoto", captura.Texto, StringComparison.Ordinal);
        await SalidaAsync(m, x, 2m);

        await CerrarBienAsync(m, id);

        await AssertLineaAsync(m, id, "CRT-X", 6m, -1m, 0m);
        await AssertLineaAsync(m, id, "CRT-Y", 0m, 0m, 3m);
        Assert.Equal(3m, await e.ExistenciaAsync(x, m.Almacen));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_INV_75_la_captura_espera_la_salida_sin_confirmar_y_la_cuenta_antes_del_corte()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = await AbrirAsync(m, m.A);
        var dentro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var soltar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // La salida ya movió el saldo y sigue sin confirmar.
        var venta = e.ComoAsync(m.Admin, async s =>
        {
            var r = await s.GetRequiredService<IMovimientosPorDocumento>().RegistrarSalidasAsync(
                [new SalidaDeInventario(EscenarioInventarios.Linea("ven.documento_linea"), "salida_venta", Guid.Parse(m.A), Guid.Parse(m.Almacen), 2m, null)], CancellationToken.None);
            dentro.SetResult();
            await soltar.Task;
            return r;
        });
        Task<RespuestaHttp> captura;
        bool esperaba;
        try
        {
            await Task.WhenAny(dentro.Task, venta).WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(dentro.Task.IsCompleted, "La salida no llegó a aplicarse.");
            captura = e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new[] { new { conceptoId = m.A, cantidad = 8m } }, version = 1 });
            esperaba = await Task.WhenAny(captura, Task.Delay(TimeSpan.FromSeconds(3))) != captura;
        }
        finally
        {
            soltar.TrySetResult();
        }

        Assert.True((await venta).EsCorrecto);
        var respuesta = await captura;
        Assert.True(respuesta.Estado == HttpStatusCode.OK, respuesta.Texto);
        Assert.True(esperaba, "La captura no esperó el saldo que la salida tenía bloqueado.");
        await CerrarBienAsync(m, id);
        await AssertLineaAsync(m, id, "CRT-A", 10m, -2m, 0m);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_75_salidas_y_capturas_a_la_vez_dejan_la_salida_entera_antes_o_despues_del_corte()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = await AbrirAsync(m, m.A, m.B);
        for (var i = 0; i < 8; i++)
        {
            // Un producto que no está en el conteo, con 6 desde antes de la apertura (la fecha de su entrada es anterior).
            var nuevo = await e.ProductoAsync(m.Admin, m.Unidad, $"CRT-N{i}");
            var ahora = e.Reloj.Ahora;
            e.Reloj.Ahora = ahora.AddHours(-1);
            Assert.True((await e.EntradaAsync(m.Admin, nuevo, m.Almacen, 6m, 4m)).EsCorrecto);
            e.Reloj.Ahora = ahora;
            var version = await VersionAsync(m, id);

            var captura = e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas = new[] { new { conceptoId = m.B, cantidad = 1m }, new { conceptoId = nuevo, cantidad = 5m }, new { conceptoId = m.A, cantidad = 1m } }, version });
            var ventaA = e.SalidaAsync(m.Admin, m.A, m.Almacen, 1m);
            var ventaNuevo = e.SalidaAsync(m.Admin, nuevo, m.Almacen, 1m);
            await Task.WhenAll(captura, ventaA, ventaNuevo);

            var r = await captura;
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            Assert.True((await ventaA).EsCorrecto, (await ventaA).Error?.Mensaje);
            Assert.True((await ventaNuevo).EsCorrecto, (await ventaNuevo).Error?.Mensaje);
            Assert.Contains(await ColumnaAsync(m, id, m.A, "movimientos_durante"), new[] { -(decimal)i, -(decimal)(i + 1) });
            Assert.Equal(6m, await ColumnaAsync(m, id, nuevo, "existencia_foto"));
            Assert.Contains(await ColumnaAsync(m, id, nuevo, "movimientos_durante"), new[] { 0m, -1m });
            e.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        }

        var durante = await ColumnaAsync(m, id, m.A, "movimientos_durante");
        await CerrarBienAsync(m, id);
        await AssertLineaAsync(m, id, "CRT-A", 10m, durante, 1m - (10m + durante));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_76_una_linea_capturada_sin_corte_obliga_a_recapturar_antes_de_cerrar()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = await AbrirAsync(m, m.A, m.B, m.C);
        await CapturarAsync(m, id, (m.A, 10m), (m.B, 10m));
        // Como la dejó la versión anterior: capturada y sin corte.
        await e.EjecutarAsync($"UPDATE inv_conteo_linea SET movimientos_durante = NULL WHERE conteo_id = UUID_TO_BIN('{id}') AND concepto_id = UUID_TO_BIN('{m.A}')");

        var rechazo = await CerrarAsync(m, id);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazo.Estado);
        Assert.Equal("inv.conteo.recaptura_requerida", rechazo.Codigo);
        var pendiente = Assert.Single(rechazo.Cuerpo.GetProperty("lineas").EnumerateArray());
        Assert.Equal((m.A, "CRT-A"), (pendiente.GetProperty("conceptoId").GetString(), pendiente.GetProperty("codigo").GetString()));
        Assert.Equal((await LineaAsync(m, id, "CRT-A")).GetProperty("id").GetString(), pendiente.GetProperty("lineaId").GetString());
        Assert.Equal("abierto", (await e.ObtenerAsync($"/api/v1/inv/conteos/{id}", m.Supervisor)).Propiedad("estado"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.conteo.cerrado'"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'inv_conteo' AND accion = 'cerrar'"));

        await SalidaAsync(m, m.A, 3m);
        await CapturarAsync(m, id, (m.A, 7m));
        await CerrarBienAsync(m, id);
        await AssertLineaAsync(m, id, "CRT-A", 10m, -3m, 0m);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_73_una_captura_de_doscientas_lineas_fija_todos_los_cortes()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var productos = new List<string>();
        for (var i = 0; i < 200; i++)
        {
            productos.Add(await e.ProductoAsync(m.Admin, m.Unidad, $"CRT-V{i:000}"));
        }

        // La mitad entra en el alcance al abrir; la otra mitad se agrega al capturar.
        var id = await AbrirAsync(m, [.. productos.Take(100)]);
        await SalidaAsync(m, m.A, 1m);
        var reloj = System.Diagnostics.Stopwatch.StartNew();
        await CapturarAsync(m, id, [.. productos.Select(p => (p, 1m))]);
        Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(30), $"La captura tardó {reloj.Elapsed}.");
        await CerrarBienAsync(m, id);

        Assert.Equal(200, await e.ContarAsync("inv_conteo_linea", "movimientos_durante = 0 AND existencia_foto = 0 AND diferencia = 1"));
    }
}
