using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-829 (SPEC-VEN-004; BR-VEN-007; DEC-303): <c>GET /ven/documentos</c> devuelve la unidad copiada en el documento (nula si no hay) y filtra por <c>unidadId</c>, siempre dentro de la
/// empresa y la sucursal de la sesión. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ListaDeDocumentosConUnidadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ven/documentos";
    private static readonly string[] PermisosDeUnidades = ["ter.unidad.administrar", "ter.tercero.consultar"];

    private static Task<RespuestaHttp> VenderAsync(EscenarioDeSesion e, Tienda t, string producto, string documentoId, string cliente, string? unidad) =>
        e.ConClaveAsync(HttpMethod.Post, Ruta, t.Admin, new
        {
            documentoId,
            clienteId = cliente,
            unidadId = unidad,
            lineas = new[] { new LineaDePrueba(producto, 1m, LineaId: documentoId).Cuerpo },
            totalEsperado = 100m,
            aCredito = false,
        }, null);

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_004_BR_VEN_007_la_lista_trae_la_unidad_copiada_o_nula_y_filtra_por_unidadId_solo_de_la_empresa()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = e;
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "LUN-829", 100m, existencia: 50m);
        var cliente = await e.ClienteAsync(t, "Flotilla Ficticia 829");
        var unidades = await e.UsuarioConLimitesAsync("unidades", PermisosDeUnidades);
        var (_, unidad) = await e.TipoYUnidadAsync(unidades, cliente, "U1-829");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));

        var conUnidad = EscenarioVentas.NuevoId();
        var sinUnidad = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await VenderAsync(e, t, producto, conUnidad, cliente, unidad)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await VenderAsync(e, t, producto, sinUnidad, cliente, null)).Estado);

        // La lista trae la copia guardada: se cambia en TER-copia del documento y la lista la sigue (BR-VEN-007).
        await e.EjecutarAsync($"UPDATE ven_documento SET unidad_identificador = 'COPIA-829', unidad_descripcion = 'Copia 829' WHERE id = UUID_TO_BIN('{conUnidad}')");
        var lista = await e.ObtenerAsync($"{Ruta}?pagina=1&tamano=50", t.Admin);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var filas = lista.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(f => f.GetProperty("id").GetString()!, f => f.GetProperty("unidad"));
        Assert.Equal(JsonValueKind.Null, filas[sinUnidad].ValueKind);
        Assert.Equal((unidad, "COPIA-829", "Copia 829"), (filas[conUnidad].GetProperty("id").GetString(), filas[conUnidad].GetProperty("identificador").GetString(), filas[conUnidad].GetProperty("descripcion").GetString()));

        // El filtro deja solo los de esa unidad.
        var filtrada = await e.ObtenerAsync($"{Ruta}?pagina=1&tamano=50&unidadId={unidad}", t.Admin);
        Assert.Equal(1, filtrada.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(conUnidad, filtrada.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());

        // Un identificador mal formado es 400; una unidad que no existe, lista vacía.
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync($"{Ruta}?unidadId=no-es-guid", t.Admin)).Estado);
        Assert.Equal(0, (await e.ObtenerAsync($"{Ruta}?pagina=1&tamano=50&unidadId={EscenarioVentas.NuevoId()}", t.Admin)).Cuerpo.GetProperty("total").GetInt32());

        // Un documento de OTRA empresa con la misma unidad no aparece (BR-CORE-001).
        var ajeno = EscenarioVentas.NuevoId();
        // Se enumeran las columnas sin las generadas (origen_vigente): MySQL no admite valor para ellas.
        var columnas = await e.ConsultarEscalarAsync<string>(
            "SELECT CAST(GROUP_CONCAT(CONCAT('`', COLUMN_NAME, '`') ORDER BY ORDINAL_POSITION) AS CHAR) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ven_documento' AND EXTRA NOT LIKE '%GENERATED%'");
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; CREATE TEMPORARY TABLE prueba_829 AS SELECT * FROM ven_documento WHERE id = UUID_TO_BIN('" + conUnidad + "'); "
            + $"UPDATE prueba_829 SET id = UUID_TO_BIN('{ajeno}'), empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), folio = 'CLON-829', folio_numero = 900829; "
            + $"INSERT INTO ven_documento ({columnas}) SELECT {columnas} FROM prueba_829; SET FOREIGN_KEY_CHECKS = 1;");
        Assert.Equal(2, await e.ContarAsync("ven_documento", $"unidad_id = UUID_TO_BIN('{unidad}')"));
        var otra = await e.ObtenerAsync($"{Ruta}?pagina=1&tamano=50&unidadId={unidad}", t.Admin);
        Assert.Equal(1, otra.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(conUnidad, otra.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());
    }
}
