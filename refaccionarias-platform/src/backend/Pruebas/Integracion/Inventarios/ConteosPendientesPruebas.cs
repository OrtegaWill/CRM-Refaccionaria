using System.Net;
using MySqlConnector;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Conteos cerrados sin autorizar (enmienda de SPEC-INV-002, R27; CP-INV-62 a 68). Datos ficticios.</summary>
public sealed class ConteosPendientesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, string Admin, string Contador, string Supervisor, string Almacen, string A, string B);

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
        var a = await e.ProductoAsync(admin, unidad, "CNP-A");
        var b = await e.ProductoAsync(admin, unidad, "CNP-B");
        Assert.True((await e.EntradaAsync(admin, a, almacen, 10m, 10m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, b, almacen, 5m, 4m)).EsCorrecto);
        return new Marco(e, admin, contador, supervisor, almacen, a, b);
    }

    private static Task<RespuestaHttp> AbrirAsync(Marco m, params string[] conceptos) =>
        m.E.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = m.Almacen, tipo = "ciclico", conceptoIds = conceptos });

    private static Task<RespuestaHttp> CapturarAsync(Marco m, string conteo, string concepto, decimal cantidad, int version) =>
        m.E.PublicarAsync($"/api/v1/inv/conteos/{conteo}/capturar", m.Contador, new { lineas = new[] { new { conceptoId = concepto, cantidad } }, version });

    /// <summary>Un conteo cerrado de A con tres piezas de menos y, si se pide, también de B con dos de menos.</summary>
    private static async Task<string> CerradoAsync(Marco m, bool conB = false)
    {
        var abre = await AbrirAsync(m, conB ? [m.A, m.B] : [m.A]);
        Assert.True(abre.Estado == HttpStatusCode.Created, abre.Texto);
        var id = abre.Propiedad("id")!;
        object[] lineas = conB ? [new { conceptoId = m.A, cantidad = 7m }, new { conceptoId = m.B, cantidad = 3m }] : [new { conceptoId = m.A, cantidad = 7m }];
        var captura = await m.E.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", m.Contador, new { lineas, version = 1 });
        Assert.True(captura.Estado == HttpStatusCode.OK, captura.Texto);
        var cierra = await m.E.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", m.Contador, new { version = 2 });
        Assert.True(cierra.Estado == HttpStatusCode.OK, cierra.Texto);
        return id;
    }

    private static Task EstadoAsync(Marco m, string conteo, string estado) =>
        m.E.EjecutarAsync($"UPDATE inv_conteo SET estado = '{estado}' WHERE id = UUID_TO_BIN('{conteo}')");

    /// <summary>Dos conteos cerrados del mismo producto, como los que pudieron quedar antes del cambio.</summary>
    private static async Task<(string A, string B)> DosCerradosAsync(Marco m, bool segundoConB = false)
    {
        var a = await CerradoAsync(m);
        await EstadoAsync(m, a, "cancelado");
        var b = await CerradoAsync(m, segundoConB);
        await EstadoAsync(m, a, "cerrado");
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        return (a, b);
    }

    private static async Task<RespuestaHttp> AutorizarAsync(Marco m, string conteo) =>
        await m.E.PublicarAsync($"/api/v1/inv/conteos/{conteo}/autorizar", m.Supervisor, new { version = (await m.E.ObtenerAsync($"/api/v1/inv/conteos/{conteo}", m.Supervisor)).Cuerpo.GetProperty("version").GetInt32() });

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_62_63_64_un_conteo_cerrado_sin_autorizar_no_deja_abrir_ni_agregar_el_mismo_producto()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var a = await CerradoAsync(m);

        var abre = await AbrirAsync(m, m.A);
        Assert.Equal("inv.conteo.producto_en_otro_conteo", abre.Codigo);
        Assert.Equal((a, "cerrado"), (abre.Propiedad("conteoId"), abre.Propiedad("estado")));

        var otro = await AbrirAsync(m, m.B);
        var captura = await CapturarAsync(m, otro.Propiedad("id")!, m.A, 1m, 1);
        Assert.Equal("inv.conteo.producto_en_otro_conteo", captura.Codigo);
        Assert.Equal("cerrado", captura.Propiedad("estado"));

        var autoriza = await AutorizarAsync(m, a);
        Assert.True(autoriza.Estado == HttpStatusCode.OK, autoriza.Texto);
        Assert.Equal(HttpStatusCode.Created, (await AbrirAsync(m, m.A)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_65_con_datos_previos_el_segundo_conteo_no_ajusta_otra_vez()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (a, b) = await DosCerradosAsync(m, segundoConB: true);

        var primero = await AutorizarAsync(m, a);
        Assert.True(primero.Estado == HttpStatusCode.OK, primero.Texto);
        var segundo = await AutorizarAsync(m, b);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, segundo.Estado);
        Assert.Equal("inv.conteo.ajuste_posterior", segundo.Codigo);
        var lineas = segundo.Cuerpo.GetProperty("lineas");
        Assert.Equal(1, lineas.GetArrayLength());
        Assert.Equal(("CNP-A", a), (lineas[0].GetProperty("codigo").GetString(), lineas[0].GetProperty("conteoId").GetString()));
        Assert.Equal((7m, 5m), (await e.ExistenciaAsync(m.A, m.Almacen), await e.ExistenciaAsync(m.B, m.Almacen)));

        // Sin esa línea sí se autoriza: ajusta la de B y no la excluida.
        var visto = (await e.ObtenerAsync($"/api/v1/inv/conteos/{b}", m.Supervisor)).Cuerpo;
        var deB = visto.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("codigo").GetString() == "CNP-B").GetProperty("id").GetString();
        var sinEsa = await e.PublicarAsync($"/api/v1/inv/conteos/{b}/autorizar", m.Supervisor, new { lineaIds = new[] { deB }, version = visto.GetProperty("version").GetInt32() });
        Assert.True(sinEsa.Estado == HttpStatusCode.OK, sinEsa.Texto);
        Assert.Equal((7m, 3m), (await e.ExistenciaAsync(m.A, m.Almacen), await e.ExistenciaAsync(m.B, m.Almacen)));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_66_dos_autorizaciones_a_la_vez_esperan_el_almacen_y_ajustan_una_sola_vez()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var (a, b) = await DosCerradosAsync(m);

        Task<RespuestaHttp>[] pendientes;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();
            await using (var cmd = new MySqlCommand($"SELECT id FROM inv_almacen WHERE id = UUID_TO_BIN('{m.Almacen}') FOR UPDATE", conexion, tx))
            {
                _ = await cmd.ExecuteScalarAsync();
            }

            pendientes = [AutorizarAsync(m, a), AutorizarAsync(m, b)];
            await Task.Delay(1500);
            Assert.All(pendientes, t => Assert.False(t.IsCompleted, "La autorización debe esperar el candado del almacén."));
            await tx.CommitAsync();
        }

        var respuestas = await Task.WhenAll(pendientes);
        _ = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.OK);
        _ = Assert.Single(respuestas, r => r.Codigo == "inv.conteo.ajuste_posterior");
        Assert.Equal(7m, await e.ExistenciaAsync(m.A, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_67_las_ventas_entre_el_cierre_y_la_autorizacion_no_cambian_la_diferencia()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var a = await CerradoAsync(m);
        Assert.True((await e.SalidaAsync(m.Admin, m.A, m.Almacen, 2m)).EsCorrecto);

        var visto = await e.ObtenerAsync($"/api/v1/inv/conteos/{a}", m.Supervisor);
        Assert.Equal(-3m, visto.Cuerpo.GetProperty("lineas")[0].GetProperty("diferencia").GetDecimal());
        var autoriza = await AutorizarAsync(m, a);
        Assert.True(autoriza.Estado == HttpStatusCode.OK, autoriza.Texto);
        Assert.Equal(5m, await e.ExistenciaAsync(m.A, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_196_un_ajuste_manual_posterior_al_cierre_no_bloquea_la_autorizacion_del_conteo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var a = await CerradoAsync(m);
        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        var motivo = await e.MotivoAsync(m.Admin);
        var solicitud = await e.PublicarAsync("/api/v1/inv/ajustes", m.Admin, new { clase = "ajuste", almacenId = m.Almacen, motivoId = motivo, observaciones = "Prueba", lineas = new[] { new { conceptoId = m.A, sentido = -1, cantidad = 1m } } });
        Assert.True(solicitud.Estado == HttpStatusCode.Created, solicitud.Texto);
        var aplicado = await e.PublicarAsync($"/api/v1/inv/ajustes/{solicitud.Propiedad("id")}/autorizar", m.Supervisor, new { version = 1 });
        Assert.True(aplicado.Estado == HttpStatusCode.OK, aplicado.Texto);
        Assert.Equal(9m, await e.ExistenciaAsync(m.A, m.Almacen));

        var autoriza = await AutorizarAsync(m, a);
        Assert.True(autoriza.Estado == HttpStatusCode.OK, autoriza.Texto);
        Assert.Equal(6m, await e.ExistenciaAsync(m.A, m.Almacen));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_INV_68_el_mismo_producto_en_dos_almacenes_se_cuenta_de_forma_independiente()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var otro = await e.AlmacenAsync(m.Admin, "SEGUNDO");
        Assert.True((await e.EntradaAsync(m.Admin, m.A, otro, 6m, 10m)).EsCorrecto);
        var a = await CerradoAsync(m);

        var abre = await e.PublicarAsync("/api/v1/inv/conteos", m.Contador, new { almacenId = otro, tipo = "ciclico", conceptoIds = new[] { m.A } });
        Assert.True(abre.Estado == HttpStatusCode.Created, abre.Texto);
        var b = abre.Propiedad("id")!;
        Assert.Equal(HttpStatusCode.OK, (await CapturarAsync(m, b, m.A, 4m, 1)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/inv/conteos/{b}/cerrar", m.Contador, new { version = 2 })).Estado);

        m.E.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        var primero = await AutorizarAsync(m, a);
        Assert.True(primero.Estado == HttpStatusCode.OK, primero.Texto);
        var segundo = await AutorizarAsync(m, b);
        Assert.True(segundo.Estado == HttpStatusCode.OK, segundo.Texto);
        Assert.Equal((7m, 4m), (await e.ExistenciaAsync(m.A, m.Almacen), await e.ExistenciaAsync(m.A, otro)));
    }
}
