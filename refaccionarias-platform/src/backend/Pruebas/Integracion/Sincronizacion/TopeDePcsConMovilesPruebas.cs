using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-1180 (DEC-336 b; SPEC-SYN-004 §5.3 y §8; SPEC-SYN-001 §7): los teléfonos y las tabletas ocupan un lugar del tope <c>pcs</c> igual que una PC,
/// en todos los caminos que lo consultan. Las llaves se generan al correr; literales propios (L4); datos ficticios.
/// </summary>
public sealed class TopeDePcsConMovilesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string Tope = "core.licencia.tope_alcanzado";
    private static readonly Guid Org = EscenarioDeSesion.OrganizacionId;
    private static readonly DateTimeOffset Emision = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);

    private readonly ECDsa _raiz = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa _emisora = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly string _archivos = Directory.CreateTempSubdirectory("it1180-").FullName;

    public void Dispose()
    {
        _raiz.Dispose();
        _emisora.Dispose();
        try
        {
            Directory.Delete(_archivos, recursive: true);
        }
        catch (IOException)
        {
            // Carpeta temporal: si queda, la limpia el sistema.
        }
    }

    // ---- escenario ----

    private async Task<(EscenarioDeSesion E, string Admin)> EscenarioAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(
            MySql,
            RutaDeMigracionesDelProducto,
            new Dictionary<string, string?>
            {
                ["Plataforma:Licencias:RaicesPublicas:0"] = Convert.ToBase64String(_raiz.ExportSubjectPublicKeyInfo()),
                ["Plataforma:Archivos:Ruta"] = _archivos,
            });
        _ = await e.CrearUsuarioConRolAsync(
            "admin-it1180", [PermisosDeCore.ParametroEditar, PermisosDeCore.ModuloHabilitar, EscenarioSincronizacion.Permiso]);
        return (e, await e.TokenDeAsync("admin-it1180"));
    }

    private static string Derecho(string tipo, string codigo, int? valor, string nivel, Guid id, string desde = "2026-11-01", string? hasta = null) =>
        "{\"tipo\":\"" + tipo + "\",\"codigo\":\"" + codigo + "\"" + (tipo == "modulo" ? string.Empty : ",\"valor\":" + (valor?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"))
        + ",\"alcance\":{\"nivel\":\"" + nivel + "\",\"id\":\"" + id + "\"},\"modalidad\":\"renta\",\"desde\":\"" + desde + "\""
        + (hasta is null ? string.Empty : ",\"hasta\":\"" + hasta + "\"") + ",\"graciaDias\":0}";

    private static string PcsEnLaSucursal(int valor, string? hasta = null, string desde = "2026-11-01") =>
        Derecho("limite", "pcs", valor, "sucursal", EscenarioDeSesion.SucursalId, desde, hasta);

    private static string Firmado(byte[] datos, ECDsa llave) =>
        "{\"documento\":\"" + Base64Url.EncodeToString(datos) + "\",\"firma\":\""
        + Base64Url.EncodeToString(llave.SignData(datos, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) + "\"}";

    private string Archivo(long numero, string emitida, params string[] derechos)
    {
        var documento = "{\"formato\":1,\"licenciaId\":\"" + Guid.NewGuid() + "\",\"numero\":" + numero + ",\"organizacionId\":\"" + Org
            + "\",\"emitidaEn\":\"" + emitida + "T00:00:00Z\",\"horaDeEmision\":\"" + emitida + "T00:00:00Z\",\"derechos\":[" + string.Join(",", derechos)
            + "],\"contacto\":\"Soporte ficticio 1180\"}";
        var llave = Firmado(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            formato = 1,
            llaveId = "emision-it1180",
            publica = Convert.ToBase64String(_emisora.ExportSubjectPublicKeyInfo()),
            desde = Emision.AddDays(-60).ToString("O"),
            hasta = Emision.AddDays(365).ToString("O"),
        })), _raiz);
        return Firmado(Encoding.UTF8.GetBytes(documento), _emisora)[..^1] + ",\"emision\":" + llave + "}";
    }

    private Task InstalarAsync(EscenarioDeSesion e, string admin, long numero, params string[] derechos) =>
        InstalarEmitidaAsync(e, admin, numero, "2026-11-30", derechos);

    private async Task InstalarEmitidaAsync(EscenarioDeSesion e, string admin, long numero, string emitida, params string[] derechos)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/core/licencia")
        {
            Content = new StringContent(Archivo(numero, emitida, derechos), Encoding.UTF8, "application/json"),
        };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + admin);
        var respuesta = await e.Cliente.SendAsync(peticion);
        Assert.True(respuesta.StatusCode == HttpStatusCode.OK, await respuesta.Content.ReadAsStringAsync());
    }

    // ---- dispositivos ----

    private static Task SembrarAsync(EscenarioDeSesion e, string nombre, string tipo, string estado) =>
        e.EjecutarAsync(
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), '{nombre}', '{tipo}', '{estado}', "
            + (estado is "activa" or "suspendida" ? $"'clave-ficticia-{nombre}', UTC_TIMESTAMP(3)" : "NULL, NULL") + ", UTC_TIMESTAMP(3))");

    private static Task<string> IdAsync(EscenarioDeSesion e, string nombre) =>
        e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM syn_dispositivo WHERE nombre = '{nombre}'");

    /// <summary>Todas las filas de PCs con su tipo, estado y versión: un rechazo no puede cambiar ni una.</summary>
    private static Task<string> FotoAsync(EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<string>(
            "SELECT COALESCE(GROUP_CONCAT(CONCAT_WS('|', nombre, tipo, estado, version) ORDER BY nombre SEPARATOR ';'), '') FROM syn_dispositivo");

    private static Task<long> CodigosAsync(EscenarioDeSesion e) => e.ContarAsync("syn_codigo_activacion");

    /// <summary>El cuerpo completo del rechazo, sin lo que cambia de una petición a otra.</summary>
    private static string CuerpoEstable(RespuestaHttp r)
    {
        var cuerpo = JsonNode.Parse(r.Texto)!.AsObject();
        Assert.True(cuerpo.Remove("correlacion"), r.Texto);
        return cuerpo.ToJsonString();
    }

    private static void AfirmarRechazo(RespuestaHttp r, string tope, string usado)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal(Tope, r.Codigo);
        Assert.Equal(
            new Dictionary<string, string> { ["codigo"] = "pcs", ["tope"] = tope, ["usado"] = usado, ["contacto"] = "Soporte ficticio 1180" },
            r.Cuerpo.GetProperty("detalle").EnumerateArray().ToDictionary(d => d.GetProperty("campo").GetString()!, d => d.GetProperty("mensaje").GetString()!));
    }

    /// <summary>La orden <c>altaPc</c> del portal, ejecutada en la sucursal por el mismo ejecutor registrado y en su propia transacción, con la licencia real.</summary>
    private static Task<ResultadoDeOrden> OrdenAsync(EscenarioDeSesion e, string tipoDeOrden, object cuerpo) =>
        e.EnOperacionAsync(async s =>
        {
            var contexto = s.GetRequiredService<ContextoDeOrdenDelCentral>();
            contexto.OrganizacionId = Org;
            contexto.EmpresaId = EscenarioDeSesion.EmpresaId;
            contexto.SucursalId = EscenarioDeSesion.SucursalId;
            var ejecutor = s.GetServices<IOrdenDelCentral>().Single(o => o.Tipo == tipoDeOrden);
            var orden = new OrdenDelCentral(Guid.NewGuid(), tipoDeOrden, JsonSerializer.Serialize(cuerpo), null)
            {
                OrganizacionId = Org,
                EmpresaId = EscenarioDeSesion.EmpresaId,
                SucursalId = EscenarioDeSesion.SucursalId,
            };
            return (await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct => Resultado.Correcto(await ejecutor.EjecutarAsync(orden, ct)), CancellationToken.None)).Valor;
        });

    private static object Alta(Guid id, string nombre, string tipo, char resumen) =>
        new { dispositivoId = id, nombre, tipo, resumen = new string(resumen, 64), venceEn = "2099-01-01T00:00:00Z" };

    // ---- casos ----

    [Fact(Timeout = 180_000)]
    public async Task IT1180_1_una_pc_y_un_movil_activos_llenan_el_tope_2_y_no_cabe_otra_pc()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarAsync(e, "pc-una", "caja", "activa");
        await SembrarAsync(e, "tel-uno", "movil", "activa");
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));
        var antes = await FotoAsync(e);

        var r = await e.RegistrarAsync(admin, "Caja de mas");

        AfirmarRechazo(r, "2", "2");
        Assert.Equal(antes, await FotoAsync(e));
    }

    [Theory(Timeout = 180_000)]
    [InlineData("movil")]
    [InlineData("tableta")]
    public async Task IT1180_2_con_dos_pc_un_movil_o_una_tableta_reciben_el_mismo_rechazo_que_una_pc(string tipo)
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarAsync(e, "pc-una", "caja", "activa");
        await SembrarAsync(e, "pc-dos", "caja", "activa");
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));
        var antes = await FotoAsync(e);

        var deMovil = await e.RegistrarAsync(admin, "Equipo de mas", tipo);
        var dePc = await e.RegistrarAsync(admin, "Caja de mas");

        AfirmarRechazo(deMovil, "2", "2");
        AfirmarRechazo(dePc, "2", "2");
        Assert.Equal(CuerpoEstable(dePc), CuerpoEstable(deMovil));
        Assert.Equal(antes, await FotoAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1180_3_un_movil_pendiente_tambien_ocupa_lugar()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));
        Assert.Equal(HttpStatusCode.Created, (await e.RegistrarAsync(admin, "Caja una")).Estado);
        Assert.Equal(HttpStatusCode.Created, (await e.RegistrarAsync(admin, "Telefono uno", "movil")).Estado);
        Assert.Equal(2, await e.ContarAsync("syn_dispositivo", "estado = 'pendiente'"));
        var antes = await FotoAsync(e);

        var r = await e.RegistrarAsync(admin, "Caja de mas");

        AfirmarRechazo(r, "2", "2");
        Assert.Equal(antes, await FotoAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1180_4_con_la_licencia_vencida_revocar_un_movil_deja_reponer_como_una_pc()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarAsync(e, "pc-una", "caja", "activa");
        await SembrarAsync(e, "tel-uno", "movil", "activa");
        // Primero una vigente (fija la fecha efectiva en el 30) y luego la vencida (emitida el 10, vence el 15) con tope 4: hay lugar en la suma,
        // pero solo se permite reponer.
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(4));
        await InstalarEmitidaAsync(e, admin, 8, "2026-11-10", Derecho("limite", "pcs", 4, "sucursal", EscenarioDeSesion.SucursalId, "2026-10-01", "2026-11-15"));
        var antes = await FotoAsync(e);
        var sinReponer = await e.RegistrarAsync(admin, "Caja de crecer");
        Assert.Equal(Tope, sinReponer.Codigo);
        Assert.Equal(antes, await FotoAsync(e));

        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/syn/dispositivos/{await IdAsync(e, "tel-uno")}/revocar", admin)).Estado);
        var repuesta = await e.RegistrarAsync(admin, "Caja repuesta");

        Assert.True(repuesta.Estado == HttpStatusCode.Created, repuesta.Texto);
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", "nombre = 'Caja repuesta' AND estado = 'pendiente'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1180_4_con_la_licencia_vigente_revocar_un_movil_baja_el_conteo_y_libera_el_lugar()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarAsync(e, "pc-una", "caja", "activa");
        await SembrarAsync(e, "tel-uno", "movil", "activa");
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));
        AfirmarRechazo(await e.RegistrarAsync(admin, "Caja de mas"), "2", "2");

        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/syn/dispositivos/{await IdAsync(e, "tel-uno")}/revocar", admin)).Estado);
        var repuesta = await e.RegistrarAsync(admin, "Caja repuesta");

        Assert.True(repuesta.Estado == HttpStatusCode.Created, repuesta.Texto);
        // El lugar liberado es uno solo: con la PC y la repuesta el tope vuelve a estar lleno.
        AfirmarRechazo(await e.RegistrarAsync(admin, "Caja de mas"), "2", "2");
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1180_5_reactivar_una_tableta_suspendida_con_el_tope_lleno_la_deja_suspendida()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarAsync(e, "pc-una", "caja", "activa");
        await SembrarAsync(e, "pc-dos", "caja", "activa");
        await SembrarAsync(e, "tab-una", "tableta", "suspendida");
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));
        var antes = await FotoAsync(e);

        var r = await e.PublicarAsync($"/api/v1/syn/dispositivos/{await IdAsync(e, "tab-una")}/reactivar", admin);

        AfirmarRechazo(r, "2", "2");
        Assert.Equal(antes, await FotoAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1180_6_el_codigo_para_un_movil_revocado_con_el_tope_lleno_se_rechaza()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarAsync(e, "pc-una", "caja", "activa");
        await SembrarAsync(e, "pc-dos", "caja", "activa");
        await SembrarAsync(e, "tel-ido", "movil", "revocada");
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));
        var antes = await FotoAsync(e);

        var r = await e.GenerarCodigoAsync(admin, await IdAsync(e, "tel-ido"));

        AfirmarRechazo(r, "2", "2");
        Assert.Equal(antes, await FotoAsync(e));
        Assert.Equal(0, await CodigosAsync(e));
    }

    [Theory(Timeout = 180_000)]
    [InlineData("movil")]
    [InlineData("tableta")]
    [InlineData("caja")]
    public async Task IT1180_7_la_orden_de_alta_del_portal_con_el_tope_lleno_se_rechaza_igual_para_movil_tableta_y_pc(string tipo)
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarAsync(e, "pc-una", "caja", "activa");
        await SembrarAsync(e, "tel-uno", "movil", "activa");
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));
        var antes = await FotoAsync(e);

        var r = await OrdenAsync(e, "altaPc", Alta(Guid.NewGuid(), "Por el portal", tipo, 'a'));

        Assert.Equal(new ResultadoDeOrden("rechazada", Tope), r);
        Assert.Equal(antes, await FotoAsync(e));
        Assert.Equal(0, await CodigosAsync(e));

        // Control: con un lugar más, la misma orden pasa; el rechazo era del tope.
        await InstalarAsync(e, admin, 8, PcsEnLaSucursal(3));
        Assert.Equal(new ResultadoDeOrden("ejecutada", null), await OrdenAsync(e, "altaPc", Alta(Guid.NewGuid(), "Por el portal", tipo, 'b')));
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", $"nombre = 'Por el portal' AND tipo = '{tipo}' AND estado = 'pendiente'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1180_8_la_orden_de_reactivar_una_tableta_con_el_tope_lleno_se_rechaza_y_queda_suspendida()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarAsync(e, "pc-una", "caja", "activa");
        await SembrarAsync(e, "tel-uno", "movil", "activa");
        await SembrarAsync(e, "tab-una", "tableta", "suspendida");
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));
        var antes = await FotoAsync(e);

        var r = await OrdenAsync(e, "reactivarPc", new { dispositivoId = await IdAsync(e, "tab-una") });

        Assert.Equal(new ResultadoDeOrden("rechazada", Tope), r);
        Assert.Equal(antes, await FotoAsync(e));
    }
}
