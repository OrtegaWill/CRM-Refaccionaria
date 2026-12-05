using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-087, contrato K12 (SPEC-TAL-001 §6.1 punto 7): <see cref="IArchivosVinculados"/> devuelve los archivos pedidos que existen, están vinculados a esa
/// entidad y son de la empresa de la sesión y, salvo que la entidad se declare de empresa (DEC-212), de su sucursal (BR-CORE-001, BR-CORE-002).
/// Los datos son ficticios.
/// </summary>
public sealed class ArchivosVinculadosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string Entidad = "pruebat-documento";

    // Literales propios (L4): una entidad declarada de empresa y una que ningún módulo declara.
    private const string DeEmpresa = "pruebat-ficha";
    private const string SinDeclarar = "pruebat-nadie";

    private static readonly Guid Documento = Guid.Parse("00000000-0000-7000-8000-0000000000e1");
    private static readonly Guid OtroDocumento = Guid.Parse("00000000-0000-7000-8000-0000000000e2");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 7, 6, 5];

    private readonly string _carpeta = Directory.CreateTempSubdirectory("plataforma-vinculados-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    private async Task<(EscenarioDeSesion E, string Token, Guid UsuarioId)> EscenarioAsync()
    {
        var e = await EscenarioTransversal.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Archivos:Ruta"] = _carpeta });
        var (usuario, _, token) = await e.AdminCore002Async();
        return (e, token, usuario.Id);
    }

    private static async Task<IReadOnlyList<ArchivoVinculado>> ObtenerAsync(EscenarioDeSesion e, string token, string entidad, Guid entidadId, params Guid[] ids) =>
        (await e.ComoAsync(token, async s => Resultado.Correcto(await s.GetRequiredService<IArchivosVinculados>().ObtenerAsync(entidad, entidadId, ids, CancellationToken.None)))).Valor;

    private static async Task<Guid> CargarAsync(EscenarioDeSesion e, string token, string nombre, Guid entidadId)
    {
        var r = await e.ComoAsync(token, s => s.GetRequiredService<AdministrarArchivos>().GuardarAsync(nombre, "image/png", new MemoryStream(Png), Entidad, entidadId, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        return r.Valor.Id;
    }

    /// <summary>Siembra un archivo vinculado al documento, como la entidad y con la empresa y sucursal que se pidan.</summary>
    private static async Task<Guid> SembrarAsync(EscenarioDeSesion e, Guid empresaId, Guid sucursalId, string entidad = Entidad)
    {
        var id = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO core_archivo (id, empresa_id, sucursal_id, nombre, tipo, tamano, resumen, creado_en) VALUES "
            + $"(UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresaId}'), UUID_TO_BIN('{sucursalId}'), 'ajeno.png', 'image/png', 4, UNHEX(REPEAT('ab', 32)), UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO core_archivo_vinculo (id, archivo_id, entidad, entidad_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{id}'), '{entidad}', UUID_TO_BIN('{Documento}'), UTC_TIMESTAMP(3))");
        return id;
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT087_K12_devuelve_los_datos_de_los_archivos_vinculados_a_la_entidad_pedida()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;
        var momento = e.Reloj.Ahora;
        var uno = await CargarAsync(e, token, "firma.png", Documento);

        var archivo = Assert.Single(await ObtenerAsync(e, token, Entidad, Documento, uno));

        Assert.Equal(uno, archivo.Id);
        Assert.Equal("firma.png", archivo.Nombre);
        Assert.Equal("image/png", archivo.Tipo);
        Assert.Equal(11, archivo.Tamano);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Png)), archivo.Resumen);
        Assert.Equal(momento, archivo.CreadoEn, TimeSpan.FromMilliseconds(1));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT087_K12_solo_salen_los_pedidos_que_existen_y_estan_vinculados_a_esa_entidad_sin_repetir()
    {
        var (e, token, usuarioId) = await EscenarioAsync();
        using var _e = e;
        var uno = await CargarAsync(e, token, "uno.png", Documento);
        var dos = await CargarAsync(e, token, "dos.png", Documento);
        _ = await CargarAsync(e, token, "no-pedido.png", Documento);
        var deOtro = await CargarAsync(e, token, "otro.png", OtroDocumento);
        var sinVinculo = (await e.ComoAsync(token, async s => Resultado.Correcto(await s.GetRequiredService<IArchivosGenerados>().GuardarAsync(
            EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, usuarioId, new MemoryStream(Png), "suelto.csv", "text/csv", CancellationToken.None)))).Valor;
        // Un segundo vínculo del mismo archivo con la misma entidad no lo repite en la respuesta.
        await e.EjecutarAsync(
            "INSERT INTO core_archivo_vinculo (id, archivo_id, entidad, entidad_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{uno}'), '{Entidad}', UUID_TO_BIN('{Documento}'), UTC_TIMESTAMP(3))");

        var leidos = await ObtenerAsync(e, token, Entidad, Documento, uno, uno, dos, deOtro, sinVinculo, Guid.CreateVersion7());

        Assert.Equal(new[] { uno, dos }.Order(), leidos.Select(a => a.Id).Order());
        Assert.Empty(await ObtenerAsync(e, token, "pruebat-otra", Documento, uno));
        Assert.Empty(await ObtenerAsync(e, token, "PRUEBAT-DOCUMENTO", Documento, uno));
        Assert.Empty(await ObtenerAsync(e, token, Entidad, Documento));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_no_salen_los_archivos_de_otra_empresa_ni_de_otra_sucursal()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;
        var propio = await CargarAsync(e, token, "propio.png", Documento);
        var otraSucursal = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);

        // Con la sucursal propia a propósito: así el filtro de empresa se prueba por sí solo.
        var otraEmpresa = await SembrarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId);

        var leidos = await ObtenerAsync(e, token, Entidad, Documento, propio, otraSucursal, otraEmpresa);

        Assert.Equal([propio], leidos.Select(a => a.Id));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_de_una_entidad_de_empresa_salen_los_de_otra_sucursal_y_nunca_los_de_otra_empresa()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;
        var propio = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, DeEmpresa);
        var otraSucursal = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, DeEmpresa);
        var otraEmpresa = await SembrarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, DeEmpresa);

        // BR-CORE-001: también con la sucursal propia, para que el filtro de empresa se pruebe por sí solo.
        var otraEmpresaMismaSucursal = await SembrarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId, DeEmpresa);

        var leidos = await ObtenerAsync(e, token, DeEmpresa, Documento, propio, otraSucursal, otraEmpresa, otraEmpresaMismaSucursal);

        Assert.Equal(new[] { propio, otraSucursal }.Order(), leidos.Select(a => a.Id).Order());
    }

    [Theory(Timeout = 120_000)]
    [InlineData(Entidad)]
    [InlineData(SinDeclarar)]
    public async Task DEC_212_de_una_entidad_de_sucursal_o_sin_declarar_solo_salen_los_de_la_sucursal_de_la_sesion(string entidad)
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;
        var propio = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, entidad);
        var otraSucursal = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, entidad);
        var otraEmpresa = await SembrarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId, entidad);

        var leidos = await ObtenerAsync(e, token, entidad, Documento, propio, otraSucursal, otraEmpresa);

        Assert.Equal([propio], leidos.Select(a => a.Id));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT087_K12_mas_de_un_lote_de_identificadores_se_consulta_completo()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;
        var primero = await CargarAsync(e, token, "primero.png", Documento);
        var ultimo = await CargarAsync(e, token, "ultimo.png", Documento);

        var leidos = await ObtenerAsync(e, token, Entidad, Documento, [primero, .. Enumerable.Range(0, 450).Select(_ => Guid.CreateVersion7()), ultimo]);

        Assert.Equal(new[] { primero, ultimo }.Order(), leidos.Select(a => a.Id).Order());
    }
}
