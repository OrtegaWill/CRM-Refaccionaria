using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-740 (SPEC-SYN-003 §6 «Auditoría», §8.5 punto 3 y §8.6; SPEC-CORE-002 §5.1; DEC-220): <c>GET /portal/auditoria</c> con dos organizaciones y dos
/// sucursales. Criterios IT740_1 a IT740_6 y las seis mutaciones de la ficha. Como <c>core.bitacora.consultar</c> exige alcance de empresa (DEC-099),
/// el caso «permiso solo en una sucursal» se prueba sobre el caso de uso con un <see cref="IPermisosDelPortal"/> de prueba. Datos ficticios.
/// </summary>
public sealed class PortalAuditoriaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Momento = "2026-11-30 12:00:00.000";
    private const string Desde = "2026-11-29T00:00:00Z";
    private const string Hasta = "2026-12-01T00:00:00Z";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid SucursalA1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid SucursalA2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid OtraEmpresaA = EscenarioDeSesion.OtraEmpresaId;
    private static readonly Guid SucursalDeOtraEmpresaA = EscenarioDeSesion.SucursalDeOtraEmpresaId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000007400b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000007400b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000007400b3");

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Totp(EscenarioCentral c, byte[] secreto) => Plataforma.Core.Dominio.Portal.Totp.Calcular(secreto, Plataforma.Core.Dominio.Portal.Totp.PasoDe(c.Reloj.Ahora));

    private static string Ruta(string extra = "", string desde = Desde, string hasta = Hasta) =>
        $"/auditoria?desde={Uri.EscapeDataString(desde)}&hasta={Uri.EscapeDataString(hasta)}{extra}";

    private async Task<EscenarioCentral> CentralAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        foreach (var sql in new[]
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{OrganizacionB}'), 'Organización Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('{EmpresaB}'), UUID_TO_BIN('{OrganizacionB}'), 'Empresa Ficticia Uno', 'EMP1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{SucursalB}'), UUID_TO_BIN('{EmpresaB}'), 'S1', 'Sucursal Uno', UTC_TIMESTAMP(3))",
        })
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return c;
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, organizacion, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        if (!administra)
        {
            _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        }

        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp(c, secreto) })).Estado);
        return new Cuenta(n, Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!));
    }

    /// <summary>Un rol de la empresa A con los permisos dados, asignado a toda la empresa.</summary>
    private static async Task AsignarEnEmpresaAAsync(EscenarioCentral c, Guid usuario, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{EmpresaA}'), 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), UUID_TO_BIN('{rol}'), 'empresa', UUID_TO_BIN('{EmpresaA}'), UTC_TIMESTAMP(3))");
    }

    private static async Task<Guid> SembrarAsync(
        EscenarioCentral c, Guid empresa, Guid? sucursal, string entidad = "prueba_auditoria", string accion = "cambio", Guid? usuario = null, string valoresNuevos = "JSON_OBJECT('dato', 'x')",
        string momento = Momento)
    {
        var id = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO core_bitacora (id, empresa_id, sucursal_id, usuario_id, entidad, entidad_id, accion, valores_nuevos, correlacion, creado_en) VALUES "
            + $"(UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresa}'), {(sucursal is { } s ? $"UUID_TO_BIN('{s}')" : "NULL")}, {(usuario is { } u ? $"UUID_TO_BIN('{u}')" : "NULL")}, "
            + $"'{entidad}', UUID_TO_BIN(UUID()), '{accion}', {valoresNuevos}, 'prueba', '{momento}')");
        return id;
    }

    private static List<string> Ids(JsonElement cuerpo) => [.. cuerpo.GetProperty("datos").EnumerateArray().Select(e => e.GetProperty("id").GetString()!)];

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    [Fact(Timeout = 300_000)]
    public async Task IT740_1_BR_CORE_001_la_empresa_A_ve_sus_entradas_con_y_sin_sucursal_y_nada_de_la_organizacion_B()
    {
        await using var c = await CentralAsync();
        var admin = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid", administra: true);
        var gerente = await CuentaAsync(c, OrganizacionA, "gerente.a@ficticia.invalid", administra: false);
        await AsignarEnEmpresaAAsync(c, gerente.UsuarioId, PermisosDeCore.BitacoraConsultar);
        var a1 = await SembrarAsync(c, EmpresaA, SucursalA1);
        var a2 = await SembrarAsync(c, EmpresaA, SucursalA2);
        var sinSucursal = await SembrarAsync(c, EmpresaA, null);
        var deB = await SembrarAsync(c, EmpresaB, SucursalB);
        var deBSinSucursal = await SembrarAsync(c, EmpresaB, null);
        var esperado = new[] { a1, a2, sinSucursal }.Select(g => g.ToString()).Order(StringComparer.Ordinal).ToList();

        // Con empresaId explícito y, para quien alcanza una sola empresa, sin él (DEC-265).
        var propia = await gerente.Navegador.EnviarAsync("GET", Ruta($"&empresaId={EmpresaA}"));
        var porDefecto = await gerente.Navegador.EnviarAsync("GET", Ruta());
        var comoAdmin = await admin.Navegador.EnviarAsync("GET", Ruta($"&empresaId={EmpresaA}"));
        Assert.Equal(HttpStatusCode.OK, propia.Estado);
        Assert.Equal(esperado, Ids(propia.Cuerpo).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(esperado, Ids(porDefecto.Cuerpo).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(esperado, Ids(comoAdmin.Cuerpo).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(3, comoAdmin.Cuerpo.GetProperty("total").GetInt32());

        // Lo ajeno: la empresa de B, inexistente, o la B pedida junto a una sucursal propia.
        foreach (var cuenta in new[] { gerente, admin })
        {
            var ajena = await cuenta.Navegador.EnviarAsync("GET", Ruta($"&empresaId={EmpresaB}"));
            Assert.Equal(HttpStatusCode.NotFound, ajena.Estado);
            Assert.Equal("core.no_existe", Codigo(ajena));
            Assert.DoesNotContain(deB.ToString(), ajena.Cuerpo.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(deBSinSucursal.ToString(), ajena.Cuerpo.ToString(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.NotFound, (await cuenta.Navegador.EnviarAsync("GET", Ruta($"&empresaId={Guid.CreateVersion7()}"))).Estado);
        }

        // La administradora de la organización ve dos empresas: sin empresaId no se elige una.
        var ambigua = await admin.Navegador.EnviarAsync("GET", Ruta());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ambigua.Estado);
        Assert.Equal("core.datos_invalidos", Codigo(ambigua));
        Assert.Contains("empresaId", ambigua.Cuerpo.ToString(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT740_2_BR_CORE_001_una_sucursal_ajena_o_de_otra_empresa_responde_404_y_el_filtro_por_sucursal_no_trae_las_sin_sucursal()
    {
        await using var c = await CentralAsync();
        var gerente = await CuentaAsync(c, OrganizacionA, "gerente.a@ficticia.invalid", administra: false);
        await AsignarEnEmpresaAAsync(c, gerente.UsuarioId, PermisosDeCore.BitacoraConsultar);
        var a1 = await SembrarAsync(c, EmpresaA, SucursalA1);
        _ = await SembrarAsync(c, EmpresaA, SucursalA2);
        _ = await SembrarAsync(c, EmpresaA, null);

        var propia = await gerente.Navegador.EnviarAsync("GET", Ruta($"&sucursalId={SucursalA1}"));
        Assert.Equal(HttpStatusCode.OK, propia.Estado);
        Assert.Equal([a1.ToString()], Ids(propia.Cuerpo));

        foreach (var ajena in new[] { SucursalB, SucursalDeOtraEmpresaA, Guid.CreateVersion7() })
        {
            var r = await gerente.Navegador.EnviarAsync("GET", Ruta($"&empresaId={EmpresaA}&sucursalId={ajena}"));
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{ajena}: {(int)r.Estado}");
            Assert.Equal("core.no_existe", Codigo(r));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT740_2_BR_CORE_003_con_el_permiso_solo_en_A1_se_ven_las_de_A1_no_las_de_A2_ni_las_sin_sucursal_y_pedir_A2_es_403()
    {
        await using var c = await CentralAsync();
        var a1 = await SembrarAsync(c, EmpresaA, SucursalA1, valoresNuevos: "JSON_OBJECT('costoReferencia', '2417.63')");
        var a2 = await SembrarAsync(c, EmpresaA, SucursalA2, valoresNuevos: "JSON_OBJECT('costoReferencia', '3862.19')");
        var sinSucursal = await SembrarAsync(c, EmpresaA, null, valoresNuevos: "JSON_OBJECT('costoReferencia', '5193.47')");
        var sesion = new SesionDePortal(Guid.CreateVersion7(), Guid.CreateVersion7(), OrganizacionA, EmpresaA, [SucursalA1, SucursalA2], false);
        var reservados = new[] { new CamposReservadosDeBitacora(PermisosDeCatalogo.CostoConsultar, ["costoReferencia"]) };
        // Bitácora en A1 y costo en A2: el costo de cada registro se abre con el permiso de SU sucursal.
        var permisos = new PermisosPorSucursal(
            (SucursalA1, PermisosDeCore.BitacoraConsultar), (SucursalA2, PermisosDeCatalogo.CostoConsultar), (SucursalA1, PermisosDeCatalogo.CostoConsultar));
        await using var alcance = c.Servicios.CreateAsyncScope();
        var caso = new AuditoriaDelPortal(alcance.ServiceProvider.GetRequiredService<ComandosSql>(), permisos, reservados);
        var momento = DateTimeOffset.Parse("2026-11-30T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        ConsultaDeAuditoriaDelPortal Consulta(Guid? sucursal = null) => new(
            EmpresaA, sucursal, momento.AddDays(-1), momento.AddDays(1), null, null, null, null, new ParametrosDePagina(1, 50));

        var r = await caso.EjecutarAsync(sesion, Consulta(), CancellationToken.None);

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.Equal([a1], r.Valor.Datos.Select(d => d.Id));
        Assert.Equal(1, r.Valor.Total);
        Assert.Equal("2417.63", r.Valor.Datos[0].ValoresNuevos!.Value.GetProperty("costoReferencia").GetString());
        Assert.DoesNotContain(a2, r.Valor.Datos.Select(d => d.Id));
        Assert.DoesNotContain(sinSucursal, r.Valor.Datos.Select(d => d.Id));

        var pedidaA2 = await caso.EjecutarAsync(sesion, Consulta(SucursalA2), CancellationToken.None);
        Assert.False(pedidaA2.EsCorrecto);
        Assert.Equal(AuditoriaDelPortal.PermisoDenegado.Codigo, pedidaA2.Error!.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT740_5_DEC_220_el_costo_concedido_en_una_sola_sucursal_abre_solo_los_registros_de_esa_sucursal_en_la_misma_respuesta()
    {
        await using var c = await CentralAsync();
        var enA1 = await SembrarAsync(c, EmpresaA, SucursalA1, valoresNuevos: "JSON_OBJECT('costoReferencia', '2417.63')");
        var enA2 = await SembrarAsync(c, EmpresaA, SucursalA2, valoresNuevos: "JSON_OBJECT('costoReferencia', '3862.19')");
        var sesion = new SesionDePortal(Guid.CreateVersion7(), Guid.CreateVersion7(), OrganizacionA, EmpresaA, [SucursalA1, SucursalA2], false);
        var reservados = new[] { new CamposReservadosDeBitacora(PermisosDeCatalogo.CostoConsultar, ["costoReferencia"]) };
        // Bitácora en las dos sucursales; costo solo en A2.
        var permisos = new PermisosPorSucursal(
            (SucursalA1, PermisosDeCore.BitacoraConsultar), (SucursalA2, PermisosDeCore.BitacoraConsultar), (SucursalA2, PermisosDeCatalogo.CostoConsultar));
        await using var alcance = c.Servicios.CreateAsyncScope();
        var caso = new AuditoriaDelPortal(alcance.ServiceProvider.GetRequiredService<ComandosSql>(), permisos, reservados);
        var momento = DateTimeOffset.Parse("2026-11-30T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture);

        var r = await caso.EjecutarAsync(
            sesion, new ConsultaDeAuditoriaDelPortal(EmpresaA, null, momento.AddDays(-1), momento.AddDays(1), null, null, null, null, new ParametrosDePagina(1, 50)),
            CancellationToken.None);

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.Equal(2, r.Valor.Total);
        string Costo(Guid id) => r.Valor.Datos.Single(d => d.Id == id).ValoresNuevos!.Value.GetProperty("costoReferencia").GetString()!;
        Assert.Equal("[oculto]", Costo(enA1));
        Assert.Equal("3862.19", Costo(enA2));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT740_3_con_la_empresa_visible_pero_sin_el_permiso_es_403_sin_filas()
    {
        await using var c = await CentralAsync();
        var gerente = await CuentaAsync(c, OrganizacionA, "gerente.a@ficticia.invalid", administra: false);
        await AsignarEnEmpresaAAsync(c, gerente.UsuarioId, PermisosDeCore.ParametroEditar);
        var a1 = await SembrarAsync(c, EmpresaA, SucursalA1);

        var r = await gerente.Navegador.EnviarAsync("GET", Ruta());
        var conSucursal = await gerente.Navegador.EnviarAsync("GET", Ruta($"&sucursalId={SucursalA1}"));

        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
        Assert.Equal("core.permiso.denegado", Codigo(r));
        Assert.DoesNotContain(a1.ToString(), r.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.False(r.Cuerpo.TryGetProperty("datos", out _));
        Assert.Equal(HttpStatusCode.Forbidden, conSucursal.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT740_4_BR_CORE_003_el_rango_es_obligatorio_y_de_31_dias_como_maximo()
    {
        await using var c = await CentralAsync();
        var admin = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid", administra: true);
        var e = $"&empresaId={EmpresaA}";
        var alLimite = await SembrarAsync(c, EmpresaA, SucursalA1);

        var treintaYUno = await admin.Navegador.EnviarAsync("GET", Ruta(e, "2026-11-01T00:00:00Z", "2026-12-02T00:00:00Z"));
        var treintaYDos = await admin.Navegador.EnviarAsync("GET", Ruta(e, "2026-11-01T00:00:00Z", "2026-12-02T00:00:01Z"));
        var sinDesde = await admin.Navegador.EnviarAsync("GET", $"/auditoria?hasta={Uri.EscapeDataString(Hasta)}{e}");
        var invertido = await admin.Navegador.EnviarAsync("GET", Ruta(e, Hasta, Desde));

        Assert.Equal(HttpStatusCode.OK, treintaYUno.Estado);
        Assert.Equal([alLimite.ToString()], Ids(treintaYUno.Cuerpo));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, treintaYDos.Estado);
        Assert.Equal("core.datos_invalidos", Codigo(treintaYDos));
        Assert.Contains("hasta", treintaYDos.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinDesde.Estado);
        Assert.Contains("desde", sinDesde.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invertido.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT740_5_DEC_220_el_costo_sale_oculto_sin_el_permiso_y_con_su_valor_con_el_permiso()
    {
        await using var c = await CentralAsync();
        var sinCosto = await CuentaAsync(c, OrganizacionA, "sin.costo@ficticia.invalid", administra: false);
        var conCosto = await CuentaAsync(c, OrganizacionA, "con.costo@ficticia.invalid", administra: false);
        await AsignarEnEmpresaAAsync(c, sinCosto.UsuarioId, PermisosDeCore.BitacoraConsultar);
        await AsignarEnEmpresaAAsync(c, conCosto.UsuarioId, PermisosDeCore.BitacoraConsultar, PermisosDeCatalogo.CostoConsultar);
        var id = await SembrarAsync(c, EmpresaA, SucursalA1, valoresNuevos: "JSON_OBJECT('costoReferencia', '2417.63', 'nombre', 'Pieza ficticia')");
        var sinSucursal = await SembrarAsync(c, EmpresaA, null, valoresNuevos: "JSON_OBJECT('costoReferencia', '5193.47')");

        var oculto = await sinCosto.Navegador.EnviarAsync("GET", Ruta());
        var abierto = await conCosto.Navegador.EnviarAsync("GET", Ruta());

        string Costo(JsonElement cuerpo, Guid registro) => cuerpo.GetProperty("datos").EnumerateArray()
            .Single(e => e.GetProperty("id").GetString() == registro.ToString()).GetProperty("valoresNuevos").GetProperty("costoReferencia").GetString()!;
        Assert.Equal("[oculto]", Costo(oculto.Cuerpo, id));
        Assert.Equal("[oculto]", Costo(oculto.Cuerpo, sinSucursal));
        Assert.Equal("2417.63", Costo(abierto.Cuerpo, id));
        Assert.Equal("5193.47", Costo(abierto.Cuerpo, sinSucursal));
        Assert.DoesNotContain("2417.63", oculto.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.Contains("Pieza ficticia", oculto.Cuerpo.ToString(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT740_6_los_filtros_la_paginacion_el_orden_y_el_no_store()
    {
        await using var c = await CentralAsync();
        var admin = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid", administra: true);
        var e = $"&empresaId={EmpresaA}";
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add(await SembrarAsync(
                c, EmpresaA, i % 2 == 0 ? SucursalA1 : null, entidad: i < 3 ? "entidad_uno" : "entidad_dos", accion: i == 4 ? "baja" : "cambio",
                usuario: i == 1 ? admin.UsuarioId : null, momento: $"2026-11-30 12:00:0{i}.000"));
        }

        _ = await SembrarAsync(c, EmpresaB, SucursalB, entidad: "entidad_uno");
        var todas = await admin.Navegador.EnviarAsync("GET", Ruta(e));
        var porUsuario = await admin.Navegador.EnviarAsync("GET", Ruta($"{e}&usuarioId={admin.UsuarioId}"));
        var porAccion = await admin.Navegador.EnviarAsync("GET", Ruta($"{e}&accion=baja"));
        var porEntidad = await admin.Navegador.EnviarAsync("GET", Ruta($"{e}&entidad=entidad_uno"));
        var porEntidadId = await admin.Navegador.EnviarAsync("GET", Ruta($"{e}&entidadId={todas.Cuerpo.GetProperty("datos")[0].GetProperty("entidadId").GetString()}"));
        var segunda = await admin.Navegador.EnviarAsync("GET", Ruta($"{e}&tamano=2&pagina=2"));

        Assert.Equal(5, todas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(ids.AsEnumerable().Reverse().Select(g => g.ToString()), Ids(todas.Cuerpo));
        Assert.Equal("no-store", todas.Encabezados.Valor("Cache-Control"));
        Assert.Equal([ids[1].ToString()], Ids(porUsuario.Cuerpo));
        Assert.Equal(admin.UsuarioId.ToString(), porUsuario.Cuerpo.GetProperty("datos")[0].GetProperty("usuario").GetProperty("id").GetString());
        Assert.Equal([ids[4].ToString()], Ids(porAccion.Cuerpo));
        Assert.Equal(3, porEntidad.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, porEntidadId.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(5, segunda.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, segunda.Cuerpo.GetProperty("tamano").GetInt32());
        Assert.Equal([ids[2].ToString(), ids[1].ToString()], Ids(segunda.Cuerpo));
        Assert.Equal(SucursalA1.ToString(), todas.Cuerpo.GetProperty("datos")[0].GetProperty("sucursalId").GetString());
    }

    /// <summary>Permisos del portal de prueba: concede solo los pares (sucursal, permiso) dados; la empresa solo es visible, sin permiso con alcance de empresa.</summary>
    private sealed class PermisosPorSucursal(params (Guid Sucursal, string Permiso)[] concedidos) : IPermisosDelPortal
    {
        public bool EnOrganizacion(SesionDePortal sesion, string permiso) => false;

        public Task<AlcanceResuelto> EnEmpresaAsync(SesionDePortal sesion, Guid empresaId, string permiso, CancellationToken cancelacion) =>
            Task.FromResult(empresaId == EmpresaA ? new AlcanceResuelto(AccesoDelPortal.SinPermiso, empresaId) : AlcanceResuelto.NoExiste);

        public Task<AlcanceResuelto> EnSucursalAsync(SesionDePortal sesion, Guid sucursalId, string permiso, CancellationToken cancelacion) =>
            Task.FromResult(
                sucursalId != SucursalA1 && sucursalId != SucursalA2
                    ? AlcanceResuelto.NoExiste
                    : new AlcanceResuelto(concedidos.Contains((sucursalId, permiso)) ? AccesoDelPortal.Permitido : AccesoDelPortal.SinPermiso, EmpresaA));
    }
}
