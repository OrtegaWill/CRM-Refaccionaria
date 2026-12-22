using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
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
/// IT-687 (SPEC-SYN-003 §6 fila «Altas urgentes» y §7.3; SPEC-CAT-003 §6 paso 2): la bandeja de altas urgentes del portal, solo lectura. Solo las
/// <c>por_revisar</c> de las sucursales del alcance con <c>syn.revision.resolver</c>; <c>empresaId</c> y <c>sucursalId</c> filtran y no amplían; el costo,
/// solo con <c>cat.costo.consultar</c>. Las cinco mutaciones de la ficha (la de la organización, también en CP-SYN-80). Literales propios (L4); datos ficticios.
/// </summary>
public sealed class AltasUrgentesEnElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Costo = "2417.63";
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid OtraEmpresaA = EscenarioDeSesion.OtraEmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid S3 = Guid.Parse("00000000-0000-7000-8000-000000687003");
    private static readonly Guid Existente = Guid.Parse("00000000-0000-7000-8000-000000687101");
    private static readonly Guid Repetida = Guid.Parse("00000000-0000-7000-8000-000000687102");
    private static readonly Guid PorBarras = Guid.Parse("00000000-0000-7000-8000-000000687103");
    private static readonly Guid Limpia = Guid.Parse("00000000-0000-7000-8000-000000687104");
    private static readonly Guid Adoptada = Guid.Parse("00000000-0000-7000-8000-000000687105");
    private static readonly Guid Unida = Guid.Parse("00000000-0000-7000-8000-000000687106");
    private static readonly Guid DeOtraEmpresa = Guid.Parse("00000000-0000-7000-8000-000000687107");
    private static readonly Guid Categoria = Guid.Parse("00000000-0000-7000-8000-000000687201");
    private static readonly Guid Lista = Guid.Parse("00000000-0000-7000-8000-000000687202");
    private static readonly Guid UnidadA = Guid.Parse("00000000-0000-7000-8000-000000687203");
    private static readonly Guid UnidadOtra = Guid.Parse("00000000-0000-7000-8000-000000687204");

    private sealed record Cuenta(Guid UsuarioId, byte[] Secreto);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static List<string> Ids(JsonElement cuerpo) => [.. cuerpo.GetProperty("datos").EnumerateArray().Select(e => e.GetProperty("id").GetString()!)];

    private static JsonElement Dato(JsonElement cuerpo, Guid id) => cuerpo.GetProperty("datos").EnumerateArray().Single(e => e.GetProperty("id").GetString() == id.ToString());

    /// <summary>
    /// Central con la organización del escenario y, en la empresa A: una pieza normal <c>FIL-100</c> con el código de barras 7501; tres altas por revisar
    /// (código repetido en S1, código de barras repetido en S2, sin choque en S1); una adoptada y una unida. En la otra empresa, una sucursal S3 con un alta.
    /// </summary>
    private async Task<EscenarioCentral> MundoAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var sentencias = new List<string>
        {
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{S3}'), UUID_TO_BIN('{OtraEmpresaA}'), 'S3', 'Sucursal Tres', UTC_TIMESTAMP(3))",
        };
        foreach (var empresa in new[] { EmpresaA, OtraEmpresaA })
        {
            var unidad = empresa == EmpresaA ? UnidadA : UnidadOtra;
            sentencias.Add($"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN('{unidad:D}'), UUID_TO_BIN('{empresa}'), 'PZA', 'Pieza', UTC_TIMESTAMP(3))");
        }

        sentencias.Add($"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN('{Categoria}'), UUID_TO_BIN('{EmpresaA}'), 'FILTROS', 'Filtros ficticios', UTC_TIMESTAMP(3))");
        sentencias.Add(
            "INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, creado_en) "
            + $"VALUES (UUID_TO_BIN('{Lista}'), UUID_TO_BIN('{EmpresaA}'), 'MOSTRADOR', 'Mostrador', UUID_TO_BIN('00000000-0000-7000-8000-000000d10001'), UTC_TIMESTAMP(3))");

        // (id, empresa, sucursal, código, revisión, motivo, estado, sustituto, minuto de alta)
        var conceptos = new (Guid Id, Guid Empresa, Guid? Sucursal, string Codigo, string? Revision, string? Motivo, string Estado, Guid? Sustituto, int Minuto)[]
        {
            (Existente, EmpresaA, null, "FIL-100", null, null, "activo", null, 0),
            (Repetida, EmpresaA, S1, "FIL-100", "por_revisar", "codigo_repetido", "activo", null, 1),
            (Limpia, EmpresaA, S1, "AMO-300", "por_revisar", null, "activo", null, 2),
            (PorBarras, EmpresaA, S2, "BAL-200", "por_revisar", null, "activo", null, 3),
            (Adoptada, EmpresaA, S1, "ADO-400", "adoptado", null, "activo", null, 4),
            (Unida, EmpresaA, S1, "UNI-500", "unido", null, "sustituido", Existente, 5),
            (DeOtraEmpresa, OtraEmpresaA, S3, "OTR-600", "por_revisar", null, "activo", null, 6),
        };
        foreach (var k in conceptos)
        {
            var unidad = k.Empresa == EmpresaA ? UnidadA : UnidadOtra;
            string Bin(Guid? g) => g is null ? "NULL" : $"UUID_TO_BIN('{g}')";
            string Txt(string? t) => t is null ? "NULL" : $"'{t}'";
            sentencias.Add(
                "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, categoria_id, unidad_medida_id, maneja_existencias, costo_referencia, estado, sustituto_id, "
                + "revision_estado, revision_motivo, alta_sucursal_id, creado_en) "
                + $"VALUES ({Bin(k.Id)}, {Bin(k.Empresa)}, 'producto', '{k.Codigo}', 'Pieza {k.Codigo}', {(k.Empresa == EmpresaA ? Bin(Categoria) : "NULL")}, {Bin(unidad)}, 1, {Costo}, "
                + $"'{k.Estado}', {Bin(k.Sustituto)}, {Txt(k.Revision)}, {Txt(k.Motivo)}, {Bin(k.Sucursal)}, '2026-12-01 10:0{k.Minuto}:00.000')");
        }

        sentencias.Add(
            $"INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EmpresaA}'), UUID_TO_BIN('{Existente}'), '7501', 'barras', UTC_TIMESTAMP(3))");
        sentencias.Add(
            "INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en, revision_motivo) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EmpresaA}'), UUID_TO_BIN('{PorBarras}'), '7501', 'barras', UTC_TIMESTAMP(3), 'codigo_repetido')");
        sentencias.Add(
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, motivo, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EmpresaA}'), UUID_TO_BIN('{Repetida}'), UUID_TO_BIN('{Lista}'), 231.47, '2026-12-01 10:01:00.000', 'Llegó de proveedor ficticio', UTC_TIMESTAMP(3))");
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

    private static async Task AsignarAsync(EscenarioCentral c, Guid usuario, string tipo, Guid alcance, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{EmpresaA}'), 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        Assert.Equal((long)permisos.Length, await c.EscalarAsync($"SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = UUID_TO_BIN('{rol}')"));
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), UUID_TO_BIN('{rol}'), '{tipo}', UUID_TO_BIN('{alcance}'), UTC_TIMESTAMP(3))");
    }

    /// <summary>Una persona con un rol de toda la empresa A con los permisos dados.</summary>
    private static async Task<NavegadorDePortal> DeEmpresaAsync(EscenarioCentral c, string correo, params string[] permisos)
    {
        var cuenta = await CuentaAsync(c, correo, administra: false);
        await AsignarAsync(c, cuenta.UsuarioId, "empresa", EmpresaA, permisos);
        return await EntrarAsync(c, correo, cuenta.Secreto);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT687_la_bandeja_lista_solo_las_por_revisar_del_alcance_con_precio_nota_motivo_y_choque()
    {
        await using var c = await MundoAsync();
        var cuenta = await CuentaAsync(c, "duena.687@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.687@ficticia.invalid", cuenta.Secreto);

        // Mutación 4: ni la normal, ni la adoptada, ni la unida; en orden de alta.
        var lista = await n.EnviarAsync("GET", "/cat/altas-urgentes");
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Cuerpo.ToString());
        Assert.Equal(new[] { Repetida, Limpia, PorBarras, DeOtraEmpresa }.Select(g => g.ToString()), Ids(lista.Cuerpo));
        Assert.Equal(4, lista.Cuerpo.GetProperty("total").GetInt32());

        var repetida = Dato(lista.Cuerpo, Repetida);
        Assert.Equal(EmpresaA.ToString(), repetida.GetProperty("empresaId").GetString());
        Assert.Equal(S1.ToString(), repetida.GetProperty("sucursalId").GetString());
        Assert.Equal("FIL-100", repetida.GetProperty("codigo").GetString());
        Assert.Equal("Pieza FIL-100", repetida.GetProperty("nombre").GetString());
        Assert.Equal("Filtros ficticios", repetida.GetProperty("categoriaNombre").GetString());
        Assert.Equal(231.47m, repetida.GetProperty("precio").GetProperty("importe").GetDecimal());
        Assert.Equal(Lista.ToString(), repetida.GetProperty("precio").GetProperty("listaPrecioId").GetString());
        Assert.Equal("Llegó de proveedor ficticio", repetida.GetProperty("nota").GetString());
        Assert.Equal("codigo_repetido", repetida.GetProperty("revisionMotivo").GetString());
        Assert.Equal("por_revisar", repetida.GetProperty("revisionEstado").GetString());
        var choque = Assert.Single(repetida.GetProperty("chocaCon").EnumerateArray());
        Assert.Equal(Existente.ToString(), choque.GetProperty("conceptoId").GetString());
        Assert.Equal("codigo", choque.GetProperty("por").GetString());
        Assert.Equal(2417.63m, repetida.GetProperty("costoReferencia").GetDecimal());

        var barras = Dato(lista.Cuerpo, PorBarras);
        Assert.Equal("codigo_repetido", barras.GetProperty("revisionMotivo").GetString());
        var porBarras = Assert.Single(barras.GetProperty("chocaCon").EnumerateArray());
        Assert.Equal(("codigoBarras", "7501", Existente.ToString()), (porBarras.GetProperty("por").GetString(), porBarras.GetProperty("valor").GetString(), porBarras.GetProperty("conceptoId").GetString()));
        var limpia = Dato(lista.Cuerpo, Limpia);
        Assert.Equal(JsonValueKind.Null, limpia.GetProperty("revisionMotivo").ValueKind);
        Assert.Equal(JsonValueKind.Null, limpia.GetProperty("precio").ValueKind);
        Assert.Empty(limpia.GetProperty("chocaCon").EnumerateArray());

        // Filtros y página.
        Assert.Equal(new[] { Repetida, PorBarras }.Select(g => g.ToString()), Ids((await n.EnviarAsync("GET", "/cat/altas-urgentes?motivo=codigo_repetido")).Cuerpo));
        Assert.Equal("core.datos_invalidos", Codigo(await n.EnviarAsync("GET", "/cat/altas-urgentes?motivo=otro")));
        Assert.Equal([PorBarras.ToString()], Ids((await n.EnviarAsync("GET", $"/cat/altas-urgentes?sucursalId={S2}")).Cuerpo));
        Assert.Equal([DeOtraEmpresa.ToString()], Ids((await n.EnviarAsync("GET", $"/cat/altas-urgentes?empresaId={OtraEmpresaA}")).Cuerpo));
        var pagina = await n.EnviarAsync("GET", "/cat/altas-urgentes?pagina=2&tamano=1");
        Assert.Equal([Limpia.ToString()], Ids(pagina.Cuerpo));
        Assert.Equal(4, pagina.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await n.EnviarAsync("GET", "/cat/altas-urgentes?sucursalId=no-es-guid")).Estado);

        // Una: la propia, también ya adoptada; la que no es alta urgente no existe para la bandeja.
        var una = await n.EnviarAsync("GET", $"/cat/altas-urgentes/{Repetida}");
        Assert.Equal(HttpStatusCode.OK, una.Estado);
        Assert.Equal(Existente.ToString(), una.Cuerpo.GetProperty("chocaCon")[0].GetProperty("conceptoId").GetString());
        Assert.Equal("adoptado", (await n.EnviarAsync("GET", $"/cat/altas-urgentes/{Adoptada}")).Cuerpo.GetProperty("revisionEstado").GetString());
        Assert.Equal("core.no_existe", Codigo(await n.EnviarAsync("GET", $"/cat/altas-urgentes/{Existente}")));
        Assert.Equal("core.no_existe", Codigo(await n.EnviarAsync("GET", $"/cat/altas-urgentes/{Guid.CreateVersion7()}")));

        // Solo lectura: nada cambió.
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'cat_concepto'"));
        Assert.Equal(0L, await c.EscalarAsync("SELECT COUNT(*) FROM cat_concepto WHERE version <> 1"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT687_rol_de_empresa_sin_permiso_de_costo_no_lo_ve_y_los_filtros_no_amplian_el_alcance()
    {
        await using var c = await MundoAsync();
        var n = await DeEmpresaAsync(c, "revisor.687@ficticia.invalid", "syn.revision.resolver");

        // Mutación 2: la otra empresa de la organización no es suya, aunque se pida por empresaId, sucursalId o identificador.
        var lista = await n.EnviarAsync("GET", "/cat/altas-urgentes");
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.Equal(new[] { Repetida, Limpia, PorBarras }.Select(g => g.ToString()), Ids(lista.Cuerpo));
        Assert.Equal("core.no_existe", Codigo(await n.EnviarAsync("GET", $"/cat/altas-urgentes?empresaId={OtraEmpresaA}")));
        Assert.Equal("core.no_existe", Codigo(await n.EnviarAsync("GET", $"/cat/altas-urgentes?sucursalId={S3}")));
        Assert.Equal("core.no_existe", Codigo(await n.EnviarAsync("GET", $"/cat/altas-urgentes?empresaId={EmpresaA}&sucursalId={S3}")));
        Assert.Equal("core.no_existe", Codigo(await n.EnviarAsync("GET", $"/cat/altas-urgentes/{DeOtraEmpresa}")));
        Assert.Equal(3, Ids((await n.EnviarAsync("GET", $"/cat/altas-urgentes?empresaId={EmpresaA}")).Cuerpo).Count);

        // Mutación 3: sin cat.costo.consultar el costo no sale, ni en la lista ni en una.
        Assert.DoesNotContain(Costo, lista.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.False(Dato(lista.Cuerpo, Repetida).TryGetProperty("costoReferencia", out _));
        var una = await n.EnviarAsync("GET", $"/cat/altas-urgentes/{Repetida}");
        Assert.Equal(HttpStatusCode.OK, una.Estado);
        Assert.DoesNotContain(Costo, una.Cuerpo.ToString(), StringComparison.Ordinal);

        // Con el permiso de costo, sí.
        var conCosto = await DeEmpresaAsync(c, "costos.687@ficticia.invalid", "syn.revision.resolver", "cat.costo.consultar");
        Assert.Equal(2417.63m, Dato((await conCosto.EnviarAsync("GET", "/cat/altas-urgentes")).Cuerpo, Repetida).GetProperty("costoReferencia").GetDecimal());
        Assert.Equal(2417.63m, (await conCosto.EnviarAsync("GET", $"/cat/altas-urgentes/{Repetida}")).Cuerpo.GetProperty("costoReferencia").GetDecimal());
    }

    [Fact(Timeout = 300_000)]
    public async Task IT687_sin_el_permiso_o_sin_la_sesion_completa_no_responde()
    {
        await using var c = await MundoAsync();

        // Mutación 5 (permiso): visible sin syn.revision.resolver, 403; lo de fuera, 404.
        var sinPermiso = await DeEmpresaAsync(c, "costos.687@ficticia.invalid", "cat.costo.consultar");
        var lista = await sinPermiso.EnviarAsync("GET", "/cat/altas-urgentes");
        Assert.Equal(HttpStatusCode.Forbidden, lista.Estado);
        Assert.Equal("core.permiso.denegado", Codigo(lista));
        Assert.Equal("core.permiso.denegado", Codigo(await sinPermiso.EnviarAsync("GET", $"/cat/altas-urgentes/{Repetida}")));
        Assert.Equal("core.no_existe", Codigo(await sinPermiso.EnviarAsync("GET", $"/cat/altas-urgentes/{DeOtraEmpresa}")));

        // D2: el permiso exige alcance de empresa; un rol de la sucursal S1 la ve, pero no la revisa, y la S2 no existe para él.
        var gerente = await CuentaAsync(c, "gerente.687@ficticia.invalid", administra: false);
        await AsignarAsync(c, gerente.UsuarioId, "sucursal", S1, "syn.revision.resolver", "cat.costo.consultar");
        var g = await EntrarAsync(c, "gerente.687@ficticia.invalid", gerente.Secreto);
        Assert.Equal("core.permiso.denegado", Codigo(await g.EnviarAsync("GET", "/cat/altas-urgentes")));
        Assert.Equal("core.permiso.denegado", Codigo(await g.EnviarAsync("GET", $"/cat/altas-urgentes/{Repetida}")));
        Assert.Equal("core.no_existe", Codigo(await g.EnviarAsync("GET", $"/cat/altas-urgentes/{PorBarras}")));
        Assert.Equal("core.no_existe", Codigo(await g.EnviarAsync("GET", $"/cat/altas-urgentes?sucursalId={S2}")));

        // Mutación 5 (sesión): con la sola contraseña, ni la lista ni una (sin datos en el cuerpo).
        var duena = await CuentaAsync(c, "duena.687@ficticia.invalid", administra: true);
        var aMedias = await EntrarAsync(c, "duena.687@ficticia.invalid", duena.Secreto, conFactor: false);
        foreach (var ruta in new[] { "/cat/altas-urgentes", $"/cat/altas-urgentes/{Repetida}" })
        {
            var r = await aMedias.EnviarAsync("GET", ruta);
            Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
            Assert.Equal("portal.segundo_factor.requerido", Codigo(r));
            Assert.DoesNotContain("FIL-100", r.Cuerpo.ToString(), StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await new NavegadorDePortal(Servidor(c)).EnviarAsync("GET", "/cat/altas-urgentes")).Estado);
    }

    private static readonly Guid Lista2 = Guid.Parse("00000000-0000-7000-8000-000000766202");
    private static readonly Guid DosPrecios = Guid.Parse("00000000-0000-7000-8000-000000766101");
    private static readonly Guid RepetidaCompleta = Guid.Parse("00000000-0000-7000-8000-000000766102");
    private static readonly Guid NormalDeB = Guid.Parse("00000000-0000-7000-8000-000000766103");
    private static readonly Guid RepetidaDeB = Guid.Parse("00000000-0000-7000-8000-000000766104");
    private static readonly Guid AltaDeBConSucursalDeA = Guid.Parse("00000000-0000-7000-8000-000000766105");

    private static string Bin(Guid? g) => g is null ? "NULL" : $"UUID_TO_BIN('{g}')";

    private static string AltaSql(Guid id, Guid empresa, Guid sucursal, string codigo, string? motivo, string creado) =>
        "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, costo_referencia, estado, revision_estado, revision_motivo, alta_sucursal_id, creado_en) "
        + $"VALUES ({Bin(id)}, {Bin(empresa)}, 'producto', '{codigo}', 'Pieza {codigo}', {Bin(empresa == EmpresaA ? UnidadA : UnidadOtra)}, 1, {Costo}, 'activo', 'por_revisar', "
        + $"{(motivo is null ? "NULL" : $"'{motivo}'")}, {Bin(sucursal)}, '{creado}')";

    private static string PrecioSql(Guid empresa, Guid concepto, Guid lista, string importe, string desde, string? nota) =>
        "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, motivo, creado_en) "
        + $"VALUES (UUID_TO_BIN(UUID()), {Bin(empresa)}, {Bin(concepto)}, {Bin(lista)}, {importe}, '{desde}', {(nota is null ? "NULL" : $"'{nota}'")}, UTC_TIMESTAMP(3))";

    private static string BarrasSql(Guid empresa, Guid concepto, string valor, bool marca) =>
        "INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en, revision_motivo) "
        + $"VALUES (UUID_TO_BIN(UUID()), {Bin(empresa)}, {Bin(concepto)}, '{valor}', 'barras', UTC_TIMESTAMP(3), {(marca ? "'codigo_repetido'" : "NULL")})";

    /// <summary>
    /// El mundo de IT-687 más lo de IT-766: una segunda lista; un alta con dos precios abiertos en listas distintas; un alta con choque por código y por código de
    /// barras; en la otra empresa, una pieza normal con el mismo código y el mismo código de barras y un alta repetida suya; un alta de la otra empresa con la
    /// sucursal S1 de A como <c>alta_sucursal_id</c> (identificador repetido a propósito); y un precio de B sobre una pieza de A (dato torcido que un filtro sin empresa deja pasar).
    /// </summary>
    private async Task<EscenarioCentral> MundoDeLoteAsync()
    {
        var c = await MundoAsync();
        var sentencias = new List<string>
        {
            "INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, creado_en) "
            + $"VALUES ({Bin(Lista2)}, {Bin(EmpresaA)}, 'MAYOREO', 'Mayoreo', UUID_TO_BIN('00000000-0000-7000-8000-000000d10001'), UTC_TIMESTAMP(3))",
            AltaSql(DosPrecios, EmpresaA, S1, "DOS-700", null, "2026-12-01 10:10:00.000"),
            PrecioSql(EmpresaA, DosPrecios, Lista, "54.13", "2026-12-01 10:12:00.000", "Posterior ficticio"),
            PrecioSql(EmpresaA, DosPrecios, Lista2, "88.77", "2026-12-01 10:11:00.000", "Primero ficticio"),
            AltaSql(RepetidaCompleta, EmpresaA, S1, "FIL-100", "codigo_repetido", "2026-12-01 10:13:00.000"),
            BarrasSql(EmpresaA, RepetidaCompleta, "7501", true),
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"VALUES ({Bin(NormalDeB)}, {Bin(OtraEmpresaA)}, 'producto', 'FIL-100', 'Pieza de la otra empresa', {Bin(UnidadOtra)}, 1, 'activo', UTC_TIMESTAMP(3))",
            BarrasSql(OtraEmpresaA, NormalDeB, "7501", false),
            AltaSql(RepetidaDeB, OtraEmpresaA, S3, "FIL-100", "codigo_repetido", "2026-12-01 10:14:00.000"),
            BarrasSql(OtraEmpresaA, RepetidaDeB, "7501", true),
            AltaSql(AltaDeBConSucursalDeA, OtraEmpresaA, S1, "BRA-900", null, "2026-12-01 10:15:00.000"),
            PrecioSql(OtraEmpresaA, Limpia, Lista2, "999.99", "2026-12-01 09:00:00.000", "Dato torcido"),
        };
        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return c;
    }

    // IT-766 caso 2 y 3 (M3, M1, M2): la misma respuesta de antes con literales propios, y cada alta solo con lo de su empresa.
    [Fact(Timeout = 300_000)]
    public async Task IT766_la_bandeja_por_lote_responde_lo_mismo_y_cada_alta_solo_con_lo_de_su_empresa()
    {
        await using var c = await MundoDeLoteAsync();
        var cuenta = await CuentaAsync(c, "duena.766@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.766@ficticia.invalid", cuenta.Secreto);
        var lista = await n.EnviarAsync("GET", "/cat/altas-urgentes");
        Assert.Equal(HttpStatusCode.OK, lista.Estado);

        // El más antiguo por vigente_desde (88.77 en la otra lista), con su nota; no el último.
        var dos = Dato(lista.Cuerpo, DosPrecios);
        Assert.Equal(88.77m, dos.GetProperty("precio").GetProperty("importe").GetDecimal());
        Assert.Equal(Lista2.ToString(), dos.GetProperty("precio").GetProperty("listaPrecioId").GetString());
        Assert.Equal("Primero ficticio", dos.GetProperty("nota").GetString());
        Assert.Empty(dos.GetProperty("chocaCon").EnumerateArray());

        // Sin precio propio: el precio torcido de la otra empresa no cuenta.
        Assert.Equal(JsonValueKind.Null, Dato(lista.Cuerpo, Limpia).GetProperty("precio").ValueKind);
        Assert.Equal(231.47m, Dato(lista.Cuerpo, Repetida).GetProperty("precio").GetProperty("importe").GetDecimal());

        // Código y código de barras: orden tipo, valor, id; solo piezas de su empresa.
        var completa = Dato(lista.Cuerpo, RepetidaCompleta).GetProperty("chocaCon").EnumerateArray().ToList();
        Assert.Equal(
            [("codigo", "FIL-100", Existente.ToString()), ("codigoBarras", "7501", Existente.ToString())],
            completa.Select(x => (x.GetProperty("por").GetString()!, x.GetProperty("valor").GetString()!, x.GetProperty("conceptoId").GetString()!)).ToList());
        var delRepetida = Dato(lista.Cuerpo, Repetida).GetProperty("chocaCon").EnumerateArray().Single();
        Assert.Equal(Existente.ToString(), delRepetida.GetProperty("conceptoId").GetString());
        var delBarras = Dato(lista.Cuerpo, PorBarras).GetProperty("chocaCon").EnumerateArray().Single();
        Assert.Equal(("codigoBarras", "7501", Existente.ToString()), (delBarras.GetProperty("por").GetString(), delBarras.GetProperty("valor").GetString(), delBarras.GetProperty("conceptoId").GetString()));

        // La otra empresa, con lo suyo y nada de A.
        var deB = Dato(lista.Cuerpo, RepetidaDeB).GetProperty("chocaCon").EnumerateArray().ToList();
        Assert.Equal(
            [("codigo", "FIL-100", NormalDeB.ToString()), ("codigoBarras", "7501", NormalDeB.ToString())],
            deB.Select(x => (x.GetProperty("por").GetString()!, x.GetProperty("valor").GetString()!, x.GetProperty("conceptoId").GetString()!)).ToList());
        Assert.Equal(JsonValueKind.Null, Dato(lista.Cuerpo, RepetidaDeB).GetProperty("precio").ValueKind);
    }

    // IT-766 caso 4 (M4): dos empresas con el mismo alta_sucursal_id; la sesión de A no ve el alta de B. Y caso 5: sin permiso de costo, nulo.
    [Fact(Timeout = 300_000)]
    public async Task IT766_el_alcance_lleva_la_empresa_aunque_el_identificador_de_sucursal_se_repita_y_el_costo_sigue_oculto()
    {
        await using var c = await MundoDeLoteAsync();
        var n = await DeEmpresaAsync(c, "revisor.766@ficticia.invalid", "syn.revision.resolver");
        var lista = await n.EnviarAsync("GET", "/cat/altas-urgentes");
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var ids = Ids(lista.Cuerpo);
        Assert.DoesNotContain(AltaDeBConSucursalDeA.ToString(), ids);
        Assert.DoesNotContain(RepetidaDeB.ToString(), ids);
        Assert.Equal(5, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(5, ids.Count);
        Assert.Equal("core.no_existe", Codigo(await n.EnviarAsync("GET", $"/cat/altas-urgentes/{AltaDeBConSucursalDeA}")));
        Assert.DoesNotContain(Costo, lista.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.All(lista.Cuerpo.GetProperty("datos").EnumerateArray(), e => Assert.False(e.TryGetProperty("costoReferencia", out _)));
    }

    // IT-766 caso 1 (M5): las consultas no dependen de cuántas altas trae la página.
    [Fact(Timeout = 300_000)]
    public async Task IT766_la_pagina_hace_las_mismas_consultas_con_20_y_con_200_altas()
    {
        await using var c = await MundoAsync();
        var cuenta = await CuentaAsync(c, "duena.766@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.766@ficticia.invalid", cuenta.Secreto);
        var filas = new List<string>();
        var precios = new List<string>();
        var codigos = new List<string>();
        for (var i = 0; i < 200; i++)
        {
            var id = Guid.CreateVersion7();
            var repetida = i % 2 == 0;
            filas.Add(AltaSql(id, EmpresaA, S1, repetida ? "FIL-100" : $"VOL-{i:000}", repetida ? "codigo_repetido" : null, $"2026-12-02 10:{i / 60:00}:{i % 60:00}.000"));
            precios.Add(PrecioSql(EmpresaA, id, Lista, $"{10 + i}.37", "2026-12-02 09:00:00.000", null));
            if (repetida)
            {
                codigos.Add(BarrasSql(EmpresaA, id, "7501", true));
            }
        }

        foreach (var sql in filas.Concat(precios).Concat(codigos))
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        Task<int> ConsultasAsync(int tamano) => OrdenesDeLaPeticion.ContarAsync(c.Cadena, async () =>
        {
            var r = await n.EnviarAsync("GET", $"/cat/altas-urgentes?tamano={tamano}");
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            Assert.Equal(tamano, r.Cuerpo.GetProperty("datos").GetArrayLength());
        });
        var con20 = await ConsultasAsync(20);
        var con200 = await ConsultasAsync(200);
        Assert.Equal(con20, con200);
        Assert.True(con200 <= 6, $"La página hizo {con200} consultas.");
    }
}
