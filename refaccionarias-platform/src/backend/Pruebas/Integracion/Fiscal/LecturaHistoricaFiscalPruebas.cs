using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// Lecturas históricas de FIS con el módulo apagado de verdad por la API (SPEC-CORE-002, D-12; DEC-212, N-13 con P1 a P9; plan C2 §4; IT-261).
/// Las 6 rutas «Sí» responden con su permiso y no sin él, sin mostrar lo de otra sucursal ni de otra empresa; todo lo demás de FIS sigue en 403
/// <c>core.modulo.deshabilitado</c>. Los comprobantes son del proveedor simulado de las pruebas: nada se timbra de verdad. Rutas y códigos con
/// literales propios (L4). Datos ficticios.
/// </summary>
public sealed class LecturaHistoricaFiscalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>La lista aprobada de FIS (DEC-212): ni una más, ni una menos.</summary>
    private static readonly string[] Aprobadas =
    [
        "/api/v1/fis/comprobantes",
        "/api/v1/fis/comprobantes/{id:guid}",
        "/api/v1/fis/comprobantes/{id:guid}/pdf",
        "/api/v1/fis/comprobantes/{id:guid}/xml",
        "/api/v1/fis/documentos/{documentoId:guid}",
        "/api/v1/fis/globales",
    ];

    private sealed record Registros(string Venta, string Comprobante, string Global);

    private static async Task<(string Venta, Guid Comprobante)> TimbradoAsync(MundoDeTimbrado m)
    {
        var venta = await m.VentaCobradaAsync();
        var id = Guid.CreateVersion7();
        var r = await m.FacturarAsync(venta, id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        await m.ProcesarAsync();
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        return (venta, id);
    }

    private static async Task<Registros> RegistrarAsync(MundoDeTimbrado m, string dia)
    {
        var (venta, comprobante) = await TimbradoAsync(m);

        // Una global registrada: se arma sobre otro timbrado, porque aquí solo se consulta (su emisión la prueba FacturaGlobalPruebas).
        var (_, global) = await TimbradoAsync(m);
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET tipo = 'global', parte = 1, periodo_desde = '{dia}', periodo_hasta = '{dia}', periodicidad = 'diaria' WHERE id = UUID_TO_BIN('{global}')");
        return new Registros(venta, comprobante.ToString(), global.ToString());
    }

    private static async Task MoverAsync(EscenarioDeSesion e, Registros r, Guid empresa, Guid sucursal)
    {
        foreach (var comprobante in new[] { r.Comprobante, r.Global })
        {
            foreach (var (tabla, columna) in new[] { ("fis_comprobante", "id"), ("fis_comprobante_documento", "comprobante_id"), ("fis_comprobante_xml", "comprobante_id"), ("fis_cola", "comprobante_id") })
            {
                await e.EjecutarAsync(
                    $"SET foreign_key_checks = 0; UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE {columna} = UUID_TO_BIN('{comprobante}'); SET foreign_key_checks = 1");
            }
        }
    }

    private static string[] Detalles(Registros r) =>
        [$"/api/v1/fis/comprobantes/{r.Comprobante}", $"/api/v1/fis/comprobantes/{r.Comprobante}/xml", $"/api/v1/fis/comprobantes/{r.Comprobante}/pdf"];

    [Fact(Timeout = 300_000)]
    public async Task DEC_212_D_12_con_FIS_apagado_las_seis_lecturas_responden_con_su_permiso_sin_el_no_y_sin_datos_ajenos()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var lector = await EscenarioFiscal.UsuarioAsync(e, "lector", "fis.comprobante.consultar", "fis.global.emitir");
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var propios = await RegistrarAsync(m, "2026-11-01");
        var deOtraSucursal = await RegistrarAsync(m, "2026-11-02");
        var deOtraEmpresa = await RegistrarAsync(m, "2026-11-03");
        await MoverAsync(e, deOtraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await MoverAsync(e, deOtraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);

        // Apagado de verdad (H4), por la API.
        await ModulosApagados.DeshabilitarAsync(e, "fis");
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'fis' AND habilitado = 0"));

        var documento = $"/api/v1/fis/documentos/{propios.Venta}";
        await ExigirLecturasAsync(e, ["/api/v1/fis/comprobantes", .. Detalles(propios), documento, "/api/v1/fis/globales"], lector, sinPermisos);

        var ajenos = new[] { deOtraSucursal, deOtraEmpresa };
        await ExigirListaAsync(e, "/api/v1/fis/comprobantes", lector, propios.Comprobante, [.. ajenos.SelectMany(a => new[] { a.Comprobante, a.Global })]);
        await ExigirListaAsync(e, "/api/v1/fis/globales", lector, propios.Global, [.. ajenos.Select(a => a.Global)]);
        await ExigirListaAsync(e, documento, lector, propios.Comprobante, [.. ajenos.Select(a => a.Comprobante)]);
        foreach (var ajeno in ajenos)
        {
            await ExigirNoExisteAsync(e, lector, Detalles(ajeno));

            // El estado fiscal de una venta no dice nada del comprobante ajeno: responde sin amparo.
            var estado = await e.ObtenerAsync($"/api/v1/fis/documentos/{ajeno.Venta}", lector);
            Assert.True(estado.Estado == HttpStatusCode.OK && !estado.Cuerpo.GetProperty("amparado").GetBoolean(), estado.Texto);
            Assert.DoesNotContain(ajeno.Comprobante, estado.Texto, StringComparison.OrdinalIgnoreCase);
        }

        // Todo lo demás de FIS (escrituras, cola, preparación y configuración) sigue negado, aunque comparta permiso con una lectura (H1).
        Assert.Equal(34, await ModulosApagados.ExigirRutasNegadasAsync(e, lector, "fis"));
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
    public async Task DEC_212_las_rutas_marcadas_de_FIS_son_exactamente_las_seis_aprobadas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => "/" + r.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/api/v1/fis/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Aprobadas.Order(StringComparer.Ordinal), marcadas);
    }
}
