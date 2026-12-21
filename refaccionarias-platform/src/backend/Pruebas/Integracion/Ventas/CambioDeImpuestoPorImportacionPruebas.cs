using System.Net;
using System.Text;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-752, BR-CAT-002 y BR-VEN-007: cambiar por importación los impuestos de un concepto no toca lo ya vendido ni lo ya cotizado, que conservan su copia de clave, nombre
/// y tasa; la venta nueva lleva el impuesto nuevo. Claves y tasas de prueba (PRB-A 12.5, PRB-B 3.25): no son política fiscal. Literales propios (L4).
/// </summary>
public sealed class CambioDeImpuestoPorImportacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static async Task<RespuestaHttp> ImportarAsync(EscenarioDeSesion e, string token, string csv, bool simular, string? huella = null)
    {
        using var contenido = new MultipartFormDataContent
        {
            { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "archivo", "plantilla.csv" },
            { new StringContent(simular ? "true" : "false"), "simular" },
        };
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cat/importaciones") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }

    private static async Task AplicarAsync(EscenarioDeSesion e, string token, string csv)
    {
        var simulada = await ImportarAsync(e, token, csv, simular: true);
        Assert.True(simulada.Estado == HttpStatusCode.Created && simulada.Cuerpo.GetProperty("filasConError").GetInt32() == 0, simulada.Texto);
        var aplicada = await ImportarAsync(e, token, csv, simular: false, huella: simulada.Propiedad("huella"));
        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CAT_002_BR_VEN_007_cambiar_el_impuesto_por_importacion_no_toca_la_venta_ni_la_cotizacion_y_la_venta_nueva_lleva_el_nuevo()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        foreach (var (clave, tasa) in new[] { ("PRB-A", 12.5m), ("PRB-B", 3.25m) })
        {
            var impuesto = await e.PublicarAsync("/api/v1/cat/impuestos", t.Admin, new { clave, nombre = "Impuesto " + clave, tasa });
            Assert.True(impuesto.Estado == HttpStatusCode.Created, impuesto.Texto);
        }

        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "IM1-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("emisor", [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear"]);
        var cliente = await e.ClienteAsync(t, "Cliente de impuesto importado");

        // El concepto nace por importación, con PRB-A, a un precio con impuesto incluido de 100.00 (el total no cambia al cambiar el impuesto).
        await AplicarAsync(e, t.Admin, "codigo,nombre,tipo,unidad,lista,precio,impuesto\nIM1-A,Artículo ficticio,producto,PZA,MOSTRADOR,100.00,PRB-A\n");
        var concepto = (await e.ConsultarEscalarAsync<string>("SELECT LOWER(BIN_TO_UUID(id)) FROM cat_concepto WHERE codigo = 'IM1-A'"));
        var entrada = await e.EntradaAsync(t.Admin, concepto, t.Almacen, 10m, 10m);
        Assert.True(entrada.EsCorrecto, entrada.Error?.Mensaje);

        var cotizacion = EscenarioVentas.NuevoId();
        var cotizada = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/cotizaciones", vendedor,
            new { cotizacionId = cotizacion, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = concepto, cantidad = 1m } }, totalEsperado = 100.00m },
            null);
        Assert.True(cotizada.Estado == HttpStatusCode.Created, cotizada.Texto);
        var deAyer = EscenarioVentas.NuevoId();
        var vendida = await e.VenderAsync(vendedor, deAyer, [new(concepto, 1m)], 100.00m, cliente);
        Assert.True(vendida.Estado == HttpStatusCode.Created, vendida.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_impuesto", "clave = 'PRB-A' AND tasa = 12.5"));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion_linea_impuesto", "clave = 'PRB-A' AND tasa = 12.5"));

        // Se reimporta el concepto con PRB-B.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        await AplicarAsync(e, t.Admin, "codigo,impuesto\nIM1-A,PRB-B\n");
        Assert.Equal("PRB-B", await e.ConsultarEscalarAsync<string>(
            "SELECT GROUP_CONCAT(i.clave) FROM cat_concepto_impuesto ci JOIN cat_impuesto i ON i.id = ci.impuesto_id JOIN cat_concepto c ON c.id = ci.concepto_id WHERE c.codigo = 'IM1-A'"));

        // Lo vendido y lo cotizado conservan su copia de PRB-A; ninguna línea guardada lleva PRB-B.
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_impuesto", "clave = 'PRB-A' AND tasa = 12.5"));
        Assert.Equal(1, await e.ContarAsync("ven_cotizacion_linea_impuesto", "clave = 'PRB-A' AND tasa = 12.5"));
        Assert.Equal(0, await e.ContarAsync("ven_documento_linea_impuesto", "clave = 'PRB-B'"));
        Assert.Equal(0, await e.ContarAsync("ven_cotizacion_linea_impuesto", "clave = 'PRB-B'"));
        vendedor = await e.TokenDeAsync("emisor");
        var ayer = await e.ObtenerAsync($"/api/v1/ven/documentos/{deAyer}", vendedor);
        Assert.Equal(100.00m, ayer.Cuerpo.GetProperty("total").GetDecimal());

        // La venta nueva lleva el impuesto nuevo.
        var nueva = await e.CalcularYVenderAsync(vendedor, EscenarioVentas.NuevoId(), [new(concepto, 1m)], cliente);
        Assert.True(nueva.Estado == HttpStatusCode.Created, nueva.Texto);
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_impuesto", "clave = 'PRB-B' AND tasa = 3.25"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_impuesto", "clave = 'PRB-A' AND tasa = 12.5"));
    }
}
