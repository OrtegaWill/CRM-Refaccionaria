using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-085 (SPEC-TAL-002 §6.1 punto 3): <see cref="ICalculoPorOrigen"/>, el cálculo de VEN para un documento de otro módulo. Tres formas por línea: de lista (el algoritmo de la venta),
/// precio convenido (sin descuentos ni autorización de precio; solo conceptos sin existencias) y firme (la copia guardada, sin excepciones). Códigos y literales propios (L4). Datos ficticios.
/// </summary>
public sealed class CalculoPorOrigenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static Task<Resultado<CalculoDePrecios>> CalcularAsync(EscenarioDeSesion e, string token, string clienteId, bool incluirExistencia, params LineaPorCalcularDeOrigen[] lineas) =>
        e.EnProcesoAsync(token, s => s.GetRequiredService<ICalculoPorOrigen>().CalcularAsync(new CalcularPorOrigenPeticion(Guid.Parse(clienteId), lineas, incluirExistencia), CancellationToken.None));

    private static LineaPorCalcularDeOrigen Linea(string conceptoId, decimal cantidad, decimal? descuentoManual = null, decimal? precioConvenido = null, CopiaFirme? firme = null) =>
        new(Guid.CreateVersion7(), Guid.Parse(conceptoId), cantidad, null, descuentoManual, precioConvenido, firme);

    [Fact(Timeout = 240_000)]
    public async Task BR_VEN_004_de_lista_es_el_algoritmo_de_la_venta_y_la_excepcion_va_en_la_linea_sin_lanzar()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "ORI-1", 116m, existencia: 5m);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio de Origen", new { descuentoPorcentaje = 5m, version = 0 });
        var asesor = await e.UsuarioConLimitesAsync("asesor", ["ven.descuento.manual"], new Dictionary<string, decimal> { ["ven.descuento.manual"] = 0m });

        var r = await CalcularAsync(e, asesor, cliente, true, Linea(producto, 1m, descuentoManual: 10m));

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        var l = Assert.Single(r.Valor.Lineas);
        Assert.Equal("manual", l.Descuento.Tipo);
        Assert.Equal(10m, l.Descuento.Porcentaje);
        Assert.Equal(104.40m, l.Importe);
        Assert.Equal(5m, l.Existencia!.Disponible);
        var x = Assert.Single(l.RequiereAutorizacion);
        Assert.Equal("ven.descuento.autorizar", x.Accion);
        Assert.Equal(10m, x.ValorSolicitado);

        // Mismo resultado que el cálculo de la venta para las mismas líneas.
        var venta = await e.EnProcesoAsync(t.Admin, s => s.GetRequiredService<ICalculoPrecios>().CalcularAsync(
            new CalcularPreciosPeticion(Guid.Parse(cliente), null, [new LineaACalcular(null, Guid.Parse(producto), 1m, null, null, 10m, null)], false), CancellationToken.None));
        Assert.True(venta.EsCorrecto, venta.Error?.Mensaje);
        Assert.Equal(venta.Valor.Totales, r.Valor.Totales);
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_TAL_002_precio_convenido_sin_lista_sin_descuento_ni_permiso_de_precio_y_solo_sin_existencias()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync(conListaPorOmision: false);
        var alta = await e.PublicarAsync("/api/v1/cat/conceptos", t.Admin, new { tipo = "servicio", codigo = "ORI-MO", nombre = "Mano de obra ficticia", unidadMedidaId = t.Unidad, impuestoIds = new[] { t.Iva } });
        Assert.True(alta.Estado == System.Net.HttpStatusCode.Created, alta.Texto);
        var servicio = alta.Propiedad("id")!;
        var producto = await e.ProductoAsync(t, "ORI-2", 50m, existencia: 2m);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio Convenido", new { descuentoPorcentaje = 5m, version = 0 });
        var asesor = await e.UsuarioConLimitesAsync("asesor", ["ven.venta.crear"]);

        var r = await CalcularAsync(e, asesor, cliente, true, Linea(servicio, 2m, precioConvenido: 350.00m));

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        var l = Assert.Single(r.Valor.Lineas);
        Assert.Equal(0m, l.PrecioLista);
        Assert.Equal(350.00m, l.PrecioAplicado);
        Assert.Equal(700.00m, l.ImporteBruto);
        Assert.Equal("ninguno", l.Descuento.Tipo);
        Assert.Empty(l.Descuentos);
        Assert.Empty(l.RequiereAutorizacion);
        Assert.Equal(16m, Assert.Single(l.Impuestos).Tasa);
        Assert.Equal(l.Importe, l.Base + l.Impuestos.Sum(i => i.Monto));

        // De lista sin lista: el error de VEN sube tal cual.
        var sinLista = await CalcularAsync(e, asesor, cliente, false, Linea(servicio, 1m));
        Assert.Equal("ven.precio.sin_precio", sinLista.Error?.Codigo);

        // Con un concepto que maneja existencias, no.
        var conExistencias = await CalcularAsync(e, asesor, cliente, false, Linea(producto, 1m, precioConvenido: 40m));
        Assert.Equal("ven.calculo.precio_convenido_no_valido", conExistencias.Error?.Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_TAL_002_firme_recalcula_con_la_copia_aunque_el_catalogo_diga_otra_cosa_y_valida_la_forma()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "ORI-3", 116m, existencia: 1m, costo: 300m);
        var servicio = await e.ProductoAsync(t, "ORI-S", 80m, tipo: "servicio");
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio Firme");
        ImpuestoFirme[] iva = [new("IVA16", "IVA 16 %", 16m)];
        var deLista = new CopiaFirme(Guid.Parse(t.Lista), 92.80m, null, "cliente", 5m, true, iva);
        var convenida = new CopiaFirme(Guid.Parse(t.Lista), 80m, 350m, "ninguno", 0m, true, iva);

        // Bajo el costo y con un descuento que pediría autorización: lo firme no trae excepciones.
        var r = await CalcularAsync(e, t.Admin, cliente, false, Linea(producto, 3m, firme: deLista), Linea(servicio, 1m, firme: convenida));

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.Equal(92.80m, r.Valor.Lineas[0].PrecioLista);
        Assert.Equal(264.48m, r.Valor.Lineas[0].Importe);
        Assert.Equal("cliente", r.Valor.Lineas[0].Descuento.Tipo);
        Assert.Equal(350m, r.Valor.Lineas[1].PrecioAplicado);
        Assert.Equal(614.48m, r.Valor.Totales.Total);
        Assert.All(r.Valor.Lineas, l => Assert.Empty(l.RequiereAutorizacion));

        // Exactamente una forma por línea.
        var dos = await CalcularAsync(e, t.Admin, cliente, false, Linea(producto, 1m, descuentoManual: 5m, firme: deLista));
        Assert.Equal("core.datos_invalidos", dos.Error?.Codigo);
        var convenidoYDescuento = await CalcularAsync(e, t.Admin, cliente, false, Linea(servicio, 1m, descuentoManual: 5m, precioConvenido: 300m));
        Assert.Equal("BR-VEN-004", convenidoYDescuento.Error?.Codigo);
        var enCero = await CalcularAsync(e, t.Admin, cliente, false, Linea(servicio, 1m, precioConvenido: 0m));
        Assert.Equal("core.datos_invalidos", enCero.Error?.Codigo);
        var descuentoFueraDeRango = await CalcularAsync(e, t.Admin, cliente, false, Linea(producto, 1m, firme: deLista with { DescuentoPorcentaje = 120m }));
        Assert.Equal("core.datos_invalidos", descuentoFueraDeRango.Error?.Codigo);

        // IT-130: un tipo de descuento desconocido o un impuesto con nulos no es una copia válida.
        CopiaFirme[] malas =
        [
            deLista with { DescuentoTipo = "inventado" },
            deLista with { DescuentoTipo = "Cliente" },
            deLista with { DescuentoTipo = null! },
            deLista with { Impuestos = null! },
            deLista with { Impuestos = [null!] },
            deLista with { Impuestos = [new ImpuestoFirme(null!, "IVA 16 %", 16m)] },
            deLista with { Impuestos = [new ImpuestoFirme("IVA16", null!, 16m)] },
        ];
        foreach (var mala in malas)
        {
            var rechazada = await CalcularAsync(e, t.Admin, cliente, false, Linea(producto, 1m, firme: mala));
            Assert.Equal("core.datos_invalidos", rechazada.Error?.Codigo);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_TAL_002_convenido_pide_cliente_rechaza_producto_sin_existencia_y_conserva_el_precio_de_lista()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var agotado = await e.ProductoAsync(t, "ORI-A", 50m);
        var servicio = await e.ProductoAsync(t, "ORI-L", 80m, tipo: "servicio");
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio en Lista");

        var sinCliente = await CalcularAsync(e, t.Admin, Guid.Empty.ToString(), false, Linea(servicio, 1m, precioConvenido: 350m));
        Assert.Equal("core.datos_invalidos", sinCliente.Error?.Codigo);

        // Lo que decide es que el concepto maneje existencias, no cuánto haya.
        var sinExistencia = await CalcularAsync(e, t.Admin, cliente, false, Linea(agotado, 1m, precioConvenido: 40m));
        Assert.Equal("ven.calculo.precio_convenido_no_valido", sinExistencia.Error?.Codigo);

        var r = await CalcularAsync(e, t.Admin, cliente, false, Linea(servicio, 2m, precioConvenido: 350m));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        var l = Assert.Single(r.Valor.Lineas);
        Assert.Equal((80m, 350m, 700m, 700m), (l.PrecioLista, l.PrecioAplicado, l.Importe, r.Valor.Totales.Total));
        Assert.Equal("ninguno", l.Descuento.Tipo);
        Assert.Empty(l.RequiereAutorizacion);
    }
}
