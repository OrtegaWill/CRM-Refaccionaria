using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-1201 (SPEC-SYN-001 §5 y §7; CA-314-06 para un teléfono o una tableta): revocar por la ruta de administración un equipo móvil activado con
/// <c>/syn/activacion/movil</c> le cierra la sesión y la petición siguiente da 403 <c>revocada</c>; las sesiones de otros equipos siguen. Kestrel real
/// con certificado efímero; literales propios (L4); datos ficticios.
/// </summary>
public sealed class RevocarMovilPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Permisos = "/api/v1/core/sesiones/permisos";
    private const string Activacion = "/api/v1/syn/activacion/movil";

    private static string DeEquipo(string id) => $"dispositivo_id = UUID_TO_BIN('{id}')";

    private static void AssertRevocada(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{r.Numero}: {r.Texto}");
        Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Codigo);
        Assert.Equal("revocada", r.Propiedad("motivo"));
    }

    /// <summary>Activa un equipo móvil, abre con su certificado la sesión de <paramref name="usuario"/> y devuelve su id, su certificado y su token de acceso.</summary>
    private static async Task<(string Id, X509Certificate2 Certificado, string Acceso)> MovilConSesionAsync(
        EscenarioDeSesion e, MontajeConCertificadoDeCliente m, string admin, string nombre, string tipo, string plataforma, string usuario)
    {
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, nombre, tipo);
        var r = await m.EnviarAsync(HttpMethod.Post, Activacion, null, null, null, new { codigo, plataforma });
        Assert.True(r.Estado == HttpStatusCode.Created, $"{r.Numero}: {r.Texto}");
        Assert.Equal(id, r.Propiedad("dispositivoId"));

        using var cliente = m.Cliente(null);
        using var descarga = await cliente.GetAsync(r.Propiedad("descarga")!);
        Assert.Equal(HttpStatusCode.OK, descarga.StatusCode);
        var bytes = await descarga.Content.ReadAsByteArrayAsync();
        if (plataforma == "ios")
        {
            // El perfil de iOS lleva el .p12 en base64 dentro de la lista de propiedades.
            using var lector = System.Xml.XmlReader.Create(new StringReader(Encoding.UTF8.GetString(bytes)), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore });
            bytes = Convert.FromBase64String(XDocument.Load(lector).Descendants("data").Single().Value);
        }

        var certificado = X509CertificateLoader.LoadPkcs12(bytes, r.Propiedad("contrasena")!, X509KeyStorageFlags.Exportable);
        await e.CrearUsuarioConRolAsync(usuario, []);
        var sesion = await m.EnviarAsync(HttpMethod.Post, "/api/v1/core/sesiones", certificado, null, null, new { nombreAcceso = usuario, contrasena = EscenarioDeSesion.Contrasena });
        Assert.True(sesion.Estado == HttpStatusCode.OK, $"{sesion.Numero}: {sesion.Texto}");
        var acceso = sesion.Cuerpo.GetProperty("tokens").GetProperty("tokenAcceso").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await m.EnviarAsync(HttpMethod.Get, Permisos, certificado, acceso)).Estado);
        return (id, certificado, acceso);
    }

    [Theory(Timeout = 240_000)]
    [InlineData("movil", "android")]
    [InlineData("tableta", "ios")]
    public async Task IT1201_revocar_un_equipo_movil_le_cierra_la_sesion_y_deja_las_de_otros_equipos(string tipo, string plataforma)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (acceso, _, desde) = await e.AdministradorDesdeUnaPcAsync();
        var admin = await e.AdministradorAsync("otro-admin");
        var (id, certificado, accesoMovil) = await MovilConSesionAsync(e, m, admin, "Equipo 1", tipo, plataforma, "vendedora");
        var (otro, certificadoOtro, accesoOtro) = await MovilConSesionAsync(e, m, admin, "Equipo 2", tipo, plataforma, "vendedor");
        using (desde)
        using (certificado)
        using (certificadoOtro)
        {
            var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM syn_dispositivo WHERE id = UUID_TO_BIN('{id}')");
            var bitacora = await e.ContarAsync("core_bitacora", $"entidad = 'pc' AND accion = 'revocar' AND entidad_id = UUID_TO_BIN('{id}')");
            var eventos = await e.ContarAsync("syn_bandeja_salida", $"tipo = 'syn.pc.actualizada' AND cuerpo ->> '$.id' = '{id}' AND cuerpo ->> '$.estado' = 'revocada'");
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DeEquipo(id)}"));

            var r = await e.ConPcAsync(HttpMethod.Post, EscenarioSincronizacion.RutaDe(id) + "/revocar", acceso, desde);

            Assert.True(r.Estado == HttpStatusCode.OK, $"{r.Numero}: {r.Texto}");
            Assert.Equal("revocada", r.Propiedad("estado"));
            Assert.Equal(version + 1, r.Cuerpo.GetProperty("version").GetInt32());
            Assert.Equal(0L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DeEquipo(id)}"));
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'cerrada' AND motivo = 'pc_revocada' AND cerrada_en IS NOT NULL AND {DeEquipo(id)}"));
            AssertRevocada(await m.EnviarAsync(HttpMethod.Get, Permisos, certificado, accesoMovil));

            // El otro equipo y la PC del administrador siguen con su sesión abierta y en 200.
            Assert.Equal(1L, await e.ContarAsync("core_sesion", $"estado = 'activa' AND {DeEquipo(otro)}"));
            Assert.Equal(HttpStatusCode.OK, (await m.EnviarAsync(HttpMethod.Get, Permisos, certificadoOtro, accesoOtro)).Estado);
            Assert.Equal(HttpStatusCode.OK, (await e.ConPcAsync(HttpMethod.Get, Permisos, acceso, desde)).Estado);

            // Bitácora y evento de la revocación, una vez cada uno.
            Assert.Equal(bitacora + 1, await e.ContarAsync("core_bitacora", $"entidad = 'pc' AND accion = 'revocar' AND entidad_id = UUID_TO_BIN('{id}')"));
            Assert.Equal(eventos + 1, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'syn.pc.actualizada' AND cuerpo ->> '$.id' = '{id}' AND cuerpo ->> '$.estado' = 'revocada'"));
        }
    }
}
