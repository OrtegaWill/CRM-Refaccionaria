using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Reportes.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-204, hallazgos H1 y H3 de la auditoría de consultas (SPEC-REP-001 §6.1 punto 3): con varias sucursales el costo exige <c>cat.costo.consultar</c> en todas las cubiertas, en pantalla, al generar y al
/// descargar; y una exportación pedida con costo no lo lleva si el permiso se perdió antes de generarla. Sobre <see cref="ConjuntoDeMargenes"/> con la venta bajo margen S3 en la sucursal dos.
/// A mano: sucursal uno, costo 119.97 y margen 180.03; toda la empresa, costo 210.47 y margen 289.53.
/// </summary>
public sealed class ReportesCostoPorSucursalPruebas(MySqlDesechable mysql) : PruebaDeExportacion(mysql, "3600")
{
    private const string Corto = "desde=2026-11-29&hasta=2026-12-01";
    private const string Largo = "desde=2026-06-01&hasta=2026-12-01";   // pasa de rep.periodo_maximo_dias: va a segundo plano
    private const string Persona = "con-margen";
    private static readonly string[] CostosDeLaEmpresa = ["210.47", "289.53", "57.91", "119.97", "180.03", "109.5"];

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_IT204_H1_con_alcance_de_empresa_el_costo_exige_el_permiso_en_todas_las_sucursales_cubiertas()
    {
        var c = await CrearAsync();
        using var escenario = c.E;
        await DarEnLaOtraAsync(c, "sin-costo");   // el reporte en las dos sucursales; el costo solo en la de la sesión

        var empresa = await c.ConsultarAsync("margenes", c.Margen, "&alcance=empresa&tamano=200");
        Assert.True(empresa.Estado == HttpStatusCode.OK, empresa.Texto);
        Assert.Equal(550.00m, empresa.Cuerpo.GetProperty("totales").GetProperty("ventaSinImpuesto").GetDecimal());   // cubre las dos sucursales
        AssertSinCosto(empresa.Cuerpo);
        var ordenada = await c.ConsultarAsync("margenes", c.Margen, "&alcance=empresa&orden=-margen");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ordenada.Estado);

        var hoja = await ArchivoEnLineaAsync(c, "&alcance=empresa");
        AssertTextoSinCosto(hoja);

        // La sucursal de la sesión, sola, sigue mostrando el costo.
        var sucursal = await c.ConsultarAsync("margenes", c.Margen);
        Assert.Equal(119.97m, sucursal.Cuerpo.GetProperty("totales").GetProperty("costo").GetDecimal());

