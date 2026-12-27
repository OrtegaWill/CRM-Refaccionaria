using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-995 (BR-CORE-001, BR-CORE-002; SPEC-POS-001 §5.1): una venta en espera de una sucursal no se lista, no se lee ni se recupera desde otra sucursal ni desde otra empresa. Literales del contrato
/// escritos aquí (L4); datos ficticios. El caso de la empresa usa una fila con la empresa ajena y la sucursal propia, para que el filtro de sucursal no esconda al de empresa.
/// </summary>
public sealed class VentaEnEsperaAlcancePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/pos/ventas-espera";
    private const string EtiquetaDeA = "Cliente de la sucursal A";

    private static object Cuerpo(Guid id, string etiqueta, Guid producto) => new
    {
        id,
        etiqueta,
        lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = producto, codigo = "ATO-1", nombre = "Pieza ficticia", cantidad = 2m } },
    };

    private static async Task<(MarcoDeCobro M, Guid Id, string DeB)> PrepararAsync(MySqlDesechable mysql, string migraciones)
    {
        var m = await MarcoDeCobro.CrearAsync(mysql, migraciones);
        var deB = await m.E.UsuarioEnLaSegundaSucursalAsync("cajero-b", "ven.venta.crear");
        var id = Guid.CreateVersion7();
        var crea = await m.E.PublicarAsync(Ruta, m.Cajero, Cuerpo(id, EtiquetaDeA, Guid.Parse(m.Producto)));
        Assert.True(crea.Estado == HttpStatusCode.Created, crea.Texto);
        return (m, id, deB);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_002_PS_10_una_venta_en_espera_de_una_sucursal_no_se_lista_ni_se_lee_ni_se_recupera_desde_otra_sucursal()
    {
        var (m, id, deB) = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var libera = m;
        var e = m.E;

        // Control: otra terminal de la misma sucursal la ve, la lee y la lista.
        var propiaLista = await e.ObtenerAsync(Ruta, m.Otro);
        Assert.Equal(1, propiaLista.Cuerpo.GetProperty("total").GetInt32());
        var propia = await e.ObtenerAsync($"{Ruta}/{id}", m.Otro);
        Assert.True(propia.Estado == HttpStatusCode.OK, propia.Texto);
        Assert.Equal(EtiquetaDeA, propia.Propiedad("etiqueta"));

        // (a) la lista de la otra sucursal está vacía; (b) leerla da 404; (c) recuperarla da 404.
        var lista = await e.DesdeLaSegundaAsync(HttpMethod.Get, Ruta, deB);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
        Assert.Equal(0, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.DoesNotContain(EtiquetaDeA, lista.Texto, StringComparison.Ordinal);
        var lee = await e.DesdeLaSegundaAsync(HttpMethod.Get, $"{Ruta}/{id}", deB);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (lee.Estado, lee.Codigo));
        Assert.DoesNotContain(EtiquetaDeA, lee.Texto, StringComparison.Ordinal);
        var recupera = await e.DesdeLaSegundaAsync(HttpMethod.Delete, $"{Ruta}/{id}", deB);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (recupera.Estado, recupera.Codigo));
        Assert.DoesNotContain(EtiquetaDeA, recupera.Texto, StringComparison.Ordinal);

        // (e) reenviar el mismo identificador desde la otra sucursal no la revela ni la pisa.
        var reenvio = await e.DesdeLaSegundaAsync(HttpMethod.Post, Ruta, deB, Cuerpo(id, "Cliente de la sucursal B", Guid.Parse(m.Producto)));
        Assert.False((int)reenvio.Estado is >= 200 and < 300, reenvio.Texto);
        Assert.DoesNotContain(EtiquetaDeA, reenvio.Texto, StringComparison.Ordinal);

        // Nada cambió: la fila sigue siendo de la sucursal A, con su etiqueta, y se recupera desde A una sola vez.
        Assert.Equal(1, await e.ContarAsync("pos_venta_espera"));
        Assert.Equal(1, await e.ContarAsync("pos_venta_espera", $"id = UUID_TO_BIN('{id}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND etiqueta = '{EtiquetaDeA}'"));
        var desdeA = await e.EliminarAsync($"{Ruta}/{id}", m.Cajero);
        Assert.True(desdeA.Estado == HttpStatusCode.OK, desdeA.Texto);
        Assert.Equal(EtiquetaDeA, desdeA.Propiedad("etiqueta"));
        Assert.Equal(0, await e.ContarAsync("pos_venta_espera"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_PS_11_una_venta_en_espera_de_otra_empresa_no_se_lista_ni_se_lee_ni_se_recupera_aunque_comparta_sucursal_o_traiga_la_suya()
    {
        var (m, propia, _) = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        using var libera = m;
        var e = m.E;

        // Dos filas reales de la empresa ajena: una con la sucursal de la sesión (aísla el filtro de empresa) y otra con la sucursal de su empresa.
        var conMiSucursal = Guid.CreateVersion7();
        var conLaSuya = Guid.CreateVersion7();
        const string Ajena = "Cliente de otra empresa";
        foreach (var (fila, sucursal) in new[] { (conMiSucursal, EscenarioDeSesion.SucursalId), (conLaSuya, EscenarioDeSesion.SucursalDeOtraEmpresaId) })
        {
            await e.EjecutarAsync(
                "INSERT INTO pos_venta_espera (id, empresa_id, sucursal_id, etiqueta, contenido, creado_en) VALUES "
                + $"(UUID_TO_BIN('{fila}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{sucursal}'), '{Ajena}', '[]', UTC_TIMESTAMP(3))");
        }

        // Control: la propia sí se lista y se lee.
        var lista = await e.ObtenerAsync(Ruta, m.Cajero);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.DoesNotContain(Ajena, lista.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Ruta}/{propia}", m.Cajero)).Estado);

        foreach (var ajena in new[] { conMiSucursal, conLaSuya })
        {
            var lee = await e.ObtenerAsync($"{Ruta}/{ajena}", m.Cajero);
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (lee.Estado, lee.Codigo));
            Assert.DoesNotContain(Ajena, lee.Texto, StringComparison.Ordinal);
            var recupera = await e.EliminarAsync($"{Ruta}/{ajena}", m.Cajero);
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (recupera.Estado, recupera.Codigo));

            // (e) reenviar su identificador no la revela.
            var reenvio = await e.PublicarAsync(Ruta, m.Cajero, Cuerpo(ajena, "Cliente propio", Guid.Parse(m.Producto)));
            Assert.False((int)reenvio.Estado is >= 200 and < 300, reenvio.Texto);
            Assert.DoesNotContain(Ajena, reenvio.Texto, StringComparison.Ordinal);
            Assert.Equal(1, await e.ContarAsync("pos_venta_espera", $"id = UUID_TO_BIN('{ajena}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') AND etiqueta = '{Ajena}'"));
        }

        Assert.Equal(3, await e.ContarAsync("pos_venta_espera"));
    }
}
