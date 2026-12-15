using System.Buffers.Text;
using System.Data.Common;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-685 (SPEC-SYN-004 §5.1, §5.3, §7, §8 y §10; CP-SYN-101, CP-SYN-109, CP-SYN-111): los topes en las altas de PCs, usuarios y sucursales, y los
/// módulos contratados al habilitar. Las llaves se generan al correr; literales propios (L4); datos ficticios.
/// </summary>
public sealed class TopesDeLicenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string Tope = "core.licencia.tope_alcanzado";
    private static readonly Guid Org = EscenarioDeSesion.OrganizacionId;
    private static readonly DateTimeOffset Emision = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);

    private readonly ECDsa _raiz = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa _emisora = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly string _archivos = Directory.CreateTempSubdirectory("it685-").FullName;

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

    private async Task<(EscenarioDeSesion E, string Admin)> EscenarioAsync(Action<IServiceCollection>? servicios = null)
    {
        var e = await EscenarioDeSesion.CrearAsync(
            MySql,
            RutaDeMigracionesDelProducto,
            new Dictionary<string, string?>
            {
                ["Plataforma:Licencias:RaicesPublicas:0"] = Convert.ToBase64String(_raiz.ExportSubjectPublicKeyInfo()),
                ["Plataforma:Archivos:Ruta"] = _archivos,
            },
            servicios: servicios);
        _ = await e.CrearUsuarioConRolAsync(
            "admin-it685", [PermisosDeCore.ParametroEditar, PermisosDeCore.ModuloHabilitar, EscenarioSincronizacion.Permiso]);
        return (e, await e.TokenDeAsync("admin-it685"));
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
            + "],\"contacto\":\"Soporte ficticio 685\"}";
        var llave = Firmado(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            formato = 1,
            llaveId = "emision-it685",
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

    private static Task SembrarPcAsync(EscenarioDeSesion e, string nombre, string estado, Guid? sucursal = null) =>
        e.EjecutarAsync(
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{sucursal ?? EscenarioDeSesion.SucursalId}'), '{nombre}', 'caja', '{estado}', "
            + (estado is "activa" or "suspendida" ? $"'clave-ficticia-{nombre}', UTC_TIMESTAMP(3)" : "NULL, NULL") + ", UTC_TIMESTAMP(3))");

    private static Task<string> IdDePcAsync(EscenarioDeSesion e, string nombre) =>
        e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM syn_dispositivo WHERE nombre = '{nombre}'");

    private static Dictionary<string, string> Detalle(RespuestaHttp r) =>
        r.Cuerpo.GetProperty("detalle").EnumerateArray().ToDictionary(d => d.GetProperty("campo").GetString()!, d => d.GetProperty("mensaje").GetString()!);

    private static Task<long> PcsEnSucursalAsync(EscenarioDeSesion e) => e.ContarAsync("syn_dispositivo", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");

    private static async Task<Guid> RolAsync(EscenarioDeSesion e, string nombre) =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            Org, EscenarioDeSesion.EmpresaId, new DatosDeRol(nombre, null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor.Id;

    private static Task<Resultado<AsignacionRolDto>> AsignarAsync(EscenarioDeSesion e, Guid usuario, Guid rol, TipoDeAlcance tipo, Guid alcance) =>
        e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            Org, EscenarioDeSesion.EmpresaId, usuario, rol, tipo, alcance, SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None));

    private static Task<Resultado<SucursalDto>> CrearSucursalAsync(EscenarioDeSesion e, string codigo) =>
        e.EnOperacionAsync(s => s.GetRequiredService<CrearSucursal>().EjecutarAsync(
            Org, EscenarioDeSesion.EmpresaId, codigo, "Sucursal " + codigo, OrigenDelCambio.Anonimo, CancellationToken.None));

    // ---- casos ----

    [Fact(Timeout = 180_000)]
    public async Task CP_SYN_111_sin_licencia_instalada_ninguna_alta_se_limita()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        var usuario = await e.CrearUsuarioAsync("sin-rol-685", alcance: null);
        var rol = await RolAsync(e, "rol-685-a");

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await e.RegistrarAsync(admin, "Caja libre " + i)).Estado);
        }

        Assert.True((await CrearSucursalAsync(e, "S685")).EsCorrecto);
        Assert.True((await AsignarAsync(e, usuario.Id, rol, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId)).EsCorrecto);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync("/api/v1/core/modulos/crm/deshabilitar", admin)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync("/api/v1/core/modulos/crm/habilitar", admin)).Estado);
        Assert.Equal(0, await e.ContarAsync("core_licencia"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT685_pcs_cuenta_activas_y_pendientes_antes_de_insertar_y_al_tope_responde_422_sin_guardar()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarPcAsync(e, "pc-activa", "activa");
        await SembrarPcAsync(e, "pc-suspendida", "suspendida");
        await SembrarPcAsync(e, "pc-revocada", "revocada");
        await SembrarPcAsync(e, "pc-de-otra", "activa", EscenarioDeSesion.OtraSucursalId);
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));

        // Usadas: 1 (la activa; ni la suspendida ni la revocada ni la de otra sucursal). La nueva no se cuenta a sí misma.
        var cabe = await e.RegistrarAsync(admin, "Caja nueva");
        var antes = await PcsEnSucursalAsync(e);
        var llena = await e.RegistrarAsync(admin, "Caja de mas");
        var reactivar = await e.PublicarAsync($"/api/v1/syn/dispositivos/{await IdDePcAsync(e, "pc-suspendida")}/reactivar", admin);

        Assert.True(cabe.Estado == HttpStatusCode.Created, cabe.Texto);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, llena.Estado);
        Assert.Equal(Tope, llena.Codigo);
        Assert.Equal(
            new Dictionary<string, string> { ["codigo"] = "pcs", ["tope"] = "2", ["usado"] = "2", ["contacto"] = "Soporte ficticio 685" },
            Detalle(llena));
        Assert.Equal(antes, await PcsEnSucursalAsync(e));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reactivar.Estado);
        Assert.Equal(Tope, reactivar.Codigo);
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", "nombre = 'pc-suspendida' AND estado = 'suspendida'"));

        // Una transición inválida sigue respondiendo la suya, sin preguntar a la licencia.
        var revocada = await e.PublicarAsync($"/api/v1/syn/dispositivos/{await IdDePcAsync(e, "pc-revocada")}/reactivar", admin);
        Assert.Equal(HttpStatusCode.Conflict, revocada.Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_SYN_101_109_con_la_licencia_vencida_o_renovada_con_menos_nada_se_apaga_y_se_repone_sin_crecer()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarPcAsync(e, "pc-uno", "activa");
        await SembrarPcAsync(e, "pc-dos", "activa");
        await SembrarPcAsync(e, "pc-tres", "activa");

        // CP-SYN-109: renovada con 2 cuando hay 3 activas: ninguna se apaga, no se agregan más.
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(2));
        Assert.Equal(Tope, (await e.RegistrarAsync(admin, "Caja cuatro")).Codigo);
        Assert.Equal(3, await e.ContarAsync("syn_dispositivo", "estado = 'activa'"));

        // CP-SYN-101: la renta (emitida el 10, vence el 15 de noviembre) venció con tope 4. Hay lugar en la suma, pero sin una PC revocada no se crece.
        await InstalarEmitidaAsync(e, admin, 8, "2026-11-10", Derecho("limite", "pcs", 4, "sucursal", EscenarioDeSesion.SucursalId, "2026-10-01", "2026-11-15"));
        var sinReponer = await e.RegistrarAsync(admin, "Caja de crecer");
        Assert.Equal(Tope, sinReponer.Codigo);
        Assert.Equal(3, await PcsEnSucursalAsync(e));

        // Se revoca la descompuesta y se repone; reactivar una suspendida no es reponer.
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/syn/dispositivos/{await IdDePcAsync(e, "pc-uno")}/revocar", admin)).Estado);
        var repuesta = await e.RegistrarAsync(admin, "Caja repuesta");
        Assert.True(repuesta.Estado == HttpStatusCode.Created, repuesta.Texto);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/syn/dispositivos/{await IdDePcAsync(e, "pc-dos")}/suspender", admin)).Estado);
        var reactivar = await e.PublicarAsync($"/api/v1/syn/dispositivos/{await IdDePcAsync(e, "pc-dos")}/reactivar", admin);
        Assert.Equal(Tope, reactivar.Codigo);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT685_una_revocacion_de_licencia_deja_las_pcs_en_0_sin_reponer()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await SembrarPcAsync(e, "pc-uno", "activa");
        await SembrarPcAsync(e, "pc-dos", "revocada");

        // §9.6: la revocación llega con los derechos ya vencidos al emitirse (emitida el 30, venció el 15): efecto de vencida, sin reposición.
        await InstalarAsync(e, admin, 7, Derecho("limite", "pcs", 4, "sucursal", EscenarioDeSesion.SucursalId, "2026-10-01", "2026-11-15"));
        var r = await e.RegistrarAsync(admin, "Caja repuesta");

        Assert.Equal(Tope, r.Codigo);
        Assert.Equal("0", Detalle(r)["tope"]);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT685_dos_altas_a_la_vez_con_un_solo_lugar_se_turnan_y_solo_una_pasa()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(1));

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => e.RegistrarAsync(admin, "Caja simultanea " + i)));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal(Tope, r.Codigo));
        Assert.Equal(1, await PcsEnSucursalAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT685_usuarios_cuenta_al_recibir_su_primer_rol_y_no_otra_vez_donde_ya_cuenta()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        var uno = await e.CrearUsuarioAsync("uno-685", alcance: null);
        var dos = await e.CrearUsuarioAsync("dos-685", alcance: null);
        var rol = await RolAsync(e, "rol-685-b");

        // El administrador ya cuenta (1). Crear un usuario sin rol no cuenta: el tope 2 deja lugar a uno más.
        await InstalarAsync(e, admin, 7, Derecho("limite", "usuarios", 2, "organizacion", Org));
        var primero = await AsignarAsync(e, uno.Id, rol, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var segundo = await AsignarAsync(e, dos.Id, rol, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var otroAlcance = await AsignarAsync(e, uno.Id, rol, TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId);

        Assert.True(primero.EsCorrecto, primero.Error?.Mensaje);
        Assert.Equal(Tope, segundo.Error?.Codigo);
        Assert.Equal(["usuarios", "2", "2"], segundo.Error!.Detalle.Take(3).Select(d => d.Mensaje));
        Assert.Equal(0, await e.ContarAsync("core_asignacion_rol", $"usuario_id = UUID_TO_BIN('{dos.Id}')"));
        Assert.True(otroAlcance.EsCorrecto, otroAlcance.Error?.Mensaje);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT685_reactivar_un_usuario_que_conserva_roles_cuenta_como_agregar()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        var conRol = await e.CrearUsuarioAsync("con-rol-685", alcance: TipoDeAlcance.Sucursal);
        var sinRol = await e.CrearUsuarioAsync("sin-rol-685", alcance: null);
        foreach (var id in new[] { conRol.Id, sinRol.Id })
        {
            Assert.True((await e.EnOperacionAsync(s => s.GetRequiredService<DesactivarUsuario>().EjecutarAsync(
                Org, EscenarioDeSesion.EmpresaId, id, OrigenDelCambio.Anonimo, CancellationToken.None))).EsCorrecto);
        }

        Task<Resultado<UsuarioDto>> ReactivarAsync(Guid id) => e.EnOperacionAsync(s => s.GetRequiredService<ReactivarUsuario>().EjecutarAsync(
            Org, EscenarioDeSesion.EmpresaId, id, OrigenDelCambio.Anonimo, CancellationToken.None));

        // Cuenta solo el administrador (1): con tope 1, el que conserva su rol no vuelve; el que no tiene rol no cuenta y sí.
        await InstalarAsync(e, admin, 7, Derecho("limite", "usuarios", 1, "organizacion", Org));
        var lleno = await ReactivarAsync(conRol.Id);
        Assert.Equal(Tope, lleno.Error?.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_usuario", $"id = UUID_TO_BIN('{conRol.Id}') AND estado = 'desactivado'"));
        Assert.True((await ReactivarAsync(sinRol.Id)).EsCorrecto);

        await InstalarAsync(e, admin, 8, Derecho("limite", "usuarios", 2, "organizacion", Org));
        Assert.True((await ReactivarAsync(conRol.Id)).EsCorrecto);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT685_sucursales_al_tope_no_se_crea_otra()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;

        // Las tres sucursales sembradas están activas: con tope 3 no cabe otra; con tope 4, sí.
        await InstalarAsync(e, admin, 7, Derecho("limite", "sucursales", 3, "organizacion", Org));
        var llena = await CrearSucursalAsync(e, "S4");
        Assert.Equal(Tope, llena.Error?.Codigo);
        Assert.Equal(3, await e.ContarAsync("core_sucursal"));

        await InstalarAsync(e, admin, 8, Derecho("limite", "sucursales", 4, "organizacion", Org));
        Assert.True((await CrearSucursalAsync(e, "S4")).EsCorrecto);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT685_solo_se_habilita_un_modulo_contratado_y_una_licencia_sin_modulos_no_los_limita()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        const string Apagar = "/api/v1/core/modulos/crm/deshabilitar";
        const string Encender = "/api/v1/core/modulos/crm/habilitar";

        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(5));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Apagar, admin)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Encender, admin)).Estado);

        await InstalarAsync(e, admin, 8, Derecho("modulo", "ven", null, "organizacion", Org));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Apagar, admin)).Estado);
        var noContratado = await e.PublicarAsync(Encender, admin);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noContratado.Estado);
        Assert.Equal("core.licencia.modulo_no_contratado", noContratado.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'crm' AND habilitado = 0"));

        await InstalarAsync(e, admin, 9, Derecho("modulo", "ven", null, "organizacion", Org), Derecho("modulo", "crm", null, "organizacion", Org));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Encender, admin)).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT685_una_falla_del_programa_al_contar_se_registra_y_deja_pasar()
    {
        var conteo = new ConteoQueFalla(new InvalidOperationException("falla ficticia del programa"));
        var (e, admin) = await EscenarioAsync(s =>
        {
            s.RemoveAll<IConteoDePcs>();
            s.AddSingleton<IConteoDePcs>(conteo);
        });
        using var _ = e;
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(1));
        conteo.Fallar = true;

        var pasa = await e.RegistrarAsync(admin, "Caja con falla");

        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        Assert.Contains(e.Registro.Lineas, l => l.Excepcion is InvalidOperationException { Message: "falla ficticia del programa" });
    }

    [Fact(Timeout = 180_000)]
    public async Task IT685_un_error_de_la_base_al_contar_no_se_traga_y_el_alta_se_revierte()
    {
        var conteo = new ConteoQueFalla(new FallaDeBaseFicticia());
        var (e, admin) = await EscenarioAsync(s =>
        {
            s.RemoveAll<IConteoDePcs>();
            s.AddSingleton<IConteoDePcs>(conteo);
        });
        using var _ = e;
        await InstalarAsync(e, admin, 7, PcsEnLaSucursal(1));
        conteo.Fallar = true;

        var falla = await e.RegistrarAsync(admin, "Caja sin base");

        Assert.Equal(HttpStatusCode.InternalServerError, falla.Estado);
        Assert.Equal(0, await PcsEnSucursalAsync(e));
    }

    // Cuenta 0 hasta que la prueba lo hace fallar (instalar la licencia también cuenta, para mostrar el uso).
    private sealed class ConteoQueFalla(Exception falla) : IConteoDePcs
    {
        public bool Fallar { get; set; }

        public Task<int> ContarAsync(IReadOnlyCollection<Guid> sucursales, CancellationToken cancelacion) =>
            Fallar ? Task.FromException<int>(falla) : Task.FromResult(0);
    }

    private sealed class FallaDeBaseFicticia() : DbException("error ficticio de la base");
}
