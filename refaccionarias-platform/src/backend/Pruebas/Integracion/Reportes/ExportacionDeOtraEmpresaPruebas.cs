using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Reportes.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-1013 (acta IT-977 M1; SPEC-REP-001 §6.1 punto 4; BR-CORE-001, BR-CORE-002): una exportación terminada y real se mueve por SQL a otra empresa (misma sucursal, o la de la otra empresa) o a
/// otra persona de la misma empresa, y quien la pidió desde su sesión recibe 404 core.no_existe, igual al de un identificador inexistente, al consultar su estado y al descargar el archivo.
/// La ruta de cancelar no existe (las rutas de exportación son solo lectura), así que no se prueba. Cada variante se compara contra el control (la fila en su sitio: 200) y sin efecto:
/// ningún valor de las tablas de REP, de la bitácora ni de los archivos cambia. Sin el filtro de empresa o de solicitante de <c>PorIdDelSolicitanteAsync</c> la respuesta sería 200 con el archivo
/// propio abierto (el archivo sigue siendo de la empresa de la sesión). Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ExportacionDeOtraEmpresaPruebas(MySqlDesechable mysql) : PruebaDeExportacion(mysql, "3600")
{
    private const string Largo = "desde=2026-06-01&hasta=2026-12-01";   // pasa de rep.periodo_maximo_dias: va a segundo plano

    private static async Task<string> ChecksumAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' "
            + "AND (table_name LIKE 'rep\\_%' OR table_name = 'core_bitacora' OR table_name LIKE 'core\\_archivo%') ORDER BY table_name", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        Assert.Contains("rep_exportacion", tablas);
        var partes = new List<string>();
        foreach (var tabla in tablas)
        {
            var filas = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            partes.Add($"{tabla}:{filas}:{(suma.IsDBNull(1) ? 0 : suma.GetInt64(1))}");
        }

        return string.Join('|', partes);
    }

    /// <summary>El cuerpo del error sin el identificador de correlación de cada petición (32 hexadecimales): lo demás debe ser idéntico al de un id inexistente.</summary>
    private static string SinIdentificadores(string texto) => System.Text.RegularExpressions.Regex.Replace(texto, "[0-9a-fA-F]{32}", "X");

    [Fact(Timeout = 300_000)]
    public async Task IT_1013_BR_CORE_001_una_exportacion_de_otra_empresa_o_de_otra_persona_da_404_en_estado_y_descarga_sin_efecto()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = c.E;
        var pide = await e.ObtenerAsync($"/api/v1/rep/margenes?{Largo}&formato=xlsx", c.Margen);
        Assert.True(pide.Estado == HttpStatusCode.Accepted, pide.Texto);
        var id = Guid.Parse(pide.Cuerpo.GetProperty("exportacionId").GetString()!);
        Assert.True(await e.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None)));
        var duena = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(solicito_id) FROM rep_exportacion WHERE id = UUID_TO_BIN('" + id + "')");
        var otraPersona = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'sin-costo'");
        Assert.NotEqual(duena, otraPersona);

        // Control: la fila en su sitio la ve su dueña y descarga el archivo (200); un identificador inexistente es el 404 de referencia.
        var estado = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{id}", c.Margen);
        Assert.True(estado.Estado == HttpStatusCode.OK, estado.Texto);
        Assert.Equal("lista", estado.Cuerpo.GetProperty("estado").GetString());
        var archivo = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", c.Margen);
        Assert.True(archivo.Estado == HttpStatusCode.OK, "control de descarga: " + archivo.Texto);
        var inexistente = Guid.CreateVersion7();
        var refEstado = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{inexistente}", c.Margen);
        var refArchivo = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{inexistente}/archivo", c.Margen);
        Assert.Equal(HttpStatusCode.NotFound, refEstado.Estado);
        Assert.Equal("core.no_existe", refEstado.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, refArchivo.Estado);
        Assert.Equal("core.no_existe", refArchivo.Codigo);

        // Variantes: (empresa, sucursal, solicitante). La primera quita solo el filtro de empresa (mismo solicitante y misma sucursal); la tercera, solo el de solicitante.
        (string Nombre, Guid Empresa, Guid Sucursal, string Solicito)[] variantes =
        [
            ("otra empresa, misma sucursal y misma persona", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId, duena),
            ("otra empresa, su propia sucursal y misma persona", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, duena),
            ("misma empresa y sucursal, otra persona", EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, otraPersona),
            ("otra empresa, misma sucursal y otra persona", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId, otraPersona),
        ];
        foreach (var (nombre, empresa, sucursal, solicito) in variantes)
        {
            await e.EjecutarAsync(
                $"UPDATE rep_exportacion SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}'), solicito_id = UUID_TO_BIN('{solicito}') WHERE id = UUID_TO_BIN('{id}')");
            var antes = await ChecksumAsync(e);

            var verEstado = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{id}", c.Margen);
            Assert.True(verEstado.Estado == HttpStatusCode.NotFound, $"{nombre} (estado): {verEstado.Texto}");
            Assert.Equal("core.no_existe", verEstado.Codigo);
            Assert.Equal(SinIdentificadores(refEstado.Texto), SinIdentificadores(verEstado.Texto));

            var verArchivo = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", c.Margen);
            Assert.True(verArchivo.Estado == HttpStatusCode.NotFound, $"{nombre} (archivo): {verArchivo.Texto}");
            Assert.Equal("core.no_existe", verArchivo.Codigo);
            Assert.Equal(SinIdentificadores(refArchivo.Texto), SinIdentificadores(verArchivo.Texto));

            Assert.Equal(antes, await ChecksumAsync(e));
        }

        // La fila vuelve a su sitio y la dueña la vuelve a ver: lo anterior era por la fila ajena, no por una llamada inválida.
        await e.EjecutarAsync(
            $"UPDATE rep_exportacion SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), solicito_id = UUID_TO_BIN('{duena}') WHERE id = UUID_TO_BIN('{id}')");
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/rep/exportaciones/{id}", c.Margen)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", c.Margen)).Estado);
    }
}
