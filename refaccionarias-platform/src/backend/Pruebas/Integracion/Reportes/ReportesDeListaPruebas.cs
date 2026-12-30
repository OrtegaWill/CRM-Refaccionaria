using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 4, recorrido en navegador (SPEC-REP-001 §6.1, precisiones al construir): <c>GET /rep</c> ofrece los tres formatos, todo total que no es columna trae título y tipo, y todo filtro de tipo
/// «id» tiene opciones. Datos de <see cref="ConjuntoDeMargenes"/> (ficticios).
/// </summary>
public sealed class ReportesDeListaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Permisos = ["rep.ventas.consultar", "rep.inventario.consultar", "rep.margen.consultar", "rep.caja.consultar", "cat.costo.consultar", "core.bitacora.consultar"];

    [Fact(Timeout = 300_000)]
    public async Task AC_IT056_8_GET_rep_ofrece_json_xlsx_y_pdf_todo_total_trae_titulo_y_tipo_y_todo_filtro_de_id_tiene_opciones()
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
                if (!f.GetProperty("conOpciones").GetBoolean())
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
    public async Task AC_IT081_las_opciones_de_producto_categoria_y_marca_se_buscan_por_nombre_y_su_id_filtra_el_reporte()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var token = await EscenarioCatalogo.UsuarioAsync(c.E, "ve-productos", Permisos);
        var categoria = EscenarioVentas.NuevoId();
        var marca = EscenarioVentas.NuevoId();
        await c.E.EjecutarAsync($"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, creado_en, creado_por) SELECT UUID_TO_BIN('{categoria}'), empresa_id, 'CAT-F', 'Categoria Ficticia', creado_en, creado_por FROM cat_concepto WHERE id = UUID_TO_BIN('{c.Pa}')");
        await c.E.EjecutarAsync($"INSERT INTO cat_marca (id, empresa_id, clave, nombre, creado_en, creado_por) SELECT UUID_TO_BIN('{marca}'), empresa_id, 'MAR-F', 'Marca Ficticia', creado_en, creado_por FROM cat_concepto WHERE id = UUID_TO_BIN('{c.Pa}')");
        await c.E.EjecutarAsync($"UPDATE cat_concepto SET categoria_id = UUID_TO_BIN('{categoria}'), marca_id = UUID_TO_BIN('{marca}') WHERE id = UUID_TO_BIN('{c.Pa}')");
        const string Periodo = "desde=2026-11-29&hasta=2026-12-01";

        foreach (var (reporte, consulta) in new[] { ("ventas", Periodo), ("existencias", string.Empty), ("kardex-resumido", Periodo) })
        {
            var opciones = await DatosAsync(c, token, $"{reporte}/opciones/conceptoId?{consulta}&q=m-pa");
            var pa = Assert.Single(opciones);
            Assert.Equal(c.Pa, pa.GetProperty("id").GetString());
            Assert.StartsWith("M-PA · ", pa.GetProperty("nombre").GetString(), StringComparison.Ordinal);
            var filas = await DatosAsync(c, token, $"{reporte}?{Periodo}&conceptoId={c.Pa}{(reporte == "ventas" ? "&agrupar=producto" : string.Empty)}", reporte == "existencias" ? $"{reporte}?conceptoId={c.Pa}" : null);
            Assert.NotEmpty(filas);
        }

        foreach (var (filtro, id, nombre) in new[] { ("categoriaId", categoria, "Categoria Ficticia"), ("marcaId", marca, "Marca Ficticia") })
        {
            var opcion = Assert.Single(await DatosAsync(c, token, $"existencias/opciones/{filtro}?q=fictic"));
            Assert.Equal((id, nombre), (opcion.GetProperty("id").GetString(), opcion.GetProperty("nombre").GetString()));
            var filas = await DatosAsync(c, token, $"existencias?{filtro}={id}");
            Assert.Equal("M-PA", Assert.Single(filas).GetProperty("codigo").GetString());
        }

        Assert.Empty(await DatosAsync(c, token, "ventas/opciones/conceptoId?desde=2026-01-01&hasta=2026-01-02"));

        // Con alcance propio solo lo vendido por esa persona: el vendedor del conjunto solo vendió M-PB.
        var propias = await DatosAsync(c, c.Vendedor, $"ventas/opciones/conceptoId?{Periodo}");
        Assert.Equal(c.Pb, Assert.Single(propias).GetProperty("id").GetString());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT081_las_opciones_de_cliente_de_ventas_y_motivo_de_devoluciones_respetan_periodo_y_alcance_y_su_id_filtra()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var escenario = c.E;
        var token = await EscenarioCatalogo.UsuarioAsync(c.E, "ve-clientes", Permisos);
        var ajeno = EscenarioVentas.NuevoId();
        // El documento de S1 (de otro vendedor) queda con un cliente ficticio propio, para distinguirlo del alcance propio.
        await c.E.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"SELECT UUID_TO_BIN('{ajeno}'), empresa_id, 'fisica', 'Cliente Ficticio Ajeno', 'activo', 'cliente ficticio ajeno', UTC_TIMESTAMP(3) FROM ven_documento WHERE id = UUID_TO_BIN('{c.S1}')");
        await c.E.EjecutarAsync($"UPDATE ven_documento SET cliente_id = UUID_TO_BIN('{ajeno}'), cliente_nombre = 'Cliente Ficticio Ajeno' WHERE id = UUID_TO_BIN('{c.S1}')");
        const string Periodo = "desde=2026-11-29&hasta=2026-12-01";

        var cliente = Assert.Single(await DatosAsync(c, token, $"ventas/opciones/clienteId?{Periodo}&q=ficticio%20ajeno"));
        Assert.Equal((ajeno, "Cliente Ficticio Ajeno"), (cliente.GetProperty("id").GetString(), cliente.GetProperty("nombre").GetString()));
        Assert.NotEmpty(await DatosAsync(c, token, $"ventas?{Periodo}&clienteId={ajeno}"));

        var motivos = await DatosAsync(c, token, $"devoluciones/opciones/motivoId?{Periodo}");
        Assert.NotEmpty(motivos);
        foreach (var m in motivos)
        {
            var id = m.GetProperty("id").GetString();
            var descripcion = await c.E.ConsultarEscalarAsync<string>($"SELECT descripcion FROM core_motivo WHERE id = UUID_TO_BIN('{id}')");
            Assert.Equal(descripcion, m.GetProperty("nombre").GetString());
            Assert.NotEmpty(await DatosAsync(c, token, $"devoluciones?{Periodo}&motivoId={id}"));
        }

        var esperados = await c.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM (SELECT motivo_id FROM ven_cancelacion UNION SELECT motivo_id FROM ven_devolucion) x");
        Assert.Equal(esperados, motivos.Count);

        const string Fuera = "desde=2026-01-01&hasta=2026-01-02";
        Assert.Empty(await DatosAsync(c, token, $"ventas/opciones/clienteId?{Fuera}"));
        Assert.Empty(await DatosAsync(c, token, $"devoluciones/opciones/motivoId?{Fuera}"));

        // Alcance propio: ni el cliente de la venta de otro, ni los motivos de las correcciones de documentos ajenos.
        var propios = await DatosAsync(c, c.Vendedor, $"ventas/opciones/clienteId?{Periodo}");
        Assert.DoesNotContain(propios, o => o.GetProperty("id").GetString() == ajeno);
        Assert.NotEmpty(propios);
        Assert.Empty(await DatosAsync(c, c.Vendedor, $"devoluciones/opciones/motivoId?{Periodo}"));
    }

    private static async Task<List<JsonElement>> DatosAsync(ConjuntoDeMargenes c, string token, string ruta, string? otraRuta = null)
    {
        var r = await c.E.ObtenerAsync($"/api/v1/rep/{otraRuta ?? ruta}", token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray()];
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
