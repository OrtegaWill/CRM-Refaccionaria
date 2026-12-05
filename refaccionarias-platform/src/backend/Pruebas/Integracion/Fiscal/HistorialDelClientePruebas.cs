using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 y SPEC-TER-001 (vista única): la sección «Facturas» del historial del cliente. Solo sus comprobantes, de la empresa y la sucursal de la sesión (BR-CORE-001),
/// con <c>fis.comprobante.consultar</c>, paginada; con FIS deshabilitado va en solo lectura (D-12). Rutas y nombres escritos aquí (L4).
/// </summary>
public sealed class HistorialDelClientePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Ruta(string tercero, string consulta = "") => $"/api/v1/ter/terceros/{tercero}/historial?modulo=fis{consulta}";

    private static List<JsonElement> Secciones(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("secciones").EnumerateArray()];
    }

    private static List<Guid> Ids(JsonElement seccion) => [.. seccion.GetProperty("elementos").EnumerateArray().Select(x => x.GetProperty("id").GetGuid())];

    [Fact(Timeout = 280_000)]
    public async Task BR_CORE_001_la_seccion_Facturas_da_solo_los_comprobantes_del_cliente_en_la_sucursal_con_permiso_paginada_y_sin_FIS_en_solo_lectura()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var primero = await m.ComprobanteAsync();
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var segundo = await m.ComprobanteAsync();
        var otroCliente = await m.E.ClienteAsync(m.T, "Otro Cliente Ficticio");
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "ficha", "ter.tercero.consultar", "fis.comprobante.consultar");

        var seccion = Assert.Single(Secciones(await m.E.ObtenerAsync(Ruta(m.Cliente), quien)));
        Assert.Equal(("fis", "Facturas", 2), (seccion.GetProperty("modulo").GetString(), seccion.GetProperty("titulo").GetString(), seccion.GetProperty("total").GetInt32()));
        Assert.Equal([segundo, primero], Ids(seccion));
        var elemento = seccion.GetProperty("elementos")[0];
        Assert.Equal(("factura", "pendiente", 116m), (elemento.GetProperty("tipo").GetString(), elemento.GetProperty("estado").GetString(), elemento.GetProperty("importe").GetDecimal()));
        Assert.StartsWith("S1F-", elemento.GetProperty("folio").GetString(), StringComparison.Ordinal);

        var pagina = Assert.Single(Secciones(await m.E.ObtenerAsync(Ruta(m.Cliente, "&pagina=2&tamano=1"), quien)));
        Assert.Equal(2, pagina.GetProperty("total").GetInt32());
        Assert.Equal([primero], Ids(pagina));

        var ajena = Assert.Single(Secciones(await m.E.ObtenerAsync(Ruta(otroCliente), quien)));
        Assert.Equal(0, ajena.GetProperty("total").GetInt32());
        Assert.Empty(Ids(ajena));

        // Otra empresa (BR-CORE-001): el comprobante deja de salir aunque conserve cliente y sucursal.
        async Task EmpresaAsync(Guid empresa) => await m.E.EjecutarAsync(
            $"SET FOREIGN_KEY_CHECKS = 0; UPDATE fis_comprobante SET empresa_id = UUID_TO_BIN('{empresa}') WHERE id = UUID_TO_BIN('{primero}'); SET FOREIGN_KEY_CHECKS = 1");
        await EmpresaAsync(EscenarioDeSesion.OtraEmpresaId);
        var deLaEmpresa = Assert.Single(Secciones(await m.E.ObtenerAsync(Ruta(m.Cliente), quien)));
        Assert.Equal(1, deLaEmpresa.GetProperty("total").GetInt32());
        Assert.Equal([segundo], Ids(deLaEmpresa));
        await EmpresaAsync(EscenarioDeSesion.EmpresaId);

        // Rango de fechas: solo lo creado dentro de él.
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET creado_en = '2025-02-15 12:00:00' WHERE id = UUID_TO_BIN('{primero}')");
        var enFebrero = Assert.Single(Secciones(await m.E.ObtenerAsync(Ruta(m.Cliente, "&desde=2025-02-01&hasta=2025-03-01"), quien)));
        Assert.Equal(1, enFebrero.GetProperty("total").GetInt32());
        Assert.Equal([primero], Ids(enFebrero));
        var desdeMarzo = Assert.Single(Secciones(await m.E.ObtenerAsync(Ruta(m.Cliente, "&desde=2025-03-01"), quien)));
        Assert.Equal([segundo], Ids(desdeMarzo));

        var sinPermiso = await EscenarioFiscal.UsuarioAsync(m.E, "sinfis", "ter.tercero.consultar");
        Assert.Empty(Secciones(await m.E.ObtenerAsync(Ruta(m.Cliente), sinPermiso)));

        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{primero}')");
        var deLaSucursal = Assert.Single(Secciones(await m.E.ObtenerAsync(Ruta(m.Cliente), quien)));
        Assert.Equal(1, deLaSucursal.GetProperty("total").GetInt32());
        Assert.Equal([segundo], Ids(deLaSucursal));

        await m.E.EjecutarAsync(
            $"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'fis', 0, UTC_TIMESTAMP(3)) ON DUPLICATE KEY UPDATE habilitado = 0");
        var apagado = Assert.Single(Secciones(await m.E.ObtenerAsync(Ruta(m.Cliente), quien)));
        Assert.True(apagado.GetProperty("soloLectura").GetBoolean());
        Assert.Equal([segundo], Ids(apagado));
    }
}
