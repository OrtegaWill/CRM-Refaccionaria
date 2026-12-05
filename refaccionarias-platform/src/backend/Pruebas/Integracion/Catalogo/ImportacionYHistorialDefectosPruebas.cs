using System.Net;
using System.Text;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>IT-302: defectos H2, H3, H7 y H9 de la auditoría de CAT (SPEC-CAT-001 §5.1). Literales propios (L4). Datos ficticios.</summary>
public sealed class ImportacionYHistorialDefectosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    [Fact(Timeout = 180_000)]
    public async Task H2_FR_CAT_013_importar_un_codigo_de_barras_conserva_los_demas_codigos_del_concepto()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var alta = await e.ConceptoAsync(admin, unidad, "H2-1", extra: new
        {
            codigos = new[] { new { codigo = "880001", tipo = "barras" }, new { codigo = "ALT-UNO", tipo = "secundario" }, new { codigo = "ALT-DOS", tipo = "secundario" } },
        });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);

        var nuevo = await ImportarAsync(e, admin, "codigo,codigo_barras\nH2-1,880002\n", simular: false);
        Assert.True(nuevo.Estado == HttpStatusCode.Created, nuevo.Texto);
        Assert.Equal("880001:barras,880002:barras,ALT-DOS:secundario,ALT-UNO:secundario", await CodigosAsync(e));

        // Un código que el concepto ya tiene no se repite ni cambia de tipo.
        foreach (var yaEsta in new[] { "880001", "alt-uno" })
        {
            var otra = await ImportarAsync(e, admin, $"codigo,codigo_barras\nH2-1,{yaEsta}\n", simular: false);
            Assert.True(otra.Estado == HttpStatusCode.Created, otra.Texto);
            Assert.Equal("880001:barras,880002:barras,ALT-DOS:secundario,ALT-UNO:secundario", await CodigosAsync(e));
        }
    }

    [Theory(Timeout = 180_000)]
    [InlineData("12,50")]
    [InlineData("1,250.00")]
    public async Task H3_BR_CAT_006_un_importe_con_coma_es_error_de_la_fila_y_no_se_aplica(string importe)
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        _ = await e.ListaAsync(admin, "MOSTRADOR");
        var csv = $"codigo;nombre;tipo;unidad;costo_referencia;lista;precio\nH3-1;Pieza ficticia;producto;PZA;{importe};;\nH3-2;Otra ficticia;producto;PZA;;MOSTRADOR;{importe}\n";

        var simulada = await ImportarAsync(e, admin, csv, simular: true);
        Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);
        Assert.Equal(["2:costo_referencia:core.datos_invalidos", "3:precio:core.datos_invalidos"], Errores(simulada));

        var real = await ImportarAsync(e, admin, csv, simular: false, huella: simulada.Propiedad("huella"));
        Assert.Equal("cat.importacion.con_errores", real.Codigo);
        Assert.Equal(0, await e.ContarAsync("cat_concepto"));
        Assert.Equal(0, await e.ContarAsync("cat_precio"));
    }

    [Fact(Timeout = 180_000)]
    public async Task H7_SPEC_CAT_001_5_1_la_simulacion_informa_por_fila_lo_que_la_aplicacion_rechazaria()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin, "PZA");
        var lista = await e.ListaAsync(admin, "MOSTRADOR");
        var inactivo = await e.ConceptoOkAsync(admin, unidad, "H7-INACTIVO");
        var baja = await e.PublicarAsync($"/api/v1/cat/conceptos/{inactivo}/desactivar", admin, new { motivo = "Prueba", version = 1 });
        Assert.True(baja.Estado == HttpStatusCode.OK, baja.Texto);
        var programado = await e.ConceptoOkAsync(admin, unidad, "H7-FUTURO");
        var precio = await e.PrecioAsync(admin, programado, lista, 50m, new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.True(precio.Estado == HttpStatusCode.Created, precio.Texto);

        var csv = "codigo,nombre,tipo,unidad,descripcion,costo_referencia,codigo_barras,lista,precio\n"
            + "H7-INACTIVO,,,,,,,MOSTRADOR,70\n"
            + "H7-FUTURO,,,,,,,MOSTRADOR,70\n"
            + $"H7-NOMBRE,{new string('n', 201)},producto,PZA,,,,,\n"
            + $"H7-DESC,Ficticio,producto,PZA,{new string('d', 5001)},,,,\n"
            + $"H7-BARRAS,Ficticio,producto,PZA,,,{new string('7', 51)},,\n"
            + "H7-IGUAL,Ficticio,producto,PZA,,,h7-igual,,\n"
            + "H7-COSTO,Ficticio,producto,PZA,,10000000000,,,\n"
            + "H7-CARO,Ficticio,producto,PZA,,,,MOSTRADOR,1000000000000\n"
            + $"H7-BIEN,{new string('n', 200)},producto,PZA,,,,MOSTRADOR,70\n";

        var simulada = await ImportarAsync(e, admin, csv, simular: true);
        Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);
        Assert.Equal(
            [
                "2:precio:cat.precio.concepto_no_valido", "3:precio:cat.precio.vigencia_traslape", "4:nombre:core.datos_invalidos", "5:descripcion:core.datos_invalidos",
                "6:codigo_barras:core.datos_invalidos", "7:codigo_barras:cat.codigo.repetido", "8:costo_referencia:core.datos_invalidos", "9:precio:core.datos_invalidos",
            ],
            Errores(simulada));
        Assert.Equal(1, simulada.Cuerpo.GetProperty("filasCorrectas").GetInt32());

        // Sin precio, el concepto inactivo sí admite cambios por importación.
        var sinPrecio = await ImportarAsync(e, admin, "codigo,nombre\nH7-INACTIVO,Nombre corregido\n", simular: false);
        Assert.True(sinPrecio.Estado == HttpStatusCode.Created, sinPrecio.Texto);
    }

    [Fact(Timeout = 180_000)]
    public async Task H9_FR_CAT_014_el_historial_filtra_antes_de_paginar_y_total_cuenta_solo_lo_visible()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var sinCosto = await e.UsuarioAsync("vendedor", PermisosDeCatalogo.ProductoConsultar);
        var unidad = await e.UnidadAsync(admin);
        var id = await e.ConceptoOkAsync(admin, unidad, "H9-1", costo: 10m);
        var lista = await e.ListaAsync(admin);
        _ = await e.PrecioAsync(admin, id, lista, 30m);
        for (var version = 1; version <= 3; version++)
        {
            var cambio = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { nombre = "Cambio " + version, version });
            Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        }

        var costo = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { costoReferencia = 12m, version = 4 });
        Assert.True(costo.Estado == HttpStatusCode.OK, costo.Texto);

        // Bitácora: alta, precio, tres cambios de nombre y uno de costo (el más reciente).
        var precios = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}/historial?tipo=precio&pagina=1&tamano=2", admin);
        Assert.Equal(1, precios.Cuerpo.GetProperty("total").GetInt32());
        Assert.All(precios.Cuerpo.GetProperty("datos").EnumerateArray(), x => Assert.Equal("precio", x.GetProperty("tipo").GetString()));
        Assert.NotEmpty(precios.Cuerpo.GetProperty("datos").EnumerateArray());

        var visible = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}/historial?pagina=1&tamano=1", sinCosto);
        Assert.Equal(5, visible.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("Cambio 3", Assert.Single(visible.Cuerpo.GetProperty("datos").EnumerateArray()).GetProperty("valorNuevo").GetString());

        var costos = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}/historial?tipo=costo", sinCosto);
        Assert.Equal(0, costos.Cuerpo.GetProperty("total").GetInt32());

        var segunda = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}/historial?tipo=concepto&pagina=2&tamano=3", admin);
        Assert.Equal(4, segunda.Cuerpo.GetProperty("total").GetInt32());
        Assert.NotEmpty(segunda.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.All(segunda.Cuerpo.GetProperty("datos").EnumerateArray(), x => Assert.Equal("concepto", x.GetProperty("tipo").GetString()));
    }

    private static Task<string> CodigosAsync(EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(CONCAT(valor, ':', tipo) ORDER BY valor SEPARATOR ',') FROM cat_codigo")!;

    private static string[] Errores(RespuestaHttp r) =>
        [.. r.Cuerpo.GetProperty("errores").EnumerateArray()
            .Select(x => (Fila: x.GetProperty("fila").GetInt32(), Texto: x.GetProperty("columna").GetString() + ":" + x.GetProperty("codigo").GetString()))
            .OrderBy(x => x.Fila).Select(x => x.Fila + ":" + x.Texto)];

    private static async Task<RespuestaHttp> ImportarAsync(EscenarioDeSesion e, string token, string csv, bool simular, string? huella = null)
    {
        using var contenido = new MultipartFormDataContent
        {
            { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "archivo", "defectos.csv" },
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
}
