using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-754 (DEC-296 punto 1; SPEC-POS-001 §5.1, BR-VEN-007): el comprobante trae la copia de la unidad del documento en <c>documento.unidad</c>, y la omite sin unidad.
/// Nombres JSON escritos aquí (L4). Datos inventados.
/// </summary>
public sealed class ComprobanteConUnidadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(MarcoDeCobro M, string Cliente, string Unidad) : IDisposable
    {
        public void Dispose() => M.Dispose();
    }

    private async Task<Mundo> MundoAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var cliente = await m.E.ClienteAsync(m.T, "Flotilla Ficticia 754");
        var quien = await m.E.UsuarioConLimitesAsync("unidades754", ["ter.unidad.administrar", "ter.tercero.consultar"]);
        var (_, unidad) = await m.E.TipoYUnidadAsync(quien, cliente, "U1-754");
        m.E.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        return new Mundo(m, cliente, unidad);
    }

    private static async Task<string> VenderAsync(Mundo w, string? unidad)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await w.M.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", w.M.T.Admin,
            new { documentoId = id, clienteId = w.Cliente, unidadId = unidad, lineas = new[] { new LineaDePrueba(w.M.Producto, 1m, LineaId: id).Cuerpo }, totalEsperado = 100m, aCredito = false }, null);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    private static async Task<JsonElement> DocumentoAsync(Mundo w, string id, string consulta = "")
    {
        var r = await w.M.E.ObtenerAsync($"/api/v1/pos/comprobantes/{id}{consulta}", w.M.Cajero);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("documento");
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_el_comprobante_trae_la_unidad_del_documento()
    {
        using var w = await MundoAsync();
        var id = await VenderAsync(w, w.Unidad);
        var u = (await DocumentoAsync(w, id)).GetProperty("unidad");
        Assert.Equal(("U1-754", "Unidad de prueba"), (u.GetProperty("identificador").GetString(), u.GetProperty("descripcion").GetString()));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_sin_unidad_la_propiedad_no_existe()
    {
        using var w = await MundoAsync();
        var id = await VenderAsync(w, null);
        Assert.False((await DocumentoAsync(w, id)).TryGetProperty("unidad", out _));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_el_comprobante_y_su_copia_traen_la_unidad_vieja_aunque_TER_cambie()
    {
        using var w = await MundoAsync();
        var id = await VenderAsync(w, w.Unidad);
        await w.M.E.EjecutarAsync($"UPDATE ter_unidad SET identificador = 'OTRA-754', descripcion = 'Descripcion nueva' WHERE id = UUID_TO_BIN('{w.Unidad}')");
        foreach (var consulta in new[] { "", "?copia=true" })
        {
            var u = (await DocumentoAsync(w, id, consulta)).GetProperty("unidad");
            Assert.Equal(("U1-754", "Unidad de prueba"), (u.GetProperty("identificador").GetString(), u.GetProperty("descripcion").GetString()));
        }
    }
}
