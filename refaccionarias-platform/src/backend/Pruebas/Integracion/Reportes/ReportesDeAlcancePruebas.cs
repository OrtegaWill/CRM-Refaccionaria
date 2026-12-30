using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 1, SPEC-REP-001 §6.1 punto 1: aislamiento entre empresas y entre sucursales, <c>alcance=empresa</c>, alcance propio y módulo apagado.
/// Los datos de otra sucursal u otra empresa se logran moviendo documentos ya creados por la API (no hay otra forma de tener ventas ahí en una sola sesión).
/// </summary>
public sealed class ReportesDeAlcancePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private static async Task MoverAsync(ConjuntoDeVentas c, string where, Guid empresa, Guid sucursal)
    {
        var destino = $"empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}')";
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        await c.E.EjecutarAsync($"UPDATE ven_devolucion SET {destino} WHERE documento_id IN (SELECT id FROM (SELECT id FROM ven_documento WHERE {where}) x)");
        await c.E.EjecutarAsync($"UPDATE ven_cancelacion SET {destino} WHERE documento_id IN (SELECT id FROM (SELECT id FROM ven_documento WHERE {where}) x)");
        await c.E.EjecutarAsync($"UPDATE ven_documento SET {destino} WHERE {where}");
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 1");
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_los_documentos_de_otra_sucursal_o_de_otra_empresa_no_salen_en_ningun_reporte_ni_con_alcance_de_empresa()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        await MoverAsync(c, "1 = 1", EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        var otraSucursal = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03");
        var devolucionesOtraSucursal = await c.ConsultarAsync("devoluciones", "2026-11-30", "2026-12-03");
        var vendedoresOtraSucursal = await c.ConsultarAsync("vendedores", "2026-11-30", "2026-12-03");
        Assert.True(otraSucursal.Estado == HttpStatusCode.OK, otraSucursal.Texto);
        Assert.Equal(0m, D(otraSucursal.Cuerpo.GetProperty("totales"), "ventaBruta"));
        Assert.Equal(0m, D(otraSucursal.Cuerpo.GetProperty("totales"), "ventaNeta"));
        Assert.Equal(0, devolucionesOtraSucursal.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, vendedoresOtraSucursal.Cuerpo.GetProperty("total").GetInt32());

        await MoverAsync(c, "1 = 1", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);
        var otraEmpresa = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&alcance=empresa");
        Assert.True(otraEmpresa.Estado == HttpStatusCode.OK, otraEmpresa.Texto);
        Assert.Equal(0m, D(otraEmpresa.Cuerpo.GetProperty("totales"), "ventaBruta"));
        Assert.Equal(0m, D(otraEmpresa.Cuerpo.GetProperty("totales"), "ventaNeta"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_alcance_de_empresa_con_asignacion_de_empresa_suma_todas_las_sucursales_y_la_sesion_solo_la_suya()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        await MoverAsync(c, "total = 139.20", EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);   // la venta A, sin correcciones

        var sucursal = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03");
        var empresa = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&alcance=empresa");

        Assert.Equal(556.80m - 139.20m, D(sucursal.Cuerpo.GetProperty("totales"), "ventaNeta"));
        Assert.Equal("sucursal", sucursal.Cuerpo.GetProperty("alcance").GetString());
        Assert.True(empresa.Estado == HttpStatusCode.OK, empresa.Texto);
        Assert.Equal("empresa", empresa.Cuerpo.GetProperty("alcance").GetString());
        Assert.Equal(556.80m, D(empresa.Cuerpo.GetProperty("totales"), "ventaNeta"));
        Assert.Equal(1293.40m, D(empresa.Cuerpo.GetProperty("totales"), "ventaBruta"));

        // SPEC-REP-001 §6.1 punto 1: con alcance de empresa, la columna `sucursal` va primero y cada fila dice de cuál es; sin él, no hay columna.
        Assert.Equal("sucursal", empresa.Cuerpo.GetProperty("columnas")[0].GetProperty("clave").GetString());
        Assert.DoesNotContain(sucursal.Cuerpo.GetProperty("columnas").EnumerateArray(), x => x.GetProperty("clave").GetString() == "sucursal");
        var porSucursal = empresa.Cuerpo.GetProperty("datos").EnumerateArray().GroupBy(f => f.GetProperty("sucursal").GetString()).ToDictionary(g => g.Key!, g => g.Sum(f => D(f, "ventaNeta")));
        Assert.Equal(2, porSucursal.Count);
        Assert.Equal([139.20m, 417.60m], porSucursal.Values.OrderBy(x => x).ToArray());
        Assert.Equal(4, empresa.Cuerpo.GetProperty("total").GetInt32());     // IT-1338: solo días con movimiento; esta sucursal el 1, 2 y 3 dic, la otra solo el 30 nov (A)
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_alcance_de_empresa_con_dos_asignaciones_de_sucursal_suma_las_dos_y_sin_ninguna_de_empresa_o_con_alcance_propio_es_403()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        await MoverAsync(c, "total = 139.20", EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);

        var (usuario, rol) = await c.E.CrearUsuarioConRolAsync("dos-sucursales", ["rep.ventas.consultar"], TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var asignada = await c.E.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuario.Id, rol.Id, TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId,
            SolicitanteDePrueba.Con(["rep.ventas.consultar"]), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        var dos = await c.E.TokenDeAsync("dos-sucursales");
        var (_, _) = await c.E.CrearUsuarioConRolAsync("una-sucursal", ["rep.ventas.consultar"], TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var una = await c.E.TokenDeAsync("una-sucursal");

        var conDos = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", dos, "&alcance=empresa");
        var conUna = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", una, "&alcance=empresa");
        var propias = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", c.Vendedor, "&alcance=empresa");

        Assert.True(conDos.Estado == HttpStatusCode.OK, conDos.Texto);
        Assert.Equal(556.80m, D(conDos.Cuerpo.GetProperty("totales"), "ventaNeta"));
        Assert.True(conUna.Estado == HttpStatusCode.OK, conUna.Texto);
        Assert.Equal(556.80m - 139.20m, D(conUna.Cuerpo.GetProperty("totales"), "ventaNeta"));      // la única sucursal que cubre
        Assert.Equal(HttpStatusCode.Forbidden, propias.Estado);
        Assert.Equal("rep.alcance.no_permitido", propias.Propiedad("codigo"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_3_el_vendedor_con_alcance_propio_no_filtra_por_otro_vendedor_real_y_si_pide_el_suyo_ve_lo_suyo()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        var otro = await c.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'reportero'");
        var suyo = await c.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'vendedor-propio'");

        var ajeno = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", c.Vendedor, "&vendedorId=" + otro);
        var propio = await c.ConsultarAsync("vendedores", "2026-11-30", "2026-12-03", c.Vendedor, "&vendedorId=" + suyo);

        Assert.Equal(HttpStatusCode.Forbidden, ajeno.Estado);
        Assert.Equal("core.permiso.denegado", ajeno.Propiedad("codigo"));
        Assert.True(propio.Estado == HttpStatusCode.OK, propio.Texto);
        Assert.Equal(40.60m, D(propio.Cuerpo.GetProperty("totales"), "ventaNeta"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_6_con_ventas_apagado_su_reporte_no_esta_disponible_y_la_lista_no_lo_ofrece()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        await c.E.EjecutarAsync(
            $"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'ven', 0, UTC_TIMESTAMP(3)) "
            + "ON DUPLICATE KEY UPDATE habilitado = 0");

        var r = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03");
        var lista = await c.E.ObtenerAsync("/api/v1/rep", c.Reportero);

        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
        Assert.Equal("core.modulo.deshabilitado", r.Propiedad("codigo"));
        Assert.DoesNotContain(lista.Cuerpo.GetProperty("datos").EnumerateArray(), f => f.GetProperty("reporte").GetString() == "ventas");
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_1_rep_moneda_mezclada_no_puede_ocurrir_en_E1_todo_documento_lleva_la_moneda_de_la_empresa_que_el_reporte_informa()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        var r = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03");

        var monedaDeLaEmpresa = await c.E.ConsultarEscalarAsync<string>("SELECT moneda FROM core_empresa WHERE id = UUID_TO_BIN('" + EscenarioDeSesion.EmpresaId + "')");
        Assert.Equal(1, await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(DISTINCT moneda) FROM ven_documento"));
        Assert.Equal(6, await c.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ven_documento WHERE moneda = '{monedaDeLaEmpresa}'"));
        Assert.Equal(monedaDeLaEmpresa, r.Cuerpo.GetProperty("moneda").GetString());
    }
}
