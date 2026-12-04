using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySqlConnector;
using Plataforma.Compras.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>Sugerencia de compra (FR-COM-009; SPEC-INV-002 §6.4): el resurtido de INV menos lo pendiente de recibir. Datos ficticios.</summary>
public sealed class SugerenciaDeCompraPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/com/sugerencia-compra";

    private Task<MarcoDeCompras> MarcoAsync() => MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static async Task UmbralesAsync(MarcoDeCompras m, string concepto, decimal? maximo, decimal reorden)
    {
        var r = await m.E.ReemplazarAsync("/api/v1/inv/productos-almacen", m.Admin, new { conceptoId = concepto, almacenId = m.Almacen, maximo, puntoReorden = reorden });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    private static async Task<JsonElement> UnicoAsync(MarcoDeCompras m, string consulta = "")
    {
        var r = await m.E.ObtenerAsync(Ruta + consulta, m.Admin);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(1, r.Cuerpo.GetProperty("total").GetInt32());
        return r.Cuerpo.GetProperty("datos")[0];
    }

    private static void Cantidades(JsonElement e, decimal sugerida, decimal pendiente, decimal sinAlmacen, decimal aComprar)
    {
        Assert.Equal(sugerida, e.GetProperty("cantidadSugerida").GetDecimal());
        Assert.Equal(pendiente, e.GetProperty("pendienteDeRecibir").GetDecimal());
        Assert.Equal(sinAlmacen, e.GetProperty("pendienteSinAlmacen").GetDecimal());
        Assert.Equal(aComprar, e.GetProperty("cantidadAComprar").GetDecimal());
    }

    private static async Task<string> CompraSinAlmacenAsync(MarcoDeCompras m, decimal cantidad, string documento)
    {
        var id = Guid.CreateVersion7();
        var r = await m.E.PublicarAsync("/api/v1/com/compras", m.Admin, new { compraId = id, proveedorId = m.Proveedor, documentoProveedor = documento, lineas = new[] { MarcoDeCompras.LineaDeCompra(Guid.CreateVersion7(), m.Producto, cantidad, 10m) } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id.ToString();
    }

    private static async Task AccionAsync(MarcoDeCompras m, string compra, string accion)
    {
        var r = await m.E.PublicarAsync($"/api/v1/com/compras/{compra}/{accion}", m.Admin, new { motivo = "Prueba", version = await m.VersionDeCompraAsync(compra) });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_009_descuenta_solo_lo_pendiente_de_compras_registradas_o_parciales_y_asigna_las_sin_almacen_al_unico_vendible()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        Assert.True((await e.EntradaAsync(m.Admin, m.Producto, m.Almacen, 3m, 10m)).EsCorrecto);
        await UmbralesAsync(m, m.Producto, 20m, 15m);
        Cantidades(await UnicoAsync(m), 17m, 0m, 0m, 17m);

        // Parcial: de 10 llegaron 4, quedan 6. La cancelada y la cerrada con pendiente no cuentan.
        var (parcial, linea) = await m.CompraAsync(10m, 10m, "SUG-1");
        var recibe = await m.RecibirAsync(m.Admin, parcial, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, 4m));
        Assert.True(recibe.Estado == HttpStatusCode.Created, recibe.Texto);
        var (cancelada, _) = await m.CompraAsync(100m, 10m, "SUG-2");
        await AccionAsync(m, cancelada, "cancelar");
        var (cerrada, lineaCerrada) = await m.CompraAsync(50m, 10m, "SUG-3");
        Assert.Equal(HttpStatusCode.Created, (await m.RecibirAsync(m.Admin, cerrada, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), lineaCerrada, 1m))).Estado);
        await AccionAsync(m, cerrada, "cerrar");
        var renglon = await UnicoAsync(m);
        Cantidades(renglon, 12m, 6m, 0m, 6m);
        Assert.Equal("COM-1", renglon.GetProperty("codigo").GetString());
        Assert.False(renglon.TryGetProperty("costoUnitario", out _));

        // Sin almacén en la compra y con un solo vendible: se le asigna.
        _ = await CompraSinAlmacenAsync(m, 2m, "SUG-4");
        Cantidades(await UnicoAsync(m, "?almacenId=" + m.Almacen), 12m, 8m, 0m, 4m);

        // Con dos vendibles no se adivina: va aparte y no descuenta.
        _ = await e.AlmacenAsync(m.Admin, "SEGUNDO");
        Cantidades(await UnicoAsync(m), 12m, 6m, 2m, 6m);

        // Más pendiente que lo sugerido: cero, nunca negativo.
        _ = await m.CompraAsync(40m, 10m, "SUG-5");
        Cantidades(await UnicoAsync(m), 12m, 46m, 2m, 0m);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_009_sin_maximo_no_hay_cantidad_exige_com_compra_registrar_y_no_ve_otra_sucursal()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        await UmbralesAsync(m, m.Producto, null, 5m);
        var (compra, _) = await m.CompraAsync(7m, 10m, "SUG-6");
        var sinMaximo = await UnicoAsync(m);
        Assert.True(sinMaximo.GetProperty("sinMaximo").GetBoolean());
        Assert.Equal(JsonValueKind.Null, sinMaximo.GetProperty("cantidadSugerida").ValueKind);
        Assert.Equal(JsonValueKind.Null, sinMaximo.GetProperty("cantidadAComprar").ValueKind);
        Assert.Equal(7m, sinMaximo.GetProperty("pendienteDeRecibir").GetDecimal());

        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Ruta, m.Almacenista)).Estado);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync(Ruta + "?almacenId=x", m.Admin)).Estado);

        await e.EjecutarAsync($"UPDATE com_compra_linea SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE compra_id = UUID_TO_BIN('{compra}')");
        await e.EjecutarAsync($"UPDATE com_compra SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{compra}')");
        Assert.Equal(0m, (await UnicoAsync(m)).GetProperty("pendienteDeRecibir").GetDecimal());
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_009_una_recepcion_corregida_vuelve_a_dejar_pendiente_y_una_devolucion_no()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        await UmbralesAsync(m, m.Producto, 20m, 15m);
        var r = await m.RecibidaAsync(10m, 10m, "SUG-7");
        Cantidades(await UnicoAsync(m), 10m, 0m, 0m, 10m);

        // Llegaron 6 y no 10: la corrección (en negativo) deja 4 pendientes y baja la existencia.
        var corregida = await m.CorregirAutorizadaAsync(r.Recepcion, Guid.CreateVersion7(), r.RecepcionLinea, 6m, 0m);
        Assert.True(corregida.Estado == HttpStatusCode.Created, corregida.Texto);
        Cantidades(await UnicoAsync(m), 14m, 4m, 0m, 10m);

        // Lo devuelto sí se recibió: sube lo sugerido (baja la existencia) pero no vuelve a quedar pendiente (BR-COM-003).
        _ = await m.DevolverOkAsync(r.Recepcion, r.RecepcionLinea, 2m);
        Cantidades(await UnicoAsync(m), 16m, 4m, 0m, 12m);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_009_recibir_de_mas_en_una_linea_no_descuenta_lo_pendiente_de_otra()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        await UmbralesAsync(m, m.Producto, 40m, 30m);
        var compra = Guid.CreateVersion7();
        var corta = Guid.CreateVersion7();
        var larga = Guid.CreateVersion7();
        var alta = await e.PublicarAsync("/api/v1/com/compras", m.Admin, new { compraId = compra, proveedorId = m.Proveedor, documentoProveedor = "SUG-8", almacenId = m.Almacen, lineas = new[] { MarcoDeCompras.LineaDeCompra(corta, m.Producto, 5m, 10m), MarcoDeCompras.LineaDeCompra(larga, m.Producto, 10m, 10m) } });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);

        // De la línea de 5 llegan 8 (exige autorización); la de 10 sigue completa: pendiente 10, no 7.
        var recepcion = Guid.CreateVersion7();
        var recepcionLinea = Guid.CreateVersion7();
        object Cuerpo(string? autorizacion) => new { recepcionId = recepcion, lineas = new[] { new { recepcionLineaId = recepcionLinea, compraLineaId = corta, cantidadRecibida = 8m, cantidadDanada = 0m } }, autorizacionId = autorizacion };
        var sin = await m.RecibirAsync(m.Admin, compra.ToString(), Cuerpo(null));
        Assert.Equal(HttpStatusCode.PreconditionRequired, sin.Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{sin.Propiedad("solicitudId")}/aprobar", m.Autoriza, new { motivo = "Llegó de más" })).Estado);
        var recibe = await m.RecibirAsync(m.Admin, compra.ToString(), Cuerpo(sin.Propiedad("solicitudId")));
        Assert.True(recibe.Estado == HttpStatusCode.Created, recibe.Texto);
        Cantidades(await UnicoAsync(m), 32m, 10m, 0m, 22m);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_la_sugerencia_no_descuenta_compras_de_otra_empresa()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        await UmbralesAsync(m, m.Producto, 20m, 15m);
        var (compra, _) = await m.CompraAsync(7m, 10m, "SUG-9");
        Cantidades(await UnicoAsync(m), 20m, 7m, 0m, 13m);

        // Solo cambia la empresa; la sucursal se conserva para que el filtro de empresa sea lo único que la excluye. Las llaves foráneas se apagan en la misma sesión.
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var cmd = new MySqlCommand(
            "SET FOREIGN_KEY_CHECKS = 0; "
            + $"UPDATE com_compra_linea SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE compra_id = UUID_TO_BIN('{compra}'); "
            + $"UPDATE com_compra SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{compra}'); "
            + "SET FOREIGN_KEY_CHECKS = 1;", conexion);
        Assert.Equal(2, await cmd.ExecuteNonQueryAsync());
        Cantidades(await UnicoAsync(m), 20m, 0m, 0m, 20m);
    }

    [Fact(Timeout = 240_000)]
    public async Task FR_COM_009_sin_el_modulo_de_inventarios_responde_modulo_no_disponible_y_no_500()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes, servicios: s => s.RemoveAll<IResurtido>());
        _ = await e.CrearUsuarioConRolAsync("compra", [PermisosDeCompras.CompraRegistrar]);
        var r = await e.ObtenerAsync(Ruta, await e.TokenDeAsync("compra"));
        Assert.Equal("com.inventarios.modulo_no_disponible", r.Codigo);
        Assert.NotEqual(HttpStatusCode.InternalServerError, r.Estado);
    }
}
