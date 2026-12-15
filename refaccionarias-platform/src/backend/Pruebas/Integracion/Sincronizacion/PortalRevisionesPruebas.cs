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
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;
using M = Plataforma.Pruebas.Integracion.Sincronizacion.Central.ModuloDeAplicacionDePrueba;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-654 (SPEC-SYN-003 §6, fila Revisión; SPEC-SYN-002 §8.4; FR-SYN-009): la cola de revisión en el portal. Lista con filtros dentro del alcance,
/// reintentar y descartar con nota y bitácora; ajena, de otra organización o inexistente: 404; sin <c>syn.revision.resolver</c>: 403; cerrada: 409.
/// Cubre las mutaciones 1 a 4 de la ficha. Datos ficticios.
/// </summary>
public sealed class PortalRevisionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid OtraEmpresaA = EscenarioDeSesion.OtraEmpresaId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000006540b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000006540b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000006540b3");
    private static readonly Guid RevisionB = Guid.Parse("00000000-0000-7000-8000-0000006540b4");

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string CodigoDeError((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static List<string> Ids(JsonElement cuerpo) => [.. cuerpo.GetProperty("elementos").EnumerateArray().Select(e => e.GetProperty("id").GetString()!)];

    /// <summary>Central con S1 enlazada, dos operaciones detenidas (un aviso informativo y una línea de dinero) y una organización B con su revisión.</summary>
    private async Task<(EscenarioCentral C, Guid Aviso, Guid Venta, ServidorDePrueba Enlace)> CentralAsync()
    {
        var (c, e, token, servidor) = await ArnesDeAplicacion.CentralAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?>
        {
            ["Plataforma:Portal:IteracionesContrasena"] = "1000",
            ["Plataforma:Sincronizacion:Aplicacion:TiposInformativos:0"] = M.Aviso,
        });
        var dinero = G(902);
        e.DocumentosQueFallan[dinero] = true;
        await EnviarAsync(c, token, S1, 1, [new(M.Aviso, "{\"aviso\":\"ficticio\"}", G(1, 0xa01)), Linea(2, dinero, "2417.63")]);
        Assert.Equal(2, (await c.AplicarAsync(S1)).Detenidas);
        foreach (var sql in new[]
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{OrganizacionB}'), 'Organización Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{OrganizacionB}'), 'Empresa Ficticia Uno', 'EMP1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{SucursalB}'), UUID_TO_BIN('{EmpresaB}'), 'S1', 'Ajena Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO syn_revision (id, empresa_id, sucursal_id, operacion_id, primera_secuencia, ultima_secuencia, estado, motivo, detenida_en, actualizado_en) VALUES (UUID_TO_BIN('{RevisionB}'), UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{SucursalB}'), UUID_TO_BIN('{G(7, 0xb01)}'), 1, 1, 'enRevision', 'error', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))",
        })
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return (c, await IdDeRevisionAsync(c, 1), await IdDeRevisionAsync(c, 2), servidor);
    }

    private static async Task<(NavegadorDePortal Navegador, Guid UsuarioId)> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra = true)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, organizacion, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var usuario = Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!);
        if (!administra)
        {
            _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        }

        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return (n, usuario);
    }

    private static async Task AsignarAsync(EscenarioCentral c, Guid usuario, Guid empresa, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{empresa}'), 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), UUID_TO_BIN('{rol}'), 'empresa', UUID_TO_BIN('{empresa}'), UTC_TIMESTAMP(3))");
    }

    private static Task<long> BitacorasAsync(EscenarioCentral c) => NumeroAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision'");

    private static Task<string?> EstadoDeRevisionAsync(EscenarioCentral c, Guid id) => TextoAsync(c, $"SELECT estado FROM syn_revision WHERE id = UUID_TO_BIN('{id}')");

    [Fact(Timeout = 300_000)]
    public async Task IT654_la_lista_y_las_acciones_se_cruzan_con_el_alcance_y_el_permiso()
    {
        var (c, aviso, venta, enlace) = await CentralAsync();
        await using var _c = c;
        using var _e = enlace;
        var a = (await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid")).Navegador;
        var b = (await CuentaAsync(c, OrganizacionB, "dueno.b@ficticia.invalid")).Navegador;

        // Lo propio, con filtros (D2: sin sucursalId, todas las del alcance).
        var todas = await a.EnviarAsync("GET", "/revisiones");
        Assert.Equal(HttpStatusCode.OK, todas.Estado);
        Assert.Equal(new[] { aviso.ToString(), venta.ToString() }.Order(StringComparer.Ordinal), Ids(todas.Cuerpo).Order(StringComparer.Ordinal));
        Assert.Equal(2, Ids((await a.EnviarAsync("GET", $"/revisiones?sucursalId={S1}")).Cuerpo).Count);
        Assert.Empty(Ids((await a.EnviarAsync("GET", $"/revisiones?sucursalId={S2}")).Cuerpo));
        var motivo = todas.Cuerpo.GetProperty("elementos")[0].GetProperty("motivo").GetString()!;
        var porMotivo = (await a.EnviarAsync("GET", $"/revisiones?motivo={motivo}")).Cuerpo.GetProperty("elementos").EnumerateArray().ToList();
        Assert.NotEmpty(porMotivo);
        Assert.All(porMotivo, r => Assert.Equal(motivo, r.GetProperty("motivo").GetString()));
        Assert.Empty(Ids((await a.EnviarAsync("GET", "/revisiones?motivo=otroMotivoFicticio")).Cuerpo));

        // Mutación 1: otra organización no ve ni resuelve; la sucursal ajena como filtro no existe.
        Assert.Equal([RevisionB.ToString()], Ids((await b.EnviarAsync("GET", "/revisiones")).Cuerpo));
        Assert.Equal("core.no_existe", CodigoDeError(await a.EnviarAsync("GET", $"/revisiones?sucursalId={SucursalB}")));
        Assert.Equal("core.no_existe", CodigoDeError(await b.EnviarAsync("GET", $"/revisiones?sucursalId={S1}")));
        foreach (var (ruta, cuerpo) in new (string, object)[] { ($"/revisiones/{aviso}/resolver", new { resolucion = "descartar", nota = Nota }), ($"/revisiones/{venta}/reintentar", new { nota = Nota }) })
        {
            var r = await b.EnviarAsync("POST", ruta, cuerpo);
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{ruta}: {(int)r.Estado}");
            Assert.Equal("core.no_existe", CodigoDeError(r));
        }

        Assert.Equal("core.no_existe", CodigoDeError(await a.EnviarAsync("POST", $"/revisiones/{RevisionB}/resolver", new { resolucion = "descartar", nota = Nota })));
        Assert.Equal("core.no_existe", CodigoDeError(await a.EnviarAsync("POST", $"/revisiones/{Guid.CreateVersion7()}/reintentar", new { nota = Nota })));

        // Mutación 1 dentro de la organización: un rol de la otra empresa (sin sucursales) no alcanza las revisiones de S1.
        var ajena = await CuentaAsync(c, OrganizacionA, "otra.empresa@ficticia.invalid", administra: false);
        await AsignarAsync(c, ajena.UsuarioId, OtraEmpresaA, "syn.revision.resolver");
        Assert.Empty(Ids((await ajena.Navegador.EnviarAsync("GET", "/revisiones")).Cuerpo));
        Assert.Equal("core.no_existe", CodigoDeError(await ajena.Navegador.EnviarAsync("POST", $"/revisiones/{aviso}/resolver", new { resolucion = "descartar", nota = Nota })));

        // Mutación 2: con solo syn.estado.consultar ve las sucursales, pero no lista ni resuelve: 403.
        var lector = await CuentaAsync(c, OrganizacionA, "lector@ficticia.invalid", administra: false);
        await AsignarAsync(c, lector.UsuarioId, EmpresaA, "syn.estado.consultar");
        Assert.Equal(HttpStatusCode.OK, (await lector.Navegador.EnviarAsync("GET", $"/sucursales/{S1}/estado")).Estado);
        foreach (var r in new[]
        {
            await lector.Navegador.EnviarAsync("GET", "/revisiones"),
            await lector.Navegador.EnviarAsync("GET", $"/revisiones?sucursalId={S1}"),
            await lector.Navegador.EnviarAsync("POST", $"/revisiones/{aviso}/resolver", new { resolucion = "descartar", nota = Nota }),
            await lector.Navegador.EnviarAsync("POST", $"/revisiones/{venta}/reintentar", new { nota = Nota }),
        })
        {
            Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, CodigoDeError(r)));
        }

        Assert.Equal(("enRevision", "enRevision", "enRevision"), (await EstadoDeRevisionAsync(c, aviso), await EstadoDeRevisionAsync(c, venta), await EstadoDeRevisionAsync(c, RevisionB)));
        Assert.Equal(0, await BitacorasAsync(c));

        // Con el permiso por rol de la empresa (no administra la organización) sí resuelve.
        var gerente = await CuentaAsync(c, OrganizacionA, "gerente@ficticia.invalid", administra: false);
        await AsignarAsync(c, gerente.UsuarioId, EmpresaA, "syn.revision.resolver");
        var descartada = await gerente.Navegador.EnviarAsync("POST", $"/revisiones/{aviso}/resolver", new { resolucion = "descartar", nota = Nota });
        Assert.True(descartada.Estado == HttpStatusCode.OK, $"{(int)descartada.Estado}: {descartada.Cuerpo}");
        Assert.Equal(gerente.UsuarioId.ToString(), descartada.Cuerpo.GetProperty("resueltoPor").GetString());
        Assert.Equal(EmpresaA.ToString(), await TextoAsync(c, $"SELECT BIN_TO_UUID(empresa_id) FROM core_bitacora WHERE entidad = 'revision' AND entidad_id = UUID_TO_BIN('{aviso}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT654_reintentar_y_descartar_piden_nota_dejan_bitacora_y_nunca_descartan_dinero()
    {
        var (c, aviso, venta, enlace) = await CentralAsync();
        await using var _c = c;
        using var _e = enlace;
        var a = (await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid")).Navegador;

        // Mutación 3: sin nota (o en blanco, o larga) no se cierra nada ni hay bitácora.
        foreach (var (ruta, cuerpo) in new (string, object)[]
        {
            ($"/revisiones/{aviso}/resolver", new { resolucion = "descartar" }),
            ($"/revisiones/{aviso}/resolver", new { resolucion = "descartar", nota = "   " }),
            ($"/revisiones/{aviso}/resolver", new { resolucion = "descartar", nota = new string('n', 501) }),
            ($"/revisiones/{venta}/reintentar", new { }),
        })
        {
            var r = await a.EnviarAsync("POST", ruta, cuerpo);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.revision.nota_obligatoria"), (r.Estado, CodigoDeError(r)));
        }

        // resolver solo descarta (aceptar con marca queda fuera); reintentar va por su ruta.
        var otra = await a.EnviarAsync("POST", $"/revisiones/{aviso}/resolver", new { resolucion = "reintentar", nota = Nota });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.revision.accion_no_valida"), (otra.Estado, CodigoDeError(otra)));
        Assert.Equal(HttpStatusCode.BadRequest, (await a.EnviarAsync("POST", $"/revisiones/{aviso}/resolver", "no es un objeto")).Estado);

        // Tope de cuerpo de 4 KB en las dos escrituras (el servidor de pruebas no lo aplica: se lee de la ruta).
        var topes = c.Servicios.GetServices<EndpointDataSource>().SelectMany(f => f.Endpoints).OfType<RouteEndpoint>()
            .Where(r => r.RoutePattern.RawText?.StartsWith("/api/v1/portal/revisiones/", StringComparison.Ordinal) == true)
            .ToDictionary(r => r.RoutePattern.RawText!, r => r.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize, StringComparer.Ordinal);
        Assert.Equal(
            new Dictionary<string, long?>(StringComparer.Ordinal) { ["/api/v1/portal/revisiones/{id:guid}/reintentar"] = 4096, ["/api/v1/portal/revisiones/{id:guid}/resolver"] = 4096 },
            topes);

        // Mutación 4: un evento de dinero no se descarta.
        var dinero = await a.EnviarAsync("POST", $"/revisiones/{venta}/resolver", new { resolucion = "descartar", nota = Nota });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.revision.no_descartable"), (dinero.Estado, CodigoDeError(dinero)));
        Assert.Equal("enRevision", await EstadoDeEventoAsync(c, S1, 2));
        Assert.Equal(("enRevision", "enRevision"), (await EstadoDeRevisionAsync(c, aviso), await EstadoDeRevisionAsync(c, venta)));
        Assert.Equal(0, await BitacorasAsync(c));

        // Descartar lo informativo: cerrada, con quién y la nota en la bitácora; otra vez, 409.
        var descartada = await a.EnviarAsync("POST", $"/revisiones/{aviso}/resolver", new { resolucion = "descartar", nota = Nota });
        Assert.True(descartada.Estado == HttpStatusCode.OK, $"{(int)descartada.Estado}: {descartada.Cuerpo}");
        Assert.Equal(("cerrada", "descartada", Nota), (descartada.Cuerpo.GetProperty("estado").GetString(), descartada.Cuerpo.GetProperty("resolucion").GetString(), descartada.Cuerpo.GetProperty("nota").GetString()));
        Assert.Equal("descartado", await EstadoDeEventoAsync(c, S1, 1));
        Assert.Equal(1, await NumeroAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision' AND entidad_id = UUID_TO_BIN('{aviso}') AND accion = 'descartar' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.nota')) = '{Nota}'"));
        foreach (var r in new[]
        {
            await a.EnviarAsync("POST", $"/revisiones/{aviso}/resolver", new { resolucion = "descartar", nota = Nota }),
            await a.EnviarAsync("POST", $"/revisiones/{aviso}/reintentar", new { nota = Nota }),
        })
        {
            Assert.Equal((HttpStatusCode.Conflict, "syn.revision.ya_resuelta"), (r.Estado, CodigoDeError(r)));
        }

        // Reintentar lo que sigue fallando: abierta, un intento más y su bitácora.
        var reintento = await a.EnviarAsync("POST", $"/revisiones/{venta}/reintentar", new { nota = Nota });
        Assert.True(reintento.Estado == HttpStatusCode.OK, $"{(int)reintento.Estado}: {reintento.Cuerpo}");
        Assert.Equal(("enRevision", 2), (reintento.Cuerpo.GetProperty("estado").GetString(), reintento.Cuerpo.GetProperty("intentos").GetInt32()));
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision' AND entidad_id = UUID_TO_BIN('{venta}') AND accion = 'reintentar'"));
        Assert.Equal(2, await BitacorasAsync(c));

        // Las abiertas primero.
        Assert.Equal([venta.ToString(), aviso.ToString()], Ids((await a.EnviarAsync("GET", "/revisiones")).Cuerpo));
    }
}
