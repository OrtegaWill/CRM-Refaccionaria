using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// Lecturas históricas de CAT con el módulo apagado de verdad por la API (SPEC-CORE-002, D-12; DEC-212, N-13 con P1 a P9; plan C2 §4; IT-261).
/// Las 17 rutas «Sí» responden con su permiso y no sin él, sin mostrar lo de otra empresa (el catálogo es de empresa); todo lo demás de CAT
/// sigue en 403 <c>core.modulo.deshabilitado</c>. Rutas y códigos con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class LecturaHistoricaCatalogoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>La lista aprobada de CAT (DEC-212): ni una más, ni una menos.</summary>
    private static readonly string[] Aprobadas =
    [
        "/api/v1/cat/categorias",
        "/api/v1/cat/categorias/{id:guid}",
        "/api/v1/cat/conceptos",
        "/api/v1/cat/conceptos/{id:guid}",
        "/api/v1/cat/conceptos/{id:guid}/equivalencias",
        "/api/v1/cat/conceptos/{id:guid}/historial",
        "/api/v1/cat/importaciones",
        "/api/v1/cat/importaciones/{id:guid}",
        "/api/v1/cat/impuestos",
        "/api/v1/cat/impuestos/{id:guid}",
        "/api/v1/cat/listas-precio",
        "/api/v1/cat/listas-precio/{id:guid}",
        "/api/v1/cat/marcas",
        "/api/v1/cat/marcas/{id:guid}",
        "/api/v1/cat/precios",
        "/api/v1/cat/unidades",
        "/api/v1/cat/unidades/{id:guid}",
    ];

    private sealed record Registros(string Categoria, string Marca, string Unidad, string Impuesto, string Concepto, string Equivalente, string Equivalencia, string Lista, string Precio, string Importacion);

    private static async Task<string> CrearAsync(EscenarioDeSesion e, string token, string ruta, object cuerpo)
    {
        var r = await e.PublicarAsync(ruta, token, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, $"{ruta}: {r.Texto}");
        return r.Propiedad("id")!;
    }

    private static async Task<Registros> RegistrarAsync(EscenarioDeSesion e, string token, string marca)
    {
        var categoria = await CrearAsync(e, token, "/api/v1/cat/categorias", new { clave = "CA-" + marca, nombre = "Categoría " + marca });
        var fabricante = await CrearAsync(e, token, "/api/v1/cat/marcas", new { clave = "MA-" + marca, nombre = "Marca " + marca });
        var unidad = await e.UnidadAsync(token, "U" + marca);
        var impuesto = await CrearAsync(e, token, "/api/v1/cat/impuestos", new { clave = "IM-" + marca, nombre = "Impuesto " + marca, tasa = 7.5m });
        var concepto = await e.ConceptoOkAsync(token, unidad, "HIST-" + marca);
        var equivalente = await e.ConceptoOkAsync(token, unidad, "EQUI-" + marca);
        var equivalencia = await CrearAsync(e, token, $"/api/v1/cat/conceptos/{concepto}/equivalencias", new { equivalenteId = equivalente, direccion = "bidireccional" });
        var lista = await e.ListaAsync(token, "L-" + marca);
        var precio = await e.PrecioAsync(token, concepto, lista, 417.63m);
        Assert.True(precio.Estado == HttpStatusCode.Created, precio.Texto);
        var importacion = Guid.CreateVersion7().ToString();
        await e.EjecutarAsync(
            "INSERT INTO cat_importacion (id, empresa_id, nombre_archivo, estado, simular, total_filas, filas_correctas, filas_con_error, errores, creado_en) "
            + $"VALUES (UUID_TO_BIN('{importacion}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'carga-{marca}.csv', 'simulada', 1, 1, 1, 0, JSON_ARRAY(), UTC_TIMESTAMP(3))");
        return new Registros(categoria, fabricante, unidad, impuesto, concepto, equivalente, equivalencia, lista, precio.Cuerpo.GetProperty("precio").GetProperty("id").GetString()!, importacion);
    }

    private static async Task MoverAAOtraEmpresaAsync(EscenarioDeSesion e, Registros r)
    {
        var otra = EscenarioDeSesion.OtraEmpresaId;
        foreach (var (tabla, id) in new[]
        {
            ("cat_categoria", r.Categoria), ("cat_marca", r.Marca), ("cat_unidad_medida", r.Unidad), ("cat_impuesto", r.Impuesto), ("cat_concepto", r.Concepto), ("cat_concepto", r.Equivalente),
            ("cat_equivalencia", r.Equivalencia), ("cat_lista_precio", r.Lista), ("cat_precio", r.Precio), ("cat_importacion", r.Importacion),
        })
        {
            await e.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{otra}') WHERE id = UUID_TO_BIN('{id}'); SET foreign_key_checks = 1");
        }
    }

    private static string[] Detalles(Registros r) =>
    [
        $"/api/v1/cat/categorias/{r.Categoria}", $"/api/v1/cat/marcas/{r.Marca}", $"/api/v1/cat/unidades/{r.Unidad}", $"/api/v1/cat/impuestos/{r.Impuesto}",
        $"/api/v1/cat/conceptos/{r.Concepto}", $"/api/v1/cat/conceptos/{r.Concepto}/historial", $"/api/v1/cat/conceptos/{r.Concepto}/equivalencias",
        $"/api/v1/cat/listas-precio/{r.Lista}", $"/api/v1/cat/importaciones/{r.Importacion}",
    ];

    [Fact(Timeout = 300_000)]
    public async Task DEC_212_D_12_con_CAT_apagado_las_diecisiete_lecturas_responden_con_su_permiso_sin_el_no_y_sin_datos_de_otra_empresa()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "lector", EscenarioCatalogo.TodosLosPermisos);
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var propios = await RegistrarAsync(e, lector, "P1");
        var ajenos = await RegistrarAsync(e, lector, "A1");
        await MoverAAOtraEmpresaAsync(e, ajenos);

        // Apagado de verdad (H4): primero lo que requiere TER y después lo que requiere CAT.
        await ModulosApagados.DeshabilitarAsync(e, "tal", "fis", "pos", "ven", "aut", "com", "crm", "fin", "inv", "ter", "cat");
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'cat' AND habilitado = 0"));

        var listas = new (string Ruta, string Propio, string Ajeno)[]
        {
            ("/api/v1/cat/categorias", propios.Categoria, ajenos.Categoria),
            ("/api/v1/cat/marcas", propios.Marca, ajenos.Marca),
            ("/api/v1/cat/unidades", propios.Unidad, ajenos.Unidad),
            ("/api/v1/cat/impuestos", propios.Impuesto, ajenos.Impuesto),
            ("/api/v1/cat/conceptos", propios.Concepto, ajenos.Concepto),
            ("/api/v1/cat/importaciones", propios.Importacion, ajenos.Importacion),
            ("/api/v1/cat/listas-precio", propios.Lista, ajenos.Lista),
            ($"/api/v1/cat/precios?conceptoId={propios.Concepto}", propios.Precio, ajenos.Precio),
        };
        await ExigirLecturasAsync(e, [.. listas.Select(l => l.Ruta), .. Detalles(propios)], lector, sinPermisos);
        foreach (var (ruta, propio, ajeno) in listas)
        {
            await ExigirListaAsync(e, ruta, lector, propio, ajeno);
        }

        await ExigirListaAsync(e, $"/api/v1/cat/conceptos/{propios.Concepto}/equivalencias", lector, propios.Equivalente, ajenos.Equivalente);
        await ExigirNoExisteAsync(e, lector, Detalles(ajenos));

        // Pedir los precios de un concepto o de una lista de otra empresa no trae nada de ellos.
        foreach (var filtro in new[] { $"conceptoId={ajenos.Concepto}", $"listaPrecioId={ajenos.Lista}" })
        {
            Assert.DoesNotContain(ajenos.Precio, (await e.ObtenerAsync("/api/v1/cat/precios?" + filtro, lector)).Texto, StringComparison.OrdinalIgnoreCase);
        }

        // Todo lo demás de CAT (escrituras, márgenes mínimos y la plantilla) sigue negado, aunque comparta permiso con una lectura (H1).
        Assert.Equal(30, await ModulosApagados.ExigirRutasNegadasAsync(e, lector, "cat")); // 24 + las 5 de precios de sucursal (IT-596) + fuera de política (IT-607), que nacen sin marca
    }

    private static async Task ExigirLecturasAsync(EscenarioDeSesion e, IEnumerable<string> rutas, string lector, string sinPermisos)
    {
        foreach (var ruta in rutas)
        {
            var leida = await e.ObtenerAsync(ruta, lector);
            Assert.True(leida.Estado == HttpStatusCode.OK, $"{ruta}: {leida.Numero} {leida.Texto}");

            var negada = await e.ObtenerAsync(ruta, sinPermisos);
            Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Codigo == "core.permiso.denegado", $"{ruta} sin permiso: {negada.Numero} {negada.Texto}");
        }
    }

    private static async Task ExigirListaAsync(EscenarioDeSesion e, string lista, string lector, string propio, params string[] ajenos)
    {
        var r = await e.ObtenerAsync(lista, lector);
        Assert.True(r.Estado == HttpStatusCode.OK && r.Texto.Contains(propio, StringComparison.OrdinalIgnoreCase), $"{lista}: {r.Numero} {r.Texto}");
        Assert.All(ajenos, ajeno => Assert.DoesNotContain(ajeno, r.Texto, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task ExigirNoExisteAsync(EscenarioDeSesion e, string lector, params string[] rutas)
    {
        foreach (var ruta in rutas)
        {
            var r = await e.ObtenerAsync(ruta, lector);
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{ruta}: {r.Numero} {r.Texto}");
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_las_rutas_marcadas_de_CAT_son_exactamente_las_diecisiete_aprobadas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => "/" + r.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/api/v1/cat/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Aprobadas.Order(StringComparer.Ordinal), marcadas);
    }
}
