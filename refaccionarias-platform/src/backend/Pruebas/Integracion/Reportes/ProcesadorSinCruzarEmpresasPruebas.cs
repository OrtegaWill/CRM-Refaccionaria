using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Reportes.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-971 (O2 de IT-967; SPEC-REP-001 §6.1 punto 4, BR-CORE-001): el procesador de exportaciones barre las pendientes y las vencidas de <b>todas</b> las empresas por diseño (no hay sesión), pero
/// toda escritura filtra por la empresa de la fila que toma. Con dos empresas y una exportación pendiente en cada una, tras correr el procesador cada archivo queda en su empresa y su sucursal, dice
/// quién lo pidió, no se abre desde la otra empresa, la bitácora lleva la empresa de cada una y la caducidad de una no toca a la otra. Las filas se siembran a mano con datos ficticios (la sesión de
/// la empresa dos no puede iniciar en este escenario); el servicio de fondo no interfiere (3600 s entre revisiones).
/// </summary>
public sealed class ProcesadorSinCruzarEmpresasPruebas(MySqlDesechable mysql) : PruebaDeExportacion(mysql, "3600")
{
    private const string Permiso = "rep.ventas.consultar";

    private sealed record Mundo(EscenarioDeSesion E, Guid UsuarioA, Guid UsuarioB, Guid ExportacionA, Guid ExportacionB);

