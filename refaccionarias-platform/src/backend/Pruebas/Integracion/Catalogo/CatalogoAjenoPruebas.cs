using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Catalogo.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// Precios de sucursal y escrituras por ruta del catálogo con un recurso real de OTRA EMPRESA y, en lo de sucursal, de OTRA SUCURSAL
/// (BR-CORE-001, BR-CORE-002, BR-CAT-002; SPEC-CAT-001, SPEC-CAT-002; IT-1097). Lo ajeno se crea por la API y se mueve en la base; cada
/// variante cambia un solo filtro (la de empresa deja la sucursal de la sesión). El catálogo es de empresa: sus tablas no tienen sucursal
/// (solo <c>cat_precio_sucursal</c>, migración cat/0006). Importes y porcentajes ficticios, de prueba.
/// </summary>
public sealed class CatalogoAjenoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Precios = "/api/v1/cat/precios-sucursal";
    private const string Fuera = "/api/v1/cat/precios-sucursal/fuera-de-politica";
    private const string Politicas = "/api/v1/cat/politicas-precio-sucursal";

    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private sealed record Juego(
        string Categoria, string Marca, string Unidad, string Impuesto, string Lista, string Concepto, string Inactivo, string Equivalente,
        string Libre, string Equivalencia, string Precio, string Politica, string PrecioSucursal);

    private sealed record Mundo(EscenarioDeSesion E, string Admin, string Gerente, Juego Propio, Juego Ajeno);

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_las_clasificaciones_de_otra_empresa_no_se_editan()
    {
        var m = await CrearAsync();
        using var e = m.E;
        await MoverAOtraEmpresaAsync(m);
        var casos = new (string Ruta, string Tabla, string Ajeno, string Propio)[]
        {
            ("categorias", "cat_categoria", m.Ajeno.Categoria, m.Propio.Categoria),
            ("marcas", "cat_marca", m.Ajeno.Marca, m.Propio.Marca),
            ("unidades", "cat_unidad_medida", m.Ajeno.Unidad, m.Propio.Unidad),
            ("impuestos", "cat_impuesto", m.Ajeno.Impuesto, m.Propio.Impuesto),
        };

        var antes = await FotoDeTablasAsync(e);
        foreach (var (ruta, tabla, ajeno, _) in casos)
        {
            var cuerpo = new { nombre = "Cambio ajeno", version = await VersionAsync(e, tabla, ajeno) };
            await ExigirNoExisteAsync(m, HttpMethod.Put, id => $"/api/v1/cat/{ruta}/{id}", ajeno, cuerpo, m.Admin);
        }

        await ExigirSinCambiosAsync(e, antes);
        foreach (var (ruta, tabla, _, propio) in casos)
        {
            await ExigirAsync(m, HttpMethod.Put, $"/api/v1/cat/{ruta}/{propio}", new { nombre = "Cambio propio", version = await VersionAsync(e, tabla, propio) }, m.Admin, HttpStatusCode.OK);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CAT_002_la_lista_y_el_precio_de_otra_empresa_no_se_editan_ni_cancelan()
    {
        var m = await CrearAsync();
        using var e = m.E;
        await MoverAOtraEmpresaAsync(m);

        var antes = await FotoDeTablasAsync(e);
        var cuerpo = new { nombre = "Lista ajena cambiada", version = await VersionAsync(e, "cat_lista_precio", m.Ajeno.Lista) };
        await ExigirNoExisteAsync(m, HttpMethod.Put, id => $"/api/v1/cat/listas-precio/{id}", m.Ajeno.Lista, cuerpo, m.Admin);
        await ExigirNoExisteAsync(m, HttpMethod.Post, id => $"/api/v1/cat/precios/{id}/cancelar", m.Ajeno.Precio, new { motivo = "No es mío" }, m.Admin);
        await ExigirSinCambiosAsync(e, antes);
        Assert.Equal(1, await e.ContarAsync("cat_precio", $"id = {B(m.Ajeno.Precio)} AND estado = 'activo' AND vigente_hasta IS NULL"));

        await ExigirAsync(m, HttpMethod.Put, $"/api/v1/cat/listas-precio/{m.Propio.Lista}",
            new { nombre = "Lista propia cambiada", version = await VersionAsync(e, "cat_lista_precio", m.Propio.Lista) }, m.Admin, HttpStatusCode.OK);
        await ExigirAsync(m, HttpMethod.Post, $"/api/v1/cat/precios/{m.Propio.Precio}/cancelar", new { motivo = "Ya no" }, m.Admin, HttpStatusCode.OK);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_el_concepto_de_otra_empresa_no_se_edita_desactiva_ni_reactiva()
    {
        var m = await CrearAsync();
        using var e = m.E;
        await MoverAOtraEmpresaAsync(m);
        var version = await VersionAsync(e, "cat_concepto", m.Ajeno.Concepto);
        var versionInactivo = await VersionAsync(e, "cat_concepto", m.Ajeno.Inactivo);

        var antes = await FotoDeTablasAsync(e);
        await ExigirNoExisteAsync(m, HttpMethod.Put, id => $"/api/v1/cat/conceptos/{id}", m.Ajeno.Concepto, new { nombre = "Cambio ajeno", version }, m.Admin);
        await ExigirNoExisteAsync(m, HttpMethod.Post, id => $"/api/v1/cat/conceptos/{id}/desactivar", m.Ajeno.Concepto, new { motivo = "No es mío", version }, m.Admin);
        await ExigirNoExisteAsync(m, HttpMethod.Post, id => $"/api/v1/cat/conceptos/{id}/reactivar", m.Ajeno.Inactivo, new { version = versionInactivo }, m.Admin);

        // El sustituto del cuerpo es una referencia: con uno ajeno responde igual que con uno inexistente (Conceptos.cs:368-371 y 665).
        var rutaPropia = $"/api/v1/cat/conceptos/{m.Propio.Concepto}";
        var propia = await VersionAsync(e, "cat_concepto", m.Propio.Concepto);
        var conAjeno = await EnviarAsync(m, HttpMethod.Put, rutaPropia, new { estado = "sustituido", sustitutoId = m.Ajeno.Concepto, version = propia }, m.Admin);
        var conNada = await EnviarAsync(m, HttpMethod.Put, rutaPropia, new { estado = "sustituido", sustitutoId = Guid.NewGuid(), version = propia }, m.Admin);
        Assert.True(conAjeno.Estado == HttpStatusCode.UnprocessableEntity, $"sustituto ajeno: {conAjeno.Numero} {conAjeno.Texto}");
        Assert.Equal("cat.concepto.sustituto_no_valido", conAjeno.Codigo);
        Assert.Equal(CuerpoEstable(conNada), CuerpoEstable(conAjeno));
        await ExigirSinCambiosAsync(e, antes);

        await ExigirAsync(m, HttpMethod.Put, rutaPropia,
            new { estado = "sustituido", sustitutoId = m.Propio.Libre, version = await VersionAsync(e, "cat_concepto", m.Propio.Concepto) }, m.Admin, HttpStatusCode.OK);
        await ExigirAsync(m, HttpMethod.Put, $"/api/v1/cat/conceptos/{m.Propio.Concepto}",
            new { nombre = "Cambio propio", version = await VersionAsync(e, "cat_concepto", m.Propio.Concepto) }, m.Admin, HttpStatusCode.OK);
        await ExigirAsync(m, HttpMethod.Post, $"/api/v1/cat/conceptos/{m.Propio.Concepto}/desactivar",
            new { motivo = "Prueba", version = await VersionAsync(e, "cat_concepto", m.Propio.Concepto) }, m.Admin, HttpStatusCode.OK);
        await ExigirAsync(m, HttpMethod.Post, $"/api/v1/cat/conceptos/{m.Propio.Inactivo}/reactivar",
            new { version = await VersionAsync(e, "cat_concepto", m.Propio.Inactivo) }, m.Admin, HttpStatusCode.OK);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_las_equivalencias_no_alcanzan_conceptos_de_otra_empresa()
    {
        var m = await CrearAsync();
        using var e = m.E;
        await MoverAOtraEmpresaAsync(m);
        var version = await VersionAsync(e, "cat_equivalencia", m.Ajeno.Equivalencia);

        var antes = await FotoDeTablasAsync(e);

        // Concepto de la ruta ajeno: lectura, alta y cambio.
        await ExigirNoExisteAsync(m, HttpMethod.Get, id => $"/api/v1/cat/conceptos/{id}/equivalencias", m.Ajeno.Concepto, null, m.Admin);
        await ExigirNoExisteAsync(m, HttpMethod.Post, id => $"/api/v1/cat/conceptos/{id}/equivalencias", m.Ajeno.Concepto,
            new { equivalenteId = m.Propio.Libre, direccion = "bidireccional" }, m.Admin);
        await ExigirNoExisteAsync(m, HttpMethod.Put, id => $"/api/v1/cat/conceptos/{m.Ajeno.Concepto}/equivalencias/{id}", m.Ajeno.Equivalencia,
            new { nota = "Cambio ajeno", version }, m.Admin);
        await ExigirNoExisteAsync(m, HttpMethod.Put, id => $"/api/v1/cat/conceptos/{m.Propio.Concepto}/equivalencias/{id}", m.Ajeno.Equivalencia,
            new { nota = "Cambio ajeno", version }, m.Admin);

        // Concepto propio con equivalente ajeno en el cuerpo: es una referencia, 422 (MargenYEquivalencias.cs:185-187).
        var ruta = $"/api/v1/cat/conceptos/{m.Propio.Concepto}/equivalencias";
        var ajeno = await EnviarAsync(m, HttpMethod.Post, ruta, new { equivalenteId = m.Ajeno.Libre, direccion = "bidireccional" }, m.Admin);
        var nada = await EnviarAsync(m, HttpMethod.Post, ruta, new { equivalenteId = Guid.NewGuid(), direccion = "bidireccional" }, m.Admin);
        Assert.True(ajeno.Estado == HttpStatusCode.UnprocessableEntity, $"equivalente ajeno: {ajeno.Numero} {ajeno.Texto}");
        Assert.Equal("cat.concepto.referencia_no_valida", ajeno.Codigo);
        Assert.Equal(CuerpoEstable(nada), CuerpoEstable(ajeno));
        await ExigirSinCambiosAsync(e, antes);

        await ExigirAsync(m, HttpMethod.Post, ruta, new { equivalenteId = m.Propio.Libre, direccion = "bidireccional" }, m.Admin, HttpStatusCode.Created);
        await ExigirAsync(m, HttpMethod.Put, $"{ruta}/{m.Propio.Equivalencia}",
            new { nota = "Cambio propio", version = await VersionAsync(e, "cat_equivalencia", m.Propio.Equivalencia) }, m.Admin, HttpStatusCode.OK);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_los_precios_de_sucursal_de_otra_empresa_no_se_ven_ni_se_cancelan()
    {
        var m = await CrearAsync();
        using var e = m.E;
        await MoverAOtraEmpresaAsync(m);
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal",
            $"id = {B(m.Ajeno.PrecioSucursal)} AND empresa_id = {B(EscenarioDeSesion.OtraEmpresaId)} AND sucursal_id = {B(EscenarioDeSesion.SucursalId)}"));

        var antes = await FotoDeTablasAsync(e);
        await ExigirListaAsync(m, $"{Precios}?conceptoId={m.Ajeno.Concepto}", m.Gerente);
        await ExigirListaAsync(m, $"{Precios}?listaPrecioId={m.Ajeno.Lista}", m.Gerente);
        await ExigirListaAsync(m, $"{Precios}?listaPrecioId={m.Propio.Lista}", m.Gerente, m.Propio.PrecioSucursal);
        await ExigirListaAsync(m, Fuera, m.Gerente, m.Propio.PrecioSucursal);
        // La política es de la empresa (PreciosDeSucursal.cs:89 y 130): solo cabe la variante de otra empresa.
        await ExigirListaAsync(m, Politicas, m.Admin, m.Propio.Politica);
        await ExigirListaAsync(m, $"{Politicas}?listaPrecioId={m.Ajeno.Lista}", m.Admin);
        await ExigirNoExisteAsync(m, HttpMethod.Post, id => $"{Precios}/{id}/cancelar", m.Ajeno.PrecioSucursal, new { motivo = "No es mío" }, m.Gerente);
        await ExigirSinCambiosAsync(e, antes);
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", $"id = {B(m.Ajeno.PrecioSucursal)} AND estado = 'activo' AND vigente_hasta IS NULL"));

        await ExigirAsync(m, HttpMethod.Post, $"{Precios}/{m.Propio.PrecioSucursal}/cancelar", new { motivo = "Ya no" }, m.Gerente, HttpStatusCode.OK);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_los_precios_de_otra_sucursal_no_se_ven_ni_se_cancelan()
    {
        var m = await CrearAsync(conAjeno: false);
        using var e = m.E;

        // El precio de la otra sucursal es del segundo concepto del juego propio: misma empresa y misma lista, solo cambia la sucursal.
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(m.Admin, m.Propio.Libre, m.Propio.Lista, 100m)).Estado);
        var otra = await PrecioDeSucursalAsync(m, m.Propio.Libre, m.Propio.Lista, 100.5m);
        await e.EjecutarAsync($"UPDATE cat_precio_sucursal SET sucursal_id = {B(EscenarioDeSesion.OtraSucursalId)} WHERE id = {B(otra)}");
        await EstrecharAsync(m, m.Propio.Lista, 0.1m);
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal",
            $"id = {B(otra)} AND empresa_id = {B(EscenarioDeSesion.EmpresaId)} AND sucursal_id = {B(EscenarioDeSesion.OtraSucursalId)}"));

        var antes = await FotoDeTablasAsync(e);
        await ExigirListaAsync(m, $"{Precios}?conceptoId={m.Propio.Libre}", m.Gerente);
        await ExigirListaAsync(m, $"{Precios}?listaPrecioId={m.Propio.Lista}", m.Gerente, m.Propio.PrecioSucursal);
        await ExigirListaAsync(m, Fuera, m.Gerente, m.Propio.PrecioSucursal);
        await ExigirNoExisteAsync(m, HttpMethod.Post, id => $"{Precios}/{id}/cancelar", otra, new { motivo = "No es mío" }, m.Gerente);
        await ExigirSinCambiosAsync(e, antes);
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", $"id = {B(otra)} AND estado = 'activo' AND vigente_hasta IS NULL"));

        await ExigirAsync(m, HttpMethod.Post, $"{Precios}/{m.Propio.PrecioSucursal}/cancelar", new { motivo = "Ya no" }, m.Gerente, HttpStatusCode.OK);
    }

    // ---------- escenario ----------

    private async Task<Mundo> CrearAsync(bool conAjeno = true)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, PermisosDeCatalogo.PrecioSucursalAdministrar]);
        _ = await e.CrearUsuarioConRolAsync("gerente", [PermisosDeCatalogo.PrecioSucursalAdministrar, PermisosDeCatalogo.PrecioConsultar], TipoDeAlcance.Sucursal);
        var gerente = await e.TokenDeAsync("gerente");
        var m = new Mundo(e, admin, gerente, null!, null!);
        var propio = await JuegoAsync(m, "PR");
        var ajeno = conAjeno ? await JuegoAsync(m, "AJ") : propio;
        return m with { Propio = propio, Ajeno = ajeno };
    }

    private static async Task<string> CreadoAsync(Mundo m, string ruta, object cuerpo)
    {
        var r = await m.E.PublicarAsync(ruta, m.Admin, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, $"{ruta}: {r.Texto}");
        return r.Propiedad("id")!;
    }

    /// <summary>Clasificaciones, lista, conceptos, equivalencia, precio programado, política y precio de sucursal programado, todo por la API.</summary>
    private static async Task<Juego> JuegoAsync(Mundo m, string marca)
    {
        var (e, admin) = (m.E, m.Admin);
        var categoria = await CreadoAsync(m, "/api/v1/cat/categorias", new { clave = "CA-" + marca, nombre = "Categoría " + marca });
        var fabricante = await CreadoAsync(m, "/api/v1/cat/marcas", new { clave = "MA-" + marca, nombre = "Marca " + marca });
        var unidad = await e.UnidadAsync(admin, "U" + marca);
        var impuesto = await CreadoAsync(m, "/api/v1/cat/impuestos", new { clave = "IM-" + marca, nombre = "Impuesto " + marca, tasa = 7.5m });
        var lista = await e.ListaAsync(admin, "L-" + marca);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "UNO-" + marca);
        var inactivo = await e.ConceptoOkAsync(admin, unidad, "OFF-" + marca);
        var equivalente = await e.ConceptoOkAsync(admin, unidad, "DOS-" + marca);
        var libre = await e.ConceptoOkAsync(admin, unidad, "LIBRE-" + marca);
        var baja = await e.PublicarAsync($"/api/v1/cat/conceptos/{inactivo}/desactivar", admin, new { motivo = "Prueba", version = await VersionAsync(e, "cat_concepto", inactivo) });
        Assert.True(baja.Estado == HttpStatusCode.OK, baja.Texto);
        var equivalencia = await CreadoAsync(m, $"/api/v1/cat/conceptos/{concepto}/equivalencias", new { equivalenteId = equivalente, direccion = "bidireccional" });
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 100m)).Estado);
        var programado = await e.PrecioAsync(admin, concepto, lista, 110m, e.Reloj.Ahora.AddDays(5));
        Assert.True(programado.Estado == HttpStatusCode.Created, programado.Texto);
        var politica = await e.ReemplazarAsync(Politicas, admin, new { listaPrecioId = lista, variacionMinPct = -10m, variacionMaxPct = 5m });
        Assert.True(politica.Estado == HttpStatusCode.OK, politica.Texto);
        var deSucursal = await PrecioDeSucursalAsync(m, concepto, lista, 95m);
        await EstrecharAsync(m, lista, 1m);
        return new Juego(
            categoria, fabricante, unidad, impuesto, lista, concepto, inactivo, equivalente, libre, equivalencia,
            programado.Cuerpo.GetProperty("precio").GetProperty("id").GetString()!, politica.Propiedad("id")!, deSucursal);
    }

    private static async Task<string> PrecioDeSucursalAsync(Mundo m, string concepto, string lista, decimal importe)
    {
        var r = await EnviarAsync(m, HttpMethod.Post, Precios,
            new { conceptoId = concepto, listaPrecioId = lista, importe, motivo = "Competencia local", vigenteDesde = m.E.Reloj.Ahora.AddDays(2) }, m.Gerente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Cuerpo.GetProperty("precio").GetProperty("id").GetString()!;
    }

    /// <summary>Estrecha la política: el precio de sucursal ya guardado queda fuera y aparece en «fuera de política».</summary>
    private static async Task EstrecharAsync(Mundo m, string lista, decimal pct)
    {
        var version = await m.E.ConsultarEscalarAsync<int>($"SELECT version FROM cat_politica_precio_sucursal WHERE lista_precio_id = {B(lista)}");
        var r = await m.E.ReemplazarAsync(Politicas, m.Admin, new { listaPrecioId = lista, variacionMinPct = -pct, variacionMaxPct = pct, version });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    /// <summary>Todo el juego ajeno pasa a la otra empresa (la sucursal no cambia) y se comprueba que ninguna fila quedó en la propia.</summary>
    private static async Task MoverAOtraEmpresaAsync(Mundo m)
    {
        var a = m.Ajeno;
        var conceptos = $"{B(a.Concepto)}, {B(a.Inactivo)}, {B(a.Equivalente)}, {B(a.Libre)}";
        var filas = new (string Tabla, string Condicion)[]
        {
            ("cat_categoria", $"id = {B(a.Categoria)}"),
            ("cat_marca", $"id = {B(a.Marca)}"),
            ("cat_unidad_medida", $"id = {B(a.Unidad)}"),
            ("cat_impuesto", $"id = {B(a.Impuesto)}"),
            ("cat_lista_precio", $"id = {B(a.Lista)}"),
            ("cat_concepto", $"id IN ({conceptos})"),
            ("cat_producto_detalle", $"concepto_id IN ({conceptos})"),
            ("cat_codigo", $"concepto_id IN ({conceptos})"),
            ("cat_concepto_impuesto", $"concepto_id IN ({conceptos})"),
            ("cat_equivalencia", $"id = {B(a.Equivalencia)}"),
            ("cat_precio", $"lista_precio_id = {B(a.Lista)}"),
            ("cat_politica_precio_sucursal", $"id = {B(a.Politica)}"),
            ("cat_precio_sucursal", $"id = {B(a.PrecioSucursal)}"),
        };
        var otra = B(EscenarioDeSesion.OtraEmpresaId);
        foreach (var (tabla, condicion) in filas)
        {
            await m.E.EjecutarAsync($"SET foreign_key_checks = 0; UPDATE {tabla} SET empresa_id = {otra} WHERE {condicion}; SET foreign_key_checks = 1");
            var total = await m.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE {condicion}");
            var alla = await m.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE ({condicion}) AND empresa_id = {otra}");
            Assert.True(alla == total, $"{tabla}: {alla} de {total} filas quedaron ajenas");
        }
    }

    // ---------- comprobaciones ----------

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string B(string id) => $"UUID_TO_BIN('{id}')";

    private static Task<int> VersionAsync(EscenarioDeSesion e, string tabla, string id) =>
        e.ConsultarEscalarAsync<int>($"SELECT version FROM {tabla} WHERE id = {B(id)}");

    /// <summary>Cada escritura con una clave de idempotencia nueva.</summary>
    private static Task<RespuestaHttp> EnviarAsync(Mundo m, HttpMethod metodo, string ruta, object? cuerpo, string token) =>
        m.E.ConClaveAsync(metodo, ruta, token, cuerpo, metodo == HttpMethod.Get ? null : Guid.NewGuid().ToString("N"));

    private static async Task ExigirAsync(Mundo m, HttpMethod metodo, string ruta, object cuerpo, string token, HttpStatusCode esperado)
    {
        var r = await EnviarAsync(m, metodo, ruta, cuerpo, token);
        Assert.True(r.Estado == esperado, $"control {metodo} {ruta}: {r.Numero} {r.Texto}");
    }

    /// <summary>El recurso ajeno responde 404 <c>core.no_existe</c> con el mismo cuerpo que un identificador inexistente.</summary>
    private static async Task ExigirNoExisteAsync(Mundo m, HttpMethod metodo, Func<string, string> ruta, string ajeno, object? cuerpo, string token)
    {
        var r = await EnviarAsync(m, metodo, ruta(ajeno), cuerpo, token);
        var nada = await EnviarAsync(m, metodo, ruta(Guid.NewGuid().ToString()), cuerpo, token);
        Assert.True(r.Estado == HttpStatusCode.NotFound, $"BR-CORE-001 {metodo} {ruta(ajeno)} ajeno: {r.Numero} {r.Texto}");
        Assert.Equal("core.no_existe", r.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, nada.Estado);
        Assert.Equal(CuerpoEstable(nada), CuerpoEstable(r));
    }

    /// <summary>La lista trae exactamente los identificadores dados (en <c>total</c> y en <c>datos</c>).</summary>
    private static async Task ExigirListaAsync(Mundo m, string ruta, string token, params string[] ids)
    {
        var r = await m.E.ObtenerAsync(ruta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{ruta}: {r.Numero} {r.Texto}");
        var vistos = r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString()!).Order(StringComparer.Ordinal).ToArray();
        Assert.True(ids.Order(StringComparer.Ordinal).SequenceEqual(vistos), $"BR-CORE-001 {ruta}: esperado [{string.Join(",", ids)}], llegó {r.Texto}");
        Assert.Equal(ids.Length, r.Cuerpo.GetProperty("total").GetInt32());
    }

    private static string CuerpoEstable(RespuestaHttp r) =>
        string.Join(
            "|", r.Cuerpo.EnumerateObject().Where(p => p.Name is not ("traceId" or "correlacion" or "correlacionId" or "instance" or "instancia")).Select(p => $"{p.Name}={p.Value.GetRawText()}"));

    /// <summary>
    /// Filas y <c>CHECKSUM TABLE</c> de todas las tablas, incluidas <c>cat_*</c> y <c>syn_bandeja_salida</c>. Se excluye
    /// <c>core_idempotencia</c>: el filtro guarda la respuesta por clave, también la del rechazo.
    /// </summary>
    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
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

    private static async Task ExigirSinCambiosAsync(EscenarioDeSesion e, Dictionary<string, long> antes)
    {
        var despues = await FotoDeTablasAsync(e);
        var cambios = antes.Where(p => despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-002: lo ajeno no puede cambiar nada: " + string.Join("; ", cambios));
    }
}
