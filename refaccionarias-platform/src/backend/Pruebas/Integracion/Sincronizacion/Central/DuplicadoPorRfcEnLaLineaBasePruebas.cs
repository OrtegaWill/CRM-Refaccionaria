using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-834 (DEC-305 P8; SPEC-SYN-002 §9.1; ter/0005): la llave única del RFC cuenta solo a los no marcados; el central acepta al segundo con la marca y la captura local sigue bloqueada.
/// Literales propios (L4). Datos 100 % ficticios.
/// </summary>
public sealed class DuplicadoPorRfcEnLaLineaBasePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Empresa = "00000000-0000-7000-8000-000834000001";
    private const string Organizacion = "00000000-0000-7000-8000-000834000002";
    private const string C = "'2026-03-10 18:00:00.000'";

    private static string G(int n) => $"UUID_TO_BIN('00000000-0000-7000-8000-000834{n:x6}')";

    private static string Tercero(int n, string rfc, string marca) =>
        "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, identificador_fiscal, identificador_fiscal_clave, posible_duplicado, nombre_busqueda, creado_en, version) VALUES "
        + $"({G(n)}, UUID_TO_BIN('{Empresa}'), 'moral', 'Ficticio {n}', '{rfc}', '{rfc}', {marca}, 'ficticio {n}', {C}, 1)";

    private async Task<EscenarioCore> BaseAsync()
    {
        var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await Sql(e,
            $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES (UUID_TO_BIN('{Organizacion}'), 'Org Ficticia', 1, {C})",
            "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{Organizacion}'), 'Empresa Ficticia 834', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, {C})");
        return e;
    }

    private static async Task Sql(EscenarioCore e, params string[] sentencias)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var sql in sentencias)
        {
            _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_TER_001_la_llave_del_rfc_bloquea_dos_no_marcados_pero_acepta_al_marcado()
    {
        using var e = await BaseAsync();
        await Sql(e, Tercero(1, "TFI010101AB7", "0"));

        // La captura local (sin marca) con el RFC repetido sigue rechazada por la llave única.
        var rechazo = await Assert.ThrowsAsync<MySqlException>(() => Sql(e, Tercero(2, "TFI010101AB7", "0")));
        Assert.Equal(MySqlErrorCode.DuplicateKeyEntry, rechazo.ErrorCode);

        // El central acepta al segundo con la marca; un tercero fusionado o marcado no ocupa la clave.
        await Sql(e, Tercero(3, "TFI010101AB7", "1"), Tercero(4, "TFI010101AB7", "1"));
        Assert.Equal(3L, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM ter_tercero WHERE identificador_fiscal_clave = 'TFI010101AB7'"));
        Assert.Equal(1L, await e.ConsultarEscalarAsync<long>("SELECT COUNT(clave_fiscal_unica) FROM ter_tercero"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_TER_001_un_estado_fusionado_no_existe_todavia_y_el_valor_de_la_marca_se_valida()
    {
        using var e = await BaseAsync();
        await Sql(e, Tercero(1, "TFI010101AB7", "0"));
        _ = await Assert.ThrowsAsync<MySqlException>(() => Sql(e, "UPDATE ter_tercero SET estado = 'fusionado'"));
        _ = await Assert.ThrowsAsync<MySqlException>(() => Sql(e, "UPDATE ter_tercero SET posible_duplicado = 2"));
    }
}