    private async Task<Mundo> MundoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var a = await e.CrearUsuarioConRolAsync("pide-a", [Permiso]);
        var b = await e.CrearUsuarioConRolAsync("pide-b", [Permiso], empresaDelRol: EscenarioDeSesion.OtraEmpresaId);
        var idA = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, a.Usuario.Id, "2026-11-30 10:00:00");
        var idB = await SembrarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, b.Usuario.Id, "2026-11-30 10:05:00");
        return new Mundo(e, a.Usuario.Id, b.Usuario.Id, idA, idB);
    }

    private static async Task<Guid> SembrarAsync(EscenarioDeSesion e, Guid empresa, Guid sucursal, Guid solicito, string solicitado)
    {
        var id = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO rep_exportacion (id, empresa_id, sucursal_id, reporte, filtros, formato, alcance, huella, estado, solicito_id, solicitado_en, con_costo, permisos, horas_de_vida, intentos, creado_en) VALUES "
            + $"(UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), 'ventas', '{{\"desde\":\"2026-11-01\",\"hasta\":\"2026-11-30\"}}', 'xlsx', 'sucursal', "
            + $"UNHEX(SHA2(UUID(), 256)), 'pendiente', UUID_TO_BIN('{solicito}'), '{solicitado}', 0, '[\"{Permiso}\"]', 24, 0, '{solicitado}')");
        return id;
    }

    private static async Task ProcesarTodoAsync(EscenarioDeSesion e)
    {
        for (var i = 0; i < 10; i++)
        {
            if (!await e.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None)))
            {
                return;
            }
        }

        Assert.Fail("La cola de exportaciones no se vació.");
    }

    private static Task<string> TextoAsync(EscenarioDeSesion e, string sql) => e.ConsultarEscalarAsync<string>(sql);

    private static async Task<Guid> ArchivoDeAsync(EscenarioDeSesion e, Guid exportacion) =>
        Guid.Parse(await TextoAsync(e, $"SELECT BIN_TO_UUID(archivo_id) FROM rep_exportacion WHERE id = UUID_TO_BIN('{exportacion}')"));

    /// <summary>El contenido del archivo visto desde una empresa; nulo si esa empresa no lo puede abrir.</summary>
    private static async Task<byte[]?> AbrirAsync(EscenarioDeSesion e, Guid empresa, Guid archivo) =>
        await e.EnOperacionAsync(async s =>
        {
            await using var flujo = await s.GetRequiredService<IArchivosGenerados>().AbrirAsync(empresa, archivo, CancellationToken.None);
            if (flujo is null)
            {
                return null;
            }

            using var memoria = new MemoryStream();
            await flujo.CopyToAsync(memoria);
            return memoria.ToArray();
        });

    private static Task<string> EstadoAsync(EscenarioDeSesion e, Guid exportacion) => TextoAsync(e, $"SELECT estado FROM rep_exportacion WHERE id = UUID_TO_BIN('{exportacion}')");

    private static Task<long> BitacoraAsync(EscenarioDeSesion e, Guid exportacion, string accion, Guid empresa, Guid sucursal, Guid usuario) =>
        e.ConsultarEscalarAsync<long>(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'rep_exportacion' AND entidad_id = UUID_TO_BIN('{exportacion}') AND accion = '{accion}' "
            + $"AND empresa_id = UUID_TO_BIN('{empresa}') AND sucursal_id = UUID_TO_BIN('{sucursal}') AND usuario_id = UUID_TO_BIN('{usuario}')");

    [Fact(Timeout = 300_000)]
    public async Task IT_971_el_barrido_global_deja_cada_archivo_en_su_empresa_con_su_sucursal_sus_permisos_y_su_solicitante()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var empresaA = EscenarioDeSesion.EmpresaId;
        var empresaB = EscenarioDeSesion.OtraEmpresaId;

        await ProcesarTodoAsync(w.E);

        Assert.Equal("lista", await EstadoAsync(w.E, w.ExportacionA));
        Assert.Equal("lista", await EstadoAsync(w.E, w.ExportacionB));
        var archivoA = await ArchivoDeAsync(w.E, w.ExportacionA);
        var archivoB = await ArchivoDeAsync(w.E, w.ExportacionB);
        Assert.NotEqual(archivoA, archivoB);

        // Cada archivo quedó guardado bajo la empresa y la sucursal de su exportación.
        Assert.Equal(empresaA.ToString(), await TextoAsync(w.E, $"SELECT BIN_TO_UUID(empresa_id) FROM core_archivo WHERE id = UUID_TO_BIN('{archivoA}')"));
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), await TextoAsync(w.E, $"SELECT BIN_TO_UUID(sucursal_id) FROM core_archivo WHERE id = UUID_TO_BIN('{archivoA}')"));
        Assert.Equal(empresaB.ToString(), await TextoAsync(w.E, $"SELECT BIN_TO_UUID(empresa_id) FROM core_archivo WHERE id = UUID_TO_BIN('{archivoB}')"));
        Assert.Equal(EscenarioDeSesion.SucursalDeOtraEmpresaId.ToString(), await TextoAsync(w.E, $"SELECT BIN_TO_UUID(sucursal_id) FROM core_archivo WHERE id = UUID_TO_BIN('{archivoB}')"));

        // Solo se abre desde su propia empresa, y dice quién lo pidió: nunca a la persona de la otra.
        Assert.Null(await AbrirAsync(w.E, empresaB, archivoA));
        Assert.Null(await AbrirAsync(w.E, empresaA, archivoB));
        var textoA = ArchivosDeReporte.TodoElTexto(await AbrirAsync(w.E, empresaA, archivoA) ?? throw new InvalidOperationException("El archivo de la empresa uno no abre."));
        var textoB = ArchivosDeReporte.TodoElTexto(await AbrirAsync(w.E, empresaB, archivoB) ?? throw new InvalidOperationException("El archivo de la empresa dos no abre."));
        Assert.Contains("Persona pide-a", textoA, StringComparison.Ordinal);
        Assert.DoesNotContain("pide-b", textoA, StringComparison.Ordinal);
        Assert.Contains("Persona pide-b", textoB, StringComparison.Ordinal);
        Assert.DoesNotContain("pide-a", textoB, StringComparison.Ordinal);

        // Alcance y permisos de cada una: su sucursal, y solo los que se fijaron al pedirla.
        Assert.Equal($"[\"{EscenarioDeSesion.SucursalId}\"]", await TextoAsync(w.E, $"SELECT CAST(sucursales_generadas AS CHAR) FROM rep_exportacion WHERE id = UUID_TO_BIN('{w.ExportacionA}')"));
        Assert.Equal($"[\"{EscenarioDeSesion.SucursalDeOtraEmpresaId}\"]", await TextoAsync(w.E, $"SELECT CAST(sucursales_generadas AS CHAR) FROM rep_exportacion WHERE id = UUID_TO_BIN('{w.ExportacionB}')"));
        Assert.Equal(0, await w.E.ContarAsync("rep_exportacion", "con_costo <> 0"));
        Assert.Equal(2, await w.E.ContarAsync("rep_exportacion", $"CAST(permisos AS CHAR) = '[\"{Permiso}\"]'"));

        // La bitácora de cada «generar» lleva la empresa, la sucursal y la persona de su exportación.
        Assert.Equal(1, await BitacoraAsync(w.E, w.ExportacionA, "generar", empresaA, EscenarioDeSesion.SucursalId, w.UsuarioA));
        Assert.Equal(1, await BitacoraAsync(w.E, w.ExportacionB, "generar", empresaB, EscenarioDeSesion.SucursalDeOtraEmpresaId, w.UsuarioB));
        Assert.Equal(2, await w.E.ContarAsync("core_bitacora", "entidad = 'rep_exportacion' AND accion = 'generar'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_971_la_caducidad_de_una_empresa_borra_su_archivo_y_no_toca_el_de_la_otra()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var empresaA = EscenarioDeSesion.EmpresaId;
        var empresaB = EscenarioDeSesion.OtraEmpresaId;
        await ProcesarTodoAsync(w.E);
        var archivoA = await ArchivoDeAsync(w.E, w.ExportacionA);
        var archivoB = await ArchivoDeAsync(w.E, w.ExportacionB);
        var venceB = await TextoAsync(w.E, $"SELECT CAST(vence_en AS CHAR) FROM rep_exportacion WHERE id = UUID_TO_BIN('{w.ExportacionB}')");
        var versionB = await w.E.ConsultarEscalarAsync<int>($"SELECT version FROM rep_exportacion WHERE id = UUID_TO_BIN('{w.ExportacionB}')");

        // Solo vence la de la empresa uno; la otra sigue vigente.
        await w.E.EjecutarAsync($"UPDATE rep_exportacion SET vence_en = '2026-11-30 11:00:00' WHERE id = UUID_TO_BIN('{w.ExportacionA}')");
        var caducadas = await w.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().CaducarVencidasAsync(CancellationToken.None));

        Assert.Equal(1, caducadas);
        Assert.Equal("caducada", await EstadoAsync(w.E, w.ExportacionA));
        Assert.Null(await AbrirAsync(w.E, empresaA, archivoA));
        Assert.Equal("lista", await EstadoAsync(w.E, w.ExportacionB));
        Assert.NotNull(await AbrirAsync(w.E, empresaB, archivoB));
        Assert.Equal(venceB, await TextoAsync(w.E, $"SELECT CAST(vence_en AS CHAR) FROM rep_exportacion WHERE id = UUID_TO_BIN('{w.ExportacionB}')"));
        Assert.Equal(versionB, await w.E.ConsultarEscalarAsync<int>($"SELECT version FROM rep_exportacion WHERE id = UUID_TO_BIN('{w.ExportacionB}')"));

        // La bitácora de la caducidad es solo de la exportación que venció.
        Assert.Equal(1, await w.E.ContarAsync("core_bitacora", $"entidad = 'rep_exportacion' AND accion = 'caducar' AND entidad_id = UUID_TO_BIN('{w.ExportacionA}')"));
        Assert.Equal(1, await w.E.ContarAsync("core_bitacora", "entidad = 'rep_exportacion' AND accion = 'caducar'"));

        // Repetir el barrido no cambia nada, y al vencer también la otra, cada una caduca con lo suyo.
        Assert.Equal(0, await w.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().CaducarVencidasAsync(CancellationToken.None)));
        await w.E.EjecutarAsync($"UPDATE rep_exportacion SET vence_en = '2026-11-30 11:30:00' WHERE id = UUID_TO_BIN('{w.ExportacionB}')");
        Assert.Equal(1, await w.E.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().CaducarVencidasAsync(CancellationToken.None)));
        Assert.Equal("caducada", await EstadoAsync(w.E, w.ExportacionB));
        Assert.Null(await AbrirAsync(w.E, empresaB, archivoB));
        Assert.Equal(1, await w.E.ContarAsync("core_bitacora", $"entidad = 'rep_exportacion' AND accion = 'caducar' AND entidad_id = UUID_TO_BIN('{w.ExportacionB}')"));
    }
}
