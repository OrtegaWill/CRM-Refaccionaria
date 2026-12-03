using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Ventas.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>IT-051: el encabezado del PDF de la cotización sale de los datos de la empresa que CORE tiene (IT-045), solo de la empresa de la sesión, y lo no configurado se omite.</summary>
public sealed class EncabezadoDelPdfPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] PermisosDeCotizar = [.. EscenarioVentas.PermisosDeVender, "ven.cotizacion.crear", "ter.tercero.consultar"];

    [Fact(Timeout = 240_000)]
    public async Task AC_IT051_3_el_pdf_de_la_cotizacion_lleva_la_razon_social_y_el_identificador_fiscal_de_la_empresa_de_la_sesion()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = e;
        var t = await e.TiendaAsync();
        var serie = await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "30");
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", PermisosDeCotizar);
        var cliente = await e.ClienteAsync(t, "Cliente del encabezado");
        var producto = await e.ProductoAsync(t, "ENC-1", 100m, existencia: 100m, costo: 47.31m);
        var creada = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/cotizaciones", vendedor,
            new { cotizacionId = EscenarioVentas.NuevoId(), clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = producto, cantidad = 1m } }, totalEsperado = 100m }, "enc-" + Guid.NewGuid());
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        var razon = await e.ConsultarEscalarAsync<string>("SELECT razon_social FROM core_empresa");
        var fiscal = await e.ConsultarEscalarAsync<string>("SELECT identificador_fiscal FROM core_empresa");
        var empresa = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_empresa"));

        // El servicio real, con la sesión del vendedor: lleva los datos de CORE de su empresa.
        var propio = (await e.EnProcesoAsync(vendedor, async s => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<IEncabezadoDelNegocio>().ObtenerAsync(empresa, CancellationToken.None)))).Valor;
        Assert.Equal(razon, propio.Nombre);
        Assert.Equal(fiscal, propio.IdentificadorFiscal);
        Assert.False(string.IsNullOrWhiteSpace(propio.Nombre));

        // Una empresa que no es la de la sesión no entrega nada.
        var ajeno = (await e.EnProcesoAsync(vendedor, async s => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<IEncabezadoDelNegocio>().ObtenerAsync(Guid.CreateVersion7(), CancellationToken.None)))).Valor;
        Assert.Equal(new EncabezadoDelNegocio(null, null), ajeno);

        // El PDF lleva ambos textos.
        var detalle = (await e.EnProcesoAsync<CotizacionDetalle>(vendedor, async s => Plataforma.Compartido.Resultado.Correcto((await s.GetRequiredService<ConsultarCotizaciones>().ObtenerAsync(Guid.Parse(creada.Propiedad("id")!), CancellationToken.None))!))).Valor;
        var textos = string.Join('\n', GeneradorDePdfDeCotizacion.Textos(new DatosDelPdf(detalle, new DateOnly(2026, 12, 2), "Matriz", null, null, propio)));
        Assert.Contains(razon, textos, StringComparison.Ordinal);
        Assert.Contains(fiscal, textos, StringComparison.Ordinal);
        var sinNada = string.Join('\n', GeneradorDePdfDeCotizacion.Textos(new DatosDelPdf(detalle, new DateOnly(2026, 12, 2), "Matriz", null, null, ajeno)));
        Assert.DoesNotContain(razon, sinNada, StringComparison.Ordinal);
        Assert.DoesNotContain(fiscal, sinNada, StringComparison.Ordinal);
    }
}
