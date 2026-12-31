using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1019b (acta IT-1006, filas TAL 38 y 39; SPEC-TAL-001 §6.1 punto 4; BR-CORE-001, BR-CORE-002): leer y editar una lista de verificación REAL de otra empresa responde 404 core.no_existe y sin
/// escribir. La lista y sus puntos cambian de empresa con UPDATE (no hay variante de sucursal: estas tablas solo se filtran por empresa). Después vuelven y el control propio responde 200.
/// Las filas 40 y 41 (campos de recepción) y el tipoUnidadId ajeno las cubre TipoDeUnidadAjenoEnTallerPruebas (IT-1233). Literales propios (L4); datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ListasYCamposDeOtraEmpresaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/tal/listas-verificacion/";

    private static string B(object id) => $"UUID_TO_BIN('{id}')";

    private static async Task MoverListaAsync(EscenarioDeSesion e, string lista, Guid hacia)
    {
        await e.EjecutarAsync($"UPDATE tal_lista_verificacion SET empresa_id = {B(hacia)} WHERE id = {B(lista)}");
        await e.EjecutarAsync($"UPDATE tal_lista_verificacion_punto SET empresa_id = {B(hacia)} WHERE lista_id = {B(lista)}");
    }

    private static async Task<Dictionary<string, long>> FotoAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var c = new MySqlConnection(e.Cadena);
        await c.OpenAsync();
        await using (var l = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", c).ExecuteReaderAsync())
        {
            while (await l.ReadAsync())
            {
                tablas.Add(l.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var t in tablas.Where(t => !t.StartsWith("core_idempotencia", StringComparison.Ordinal)))
        {
            foto[t] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{t}`", c).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var s = await new MySqlCommand($"CHECKSUM TABLE `{t}`", c).ExecuteReaderAsync();
            _ = await s.ReadAsync();
            foto[t + "#valores"] = s.IsDBNull(1) ? 0 : s.GetInt64(1);
        }

        return foto;
    }

    private static object[] Puntos => [new { texto = "Punto ficticio 1019", tipoRespuesta = "si_no", obligatorio = true }, new { texto = "Punto ficticio 1019 b", tipoRespuesta = "texto", obligatorio = false }];

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_fila_38_el_GET_de_una_lista_real_de_otra_empresa_responde_404_core_no_existe_sin_datos_de_ella()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = (await m.ListaAsync(Puntos, general: true, nombre: "Lista ajena 1019")).Propiedad("id")!;

        var propia = await e.ObtenerAsync(Ruta + lista, m.Lector); // control: antes de mover, la lista es propia
        Assert.True(propia.Estado == HttpStatusCode.OK, propia.Texto);
        Assert.Equal(lista, propia.Propiedad("id"));

        await MoverListaAsync(e, lista, EscenarioDeSesion.OtraEmpresaId);
        Assert.Equal(1, await e.ContarAsync("tal_lista_verificacion", $"id = {B(lista)} AND empresa_id = {B(EscenarioDeSesion.OtraEmpresaId)}"));
        Assert.Equal(2, await e.ContarAsync("tal_lista_verificacion_punto", $"lista_id = {B(lista)} AND empresa_id = {B(EscenarioDeSesion.OtraEmpresaId)}"));
        var ajena = await e.ObtenerAsync(Ruta + lista, m.Lector);

        Assert.True(ajena.Estado == HttpStatusCode.NotFound, "BR-CORE-001: la lista de otra empresa debe responder 404, no " + ajena.Estado + " " + ajena.Texto);
        Assert.Equal("core.no_existe", ajena.Codigo);
        Assert.DoesNotContain("Lista ajena 1019", ajena.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Punto ficticio 1019", ajena.Texto, StringComparison.Ordinal);

        await MoverListaAsync(e, lista, EscenarioDeSesion.EmpresaId);
        var devuelta = await e.ObtenerAsync(Ruta + lista, m.Lector);
        Assert.True(devuelta.Estado == HttpStatusCode.OK, devuelta.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_fila_39_el_PUT_de_una_lista_real_de_otra_empresa_responde_404_core_no_existe_sin_escribir()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var lista = (await m.ListaAsync(Puntos, general: true, nombre: "Lista ajena 1019")).Propiedad("id")!;
        var cuerpo = new { nombre = "Nombre nuevo 1019", momento = "ingreso", activa = true, puntos = new object[] { new { texto = "Punto nuevo 1019", tipoRespuesta = "si_no", obligatorio = false } }, version = 1 };

        await MoverListaAsync(e, lista, EscenarioDeSesion.OtraEmpresaId);
        var listaAntes = await e.VolcarAsync("tal_lista_verificacion");
        var puntosAntes = await e.VolcarAsync("tal_lista_verificacion_punto");
        var fotoAntes = await FotoAsync(e);
        var ajena = await e.ReemplazarAsync(Ruta + lista, m.Asesor, cuerpo);

        Assert.True(ajena.Estado == HttpStatusCode.NotFound, "BR-CORE-001: la lista de otra empresa debe responder 404, no " + ajena.Estado + " " + ajena.Texto);
        Assert.Equal("core.no_existe", ajena.Codigo);
        var fotoDespues = await FotoAsync(e);
        var cambios = fotoAntes.Where(p => fotoDespues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {fotoDespues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: la lista de otra empresa no puede escribir nada: " + string.Join("; ", cambios));
        Assert.Equal(listaAntes, await e.VolcarAsync("tal_lista_verificacion"));
        Assert.Equal(puntosAntes, await e.VolcarAsync("tal_lista_verificacion_punto"));

        await MoverListaAsync(e, lista, EscenarioDeSesion.EmpresaId);
        var propia = await e.ReemplazarAsync(Ruta + lista, m.Asesor, cuerpo);
        Assert.True(propia.Estado == HttpStatusCode.OK, "El control propio debe responder 200: " + propia.Estado + " " + propia.Texto);
        Assert.Equal("Nombre nuevo 1019", propia.Cuerpo.GetProperty("nombre").GetString());
    }
}
