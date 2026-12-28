using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-1079: la búsqueda <c>q</c> de terceros (SPEC-TER-001 §5.1) da los mismos resultados con la subconsulta de teléfonos que con la anterior,
/// no cruza empresas, y los duplicados por nombre (§6.1 y §14.9) no pierden candidatos por un tope.
/// </summary>
public sealed class BusquedaDeTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ter/terceros";
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };
    private static readonly string Empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
    private static readonly string Ajena = $"UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')";

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TER_001_5_1_q_busca_en_nombre_comercial_fiscal_y_telefonos_sin_contactos_inactivos_ni_de_otra_empresa()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var porNombre = await CrearAsync(new { tipoPersona = "moral", nombre = "Ñandú Ficticio QUERIDO", confirmaDistinto = true });
        var porComercial = await CrearAsync(new { tipoPersona = "moral", nombre = "Razón Uno", nombreComercial = "La Comercial Buscada", confirmaDistinto = true });
        var porFiscal = await CrearAsync(new { tipoPersona = "moral", nombre = "Razón Dos", identificadorFiscal = "BUS010101AA1", confirmaDistinto = true });
        var porTelefono = await CrearAsync(new { tipoPersona = "moral", nombre = "Razón Tres", confirmaDistinto = true });
        var porAlterno = await CrearAsync(new { tipoPersona = "moral", nombre = "Razón Cuatro", confirmaDistinto = true });
        var inactivo = await CrearAsync(new { tipoPersona = "moral", nombre = "Razón Cinco", confirmaDistinto = true });
        var conPorcentaje = await CrearAsync(new { tipoPersona = "moral", nombre = "Oferta 10% Ficticia", confirmaDistinto = true });
        await ContactoAsync(porTelefono, new { nombre = "Uno", telefono = "7110000001" });
        await ContactoAsync(porTelefono, new { nombre = "Dos", telefono = "7110000001", telefonoAlterno = "7110000001" });
        await ContactoAsync(porAlterno, new { nombre = "Tres", telefono = "7220000000", telefonoAlterno = "7330000003" });
        await ContactoAsync(inactivo, new { nombre = "Cuatro", telefono = "7440000004" });
        await e.EjecutarAsync($"UPDATE ter_contacto SET activo = 0 WHERE empresa_id = {Empresa} AND telefono = '7440000004'");

        // Otra empresa, con los mismos datos.
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_comercial, identificador_fiscal, identificador_fiscal_clave, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), {Ajena}, 'moral', 'Ñandú Ficticio QUERIDO', 'La Comercial Buscada', 'BUS010101AA1', 'BUS010101AA1', 'nandu ficticio querido', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, telefono, telefono_alterno, creado_en) "
            + $"VALUES (UUID_TO_BIN('{Guid.NewGuid()}'), {Ajena}, UUID_TO_BIN('{ajeno}'), 'Ajeno', '7110000001', '7330000003', UTC_TIMESTAMP(3))");

        await EsperarAsync("nandu%20ficticio", porNombre);
        await EsperarAsync("comercial%20buscada", porComercial);
        await EsperarAsync("bus010101", porFiscal);
        await EsperarAsync("7110000001", porTelefono); // dos contactos coinciden: sale una vez y total cuenta uno
        await EsperarAsync("7330000003", porAlterno);
        await EsperarAsync("330000003", porAlterno);
        await EsperarAsync("7440000004");
        await EsperarAsync("%25", conPorcentaje);

        async Task<string> CrearAsync(object cuerpo)
        {
            var creado = await e.PublicarAsync(Ruta, admin, cuerpo);
            Assert.True(creado.Estado == HttpStatusCode.Created, creado.Texto);
            return creado.Propiedad("id")!;
        }

        async Task ContactoAsync(string tercero, object cuerpo)
        {
            var creado = await e.PublicarAsync($"{Ruta}/{tercero}/contactos", admin, cuerpo);
            Assert.True(creado.Estado == HttpStatusCode.Created, creado.Texto);
        }

        async Task EsperarAsync(string q, params string[] ids)
        {
            var respuesta = await e.ObtenerAsync($"{Ruta}?q={q}", admin);
            Assert.True(respuesta.Estado == HttpStatusCode.OK, respuesta.Texto);
            Assert.Equal(ids.Length, respuesta.Cuerpo.GetProperty("total").GetInt32());
            Assert.Equal(ids, respuesta.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString()!));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_TER_001_14_9_los_duplicados_por_nombre_no_pierden_candidatos_por_un_tope()
    {
        const int Relleno = 25_000;
        const string Buscado = "Proveedora Ficticia Zeta"; // 24 caracteres
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        // 25,000 nombres del mismo largo que no se parecen, con ids menores que los de los parecidos.
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await using var orden = new MySqlCommand(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
                + "WITH RECURSIVE n (i) AS (SELECT 0 UNION ALL SELECT i + 1 FROM n WHERE i < 499) "
                + $"SELECT UNHEX(LPAD(HEX(a.i * 500 + b.i + 1), 32, '0')), {Empresa}, 'moral', CONCAT('Relleno Ficticio ', LPAD(a.i * 500 + b.i, 7, '0')), "
                + "CONCAT('relleno ficticio ', LPAD(a.i * 500 + b.i, 7, '0')), UTC_TIMESTAMP(3) FROM n a CROSS JOIN n b WHERE a.i < 50", conexion)
            { CommandTimeout = 120 };
            Assert.Equal(Relleno, await orden.ExecuteNonQueryAsync());
        }

        var mismoLargo = Guid.Parse("ffffffff-ffff-7fff-bfff-ffffffffffff");
        var masCorto = Guid.Parse("00000000-0000-7000-8000-000000000a01");
        var masLargo = Guid.Parse("ffffffff-ffff-7fff-bfff-fffffffffffe");
        var ajeno = Guid.Parse("ffffffff-ffff-7fff-bfff-fffffffffffd");
        foreach (var (id, empresa, nombre) in new[]
        {
            (mismoLargo, Empresa, "Proveedora Ficticia Zeto"),
            (masCorto, Empresa, Buscado[..^1]),
            (masLargo, Empresa, Buscado + "s"),
            (ajeno, Ajena, Buscado),
        })
        {
            await e.EjecutarAsync(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
                + $"VALUES (UUID_TO_BIN('{id}'), {empresa}, 'moral', '{nombre}', '{nombre.ToLowerInvariant()}', UTC_TIMESTAMP(3))");
        }

        Assert.Equal(Relleno + 3, await e.ContarAsync("ter_tercero", $"empresa_id = {Empresa} AND es_publico_general = 0"));

        var respuesta = await e.PublicarAsync($"{Ruta}/buscar-duplicados", admin, new { nombre = Buscado });
        Assert.True(respuesta.Estado == HttpStatusCode.OK, respuesta.Texto);
        Assert.Equal(
            new[] { mismoLargo, masCorto, masLargo }.Select(i => i.ToString()).Order(StringComparer.Ordinal),
            respuesta.Cuerpo.GetProperty("coincidencias").EnumerateArray().Select(c => c.GetProperty("tercero").GetProperty("id").GetString()!).Order(StringComparer.Ordinal));
    }
}
