using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-028 (adiciones del coordinador): cada precio trae <c>concepto: { codigo, nombre }</c> en la misma consulta, sin una consulta por fila; y cada
/// equivalencia trae <c>inversa</c>, verdadera en las bidireccionales que declaró el otro concepto, que solo se editan desde quien las declaró.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class PreciosYEquivalenciasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?>
    {
        ["Plataforma:Sesion:VidaAccesoMinutos"] = "600",
        // Sin el procesador de importaciones consultando cada pocos segundos, el conteo de consultas solo es de la petición.
        ["Plataforma:Catalogo:SegundosEntreImportaciones"] = "3600",
    };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static async Task<long> SelectsAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlConnector.MySqlCommand("SHOW GLOBAL STATUS LIKE 'Com_select'", conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        Assert.True(await lector.ReadAsync());
        return long.Parse(lector.GetString(1), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT028_cada_precio_trae_su_concepto_y_la_lista_no_hace_mas_consultas_con_mas_filas()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var lista = await e.ListaAsync(admin);
        string primero = string.Empty;
        for (var i = 1; i <= 25; i++)
        {
            var concepto = await e.ConceptoOkAsync(admin, unidad, $"PX-{i:00}");
            primero = i == 1 ? concepto : primero;
            Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 10m + i)).Estado);
        }

        var uno = await e.ObtenerAsync($"/api/v1/cat/precios?listaPrecioId={lista}&tamano=1", admin);
        Assert.Equal(HttpStatusCode.OK, uno.Estado);
        var fila = Assert.Single(uno.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.StartsWith("PX-", fila.GetProperty("concepto").GetProperty("codigo").GetString(), StringComparison.Ordinal);
        Assert.Equal("Concepto de prueba", fila.GetProperty("concepto").GetProperty("nombre").GetString());

        var antes1 = await SelectsAsync(e);
        _ = await e.ObtenerAsync($"/api/v1/cat/precios?listaPrecioId={lista}&tamano=1", admin);
        var consultas1 = await SelectsAsync(e) - antes1;
        var antes25 = await SelectsAsync(e);
        var veinticinco = await e.ObtenerAsync($"/api/v1/cat/precios?listaPrecioId={lista}&tamano=25", admin);
        var consultas25 = await SelectsAsync(e) - antes25;

        Assert.Equal(25, veinticinco.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.All(veinticinco.Cuerpo.GetProperty("datos").EnumerateArray(), p => Assert.False(string.IsNullOrEmpty(p.GetProperty("concepto").GetProperty("codigo").GetString())));
        Assert.Equal(consultas1, consultas25);

        // La respuesta de un precio nuevo también lo trae.
        var otro = await e.ConceptoOkAsync(admin, unidad, "PX-NUEVO");
        var creado = await e.PrecioAsync(admin, otro, lista, 99m);
        Assert.Equal("PX-NUEVO", creado.Cuerpo.GetProperty("precio").GetProperty("concepto").GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT028_la_equivalencia_bidireccional_declarada_por_el_otro_concepto_llega_como_inversa_y_no_se_edita_desde_aqui()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var a = await e.ConceptoOkAsync(admin, unidad, "EQ-A");
        var b = await e.ConceptoOkAsync(admin, unidad, "EQ-B");
        var c = await e.ConceptoOkAsync(admin, unidad, "EQ-C");
        var declarada = await e.PublicarAsync($"/api/v1/cat/conceptos/{a}/equivalencias", admin, new { equivalenteId = b, direccion = "bidireccional" });
        var propia = await e.PublicarAsync($"/api/v1/cat/conceptos/{b}/equivalencias", admin, new { equivalenteId = c, direccion = "direccional" });
        Assert.Equal(HttpStatusCode.Created, declarada.Estado);
        Assert.Equal(HttpStatusCode.Created, propia.Estado);

        var desdeA = await e.ObtenerAsync($"/api/v1/cat/conceptos/{a}/equivalencias", admin);
        var desdeB = await e.ObtenerAsync($"/api/v1/cat/conceptos/{b}/equivalencias", admin);

        var deA = Assert.Single(desdeA.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.False(deA.GetProperty("inversa").GetBoolean());
        var deB = desdeB.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(x => x.GetProperty("equivalenteCodigo").GetString()!);
        Assert.True(deB["EQ-A"].GetProperty("inversa").GetBoolean());
        Assert.False(deB["EQ-C"].GetProperty("inversa").GetBoolean());

        // Solo se edita desde el concepto que la declaró: desde el otro lado, 404.
        var id = declarada.Propiedad("id");
        var desdeElOtro = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{b}/equivalencias/{id}", admin, new { nota = "x", version = 1 });
        Assert.Equal(HttpStatusCode.NotFound, desdeElOtro.Estado);
        var desdeQuienLaDeclaro = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{a}/equivalencias/{id}", admin, new { nota = "x", version = 1 });
        Assert.Equal(HttpStatusCode.OK, desdeQuienLaDeclaro.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT028_el_documento_de_la_autorizacion_de_un_precio_no_distingue_90_de_90_00()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var lista = await e.ListaAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "DOC-1", costo: 100m);

        var primera = await e.PrecioAsync(admin, concepto, lista, 90m);
        var segunda = await e.PrecioAsync(admin, concepto, lista, 90.00m);

        Assert.Equal(HttpStatusCode.PreconditionRequired, primera.Estado);
        Assert.Equal(HttpStatusCode.PreconditionRequired, segunda.Estado);
        Assert.Equal(primera.Propiedad("solicitudId"), segunda.Propiedad("solicitudId"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", "estado = 'pendiente'"));
    }
}
