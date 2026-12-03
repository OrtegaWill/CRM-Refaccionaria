using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 4, recorrido en navegador (SPEC-REP-001 §6.1, precisiones al construir): <c>GET /rep</c> ofrece los tres formatos, todo total que no es columna trae título y tipo, y todo filtro de tipo
/// «id» tiene opciones salvo los de la lista explícita. Datos de <see cref="ConjuntoDeMargenes"/> (ficticios).
/// </summary>
public sealed class ReportesDeListaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>Sin opciones por ahora: TER y CAT solo resuelven nombres por identificador (no hay búsqueda por texto ni por periodo), y la pantalla los omite.</summary>
    private static readonly string[] SinOpciones = ["clienteId", "conceptoId", "categoriaId", "marcaId", "motivoId"];

    private static readonly string[] Permisos = ["rep.ventas.consultar", "rep.inventario.consultar", "rep.margen.consultar", "rep.caja.consultar", "cat.costo.consultar", "core.bitacora.consultar"];

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_GET_rep_ofrece_json_xlsx_y_pdf_todo_total_trae_titulo_y_tipo_y_todo_filtro_de_id_tiene_opciones_o_esta_en_la_lista_de_excepciones()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var token = await EscenarioCatalogo.UsuarioAsync(c.E, "ve-todo", Permisos);
        var lista = await c.E.ObtenerAsync("/api/v1/rep", token);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var reportes = lista.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.True(reportes.Count >= 15, $"Se esperaban todos los reportes y hay {reportes.Count}: {string.Join(", ", reportes.Select(x => x.GetProperty("reporte").GetString()))}");
        var faltan = new List<string>();
        foreach (var r in reportes)
        {
            var clave = r.GetProperty("reporte").GetString();
            Assert.Equal(["json", "xlsx", "pdf"], r.GetProperty("formatos").EnumerateArray().Select(f => f.GetString()!));
            foreach (var t in r.GetProperty("totales").EnumerateArray())
            {
                Assert.True(t.GetProperty("titulo").ValueKind == JsonValueKind.String && t.GetProperty("tipo").ValueKind == JsonValueKind.String, $"{clave}/{t.GetProperty("clave").GetString()}: total sin título o tipo");
            }

            foreach (var f in r.GetProperty("filtros").EnumerateArray().Where(f => f.GetProperty("tipo").GetString() == "id"))
            {
                var filtro = f.GetProperty("clave").GetString()!;
                if (!f.GetProperty("conOpciones").GetBoolean() && !SinOpciones.Contains(filtro))
                {
                    faltan.Add($"{clave}/{filtro}");
                }
            }
        }

        Assert.Empty(faltan);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_las_opciones_de_caja_cajero_y_almacen_salen_de_lo_que_aparece_en_el_periodo_o_en_la_existencia()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var token = await EscenarioCatalogo.UsuarioAsync(c.E, "ve-opciones", Permisos);
        var caja = await c.E.CajaAsync(c.M.T.Admin, "CT9");
        _ = await c.E.TurnoAsync(await c.E.ConPermisosAsync("abre-turno", EscenarioCaja.PermisosDeCajero), caja);
        const string Periodo = "desde=2026-11-29&hasta=2026-12-01";
        foreach (var (reporte, filtro, consulta) in new[] { ("cortes", "cajaId", Periodo), ("cobros", "cajeroId", Periodo), ("ventas", "cajaId", Periodo), ("existencias", "almacenId", string.Empty), ("kardex-resumido", "almacenId", Periodo) })
        {
            var r = await c.E.ObtenerAsync($"/api/v1/rep/{reporte}/opciones/{filtro}?{consulta}", token);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
            Assert.True(datos.Count >= 1, $"{reporte}/{filtro} sin opciones");
            Assert.All(datos, d => Assert.False(string.IsNullOrWhiteSpace(d.GetProperty("nombre").GetString())));
        }

        // Fuera del periodo no aparece ninguna caja (solo lo que se movió en él).
        var vacio = await c.E.ObtenerAsync("/api/v1/rep/cortes/opciones/cajaId?desde=2026-01-01&hasta=2026-01-02", token);
        Assert.Empty(vacio.Cuerpo.GetProperty("datos").EnumerateArray());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT057_5_GET_rep_manda_hoy_con_la_fecha_local_de_la_sucursal_de_la_sesion()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var token = await EscenarioCatalogo.UsuarioAsync(c.E, "ve-hoy", Permisos);

        // 05:59 UTC del 2 de diciembre todavía es 1 de diciembre en America/Mexico_City (UTC-6); dos minutos después ya es 2.
        c.E.Reloj.Ahora = new DateTimeOffset(2026, 12, 2, 5, 59, 0, TimeSpan.Zero);
        var antes = await c.E.ObtenerAsync("/api/v1/rep", token);
        Assert.True(antes.Estado == HttpStatusCode.OK, antes.Texto);
        Assert.Equal("2026-12-01", antes.Cuerpo.GetProperty("hoy").GetString());

        c.E.Reloj.Ahora = new DateTimeOffset(2026, 12, 2, 6, 1, 0, TimeSpan.Zero);
        var despues = await c.E.ObtenerAsync("/api/v1/rep", token);
        Assert.Equal("2026-12-02", despues.Cuerpo.GetProperty("hoy").GetString());
    }
}
