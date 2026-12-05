using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// Lecturas históricas de TER con el módulo apagado de verdad por la API (SPEC-CORE-002, D-12; DEC-212, N-13 con P1 a P9; plan C2 §4; IT-261).
/// Las 11 rutas «Sí» responden con su permiso y no sin él, sin mostrar lo de otra empresa (los terceros son de empresa); todo lo demás de TER
/// sigue en 403 <c>core.modulo.deshabilitado</c>. Rutas y códigos con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class LecturaHistoricaTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>La lista aprobada de TER (DEC-212): ni una más, ni una menos.</summary>
    private static readonly string[] Aprobadas =
    [
        "/api/v1/ter/clasificaciones",
        "/api/v1/ter/terceros",
        "/api/v1/ter/terceros/{id:guid}",
        "/api/v1/ter/terceros/{id:guid}/condiciones",
        "/api/v1/ter/terceros/{id:guid}/contactos",
        "/api/v1/ter/terceros/{id:guid}/direcciones",
        "/api/v1/ter/terceros/{id:guid}/historial",
        "/api/v1/ter/tipos-unidad",
        "/api/v1/ter/unidades",
        "/api/v1/ter/unidades/{id:guid}",
        "/api/v1/ter/unidades/{id:guid}/propietarios",
    ];

    private sealed record Registros(string Tercero, string Clasificacion, string Contacto, string Direccion, string Tipo, string Unidad);

    private static async Task<string> CrearAsync(EscenarioDeSesion e, string token, string ruta, object cuerpo)
    {
        var r = await e.PublicarAsync(ruta, token, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, $"{ruta}: {r.Texto}");
        return r.Propiedad("id")!;
    }

    private static async Task<Registros> RegistrarAsync(EscenarioDeSesion e, string token, string marca)
    {
        var tercero = await e.TerceroOkAsync(token, "Cliente Histórico " + marca, roles: ["cliente"]);
        var clasificacion = await CrearAsync(e, token, "/api/v1/ter/clasificaciones", new { clave = "CL-" + marca, nombre = "Clasificación " + marca });
        var contacto = await CrearAsync(e, token, $"/api/v1/ter/terceros/{tercero}/contactos", new { nombre = "Contacto " + marca, telefono = "5550000000" });
        var direccion = await CrearAsync(e, token, $"/api/v1/ter/terceros/{tercero}/direcciones", new { tipo = "entrega", calle = "Calle " + marca, ciudad = "Ciudad", codigoPostal = "00001" });
        var condiciones = await e.ReemplazarAsync($"/api/v1/ter/terceros/{tercero}/condiciones", token, new { cliente = new { descuentoPorcentaje = 5m }, motivo = "Acuerdo de prueba" });
        Assert.True(condiciones.Estado == HttpStatusCode.OK, condiciones.Texto);
        var (tipo, unidad) = await e.TipoYUnidadAsync(token, tercero, "UH-" + marca);
        return new Registros(tercero, clasificacion, contacto, direccion, tipo, unidad);
    }

    private static async Task MoverAAOtraEmpresaAsync(EscenarioDeSesion e, Registros r)
    {
        var otra = EscenarioDeSesion.OtraEmpresaId;
        foreach (var (tabla, columna, id) in new[]
        {
            ("ter_tercero", "id", r.Tercero), ("ter_tercero_rol", "tercero_id", r.Tercero), ("ter_condicion_cliente", "tercero_id", r.Tercero), ("ter_clasificacion", "id", r.Clasificacion),
            ("ter_contacto", "id", r.Contacto), ("ter_direccion", "id", r.Direccion), ("ter_tipo_unidad", "id", r.Tipo), ("ter_unidad", "id", r.Unidad), ("ter_unidad_propietario", "unidad_id", r.Unidad),
        })
        {
            await e.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{otra}') WHERE {columna} = UUID_TO_BIN('{id}'); SET foreign_key_checks = 1");
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_212_D_12_con_TER_apagado_las_once_lecturas_responden_con_su_permiso_sin_el_no_y_sin_datos_de_otra_empresa()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var lector = await EscenarioTerceros.UsuarioAsync(e, "lector");
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var propios = await RegistrarAsync(e, lector, "PROPIA");
        var ajenos = await RegistrarAsync(e, lector, "AJENA");
        await MoverAAOtraEmpresaAsync(e, ajenos);

        // Apagado de verdad (H4): primero lo que requiere TER.
        await ModulosApagados.DeshabilitarAsync(e, "tal", "fis", "pos", "ven", "aut", "com", "crm", "fin", "ter");
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'ter' AND habilitado = 0"));

        var tercero = $"/api/v1/ter/terceros/{propios.Tercero}";
        await ExigirLecturasAsync(
            e,
            [
                "/api/v1/ter/terceros", tercero, tercero + "/condiciones", tercero + "/historial", "/api/v1/ter/clasificaciones", tercero + "/contactos", tercero + "/direcciones",
                "/api/v1/ter/unidades", $"/api/v1/ter/unidades/{propios.Unidad}", $"/api/v1/ter/unidades/{propios.Unidad}/propietarios", "/api/v1/ter/tipos-unidad",
            ],
            lector, sinPermisos);

        await ExigirListaAsync(e, "/api/v1/ter/terceros", lector, propios.Tercero, ajenos.Tercero);
        await ExigirListaAsync(e, "/api/v1/ter/clasificaciones", lector, propios.Clasificacion, ajenos.Clasificacion);
        await ExigirListaAsync(e, tercero + "/contactos", lector, propios.Contacto, ajenos.Contacto);
        await ExigirListaAsync(e, tercero + "/direcciones", lector, propios.Direccion, ajenos.Direccion);
        await ExigirListaAsync(e, "/api/v1/ter/unidades", lector, propios.Unidad, ajenos.Unidad);
        await ExigirListaAsync(e, $"/api/v1/ter/unidades/{propios.Unidad}/propietarios", lector, propios.Tercero, ajenos.Tercero);
        await ExigirListaAsync(e, "/api/v1/ter/tipos-unidad", lector, propios.Tipo, ajenos.Tipo);

        var otro = $"/api/v1/ter/terceros/{ajenos.Tercero}";
        await ExigirNoExisteAsync(
            e, lector, otro, otro + "/condiciones", otro + "/historial", otro + "/contactos", otro + "/direcciones",
            $"/api/v1/ter/unidades/{ajenos.Unidad}", $"/api/v1/ter/unidades/{ajenos.Unidad}/propietarios");

        // Todo lo demás de TER (escrituras, duplicados e importaciones) sigue negado, aunque comparta permiso con una lectura (H1).
        Assert.Equal(27, await ModulosApagados.ExigirRutasNegadasAsync(e, lector, "ter"));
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
    public async Task DEC_212_las_rutas_marcadas_de_TER_son_exactamente_las_once_aprobadas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => "/" + r.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/api/v1/ter/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Aprobadas.Order(StringComparer.Ordinal), marcadas);
    }
}
