using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-741 (SPEC-SYN-003 §6 y §7.4; SPEC-INV-003 §5.3, FR-INV-016; DEC-243): <c>GET /api/v1/portal/existencias</c>. El portal muestra el disponible por sucursal con su fecha, a partir
/// de las copias de <c>inv_saldo</c>; la cantidad exacta solo con <c>inv.existencia.consultar_red_cantidad</c> de empresa; nunca costos. Rutas, campos, permisos y códigos con
/// literales propios (L4). Cantidades de ejemplo, no datos del negocio. Datos ficticios.
/// </summary>
public sealed class ExistenciaEnElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Costo = "2417.63";
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid S3 = Guid.Parse("00000000-0000-7000-8000-000000741003");
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000007410b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000007410b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000007410b3");
    private static readonly Guid UnidadA = Guid.Parse("00000000-0000-7000-8000-000000741101");
    private static readonly Guid UnidadB = Guid.Parse("00000000-0000-7000-8000-000000741102");
    private static readonly Guid K1 = Guid.Parse("00000000-0000-7000-8000-000000741201");
    private static readonly Guid K2 = Guid.Parse("00000000-0000-7000-8000-000000741202");
    private static readonly Guid KB = Guid.Parse("00000000-0000-7000-8000-000000741203");
    private static readonly string[] Ambos = ["inv.existencia.consultar", "inv.existencia.consultar_red_cantidad"];

    private sealed record Cuenta(Guid UsuarioId, byte[] Secreto);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Bin(Guid g) => $"UUID_TO_BIN('{g}')";

    private static string Fecha(DateTimeOffset f) => f.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static async Task SembrarAlmacenAsync(EscenarioCentral c, Guid id, Guid empresa, Guid sucursal, string clave, string tipo, int activo) =>
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, creado_en) "
            + $"VALUES ({Bin(id)}, {Bin(empresa)}, {Bin(sucursal)}, '{clave}', 'Almacén {clave}', '{tipo}', {activo}, UTC_TIMESTAMP(3))");

    private static async Task SembrarSaldoAsync(EscenarioCentral c, Guid empresa, Guid sucursal, Guid concepto, Guid almacen, decimal existencia, decimal reservado, decimal transito, DateTimeOffset en) =>
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), {Bin(empresa)}, {Bin(sucursal)}, {Bin(concepto)}, {Bin(almacen)}, {existencia}, {reservado}, {transito}, '{Fecha(en)}')");

    /// <summary>Fechas de los saldos: la más reciente de cada sucursal es la que debe verse.</summary>
    private sealed record Mundo(EscenarioCentral C, DateTimeOffset FechaS1, DateTimeOffset FechaS2, DateTimeOffset FechaS3);

    /// <summary>
    /// Organización A (empresa A con S1, S2 y S3; otra empresa) y B (una sucursal). K1 (Termostato ficticio): S1 con dos almacenes vendibles activos (10-3 y 5-1, 99 en tránsito = 11),
    /// uno no vendible (100) y uno inactivo (100); S2 con 3; S3 con 4 reservado 6 (0, nunca negativo). K2 solo en S2 (12). B tiene K1 propio... y una fila inconsistente
    /// (empresa B sobre la sucursal S1 de A) que ninguna consulta de A debe sumar.
    /// </summary>
    private async Task<Mundo> MundoAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var ahora = c.Reloj.Ahora;
        var sentencias = new List<string>
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Bin(OrganizacionB)}, 'Organización Ficticia B', UTC_TIMESTAMP(3))",
            "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) "
                + $"VALUES ({Bin(EmpresaB)}, {Bin(OrganizacionB)}, 'Empresa Ficticia B', 'EMPB', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(SucursalB)}, {Bin(EmpresaB)}, 'SB', 'Sucursal B', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(S3)}, {Bin(EmpresaA)}, 'S3A', 'Sucursal Tres A', UTC_TIMESTAMP(3))",
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES ({Bin(UnidadA)}, {Bin(EmpresaA)}, 'PZA', 'Pieza', UTC_TIMESTAMP(3))",
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES ({Bin(UnidadB)}, {Bin(EmpresaB)}, 'PZA', 'Pieza', UTC_TIMESTAMP(3))",
        };
        foreach (var (id, empresa, unidad, codigo, nombre) in new[]
        {
            (K1, EmpresaA, UnidadA, "AAA-1", "Termostato ficticio"), (K2, EmpresaA, UnidadA, "BBB-2", "Termostato auxiliar ficticio"), (KB, EmpresaB, UnidadB, "AAA-1", "Termostato ficticio"),
        })
        {
            sentencias.Add(
                "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, costo_referencia, estado, creado_en) "
                + $"VALUES ({Bin(id)}, {Bin(empresa)}, 'producto', '{codigo}', '{nombre}', {Bin(unidad)}, 1, {Costo}, 'activo', UTC_TIMESTAMP(3))");
        }

        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        var (v1, v1b, n1, i1, v2, v3, vb, vInconsistente) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        await SembrarAlmacenAsync(c, v1, EmpresaA, S1, "V1", "vendible", 1);
        await SembrarAlmacenAsync(c, v1b, EmpresaA, S1, "V1B", "vendible", 1);
        await SembrarAlmacenAsync(c, n1, EmpresaA, S1, "N1", "no_vendible", 1);
        await SembrarAlmacenAsync(c, i1, EmpresaA, S1, "I1", "vendible", 0);
        await SembrarAlmacenAsync(c, v2, EmpresaA, S2, "V2", "vendible", 1);
        await SembrarAlmacenAsync(c, v3, EmpresaA, S3, "V3", "vendible", 1);
        await SembrarAlmacenAsync(c, vb, EmpresaB, SucursalB, "VB", "vendible", 1);
        await SembrarAlmacenAsync(c, vInconsistente, EmpresaB, S1, "VX", "vendible", 1);
        var (f1, f1b, f2, f3) = (ahora.AddHours(-5), ahora.AddHours(-2), ahora.AddHours(-3), ahora.AddHours(-4));
        await SembrarSaldoAsync(c, EmpresaA, S1, K1, v1, 10, 3, 0, f1);
        await SembrarSaldoAsync(c, EmpresaA, S1, K1, v1b, 5, 1, 99, f1b);
        await SembrarSaldoAsync(c, EmpresaA, S1, K1, n1, 100, 0, 0, ahora);
        await SembrarSaldoAsync(c, EmpresaA, S1, K1, i1, 100, 0, 0, ahora);
        await SembrarSaldoAsync(c, EmpresaA, S2, K1, v2, 3, 0, 0, f2);
        await SembrarSaldoAsync(c, EmpresaA, S3, K1, v3, 4, 6, 0, f3);
        await SembrarSaldoAsync(c, EmpresaA, S2, K2, v2, 12, 0, 0, f2);
        await SembrarSaldoAsync(c, EmpresaB, SucursalB, KB, vb, 777, 0, 0, ahora);
        await SembrarSaldoAsync(c, EmpresaB, S1, K1, vInconsistente, 555, 0, 0, ahora);
        return new Mundo(c, f1b, f2, f3);
    }

    private static async Task<NavegadorDePortal> EntrarAsync(EscenarioCentral c, string correo, byte[] secreto)
    {
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, string correo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        return new Cuenta(Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!), Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!));
    }

    /// <summary>Una persona de la organización A con un rol de la empresa A y los permisos dados, asignado con el alcance dado.</summary>
    private static async Task<(NavegadorDePortal Navegador, Guid UsuarioId)> ConRolAsync(EscenarioCentral c, string correo, string tipo, Guid alcance, params string[] permisos) =>
        await ConRolAsync(c, correo, tipo, alcance, null, permisos);

    /// <summary>Con <paramref name="otraSucursal"/>, además, un rol sin permisos de existencia en esa sucursal: la ve (alcance) pero no puede consultarla.</summary>
    private static async Task<(NavegadorDePortal Navegador, Guid UsuarioId)> ConRolAsync(EscenarioCentral c, string correo, string tipo, Guid alcance, Guid? otraSucursal, params string[] permisos)
    {
        var cuenta = await CuentaAsync(c, correo);
        if (otraSucursal is { } otra)
        {
            var rolOtro = Guid.CreateVersion7();
            _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rolOtro)}, {Bin(EmpresaA)}, 'Rol {rolOtro:N}', UTC_TIMESTAMP(3))");
            _ = await c.EjecutarSqlAsync(
                $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rolOtro)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = 'inv.movimiento.registrar'");
            _ = await c.EjecutarSqlAsync(
                $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(cuenta.UsuarioId)}, {Bin(rolOtro)}, 'sucursal', {Bin(otra)}, UTC_TIMESTAMP(3))");
        }

        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(EmpresaA)}, 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        Assert.Equal((long)permisos.Length, await c.EscalarAsync($"SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = {Bin(rol)}"));
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(cuenta.UsuarioId)}, {Bin(rol)}, '{tipo}', {Bin(alcance)}, UTC_TIMESTAMP(3))");
        return (await EntrarAsync(c, correo, cuenta.Secreto), cuenta.UsuarioId);
    }

    private static JsonElement Sucursal(JsonElement concepto, Guid sucursal) =>
        concepto.GetProperty("sucursales").EnumerateArray().Single(s => s.GetProperty("sucursalId").GetString() == sucursal.ToString());

    [Fact(Timeout = 300_000)]
    public async Task IT741_1_con_ambos_permisos_se_ven_las_tres_sucursales_con_disponible_exacto_y_fecha_y_la_organizacion_B_nunca_aparece()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (n, _) = await ConRolAsync(c, "gerente.741@ficticia.invalid", "empresa", EmpresaA, Ambos);

        var r = await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Cuerpo.ToString());
        Assert.Equal(1, r.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, r.Cuerpo.GetProperty("pagina").GetInt32());
        Assert.Equal(50, r.Cuerpo.GetProperty("tamano").GetInt32());
        var concepto = r.Cuerpo.GetProperty("datos").EnumerateArray().Single();
        Assert.Equal(K1.ToString(), concepto.GetProperty("conceptoId").GetString());
        Assert.Equal(("AAA-1", "Termostato ficticio"), (concepto.GetProperty("codigo").GetString(), concepto.GetProperty("nombre").GetString()));
        Assert.Equal(3, concepto.GetProperty("sucursales").GetArrayLength());
        Assert.Equal(11m, Sucursal(concepto, S1).GetProperty("disponible").GetDecimal());
        Assert.Equal(3m, Sucursal(concepto, S2).GetProperty("disponible").GetDecimal());
        Assert.Equal(0m, Sucursal(concepto, S3).GetProperty("disponible").GetDecimal());
        Assert.Equal(m.FechaS1.ToUnixTimeMilliseconds(), Sucursal(concepto, S1).GetProperty("actualizadoEn").GetDateTimeOffset().ToUnixTimeMilliseconds());
        Assert.Equal(m.FechaS2.ToUnixTimeMilliseconds(), Sucursal(concepto, S2).GetProperty("actualizadoEn").GetDateTimeOffset().ToUnixTimeMilliseconds());
        Assert.Equal(m.FechaS3.ToUnixTimeMilliseconds(), Sucursal(concepto, S3).GetProperty("actualizadoEn").GetDateTimeOffset().ToUnixTimeMilliseconds());
        Assert.Equal(
            new[] { "sucursalId", "nombre", "disponible", "hayExistencia", "actualizadoEn" }.Order(StringComparer.Ordinal),
            Sucursal(concepto, S1).EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Sucursal Uno", Sucursal(concepto, S1).GetProperty("nombre").GetString());
        var texto = r.Cuerpo.ToString();
        Assert.DoesNotContain(SucursalB.ToString(), texto, StringComparison.Ordinal);
        Assert.DoesNotContain("777", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("555", texto, StringComparison.Ordinal);

        // Mutación 1: la empresa de otra organización, o un concepto suyo, no devuelve nada ni se confirma que existe.
        var ajena = await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}&empresaId={EmpresaB}");
        Assert.Equal(HttpStatusCode.NotFound, ajena.Estado);
        Assert.Equal("core.no_existe", Codigo(ajena));
        var deB = await n.EnviarAsync("GET", $"/existencias?conceptoId={KB}");
        Assert.Equal(HttpStatusCode.OK, deB.Estado);
        Assert.Equal(0, deB.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}&sucursalId={SucursalB}")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT741_2_con_el_permiso_solo_en_una_sucursal_se_ve_solo_esa_y_lo_demas_es_403()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (n, _) = await ConRolAsync(c, "gerente.741@ficticia.invalid", "sucursal", S1, S2, "inv.existencia.consultar");

        var r = await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}");
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var sucursales = r.Cuerpo.GetProperty("datos").EnumerateArray().Single().GetProperty("sucursales");
        Assert.Equal([S1.ToString()], sucursales.EnumerateArray().Select(s => s.GetProperty("sucursalId").GetString()!));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}&sucursalId={S1}")).Estado);

        // Mutación 6: la sucursal visible sin el permiso es 403, nunca un 200 vacío.
        var sinPermiso = await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}&sucursalId={S2}");
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal("core.permiso.denegado", Codigo(sinPermiso));

        var (otra, _) = await ConRolAsync(c, "sin.741@ficticia.invalid", "empresa", EmpresaA, "inv.movimiento.registrar");
        var ninguna = await otra.EnviarAsync("GET", $"/existencias?conceptoId={K1}");
        Assert.Equal(HttpStatusCode.Forbidden, ninguna.Estado);
        Assert.Equal("core.permiso.denegado", Codigo(ninguna));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT741_3_sin_consultar_red_cantidad_el_disponible_es_nulo_y_hayExistencia_es_correcto()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (n, _) = await ConRolAsync(c, "vendedor.741@ficticia.invalid", "empresa", EmpresaA, "inv.existencia.consultar");
        var (soloSucursal, _) = await ConRolAsync(c, "almacen.741@ficticia.invalid", "sucursal", S1, Ambos);

        var r = await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}");
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var concepto = r.Cuerpo.GetProperty("datos").EnumerateArray().Single();
        foreach (var (sucursal, hay) in new[] { (S1, true), (S2, true), (S3, false) })
        {
            Assert.Equal(JsonValueKind.Null, Sucursal(concepto, sucursal).GetProperty("disponible").ValueKind);
            Assert.Equal(hay, Sucursal(concepto, sucursal).GetProperty("hayExistencia").GetBoolean());
        }

        // Mutación 3: la cantidad exacta pide alcance de empresa (DEC-243); con ambos permisos solo en una sucursal tampoco.
        var restringida = await soloSucursal.EnviarAsync("GET", $"/existencias?conceptoId={K1}");
        Assert.Equal(HttpStatusCode.OK, restringida.Estado);
        Assert.Equal(JsonValueKind.Null, Sucursal(restringida.Cuerpo.GetProperty("datos").EnumerateArray().Single(), S1).GetProperty("disponible").ValueKind);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT741_4_el_disponible_resta_lo_reservado_y_no_cuenta_almacenes_inactivos_no_vendibles_ni_transito()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (n, _) = await ConRolAsync(c, "gerente.741@ficticia.invalid", "empresa", EmpresaA, Ambos);

        var concepto = (await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}")).Cuerpo.GetProperty("datos").EnumerateArray().Single();
        // (10-3) + (5-1) = 11; ni los 100 del no vendible ni los 100 del inactivo ni los 99 en tránsito; la fila de la empresa B sobre S1 tampoco (555).
        Assert.Equal(11m, Sucursal(concepto, S1).GetProperty("disponible").GetDecimal());
        // 4 existencia con 6 reservado: nunca negativo.
        Assert.Equal(0m, Sucursal(concepto, S3).GetProperty("disponible").GetDecimal());
        Assert.False(Sucursal(concepto, S3).GetProperty("hayExistencia").GetBoolean());

        // Una sucursal sin filas para el concepto no aparece (sin dato no es cero).
        var k2 = (await n.EnviarAsync("GET", $"/existencias?conceptoId={K2}")).Cuerpo.GetProperty("datos").EnumerateArray().Single();
        Assert.Equal([S2.ToString()], k2.GetProperty("sucursales").EnumerateArray().Select(s => s.GetProperty("sucursalId").GetString()!));
        Assert.Equal(12m, Sucursal(k2, S2).GetProperty("disponible").GetDecimal());

        // Solo hay saldo en almacenes no vendibles o inactivos: no hay dato.
        _ = await c.EjecutarSqlAsync($"UPDATE inv_almacen SET activo = 0 WHERE empresa_id = {Bin(EmpresaA)} AND sucursal_id = {Bin(S2)}");
        Assert.Equal(0, (await n.EnviarAsync("GET", $"/existencias?conceptoId={K2}")).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 300_000)]
    public async Task IT741_5_sin_concepto_ni_texto_o_con_un_caracter_es_422_y_q_encuentra_por_texto()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (n, _) = await ConRolAsync(c, "gerente.741@ficticia.invalid", "empresa", EmpresaA, Ambos);

        foreach (var ruta in new[] { "/existencias", "/existencias?q=t", "/existencias?q=%20%20", $"/existencias?empresaId={EmpresaA}" })
        {
            var r = await n.EnviarAsync("GET", ruta);
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{ruta}: {(int)r.Estado}");
            Assert.Equal("core.datos_invalidos", Codigo(r));
            Assert.Contains(r.Cuerpo.GetProperty("detalle").EnumerateArray(), d => d.GetProperty("campo").GetString() == "q");
        }

        var porTexto = await n.EnviarAsync("GET", "/existencias?q=termostato");
        Assert.Equal(HttpStatusCode.OK, porTexto.Estado);
        Assert.Equal([K1.ToString(), K2.ToString()], porTexto.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("conceptoId").GetString()!));
        Assert.Equal(2, porTexto.Cuerpo.GetProperty("total").GetInt32());
        var pagina = await n.EnviarAsync("GET", "/existencias?q=termostato&pagina=2&tamano=1");
        Assert.Equal([K2.ToString()], pagina.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("conceptoId").GetString()!));
        Assert.Equal(2, pagina.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await n.EnviarAsync("GET", "/existencias?q=inexistentexyz")).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 300_000)]
    public async Task IT741_7_la_respuesta_no_contiene_costo_ni_margen_en_ningun_nivel()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (n, _) = await ConRolAsync(c, "gerente.741@ficticia.invalid", "empresa", EmpresaA, Ambos);

        var r = await n.EnviarAsync("GET", "/existencias?q=termostato");
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var texto = r.Cuerpo.ToString();
        Assert.DoesNotContain(Costo, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("costo", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("margen", texto, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<long> SelectsAsync(IServiceProvider s)
    {
        await using var comando = s.GetRequiredService<IConexionOperacion>().Conexion.CreateCommand();
        comando.CommandText = "SHOW SESSION STATUS LIKE 'Com_select'";
        if (comando.Connection!.State != System.Data.ConnectionState.Open)
        {
            await comando.Connection.OpenAsync();
        }

        await using var lector = await comando.ExecuteReaderAsync();
        await lector.ReadAsync();
        return Convert.ToInt64(lector.GetString(1), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT741_6_con_2000_conceptos_y_tres_sucursales_cincuenta_resultados_cuestan_las_mismas_consultas_que_uno()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (_, usuario) = await ConRolAsync(c, "gerente.741@ficticia.invalid", "empresa", EmpresaA, Ambos);
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT /*+ SET_VAR(cte_max_recursion_depth=5000) */ UUID_TO_BIN(UUID()), {Bin(EmpresaA)}, 'producto', CONCAT('VOL-', LPAD(n.i, 5, '0')), CONCAT('Balata de volumen ', n.i), {Bin(UnidadA)}, 1, 'activo', UTC_TIMESTAMP(3) "
            + "FROM (WITH RECURSIVE s (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM s WHERE i < 2000) SELECT i FROM s) n");
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, reservado, en_transito, actualizado_en) "
            + "SELECT UUID_TO_BIN(UUID()), k.empresa_id, a.sucursal_id, k.id, a.id, 5, 1, 0, UTC_TIMESTAMP(3) FROM cat_concepto k "
            + $"JOIN inv_almacen a ON a.empresa_id = k.empresa_id AND a.clave IN ('V1', 'V2', 'V3') WHERE k.empresa_id = {Bin(EmpresaA)} AND k.codigo LIKE 'VOL-%'");
        _ = await c.EjecutarSqlAsync($"UPDATE cat_concepto SET nombre = 'Pastilla unica ficticia' WHERE empresa_id = {Bin(EmpresaA)} AND codigo = 'VOL-00007'");
        var sesion = new SesionDePortal(Guid.CreateVersion7(), usuario, EscenarioDeSesion.OrganizacionId, EmpresaA, [S1, S2, S3], false);

        await using var alcance = c.Servicios.CreateAsyncScope();
        var s = alcance.ServiceProvider;
        var caso = s.GetRequiredService<ExistenciaDelPortal>();
        var pagina = ParametrosDePagina.Normalizar(null, 200);
        var a0 = await SelectsAsync(s);
        var uno = await caso.ConsultarAsync(sesion, null, null, null, "pastilla", pagina, default);
        var a1 = await SelectsAsync(s);
        var muchos = await caso.ConsultarAsync(sesion, null, null, null, "balata", pagina, default);
        var a2 = await SelectsAsync(s);

        Assert.Single(uno.Valor.Datos);
        Assert.Equal(50, muchos.Valor.Datos.Count);
        Assert.All(muchos.Valor.Datos, d => Assert.Equal(3, d.Sucursales.Count));
        var consultasDeUno = a1 - a0 - 1;
        var consultasDeMuchos = a2 - a1 - 1;
        Assert.True(Math.Abs(consultasDeMuchos - consultasDeUno) <= 8, $"uno={consultasDeUno} muchos={consultasDeMuchos}");
        Assert.True(consultasDeMuchos <= 30, $"muchos={consultasDeMuchos}");
    }

    private static string LatidoDe(EscenarioCentral c, long pendientes) => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"{{\"epoca\":1,\"version\":\"1.2.0\",\"secuenciaActual\":10,\"pendientes\":{pendientes},\"versiones\":[],\"reloj\":\"{c.Reloj.Ahora.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff'Z'}\",\"disco\":null,\"respaldo\":null}}");

    private static JsonElement DeFrescura(JsonElement cuerpo, Guid sucursal) =>
        cuerpo.GetProperty("frescura").EnumerateArray().Single(f => f.GetProperty("sucursalId").GetString() == sucursal.ToString());

    private static List<string> IdsDeFrescura(JsonElement cuerpo) =>
        [.. cuerpo.GetProperty("frescura").EnumerateArray().Select(f => f.GetProperty("sucursalId").GetString()!).Order(StringComparer.Ordinal)];

    /// <summary>IT-761 (SPEC-SYN-003 §6, NFR-SIN-03; BR-REP-001): S1 al día, S2 atrasada (más de un lote sin aplicar) y S3 sin enlace; las tres aparecen, ninguna omitida.</summary>
    [Fact(Timeout = 300_000)]
    public async Task IT761_1_frescura_trae_cada_sucursal_visible_con_su_estado_y_la_sin_enlace_con_fechas_nulas()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (n, _) = await ConRolAsync(c, "gerente.761@ficticia.invalid", "empresa", EmpresaA, Ambos);
        var (_, token1, servidor1) = await c.EnlaceConTokenAsync(S1);
        var (_, token2, servidor2) = await c.EnlaceConTokenAsync(S2);
        using (servidor1)
        using (servidor2)
        {
            Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("latido", token1, LatidoDe(c, 3))).Estado);
            Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("latido", token2, LatidoDe(c, 500))).Estado);
            _ = await c.EjecutarSqlAsync($"UPDATE syn_estado_sucursal SET recibido_hasta = 1 WHERE sucursal_id = {Bin(S2)}");
            var llamada = c.Reloj.Ahora;

            var r = await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}");
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            Assert.Equal(3, r.Cuerpo.GetProperty("frescura").GetArrayLength());
            Assert.Equal(
                new[] { "sucursalId", "aplicadoHasta", "ultimaConexion", "estado" }.Order(StringComparer.Ordinal),
                DeFrescura(r.Cuerpo, S1).EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal("alDia", DeFrescura(r.Cuerpo, S1).GetProperty("estado").GetString());
            Assert.Equal(llamada.ToUnixTimeMilliseconds(), DeFrescura(r.Cuerpo, S1).GetProperty("ultimaConexion").GetDateTimeOffset().ToUnixTimeMilliseconds());
            Assert.Equal("atrasada", DeFrescura(r.Cuerpo, S2).GetProperty("estado").GetString());
            Assert.Equal(llamada.ToUnixTimeMilliseconds(), DeFrescura(r.Cuerpo, S2).GetProperty("ultimaConexion").GetDateTimeOffset().ToUnixTimeMilliseconds());
            var sin = DeFrescura(r.Cuerpo, S3);
            Assert.Equal("sinEnlace", sin.GetProperty("estado").GetString());
            Assert.Equal(JsonValueKind.Null, sin.GetProperty("ultimaConexion").ValueKind);
            Assert.Equal(JsonValueKind.Null, sin.GetProperty("aplicadoHasta").ValueKind);

            // Sin concepto encontrado la frescura sigue viniendo: una página vacía no esconde que una sucursal está atrasada.
            var vacia = await n.EnviarAsync("GET", "/existencias?q=inexistentexyz");
            Assert.Equal(0, vacia.Cuerpo.GetProperty("total").GetInt32());
            Assert.Equal(3, vacia.Cuerpo.GetProperty("frescura").GetArrayLength());
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT761_2_la_sucursal_ajena_o_sin_alcance_nunca_aparece_en_frescura()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (n, _) = await ConRolAsync(c, "gerente.761@ficticia.invalid", "sucursal", S1, "inv.existencia.consultar");

        var r = await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}");
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal([S1.ToString()], IdsDeFrescura(r.Cuerpo));
        var texto = r.Cuerpo.ToString();
        foreach (var ajena in new[] { S2, S3, SucursalB })
        {
            Assert.DoesNotContain(ajena.ToString(), texto, StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}&sucursalId={SucursalB}")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT761_3_con_el_filtro_sucursalId_frescura_trae_solo_esa_sucursal()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var (n, _) = await ConRolAsync(c, "gerente.761@ficticia.invalid", "empresa", EmpresaA, Ambos);

        var todas = await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}");
        Assert.Equal([S1.ToString(), S2.ToString(), S3.ToString()], IdsDeFrescura(todas.Cuerpo));
        var una = await n.EnviarAsync("GET", $"/existencias?conceptoId={K1}&sucursalId={S2}");
        Assert.Equal(HttpStatusCode.OK, una.Estado);
        Assert.Equal([S2.ToString()], IdsDeFrescura(una.Cuerpo));
    }
}
