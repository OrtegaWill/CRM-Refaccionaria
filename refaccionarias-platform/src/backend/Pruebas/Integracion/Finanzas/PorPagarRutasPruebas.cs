using System.Net;
using System.Text.Json;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-002 §5.2 (IT-394, US-FIN-011a): lista, detalle y programacion de documentos por pagar por HTTP, con literales propios.</summary>
public sealed class PorPagarRutasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/fin/por-pagar";

    private static string[] Nombres(JsonElement objeto) => [.. objeto.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    [Fact(Timeout = 180_000)]
    public async Task US_FIN_011a_la_lista_va_por_vencimiento_filtra_y_el_detalle_trae_las_aplicaciones()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var uno = await e.ProveedorAsync(admin, "Proveedor Ficticio A");
        var dos = await e.ProveedorAsync(admin, "Proveedor Ficticio B");
        var b = PorPagarEscenario.Base;
        var tarde = await e.DocumentoAsync(admin, uno, 100m, "T", new DateOnly(2999, 1, 1));
        var viejo = await e.DocumentoAsync(admin, uno, 200m, "V", b.AddDays(5));
        var medio = await e.DocumentoAsync(admin, dos, 300m, "M", b.AddDays(10));
        await e.AplicarComoPagoAsync(medio, 300m);
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET estado = 'saldado' WHERE id = UUID_TO_BIN('{medio}')");

        var lista = await e.ObtenerAsync(Ruta, admin);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.Equal(["datos", "pagina", "tamano", "total"], Nombres(lista.Cuerpo));
        Assert.Equal(3, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal([viejo, medio, tarde], lista.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetGuid()));
        var primero = lista.Cuerpo.GetProperty("datos")[0];
        Assert.Equal(
            ["diasVencido", "estado", "fechaDocumento", "fechaProgramada", "folioProveedor", "id", "importe", "moneda", "origen", "proveedor", "proveedorId", "saldo", "sucursalId", "vence", "vencido", "version"],
            Nombres(primero));
        Assert.Equal("Proveedor Ficticio A", primero.GetProperty("proveedor").GetProperty("nombre").GetString());
        Assert.True(primero.GetProperty("vencido").GetBoolean());
        Assert.False(lista.Cuerpo.GetProperty("datos")[2].GetProperty("vencido").GetBoolean());
        Assert.Equal(0, lista.Cuerpo.GetProperty("datos")[2].GetProperty("diasVencido").GetInt32());

        Assert.Equal(2, (await e.ObtenerAsync($"{Ruta}?proveedorId={uno}", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync($"{Ruta}?estado=saldado", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync($"{Ruta}?vencidos=true", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, (await e.ObtenerAsync($"{Ruta}?venceHasta=2026-01-20", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync($"{Ruta}?programadoHasta=2026-12-31", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync($"{Ruta}?vencidos=quiza", admin)).Estado);
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync($"{Ruta}?estado=otro", admin)).Codigo);

        var detalle = await e.ObtenerAsync($"{Ruta}/{medio}", admin);
        Assert.Equal(HttpStatusCode.OK, detalle.Estado);
        var aplicacion = detalle.Cuerpo.GetProperty("aplicaciones")[0];
        Assert.Equal("pago", aplicacion.GetProperty("tipo").GetString());
        Assert.Equal(300m, aplicacion.GetProperty("importe").GetDecimal());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Ruta}/{Guid.CreateVersion7()}", admin)).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task US_FIN_011a_consultar_vale_con_cxp_consultar_programar_exige_administrar_y_sin_permiso_es_403()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var lector = await e.UsuarioCxpAsync("lector", PermisosDeFinanzas.CxpConsultar);
        var nadie = await e.UsuarioCxpAsync("nadie", PermisosDeFinanzas.AbonoRegistrar);
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio C");
        var doc = await e.DocumentoAsync(admin, proveedor, 50m, "L", PorPagarEscenario.Base.AddDays(3));

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Ruta, lector)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}/{doc}", lector)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Ruta, nadie)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Ruta}/{doc}", nadie)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync($"{Ruta}/{doc}/programacion", lector, new { fechaProgramada = "2026-02-01", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.EnviarAsync(HttpMethod.Get, Ruta, null)).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_V1B_12_programar_no_toca_el_saldo_pide_version_y_deja_bitacora_y_evento()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio D");
        var doc = await e.DocumentoAsync(admin, proveedor, 700m, "P", PorPagarEscenario.Base.AddDays(3));
        var ruta = $"{Ruta}/{doc}/programacion";

        var programada = await e.ReemplazarAsync(ruta, admin, new { fechaProgramada = "2026-03-05", version = 1 });
        Assert.Equal(HttpStatusCode.OK, programada.Estado);
        Assert.Equal("2026-03-05", programada.Propiedad("fechaProgramada"));
        Assert.Equal(2, programada.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(700m, programada.Cuerpo.GetProperty("saldo").GetDecimal());
        Assert.Equal(700m, await e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{doc}')"));
        Assert.Equal(1, (await e.ObtenerAsync($"{Ruta}?programadoHasta=2026-03-05", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync($"{Ruta}?programadoHasta=2026-03-04", admin)).Cuerpo.GetProperty("total").GetInt32());

        Assert.Equal(HttpStatusCode.Conflict, (await e.ReemplazarAsync(ruta, admin, new { fechaProgramada = "2026-04-01", version = 1 })).Estado);
        Assert.Equal("core.datos_invalidos", (await e.ReemplazarAsync(ruta, admin, new { fechaProgramada = "2026-04-01" })).Codigo);
        var quitada = await e.ReemplazarAsync(ruta, admin, new { fechaProgramada = (string?)null, version = 2 });
        Assert.Equal(HttpStatusCode.OK, quitada.Estado);
        Assert.Null(quitada.Propiedad("fechaProgramada"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_pagar' AND accion = 'programar'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.documento_pagar.programado'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_pagar' AND accion = 'programar' AND JSON_UNQUOTE(JSON_EXTRACT(valores_anteriores, '$.fecha_programada')) = '2026-03-05'"));

        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET estado = 'cancelado' WHERE id = UUID_TO_BIN('{doc}')");
        var cancelado = await e.ReemplazarAsync(ruta, admin, new { fechaProgramada = "2026-05-01", version = 3 });
        Assert.Equal("fin.por_pagar.no_abierto", cancelado.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"{Ruta}/{Guid.CreateVersion7()}/programacion", admin, new { fechaProgramada = "2026-05-01", version = 1 })).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_V1B_11_ninguna_ruta_escribe_ni_acepta_saldo_y_la_otra_sucursal_no_ve_el_documento()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var otra = await e.UsuarioEnLaSegundaSucursalAsync("otra", PorPagarEscenario.Todos);
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio E");
        var doc = await e.DocumentoAsync(admin, proveedor, 10m, "S", PorPagarEscenario.Base.AddDays(3));

        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(HttpMethod.Post, Ruta, admin, new { saldo = 0 })).Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(HttpMethod.Put, $"{Ruta}/{doc}", admin, new { saldo = 0 })).Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(HttpMethod.Patch, $"{Ruta}/{doc}", admin, new { saldo = 0 })).Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EnviarAsync(HttpMethod.Delete, $"{Ruta}/{doc}", admin)).Estado);
        foreach (var ajeno in new object[] { new { fechaProgramada = "2026-03-05", version = 1, saldo = 0m }, new { fechaProgramada = "2026-03-05", version = 1, importe = 1m } })
        {
            var rechazada = await e.ReemplazarAsync($"{Ruta}/{doc}/programacion", admin, ajeno);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazada.Estado);
            Assert.Equal("core.datos_invalidos", rechazada.Codigo);
        }

        Assert.Equal(1, await e.ConsultarEscalarAsync<int>($"SELECT version FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{doc}')"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_pagar' AND accion = 'programar'"));
        Assert.Equal(10m, await e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{doc}')"));

        Assert.Equal(0, (await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta, otra)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{Ruta}/{doc}", otra)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Put, $"{Ruta}/{doc}/programacion", otra, new { fechaProgramada = "2026-03-05", version = 2 })).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_V1B_12_dos_programaciones_simultaneas_con_la_misma_version_una_gana_y_la_otra_es_409()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio F");
        var doc = await e.DocumentoAsync(admin, proveedor, 70m, "K", PorPagarEscenario.Base.AddDays(3));
        var ruta = $"{Ruta}/{doc}/programacion";

        var respuestas = await Task.WhenAll(
            e.ReemplazarAsync(ruta, admin, new { fechaProgramada = "2026-03-05", version = 1 }), e.ReemplazarAsync(ruta, admin, new { fechaProgramada = "2026-03-06", version = 1 }));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], respuestas.Select(r => r.Estado).Order());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_pagar' AND accion = 'programar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.documento_pagar.programado'"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>($"SELECT version FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{doc}')"));
    }
}
