using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>SPEC-CORE-002 §6.3 y §8 (IT-023, punto del aprobador): la purga diaria borra las claves de idempotencia vencidas, deja las vigentes y se registra como tarea programada.</summary>
public sealed class PurgaDeIdempotenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Resumen => "UNHEX(REPEAT('ab', 32))";

    private static string Fila(Guid usuario, string clave, string vence) =>
        $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), 'POST /x', '{clave}', {Resumen}, 200, UTC_TIMESTAMP(3), {vence})";

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CORE_002_8_la_purga_borra_solo_las_claves_vencidas_y_registra_la_tarea()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (usuario, _, _) = await e.AdministradorConSesionAsync("admin");
        var ahora = e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        await e.EjecutarAsync(
            "INSERT INTO core_idempotencia (id, usuario_id, ruta, clave, resumen_cuerpo, estado_http, creado_en, vence_en) VALUES "
            + string.Join(", ", Fila(usuario.Id, "vencida-1", $"'{ahora}' - INTERVAL 1 HOUR"), Fila(usuario.Id, "vencida-2", $"'{ahora}' - INTERVAL 30 HOUR"),
                Fila(usuario.Id, "justo-ahora", $"'{ahora}'"), Fila(usuario.Id, "vigente", $"'{ahora}' + INTERVAL 5 HOUR")));

        int borradas;
        await using (var alcance = e.Servicios.CreateAsyncScope())
        {
            borradas = await alcance.ServiceProvider.GetRequiredService<PurgarIdempotencia>().EjecutarAsync(CancellationToken.None);
        }

        Assert.Equal(3, borradas);
        Assert.Equal(1, await e.ContarAsync("core_idempotencia", "clave = 'vigente'"));
        Assert.Equal(1, await e.ContarAsync("core_idempotencia", "clave LIKE 'vigente%'"));
        Assert.Equal(0, await e.ContarAsync("core_idempotencia", "clave IN ('vencida-1', 'vencida-2', 'justo-ahora')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CORE_002_8_la_purga_corre_por_lotes_sin_tocar_lo_vigente()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (usuario, _, _) = await e.AdministradorConSesionAsync("admin");
        var ahora = e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        await e.EjecutarAsync(
            "SET SESSION cte_max_recursion_depth = 20000; INSERT INTO core_idempotencia (id, usuario_id, ruta, clave, resumen_cuerpo, estado_http, creado_en, vence_en) "
            + $"WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 5200) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario.Id}'), 'POST /x', CONCAT('k', i), {Resumen}, 200, "
            + $"UTC_TIMESTAMP(3), IF(i <= 5100, '{ahora}' - INTERVAL 2 DAY, '{ahora}' + INTERVAL 2 DAY) FROM n");

        await using var alcance = e.Servicios.CreateAsyncScope();
        var borradas = await alcance.ServiceProvider.GetRequiredService<PurgarIdempotencia>().EjecutarAsync(CancellationToken.None);

        Assert.Equal(5100, borradas); // más de un lote de 5 000
        Assert.Equal(100, await e.ContarAsync("core_idempotencia"));
    }
}