        // Control: con el permiso en las dos, la empresa muestra el costo.
        await QuitarEnLaOtraAsync(c);
        await DarEnLaOtraAsync(c, Persona);
        var completa = await c.ConsultarAsync("margenes", c.Margen, "&alcance=empresa");
        Assert.Equal(210.47m, completa.Cuerpo.GetProperty("totales").GetProperty("costo").GetDecimal());
        Assert.Contains("210.47", ArchivosDeReporte.TodoElTexto(await ArchivoEnLineaAsync(c, "&alcance=empresa")), StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_IT204_H1_la_generacion_en_segundo_plano_y_la_descarga_de_empresa_miran_el_costo_en_cada_sucursal()
    {
        var c = await CrearAsync();
        using var escenario = c.E;
        await DarEnLaOtraAsync(c, Persona);   // al pedir: costo en las dos

        var antes = await EncolarAsync(c, "&alcance=empresa");
        Assert.True(await ProcesarAsync(c));
        Assert.Equal(1, await ConCostoAsync(c, antes));
        var (r, bytes) = await DescargarAsync(c, antes);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Contains("210.47", ArchivosDeReporte.TodoElTexto(bytes), StringComparison.Ordinal);

        var pendiente = await EncolarAsync(c, "&alcance=empresa&agrupar=marca");
        Assert.Equal(1, await ConCostoAsync(c, pendiente));
        await QuitarEnLaOtraAsync(c);
        await DarEnLaOtraAsync(c, "sin-costo");   // conserva el reporte en la sucursal dos, no el costo

        // Descargar el archivo ya generado con costo: 403.
        var negada = await DescargarAsync(c, antes);
        Assert.Equal(HttpStatusCode.Forbidden, negada.R.Estado);
        Assert.Equal("core.permiso.denegado", negada.R.Codigo);

        // La que estaba pendiente se genera sin costo, lo anota y se puede descargar.
        Assert.True(await ProcesarAsync(c));
        Assert.Equal(0, await ConCostoAsync(c, pendiente));
        var (d, hoja) = await DescargarAsync(c, pendiente);
        Assert.True(d.Estado == HttpStatusCode.OK, d.Texto);
        AssertTextoSinCosto(hoja);

        // Pedida ya sin el costo en una sucursal, se anota sin costo desde el principio.
        var despues = await EncolarAsync(c, "&alcance=empresa&agrupar=categoria");
        Assert.Equal(0, await ConCostoAsync(c, despues));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_IT204_H3_el_costo_perdido_despues_de_pedir_no_se_genera_y_un_orden_por_costo_falla_sin_archivo()
    {
        var c = await CrearAsync();
        using var escenario = c.E;
        var simple = await EncolarAsync(c, string.Empty);
        var porMargen = await EncolarAsync(c, "&orden=-margen");
        Assert.Equal(1, await ConCostoAsync(c, simple));
        await c.E.EjecutarAsync(
            "DELETE rp FROM core_rol_permiso rp JOIN core_permiso p ON p.id = rp.permiso_id JOIN core_asignacion_rol a ON a.rol_id = rp.rol_id JOIN core_usuario u ON u.id = a.usuario_id "
            + $"WHERE u.nombre_acceso = '{Persona}' AND p.codigo = 'cat.costo.consultar'");

        Assert.True(await ProcesarAsync(c));
        Assert.True(await ProcesarAsync(c));

        Assert.Equal(0, await ConCostoAsync(c, simple));
        var (r, hoja) = await DescargarAsync(c, simple);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        AssertTextoSinCosto(hoja);

        var estado = await c.E.ObtenerAsync($"/api/v1/rep/exportaciones/{porMargen}", c.Margen);
        Assert.True(estado.Cuerpo.GetProperty("estado").GetString() == "fallida", estado.Texto);
        Assert.Equal("rep.exportacion.permiso_perdido", estado.Cuerpo.GetProperty("error").GetProperty("codigo").GetString());
        Assert.Equal(0, await c.E.ContarAsync("rep_exportacion", $"id = UUID_TO_BIN('{porMargen}') AND archivo_id IS NOT NULL"));
    }

    private async Task<ConjuntoDeMargenes> CrearAsync()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var destino = $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')";
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        await c.E.EjecutarAsync($"UPDATE ven_documento SET {destino} WHERE id = UUID_TO_BIN('{c.S3}')");
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 1");
        // El conjunto asigna el rol a toda la empresa; aquí la persona queda solo en la sucursal de la sesión y cada prueba decide qué tiene en la dos.
        await c.E.EjecutarAsync(
            $"UPDATE core_asignacion_rol SET tipo_alcance = 'sucursal', alcance_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') "
            + $"WHERE usuario_id = (SELECT id FROM core_usuario WHERE nombre_acceso = '{Persona}')");
        return c;
    }

    /// <summary>Asigna a la persona de las pruebas, en la sucursal dos, el rol de <paramref name="duenoDelRol"/>.</summary>
    private static Task DarEnLaOtraAsync(ConjuntoDeMargenes c, string duenoDelRol) =>
        c.E.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), (SELECT id FROM core_usuario WHERE nombre_acceso = '{Persona}'), a.rol_id, 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), UTC_TIMESTAMP(3) "
            + $"FROM core_asignacion_rol a JOIN core_usuario u ON u.id = a.usuario_id WHERE u.nombre_acceso = '{duenoDelRol}' LIMIT 1");

    private static Task QuitarEnLaOtraAsync(ConjuntoDeMargenes c) =>
        c.E.EjecutarAsync(
            "DELETE a FROM core_asignacion_rol a JOIN core_usuario u ON u.id = a.usuario_id "
            + $"WHERE u.nombre_acceso = '{Persona}' AND a.alcance_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')");

    private static void AssertSinCosto(JsonElement cuerpo)
    {
        var claves = cuerpo.GetProperty("columnas").EnumerateArray().Select(x => x.GetProperty("clave").GetString()!)
            .Concat(cuerpo.GetProperty("totales").EnumerateObject().Select(p => p.Name))
            .Concat(cuerpo.GetProperty("datos").EnumerateArray().SelectMany(f => f.EnumerateObject().Select(p => p.Name))).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("ventaSinImpuesto", claves);
        Assert.DoesNotContain("costo", claves);
        Assert.DoesNotContain("margen", claves);
        Assert.DoesNotContain("margenPorcentaje", claves);
    }

    private static void AssertTextoSinCosto(byte[] xlsx)
    {
        var texto = ArchivosDeReporte.TodoElTexto(xlsx);
        Assert.DoesNotContain("Costo", texto, StringComparison.Ordinal);
        Assert.All(CostosDeLaEmpresa, v => Assert.DoesNotContain(v, texto, StringComparison.Ordinal));
    }

    private static async Task<byte[]> ArchivoEnLineaAsync(ConjuntoDeMargenes c, string extra)
    {
        var r = await c.E.ObtenerAsync($"/api/v1/rep/margenes?{Corto}&formato=xlsx{extra}", c.Margen);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return await r.Original.Content.ReadAsByteArrayAsync();
    }

    private static async Task<Guid> EncolarAsync(ConjuntoDeMargenes c, string extra)
    {
        var r = await c.E.ObtenerAsync($"/api/v1/rep/margenes?{Largo}&formato=xlsx{extra}", c.Margen);
        Assert.True(r.Estado == HttpStatusCode.Accepted, r.Texto);
        return Guid.Parse(r.Cuerpo.GetProperty("exportacionId").GetString()!);
    }

    private static Task<bool> ProcesarAsync(ConjuntoDeMargenes c) => c.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None));

    private static Task<long> ConCostoAsync(ConjuntoDeMargenes c, Guid id) => c.E.ConsultarEscalarAsync<long>($"SELECT con_costo FROM rep_exportacion WHERE id = UUID_TO_BIN('{id}')");

    private static async Task<(RespuestaHttp R, byte[] Bytes)> DescargarAsync(ConjuntoDeMargenes c, Guid id)
    {
        var r = await c.E.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", c.Margen);
        return (r, await r.Original.Content.ReadAsByteArrayAsync());
    }
}
