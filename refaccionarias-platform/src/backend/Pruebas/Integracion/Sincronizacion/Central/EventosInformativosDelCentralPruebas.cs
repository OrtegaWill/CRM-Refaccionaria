using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Api;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-811 (DEC-299, P-13): los trece eventos <c>aut.*</c> y <c>rep.exportacion.*</c> que la sucursal publica son informativos en el central:
/// se descartan con motivo desde la cola de revisión y cualquier otro tipo sin aplicador sigue sin poder descartarse. Datos ficticios.
/// </summary>
public sealed class EventosInformativosDelCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Aut = "aut.aplicacion.registrada";
    private const string Ajeno = "pruebac.otro.sin_aplicador";

    private static readonly string[] Trece =
    [
        "aut.aplicacion.registrada", "aut.aplicacion.actualizada", "aut.aplicacion.revisada",
        "aut.referencia_cruzada.registrada", "aut.referencia_cruzada.actualizada",
        "aut.vinculo.registrado", "aut.vinculo.actualizado",
        "aut.numero_alterno.registrado", "aut.numero_alterno.actualizado",
        "aut.version.activada", "aut.unidad_vehiculo.actualizado",
        "rep.exportacion.solicitada", "rep.exportacion.terminada",
    ];

    private static EventoDePrueba Ev(string tipo, long op) => new(tipo, "{\"dato\":\"ficticio\"}", G(op, 0xa01));

    [Fact(Timeout = 120_000)]
    public async Task IT811_1_un_evento_aut_sin_aplicador_se_descarta_con_motivo_y_bitacora()
    {
        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        await EnviarAsync(c, token, S1, 1, [Ev(Aut, 1)]);
        _ = await c.AplicarAsync(S1);
        Assert.Equal("enRevision/sinAplicador", await RevisionAsync(c, 1));
        var revision = await IdDeRevisionAsync(c, 1);

        var r = await c.ResolverAsync(revision, "descartar", Nota);

        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        Assert.Equal(("cerrada", "descartada", Nota), (r.Valor.Estado, r.Valor.Resolucion, r.Valor.Nota));
        Assert.Equal("descartado", await EstadoDeEventoAsync(c, S1, 1));
        Assert.Equal(1, await NumeroAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision' AND entidad_id = UUID_TO_BIN('{revision}') AND accion = 'descartar' "
            + $"AND usuario_id = UUID_TO_BIN('{EscenarioCentral.AdministradorId}') AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.nota')) = '{Nota}'"));
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM prueba_aplicacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT811_2_un_evento_rep_exportacion_terminada_se_descarta_igual()
    {
        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        await EnviarAsync(c, token, S1, 1, [Ev("rep.exportacion.terminada", 1), Ev("rep.exportacion.solicitada", 2)]);
        _ = await c.AplicarAsync(S1);

        foreach (var (op, secuencia) in new[] { (1L, 1L), (2L, 2L) })
        {
            var r = await c.ResolverAsync(await IdDeRevisionAsync(c, op), "descartar", Nota);
            Assert.True(r.EsCorrecto, r.Error?.Codigo);
            Assert.Equal("descartado", await EstadoDeEventoAsync(c, S1, secuencia));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task IT811_3_otro_tipo_sin_aplicador_sigue_rechazando_el_descarte_con_no_descartable()
    {
        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        string[] fuera = ["aut.aplicacion.otra", "rep.exportacion.otra", Ajeno];
        await EnviarAsync(c, token, S1, 1, [.. fuera.Select((t, i) => Ev(t, i + 1))]);
        _ = await c.AplicarAsync(S1);

        for (var i = 1; i <= fuera.Length; i++)
        {
            var r = await c.ResolverAsync(await IdDeRevisionAsync(c, i), "descartar", Nota);
            Assert.Equal("syn.revision.no_descartable", r.Error!.Codigo);
            Assert.Equal("enRevision", await EstadoDeEventoAsync(c, S1, i));
            Assert.StartsWith("enRevision/", await RevisionAsync(c, i));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task IT811_4_una_operacion_con_un_evento_informativo_y_otro_que_no_lo_es_no_se_descarta()
    {
        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        await EnviarAsync(c, token, S1, 1, [Ev(Aut, 1), Ev(Ajeno, 1)]);
        _ = await c.AplicarAsync(S1);

        var r = await c.ResolverAsync(await IdDeRevisionAsync(c, 1), "descartar", Nota);

        Assert.Equal("syn.revision.no_descartable", r.Error!.Codigo);
        Assert.Equal("enRevision", await EstadoDeEventoAsync(c, S1, 1));
        Assert.Equal("enRevision", await EstadoDeEventoAsync(c, S1, 2));
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT811_5_la_peticion_no_puede_ampliar_la_lista()
    {
        // La petición solo lleva resolución y nota: sus campos extra no se leen (el caso de uso no recibe tipos).
        var peticion = typeof(SincronizacionModulo).Assembly.GetType("Plataforma.Sincronizacion.Api.PeticionDeResolucion", throwOnError: true)!;
        Assert.Equal(["Nota", "Resolucion"], peticion.GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal));

        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        await using (var alcance = c.Servicios.CreateAsyncScope())
        {
            var lista = alcance.ServiceProvider.GetRequiredService<IOptions<OpcionesDeAplicacion>>().Value.TiposInformativos;
            Assert.Equal(Trece.Order(StringComparer.Ordinal), lista.Order(StringComparer.Ordinal));
        }

        await EnviarAsync(c, token, S1, 1, [Ev("aut.aplicacion.otra", 1)]);
        _ = await c.AplicarAsync(S1);
        Assert.Equal("syn.revision.no_descartable", (await c.ResolverAsync(await IdDeRevisionAsync(c, 1), "descartar", Nota)).Error!.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT811_6_un_tipo_en_mayusculas_no_se_trata_como_informativo()
    {
        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        await EnviarAsync(c, token, S1, 1, [Ev("AUT.APLICACION.REGISTRADA", 1)]);
        _ = await c.AplicarAsync(S1);

        var r = await c.ResolverAsync(await IdDeRevisionAsync(c, 1), "descartar", Nota);

        Assert.Equal("syn.revision.no_descartable", r.Error!.Codigo);
        Assert.Equal("enRevision", await EstadoDeEventoAsync(c, S1, 1));
    }
}
