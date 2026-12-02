using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>El nombre de una PC es único solo entre las no revocadas de la sucursal (DEC-112, punto 2; syn/0003; IT-026, criterio 4). Datos ficticios.</summary>
public sealed class NombreDePcPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    [Fact(Timeout = 120_000)]
    public async Task AC_IT026_4_el_nombre_de_una_PC_revocada_se_puede_reutilizar_pero_el_de_una_vigente_no()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        var primera = await e.RegistrarAsync(token, "Caja 1");
        Assert.Equal(HttpStatusCode.Created, primera.Estado);

        var repetida = await e.RegistrarAsync(token, "Caja 1");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.Estado);
        Assert.Equal("syn.dispositivo.nombre_repetido", repetida.Codigo);

        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{EscenarioSincronizacion.RutaDe(primera.Propiedad("id")!)}/revocar", token, new { })).Estado);
        var reutilizada = await e.RegistrarAsync(token, "Caja 1");
        Assert.Equal(HttpStatusCode.Created, reutilizada.Estado);

        // Ya hay una vigente con ese nombre; otra revocada no la hace repetible.
        var otraVez = await e.RegistrarAsync(token, "Caja 1");
        Assert.Equal("syn.dispositivo.nombre_repetido", otraVez.Codigo);
        Assert.Equal(2, await e.ContarAsync("syn_dispositivo", "nombre = 'Caja 1'"));
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", "nombre = 'Caja 1' AND estado <> 'revocada'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT026_4_dos_altas_a_la_vez_con_el_mismo_nombre_dejan_una_sola()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();

        for (var ronda = 0; ronda < 5; ronda++)
        {
            var nombre = "Concurrente " + ronda;
            var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => e.RegistrarAsync(token, nombre))));

            Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
            Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r =>
            {
                Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
                Assert.Equal("syn.dispositivo.nombre_repetido", r.Codigo);
            });
            Assert.Equal(1, await e.ContarAsync("syn_dispositivo", $"nombre = '{nombre}'"));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT026_4_la_base_rechaza_un_segundo_nombre_vigente_aunque_la_aplicacion_no_lo_compruebe()
    {
        using var e = await EscenarioAsync();
        var token = await e.AdministradorAsync();
        Assert.Equal(HttpStatusCode.Created, (await e.RegistrarAsync(token, "Directa")).Estado);
        var insertar = $"INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'Directa', 'caja', 'pendiente', UTC_TIMESTAMP(3))";

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => e.EjecutarAsync(insertar));

        Assert.Contains("uq_syn_dispositivo_sucursal_id_nombre_vigente", ex.ToString(), StringComparison.Ordinal);
    }
}
