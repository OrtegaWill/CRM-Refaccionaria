using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>Series de folio internas que nacen en el primer uso, y reintento de la operación completa ante un bloqueo mutuo o una espera agotada (1213 y 1205) solo donde INV es dueño de la transacción.</summary>
public sealed class ReintentosYSeriesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);

    private Task<EscenarioDeSesion> EscenarioConEsperaCortaAsync() =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes, servicios: EsperaDeUnSegundoPorConexion);

    /// <summary>
    /// La espera por un bloqueo, de un segundo y solo en las conexiones de la operación (SET SESSION al abrirlas): no se toca nada global del MySQL compartido.
    /// </summary>
    private static void EsperaDeUnSegundoPorConexion(IServiceCollection servicios)
    {
        var original = servicios.Last(d => d.ServiceType == typeof(Plataforma.Compartido.Datos.IConexionOperacion));
        _ = servicios.Remove(original);
        servicios.AddScoped<Plataforma.Compartido.Datos.IConexionOperacion>(proveedor =>
        {
            var operacion = (Plataforma.Compartido.Datos.IConexionOperacion)original.ImplementationFactory!(proveedor);
            operacion.Conexion.StateChange += (remitente, cambio) =>
            {
                if (cambio.CurrentState == System.Data.ConnectionState.Open)
                {
                    using var comando = ((System.Data.Common.DbConnection)remitente!).CreateCommand();
                    comando.CommandText = "SET SESSION innodb_lock_wait_timeout = 1";
                    _ = comando.ExecuteNonQuery();
                }
            };
            return operacion;
        });
    }

    // ---- series ----

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_006_las_series_de_conteo_ajuste_y_traspaso_nacen_en_el_primer_uso_sin_duplicarse_con_usos_simultaneos()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var origen = await e.AlmacenAsync(admin, "ORIGEN");
        var destino = await e.AlmacenAsync(admin, "DESTINO");
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "SER-1");
        var motivo = await e.MotivoAsync(admin);
        Assert.True((await e.EntradaAsync(admin, producto, origen, 20m, 3m)).EsCorrecto);
        Assert.Equal(0, await e.ContarAsync("core_serie_folio"));

        var ajuste = await e.PublicarAsync("/api/v1/inv/ajustes", admin, new { clase = "merma", almacenId = origen, motivoId = motivo, lineas = new[] { new { conceptoId = producto, sentido = -1, cantidad = 1 } } });
        Assert.Equal(HttpStatusCode.Created, ajuste.Estado);
        Assert.Equal("S1J-000001", ajuste.Propiedad("folio"));

        // Seis primeros usos a la vez de la serie de traspasos: una sola serie y seis folios consecutivos.
        var altas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => e.PublicarAsync("/api/v1/inv/traspasos", admin, new { almacenOrigenId = origen, almacenDestinoId = destino, lineas = new[] { new { conceptoId = producto, cantidad = 1 } } })));
        Assert.All(altas, a => Assert.Equal(HttpStatusCode.Created, a.Estado));
        Assert.Equal(["S1T-000001", "S1T-000002", "S1T-000003", "S1T-000004", "S1T-000005", "S1T-000006"], altas.Select(a => a.Propiedad("folio")!).Order().ToArray());
        Assert.Equal(1, await e.ContarAsync("core_serie_folio", "tipo_documento = 'inv.traspaso'"));

        var conteo = await e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = origen, tipo = "completo" });
        Assert.Equal("S1N-000001", conteo.Propiedad("folio"));
        Assert.Equal(3, await e.ContarAsync("core_serie_folio"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_006_una_serie_que_el_administrador_configuro_no_se_toca_y_solo_se_crean_las_internas_de_inventarios()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "SER-2");
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 5m, 3m)).EsCorrecto);
        var serie = await e.PublicarAsync("/api/v1/core/series", admin, new { tipoDocumento = "inv.conteo", prefijo = "XX-", siguiente = 5, longitud = 5 });
        Assert.Equal(HttpStatusCode.Created, serie.Estado);

        var abre = await e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = almacen, tipo = "completo" });
        Assert.Equal("XX-00005", abre.Propiedad("folio"));
        Assert.Equal(1, await e.ContarAsync("core_serie_folio"));
        Assert.Equal(1, await e.ContarAsync("core_serie_folio", "prefijo = 'XX-' AND longitud = 5"));

        // Si la desactivó, sigue desactivada: no se crea otra ni se reactiva.
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/core/series/{serie.Propiedad("id")}", admin, new { activa = false, version = 1 })).Estado);
        _ = await e.PublicarAsync($"/api/v1/inv/conteos/{abre.Propiedad("id")}/cancelar", admin, new { motivo = "Prueba", version = 1 });
        var sinSerie = await e.PublicarAsync("/api/v1/inv/conteos", admin, new { almacenId = almacen, tipo = "completo" });
        Assert.Equal("core.serie.no_disponible", sinSerie.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_serie_folio", "activa = 0 AND prefijo = 'XX-'"));
        Assert.Equal(1, await e.ContarAsync("core_serie_folio"));

        // Nunca para ventas ni fiscales: otro tipo de documento no crea nada.
        var venta = await e.ComoAsync(admin, s => s.GetRequiredService<FoliosDeInventarios>().SiguienteAsync(EscenarioDeSesion.SucursalId, "ven.documento", CancellationToken.None));
        Assert.Equal("core.serie.no_disponible", venta.Error!.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_serie_folio", "tipo_documento = 'ven.documento'"));
    }

    // ---- reintentos ----

    private static async Task<MySqlConnection> RetenerAsync(EscenarioDeSesion e, string producto)
    {
        var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await new MySqlCommand("START TRANSACTION", conexion).ExecuteNonQueryAsync();
        await new MySqlCommand($"SELECT id FROM inv_costo WHERE concepto_id = UUID_TO_BIN('{producto}') FOR UPDATE", conexion).ExecuteScalarAsync();
        return conexion;
    }

    private static async Task SoltarAsync(MySqlConnection conexion)
    {
        await new MySqlCommand("ROLLBACK", conexion).ExecuteNonQueryAsync();
        await conexion.DisposeAsync();
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_INV_002_una_espera_agotada_se_reintenta_la_operacion_completa_y_al_agotarse_responde_409_reintentable_nunca_500()
    {
        using var e = await EscenarioConEsperaCortaAsync();
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "REI-1");
        var motivo = await e.MotivoAsync(admin);
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 10m, 3m)).EsCorrecto);
        var cuerpo = new { tipo = "salida_merma", conceptoId = producto, almacenId = almacen, cantidad = 1, motivoId = motivo };

        {
            // El bloqueo se suelta a mitad de los intentos: la operación termina bien y una sola vez.
            var retenida = await RetenerAsync(e, producto);
            var enVuelo = e.PublicarAsync("/api/v1/inv/movimientos", admin, cuerpo);
            await Task.Delay(1500);
            await SoltarAsync(retenida);
            var ok = await enVuelo;
            Assert.Equal(HttpStatusCode.Created, ok.Estado);
            Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_merma'"));
            Assert.Equal(9m, await e.ExistenciaAsync(producto, almacen));

            // El bloqueo no se suelta: se agotan los intentos y responde 409 reintentable, sin mover nada.
            retenida = await RetenerAsync(e, producto);
            var agotada = await e.PublicarAsync("/api/v1/inv/movimientos", admin, cuerpo);
            Assert.Equal(HttpStatusCode.Conflict, agotada.Estado);
            Assert.Equal("inv.operacion.reintentable", agotada.Codigo);
            Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_merma'"));

            // Con Idempotency-Key la transacción es del filtro del anfitrión: también 409 y no se guarda nada bajo la clave, así que la misma clave sirve después.
            var conClave = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/inv/movimientos", admin, cuerpo, "clave-bloqueo-1");
            Assert.Equal(HttpStatusCode.Conflict, conClave.Estado);
            Assert.Equal("core.operacion.reintentable", conClave.Codigo);

            // Dentro de la transacción de otro módulo el error sube tal cual, para que lo reintente su dueño.
            await Assert.ThrowsAnyAsync<MySqlException>(() => e.SalidaAsync(admin, producto, almacen, 1m));
            await SoltarAsync(retenida);
            Assert.Equal(HttpStatusCode.Created, (await e.ConClaveAsync(HttpMethod.Post, "/api/v1/inv/movimientos", admin, cuerpo, "clave-bloqueo-1")).Estado);
            Assert.Equal(2, await e.ContarAsync("inv_movimiento", "tipo = 'salida_merma'"));
            await e.AssertSaldosIgualesALosMovimientosAsync();
        }
    }
}
