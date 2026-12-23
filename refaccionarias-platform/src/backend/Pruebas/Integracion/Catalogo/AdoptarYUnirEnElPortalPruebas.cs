using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-802 (SPEC-SYN-003 §6 fila «Altas urgentes» y §7.3; SPEC-CAT-003 §6 paso 2 y CP-10): adoptar y unir una alta urgente desde el portal. El alta se ubica con el alcance de la sesión
/// (ajena o de otra organización, 404; visible sin <c>syn.revision.resolver</c>, 403), la empresa sale del alta y nunca del cuerpo, y no se une a otra alta por revisar. Sin
/// <c>Idempotency-Key</c>: la repetición responde 409 por la máquina de estados. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class AdoptarYUnirEnElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid OtraEmpresa = EscenarioDeSesion.OtraEmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S3 = Guid.Parse("00000000-0000-7000-8000-000000802003");
    private static readonly Guid Existente = Guid.Parse("00000000-0000-7000-8000-000000802101");
    private static readonly Guid AltaParaAdoptar = Guid.Parse("00000000-0000-7000-8000-000000802102");
    private static readonly Guid AltaParaUnir = Guid.Parse("00000000-0000-7000-8000-000000802103");
    private static readonly Guid OtraAltaPorRevisar = Guid.Parse("00000000-0000-7000-8000-000000802104");
    private static readonly Guid AltaDeOtraEmpresa = Guid.Parse("00000000-0000-7000-8000-000000802105");
    private static readonly Guid PiezaDeOtraEmpresa = Guid.Parse("00000000-0000-7000-8000-000000802106");
    private static readonly Guid Categoria = Guid.Parse("00000000-0000-7000-8000-000000802201");
    private static readonly Guid Lista = Guid.Parse("00000000-0000-7000-8000-000000802202");
    private static readonly Guid UnidadA = Guid.Parse("00000000-0000-7000-8000-000000802203");
    private static readonly Guid UnidadOtra = Guid.Parse("00000000-0000-7000-8000-000000802204");

    private sealed record Cuenta(Guid UsuarioId, byte[] Secreto);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static string Bin(Guid? g) => g is null ? "NULL" : $"UUID_TO_BIN('{g}')";

    private static string Adoptar(Guid id) => $"/cat/altas-urgentes/{id}/adoptar";

    private static string Unir(Guid id) => $"/cat/altas-urgentes/{id}/unir";

    private static string AltaSql(Guid id, Guid empresa, Guid sucursal, string codigo, string creado) =>
        "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, categoria_id, unidad_medida_id, maneja_existencias, costo_referencia, estado, revision_estado, alta_sucursal_id, creado_en) "
        + $"VALUES ({Bin(id)}, {Bin(empresa)}, 'producto', '{codigo}', 'Pieza {codigo}', {(empresa == EmpresaA ? Bin(Categoria) : "NULL")}, {Bin(empresa == EmpresaA ? UnidadA : UnidadOtra)}, 1, 2417.63, "
        + $"'activo', 'por_revisar', {Bin(sucursal)}, '{creado}')";

    /// <summary>
    /// Central con la organización del escenario. En la empresa A: una pieza normal activa <c>FIL-100</c>; tres altas por revisar en S1 (una con precio 231.47 para adoptar, una para unir y
    /// otra más). En la otra empresa, una sucursal S3 con un alta por revisar y una pieza normal activa.
    /// </summary>
    private async Task<EscenarioCentral> MundoAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var sentencias = new List<string>
        {
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(S3)}, {Bin(OtraEmpresa)}, 'S3', 'Sucursal Tres', UTC_TIMESTAMP(3))",
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES ({Bin(UnidadA)}, {Bin(EmpresaA)}, 'PZA', 'Pieza', UTC_TIMESTAMP(3))",
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES ({Bin(UnidadOtra)}, {Bin(OtraEmpresa)}, 'PZA', 'Pieza', UTC_TIMESTAMP(3))",
            $"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, creado_en) VALUES ({Bin(Categoria)}, {Bin(EmpresaA)}, 'FILTROS', 'Filtros ficticios', UTC_TIMESTAMP(3))",
            "INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, creado_en) "
            + $"VALUES ({Bin(Lista)}, {Bin(EmpresaA)}, 'MOSTRADOR', 'Mostrador', UUID_TO_BIN('00000000-0000-7000-8000-000000d10001'), UTC_TIMESTAMP(3))",
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, categoria_id, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"VALUES ({Bin(Existente)}, {Bin(EmpresaA)}, 'producto', 'FIL-100', 'Pieza FIL-100', {Bin(Categoria)}, {Bin(UnidadA)}, 1, 'activo', UTC_TIMESTAMP(3))",
            AltaSql(AltaParaAdoptar, EmpresaA, S1, "AMO-300", "2026-12-01 10:01:00.000"),
            AltaSql(AltaParaUnir, EmpresaA, S1, "UNI-500", "2026-12-01 10:02:00.000"),
            AltaSql(OtraAltaPorRevisar, EmpresaA, S1, "REV-600", "2026-12-01 10:03:00.000"),
            AltaSql(AltaDeOtraEmpresa, OtraEmpresa, S3, "OTR-700", "2026-12-01 10:04:00.000"),
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"VALUES ({Bin(PiezaDeOtraEmpresa)}, {Bin(OtraEmpresa)}, 'producto', 'FIL-800', 'Pieza de la otra empresa', {Bin(UnidadOtra)}, 1, 'activo', UTC_TIMESTAMP(3))",
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, motivo, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), {Bin(EmpresaA)}, {Bin(AltaParaAdoptar)}, {Bin(Lista)}, 231.47, '2020-01-01 00:00:00.000', 'Llegó de proveedor ficticio', UTC_TIMESTAMP(3))",
        };
        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return c;
    }

    private static async Task<NavegadorDePortal> EntrarAsync(EscenarioCentral c, string correo, byte[] secreto, bool conFactor = true)
    {
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        if (conFactor)
        {
            var codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora));
            Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo })).Estado);
        }

        return n;
    }

    /// <summary>Cuenta de la organización A; sin <paramref name="administra"/>, solo ve lo de sus roles.</summary>
    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, string correo, bool administra)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        if (!administra)
        {
            _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        }

        return new Cuenta(Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!), Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!));
    }

    private static async Task AsignarAsync(EscenarioCentral c, Guid usuario, Guid empresa, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(empresa)}, 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        Assert.Equal((long)permisos.Length, await c.EscalarAsync($"SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = {Bin(rol)}"));
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, 'empresa', {Bin(empresa)}, UTC_TIMESTAMP(3))");
    }

    /// <summary>Una persona con un rol de toda la empresa A con los permisos dados.</summary>
    private static async Task<NavegadorDePortal> DeEmpresaAsync(EscenarioCentral c, string correo, params string[] permisos)
    {
        var cuenta = await CuentaAsync(c, correo, administra: false);
        await AsignarAsync(c, cuenta.UsuarioId, EmpresaA, permisos);
        return await EntrarAsync(c, correo, cuenta.Secreto);
    }

    private static async Task<long> BitacoraAsync(EscenarioCentral c, string accion) =>
        Convert.ToInt64(await c.EscalarAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'cat_concepto' AND accion = '{accion}'"), System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<long> SinResolverAsync(EscenarioCentral c, params Guid[] ids) =>
        Convert.ToInt64(
            await c.EscalarAsync($"SELECT COUNT(*) FROM cat_concepto WHERE revision_estado = 'por_revisar' AND id IN ({string.Join(", ", ids.Select(i => Bin(i)))})"),
            System.Globalization.CultureInfo.InvariantCulture);

    [Fact(Timeout = 300_000)]
    public async Task IT802_1_adoptar_por_el_portal_corrige_nombre_y_precio_y_queda_adoptado_con_bitacora()
    {
        await using var c = await MundoAsync();
        var cuenta = await CuentaAsync(c, "duena.802@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.802@ficticia.invalid", cuenta.Secreto);

        var r = await n.EnviarAsync("POST", Adoptar(AltaParaAdoptar), new { nombre = "Nombre corregido ficticio", precio = new { listaPrecioId = Lista, importe = 260.10m }, nota = "Corregida en la oficina" });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Cuerpo.ToString());
        Assert.Equal(("adoptado", "Nombre corregido ficticio", "AMO-300"), (r.Cuerpo.GetProperty("revisionEstado").GetString(), r.Cuerpo.GetProperty("nombre").GetString(), r.Cuerpo.GetProperty("codigo").GetString()));

        // Un precio nuevo abierto y el anterior cerrado, no editado; revisado por quien tenía la sesión; una sola bitácora; las demás altas siguen igual.
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM cat_precio WHERE concepto_id = {Bin(AltaParaAdoptar)} AND abierto = 1 AND importe = 260.10"));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM cat_precio WHERE concepto_id = {Bin(AltaParaAdoptar)} AND vigente_hasta IS NOT NULL AND importe = 231.47"));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM cat_concepto WHERE id = {Bin(AltaParaAdoptar)} AND revision_estado = 'adoptado' AND revisado_por = {Bin(cuenta.UsuarioId)} AND revisado_en IS NOT NULL"));
        Assert.Equal(1L, await BitacoraAsync(c, "adoptar"));
        Assert.Equal(3L, await SinResolverAsync(c, AltaParaUnir, OtraAltaPorRevisar, AltaDeOtraEmpresa));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT802_2_unir_por_el_portal_deja_sustituido_con_su_sustituto_y_no_toca_ventas()
    {
        await using var c = await MundoAsync();
        var cuenta = await CuentaAsync(c, "duena.802@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.802@ficticia.invalid", cuenta.Secreto);
        var ventas = await c.EscalarAsync("SELECT COUNT(*) FROM ven_documento_linea");
        var existencia = await c.EscalarAsync("SELECT COUNT(*) FROM inv_movimiento");

        var r = await n.EnviarAsync("POST", Unir(AltaParaUnir), new { sustitutoId = Existente, nota = "Es la misma pieza" });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Cuerpo.ToString());
        Assert.Equal(("sustituido", "unido", Existente.ToString()), (r.Cuerpo.GetProperty("estado").GetString(), r.Cuerpo.GetProperty("revisionEstado").GetString(), r.Cuerpo.GetProperty("sustitutoId").GetString()));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM cat_concepto WHERE id = {Bin(AltaParaUnir)} AND estado = 'sustituido' AND sustituto_id = {Bin(Existente)} AND revisado_por = {Bin(cuenta.UsuarioId)}"));
        Assert.Equal(1L, await BitacoraAsync(c, "unir"));
        Assert.Equal(ventas, await c.EscalarAsync("SELECT COUNT(*) FROM ven_documento_linea"));
        Assert.Equal(existencia, await c.EscalarAsync("SELECT COUNT(*) FROM inv_movimiento"));
        Assert.Equal(0L, await c.EscalarAsync($"SELECT COUNT(*) FROM cat_concepto WHERE id = {Bin(Existente)} AND version <> 1"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT802_3_alta_de_otra_organizacion_responde_404_en_adoptar_y_en_unir()
    {
        await using var c = await MundoAsync();

        // PS-54: con un rol de la empresa A, lo de la otra empresa o lo inexistente no existe para la sesión, y la empresa del cuerpo no cuenta.
        var deA = await DeEmpresaAsync(c, "revisor.802@ficticia.invalid", "syn.revision.resolver");
        foreach (var ajena in new[] { AltaDeOtraEmpresa, Guid.CreateVersion7() })
        {
            var adoptar = await deA.EnviarAsync("POST", Adoptar(ajena), new { nombre = "No debe quedar", empresaId = OtraEmpresa });
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (adoptar.Estado, Codigo(adoptar)));
            var unir = await deA.EnviarAsync("POST", Unir(ajena), new { sustitutoId = PiezaDeOtraEmpresa, nota = "No debe quedar", empresaId = OtraEmpresa });
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (unir.Estado, Codigo(unir)));
        }

        // Un sustituto de otra empresa no se encuentra: 422 con el código de la regla; el alta propia no cambia.
        var sustitutoAjeno = await deA.EnviarAsync("POST", Unir(AltaParaUnir), new { sustitutoId = PiezaDeOtraEmpresa, nota = "Es la misma pieza" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "cat.concepto.sustituto_no_valido"), (sustitutoAjeno.Estado, Codigo(sustitutoAjeno)));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'cat_concepto'"));
        Assert.Equal(4L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_concepto WHERE revision_estado = 'por_revisar'"));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_concepto WHERE nombre = 'No debe quedar'"));

        // Quien administra toda la organización sí ve la otra empresa: la resuelve en la empresa del alta, no en otra (la empresa sale del alta, nunca del cuerpo).
        var cuenta = await CuentaAsync(c, "duena.802@ficticia.invalid", administra: true);
        var duena = await EntrarAsync(c, "duena.802@ficticia.invalid", cuenta.Secreto);
        var propia = await duena.EnviarAsync("POST", Adoptar(AltaDeOtraEmpresa), new { nombre = "Corregida de la otra empresa", empresaId = EmpresaA });
        Assert.True(propia.Estado == HttpStatusCode.OK, propia.Cuerpo.ToString());
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM cat_concepto WHERE id = {Bin(AltaDeOtraEmpresa)} AND empresa_id = {Bin(OtraEmpresa)} AND revision_estado = 'adoptado' AND nombre = 'Corregida de la otra empresa'"));
        Assert.Equal(3L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_concepto WHERE revision_estado = 'por_revisar'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT802_4_visible_sin_syn_revision_resolver_responde_403_y_no_cambia_nada()
    {
        await using var c = await MundoAsync();
        var sinPermiso = await DeEmpresaAsync(c, "costos.802@ficticia.invalid", "cat.costo.consultar");

        var adoptar = await sinPermiso.EnviarAsync("POST", Adoptar(AltaParaAdoptar), new { nombre = "No debe quedar" });
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (adoptar.Estado, Codigo(adoptar)));
        var unir = await sinPermiso.EnviarAsync("POST", Unir(AltaParaUnir), new { sustitutoId = Existente, nota = "No debe quedar" });
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (unir.Estado, Codigo(unir)));

        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'cat_concepto'"));
        Assert.Equal(4L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_concepto WHERE revision_estado = 'por_revisar'"));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_concepto WHERE nombre = 'No debe quedar' OR estado = 'sustituido'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT802_5_adoptar_dos_veces_la_segunda_es_409_transicion_invalida_sin_segunda_bitacora()
    {
        await using var c = await MundoAsync();
        var cuenta = await CuentaAsync(c, "duena.802@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.802@ficticia.invalid", cuenta.Secreto);
        var cuerpo = new { nombre = "Nombre corregido ficticio", precio = new { listaPrecioId = Lista, importe = 260.10m } };

        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", Adoptar(AltaParaAdoptar), cuerpo)).Estado);
        var repetida = await n.EnviarAsync("POST", Adoptar(AltaParaAdoptar), cuerpo);
        Assert.Equal((HttpStatusCode.Conflict, "cat.concepto.transicion_invalida"), (repetida.Estado, Codigo(repetida)));

        // Tampoco se une ni se adopta distinto lo ya resuelto; nada se duplica.
        var unir = await n.EnviarAsync("POST", Unir(AltaParaAdoptar), new { sustitutoId = Existente, nota = "Tarde" });
        Assert.Equal((HttpStatusCode.Conflict, "cat.concepto.transicion_invalida"), (unir.Estado, Codigo(unir)));
        Assert.Equal(1L, await BitacoraAsync(c, "adoptar"));
        Assert.Equal(0L, await BitacoraAsync(c, "unir"));
        Assert.Equal(1L, await c.EscalarAsync($"SELECT COUNT(*) FROM cat_precio WHERE concepto_id = {Bin(AltaParaAdoptar)} AND abierto = 1"));
        Assert.Equal(2L, await c.EscalarAsync($"SELECT COUNT(*) FROM cat_precio WHERE concepto_id = {Bin(AltaParaAdoptar)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT802_6_unir_a_otra_alta_por_revisar_es_422_sustituto_no_valido()
    {
        await using var c = await MundoAsync();
        var cuenta = await CuentaAsync(c, "duena.802@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.802@ficticia.invalid", cuenta.Secreto);

        // D3: la cadena A → B con B sin revisar no se forma.
        var cadena = await n.EnviarAsync("POST", Unir(AltaParaUnir), new { sustitutoId = OtraAltaPorRevisar, nota = "Es la misma pieza" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "cat.concepto.sustituto_no_valido"), (cadena.Estado, Codigo(cadena)));
        Assert.Equal(1L, await SinResolverAsync(c, AltaParaUnir));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'cat_concepto'"));

        // Una pieza normal y activa sí sirve de sustituto.
        var buena = await n.EnviarAsync("POST", Unir(AltaParaUnir), new { sustitutoId = Existente, nota = "Es la misma pieza" });
        Assert.Equal(HttpStatusCode.OK, buena.Estado);
        Assert.Equal(1L, await BitacoraAsync(c, "unir"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT802_7_sin_sesion_completa_del_portal_responde_401_o_403_segundo_factor()
    {
        await using var c = await MundoAsync();
        var cuenta = await CuentaAsync(c, "duena.802@ficticia.invalid", administra: true);
        var aMedias = await EntrarAsync(c, "duena.802@ficticia.invalid", cuenta.Secreto, conFactor: false);

        foreach (var (ruta, cuerpo) in new (string, object)[] { (Adoptar(AltaParaAdoptar), new { nombre = "No debe quedar" }), (Unir(AltaParaUnir), new { sustitutoId = Existente, nota = "No debe quedar" }) })
        {
            var r = await aMedias.EnviarAsync("POST", ruta, cuerpo);
            Assert.Equal((HttpStatusCode.Forbidden, "portal.segundo_factor.requerido"), (r.Estado, Codigo(r)));
            Assert.Equal(HttpStatusCode.Unauthorized, (await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", ruta, cuerpo)).Estado);
        }

        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'cat_concepto'"));
        Assert.Equal(4L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_concepto WHERE revision_estado = 'por_revisar'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT802_8_cuerpo_de_mas_de_8_KB_se_rechaza()
    {
        await using var c = await MundoAsync();

        // El servidor de pruebas no aplica el tope (como IT-712 e IT-737): el 413 real lo da Kestrel. Se lee el metadato de las dos rutas, con literal propio.
        var endpoints = c.Servicios.GetServices<EndpointDataSource>().SelectMany(f => f.Endpoints).OfType<RouteEndpoint>().ToList();
        foreach (var sufijo in new[] { "/cat/altas-urgentes/{id:guid}/adoptar", "/cat/altas-urgentes/{id:guid}/unir" })
        {
            var ruta = Assert.Single(endpoints, e => e.RoutePattern.RawText?.EndsWith(sufijo, StringComparison.Ordinal) == true && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("POST"));
            Assert.Equal(8192L, Assert.Single(ruta.Metadata.GetOrderedMetadata<IRequestSizeLimitMetadata>()).MaxRequestBodySize);
        }

        // Punto alcanzado: las rutas están montadas y atienden dentro del tope.
        var cuenta = await CuentaAsync(c, "duena.802@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.802@ficticia.invalid", cuenta.Secreto);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", Adoptar(AltaParaAdoptar), new { nombre = "Nombre corregido ficticio" })).Estado);
    }
}
