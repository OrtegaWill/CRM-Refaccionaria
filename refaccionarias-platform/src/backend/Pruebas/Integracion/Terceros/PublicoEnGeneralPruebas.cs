using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-157, hallazgo 4 de la auditoría de núcleo (BR-TER-005, BR-CORE-007, regla dura 11): el «público en general» que nace en la primera
/// consulta lleva origen, bitácora y evento en la misma transacción, y solo una vez. Los literales son de la prueba.
/// </summary>
public sealed class PublicoEnGeneralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_007_el_publico_en_general_nace_con_origen_bitacora_y_un_solo_evento_aunque_lo_pidan_a_la_vez()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");

        var listas = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => e.ObtenerAsync("/api/v1/ter/terceros", admin))));
        _ = await e.ObtenerAsync("/api/v1/ter/terceros", admin);

        Assert.All(listas, r => Assert.Equal(HttpStatusCode.OK, r.Estado));
        const string Publico = "(SELECT id FROM ter_tercero WHERE es_publico_general = 1)";
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM ter_tercero WHERE es_publico_general = 1"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>(
            "SELECT COUNT(*) FROM ter_tercero t JOIN core_usuario u ON u.id = t.creado_por WHERE t.es_publico_general = 1 AND u.nombre_acceso = 'admin' AND t.dispositivo_id IS NOT NULL"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ter_tercero_rol WHERE tercero_id = {Publico} AND creado_por IS NOT NULL AND dispositivo_id IS NOT NULL"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'ter_tercero' AND accion = 'alta' AND entidad_id = {Publico} AND usuario_id IS NOT NULL AND sucursal_id IS NOT NULL"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>(
            $"SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'ter.tercero.creado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.terceroId')) = BIN_TO_UUID({Publico}) AND JSON_EXTRACT(cuerpo, '$.nombre') = 'Público en general'"));
    }
}
