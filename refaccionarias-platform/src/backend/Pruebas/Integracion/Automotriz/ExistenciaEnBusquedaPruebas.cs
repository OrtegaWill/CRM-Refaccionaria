using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// SPEC-AUT-001 §5.1 y DEC-127, DEC-130 (IT-048, parte 3c): existencia, disponibilidad, lista y marca en la búsqueda, las partes por vehículo y la ficha; orden por existencia
/// y BR-AUT-006. Datos inventados. Las claves de la respuesta se escriben a mano, con literales propios, contra los tipos de la pantalla (Resultado, Disponibilidad, ListaDeRespuesta).
/// </summary>
public sealed class ExistenciaEnBusquedaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;

    private static string[] Codigos(JsonElement r) => [.. r.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("codigo").GetString()!)];

    private static JsonElement Dato(JsonElement r, string codigo) => r.GetProperty("datos").EnumerateArray().First(d => d.GetProperty("codigo").GetString() == codigo);

    private static string[] Ord(params string[] c) => [.. c.OrderBy(x => x, StringComparer.Ordinal)];

    private sealed record Escena(EscenarioDeSesion E, string Admin, string Unidad, string Almacen, string Marca, string Lista, Guid Configuracion, Guid Tipo);

    private static async Task<Escena> EscenaAsync(EscenarioDeSesion e)
    {
        var admin = await e.AdminAutAsync("admin", [.. EscenarioAutomotriz.Todos.Concat(EscenarioInventarios.Todos).Append(PermisosDeCore.ModuloHabilitar).Distinct()]);
        var unidad = await e.UnidadAsync(admin);
        var almacen = await e.AlmacenAsync(admin);
        var marca = (await e.PublicarAsync("/api/v1/cat/marcas", admin, new { clave = "MARPRB", nombre = "Marca de catálogo de prueba" })).Propiedad("id")!;
        var lista = await e.ListaAsync(admin);
        var vehiculo = await e.MarcaAsync("mprb", "Marca de prueba", Empresa);
        var modelo = await e.ModeloAsync(vehiculo, "mod1", "Modelo de prueba", Empresa);
        var cfg = await e.ConfiguracionAsync(modelo, 2020, "Motor de prueba 1", Empresa);
        var tipo = await e.TipoParteAsync("tprb", "tipo", false);
        return new Escena(e, admin, unidad, almacen, marca, lista, cfg, tipo);
    }

    private static async Task<string> PiezaAsync(Escena s, string codigo, string numero, string normalizado, decimal? existencia, bool conMarca = false, bool aplica = true)
    {
        var concepto = (await s.E.ConceptoAsync(s.Admin, s.Unidad, codigo, extra: conMarca ? new { marcaId = s.Marca } : null)).Propiedad("id")!;
        var parte = await s.E.ParteAsync(numero, normalizado, s.Tipo);
        (await s.E.PublicarAsync("/api/v1/aut/vinculos", s.Admin, new { conceptoId = concepto, parteReferenciaId = parte, tipoOpcion = "original" })).Es(HttpStatusCode.Created);
        if (aplica)
        {
            _ = await s.E.AplicacionDirectaAsync(parte, s.Configuracion, s.Tipo, Empresa);
        }

        (await s.E.PrecioAsync(s.Admin, concepto, s.Lista, 100m)).Es(HttpStatusCode.Created);
        if (existencia is > 0)
        {
            Assert.True((await s.E.EntradaAsync(s.Admin, concepto, s.Almacen, existencia.Value, 10m)).EsCorrecto);
        }

        return concepto;
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_127_y_BR_AUT_006_lo_que_hay_en_existencia_va_primero_el_disponible_resta_reservas_y_sin_existencia_no_hay_precio()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        // Mismo nivel y mismo tipo de opción: antes del código solo decide la existencia. El código más bajo (PRB-A) es el agotado.
        _ = await PiezaAsync(s, "PRB-A-SIN", "PRB-0400", "PRB0400", null, conMarca: true);
        var reservada = await PiezaAsync(s, "PRB-B-RES", "PRB-0401", "PRB0401", 5m);
        var conStock = await PiezaAsync(s, "PRB-C-CON", "PRB-0402", "PRB0402", 7m, conMarca: true);
        Assert.True((await e.ComoAsync(s.Admin, sp => sp.GetRequiredService<Plataforma.Inventarios.Contratos.IReservas>().ReservarAsync(
            EscenarioInventarios.Linea("ven.documento_linea"), Guid.Parse(reservada), Guid.Parse(s.Almacen), 5m, null, false, CancellationToken.None))).EsCorrecto);
        var noVendible = await e.AlmacenAsync(s.Admin, "RMA", "noVendible");
        Assert.True((await e.EntradaAsync(s.Admin, conStock, noVendible, 50m, 10m)).EsCorrecto);

        var partes = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{s.Configuracion}/partes?listaPrecioId={s.Lista}", s.Admin);
        var busqueda = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=Concepto%20de%20prueba&configuracionId={s.Configuracion}&listaPrecioId={s.Lista}", s.Admin);

        partes.Es(HttpStatusCode.OK);
        Assert.Equal(["PRB-C-CON", "PRB-A-SIN", "PRB-B-RES"], Codigos(partes.Cuerpo));
        Assert.Equal(["PRB-C-CON", "PRB-A-SIN", "PRB-B-RES"], Codigos(busqueda.Cuerpo));
        var con = Dato(busqueda.Cuerpo, "PRB-C-CON");
        Assert.Equal(7m, con.GetProperty("existencia").GetDecimal());
        Assert.Equal("disponible", con.GetProperty("disponibilidad").GetProperty("estado").GetString());
        Assert.Equal(7m, con.GetProperty("disponibilidad").GetProperty("existencia").GetDecimal());
        Assert.Equal("Marca de catálogo de prueba", con.GetProperty("marca").GetString());
        Assert.Equal(100m, con.GetProperty("precio").GetDecimal());
        var reservado = Dato(busqueda.Cuerpo, "PRB-B-RES");
        Assert.Equal("agotado", reservado.GetProperty("disponibilidad").GetProperty("estado").GetString());
        Assert.Equal(0m, reservado.GetProperty("existencia").GetDecimal());
        Assert.False(reservado.TryGetProperty("precio", out _));
        Assert.False(reservado.TryGetProperty("marca", out _));
        Assert.False(Dato(busqueda.Cuerpo, "PRB-A-SIN").TryGetProperty("precio", out _));
        Assert.Equal(Ord("id", "nombre", "moneda", "impuestoIncluido"), busqueda.Cuerpo.GetProperty("lista").Claves());
        Assert.Equal(s.Lista, busqueda.Cuerpo.GetProperty("lista").GetProperty("id").GetString());
        Assert.Equal("MXN", busqueda.Cuerpo.GetProperty("lista").GetProperty("moneda").GetString());
        Assert.True(busqueda.Cuerpo.GetProperty("lista").GetProperty("impuestoIncluido").GetBoolean());
        Assert.Equal(Ord("id", "nombre", "moneda", "impuestoIncluido"), partes.Cuerpo.GetProperty("lista").Claves());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_AUT_006_una_existencia_negativa_se_muestra_como_cero_y_cuenta_como_no_disponible_en_el_orden_y_sin_precio()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var negativa = await PiezaAsync(s, "PRB-A-NEG", "PRB-0430", "PRB0430", 2m);
        _ = await PiezaAsync(s, "PRB-C-CON", "PRB-0431", "PRB0431", 7m);
        var sup = await e.UsuarioAsync("sup", PermisosDeInventarios.NegativoAutorizar);
        await e.NegativoPermitidoAsync(s.Admin, true);
        var origen = EscenarioInventarios.Linea("ven.documento_linea");
        var pide = await Assert.ThrowsAsync<RequiereAutorizacionException>(() => e.SalidaAsync(s.Admin, negativa, s.Almacen, 5m, origen));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Solicitud.SolicitudId}/aprobar", sup, new { motivo = "Caso de prueba" })).Estado);
        var salida = await e.SalidaAsync(s.Admin, negativa, s.Almacen, 5m, origen, pide.Solicitud.SolicitudId);
        Assert.Equal(-3m, salida.Valor[0].ExistenciaResultante);

        var busqueda = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=Concepto%20de%20prueba&configuracionId={s.Configuracion}&listaPrecioId={s.Lista}", s.Admin);
        var ficha = await e.ObtenerAsync($"/api/v1/aut/partes/{negativa}/ficha?listaPrecioId={s.Lista}", s.Admin);

        Assert.Equal(["PRB-C-CON", "PRB-A-NEG"], Codigos(busqueda.Cuerpo));
        var neg = Dato(busqueda.Cuerpo, "PRB-A-NEG");
        Assert.Equal(0m, neg.GetProperty("existencia").GetDecimal());
        Assert.Equal("agotado", neg.GetProperty("disponibilidad").GetProperty("estado").GetString());
        Assert.Equal(0m, neg.GetProperty("disponibilidad").GetProperty("existencia").GetDecimal());
        Assert.False(neg.TryGetProperty("precio", out _));
        Assert.Equal(0m, ficha.Cuerpo.GetProperty("disponibilidad").GetProperty("existencia").GetDecimal());
        Assert.Equal("agotado", ficha.Cuerpo.GetProperty("disponibilidad").GetProperty("estado").GetString());
    }

    [Fact(Timeout = 300_000)]
    public async Task La_ficha_lleva_marca_lista_y_disponibilidad_y_marcaId_filtra_por_la_marca_de_CAT()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var conMarca = await PiezaAsync(s, "PRB-M-CON", "PRB-0410", "PRB0410", 3m, conMarca: true);
        _ = await PiezaAsync(s, "PRB-M-SIN", "PRB-0411", "PRB0411", 3m);

        var ficha = await e.ObtenerAsync($"/api/v1/aut/partes/{conMarca}/ficha?listaPrecioId={s.Lista}", s.Admin);
        var filtrada = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=Concepto%20de%20prueba&marcaId={s.Marca}", s.Admin);
        var porVehiculo = await e.ObtenerAsync($"/api/v1/aut/configuraciones/{s.Configuracion}/partes?marcaId={s.Marca}", s.Admin);
        var otraMarca = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=Concepto%20de%20prueba&marcaId={Guid.NewGuid()}", s.Admin);

        ficha.Es(HttpStatusCode.OK);
        Assert.Equal("Marca de catálogo de prueba", ficha.Cuerpo.GetProperty("concepto").GetProperty("marca").GetString());
        Assert.Equal("disponible", ficha.Cuerpo.GetProperty("disponibilidad").GetProperty("estado").GetString());
        Assert.Equal(3m, ficha.Cuerpo.GetProperty("disponibilidad").GetProperty("existencia").GetDecimal());
        Assert.Equal(Ord("id", "nombre", "moneda", "impuestoIncluido"), ficha.Cuerpo.GetProperty("lista").Claves());
        Assert.Equal(["PRB-M-CON"], Codigos(filtrada.Cuerpo));
        Assert.Equal(["PRB-M-CON"], Codigos(porVehiculo.Cuerpo));
        Assert.Empty(Codigos(otraMarca.Cuerpo));
    }

    [Fact(Timeout = 300_000)]
    public async Task Con_INV_deshabilitado_para_la_empresa_la_existencia_se_omite_y_la_busqueda_responde()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var s = await EscenaAsync(e);
        var concepto = await PiezaAsync(s, "PRB-N-INV", "PRB-0420", "PRB0420", 4m);
        foreach (var m in new[] { "com", "inv" })
        {
            (await e.PublicarAsync($"/api/v1/core/modulos/{m}/deshabilitar", s.Admin)).Es(HttpStatusCode.OK);
        }

        var busqueda = await e.ObtenerAsync($"/api/v1/aut/busqueda?q=PRB0420&listaPrecioId={s.Lista}", s.Admin);
        var ficha = await e.ObtenerAsync($"/api/v1/aut/partes/{concepto}/ficha?listaPrecioId={s.Lista}", s.Admin);

        busqueda.Es(HttpStatusCode.OK);
        var d = Dato(busqueda.Cuerpo, "PRB-N-INV");
        Assert.False(d.TryGetProperty("existencia", out _));
        Assert.False(d.TryGetProperty("disponibilidad", out _));
        Assert.Equal(100m, d.GetProperty("precio").GetDecimal());
        ficha.Es(HttpStatusCode.OK);
        Assert.False(ficha.Cuerpo.TryGetProperty("disponibilidad", out _));
        Assert.Equal("cotizar", ficha.Cuerpo.GetProperty("accion").GetString());
    }
}
