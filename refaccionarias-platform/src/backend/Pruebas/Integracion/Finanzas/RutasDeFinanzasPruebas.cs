using System.Net;
using System.Text.Json;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-001 §5.1 (IT-043, criterios 2, 7, 8 y 9): las rutas de FIN por HTTP y su contraste con los tipos de las pantallas (IT-038), con literales propios.</summary>
public sealed class RutasDeFinanzasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string[] Nombres(JsonElement objeto) => [.. objeto.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    private static string[] Esperados(params string[] nombres) => [.. nombres.Order(StringComparer.Ordinal)];

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_02_la_linea_se_crea_con_PUT_pide_version_para_cambiar_y_no_tiene_valores_iniciales()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var cajero = await e.UsuarioFinAsync("cajero", PermisosDeFinanzas.AbonoRegistrar);
        var cliente = await e.ClienteAsync(admin, "Cliente de rutas");

        Assert.Equal("fin.credito.sin_linea", (await e.ObtenerAsync($"/api/v1/fin/creditos/{cliente}", admin)).Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.LineaAsync(cajero, cliente, 100m, 5)).Estado);

        var creada = await e.LineaAsync(admin, cliente, 10_000m, 30);
        Assert.Equal(HttpStatusCode.Created, creada.Estado);
        Assert.EndsWith($"/api/v1/fin/creditos/{cliente}", creada.Original.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Equal(
            Esperados("terceroId", "tercero", "limite", "diasPlazo", "estado", "saldo", "disponible", "excedido", "vencido", "version", "actualizadoEn"), Nombres(creada.Cuerpo));
        Assert.Equal(Esperados("bloqueado", "documentos", "importe", "diasMaximo"), Nombres(creada.Cuerpo.GetProperty("vencido")));
        Assert.Equal(Esperados("id", "nombre"), Nombres(creada.Cuerpo.GetProperty("tercero")));
        Assert.Equal("activa", creada.Propiedad("estado"));
        Assert.Equal(10_000m, creada.Cuerpo.GetProperty("disponible").GetDecimal());
        Assert.Equal(1, creada.Cuerpo.GetProperty("version").GetInt32());

        Assert.Equal("core.datos_invalidos", (await e.LineaAsync(admin, cliente, 20_000m, 30)).Codigo);
        Assert.Equal(HttpStatusCode.Conflict, (await e.LineaAsync(admin, cliente, 20_000m, 30, version: 9)).Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.LineaAsync(admin, cliente, -1m, 30, version: 1)).Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ReemplazarAsync($"/api/v1/fin/creditos/{cliente}", admin, new { limite = 5m, diasPlazo = 2.5m, version = 1 })).Estado);
        Assert.Equal("fin.credito.motivo_requerido", (await e.LineaAsync(admin, cliente, 20_000m, 30, version: 1, estado: "cancelada")).Codigo);

        var cambiada = await e.LineaAsync(admin, cliente, 20_000m, 45, version: 1);
        Assert.Equal(HttpStatusCode.OK, cambiada.Estado);
        Assert.Equal(2, cambiada.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'fin_linea_credito'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.linea_credito.actualizada'"));

        // Bajar el límite por debajo del saldo está permitido y deja la línea excedida.
        _ = await e.VentaConFolioAsync(admin, cliente, 5_000m, 1);
        var baja = await e.LineaAsync(admin, cliente, 1_000m, 45, version: 2);
        Assert.True(baja.Cuerpo.GetProperty("excedido").GetBoolean());
        Assert.Equal(0m, baja.Cuerpo.GetProperty("disponible").GetDecimal());
        Assert.Equal(5_000m, baja.Cuerpo.GetProperty("saldo").GetDecimal());

        var publico = await e.EnOperacionAsync(s => Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Plataforma.Terceros.Contratos.ITerceros>(s).PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));
        Assert.Equal("fin.credito.cliente_no_valido", (await e.LineaAsync(admin, publico.Id.ToString(), 100m, 5)).Codigo);

        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Ajeno', 'activo', 'ajeno', UTC_TIMESTAMP(3))");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/fin/creditos/{ajeno}", admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.LineaAsync(admin, ajeno.ToString(), 100m, 5)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/fin/por-cobrar/estado-cuenta/{ajeno}", admin)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_07_la_misma_clave_de_idempotencia_devuelve_lo_mismo_y_con_otros_datos_se_rechaza()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var cliente = await e.ClienteAsync(admin, "Cliente idempotente");

        var uno = await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/fin/creditos/{cliente}", admin, new { limite = 100m, diasPlazo = 5 }, "clave-1");
        var dos = await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/fin/creditos/{cliente}", admin, new { limite = 100m, diasPlazo = 5 }, "clave-1");
        var tres = await e.ConClaveAsync(HttpMethod.Put, $"/api/v1/fin/creditos/{cliente}", admin, new { limite = 999m, diasPlazo = 5 }, "clave-1");

        Assert.Equal(HttpStatusCode.Created, uno.Estado);
        Assert.Equal(HttpStatusCode.Created, dos.Estado);
        Assert.Equal(uno.Texto, dos.Texto);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tres.Estado);
        Assert.Equal("core.idempotencia.cuerpo_distinto", tres.Codigo);
        Assert.Equal(1, await e.ContarAsync("fin_linea_credito"));
    }

    [Fact(Timeout = 120_000)]
    public async Task FIN_no_tiene_ruta_para_cobrar_ni_para_editar_documentos_abonos_o_saldos()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var id = Guid.CreateVersion7();

        foreach (var (metodo, ruta) in new[]
        {
            (HttpMethod.Post, "/api/v1/fin/abonos"), (HttpMethod.Put, $"/api/v1/fin/abonos/{id}"), (HttpMethod.Delete, $"/api/v1/fin/abonos/{id}"), (HttpMethod.Patch, $"/api/v1/fin/abonos/{id}"),
            (HttpMethod.Post, "/api/v1/fin/por-cobrar"), (HttpMethod.Put, $"/api/v1/fin/por-cobrar/{id}"), (HttpMethod.Delete, $"/api/v1/fin/por-cobrar/{id}"), (HttpMethod.Patch, $"/api/v1/fin/por-cobrar/{id}"),
            (HttpMethod.Post, "/api/v1/fin/saldos-favor"), (HttpMethod.Put, "/api/v1/fin/saldos-favor"), (HttpMethod.Delete, "/api/v1/fin/creditos/" + id),
        })
        {
            var r = await e.EnviarAsync(metodo, ruta, admin, metodo == HttpMethod.Delete ? null : new { saldo = 1m });
            Assert.True(r.Estado == HttpStatusCode.MethodNotAllowed, $"{metodo} {ruta}: {(int)r.Estado} {r.Texto}");
            Assert.Equal("core.ruta.metodo_no_permitido", r.Codigo);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_FIN_08_las_consultas_devuelven_el_contrato_de_las_pantallas_y_el_cajero_ve_a_un_cliente_a_la_vez()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var cajero = await e.UsuarioFinAsync("cajero", PermisosDeFinanzas.AbonoRegistrar);
        var sinPermisos = await e.UsuarioFinAsync("nadie", Plataforma.Core.Contratos.PermisosDeCore.ParametroEditar);
        await e.SerieDeAbonosAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente de consultas"), 10_000m, 30);
        _ = await e.VentaConFolioAsync(admin, cliente, 300m, 2);
        var viejo = await e.VentaConFolioAsync(admin, cliente, 500m, 1, fecha: DateTimeOffset.UtcNow.AddDays(-60));
        var abono = (await e.AbonarAsync(admin, cliente, 900m, excedente: ExcedenteDeAbono.SaldoFavor)).Valor;

        var lista = await e.ObtenerAsync($"/api/v1/fin/por-cobrar?terceroId={cliente}", admin);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.Equal(Esperados("datos", "pagina", "tamano", "total"), Nombres(lista.Cuerpo));
        var primero = lista.Cuerpo.GetProperty("datos")[0];
        Assert.Equal(
            Esperados("id", "terceroId", "documentoVentaId", "folio", "fechaDocumento", "importe", "saldo", "vence", "vencido", "diasVencido", "estado", "sucursalId", "aplicaciones", "origen"), Nombres(primero));
        Assert.Equal("S1V-0001", primero.GetProperty("folio").GetString());
        Assert.Equal(0m, primero.GetProperty("saldo").GetDecimal());
        Assert.Equal("saldado", primero.GetProperty("estado").GetString());
        Assert.False(primero.GetProperty("vencido").GetBoolean());

        var vencidos = await e.ObtenerAsync($"/api/v1/fin/por-cobrar?terceroId={cliente}&vencidos=true", admin);
        Assert.Equal(0, vencidos.Cuerpo.GetProperty("total").GetInt32());
        var abiertos = await e.ObtenerAsync($"/api/v1/fin/por-cobrar?terceroId={cliente}&estado=abierto", admin);
        Assert.Equal(0, abiertos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync($"/api/v1/fin/por-cobrar?terceroId={cliente}&estado=roto", admin)).Estado);

        var detalle = await e.ObtenerAsync($"/api/v1/fin/por-cobrar/{viejo.DocumentoPorCobrarId}", admin);
        var aplicacion = Assert.Single(detalle.Cuerpo.GetProperty("aplicaciones").EnumerateArray());
        Assert.Equal(Esperados("id", "tipo", "origenId", "importe", "creadoEn", "compensaAId"), Nombres(aplicacion));
        Assert.Equal("abono", aplicacion.GetProperty("tipo").GetString());
        Assert.Equal(abono.Id.ToString(), aplicacion.GetProperty("origenId").GetString());

        var estado = await e.ObtenerAsync($"/api/v1/fin/por-cobrar/estado-cuenta/{cliente}", cajero);
        Assert.Equal(HttpStatusCode.OK, estado.Estado);
        Assert.Equal(
            Esperados("tercero", "linea", "moneda", "desde", "hasta", "saldoInicial", "movimientos", "saldoFinal", "documentosAbiertos", "saldoFavor", "vencido", "disponible"), Nombres(estado.Cuerpo));
        Assert.Equal(Esperados("fecha", "tipo", "documento", "referencia", "cargo", "abono", "saldo"), Nombres(estado.Cuerpo.GetProperty("movimientos")[0]));
        Assert.Equal(["cargo", "cargo", "abono", "abono"], estado.Cuerpo.GetProperty("movimientos").EnumerateArray().Select(m => m.GetProperty("tipo").GetString()!).ToArray());
        Assert.Equal(0m, estado.Cuerpo.GetProperty("saldoFinal").GetDecimal());
        Assert.Equal(800m, estado.Cuerpo.GetProperty("movimientos")[1].GetProperty("saldo").GetDecimal());
        Assert.Equal(0, estado.Cuerpo.GetProperty("documentosAbiertos").GetArrayLength());
        Assert.Equal(100m, estado.Cuerpo.GetProperty("saldoFavor").GetProperty("saldo").GetDecimal());
        Assert.Equal(10_000m, estado.Cuerpo.GetProperty("disponible").GetDecimal());
        Assert.Equal(Esperados("limite", "diasPlazo", "estado"), Nombres(estado.Cuerpo.GetProperty("linea")));
        Assert.Equal(Esperados("bloqueado", "importe"), Nombres(estado.Cuerpo.GetProperty("vencido")));
        Assert.Equal(abono.Folio, estado.Cuerpo.GetProperty("movimientos")[2].GetProperty("referencia").GetString());

        var abonos = await e.ObtenerAsync($"/api/v1/fin/abonos?terceroId={cliente}&folio={abono.Folio}", cajero);
        Assert.Equal(1, abonos.Cuerpo.GetProperty("total").GetInt32());
        var uno = await e.ObtenerAsync($"/api/v1/fin/abonos/{abono.Id}", cajero);
        Assert.Equal(
            Esperados("id", "folio", "terceroId", "tercero", "importe", "aplicaciones", "saldoFavor", "estado", "reversa", "registradoPor", "creadoEn", "version"), Nombres(uno.Cuerpo));
        Assert.Equal(Esperados("documentoPorCobrarId", "folio", "importe", "saldoDespues"), Nombres(uno.Cuerpo.GetProperty("aplicaciones")[0]));
        Assert.Equal(Esperados("id", "importe"), Nombres(uno.Cuerpo.GetProperty("saldoFavor")));
        Assert.Equal("vigente", uno.Propiedad("estado"));
        Assert.Equal(1, uno.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal("Persona admin", uno.Cuerpo.GetProperty("registradoPor").GetProperty("nombre").GetString());

        var saldos = await e.ObtenerAsync($"/api/v1/fin/saldos-favor?terceroId={cliente}&conSaldo=true", cajero);
        Assert.Equal(Esperados("datos", "pagina", "tamano", "total", "saldoTotal"), Nombres(saldos.Cuerpo));
        Assert.Equal(Esperados("id", "terceroId", "origen", "importe", "aplicado", "saldo", "estado", "creadoEn"), Nombres(saldos.Cuerpo.GetProperty("datos")[0]));
        Assert.Equal(100m, saldos.Cuerpo.GetProperty("saldoTotal").GetDecimal());
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync("/api/v1/fin/saldos-favor", cajero)).Estado);

        // El cajero ve a un cliente a la vez; sin ningún permiso de FIN no ve nada.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync("/api/v1/fin/por-cobrar", cajero)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/fin/por-cobrar?terceroId={cliente}", cajero)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/fin/por-cobrar?terceroId={cliente}", sinPermisos)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/fin/abonos/{abono.Id}", sinPermisos)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/fin/abonos/{Guid.CreateVersion7()}", cajero)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/fin/por-cobrar/{Guid.CreateVersion7()}", cajero)).Estado);
    }
}
