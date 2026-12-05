using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// SPEC-CORE-002 §5.1, precisada con DEC-220 (BR-CORE-001, BR-CORE-003): la bitácora solo muestra las sucursales donde se tiene
/// <c>core.bitacora.consultar</c>, las entradas sin sucursal siguen visibles y el costo se abre con el permiso de la sucursal de cada
/// registro. Importes ficticios con decimales distintivos.
/// </summary>
public sealed class BitacoraEntreSucursalesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Uno = "2417.63";
    private const string Dos = "3862.19";
    private const string SinSucursal = "5193.47";

    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    /// <summary>
    /// Con la regla vigente <c>core.bitacora.consultar</c> exige alcance de empresa (DEC-099), así que nadie lo tiene en una sola
    /// sucursal. Para comprobar el filtro de DEC-220 se sustituye esa exigencia, solo para ese permiso y solo en la prueba.
    /// </summary>
    private sealed class BitacoraPorSucursal : IPermisosDeAdministracion
    {
        public bool ExigeAlcanceDeEmpresa(string permiso) =>
            permiso != PermisosDeCore.BitacoraConsultar && PermisosDeCore.ExigeAlcanceDeEmpresa(permiso);
    }

    private Task<EscenarioDeSesion> EscenarioAsync(bool bitacoraPorSucursal = false) => EscenarioDeSesion.CrearAsync(
        MySql, RutaDeMigracionesDelProducto, Ajustes,
        servicios: bitacoraPorSucursal ? s => s.AddSingleton<IPermisosDeAdministracion>(new BitacoraPorSucursal()) : null);

    [Theory(Timeout = 120_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DEC_220_BR_CORE_003_el_costo_se_ve_segun_el_permiso_en_la_sucursal_de_cada_registro_y_no_en_la_de_la_sesion(bool costoEnLaDeLaSesion)
    {
        using var e = await EscenarioAsync();
        var (usuario, _) = await e.CrearUsuarioConRolAsync("auditor", [PermisosDeCore.BitacoraConsultar]);
        await ConcederEnSucursalAsync(
            e, usuario.Id, "costos", PermisosDeCatalogo.CostoConsultar,
            costoEnLaDeLaSesion ? EscenarioDeSesion.SucursalId : EscenarioDeSesion.OtraSucursalId);
        await SembrarAsync(e);

        var r = await ConsultarAsync(e, await e.TokenDeAsync("auditor"));

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(3, r.Cuerpo.GetProperty("total").GetInt32());
        var costos = Costos(r.Cuerpo);
        Assert.Equal(costoEnLaDeLaSesion ? Uno : "[oculto]", costos[EscenarioDeSesion.SucursalId.ToString()]);
        Assert.Equal(costoEnLaDeLaSesion ? "[oculto]" : Dos, costos[EscenarioDeSesion.OtraSucursalId.ToString()]);
        // El registro sin sucursal se sigue evaluando con la sucursal de la sesión.
        Assert.Equal(costoEnLaDeLaSesion ? SinSucursal : "[oculto]", costos[string.Empty]);
        Assert.DoesNotContain(costoEnLaDeLaSesion ? Dos : Uno, r.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_220_BR_CORE_001_solo_aparecen_las_sucursales_con_el_permiso_y_las_entradas_sin_sucursal()
    {
        using var e = await EscenarioAsync(bitacoraPorSucursal: true);
        _ = await e.CrearUsuarioConRolAsync("auditor", [PermisosDeCore.BitacoraConsultar], TipoDeAlcance.Sucursal);
        await SembrarAsync(e);
        var token = await e.TokenDeAsync("auditor");

        var r = await ConsultarAsync(e, token);
        var segunda = await ConsultarAsync(e, token, "&tamano=1&pagina=2");

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(
            new[] { string.Empty, EscenarioDeSesion.SucursalId.ToString() }.Order(StringComparer.Ordinal),
            Costos(r.Cuerpo).Keys.Order(StringComparer.Ordinal));
        Assert.Equal(2, r.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, segunda.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, segunda.Cuerpo.GetProperty("datos").GetArrayLength());
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_220_con_alcance_de_empresa_se_ven_todas_sus_sucursales_tambien_las_dadas_de_baja_y_ninguna_de_otra_empresa()
    {
        using var e = await EscenarioAsync();
        _ = await e.CrearUsuarioConRolAsync("auditor", [PermisosDeCore.BitacoraConsultar]);
        await SembrarAsync(e);
        await e.EjecutarAsync($"UPDATE core_sucursal SET estado = 'baja' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')");
        await InsertarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, "7731.29");

        var r = await ConsultarAsync(e, await e.TokenDeAsync("auditor"));

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(3, r.Cuerpo.GetProperty("total").GetInt32());
        Assert.Contains(EscenarioDeSesion.OtraSucursalId.ToString(), Costos(r.Cuerpo).Keys);
        Assert.DoesNotContain(EscenarioDeSesion.SucursalDeOtraEmpresaId.ToString(), Costos(r.Cuerpo).Keys);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_099_el_permiso_de_bitacora_asignado_solo_en_una_sucursal_sigue_sin_abrir_la_consulta()
    {
        using var e = await EscenarioAsync();
        _ = await e.CrearUsuarioConRolAsync("auditor", [PermisosDeCore.BitacoraConsultar], TipoDeAlcance.Sucursal);

        var r = await ConsultarAsync(e, await e.TokenDeAsync("auditor"));

        Assert.True(r.Estado == HttpStatusCode.Forbidden, r.Texto);
    }

    private static async Task ConcederEnSucursalAsync(EscenarioDeSesion e, Guid usuarioId, string rol, string permiso, Guid sucursalId)
    {
        var creado = await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, new DatosDeRol(rol, [new ConcesionSolicitada(permiso, null)]),
            SolicitanteDePrueba.Con([permiso]), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(creado.EsCorrecto, creado.Error?.Mensaje);
        var asignado = await e.EnOperacionAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, usuarioId, creado.Valor.Id, TipoDeAlcance.Sucursal, sucursalId,
            SolicitanteDePrueba.Con([permiso]), OrigenDelCambio.Anonimo, CancellationToken.None));
        Assert.True(asignado.EsCorrecto, asignado.Error?.Mensaje);
    }

    /// <summary>Tres registros de la empresa de la sesión: uno por sucursal y uno sin sucursal.</summary>
    private static async Task SembrarAsync(EscenarioDeSesion e)
    {
        await InsertarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, Uno);
        await InsertarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, Dos);
        await InsertarAsync(e, EscenarioDeSesion.EmpresaId, null, SinSucursal);
    }

    private static Task InsertarAsync(EscenarioDeSesion e, Guid empresaId, Guid? sucursalId, string costo)
    {
        var sucursal = sucursalId is { } s ? $"UUID_TO_BIN('{s}')" : "NULL";
        var momento = e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        return e.EjecutarAsync(
            "INSERT INTO core_bitacora (id, empresa_id, sucursal_id, entidad, entidad_id, accion, valores_nuevos, correlacion, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{empresaId}'), {sucursal}, 'prueba_de_alcance', UUID_TO_BIN(UUID()), 'cambio', "
            + $"JSON_OBJECT('costoReferencia', '{costo}', 'de', '{sucursalId?.ToString() ?? string.Empty}'), 'prueba', '{momento}')");
    }

    private static Task<RespuestaHttp> ConsultarAsync(EscenarioDeSesion e, string token, string paginacion = "&tamano=50") => e.ObtenerAsync(
        $"/api/v1/core/bitacora?desde={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(-1).ToString("O"))}"
        + $"&hasta={Uri.EscapeDataString(e.Reloj.Ahora.AddDays(1).ToString("O"))}&entidad=prueba_de_alcance{paginacion}",
        token);

    /// <summary>El costo entregado de cada registro, por la sucursal anotada en él (vacía: sin sucursal).</summary>
    private static Dictionary<string, string> Costos(JsonElement cuerpo) => cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(
        r => r.GetProperty("valoresNuevos").GetProperty("de").GetString()!,
        r => r.GetProperty("valoresNuevos").GetProperty("costoReferencia").GetString()!);
}
