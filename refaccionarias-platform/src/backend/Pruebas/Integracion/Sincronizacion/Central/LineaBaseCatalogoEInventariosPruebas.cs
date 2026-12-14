using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-524 (SPEC-SYN-002 §8.6 pasos 3 a 5; BR-CORE-001; BR-INV-002): la línea base «adoptar» con CORE, CAT e INV reales, de extremo a extremo. El central carga CAT e
/// INV (antes rechazaba toda adopción con «sin_exportador»), recibe las partes en el orden de registro (CORE, SYN, CAT, INV) y compara los totales de cada módulo: si
/// algo no cuadra o un módulo rechaza su carga, no queda nada y se puede repetir. Datos 100 % ficticios; literales propios (L4).
/// </summary>
public sealed class LineaBaseCatalogoEInventariosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string Empresa = EscenarioDeSesion.EmpresaId.ToString();

    private static string Bin(string id) => $"UUID_TO_BIN('{id}')";

    private sealed record Operacion(string Unidad, string ProductoA, string ProductoB);

    /// <summary>Una sucursal enlazada en modo «adoptar» con catálogo y existencias: dos productos, una entrada de cada uno y una venta.</summary>
    private async Task<(SucursalEnlazada Enlace, Operacion Datos)> OperandoAsync()
    {
        var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, sucursal: EscenarioInventarios.Ajustes);
        var s = e.Sucursal;

        // La sucursal operaba antes del enlace: con el enlace vigente, CAT ya no deja escribir (409 syn.dato.lo_administra_el_central). Se aparta el enlace
        // mientras se capturan los datos y se regresa igual.
        var estado = await s.ConsultarEscalarAsync<string>("SELECT estado FROM syn_enlace WHERE vigente = 1");
        await s.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado' WHERE vigente = 1");
        var admin = await s.AdminAsync();
        var bodega = await s.AlmacenAsync(admin, "BODEGA");
        var unidad = await s.UnidadAsync(admin);
        var a = await s.ProductoAsync(admin, unidad, "LBE-A");
        var b = await s.ProductoAsync(admin, unidad, "LBE-B");
        Assert.True((await s.EntradaAsync(admin, a, bodega, 10m, 8.4127m)).EsCorrecto);
        Assert.True((await s.EntradaAsync(admin, b, bodega, 9m, 4.1m)).EsCorrecto);
        Assert.True((await s.SalidaAsync(admin, a, bodega, 3m)).EsCorrecto);
        await s.EjecutarAsync($"UPDATE syn_enlace SET estado = '{estado}' WHERE id = {Bin(e.EnlaceId.ToString())}");
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1"));
        return (e, new Operacion(unidad, a, b));
    }

    private static Task<Resultado<LineaBaseTomada>> TomarAsync(SucursalEnlazada e) =>
        e.EnAlcanceAsync(p => p.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None));

    private static Task<ResultadoDeSubida> SubirAsync(SucursalEnlazada e) =>
        e.EnAlcanceAsync(p => p.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None));

    private static string ConceptosDeLaEmpresa => $"SELECT COUNT(*) FROM cat_concepto WHERE empresa_id = {Bin(Empresa)}";

    private static string Movimientos => $"SELECT COUNT(*) FROM inv_movimiento WHERE sucursal_id = {Bin(EscenarioDeSesion.SucursalId.ToString())}";

    private static string Existencia => $"SELECT CAST(COALESCE(SUM(existencia), 0) * 10000 AS SIGNED) FROM inv_saldo WHERE sucursal_id = {Bin(EscenarioDeSesion.SucursalId.ToString())}";

    [Fact(Timeout = 300_000)]
    public async Task AC_SYN_8_6_01_la_linea_base_con_core_cat_e_inv_se_acepta_y_el_central_queda_con_el_catalogo_y_las_existencias_de_la_sucursal()
    {
        var (e, _) = await OperandoAsync();
        await using var _e = e;
        var tomada = await TomarAsync(e);
        Assert.True(tomada.EsCorrecto, tomada.Error?.Codigo);

        // Las partes van en el orden de registro de los módulos: CORE, después SYN (las PCs, IT-609), CAT y al final INV.
        var orden = await e.Sucursal.ConsultarEscalarAsync<string>(
            "SELECT GROUP_CONCAT(DISTINCT modulo ORDER BY numero SEPARATOR ',') FROM (SELECT modulo, MIN(numero) AS numero FROM syn_linea_base_parte GROUP BY modulo) t");
        Assert.Equal("core,syn,cat,inv", orden);

        var subida = await SubirAsync(e);

        Assert.True(subida.Vuelta == VueltaDeLineaBase.Aceptada, subida.Diferencias);
        Assert.Equal(await e.EnSucursalAsync(ConceptosDeLaEmpresa), await e.EnCentralAsync(ConceptosDeLaEmpresa));
        Assert.Equal(2, await e.EnCentralAsync(ConceptosDeLaEmpresa));
        Assert.Equal(3, await e.EnCentralAsync(Movimientos));
        Assert.Equal(160_000, await e.EnCentralAsync(Existencia));
        Assert.Equal(await e.EnSucursalAsync("SELECT COUNT(*) FROM cat_precio"), await e.EnCentralAsync("SELECT COUNT(*) FROM cat_precio"));
        Assert.Equal(subida.Corte, await e.EnCentralAsync("SELECT recibido_hasta FROM syn_estado_sucursal"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_SYN_8_6_02_si_el_catalogo_no_cuadra_no_se_activa_no_queda_nada_y_repetir_acepta()
    {
        var (e, datos) = await OperandoAsync();
        await using var _e = e;
        _ = await TomarAsync(e);

        // El central ya tiene un producto de la empresa que la sucursal no tiene: los totales de CAT no cuadran.
        const string Extra = "00000000-0000-7000-8000-0000e5240001";
        _ = await e.Central.EjecutarSqlAsync(
            "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"VALUES ({Bin(Extra)}, {Bin(Empresa)}, 'producto', 'LBE-EXTRA', 'Producto ficticio de más', {Bin(datos.Unidad)}, 1, 'activo', UTC_TIMESTAMP(3)); SET FOREIGN_KEY_CHECKS = 1;");

        var rechazada = await SubirAsync(e);

        Assert.Equal(VueltaDeLineaBase.Rechazada, rechazada.Vuelta);
        Assert.Contains("\"modulo\":\"cat\"", rechazada.Diferencias, StringComparison.Ordinal);
        Assert.Contains("\"total\":\"filas.conceptos\"", rechazada.Diferencias, StringComparison.Ordinal);
        Assert.Equal(1, await e.EnCentralAsync(ConceptosDeLaEmpresa));
        Assert.Equal(0, await e.EnCentralAsync(Movimientos));
        Assert.Equal(0, await e.EnCentralAsync("SELECT recibido_hasta FROM syn_estado_sucursal"));

        _ = await e.Central.EjecutarSqlAsync($"DELETE FROM cat_concepto WHERE id = {Bin(Extra)}");
        _ = await TomarAsync(e);
        var aceptada = await SubirAsync(e);
        Assert.True(aceptada.Vuelta == VueltaDeLineaBase.Aceptada, aceptada.Diferencias);
        Assert.Equal(2, await e.EnCentralAsync(ConceptosDeLaEmpresa));
        Assert.Equal(3, await e.EnCentralAsync(Movimientos));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_un_modulo_que_rechaza_su_carga_deja_la_linea_base_rechazada_sin_nada_cargado_y_sin_error_interno()
    {
        var (e, datos) = await OperandoAsync();
        await using var _e = e;
        _ = await TomarAsync(e);

        // En el central, el identificador de la unidad de la sucursal ya es de OTRA empresa: CAT rechaza la parte.
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) "
            + $"VALUES ({Bin(datos.Unidad)}, {Bin(EscenarioDeSesion.OtraEmpresaId.ToString())}, 'AJN', 'Unidad ficticia ajena', 1, UTC_TIMESTAMP(3))");

        var rechazada = await SubirAsync(e);

        Assert.Equal(VueltaDeLineaBase.Rechazada, rechazada.Vuelta);
        Assert.Contains("\"modulo\":\"cat\"", rechazada.Diferencias, StringComparison.Ordinal);
        Assert.Contains("\"total\":\"carga_rechazada\"", rechazada.Diferencias, StringComparison.Ordinal);
        Assert.Equal(0, await e.EnCentralAsync(ConceptosDeLaEmpresa));
        Assert.Equal(0, await e.EnCentralAsync(Movimientos));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'rechazada'"));
        Assert.Equal("Unidad ficticia ajena", (string?)await e.Central.EscalarAsync($"SELECT nombre FROM cat_unidad_medida WHERE id = {Bin(datos.Unidad)}"));
    }
}
