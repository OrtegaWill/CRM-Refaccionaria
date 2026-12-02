using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// El libro de movimientos, el saldo y el costo (SPEC-INV-001 §7 y §11; IT-031 criterios 2 a 6): idempotencia por línea de origen, última pieza en concurrencia,
/// salidas en orden cruzado sin bloqueo mutuo, costo promedio contra un cálculo independiente y movimientos sin edición ni borrado.
/// </summary>
public sealed class LibroDeMovimientosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    private static async Task<(string Admin, string Almacen, string Unidad)> BaseAsync(EscenarioDeSesion e)
    {
        var admin = await e.AdminAsync();
        return (admin, await e.AlmacenAsync(admin), await e.UnidadAsync(admin));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_009_repetir_la_linea_de_origen_devuelve_el_mismo_movimiento_y_no_toca_el_saldo()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var producto = await e.ProductoAsync(admin, unidad, "P-1");
        var otro = await e.ProductoAsync(admin, unidad, "P-2");
        var origen = EscenarioInventarios.Linea();

        var primera = await e.EntradaAsync(admin, producto, almacen, 5m, 10m, origen);
        var segunda = await e.EntradaAsync(admin, producto, almacen, 5m, 10m, origen);

        Assert.True(primera.EsCorrecto && segunda.EsCorrecto);
        Assert.False(primera.Valor[0].YaExistia);
        Assert.True(segunda.Valor[0].YaExistia);
        Assert.Equal(primera.Valor[0].MovimientoId, segunda.Valor[0].MovimientoId);
        Assert.Equal(5m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.movimiento.registrado'"));

        // La misma línea con otro producto o con otra cantidad no es la misma operación.
        var distinto = await e.EntradaAsync(admin, otro, almacen, 5m, 10m, origen);
        var otraCantidad = await e.EntradaAsync(admin, producto, almacen, 6m, 10m, origen);
        Assert.Equal("inv.movimiento.origen_con_datos_distintos", distinto.Error!.Codigo);
        Assert.Equal("inv.movimiento.origen_con_datos_distintos", otraCantidad.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_009_cien_repeticiones_concurrentes_de_la_misma_linea_producen_un_solo_movimiento()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var producto = await e.ProductoAsync(admin, unidad, "P-1");
        var origen = EscenarioInventarios.Linea();

        var resultados = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => e.EntradaAsync(admin, producto, almacen, 3m, 7m, origen)));

        Assert.All(resultados, r => Assert.True(r.EsCorrecto, r.Error?.Mensaje));
        Assert.Equal(1, resultados.Count(r => !r.Valor[0].YaExistia));
        Assert.Single(resultados.Select(r => r.Valor[0].MovimientoId).Distinct());
        Assert.Equal(3m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_009_la_llave_unica_por_linea_de_origen_protege_aunque_dos_operaciones_no_comparten_saldo()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var a = await e.ProductoAsync(admin, unidad, "UNI-A");
        var b = await e.ProductoAsync(admin, unidad, "UNI-B");
        var origen = EscenarioInventarios.Linea();

        // La misma línea de origen con dos productos distintos, a la vez: no se serializan por el saldo, así que solo la llave única de la base las distingue.
        // La base puede además abortar a una de ellas por bloqueo mutuo al chocar en la llave: sigue sin haber un segundo movimiento.
        async Task<string> Intenta(string producto)
        {
            try
            {
                var r = await e.EntradaAsync(admin, producto, almacen, 2m, 5m, origen);
                return r.EsCorrecto ? "ok" : r.Error!.Codigo;
            }
            catch (MySqlException)
            {
                return "abortada";
            }
        }

        var resultados = await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Intenta(i % 2 == 0 ? a : b)));

        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
        Assert.Contains("ok", resultados);
        Assert.All(resultados.Where(r => r != "ok"), r => Assert.Contains(r, new[] { "inv.movimiento.origen_con_datos_distintos", "abortada" }));
        Assert.Equal(2m, (await e.ExistenciaAsync(a, almacen)) + (await e.ExistenciaAsync(b, almacen)));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_009_la_base_rechaza_un_segundo_movimiento_con_el_mismo_origen_linea_y_tipo()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var producto = await e.ProductoAsync(admin, unidad, "UNI-1");
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 3m, 5m)).EsCorrecto);

        // Una copia del movimiento con otro identificador y el mismo origen: la llave única de la base la rechaza, sin pasar por la aplicación.
        var copia = await Assert.ThrowsAsync<MySqlException>(() => e.EjecutarAsync(
            "INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en) "
            + "SELECT UUID_TO_BIN(UUID()), empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en FROM inv_movimiento"));
        Assert.Equal(MySqlErrorCode.DuplicateKeyEntry, copia.ErrorCode);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_INV_006_muchas_salidas_a_la_vez_sobre_la_ultima_pieza_solo_una_pasa()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var producto = await e.ProductoAsync(admin, unidad, "ULT-1");
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 1m, 25m)).EsCorrecto);

        var salidas = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => e.SalidaAsync(admin, producto, almacen, 1m)));

        Assert.Equal(1, salidas.Count(s => s.EsCorrecto));
        Assert.All(salidas.Where(s => !s.EsCorrecto), s => Assert.Equal("BR-INV-006", s.Error!.Codigo));
        Assert.Equal(0m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(2, await e.ContarAsync("inv_movimiento"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_INV_002_salidas_de_varios_productos_en_orden_cruzado_no_se_bloquean_entre_si()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var a = await e.ProductoAsync(admin, unidad, "X-A");
        var b = await e.ProductoAsync(admin, unidad, "X-B");
        var c = await e.ProductoAsync(admin, unidad, "X-C");
        foreach (var p in new[] { a, b, c })
        {
            Assert.True((await e.EntradaAsync(admin, p, almacen, 1000m, 5m)).EsCorrecto);
        }

        Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> Sale(string[] orden) =>
            e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().RegistrarSalidasAsync(
                [.. orden.Select(p => new SalidaDeInventario(EscenarioInventarios.Linea("ven.documento_linea"), "salida_venta", Guid.Parse(p), Guid.Parse(almacen), 1m))], CancellationToken.None));

        var ordenes = new[] { new[] { a, b, c }, new[] { c, b, a }, new[] { b, c, a }, new[] { a, c, b } };
        var resultados = await Task.WhenAll(Enumerable.Range(0, 48).Select(i => Sale(ordenes[i % ordenes.Length])));

        Assert.All(resultados, r => Assert.True(r.EsCorrecto, r.Error?.Mensaje));
        foreach (var p in new[] { a, b, c })
        {
            Assert.Equal(1000m - 48m, await e.ExistenciaAsync(p, almacen));
        }

        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_008_el_costo_promedio_cuadra_con_un_calculo_independiente_con_varios_almacenes_cero_y_negativos()
    {
        using var e = await EscenarioAsync();
        var (admin, a1, unidad) = await BaseAsync(e);
        var a2 = await e.AlmacenAsync(admin, "SEGUNDO");
        var sup = await e.UsuarioAsync("sup", PermisosDeInventarios.NegativoAutorizar);
        await e.NegativoPermitidoAsync(admin, true);
        var p = await e.ProductoAsync(admin, unidad, "COSTO-1");

        // Entradas con costos que no dividen exacto, en dos almacenes; salidas; existencia que llega a cero; una salida autorizada que la deja negativa; entradas que la cubren.
        Assert.True((await e.EntradaAsync(admin, p, a1, 3m, 10.3333m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, p, a2, 7m, 12.5m)).EsCorrecto);
        Assert.True((await e.SalidaAsync(admin, p, a1, 2m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, p, a1, 4m, 9.9999m)).EsCorrecto);
        Assert.True((await e.SalidaAsync(admin, p, a2, 7m)).EsCorrecto);
        Assert.True((await e.SalidaAsync(admin, p, a1, 5m)).EsCorrecto);
        Assert.Equal(0m, (await e.ExistenciaAsync(p, a1)) + (await e.ExistenciaAsync(p, a2)));
        Assert.True((await e.EntradaAsync(admin, p, a2, 2m, 20m)).EsCorrecto);
        var negativa = await SalidaAutorizadaAsync(e, admin, sup, p, a1, 5m);
        Assert.True(negativa.EsCorrecto, negativa.Error?.Mensaje);
        Assert.Equal(-5m, await e.ExistenciaAsync(p, a1));
        Assert.True((await e.EntradaAsync(admin, p, a1, 9m, 11.1111m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, p, a2, 1m, 0.0001m)).EsCorrecto);

        var pasos = await LeerLibroAsync(e, p);
        var esperado = CalculoIndependiente.Reproducir(pasos.Select(x => new CalculoIndependiente.Paso(x.Almacen, x.Sentido, x.Cantidad, x.Costo, x.Promedio)));
        Assert.Equal(esperado, pasos.Select(x => x.Promedio).ToList());
        Assert.Equal(esperado[^1], await e.CostoAsync(p));
    }

    /// <summary>Pide una salida sin disponible, la aprueba otra persona y la reenvía con la autorización.</summary>
    internal static async Task<Resultado<IReadOnlyList<ResultadoMovimiento>>> SalidaAutorizadaAsync(EscenarioDeSesion e, string solicitante, string supervisor, string concepto, string almacen, decimal cantidad)
    {
        var origen = EscenarioInventarios.Linea("ven.documento_linea");
        var solicitud = await Assert.ThrowsAsync<RequiereAutorizacionException>(() => e.SalidaAsync(solicitante, concepto, almacen, cantidad, origen));
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud.Solicitud.SolicitudId}/aprobar", supervisor, new { motivo = "Cliente en mostrador" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        return await e.SalidaAsync(solicitante, concepto, almacen, cantidad, origen, solicitud.Solicitud.SolicitudId);
    }

    internal static async Task<IReadOnlyList<(string Almacen, int Sentido, decimal Cantidad, decimal Costo, decimal Promedio)>> LeerLibroAsync(EscenarioDeSesion e, string concepto)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(
            $"SELECT BIN_TO_UUID(almacen_id), sentido, cantidad, costo_unitario, costo_promedio_resultante FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('{concepto}') ORDER BY secuencia", conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        var filas = new List<(string, int, decimal, decimal, decimal)>();
        while (await lector.ReadAsync())
        {
            filas.Add((lector.GetString(0), lector.GetInt32(1), lector.GetDecimal(2), lector.GetDecimal(3), lector.GetDecimal(4)));
        }

        return filas;
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_001_un_movimiento_no_se_edita_ni_se_borra_ni_por_el_sql_de_la_aplicacion()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var producto = await e.ProductoAsync(admin, unidad, "INM-1");
        var entrada = await e.EntradaAsync(admin, producto, almacen, 4m, 8m);
        var id = entrada.Valor[0].MovimientoId;

        var edicion = await Assert.ThrowsAsync<MySqlException>(() => e.EjecutarAsync("UPDATE inv_movimiento SET cantidad = 99"));
        var borrado = await Assert.ThrowsAsync<MySqlException>(() => e.EjecutarAsync("DELETE FROM inv_movimiento"));
        Assert.Contains("BR-INV-001", edicion.Message, StringComparison.Ordinal);
        Assert.Contains("BR-INV-001", borrado.Message, StringComparison.Ordinal);
        Assert.Equal(4m, await e.ConsultarEscalarAsync<decimal>("SELECT cantidad FROM inv_movimiento"));

        // Por HTTP: ni PUT, ni PATCH, ni DELETE sobre movimientos, saldos, valuación ni negativos; ni DELETE de un almacén, una ubicación o una reserva.
        foreach (var ruta in new[] { $"/api/v1/inv/movimientos/{id}", "/api/v1/inv/movimientos", "/api/v1/inv/saldos", "/api/v1/inv/valuacion", "/api/v1/inv/negativos", $"/api/v1/inv/almacenes/{almacen}", $"/api/v1/inv/ubicaciones/{almacen}", $"/api/v1/inv/reservas/{almacen}" })
        {
            foreach (var metodo in new[] { HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
            {
                if (metodo != HttpMethod.Delete && (ruta.Contains("almacenes", StringComparison.Ordinal) || ruta.Contains("ubicaciones", StringComparison.Ordinal)))
                {
                    continue;
                }

                var r = await e.EnviarAsync(metodo, ruta, admin, new { });
                Assert.True(r.Estado is HttpStatusCode.MethodNotAllowed, $"{metodo} {ruta} respondió {(int)r.Estado}");
                Assert.Equal("core.ruta.metodo_no_permitido", r.Codigo);
            }
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_INV_001_compensar_crea_un_movimiento_contrario_que_referencia_al_original_y_no_pasa_de_lo_original()
    {
        using var e = await EscenarioAsync();
        var (admin, almacen, unidad) = await BaseAsync(e);
        var producto = await e.ProductoAsync(admin, unidad, "COMP-1");
        var entrada = (await e.EntradaAsync(admin, producto, almacen, 10m, 6m)).Valor[0];
        var venta = (await e.SalidaAsync(admin, producto, almacen, 4m)).Valor[0];

        // Devolver 3 de las 4 vendidas: una entrada al costo del original (la venta salió al promedio vigente), referenciada al original.
        var devolucion = await e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().CompensarAsync(
            venta.MovimientoId, EscenarioInventarios.Linea("ven.devolucion_linea"), "entrada_devolucion_cliente", 3m, CancellationToken.None));
        Assert.True(devolucion.EsCorrecto, devolucion.Error?.Mensaje);
        Assert.Equal(9m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(venta.MovimientoId.ToString(), await e.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID(compensa_a_id)) FROM inv_movimiento WHERE id = UUID_TO_BIN('{devolucion.Valor.MovimientoId}')"));

        var resto = await e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().CompensarAsync(
            venta.MovimientoId, EscenarioInventarios.Linea("ven.devolucion_linea"), "entrada_devolucion_cliente", null, CancellationToken.None));
        Assert.True(resto.EsCorrecto);
        Assert.Equal(1m, resto.Valor.Cantidad);
        var demas = await e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().CompensarAsync(
            venta.MovimientoId, EscenarioInventarios.Linea("ven.devolucion_linea"), "entrada_devolucion_cliente", 1m, CancellationToken.None));
        Assert.Equal("inv.compensacion.excede_original", demas.Error!.Codigo);

        // Compensar una entrada con una salida que deja el saldo bajo cero es BR-INV-006.
        await e.SalidaAsync(admin, producto, almacen, 9m);
        var baja = await e.ComoAsync(admin, s => s.GetRequiredService<IMovimientosPorDocumento>().CompensarAsync(
            entrada.MovimientoId, EscenarioInventarios.Linea("com.devolucion_linea"), "salida_devolucion_proveedor", 10m, CancellationToken.None));
        Assert.Equal("BR-INV-006", baja.Error!.Codigo);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
