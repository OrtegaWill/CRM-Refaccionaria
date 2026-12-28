using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// Huecos de IT-1096 (IT-1211; BR-CORE-001, BR-CORE-002, BR-INV-001, SPEC-REP-001 §6.1): las opciones de <c>cartera/clienteId</c> y de <c>kardex-resumido</c> no traen nada de otra empresa ni de otra sucursal, y un
/// identificador o un filtro inexistente responde igual que uno ajeno. Todo ficticio. Cada dato ajeno se separa del propio en una sola columna (la de empresa conserva la sucursal de la sesión y la de sucursal conserva la
/// empresa), para que un vacío solo lo explique ese filtro. Los movimientos de inventario son inmutables: nacen ya con la empresa o la sucursal ajenas y el control es otro juego con la misma forma y datos propios.
/// </summary>
public sealed class OpcionesDeReportesAjenasCarteraYKardexPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Periodo = "desde=2026-11-29&hasta=2026-12-01";

    private static readonly string[] Permisos = ["rep.caja.consultar", "rep.inventario.consultar"];

    private static readonly string[] FiltrosDeKardex = ["almacenId", "conceptoId", "categoriaId", "marcaId"];

    private static readonly Guid SucursalPropia = EscenarioDeSesion.SucursalId;

    private sealed record Mundo(ConjuntoDeMargenes C, string Token)
    {
        public EscenarioDeSesion E => C.E;
    }

    private sealed record Cliente(string Id, string Nombre, string Documento);

    private sealed record JuegoDeKardex(string Concepto, string Almacen, string NombreDeAlmacen, string Categoria, string Marca);

    private async Task<Mundo> MundoAsync()
    {
        var c = await ConjuntoDeMargenes.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        return new Mundo(c, await EscenarioCatalogo.UsuarioAsync(c.E, "ve-cartera-y-kardex", Permisos));
    }

    private static async Task<string> DosSucursalesAsync(Mundo m)
    {
        _ = await m.E.CrearUsuarioConRolAsync("cartera-dos-sucursales", Permisos, TipoDeAlcance.Empresa);
        return await m.E.TokenDeAsync("cartera-dos-sucursales");
    }

    private static async Task<Cliente> ClienteConAdeudoAsync(Mundo m, string nombre, Guid empresa, Guid sucursal)
    {
        var tercero = EscenarioVentas.NuevoId();
        var documento = EscenarioVentas.NuevoId();
        await m.E.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{tercero}'), UUID_TO_BIN('{empresa}'), 'moral', '{nombre}', LOWER('{nombre}'), UTC_TIMESTAMP(3))");
        await m.E.EjecutarAsync(
            "INSERT INTO fin_documento_cobrar (id, empresa_id, sucursal_id, tercero_id, documento_venta_id, folio, fecha_documento, importe, saldo, vence, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN('{documento}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{tercero}'), UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), 'F-{documento.ToString()[^6..]}', "
            + "'2026-11-01', 2417.63, 2417.63, '2026-11-15', 'abierto', UTC_TIMESTAMP(3))");
        return new Cliente(tercero.ToString(), nombre, documento.ToString());
    }

    private static async Task DevolverALaSesionAsync(Mundo m, Cliente c)
    {
        await m.E.EjecutarAsync($"UPDATE ter_tercero SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') WHERE id = UUID_TO_BIN('{c.Id}')");
        await m.E.EjecutarAsync(
            $"UPDATE fin_documento_cobrar SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), sucursal_id = UUID_TO_BIN('{SucursalPropia}') WHERE id = UUID_TO_BIN('{c.Documento}')");
    }

    /// <summary>
    /// Almacén, saldo y dos movimientos (uno anterior al periodo, con existencia 7, y una salida dentro de él) con la empresa y la sucursal dadas. El producto es de la empresa de la sesión y solo tiene los
    /// movimientos de este juego: con un producto de otra empresa, CAT lo escondería y no se probaría el filtro de INV.
    /// </summary>
    private static async Task<JuegoDeKardex> KardexAsync(Mundo m, string codigo, string etiqueta, Guid empresa, Guid sucursal)
    {
        var categoria = EscenarioVentas.NuevoId().ToString();
        var marca = EscenarioVentas.NuevoId().ToString();
        foreach (var (tabla, id, nombre) in new[] { ("cat_categoria", categoria, "Categoria Kardex Ficticia " + etiqueta), ("cat_marca", marca, "Marca Kardex Ficticia " + etiqueta) })
        {
            await m.E.EjecutarAsync(
                $"INSERT INTO {tabla} (id, empresa_id, clave, nombre, creado_en, creado_por) "
                + $"SELECT UUID_TO_BIN('{id}'), empresa_id, '{codigo}', '{nombre}', creado_en, creado_por FROM cat_concepto WHERE id = UUID_TO_BIN('{m.C.Pa}')");
        }

        var concepto = await m.E.ProductoAsync(m.C.M.T, codigo, 58m, categoriaId: categoria, marcaId: marca);
        var almacen = EscenarioVentas.NuevoId().ToString();
        var nombreDeAlmacen = "Almacen Kardex Ficticio " + etiqueta;
        await m.E.EjecutarAsync(
            "INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, creado_en) "
            + $"VALUES (UUID_TO_BIN('{almacen}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), '{codigo}', '{nombreDeAlmacen}', 'vendible', UTC_TIMESTAMP(3))");
        foreach (var (tipo, sentido, cantidad, resultante, fecha) in new[] { ("entrada_apertura", 1, "7", "7", "2026-11-01 12:00:00"), ("salida_merma", -1, "3", "4", "2026-11-30 12:00:00") })
        {
            await m.E.EjecutarAsync(
                "INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en) "
                + $"VALUES (UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{concepto}'), UUID_TO_BIN('{almacen}'), '{tipo}', {sentido}, {cantidad}, 10, "
                + $"'prueba', UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), {resultante}, 10, '{fecha}')");
        }

        await m.E.EjecutarAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, actualizado_en) "
            + $"VALUES (UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), UUID_TO_BIN('{concepto}'), UUID_TO_BIN('{almacen}'), 4, UTC_TIMESTAMP(3))");
        return new JuegoDeKardex(concepto, almacen, nombreDeAlmacen, categoria, marca);
    }

    private static async Task<RespuestaHttp> OkAsync(Mundo m, string ruta, string token)
    {
        var r = await m.E.ObtenerAsync("/api/v1/rep/" + ruta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {(int)r.Estado} {r.Texto}");
        return r;
    }

    private static async Task<List<string>> OpcionesAsync(Mundo m, string ruta, string token)
    {
        var r = await OkAsync(m, ruta, token);
        var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString() + "|" + d.GetProperty("nombre").GetString()).ToList();
        Assert.True(r.Cuerpo.GetProperty("total").GetInt32() == datos.Count, $"{ruta}: total distinto de datos: {r.Texto}");
        return datos;
    }

    private static void ExigirSinRastro(string texto, string que, params string[] ajenos)
    {
        foreach (var ajeno in ajenos)
        {
            Assert.False(texto.Contains(ajeno, StringComparison.OrdinalIgnoreCase), $"BR-CORE-001/002 {que}: sale «{ajeno}» en {texto}");
        }
    }

    private static string SinCorrelacion(RespuestaHttp r) =>
        (int)r.Estado + "|" + string.Join("|", r.Cuerpo.EnumerateObject().Where(p => p.Name != "correlacion").Select(p => p.Name + "=" + p.Value.GetRawText()));

    /// <summary>La ruta con el id ajeno responde exactamente lo mismo (estado y cuerpo) que con un id que no existe.</summary>
    private static async Task ExigirIgualQueInexistenteAsync(Mundo m, Func<string, string> ruta, string idAjeno, string token)
    {
        var ajeno = await m.E.ObtenerAsync("/api/v1/rep/" + ruta(idAjeno), token);
        var inexistente = await m.E.ObtenerAsync("/api/v1/rep/" + ruta(EscenarioVentas.NuevoId().ToString()), token);
        Assert.True(SinCorrelacion(ajeno) == SinCorrelacion(inexistente), $"BR-CORE-001/002 {ruta(idAjeno)}: distingue un id ajeno de uno inexistente. Ajeno: {ajeno.Texto} Inexistente: {inexistente.Texto}");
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

    private async Task CarteraAjenaAsync(Guid empresa, Guid sucursal, string etiqueta)
    {
        var m = await MundoAsync();
        using var _ = m.E;
        var propio = await ClienteConAdeudoAsync(m, "Cliente Cartera Ficticio Propio", EscenarioDeSesion.EmpresaId, SucursalPropia);
        var ajeno = await ClienteConAdeudoAsync(m, "Cliente Cartera Ficticio " + etiqueta, empresa, sucursal);
        var antes = await FotoDeTablasAsync(m.E);

        var rutas = new List<string> { "cartera/opciones/clienteId?tamano=100" };
        if (empresa != EscenarioDeSesion.EmpresaId)
        {
            rutas.Add("cartera/opciones/clienteId?tamano=100&alcance=empresa");
        }

        foreach (var ruta in rutas)
        {
            var opciones = await OpcionesAsync(m, ruta, m.Token);
            ExigirSinRastro(string.Join(";", opciones), ruta, ajeno.Id, ajeno.Nombre);
            Assert.Equal([$"{propio.Id}|{propio.Nombre}"], opciones);
        }

        var reporte = await OkAsync(m, "cartera", m.Token);
        ExigirSinRastro(reporte.Texto, "cartera", ajeno.Id, ajeno.Nombre);
        Assert.Equal(1, reporte.Cuerpo.GetProperty("total").GetInt32());
        var filtrado = await OkAsync(m, "cartera?clienteId=" + ajeno.Id, m.Token);
        Assert.True(filtrado.Cuerpo.GetProperty("total").GetInt32() == 0, $"BR-CORE-001/002 el clienteId ajeno trae filas: {filtrado.Texto}");
        await ExigirIgualQueInexistenteAsync(m, id => "cartera?clienteId=" + id, ajeno.Id, m.Token);
        Assert.Equal(antes, await FotoDeTablasAsync(m.E));   // AC-1211-4

        // Control: con los mismos datos devueltos a la sesión, la opción y la fila aparecen.
        await DevolverALaSesionAsync(m, ajeno);
        Assert.Contains($"{ajeno.Id}|{ajeno.Nombre}", await OpcionesAsync(m, "cartera/opciones/clienteId?tamano=100", m.Token));
        Assert.Equal(1, (await OkAsync(m, "cartera?clienteId=" + ajeno.Id, m.Token)).Cuerpo.GetProperty("total").GetInt32());
    }

    private async Task KardexAjenoAsync(Guid empresa, Guid sucursal, string etiqueta)
    {
        var m = await MundoAsync();
        using var _ = m.E;
        var propio = await KardexAsync(m, "K-PR", "Propia", EscenarioDeSesion.EmpresaId, SucursalPropia);
        var ajeno = await KardexAsync(m, "K-AJ", etiqueta, empresa, sucursal);
        var dos = await DosSucursalesAsync(m);
        var antes = await FotoDeTablasAsync(m.E);

        string[] ajenos = [ajeno.Concepto, "K-AJ", ajeno.Almacen, ajeno.NombreDeAlmacen, ajeno.Categoria, "Categoria Kardex Ficticia " + etiqueta, ajeno.Marca, "Marca Kardex Ficticia " + etiqueta];
        string[] propios = [propio.Almacen, propio.Concepto, propio.Categoria, propio.Marca];
        for (var i = 0; i < FiltrosDeKardex.Length; i++)
        {
            var ruta = $"kardex-resumido/opciones/{FiltrosDeKardex[i]}?{Periodo}&tamano=100";

            // El producto K-AJ es de la empresa de la sesión a propósito: lo ajeno son sus movimientos, así que tampoco él, su categoría ni su marca pueden salir.
            var opciones = string.Join(";", await OpcionesAsync(m, ruta, m.Token));
            ExigirSinRastro(opciones, ruta, ajenos);
            Assert.Contains(propios[i] + "|", opciones, StringComparison.Ordinal);   // control: el juego propio, con la misma forma, sí aparece
        }

        var reporte = await OkAsync(m, $"kardex-resumido?{Periodo}&tamano=100", m.Token);
        ExigirSinRastro(reporte.Texto, "kardex-resumido", ajenos);
        Assert.Contains(propio.NombreDeAlmacen, reporte.Texto, StringComparison.Ordinal);

        foreach (var (filtro, id) in new[] { ("almacenId", ajeno.Almacen), ("conceptoId", ajeno.Concepto), ("categoriaId", ajeno.Categoria), ("marcaId", ajeno.Marca) })
        {
            var r = await OkAsync(m, $"kardex-resumido?{Periodo}&{filtro}={id}", m.Token);
            Assert.True(r.Cuerpo.GetProperty("total").GetInt32() == 0, $"BR-CORE-001/002 {filtro} ajeno trae filas: {r.Texto}");
            await ExigirIgualQueInexistenteAsync(m, x => $"kardex-resumido?{Periodo}&{filtro}={x}", id, m.Token);
        }

        Assert.Equal(antes, await FotoDeTablasAsync(m.E));   // AC-1211-4

        if (empresa == EscenarioDeSesion.EmpresaId)
        {
            // Control de la variante de sucursal: con alcance de empresa y asignación a las dos, los movimientos de la otra sí aparecen (SPEC-REP-001 §6.1).
            Assert.Contains($"{ajeno.Almacen}|{ajeno.NombreDeAlmacen}", await OpcionesAsync(m, $"kardex-resumido/opciones/almacenId?{Periodo}&alcance=empresa&tamano=100", dos));
            Assert.Contains(ajeno.Concepto + "|", string.Join(";", await OpcionesAsync(m, $"kardex-resumido/opciones/conceptoId?{Periodo}&alcance=empresa&tamano=100", dos)), StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 600_000)]
    public Task IT1211_AC_1211_1_cartera_otra_empresa_no_aparece_en_las_opciones_de_cliente_ni_en_el_reporte() =>
        CarteraAjenaAsync(EscenarioDeSesion.OtraEmpresaId, SucursalPropia, "de Otra Empresa");

    [Fact(Timeout = 600_000)]
    public Task IT1211_AC_1211_1_cartera_otra_sucursal_no_aparece_en_las_opciones_de_cliente_ni_en_el_reporte() =>
        CarteraAjenaAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, "de Otra Sucursal");

    [Fact(Timeout = 600_000)]
    public Task IT1211_AC_1211_2_kardex_resumido_no_trae_opciones_ni_filas_de_movimientos_de_otra_empresa() =>
        KardexAjenoAsync(EscenarioDeSesion.OtraEmpresaId, SucursalPropia, "de Otra Empresa");

    [Fact(Timeout = 600_000)]
    public Task IT1211_AC_1211_2_kardex_resumido_no_trae_opciones_ni_filas_de_movimientos_de_otra_sucursal() =>
        KardexAjenoAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, "de Otra Sucursal");

    [Fact(Timeout = 600_000)]
    public async Task IT1211_AC_1211_3_filtro_o_reporte_inexistente_no_existe_y_la_empresa_enviada_por_el_cliente_no_cuenta()
    {
        var m = await MundoAsync();
        using var _ = m.E;
        var ajeno = await ClienteConAdeudoAsync(m, "Cliente Cartera Ficticio de Otra Empresa", EscenarioDeSesion.OtraEmpresaId, SucursalPropia);
        var antes = await FotoDeTablasAsync(m.E);

        // Filtro inexistente, filtro de otro reporte y reporte inexistente: el mismo 404, con o sin un id ajeno en la consulta.
        string[] desconocidas =
        [
            "cartera/opciones/noExiste", "cartera/opciones/noExiste?clienteId=" + ajeno.Id, "cartera/opciones/almacenId", $"kardex-resumido/opciones/noExiste?{Periodo}",
            $"kardex-resumido/opciones/clienteId?{Periodo}&clienteId={ajeno.Id}", "noExiste/opciones/clienteId",
        ];
        var respuestas = new List<string>();
        foreach (var ruta in desconocidas)
        {
            var r = await m.E.ObtenerAsync("/api/v1/rep/" + ruta, m.Token);
            Assert.True(r.Estado == HttpStatusCode.NotFound && r.Codigo == "core.no_existe", $"{ruta}: {(int)r.Estado} {r.Texto}");
            ExigirSinRastro(r.Texto, ruta, ajeno.Id, ajeno.Nombre);
            respuestas.Add(SinCorrelacion(r));
        }

        Assert.Single(respuestas.Distinct());

        // BR-CORE-002: empresa y sucursal salen de la sesión; las que mande el cliente no cambian nada.
        var delCliente = $"empresaId={EscenarioDeSesion.OtraEmpresaId}&sucursalId={EscenarioDeSesion.SucursalDeOtraEmpresaId}";
        foreach (var ruta in new[] { "cartera/opciones/clienteId?tamano=100", $"kardex-resumido/opciones/almacenId?{Periodo}", $"traspasos/opciones/sucursalDestinoId?{Periodo}" })
        {
            var sin = await OpcionesAsync(m, ruta, m.Token);
            var con = await OpcionesAsync(m, $"{ruta}&{delCliente}", m.Token);
            Assert.True(sin.SequenceEqual(con), $"BR-CORE-002 {ruta}: con empresa del cliente [{string.Join("; ", con)}], sin ella [{string.Join("; ", sin)}]");
            ExigirSinRastro(string.Join(";", con), ruta, ajeno.Id, "Sucursal Tres");
        }

        Assert.Equal(antes, await FotoDeTablasAsync(m.E));   // AC-1211-4
    }
}
