using System.Globalization;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-1209 (cobertura de IT-1201; SPEC-SYN-001 §5 y §7; BR-CORE-001, BR-CORE-002): revocar un equipo <c>movil</c> de OTRA empresa o de OTRA sucursal da el mismo
/// 404 <c>core.no_existe</c> que un id inexistente y no cambia nada (ni su sesión ni su certificado); y revocar dos veces uno propio da 409 sin repetir la
/// bitácora, el evento ni el cierre. Kestrel real con certificado efímero; literales propios (L4); datos ficticios.
/// </summary>
public sealed class RevocarMovilAjenoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Permisos = "/api/v1/core/sesiones/permisos";
    private const string Activacion = "/api/v1/syn/activacion/movil";

    private static string DeEquipo(string id) => $"dispositivo_id = UUID_TO_BIN('{id}')";

    private static string Normalizado(string texto) =>
        Regex.Replace(texto, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|[0-9a-f]{32}", "#", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var tabla in tablas.Where(t => !t.StartsWith("core_idempotencia", StringComparison.Ordinal) && t != "syn_dispositivo"))
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    /// <summary>
    /// Todas las columnas de la fila del equipo, en un solo texto. La tabla entera no sirve para comparar: la PC del administrador, que hace las llamadas,
    /// anota ahí su último uso; lo que no puede cambiar es la fila del equipo ajeno.
    /// </summary>
    private static async Task<string> FilaDelEquipoAsync(EscenarioDeSesion e, string id)
    {
        var columnas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT column_name FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'syn_dispositivo' ORDER BY ordinal_position", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                columnas.Add($"COALESCE(CAST(`{lector.GetString(0)}` AS CHAR), '~')");
            }
        }

        return await e.ConsultarEscalarAsync<string>($"SELECT CONCAT_WS('|', {string.Join(", ", columnas)}) FROM syn_dispositivo WHERE id = UUID_TO_BIN('{id}')");
    }

    private static void AssertRevocada(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{r.Numero}: {r.Texto}");
        Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Codigo);
        Assert.Equal("revocada", r.Propiedad("motivo"));
    }

    /// <summary>Activa un móvil, abre con su certificado la sesión de <paramref name="usuario"/> y devuelve su id, su certificado y su token de acceso.</summary>
    private static async Task<(string Id, X509Certificate2 Certificado, string Acceso)> MovilConSesionAsync(
        EscenarioDeSesion e, MontajeConCertificadoDeCliente m, string admin, string nombre, string usuario)
    {
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, nombre, "movil");
        var r = await m.EnviarAsync(HttpMethod.Post, Activacion, null, null, null, new { codigo, plataforma = "android" });
        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        Assert.Equal(id, r.Propiedad("dispositivoId"));

        using var cliente = m.Cliente(null);
        using var descarga = await cliente.GetAsync(r.Propiedad("descarga")!);
        Assert.Equal(HttpStatusCode.OK, descarga.StatusCode);
        var bytes = await descarga.Content.ReadAsByteArrayAsync();
        var certificado = X509CertificateLoader.LoadPkcs12(bytes, r.Propiedad("contrasena")!, X509KeyStorageFlags.Exportable);
        await e.CrearUsuarioConRolAsync(usuario, []);
        var sesion = await m.EnviarAsync(HttpMethod.Post, "/api/v1/core/sesiones", certificado, null, null, new { nombreAcceso = usuario, contrasena = EscenarioDeSesion.Contrasena });
        Assert.True(sesion.Estado == HttpStatusCode.OK, $"{sesion.Numero}: {sesion.Texto}");
        var acceso = sesion.Cuerpo.GetProperty("tokens").GetProperty("tokenAcceso").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await m.EnviarAsync(HttpMethod.Get, Permisos, certificado, acceso)).Estado);
        return (id, certificado, acceso);
    }

    [Theory(Timeout = 240_000)]
    [InlineData("otra_empresa")]
    [InlineData("otra_sucursal")]
    public async Task IT1209_revocar_un_movil_ajeno_da_el_404_de_un_id_inexistente_y_no_cambia_nada(string variante)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (acceso, _, desde) = await e.AdministradorDesdeUnaPcAsync();
        var admin = await e.AdministradorAsync("otro-admin");
        var (id, certificado, accesoMovil) = await MovilConSesionAsync(e, m, admin, "Equipo ajeno", "vendedora");
        using (desde)
        using (certificado)
        {
            var columna = variante == "otra_empresa" ? "empresa_id" : "sucursal_id";
            var propio = variante == "otra_empresa" ? EscenarioDeSesion.EmpresaId : EscenarioDeSesion.SucursalId;
            var ajeno = variante == "otra_empresa" ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.OtraSucursalId;
            await e.EjecutarAsync($"UPDATE syn_dispositivo SET {columna} = UUID_TO_BIN('{ajeno}') WHERE id = UUID_TO_BIN('{id}')");
            Assert.Equal(0L, await e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{id}') AND {columna} = UUID_TO_BIN('{propio}')"));
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{id}')"));

            var antes = await FotoDeTablasAsync(e);
            var filaAntes = await FilaDelEquipoAsync(e, id);
            var inexistente = await e.ConPcAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(Guid.CreateVersion7().ToString()) + "/revocar", acceso, desde);
            var r = await e.ConPcAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(id) + "/revocar", acceso, desde);
            var despues = await FotoDeTablasAsync(e);

            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{variante}: el equipo ajeno debe dar 404, no {r.Numero}: {r.Texto}");
            Assert.Equal("core.no_existe", r.Codigo);
            Assert.Equal(HttpStatusCode.NotFound, inexistente.Estado);
            Assert.Equal(Normalizado(inexistente.Texto), Normalizado(r.Texto));
            Assert.DoesNotContain(id, r.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Equipo ajeno", r.Texto, StringComparison.Ordinal);

            // Nada cambió: filas y valores de todas las tablas (salvo core_idempotencia), el equipo y su sesión.
            Assert.Equal(antes.OrderBy(p => p.Key).ToList(), despues.OrderBy(p => p.Key).ToList());
            Assert.Equal(filaAntes, await FilaDelEquipoAsync(e, id));
            Assert.Equal("activa", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_dispositivo WHERE id = UUID_TO_BIN('{id}')"));
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DeEquipo(id)}"));

            // Control: devuelto a la sesión propia, el mismo llamado sí revoca y cierra la sesión (el 404 no era por otra causa). Su sesión sigue viva: el equipo no la perdió con el 404.
            await e.EjecutarAsync($"UPDATE syn_dispositivo SET {columna} = UUID_TO_BIN('{propio}') WHERE id = UUID_TO_BIN('{id}')");
            Assert.Equal(HttpStatusCode.OK, (await m.EnviarAsync(HttpMethod.Get, Permisos, certificado, accesoMovil)).Estado);
            var control = await e.ConPcAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(id) + "/revocar", acceso, desde);
            Assert.True(control.Estado == HttpStatusCode.OK, $"{control.Numero}: {control.Texto}");
            Assert.Equal("revocada", control.Propiedad("estado"));
            Assert.Equal(0L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DeEquipo(id)}"));
            AssertRevocada(await m.EnviarAsync(HttpMethod.Get, Permisos, certificado, accesoMovil));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1209_revocar_dos_veces_un_movil_propio_da_409_y_no_repite_cierre_bitacora_ni_evento()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (acceso, _, desde) = await e.AdministradorDesdeUnaPcAsync();
        var admin = await e.AdministradorAsync("otro-admin");
        var (id, certificado, _) = await MovilConSesionAsync(e, m, admin, "Equipo repetido", "vendedora");
        using (desde)
        using (certificado)
        {
            var primera = await e.ConPcAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(id) + "/revocar", acceso, desde);
            Assert.True(primera.Estado == HttpStatusCode.OK, $"{primera.Numero}: {primera.Texto}");
            var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM syn_dispositivo WHERE id = UUID_TO_BIN('{id}')");
            var antes = await FotoDeTablasAsync(e);
            var filaAntes = await FilaDelEquipoAsync(e, id);

            var segunda = await e.ConPcAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(id) + "/revocar", acceso, desde);

            Assert.True(segunda.Estado == HttpStatusCode.Conflict, $"{segunda.Numero}: {segunda.Texto}");
            Assert.Equal("syn.dispositivo.transicion_invalida", segunda.Codigo);
            Assert.Equal("conflicto", segunda.Propiedad("tipo"));
            Assert.Equal(version, await e.ConsultarEscalarAsync<int>($"SELECT version FROM syn_dispositivo WHERE id = UUID_TO_BIN('{id}')"));
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'cerrada' AND motivo = 'pc_revocada' AND cerrada_en IS NOT NULL AND {DeEquipo(id)}"));
            Assert.Equal(1L, await e.ContarAsync("core_bitacora", $"entidad = 'pc' AND accion = 'revocar' AND entidad_id = UUID_TO_BIN('{id}')"));
            Assert.Equal(1L, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'syn.pc.actualizada' AND cuerpo ->> '$.id' = '{id}' AND cuerpo ->> '$.estado' = 'revocada'"));
            Assert.Equal(antes.OrderBy(p => p.Key).ToList(), (await FotoDeTablasAsync(e)).OrderBy(p => p.Key).ToList());
            Assert.Equal(filaAntes, await FilaDelEquipoAsync(e, id));
        }
    }
}
