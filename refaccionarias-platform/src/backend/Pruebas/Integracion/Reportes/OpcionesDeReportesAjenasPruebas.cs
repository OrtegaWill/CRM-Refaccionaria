using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// Aislamiento de las OPCIONES de los filtros de REP (<c>GET /rep/{reporte}/opciones/{filtro}</c>; IT-1096, BR-CORE-001, BR-CORE-002, SPEC-REP-001 §6.1) con datos reales de OTRA EMPRESA, de OTRA SUCURSAL de la
/// misma empresa y de OTRO VENDEDOR. Los documentos, turnos, saldos y autorizaciones del conjunto de márgenes (ficticios) se MUEVEN por SQL con las llaves foráneas activas: en el estado ajeno la sesión no debe ver ni
/// un id ni un nombre; al devolverlos a su sitio las opciones vuelven a ser exactamente las del principio (control propio, así el vacío solo lo explica el filtro). Variantes separadas: la de empresa solo mueve
/// <c>empresa_id</c> y la de sucursal solo <c>sucursal_id</c>. Una lista no tiene «id inexistente» con el que comparar el cuerpo: el control es el contenido.
/// </summary>
public sealed class OpcionesDeReportesAjenasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Periodo = "desde=2026-11-29&hasta=2026-12-01";

    private static readonly string[] PermisosDeLectura =
        ["rep.ventas.consultar", "rep.inventario.consultar", "rep.margen.consultar", "rep.caja.consultar", "cat.costo.consultar", "core.bitacora.consultar"];

    private static readonly string[] TablasMovibles = ["ven_documento", "ven_devolucion", "ven_cancelacion", "pos_turno", "inv_saldo", "core_autorizacion"];

    /// <summary>(reporte, filtro, con periodo): todo lo que sale de datos de operación. La sucursal destino no depende de datos y va aparte.</summary>
    private static readonly (string Reporte, string Filtro, bool ConPeriodo)[] Casos =
    [
        ("ventas", "vendedorId", true), ("ventas", "clienteId", true), ("ventas", "conceptoId", true), ("ventas", "marca", true), ("ventas", "categoria", true), ("ventas", "cajaId", true),
        ("devoluciones", "motivoId", true), ("ventas-bajo-margen", "autorizadorId", true), ("cortes", "cajaId", true), ("cobros", "cajeroId", true),
        ("excepciones", "solicitanteId", true), ("excepciones", "autorizadorId", true), ("excepciones", "accion", true),
        ("existencias", "almacenId", false), ("existencias", "conceptoId", false), ("existencias", "categoriaId", false), ("existencias", "marcaId", false),
    ];

    private sealed record Mundo(ConjuntoDeMargenes C, string Token, string Vendedor, Guid VendedorId)
    {
        public EscenarioDeSesion E => C.E;
    }

    private async Task<Mundo> MundoAsync(string marcaDeCliente)
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = c.E;
        var token = await EscenarioCatalogo.UsuarioAsync(e, "ve-opciones-ajenas", PermisosDeLectura);
        var caja = await e.CajaAsync(c.M.T.Admin, "CT9");
        _ = await e.TurnoAsync(await e.ConPermisosAsync("abre-turno", EscenarioCaja.PermisosDeCajero), caja);

        // Categoría y marca de CAT para las opciones de inventario; texto de marca y categoría en las líneas para las de ventas.
        var categoria = EscenarioVentas.NuevoId();
        var marca = EscenarioVentas.NuevoId();
        await e.EjecutarAsync($"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, creado_en, creado_por) SELECT UUID_TO_BIN('{categoria}'), empresa_id, 'CAT-A', 'Categoria Ficticia Ajena', creado_en, creado_por FROM cat_concepto WHERE id = UUID_TO_BIN('{c.Pa}')");
        await e.EjecutarAsync($"INSERT INTO cat_marca (id, empresa_id, clave, nombre, creado_en, creado_por) SELECT UUID_TO_BIN('{marca}'), empresa_id, 'MAR-A', 'Marca Ficticia Ajena', creado_en, creado_por FROM cat_concepto WHERE id = UUID_TO_BIN('{c.Pa}')");
        await e.EjecutarAsync($"UPDATE cat_concepto SET categoria_id = UUID_TO_BIN('{categoria}'), marca_id = UUID_TO_BIN('{marca}') WHERE id = UUID_TO_BIN('{c.Pa}')");
        await e.EjecutarAsync($"UPDATE ven_documento_linea SET marca_nombre = 'Marca Ficticia {marcaDeCliente}', categoria_nombre = 'Categoria Ficticia {marcaDeCliente}'");
        await e.EjecutarAsync($"UPDATE ven_documento SET cliente_nombre = 'Cliente Ficticio {marcaDeCliente}'");
        var vendedor = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'vendedor-propio'");
        return new Mundo(c, token, c.Vendedor, Guid.Parse(vendedor));
    }

    private static async Task MoverAsync(Mundo m, Guid empresa, Guid sucursal, bool empresaTambien)
    {
        // Solo la columna de la variante: la de empresa deja la sucursal; la de sucursal deja la empresa.
        var destino = empresaTambien ? $"empresa_id = UUID_TO_BIN('{empresa}')" : $"sucursal_id = UUID_TO_BIN('{sucursal}')";
        foreach (var tabla in TablasMovibles)
        {
            await m.E.EjecutarAsync($"UPDATE {tabla} SET {destino}");
        }
    }

    private static async Task<SortedSet<string>> LeerOpcionesAsync(Mundo m, string token, (string Reporte, string Filtro, bool ConPeriodo) caso, string extra = "")
    {
        var ruta = $"/api/v1/rep/{caso.Reporte}/opciones/{caso.Filtro}?{(caso.ConPeriodo ? Periodo : "tamano=100")}{extra}";
        var r = await m.E.ObtenerAsync(ruta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {(int)r.Estado} {r.Texto}");
        var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString() + "|" + d.GetProperty("nombre").GetString()).ToList();
        Assert.True(r.Cuerpo.GetProperty("total").GetInt32() == datos.Count, $"{ruta}: total distinto de datos: {r.Texto}");
        return [.. datos];
    }

    private static async Task<Dictionary<string, SortedSet<string>>> LeerTodoAsync(Mundo m, string token, string extra = "")
    {
        var r = new Dictionary<string, SortedSet<string>>();
        foreach (var caso in Casos)
        {
            r[caso.Reporte + "/" + caso.Filtro] = await LeerOpcionesAsync(m, token, caso, extra);
        }

        return r;
    }

    private static async Task<SortedSet<string>> LeerDestinosAsync(Mundo m, string extra = "")
    {
        var ruta = $"/api/v1/rep/traspasos/opciones/sucursalDestinoId?{Periodo}{extra}";
        var r = await m.E.ObtenerAsync(ruta, m.Token);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {(int)r.Estado} {r.Texto}");
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString() + "|" + d.GetProperty("nombre").GetString())];
    }

    private static void ExigirVacio(Dictionary<string, SortedSet<string>> r, string variante, params string[] ajenos)
    {
        foreach (var (clave, opciones) in r)
        {
            Assert.True(opciones.Count == 0, $"BR-CORE-001/002 {variante} {clave}: opciones ajenas {string.Join("; ", opciones)}");
            Assert.DoesNotContain(opciones, o => ajenos.Any(a => o.Contains(a, StringComparison.Ordinal)));
        }
    }

    private static void ExigirIguales(Dictionary<string, SortedSet<string>> esperado, Dictionary<string, SortedSet<string>> real, string que)
    {
        foreach (var (clave, opciones) in esperado)
        {
            Assert.True(opciones.SetEquals(real[clave]), $"{que} {clave}: esperadas [{string.Join("; ", opciones)}], salieron [{string.Join("; ", real[clave])}]");
        }
    }

    private static void ExigirConDatos(Dictionary<string, SortedSet<string>> r)
    {
        foreach (var (clave, opciones) in r)
        {
            Assert.True(opciones.Count > 0, $"Control propio {clave}: sin opciones en el estado propio (el vacío ajeno no probaría nada)");
        }
    }

    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    /// <summary>Con el id ajeno como filtro del reporte, tampoco hay filas.</summary>
    private static async Task ExigirReporteSinFilasAsync(Mundo m, string token, Dictionary<string, SortedSet<string>> propias, string variante)
    {
        string Id(string clave) => propias[clave].First().Split('|')[0];
        foreach (var ruta in new[]
        {
            $"ventas?{Periodo}&clienteId={Id("ventas/clienteId")}", $"ventas?{Periodo}&vendedorId={Id("ventas/vendedorId")}", $"cortes?{Periodo}&cajaId={Id("cortes/cajaId")}",
            $"existencias?almacenId={Id("existencias/almacenId")}", $"existencias?conceptoId={Id("existencias/conceptoId")}",
        })
        {
            var r = await m.E.ObtenerAsync("/api/v1/rep/" + ruta, token);
            Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {(int)r.Estado} {r.Texto}");
            // «ventas» rellena los días sin movimiento con ceros: ahí se mira el total del periodo.
            var vacio = ruta.StartsWith("ventas?", StringComparison.Ordinal) ? r.Cuerpo.GetProperty("totales").GetProperty("ventaBruta").GetDecimal() == 0m : r.Cuerpo.GetProperty("total").GetInt32() == 0;
            Assert.True(vacio, $"BR-CORE-001/002 {variante} {ruta}: el id ajeno trae filas: {r.Texto}");
        }
    }

    [Fact(Timeout = 600_000)]
    public async Task BR_CORE_001_las_opciones_de_los_filtros_no_traen_nada_de_otra_empresa_ni_con_alcance_de_empresa_y_al_volver_son_las_mismas()
    {
        var m = await MundoAsync("de Otra Empresa");
        using var _ = m.E;
        var propias = await LeerTodoAsync(m, m.Token);
        ExigirConDatos(propias);
        var destinos = await LeerDestinosAsync(m);
        Assert.Contains(destinos, d => d.EndsWith("|Sucursal Dos", StringComparison.Ordinal));
        Assert.DoesNotContain(destinos, d => d.EndsWith("|Sucursal Tres", StringComparison.Ordinal));

        await MoverAsync(m, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId, true);
        var antes = await FotoDeTablasAsync(m.E);
        ExigirVacio(await LeerTodoAsync(m, m.Token), "otra_empresa", "Otra Empresa");
        ExigirVacio(await LeerTodoAsync(m, m.Token, "&alcance=empresa"), "otra_empresa con alcance=empresa", "Otra Empresa");
        var destinosAjenos = await LeerDestinosAsync(m);
        Assert.True(destinos.SetEquals(destinosAjenos), $"BR-CORE-001 sucursal destino: [{string.Join("; ", destinosAjenos)}]");
        Assert.DoesNotContain(destinosAjenos, d => d.EndsWith("|Sucursal Tres", StringComparison.Ordinal));
        Assert.DoesNotContain(await LeerDestinosAsync(m, "&alcance=empresa"), d => d.EndsWith("|Sucursal Tres", StringComparison.Ordinal));
        await ExigirReporteSinFilasAsync(m, m.Token, propias, "otra_empresa");
        Assert.Equal(antes, await FotoDeTablasAsync(m.E));   // solo lectura: mismas filas y mismos valores en todas las tablas salvo core_idempotencia (se escribe por clave de idempotencia, no por GET)

        await MoverAsync(m, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, true);
        ExigirIguales(propias, await LeerTodoAsync(m, m.Token), "Control propio tras devolver");
    }

    [Fact(Timeout = 600_000)]
    public async Task BR_CORE_002_las_opciones_de_los_filtros_no_traen_nada_de_otra_sucursal_salvo_con_alcance_de_empresa_y_asignacion_a_ambas()
    {
        var m = await MundoAsync("de Otra Sucursal");
        using var _ = m.E;
        await m.E.CrearUsuarioConRolAsync("dos-sucursales-opciones", PermisosDeLectura, TipoDeAlcance.Empresa);
        // Permisos de empresa (DEC-099): cubren las dos sucursales.
        var dos = await m.E.TokenDeAsync("dos-sucursales-opciones");
        await m.E.CrearUsuarioConRolAsync("una-sucursal-opciones", ["rep.ventas.consultar"], TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var una = await m.E.TokenDeAsync("una-sucursal-opciones");
        var propias = await LeerTodoAsync(m, m.Token);
        ExigirConDatos(propias);

        await MoverAsync(m, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, false);
        var antes = await FotoDeTablasAsync(m.E);
        ExigirVacio(await LeerTodoAsync(m, m.Token), "otra_sucursal", "Otra Sucursal");
        var deVentas = new Dictionary<string, SortedSet<string>>();
        foreach (var caso in Casos.Where(x => x.Reporte == "ventas"))
        {
            deVentas[caso.Reporte + "/" + caso.Filtro] = await LeerOpcionesAsync(m, una, caso, "&alcance=empresa");   // quien solo cubre una sucursal recibe solo la suya
        }

        ExigirVacio(deVentas, "otra_sucursal con alcance=empresa de quien solo cubre una", "Otra Sucursal");
        ExigirVacio(await LeerTodoAsync(m, dos), "otra_sucursal sin alcance=empresa aunque este asignado a las dos", "Otra Sucursal");
        await ExigirReporteSinFilasAsync(m, m.Token, propias, "otra_sucursal");
        Assert.Equal(antes, await FotoDeTablasAsync(m.E));

        // SPEC-REP-001 §6.1: con alcance de empresa y asignación a las dos sucursales sí aparece lo de la otra (control: el vacío de arriba lo explica el alcance).
        ExigirIguales(propias, await LeerTodoAsync(m, dos, "&alcance=empresa"), "Alcance de empresa con las dos sucursales");

        await MoverAsync(m, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, false);
        ExigirIguales(propias, await LeerTodoAsync(m, m.Token), "Control propio tras devolver");
    }

    [Fact(Timeout = 600_000)]
    public async Task BR_CORE_001_con_alcance_propio_las_opciones_de_ventas_solo_traen_lo_del_propio_vendedor()
    {
        var m = await MundoAsync("Propia");
        using var _ = m.E;
        // Lo de los demás vendedores se distingue por nombre; lo del vendedor propio conserva «Propia».
        var otros = $"d.vendedor_id <> UUID_TO_BIN('{m.VendedorId}')";
        var clienteAjeno = EscenarioVentas.NuevoId();
        // ven/0018: el cliente de la venta existe en terceros.
        await m.E.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"SELECT UUID_TO_BIN('{clienteAjeno}'), d.empresa_id, 'fisica', 'Cliente Ficticio de Otro Vendedor', 'activo', 'cliente ficticio de otro vendedor', UTC_TIMESTAMP(3) FROM ven_documento d WHERE {otros} LIMIT 1");
        await m.E.EjecutarAsync($"UPDATE ven_documento d SET d.cliente_nombre = 'Cliente Ficticio de Otro Vendedor', d.cliente_id = UUID_TO_BIN('{clienteAjeno}') WHERE {otros}");
        await m.E.EjecutarAsync($"UPDATE ven_documento_linea l JOIN ven_documento d ON d.id = l.documento_id SET l.marca_nombre = 'Marca Ficticia de Otro Vendedor', l.categoria_nombre = 'Categoria Ficticia de Otro Vendedor' WHERE {otros}");
        var todos = await LeerTodoAsync(m, m.Token);
        var ids = todos["ventas/vendedorId"];
        Assert.True(ids.Count > 1, "Control: el reportero ve a varios vendedores");

        foreach (var filtro in new[] { "vendedorId", "clienteId", "conceptoId", "marca", "categoria" })
        {
            var propias = await LeerOpcionesAsync(m, m.Vendedor, ("ventas", filtro, true));
            Assert.True(propias.Count > 0, $"Control propio ventas/{filtro}: el vendedor ve lo suyo");
            Assert.True(propias.IsSubsetOf(todos["ventas/" + filtro]) && propias.Count < todos["ventas/" + filtro].Count, $"Control: ventas/{filtro} propias deben ser menos que las de todos: [{string.Join("; ", propias)}] de [{string.Join("; ", todos["ventas/" + filtro])}]");
            Assert.DoesNotContain(propias, o => o.Contains("Otro Vendedor", StringComparison.Ordinal));
        }

        var propio = Assert.Single(await LeerOpcionesAsync(m, m.Vendedor, ("ventas", "vendedorId", true)));
        Assert.StartsWith(m.VendedorId.ToString() + "|", propio, StringComparison.Ordinal);
        Assert.EndsWith("|Cliente Ficticio Propia", Assert.Single(await LeerOpcionesAsync(m, m.Vendedor, ("ventas", "clienteId", true))), StringComparison.Ordinal);
    }
}
