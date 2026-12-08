using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;
using static Plataforma.Pruebas.Integracion.Inventarios.EscenarioExistenciaRed;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-452, AC-INV-14 (SPEC-INV-003 §5.3, §8, §9; BR-INV-002 y 007, BR-CORE-001 y 002, RP-INV-07): la existencia en red. S1 publica su disponible por lotes; S2 lo guarda con su fecha, solo
/// si es más nueva y solo de su empresa; el vendedor lo consulta sin costos, sin la sucursal propia y sin cantidad exacta si no tiene el permiso. Los literales son propios de la prueba. Datos ficticios.
/// </summary>
public sealed class ExistenciaRedPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Ruta(string concepto) => $"/api/v1/inv/existencia-red?conceptoId={concepto}";

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_4_la_tarea_publica_existencia_menos_reservado_sin_tomar_el_transito_ni_otros_almacenes_y_sin_cambios_no_publica()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (admin, almacen, p) = await e.SembrarAsync();
        // Lo que no es disponible no cuenta: tránsito hacia la sucursal (BR-INV-007) y un almacén que no es vendible.
        await e.EjecutarAsync($"UPDATE inv_saldo SET en_transito = 3 WHERE almacen_id = UUID_TO_BIN('{almacen}')");
        var danado = await e.AlmacenAsync(admin, "DANADO", "no_vendible");
        Assert.True((await e.EntradaAsync(admin, p, danado, 4m, 10m)).EsCorrecto);

        Assert.Equal(1, await e.PublicarS1Async());

        var eventos = await e.EventosPublicadosAsync();
        var evento = Assert.Single(eventos);
        Assert.Equal(S1.ToString(), evento.Cuerpo.GetProperty("sucursalId").GetString());
        var concepto = Assert.Single(evento.Cuerpo.GetProperty("conceptos").EnumerateArray());
        Assert.Equal(p, concepto.GetProperty("conceptoId").GetString());
        Assert.Equal(5m, concepto.GetProperty("disponible").GetDecimal());
        Assert.Equal(e.Reloj.Ahora, evento.Cuerpo.GetProperty("fechaCorte").GetDateTimeOffset());
        Assert.DoesNotContain("costo", evento.Texto, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(0, await e.PublicarS1Async());
        Assert.Single(await e.EventosPublicadosAsync());

        // Un cambio de verdad vuelve a publicar solo ese concepto.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(15));
        Assert.True((await e.EntradaAsync(admin, p, almacen, 3m, 10m)).EsCorrecto);
        Assert.Equal(1, await e.PublicarS1Async());
        var segundo = (await e.EventosPublicadosAsync())[1];
        Assert.Equal(8m, segundo.Cuerpo.GetProperty("conceptos")[0].GetProperty("disponible").GetDecimal());
        Assert.Equal(e.Reloj.Ahora, segundo.Cuerpo.GetProperty("fechaCorte").GetDateTimeOffset());
        Assert.Equal("0", await e.ConsultarEscalarAsync<string>("SELECT CAST(COUNT(*) AS CHAR) FROM inv_existencia_red"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_5_dos_mil_quinientos_conceptos_cambiados_se_publican_en_varios_eventos_sin_pasar_el_tope()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        await e.EjecutarAsync(
            "SET SESSION cte_max_recursion_depth = 5000; INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'producto', CONCAT('RED-', LPAD(n.i, 5, '0')), CONCAT('Producto de red ', n.i), UUID_TO_BIN('{unidad}'), 1, 'activo', UTC_TIMESTAMP(3) "
            + "FROM (WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 2500) SELECT i FROM n) n");
        await e.EjecutarAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, actualizado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{S1}'), c.id, UUID_TO_BIN('{almacen}'), 3, UTC_TIMESTAMP(3) FROM cat_concepto c WHERE c.codigo LIKE 'RED-%'");

        Assert.Equal(3, await e.PublicarS1Async(1000));

        var eventos = await e.EventosPublicadosAsync();
        var tamanos = eventos.Select(v => v.Cuerpo.GetProperty("conceptos").GetArrayLength()).OrderDescending().ToList();
        Assert.Equal([1000, 1000, 500], tamanos);
        Assert.Equal(2500, eventos.SelectMany(v => v.Cuerpo.GetProperty("conceptos").EnumerateArray().Select(c => c.GetProperty("conceptoId").GetString())).Distinct().Count());
        Assert.Equal(0, await e.PublicarS1Async(1000));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_6_aplicar_dos_veces_deja_una_fila_y_un_corte_mas_viejo_no_la_sobrescribe()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (_, _, p) = await e.SembrarAsync();
        Assert.Equal(1, await e.PublicarS1Async());
        var evento = Assert.Single(await e.EventosPublicadosAsync());
        var sobre = Sobre(evento.Texto);

        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(sobre)).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(sobre)).Tipo);

        Assert.Equal(1L, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM inv_existencia_red WHERE concepto_id = UUID_TO_BIN('{p}')"));
        Assert.Equal("5.0000", await e.ExistenciaDeRedEnS2Async(p));

        var corte = e.Reloj.Ahora;
        var viejo = Sobre(Cuerpo(S1, corte.AddMinutes(-10), (p, 99m)));
        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(viejo)).Tipo);
        Assert.Equal("5.0000", await e.ExistenciaDeRedEnS2Async(p));

        var igual = Sobre(Cuerpo(S1, corte, (p, 77m)));
        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(igual)).Tipo);
        Assert.Equal("5.0000", await e.ExistenciaDeRedEnS2Async(p));

        var nuevo = Sobre(Cuerpo(S1, corte.AddMinutes(10), (p, 6m)));
        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(nuevo)).Tipo);
        Assert.Equal("6.0000", await e.ExistenciaDeRedEnS2Async(p));
        Assert.Equal(1L, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM inv_existencia_red WHERE concepto_id = UUID_TO_BIN('{p}')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_7_un_sobre_de_otra_empresa_o_de_la_propia_sucursal_no_se_guarda_y_un_concepto_desconocido_espera()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (_, _, p) = await e.SembrarAsync();
        var cuerpo = Cuerpo(EscenarioDeSesion.SucursalDeOtraEmpresaId, e.Reloj.Ahora, (p, 5m));

        var ajena = await e.AplicarEnS2Async(Sobre(cuerpo, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId));
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, ajena.Tipo);

        var propia = await e.AplicarEnS2Async(Sobre(Cuerpo(S2, e.Reloj.Ahora, (p, 5m)), sucursal: S2));
        Assert.Equal(TipoDeAplicacion.Aplicado, propia.Tipo);

        var desconocido = await e.AplicarEnS2Async(Sobre(Cuerpo(S1, e.Reloj.Ahora, (Guid.NewGuid().ToString(), 5m))));
        Assert.Equal(TipoDeAplicacion.Falta, desconocido.Tipo);

        var invalido = await e.AplicarEnS2Async(Sobre("{no es json"));
        Assert.Equal(TipoDeAplicacion.Error, invalido.Tipo);
        var otraVersion = await e.AplicarEnS2Async(Sobre(cuerpo, version: 2));
        Assert.Equal(TipoDeAplicacion.Error, otraVersion.Tipo);

        Assert.Equal(0L, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM inv_existencia_red"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_8_la_consulta_de_S2_muestra_a_S1_con_su_fecha_sin_la_propia_sin_costos_y_la_cantidad_solo_con_su_permiso()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (_, _, p) = await e.SembrarAsync();
        Assert.Equal(1, await e.PublicarS1Async());
        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(Sobre((await e.EventosPublicadosAsync())[0].Texto))).Tipo);
        var mostrador = await e.UsuarioDeS2Async("mostrador", true, PermisosDeInventarios.ExistenciaConsultar);
        var gerente = await e.UsuarioDeS2Async("gerente", false, PermisosDeInventarios.ExistenciaConsultar, PermisosDeInventarios.ExistenciaConsultarRedCantidad);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(7));

        var r = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p), mostrador);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(p, r.Cuerpo.GetProperty("conceptoId").GetString());
        Assert.True(r.Cuerpo.GetProperty("disponibleEnRed").GetBoolean());
        var sucursal = Assert.Single(r.Cuerpo.GetProperty("sucursales").EnumerateArray());
        Assert.Equal(S1.ToString(), sucursal.GetProperty("sucursalId").GetString());
        Assert.True(sucursal.GetProperty("hayExistencia").GetBoolean());
        Assert.Equal(7, sucursal.GetProperty("antiguedadMin").GetInt32());
        Assert.Equal("vigente", sucursal.GetProperty("estadoDato").GetString());
        Assert.Equal(e.Reloj.Ahora.AddMinutes(-7), sucursal.GetProperty("fechaCorte").GetDateTimeOffset());
        Assert.False(sucursal.TryGetProperty("disponible", out _), r.Texto);
        Assert.DoesNotContain(S2.ToString(), r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("costo", r.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tiempo", r.Texto, StringComparison.OrdinalIgnoreCase);

        var conCantidad = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p), gerente);
        Assert.Equal(5m, conCantidad.Cuerpo.GetProperty("sucursales")[0].GetProperty("disponible").GetDecimal());
        Assert.DoesNotContain("costo", conCantidad.Texto, StringComparison.OrdinalIgnoreCase);

        // La sucursal propia nunca aparece: S1 no se ve a sí misma.
        var s1 = await e.AdminAsync("vendedor-s1");
        var propia = await e.ObtenerAsync(Ruta(p), s1);
        Assert.Equal(HttpStatusCode.OK, propia.Estado);
        Assert.Empty(propia.Cuerpo.GetProperty("sucursales").EnumerateArray());
        Assert.False(propia.Cuerpo.GetProperty("disponibleEnRed").GetBoolean());

        // Por texto, paginado; sin filtro, petición mal formada; un filtro de sucursal que no informa deja la lista vacía.
        var porTexto = await e.DesdeLaSegundaAsync(HttpMethod.Get, "/api/v1/inv/existencia-red?q=RED-1", mostrador);
        Assert.Equal(HttpStatusCode.OK, porTexto.Estado);
        Assert.Equal(p, Assert.Single(porTexto.Cuerpo.GetProperty("datos").EnumerateArray()).GetProperty("conceptoId").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await e.DesdeLaSegundaAsync(HttpMethod.Get, "/api/v1/inv/existencia-red", mostrador)).Estado);
        var filtrada = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p) + $"&sucursalId={EscenarioDeSesion.SucursalDeOtraEmpresaId}", mostrador);
        Assert.Empty(filtrada.Cuerpo.GetProperty("sucursales").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(Guid.NewGuid().ToString()), mostrador)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p), await e.UsuarioDeS2Async("sin-permiso", false))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_9_sin_existencia_en_la_red_dice_disponibleEnRed_falso_y_un_dato_en_cero_no_cuenta()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (_, _, p) = await e.SembrarAsync();
        var mostrador = await e.UsuarioDeS2Async("mostrador", true, PermisosDeInventarios.ExistenciaConsultar);

        var vacia = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p), mostrador);
        Assert.False(vacia.Cuerpo.GetProperty("disponibleEnRed").GetBoolean());
        Assert.Empty(vacia.Cuerpo.GetProperty("sucursales").EnumerateArray());

        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(Sobre(Cuerpo(S1, e.Reloj.Ahora, (p, 0m))))).Tipo);
        var enCero = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p), mostrador);
        Assert.False(enCero.Cuerpo.GetProperty("disponibleEnRed").GetBoolean());
        var fila = Assert.Single(enCero.Cuerpo.GetProperty("sucursales").EnumerateArray());
        Assert.False(fila.GetProperty("hayExistencia").GetBoolean());
        Assert.DoesNotContain("tiempo", enCero.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("entrega", enCero.Texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_10_con_umbral_de_30_minutos_un_corte_de_31_esta_atrasado_y_sin_umbral_siempre_vigente()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (admin, _, p) = await e.SembrarAsync();
        var mostrador = await e.UsuarioDeS2Async("mostrador", true, PermisosDeInventarios.ExistenciaConsultar);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(Sobre(Cuerpo(S1, e.Reloj.Ahora, (p, 5m))))).Tipo);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(31));

        string Estado(RespuestaHttp r) => r.Cuerpo.GetProperty("sucursales")[0].GetProperty("estadoDato").GetString()!;
        Assert.Equal("vigente", Estado(await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p), mostrador)));

        var fijado = await e.ReemplazarAsync("/api/v1/core/parametros/inv.red.minutos_atraso", admin, new { nivel = "empresa", valor = 30 });
        Assert.True(fijado.Estado == HttpStatusCode.OK, fijado.Texto);
        var atrasado = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p), mostrador);
        Assert.Equal("atrasado", Estado(atrasado));
        Assert.Equal(31, atrasado.Cuerpo.GetProperty("sucursales")[0].GetProperty("antiguedadMin").GetInt32());

        // Justo en el umbral todavía es vigente: «atrasado» es pasar de los 30 minutos.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(-1));
        Assert.Equal("vigente", Estado(await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p), mostrador)));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_INV_14_11_el_contrato_IExistenciaEnRed_devuelve_lo_mismo_que_la_ruta_sin_costos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (_, _, p) = await e.SembrarAsync();
        Assert.Equal(1, await e.PublicarS1Async());
        Assert.Equal(TipoDeAplicacion.Aplicado, (await e.AplicarEnS2Async(Sobre((await e.EventosPublicadosAsync())[0].Texto))).Tipo);
        var mostrador = await e.UsuarioDeS2Async("mostrador", true, PermisosDeInventarios.ExistenciaConsultar);

        var contrato = await e.ComoAsync(mostrador, async s => Resultado.Correcto(await s.GetRequiredService<IExistenciaEnRed>().ConsultarAsync([Guid.Parse(p), Guid.NewGuid()], CancellationToken.None)));

        Assert.True(contrato.EsCorrecto);
        var concepto = Assert.Single(contrato.Valor);
        var ruta = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta(p), mostrador);
        Assert.Equal(ruta.Texto, JsonSerializer.Serialize(concepto, RespuestasApi.OpcionesJson));
        Assert.Null(Assert.Single(concepto.Sucursales).Disponible);
        Assert.DoesNotContain("costo", ruta.Texto, StringComparison.OrdinalIgnoreCase);
    }
}
