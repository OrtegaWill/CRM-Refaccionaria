using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-765 (SPEC-SYN-004 §5.1, §5.3 y §7; CP-SYN-110): el tope «usuarios» por empresa y por sucursal al reactivar un usuario y al darle su primer rol.
/// Las llaves se generan al correr; literales propios (L4); datos ficticios. El administrador de la prueba tiene rol de alcance empresa (uno):
/// cuenta en la empresa uno y en sus sucursales S1 y S2.
/// </summary>
public sealed class TopesDeUsuariosPorLugarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string Tope = "core.licencia.tope_alcanzado";
    private static readonly Guid Org = EscenarioDeSesion.OrganizacionId;
    private static readonly DateTimeOffset Emision = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);

    private readonly ECDsa _raiz = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa _emisora = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly string _archivos = Directory.CreateTempSubdirectory("it765-").FullName;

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
            "admin-it765", [PermisosDeCore.ParametroEditar, PermisosDeCore.ModuloHabilitar, EscenarioSincronizacion.Permiso]);
        return (e, await e.TokenDeAsync("admin-it765"));
    }

    private static string Derecho(string tipo, string codigo, int? valor, string nivel, Guid id, string desde = "2026-11-01", string? hasta = null) =>
        "{\"tipo\":\"" + tipo + "\",\"codigo\":\"" + codigo + "\"" + (tipo == "modulo" ? string.Empty : ",\"valor\":" + (valor?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"))
        + ",\"alcance\":{\"nivel\":\"" + nivel + "\",\"id\":\"" + id + "\"},\"modalidad\":\"renta\",\"desde\":\"" + desde + "\""
        + (hasta is null ? string.Empty : ",\"hasta\":\"" + hasta + "\"") + ",\"graciaDias\":0}";

    private static string Firmado(byte[] datos, ECDsa llave) =>
        "{\"documento\":\"" + Base64Url.EncodeToString(datos) + "\",\"firma\":\""
        + Base64Url.EncodeToString(llave.SignData(datos, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) + "\"}";

    private string Archivo(long numero, string emitida, params string[] derechos)
    {
        var documento = "{\"formato\":1,\"licenciaId\":\"" + Guid.NewGuid() + "\",\"numero\":" + numero + ",\"organizacionId\":\"" + Org
            + "\",\"emitidaEn\":\"" + emitida + "T00:00:00Z\",\"horaDeEmision\":\"" + emitida + "T00:00:00Z\",\"derechos\":[" + string.Join(",", derechos)
            + "],\"contacto\":\"Soporte ficticio 765\"}";
        var llave = Firmado(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            formato = 1,
            llaveId = "emision-it765",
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

    private static string Usuarios(int valor, string nivel, Guid id) => Derecho("limite", "usuarios", valor, nivel, id);

    private static Task<Resultado<UsuarioDto>> ReactivarAsync(EscenarioDeSesion e, Guid id) =>
        e.EnOperacionAsync(s => s.GetRequiredService<ReactivarUsuario>().EjecutarAsync(
            Org, EscenarioDeSesion.EmpresaId, id, OrigenDelCambio.Anonimo, CancellationToken.None));

    private static Task<Resultado<UsuarioDto>> ReactivarDeOtraEmpresaAsync(EscenarioDeSesion e, Guid id) =>
        e.EnOperacionAsync(s => s.GetRequiredService<ReactivarUsuario>().EjecutarAsync(
            Org, EscenarioDeSesion.OtraEmpresaId, id, OrigenDelCambio.Anonimo, CancellationToken.None));

    private static async Task DesactivarAsync(EscenarioDeSesion e, UsuarioDto usuario, Guid empresa)
    {
        var r = await e.EnOperacionAsync(s => s.GetRequiredService<DesactivarUsuario>().EjecutarAsync(
            Org, empresa, usuario.Id, OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
    }

    private static Task<long> DesactivadosAsync(EscenarioDeSesion e, Guid id) =>
        e.ContarAsync("core_usuario", $"id = UUID_TO_BIN('{id}') AND estado = 'desactivado'");

    private static Task<UsuarioDto> EnSucursalAsync(EscenarioDeSesion e, string nombre, Guid sucursal) =>
        e.CrearUsuarioAsync(nombre, alcance: TipoDeAlcance.Sucursal, alcanceId: sucursal);

    private static async Task<UsuarioDto> EnOtraEmpresaAsync(EscenarioDeSesion e, string nombre) =>
        await e.CrearUsuarioAsync(
            nombre, alcance: TipoDeAlcance.Sucursal, alcanceId: EscenarioDeSesion.SucursalDeOtraEmpresaId, empresaDelRol: EscenarioDeSesion.OtraEmpresaId);

    private static void AssertTope(Resultado<UsuarioDto> r, string tope, string usados)
    {
        Assert.Equal(Tope, r.Error?.Codigo);
        Assert.Equal(["usuarios", tope, usados], r.Error!.Detalle.Take(3).Select(d => d.Mensaje));
    }

    // ---- casos ----

    [Fact(Timeout = 180_000)]
    public async Task CP_SYN_110_IT765_reactivar_con_tope_de_empresa_limita_a_esa_empresa_y_subirlo_deja_pasar()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        var deA = await EnSucursalAsync(e, "a-765", EscenarioDeSesion.SucursalId);
        var deB = await EnOtraEmpresaAsync(e, "b-765");
        await DesactivarAsync(e, deA, EscenarioDeSesion.EmpresaId);
        await DesactivarAsync(e, deB, EscenarioDeSesion.OtraEmpresaId);

        // Cuenta solo el administrador en la empresa uno (1): con tope 1 el de A no vuelve; el de B no tiene tope propio.
        await InstalarAsync(e, admin, 7, Usuarios(1, "empresa", EscenarioDeSesion.EmpresaId));
        var llenaA = await ReactivarAsync(e, deA.Id);
        AssertTope(llenaA, "1", "1");
        Assert.Equal(1, await DesactivadosAsync(e, deA.Id));
        var deOtra = await ReactivarDeOtraEmpresaAsync(e, deB.Id);
        Assert.True(deOtra.EsCorrecto, deOtra.Error?.Mensaje);

        await InstalarAsync(e, admin, 8, Usuarios(2, "empresa", EscenarioDeSesion.EmpresaId));
        var sube = await ReactivarAsync(e, deA.Id);
        Assert.True(sube.EsCorrecto, sube.Error?.Mensaje);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_SYN_110_IT765_reactivar_con_tope_de_sucursal_limita_a_esa_sucursal_y_subirlo_deja_pasar()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        var enS1 = await EnSucursalAsync(e, "s1-765", EscenarioDeSesion.SucursalId);
        var enS2 = await EnSucursalAsync(e, "s2-765", EscenarioDeSesion.OtraSucursalId);
        await DesactivarAsync(e, enS1, EscenarioDeSesion.EmpresaId);
        await DesactivarAsync(e, enS2, EscenarioDeSesion.EmpresaId);

        await InstalarAsync(e, admin, 7, Usuarios(1, "sucursal", EscenarioDeSesion.SucursalId));
        var llena = await ReactivarAsync(e, enS1.Id);
        AssertTope(llena, "1", "1");
        Assert.Equal(1, await DesactivadosAsync(e, enS1.Id));
        var otra = await ReactivarAsync(e, enS2.Id);
        Assert.True(otra.EsCorrecto, otra.Error?.Mensaje);

        await InstalarAsync(e, admin, 8, Usuarios(2, "sucursal", EscenarioDeSesion.SucursalId));
        var sube = await ReactivarAsync(e, enS1.Id);
        Assert.True(sube.EsCorrecto, sube.Error?.Mensaje);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_SYN_110_IT765_el_primer_rol_pasa_por_el_tope_de_la_sucursal_donde_se_asigna()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        var uno = await e.CrearUsuarioAsync("uno-765", alcance: null);
        var dos = await e.CrearUsuarioAsync("dos-765", alcance: null);
        var rol = await RolAsync(e, "rol-765");
        await InstalarAsync(e, admin, 7, Usuarios(1, "sucursal", EscenarioDeSesion.SucursalId));

        var llena = await AsignarAsync(e, uno.Id, rol, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var otra = await AsignarAsync(e, dos.Id, rol, TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId);

        Assert.Equal(Tope, llena.Error?.Codigo);
        Assert.Equal(["usuarios", "1", "1"], llena.Error!.Detalle.Take(3).Select(d => d.Mensaje));
        Assert.Equal(0, await e.ContarAsync("core_asignacion_rol", $"usuario_id = UUID_TO_BIN('{uno.Id}')"));
        Assert.True(otra.EsCorrecto, otra.Error?.Mensaje);

        await InstalarAsync(e, admin, 8, Usuarios(2, "sucursal", EscenarioDeSesion.SucursalId));
        var sube = await AsignarAsync(e, uno.Id, rol, TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        Assert.True(sube.EsCorrecto, sube.Error?.Mensaje);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_SYN_110_IT765_con_topes_en_varios_niveles_se_cumplen_todos()
    {
        var (e, admin) = await EscenarioAsync();
        using var _ = e;
        var enS1 = await EnSucursalAsync(e, "varios-765", EscenarioDeSesion.SucursalId);
        await DesactivarAsync(e, enS1, EscenarioDeSesion.EmpresaId);

        // Organización holgada, sucursal llena.
        await InstalarAsync(e, admin, 7, Usuarios(5, "organizacion", Org), Usuarios(1, "sucursal", EscenarioDeSesion.SucursalId));
        AssertTope(await ReactivarAsync(e, enS1.Id), "1", "1");

        // Sucursal holgada, organización llena (cuenta solo el administrador).
        await InstalarAsync(e, admin, 8, Usuarios(1, "organizacion", Org), Usuarios(5, "sucursal", EscenarioDeSesion.SucursalId));
        AssertTope(await ReactivarAsync(e, enS1.Id), "1", "1");
        Assert.Equal(1, await DesactivadosAsync(e, enS1.Id));

        // Los dos holgados.
        await InstalarAsync(e, admin, 9, Usuarios(5, "organizacion", Org), Usuarios(5, "sucursal", EscenarioDeSesion.SucursalId));
        var pasa = await ReactivarAsync(e, enS1.Id);
        Assert.True(pasa.EsCorrecto, pasa.Error?.Mensaje);
    }

    private static async Task<Guid> RolAsync(EscenarioDeSesion e, string nombre) =>
        (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            Org, EscenarioDeSesion.EmpresaId, new DatosDeRol(nombre, null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor.Id;

    private static Task<Resultado<AsignacionRolDto>> AsignarAsync(EscenarioDeSesion e, Guid usuario, Guid rol, TipoDeAlcance tipo, Guid alcance) =>
        e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            Org, EscenarioDeSesion.EmpresaId, usuario, rol, tipo, alcance, SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None));
}
