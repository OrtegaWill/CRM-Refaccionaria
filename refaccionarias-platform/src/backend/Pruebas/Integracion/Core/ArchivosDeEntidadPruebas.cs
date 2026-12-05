using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// DEC-212, N-11 (IT-287; enmienda de SPEC-CORE-002, «Archivos»): el archivo es de la entidad a la que se vincula. Si la entidad es de empresa, se ve y se
/// descarga desde cualquier sucursal de la empresa; si es de sucursal, solo desde la que lo subió. Nunca se ve el de otra empresa (BR-CORE-001) y el
/// permiso sigue siendo el de la entidad. El archivo de la otra sucursal se siembra a mano: que llegue ahí es de la sincronización (SPEC-SYN-002, V1).
/// Los datos son ficticios.
/// </summary>
public sealed class ArchivosDeEntidadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    // Literales propios (L4): los nombres de las entidades y permisos de prueba no se toman de las constantes del código.
    private const string DeEmpresa = "pruebat-ficha";
    private const string DeSucursal = "pruebat-documento";
    private const string Leer = "pruebat.archivo.leer";
    private const string Cargar = "pruebat.archivo.cargar";

    private static readonly Guid EntidadId = Guid.Parse("00000000-0000-7000-8000-0000000002a7");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 2, 8, 7];

    private readonly string _carpeta = Directory.CreateTempSubdirectory("plataforma-archivos-it287-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    private Task<EscenarioDeSesion> EscenarioAsync() =>
        EscenarioTransversal.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600", ["Plataforma:Archivos:Ruta"] = _carpeta });

    /// <summary>Siembra un archivo, con su contenido en disco, subido en la empresa y sucursal dadas y vinculado a la entidad.</summary>
    private async Task<Guid> SembrarAsync(EscenarioDeSesion e, Guid empresaId, Guid sucursalId, string entidad, Guid entidadId)
    {
        var id = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO core_archivo (id, empresa_id, sucursal_id, nombre, tipo, tamano, resumen, creado_en) VALUES "
            + $"(UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresaId}'), UUID_TO_BIN('{sucursalId}'), 'sembrado.png', 'image/png', 11, UNHEX(REPEAT('cd', 32)), UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO core_archivo_vinculo (id, archivo_id, entidad, entidad_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{id}'), '{entidad}', UUID_TO_BIN('{entidadId}'), UTC_TIMESTAMP(3))");
        // También en la carpeta de la empresa de la sesión: así el 404 del archivo de otra empresa lo da el filtro de empresa, no la falta del contenido.
        foreach (var empresa in new[] { empresaId, EscenarioDeSesion.EmpresaId }.Distinct())
        {
            var carpeta = Path.Combine(_carpeta, empresa.ToString("N"));
            _ = Directory.CreateDirectory(carpeta);
            await File.WriteAllBytesAsync(Path.Combine(carpeta, id.ToString("N")), Png);
        }

        return id;
    }

    /// <summary>Tres archivos de la misma entidad: de la sucursal de la sesión, de otra sucursal de la empresa y de otra empresa.</summary>
    private async Task<(Guid Propio, Guid OtraSucursal, Guid OtraEmpresa)> TresAsync(EscenarioDeSesion e, string entidad, Guid entidadId) =>
        (await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, entidad, entidadId),
         await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, entidad, entidadId),
         await SembrarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, entidad, entidadId));

    private static async Task<string[]> ListarAsync(EscenarioDeSesion e, string token, string entidad, Guid entidadId)
    {
        var r = await e.ObtenerAsync($"/api/v1/core/archivos?entidad={entidad}&entidadId={entidadId}", token);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return [.. r.Cuerpo.EnumerateArray().Select(x => x.GetProperty("id").GetString()!).Order(StringComparer.Ordinal)];
    }

    private static async Task<HttpStatusCode> DescargarAsync(EscenarioDeSesion e, string token, Guid id) =>
        (await e.ObtenerAsync($"/api/v1/core/archivos/{id}", token)).Estado;

    private static string[] Ordenados(params Guid[] ids) => [.. ids.Select(i => i.ToString()).Order(StringComparer.Ordinal)];

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N11_el_archivo_de_una_entidad_de_empresa_se_ve_y_se_descarga_desde_otra_sucursal_de_la_empresa()
    {
        using var e = await EscenarioAsync();
        var (_, _, token) = await e.AdminCore002Async();
        var (propio, otraSucursal, otraEmpresa) = await TresAsync(e, DeEmpresa, EntidadId);

        Assert.Equal(Ordenados(propio, otraSucursal), await ListarAsync(e, token, DeEmpresa, EntidadId));
        Assert.Equal(HttpStatusCode.OK, await DescargarAsync(e, token, propio));
        Assert.Equal(HttpStatusCode.OK, await DescargarAsync(e, token, otraSucursal));

        // BR-CORE-001: el de otra empresa no existe para esta sesión, aunque la entidad sea de empresa.
        Assert.Equal(HttpStatusCode.NotFound, await DescargarAsync(e, token, otraEmpresa));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N11_el_archivo_de_una_entidad_de_sucursal_solo_se_ve_en_la_suya_y_el_de_otra_empresa_responde_404()
    {
        using var e = await EscenarioAsync();
        var (_, _, token) = await e.AdminCore002Async();
        var (propio, otraSucursal, otraEmpresa) = await TresAsync(e, DeSucursal, EntidadId);

        Assert.Equal(Ordenados(propio), await ListarAsync(e, token, DeSucursal, EntidadId));
        Assert.Equal(HttpStatusCode.OK, await DescargarAsync(e, token, propio));
        Assert.Equal(HttpStatusCode.NotFound, await DescargarAsync(e, token, otraSucursal));
        Assert.Equal(HttpStatusCode.NotFound, await DescargarAsync(e, token, otraEmpresa));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_N11_sin_el_permiso_de_la_entidad_el_archivo_de_empresa_de_otra_sucursal_se_niega()
    {
        using var e = await EscenarioAsync();
        var (_, sinLectura) = await e.UsuarioConLimitesAsync("solocarga", (Cargar, null));
        var (_, conLectura) = await e.UsuarioConLimitesAsync("lectora", (Leer, null));
        var otraSucursal = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, DeEmpresa, EntidadId);

        Assert.Equal(HttpStatusCode.Forbidden, await DescargarAsync(e, sinLectura, otraSucursal));
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/core/archivos?entidad={DeEmpresa}&entidadId={EntidadId}", sinLectura)).Estado);
        Assert.Equal(HttpStatusCode.OK, await DescargarAsync(e, conLectura, otraSucursal));
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_212_N11_conceptos_y_terceros_son_de_empresa_su_archivo_de_otra_sucursal_se_ve_y_el_de_otra_empresa_no()
    {
        using var e = await EscenarioAsync();
        _ = await e.CrearUsuarioConRolAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, .. EscenarioTerceros.Todos]);
        var admin = await e.TokenDeAsync("admin");
        _ = await e.CrearUsuarioConRolAsync("lector", ["cat.producto.consultar", "ter.tercero.editar"]);
        var lector = await e.TokenDeAsync("lector");
        var concepto = Guid.Parse(await e.ConceptoOkAsync(admin, await e.UnidadAsync(admin), "IT287-1"));
        var tercero = Guid.Parse(await e.TerceroOkAsync(admin, "Cliente Ficticio IT-287"));

        foreach (var (entidad, id) in new[] { ("cat_concepto", concepto), ("ter_tercero", tercero) })
        {
            var (propio, otraSucursal, otraEmpresa) = await TresAsync(e, entidad, id);

            Assert.Equal(Ordenados(propio, otraSucursal), await ListarAsync(e, lector, entidad, id));
            Assert.Equal(HttpStatusCode.OK, await DescargarAsync(e, lector, otraSucursal));
            Assert.Equal(HttpStatusCode.NotFound, await DescargarAsync(e, lector, otraEmpresa));
        }
    }
}
