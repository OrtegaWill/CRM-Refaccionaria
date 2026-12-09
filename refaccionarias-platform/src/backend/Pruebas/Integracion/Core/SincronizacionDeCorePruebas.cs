using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Sincronizacion;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-464 (V1A-K1; SPEC-SYN-002 §5, §6, §7.2, §7.3, §8.5, §8.6): el exportador de línea base y la sección de versión de CORE. Literales propios (L4); datos 100 % ficticios.
/// Mundo sembrado: la organización O1 con dos empresas (E1 con las sucursales S1 y S1B; E3 con S3) y otra organización O2.
/// </summary>
public sealed class SincronizacionDeCorePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Hash = "PBKDF2-SHA256$100000$c2FsdA$HASH-SECRETO-DE-PRUEBA";
    private const string O1 = "00000000-0000-7000-8000-00000a000001";
    private const string O2 = "00000000-0000-7000-8000-00000a000002";
    private const string E1 = "00000000-0000-7000-8000-00000b000001";
    private const string E2 = "00000000-0000-7000-8000-00000b000002";
    private const string E3 = "00000000-0000-7000-8000-00000b000003";
    private const string S1 = "00000000-0000-7000-8000-00000c000001";
    private const string S1B = "00000000-0000-7000-8000-00000c000002";
    private const string S2 = "00000000-0000-7000-8000-00000c000003";
    private const string S3 = "00000000-0000-7000-8000-00000c000004";
    private const string R1 = "00000000-0000-7000-8000-00000d000001";
    private const string R2 = "00000000-0000-7000-8000-00000d000002";
    private const string R3 = "00000000-0000-7000-8000-00000d000003";
    private const string U1 = "00000000-0000-7000-8000-00000e000001";
    private const string U2 = "00000000-0000-7000-8000-00000e000002";
    private const string U3 = "00000000-0000-7000-8000-00000e000003";
    private const string U4 = "00000000-0000-7000-8000-00000e000004";

    private static string Id(string guid) => $"UUID_TO_BIN('{guid}')";

    private static readonly string[] SoloDeOtros =
        ["Otra Organización Ficticia", "Empresa Ficticia Dos", "Empresa Ficticia Tres", "Sucursal Tres", "Rol de Tres", "Rol de Dos", "usuario-tres", "usuario-cuatro", E2, E3, S2, S3, R2, R3, U3, U4, O2, "Prefijo-Tres", "Moneda de Tres"];

    private static List<string> Sentencias(string creado)
    {
        var c = $"'{creado}'";
        var s = new List<string>
        {
            $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Organización Ficticia Uno', 1, {c}), ({Id(O2)}, 'Otra Organización Ficticia', 1, {c})",
            "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES "
                + $"({Id(E1)}, {Id(O1)}, 'Empresa Ficticia Uno', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, {c}), "
                + $"({Id(E3)}, {Id(O1)}, 'Empresa Ficticia Tres', 'CCC030303CCC', 'MXN', 'America/Mexico_City', 0, 1, {c}), "
                + $"({Id(E2)}, {Id(O2)}, 'Empresa Ficticia Dos', 'BBB020202BBB', 'MXN', 'America/Mexico_City', 1, 1, {c})",
            "INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, estado, creado_en) VALUES "
                + $"({Id(S1)}, {Id(E1)}, 'S1', 'Sucursal Uno', 'activa', {c}), ({Id(S1B)}, {Id(E1)}, 'S1B', 'Sucursal Uno B', 'activa', {c}), "
                + $"({Id(S3)}, {Id(E3)}, 'S3', 'Sucursal Tres', 'activa', {c}), ({Id(S2)}, {Id(E2)}, 'S2', 'Sucursal Dos', 'activa', {c})",
            "INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES "
                + $"({Id(R1)}, {Id(E1)}, 'Rol Ficticio Uno', 0, {c}), ({Id(R3)}, {Id(E3)}, 'Rol de Tres', 0, {c}), ({Id(R2)}, {Id(E2)}, 'Rol de Dos', 0, {c})",
            "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), {Id(R1)}, id, NULL, {c} FROM core_permiso WHERE codigo IN ('core.usuario.administrar', 'core.rol.administrar')",
            "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), {Id(R3)}, id, NULL, {c} FROM core_permiso WHERE codigo = 'core.sucursal.administrar'",
            "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, intentos_fallidos, bloqueado_hasta, debe_cambiar_contrasena, creado_en) VALUES "
                + $"({Id(U1)}, {Id(O1)}, 'ana-ficticia', 'Ana Ficticia', '{Hash}', 'activo', 3, '2099-01-01 00:00:00.000', 0, {c}), "
                + $"({Id(U2)}, {Id(O1)}, 'beto-ficticio', 'Beto Ficticio', '{Hash}', 'bloqueado', 0, NULL, 1, {c}), "
                + $"({Id(U3)}, {Id(O1)}, 'usuario-tres', 'Usuario Tres', '{Hash}', 'activo', 0, NULL, 1, {c}), "
                + $"({Id(U4)}, {Id(O2)}, 'usuario-cuatro', 'Usuario Cuatro', '{Hash}', 'activo', 0, NULL, 1, {c})",
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-00000f000001'), {Id(U1)}, {Id(R1)}, 'sucursal', {Id(S1)}, {c}), "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-00000f000002'), {Id(U2)}, {Id(R1)}, 'empresa', {Id(E1)}, {c}), "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-00000f000003'), {Id(U3)}, {Id(R3)}, 'empresa', {Id(E3)}, {c}), "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-00000f000004'), {Id(U4)}, {Id(R2)}, 'empresa', {Id(E2)}, {c})",
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), id, 'empresa', {Id(E1)}, '30', {c} FROM core_parametro_definicion WHERE codigo = 'core.avisos.dias_leidos'",
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), id, 'organizacion', {Id(O1)}, '7', {c} FROM core_parametro_definicion WHERE codigo = 'core.avisos.dias_leidos'",
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Id(S1)}, '9', {c} FROM core_parametro_definicion WHERE codigo = 'core.avisos.dias_leidos'",
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), id, 'empresa', {Id(E3)}, '45', {c} FROM core_parametro_definicion WHERE codigo = 'core.avisos.dias_leidos'",
            $"INSERT INTO core_moneda (id, empresa_id, clave, descripcion, activo, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000001000001'), {Id(E1)}, 'MXN', 'Peso ficticio', 1, {c}), "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-000001000002'), {Id(E3)}, 'XTR', 'Moneda de Tres', 1, {c})",
            $"INSERT INTO core_forma_pago (id, empresa_id, clave, descripcion, activo, tipo, requiere_referencia, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000002000001'), {Id(E1)}, 'EFE1', 'Efectivo ficticio', 1, 'efectivo', 0, {c})",
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-000003000001'), {Id(E1)}, 'MOT1', 'Motivo ficticio', 'ajuste', 1, {c})",
            "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, folios_emitidos, activa, creado_en) VALUES "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-000004000001'), {Id(E1)}, {Id(S1)}, 'venta', 'A', 5, 6, 4, 1, {c}), "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-000004000002'), {Id(E1)}, {Id(S1B)}, 'venta', 'B', 9, 6, 8, 1, {c}), "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-000004000003'), {Id(E3)}, {Id(S3)}, 'venta', 'A', 2, 6, 1, 1, {c}), "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-000004000004'), {Id(E1)}, {Id(S1)}, 'cotizacion', '', 3, 6, 2, 1, {c})",
        };
        return s;
    }

    private static async Task SqlAsync(EscenarioCore e, IEnumerable<string> sentencias)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var sql in new[] { "SET FOREIGN_KEY_CHECKS = 0" }.Concat(sentencias))
        {
            _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
        }
    }

    private async Task<EscenarioCore> NuevoAsync(bool sembrar = true, bool inverso = false, string creado = "2026-01-01 00:00:00.000")
    {
        var e = await EscenarioCore.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        if (sembrar)
        {
            var sentencias = Sentencias(creado);
            await SqlAsync(e, inverso ? Enumerable.Reverse(sentencias) : sentencias);
        }

        return e;
    }

    private static Task<T> ExportadorAsync<T>(EscenarioCore e, Func<ExportadorDeLineaBaseDeCore, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeCore>().Single()));

    private static Task<T> SeccionAsync<T>(EscenarioCore e, Func<SeccionDeVersionDeCore, Task<T>> trabajo) =>
        e.EnOperacionAsync(s => trabajo(s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCore>().Single()));

    private static Task<List<BloqueDeLineaBase>> LineaBaseAsync(EscenarioCore e, string empresa = E1, string sucursal = S1) =>
        ExportadorAsync(e, async x =>
        {
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in x.ExportarAsync(Guid.Parse(empresa), Guid.Parse(sucursal), CancellationToken.None))
            {
                bloques.Add(b);
            }

            return bloques;
        });

    private static Task<BloqueDeVersion> VersionAsync(EscenarioCore e, string empresa = E1) => SeccionAsync(e, x => x.ExportarAsync(Guid.Parse(empresa), CancellationToken.None));

    private static Task ActivarAsync(EscenarioCore e, BloqueDeVersion bloque) =>
        e.EnOperacionAsync(async s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var seccion = s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCore>().Single();
            _ = await operacion.EjecutarAsync(async ct =>
            {
                await seccion.ActivarAsync(bloque, ct);
                return Resultado.Correcto();
            }, CancellationToken.None);
            return 0;
        });

    private static Task CargarAsync(EscenarioCore e, IEnumerable<BloqueDeLineaBase> bloques, string organizacion = O1, string empresa = E1, string sucursal = S1) =>
        e.EnOperacionAsync(async s =>
        {
            var operacion = s.GetRequiredService<IConexionOperacion>();
            var exportador = s.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDeCore>().Single();
            _ = await operacion.EjecutarAsync(async ct =>
            {
                foreach (var b in bloques)
                {
                    await exportador.CargarAsync(b, new ContextoDeCarga(Guid.Parse(organizacion), Guid.Parse(empresa), Guid.Parse(sucursal)), ct);
                }

                return Resultado.Correcto();
            }, CancellationToken.None);
            return 0;
        });

    private static string Todo(IEnumerable<BloqueDeLineaBase> bloques, BloqueDeVersion version) => string.Join("\n", bloques.Select(b => b.Contenido).Append(version.Contenido));

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_K1_01_la_linea_base_trae_lo_de_la_empresa_en_seis_bloques()
    {
        using var e = await NuevoAsync();

        var bloques = await LineaBaseAsync(e);

        Assert.Equal([1, 2, 3, 4, 5, 6], bloques.Select(b => b.Numero));
        Assert.All(bloques, b => Assert.Equal("core", b.Modulo));
        var todo = string.Join("\n", bloques.Select(b => b.Contenido));
        Assert.Contains("\"nombre\":\"Organización Ficticia Uno\"", todo);
        Assert.Contains("\"razonSocial\":\"Empresa Ficticia Uno\"", todo);
        Assert.Contains("\"codigo\":\"S1B\"", todo);
        Assert.Contains("\"nombre\":\"Rol Ficticio Uno\"", todo);
        Assert.Contains("\"permiso\":\"core.usuario.administrar\",\"limite\":null", todo);
        Assert.Contains("\"nombreAcceso\":\"ana-ficticia\"", todo);
        Assert.Contains("\"nombreAcceso\":\"beto-ficticio\",\"nombre\":\"Beto Ficticio\",\"estado\":\"bloqueado\"", todo);
        Assert.Contains("\"tipoAlcance\":\"sucursal\"", todo);
        Assert.Contains("\"codigo\":\"core.avisos.dias_leidos\",\"nivel\":\"sucursal\"", todo);
        Assert.Contains("\"clave\":\"EFE1\"", todo);
        Assert.Contains("\"clave\":\"MOT1\"", todo);

        // Las series son las de la sucursal pedida: ni la de S1B (prefijo B) ni las de otra empresa.
        var series = JsonDocument.Parse(bloques[5].Contenido).RootElement.GetProperty("series").EnumerateArray().Select(s => s.GetProperty("tipoDocumento").GetString() + ":" + s.GetProperty("prefijo").GetString()).ToList();
        Assert.Equal(["venta:A", "cotizacion:"], series.OrderBy(x => x == "venta:A" ? 0 : 1));
        Assert.Contains("\"foliosEmitidos\":4", bloques[5].Contenido);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_K1_02_ninguna_salida_lleva_contrasenas_intentos_ni_bloqueo()
    {
        using var e = await NuevoAsync();

        var salida = Todo(await LineaBaseAsync(e), await VersionAsync(e));

        Assert.DoesNotContain("HASH-SECRETO", salida, StringComparison.Ordinal);
        Assert.DoesNotContain("PBKDF2", salida, StringComparison.Ordinal);
        foreach (var palabra in new[] { "contrasena", "resumen", "intentos", "bloqueadoHasta", "bloqueado_hasta", "2099", "token", "llave" })
        {
            Assert.DoesNotContain(palabra, salida, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_K1_03_nada_de_otra_empresa_ni_de_otra_organizacion()
    {
        using var e = await NuevoAsync();

        var salida = Todo(await LineaBaseAsync(e), await VersionAsync(e));

        foreach (var ajeno in SoloDeOtros)
        {
            Assert.DoesNotContain(ajeno, salida, StringComparison.OrdinalIgnoreCase);
        }

        // La sucursal tiene que ser de la empresa pedida y la empresa tiene que existir.
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => LineaBaseAsync(e, E1, S3));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => LineaBaseAsync(e, E1, S2));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => VersionAsync(e, "00000000-0000-7000-8000-0000ffffffff"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_K1_04_la_version_no_depende_del_orden_de_insercion_ni_de_las_fechas_y_cambia_con_un_dato()
    {
        using var a = await NuevoAsync(creado: "2026-01-01 00:00:00.000");
        using var b = await NuevoAsync(inverso: true, creado: "2026-05-05 05:05:05.555");

        var va = await VersionAsync(a);
        var vb = await VersionAsync(b);
        var la = await LineaBaseAsync(a);
        var lb = await LineaBaseAsync(b);

        Assert.Equal(va.Contenido, vb.Contenido);
        Assert.Equal(VersionDeCore.Resumen(va), VersionDeCore.Resumen(vb));
        Assert.Equal(64, VersionDeCore.Resumen(va).Length);
        Assert.Equal(la.Select(x => x.Contenido), lb.Select(x => x.Contenido));
        Assert.Equal(va.Contenido, (await VersionAsync(a)).Contenido);

        await SqlAsync(b, [$"UPDATE core_rol SET nombre = 'Rol Ficticio Cambiado' WHERE id = {Id(R1)}"]);
        Assert.NotEqual(VersionDeCore.Resumen(va), VersionDeCore.Resumen(await VersionAsync(b)));
    }

    private static BloqueDeLineaBase Alterar(BloqueDeLineaBase b, Action<System.Text.Json.Nodes.JsonObject> cambio)
    {
        var nodo = System.Text.Json.Nodes.JsonNode.Parse(b.Contenido)!.AsObject();
        cambio(nodo);
        return b with { Contenido = nodo.ToJsonString() };
    }

    private static async Task<string> FotoAsync(EscenarioCore e) =>
        string.Join("|", await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) + COALESCE(SUM(version), 0) FROM core_rol"),
            await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) + COALESCE(SUM(version), 0) FROM core_serie_folio"),
            await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) + COALESCE(SUM(version), 0) FROM core_usuario"),
            await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) + COALESCE(SUM(version), 0) FROM core_asignacion_rol"),
            await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) + COALESCE(SUM(version), 0) FROM core_empresa"),
            await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) + COALESCE(SUM(version), 0) FROM core_sucursal"),
            await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) + COALESCE(SUM(version), 0) FROM core_organizacion"));

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_un_bloque_de_otra_empresa_u_organizacion_se_rechaza_y_no_cambia_nada()
    {
        using var origen = await NuevoAsync();
        using var central = await NuevoAsync(sembrar: false);
        var antes = await FotoAsync(central);

        // El central sabe que la sucursal autenticada es S1 de E1: la línea base de S3 (otra empresa) y la de S2 (otra organización) no entran.
        var deTres = await LineaBaseAsync(origen, E3, S3);
        var deDos = await LineaBaseAsync(origen, E2, S2);
        foreach (var ajena in new[] { deTres, deDos })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, ajena));
            Assert.StartsWith("core.linea_base.rechazada", ex.Message, StringComparison.Ordinal);
        }

        Assert.Equal(antes, await FotoAsync(central));
        Assert.Equal(0, await central.ContarAsync("core_empresa"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_una_fila_ajena_dentro_de_un_bloque_propio_se_rechaza_y_no_cambia_nada()
    {
        using var origen = await NuevoAsync();
        using var central = await NuevoAsync();
        var propia = await LineaBaseAsync(origen);
        var antes = await FotoAsync(central);
        var nombreDeTres = await central.ConsultarEscalarAsync<string>($"SELECT nombre FROM core_rol WHERE id = {Id(R3)}");

        var alteraciones = new Dictionary<string, Func<BloqueDeLineaBase, BloqueDeLineaBase>>
        {
            // Un rol con el UUID de otra empresa y datos nuevos, declarado como de E1: no debe tocar el rol R3 de E3.
            ["rol de otra empresa"] = b => Alterar(b, o => { if (o["roles"] is System.Text.Json.Nodes.JsonArray a) { a.Add(System.Text.Json.Nodes.JsonNode.Parse($"{{\"id\":\"{R3}\",\"empresaId\":\"{E3}\",\"nombre\":\"Rol Secuestrado\",\"esSemilla\":false}}")); } }),
            ["rol con el UUID ajeno pero empresa propia"] = b => Alterar(b, o => { if (o["roles"] is System.Text.Json.Nodes.JsonArray a) { a.Add(System.Text.Json.Nodes.JsonNode.Parse($"{{\"id\":\"{R3}\",\"empresaId\":\"{E1}\",\"nombre\":\"Rol Secuestrado\",\"esSemilla\":false}}")); } }),
            ["serie de otra sucursal"] = b => Alterar(b, o => { if (o["series"] is System.Text.Json.Nodes.JsonArray a) { a[0]!["sucursalId"] = S1B; } }),
            ["serie de otra empresa"] = b => Alterar(b, o => { if (o["series"] is System.Text.Json.Nodes.JsonArray a) { a[0]!["empresaId"] = E3; } }),
            ["usuario de otra organización"] = b => Alterar(b, o => { if (o["usuarios"] is System.Text.Json.Nodes.JsonArray a) { a[0]!["organizacionId"] = O2; } }),
            // B1-bis: U3 es de la misma organización pero solo tiene asignación en E3; una sucursal de E1 no puede cambiarlo.
            ["usuario de otra empresa de la misma organización"] = b => Alterar(b, o => { if (o["usuarios"] is System.Text.Json.Nodes.JsonArray a) { a.Add(System.Text.Json.Nodes.JsonNode.Parse($"{{\"id\":\"{U3}\",\"organizacionId\":\"{O1}\",\"nombreAcceso\":\"usuario-tres\",\"nombre\":\"Secuestrado\",\"estado\":\"bloqueado\"}}")); } }),
            // m5: la sucursal hermana S1B no se modifica desde S1.
            ["sucursal hermana"] = b => Alterar(b, o => { if (o["sucursales"] is System.Text.Json.Nodes.JsonArray a) { foreach (var f in a.Where(f => f!["id"]!.GetValue<string>() == S1B)) { f!["nombre"] = "Hermana Secuestrada"; } } }),
            ["moneda de otra empresa"] = b => Alterar(b, o => { if (o["monedas"] is System.Text.Json.Nodes.JsonArray a) { a[0]!["empresaId"] = E3; } }),
        };
        var rechazados = 0;
        foreach (var (nombre, alterar) in alteraciones)
        {
            var bloques = propia.Select(alterar).ToList();
            if (bloques.Select(b => b.Contenido).SequenceEqual(propia.Select(b => b.Contenido)))
            {
                continue;
            }

            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarAsync(central, bloques));
            Assert.True(antes == await FotoAsync(central), nombre);
            rechazados++;
        }

        Assert.Equal(alteraciones.Count, rechazados);
        Assert.Equal(nombreDeTres, await central.ConsultarEscalarAsync<string>($"SELECT nombre FROM core_rol WHERE id = {Id(R3)}"));

        // La línea base legítima de la sucursal sigue pasando.
        await CargarAsync(central, propia);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_validar_rechaza_otra_empresa_filas_ajenas_y_claves_repetidas_dentro_del_mismo_bloque()
    {
        using var origen = await NuevoAsync();
        using var limpia = await NuevoAsync(sembrar: false);
        var version = await VersionAsync(origen);
        Task<IReadOnlyList<string>> Validar(EscenarioCore e, Action<System.Text.Json.Nodes.JsonObject> cambio) =>
            SeccionAsync(e, x => x.ValidarAsync(new BloqueDeVersion(version.Ambito, Alterar(new BloqueDeLineaBase("core", 1, version.Contenido), cambio).Contenido), CancellationToken.None));

        Assert.Empty(await Validar(origen, _ => { }));

        // m1: la empresa del bloque no es la de esta base, o una fila trae otra empresa.
        var otraEmpresa = await Validar(origen, o => o["empresas"]![0]!["id"] = "00000000-0000-7000-8000-00000b0000ff");
        Assert.Contains(otraEmpresa, m => m.StartsWith("core.version.otra_empresa", StringComparison.Ordinal));
        var filaAjena = await Validar(origen, o => o["roles"]![0]!["empresaId"] = E3);
        Assert.Contains(filaAjena, m => m.StartsWith("core.linea_base.otra_empresa: roles", StringComparison.Ordinal));

        // m3: dos roles del mismo bloque con el mismo nombre y distinto id chocan aunque la base no tenga ninguno.
        var repetida = await Validar(limpia, o => ((System.Text.Json.Nodes.JsonArray)o["roles"]!).Add(System.Text.Json.Nodes.JsonNode.Parse($"{{\"id\":\"{R2}\",\"empresaId\":\"{E1}\",\"nombre\":\"Rol Ficticio Uno\",\"esSemilla\":false}}")));
        Assert.Contains(repetida, m => m.StartsWith("core.version.clave_repetida: roles", StringComparison.Ordinal));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_K1_05_cargar_la_linea_base_en_el_central_reproduce_lo_exportado_sin_duplicar()
    {
        using var sucursal = await NuevoAsync();
        using var central = await NuevoAsync(sembrar: false);
        var bloques = await LineaBaseAsync(sucursal);

        await CargarAsync(central, bloques);
        var versionesDeFila = await central.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_usuario") + await central.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_serie_folio");
        await CargarAsync(central, bloques);

        Assert.Equal(bloques.Select(b => b.Contenido), (await LineaBaseAsync(central)).Select(b => b.Contenido));
        Assert.Equal(2, await central.ContarAsync("core_usuario WHERE nombre_acceso IN ('ana-ficticia', 'beto-ficticio')"));
        Assert.Equal(2, await central.ContarAsync("core_asignacion_rol"));
        Assert.Equal(2, await central.ContarAsync("core_serie_folio WHERE empresa_id = " + Id(E1)));
        Assert.Equal(versionesDeFila, await central.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_usuario") + await central.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_serie_folio"));
        Assert.Equal(0, await central.ContarAsync("core_usuario WHERE resumen_contrasena <> 'sin-contrasena'"));

        var totalesSucursal = await ExportadorAsync(sucursal, x => x.TotalesAsync(Guid.Parse(S1), DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None));
        var totalesCentral = await ExportadorAsync(central, x => x.TotalesAsync(Guid.Parse(S1), DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None));
        Assert.Equal(totalesSucursal.Totales.OrderBy(t => t.Key), totalesCentral.Totales.OrderBy(t => t.Key));
        Assert.Equal(2m, totalesSucursal.Totales["usuarios"]);
        Assert.Equal(2m, totalesSucursal.Totales["series"]);
        Assert.Equal(6m, totalesSucursal.Totales["foliosEmitidos"]);
        Assert.Equal(2m, totalesSucursal.Totales["sucursales"]);

        // Una diferencia se ve: un usuario de más en el central cambia el total.
        await SqlAsync(central, [$"UPDATE core_serie_folio SET folios_emitidos = folios_emitidos + 1 WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000004000001')"]);
        Assert.Equal(7m, (await ExportadorAsync(central, x => x.TotalesAsync(Guid.Parse(S1), DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None))).Totales["foliosEmitidos"]);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_K1_06_activar_la_version_crea_usuarios_sin_contrasena_conserva_las_existentes_y_no_repite_cambios()
    {
        using var central = await NuevoAsync();
        var version = await VersionAsync(central);

        using var limpia = await NuevoAsync(sembrar: false);
        await ActivarAsync(limpia, version);
        Assert.Equal(2, await limpia.ContarAsync("core_usuario WHERE nombre_acceso IN ('ana-ficticia', 'beto-ficticio')"));
        Assert.Equal(0, await limpia.ContarAsync("core_usuario WHERE resumen_contrasena <> 'sin-contrasena'"));
        Assert.Equal(version.Contenido, (await VersionAsync(limpia)).Contenido);
        var filas = await limpia.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_usuario") + await limpia.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_rol")
            + await limpia.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_sucursal") + await limpia.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_parametro_valor");
        await ActivarAsync(limpia, version);
        Assert.Equal(filas, await limpia.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_usuario") + await limpia.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_rol")
            + await limpia.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_sucursal") + await limpia.ConsultarEscalarAsync<long>("SELECT SUM(version) FROM core_parametro_valor"));

        // Una sucursal que ya tiene al usuario: conserva su contraseña, sus intentos y su bloqueo; lo que cambia el central sí llega; lo que el central quitó se quita.
        using var conUsuario = await NuevoAsync();
        await SqlAsync(central, [$"UPDATE core_usuario SET nombre = 'Ana Ficticia Cambiada' WHERE id = {Id(U1)}", $"DELETE FROM core_asignacion_rol WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-00000f000002')"]);
        await SqlAsync(conUsuario, ["INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), {Id(R1)}, id, NULL, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = 'core.sucursal.administrar'"]);
        await ActivarAsync(conUsuario, await VersionAsync(central));

        Assert.Equal(Hash, await conUsuario.ConsultarEscalarAsync<string>($"SELECT resumen_contrasena FROM core_usuario WHERE id = {Id(U1)}"));
        Assert.Equal(3, await conUsuario.ConsultarEscalarAsync<int>($"SELECT intentos_fallidos FROM core_usuario WHERE id = {Id(U1)}"));
        Assert.Equal(1, await conUsuario.ConsultarEscalarAsync<int>($"SELECT COUNT(*) FROM core_usuario WHERE id = {Id(U1)} AND bloqueado_hasta IS NOT NULL"));
        Assert.Equal("Ana Ficticia Cambiada", await conUsuario.ConsultarEscalarAsync<string>($"SELECT nombre FROM core_usuario WHERE id = {Id(U1)}"));
        Assert.Equal(0, await conUsuario.ContarAsync("core_asignacion_rol WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-00000f000002')"));
        Assert.Equal(2, await conUsuario.ContarAsync("core_rol_permiso WHERE rol_id = " + Id(R1)));
        Assert.Equal(1, await conUsuario.ContarAsync("core_usuario WHERE id = " + Id(U3)));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_K1_07_validar_devuelve_los_motivos_y_ignora_lo_de_otra_seccion()
    {
        using var central = await NuevoAsync();
        using var destino = await NuevoAsync(sembrar: false);
        var bueno = await VersionAsync(central);
        Task<IReadOnlyList<string>> Validar(string contenido, EscenarioCore donde) => SeccionAsync(donde, x => x.ValidarAsync(new BloqueDeVersion("empresa", contenido), CancellationToken.None));

        Assert.Empty(await Validar(bueno.Contenido, destino));
        Assert.Empty(await Validar("{\"formato\":1,\"seccion\":\"cat\",\"productos\":[]}", destino));
        Assert.Contains("core.version.formato_no_soportado", await Validar(bueno.Contenido.Replace("\"formato\":1", "\"formato\":2", StringComparison.Ordinal), destino));
        Assert.Contains(await Validar("no es json", destino), m => m.StartsWith("core.version.formato_invalido", StringComparison.Ordinal));
        Assert.Contains(await Validar(bueno.Contenido.Replace("core.usuario.administrar", "core.permiso.inventado", StringComparison.Ordinal), destino), m => m == "core.version.permiso_desconocido: core.permiso.inventado");
        Assert.Contains(await Validar(bueno.Contenido.Replace("core.avisos.dias_leidos", "core.parametro.inventado", StringComparison.Ordinal), destino), m => m.StartsWith("core.version.parametro_desconocido", StringComparison.Ordinal));
        Assert.Contains(await Validar(bueno.Contenido.Replace("\"rolId\":\"" + R1, "\"rolId\":\"00000000-0000-7000-8000-00000d0000ff", StringComparison.Ordinal), destino), m => m.StartsWith("core.version.referencia_falta", StringComparison.Ordinal));
        Assert.Contains(await Validar(bueno.Contenido.Replace("\"nombre\":\"Ana Ficticia\"", "\"nombre\":\"Ana Ficticia\",\"resumenContrasena\":\"x\"", StringComparison.Ordinal), destino), m => m.StartsWith("core.version.dato_secreto", StringComparison.Ordinal));
        Assert.Contains(await Validar(bueno.Contenido.Replace("\"estado\":\"activo\"}", "\"estado\":\"activo\",\"token\":\"x\"}", StringComparison.Ordinal), destino), m => m.StartsWith("core.version.dato_secreto", StringComparison.Ordinal));

        // Clave que ya usa otra fila de la sucursal con otro identificador: la activación fallaría, se avisa antes.
        using var conflicto = await NuevoAsync(sembrar: false);
        await SqlAsync(conflicto, [
            $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Organización Ficticia Uno', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, activo, creado_en) VALUES ({Id(E1)}, {Id(O1)}, 'Empresa Ficticia Uno', 'AAA010101AAA', 'MXN', 'America/Mexico_City', 1, 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, estado, creado_en) VALUES (UUID_TO_BIN('00000000-0000-7000-8000-0000000000aa'), {Id(E1)}, 'S1', 'Otra con el mismo código', 'activa', UTC_TIMESTAMP(3))",
        ]);
        Assert.Contains(await Validar(bueno.Contenido, conflicto), m => m == "core.version.clave_repetida: sucursales S1");
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_K1_08_no_se_publica_con_el_mismo_prefijo_en_dos_sucursales_de_la_empresa()
    {
        using var e = await NuevoAsync();
        _ = await VersionAsync(e); // A en S1 y A en otra empresa, B en S1B, y prefijos vacíos: sin conflicto.

        await SqlAsync(e, [$"UPDATE core_serie_folio SET prefijo = 'A' WHERE id = UUID_TO_BIN('00000000-0000-7000-8000-000004000002')"]);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => VersionAsync(e));
        Assert.StartsWith("core.serie.prefijo_repetido", error.Message, StringComparison.Ordinal);
        Assert.Contains("venta:A", error.Message, StringComparison.Ordinal);
        _ = await VersionAsync(e, E3); // La otra empresa publica con su prefijo A sin problema.
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_SYN_K1_09_dos_organizaciones_pueden_llamarse_igual_en_la_base()
    {
        using var e = await NuevoAsync(sembrar: false);

        await SqlAsync(e, [
            $"INSERT INTO core_organizacion (id, nombre, activo, creado_en) VALUES ({Id(O1)}, 'Mismo Nombre Ficticio', 1, UTC_TIMESTAMP(3)), ({Id(O2)}, 'Mismo Nombre Ficticio', 1, UTC_TIMESTAMP(3))",
        ]);

        Assert.Equal(2, await e.ContarAsync("core_organizacion WHERE nombre = 'Mismo Nombre Ficticio'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_T6_08_la_zona_de_la_sucursal_viaja_en_la_linea_base_y_en_la_version_sin_duplicar_y_cambia_la_huella()
    {
        using var origen = await NuevoAsync();
        var versionSinZona = await VersionAsync(origen);
        await SqlAsync(origen, [$"UPDATE core_sucursal SET zona_horaria = 'America/Bogota' WHERE id = {Id(S1B)}"]);

        var bloques = await LineaBaseAsync(origen);
        var version = await VersionAsync(origen);

        // Solo la sucursal con zona propia la lleva; la otra hereda (propiedad ausente).
        Assert.Contains("\"codigo\":\"S1B\",\"nombre\":\"Sucursal Uno B\",\"zonaHoraria\":\"America/Bogota\"", string.Join("\n", bloques.Select(b => b.Contenido)));
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(version.Contenido, "zonaHoraria\":\"America/Bogota"));
        Assert.NotEqual(versionSinZona.Contenido, version.Contenido);

        using var central = await NuevoAsync(sembrar: false);
        await CargarAsync(central, bloques);
        await CargarAsync(central, bloques);
        Assert.Equal(bloques.Select(b => b.Contenido), (await LineaBaseAsync(central)).Select(b => b.Contenido));
        Assert.Equal("America/Bogota", await central.ConsultarEscalarAsync<string>($"SELECT zona_horaria FROM core_sucursal WHERE id = {Id(S1B)}"));
        Assert.Equal(0, await central.ContarAsync($"core_sucursal WHERE id = {Id(S1)} AND zona_horaria IS NOT NULL"));
        Assert.Equal(1, await central.ConsultarEscalarAsync<long>($"SELECT version FROM core_sucursal WHERE id = {Id(S1B)}"));

        using var limpia = await NuevoAsync(sembrar: false);
        await ActivarAsync(limpia, version);
        Assert.Equal("America/Bogota", await limpia.ConsultarEscalarAsync<string>($"SELECT zona_horaria FROM core_sucursal WHERE id = {Id(S1B)}"));
        Assert.Equal(0, await limpia.ContarAsync($"core_sucursal WHERE id = {Id(S1)} AND zona_horaria IS NOT NULL"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_T6_08_un_bloque_sin_zona_hereda_y_una_zona_que_no_es_iana_se_rechaza()
    {
        using var origen = await NuevoAsync();
        var version = await VersionAsync(origen);
        Task<IReadOnlyList<string>> Validar(Action<System.Text.Json.Nodes.JsonObject> cambio) =>
            SeccionAsync(origen, x => x.ValidarAsync(new BloqueDeVersion(version.Ambito, Alterar(new BloqueDeLineaBase("core", 1, version.Contenido), cambio).Contenido), CancellationToken.None));

        Assert.Empty(await Validar(_ => { }));
        Assert.Empty(await Validar(o => o["sucursales"]![0]!.AsObject().Remove("zonaHoraria")));
        var invalida = await Validar(o => o["sucursales"]![0]!["zonaHoraria"] = "No/Existe");
        Assert.Contains(invalida, m => m.StartsWith("core.sucursal.zona_invalida", StringComparison.Ordinal));
    }

    private const string CodigoParametroDeOrganizacion = "core.avisos.dias_leidos";

    private static BloqueDeVersion SinParametrosDeOrganizacion(BloqueDeVersion v) =>
        new(v.Ambito, Alterar(new BloqueDeLineaBase("core", 1, v.Contenido), o =>
        {
            var parametros = (System.Text.Json.Nodes.JsonArray)o["parametros"]!;
            foreach (var p in parametros.Where(p => p!["nivel"]!.GetValue<string>() == "organizacion").ToList())
            {
                _ = parametros.Remove(p);
            }
        }).Contenido);

    [Fact(Timeout = 280_000)]
    public async Task AC_SYN_M4_01_solo_la_empresa_duena_escribe_la_organizacion_con_bitacora_y_sin_repetir()
    {
        using var origen = await NuevoAsync();
        using var central = await NuevoAsync(sembrar: false);
        await CargarAsync(central, await LineaBaseAsync(origen));
        Assert.Equal(E1, (await central.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(empresa_duena_id) FROM core_organizacion")).ToLowerInvariant());
        Assert.Equal(1, await central.ContarAsync("core_bitacora WHERE entidad = 'organizacion' AND accion = 'sincronizar'"));

        await SqlAsync(origen, [$"UPDATE core_organizacion SET nombre = 'Organización Renombrada' WHERE id = {Id(O1)}"]);
        var bloques = await LineaBaseAsync(origen);
        await CargarAsync(central, bloques);
        await CargarAsync(central, bloques);

        Assert.Equal("Organización Renombrada", await central.ConsultarEscalarAsync<string>($"SELECT nombre FROM core_organizacion WHERE id = {Id(O1)}"));
        Assert.Equal(2, await central.ContarAsync("core_bitacora WHERE entidad = 'organizacion' AND accion = 'sincronizar'"));
        Assert.Equal(1, await central.ContarAsync("core_bitacora WHERE entidad = 'organizacion' AND valores_anteriores LIKE '%Organización Ficticia Uno%' AND valores_nuevos LIKE '%Organización Renombrada%'"));
    }

    [Fact(Timeout = 280_000)]
    public async Task AC_SYN_M4_02_una_empresa_hermana_no_dueña_no_cambia_la_organizacion_ni_sus_parametros()
    {
        using var origen = await NuevoAsync();
        using var central = await NuevoAsync(sembrar: false);
        await CargarAsync(central, await LineaBaseAsync(origen));

        // Con lo mismo que guarda el central, la hermana (E3, misma organización) se carga y no toca esas filas.
        var versionDeLaDuena = await ContarAsync(central, "core_organizacion");
        await CargarAsync(central, await LineaBaseAsync(origen, E3, S3), O1, E3, S3);
        Assert.Equal(1, await central.ContarAsync("core_organizacion"));
        Assert.Equal(E1, (await central.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(empresa_duena_id) FROM core_organizacion")).ToLowerInvariant());
        Assert.Equal(1, versionDeLaDuena);
        Assert.Equal(1, await central.ConsultarEscalarAsync<int>($"SELECT version FROM core_organizacion WHERE id = {Id(O1)}"));

        // Con otro nombre o con otro valor de parámetro de organización: rechazo y nada se escribe.
        await SqlAsync(origen, [$"UPDATE core_organizacion SET nombre = 'Intento de la Hermana' WHERE id = {Id(O1)}"]);
        var conNombre = await LineaBaseAsync(origen, E3, S3);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => CargarAsync(central, conNombre, O1, E3, S3));
        Assert.Contains("organizacion_ajena", ex.ToString(), StringComparison.Ordinal);
        Assert.Equal("Organización Ficticia Uno", await central.ConsultarEscalarAsync<string>($"SELECT nombre FROM core_organizacion WHERE id = {Id(O1)}"));

        await SqlAsync(origen, [$"UPDATE core_organizacion SET nombre = 'Organización Ficticia Uno' WHERE id = {Id(O1)}",
            $"UPDATE core_parametro_valor SET valor = '99' WHERE nivel = 'organizacion' AND nivel_id = {Id(O1)}"]);
        var conParametro = await LineaBaseAsync(origen, E3, S3);
        var ex2 = await Assert.ThrowsAnyAsync<Exception>(() => CargarAsync(central, conParametro, O1, E3, S3));
        Assert.Contains("organizacion_ajena", ex2.ToString(), StringComparison.Ordinal);
        Assert.Equal("7", await central.ConsultarEscalarAsync<string>($"SELECT valor FROM core_parametro_valor WHERE nivel = 'organizacion' AND nivel_id = {Id(O1)}"));
    }

    [Fact(Timeout = 280_000)]
    public async Task AC_SYN_M4_06_la_carga_lee_la_duena_bloqueando_la_fila_de_la_organizacion_y_espera_a_quien_la_tiene()
    {
        using var origen = await NuevoAsync();
        using var central = await NuevoAsync(sembrar: false);
        await CargarAsync(central, await LineaBaseAsync(origen));
        var hermana = await LineaBaseAsync(origen, E3, S3);
        await CargarAsync(central, hermana, O1, E3, S3);
        // Un cambio en la sucursal de la hermana, para que la segunda carga no se salte por repetida.
        await SqlAsync(origen, [$"UPDATE core_sucursal SET nombre = 'Sucursal Tres Renombrada' WHERE id = {Id(S3)}"]);
        hermana = await LineaBaseAsync(origen, E3, S3);

        // Otra transacción tiene la fila de la organización (como una carga en curso de otra empresa). La hermana ya está cargada y no es dueña: no escribe esa fila,
        // así que solo espera si LEE la dueña bloqueando (con una lectura sin bloqueo terminaría de inmediato).
        await using var conexion = new MySqlConnection(central.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        await using (var bloqueo = new MySqlCommand($"SELECT empresa_duena_id FROM core_organizacion WHERE id = {Id(O1)} FOR UPDATE", conexion, transaccion))
        {
            _ = await bloqueo.ExecuteScalarAsync();
        }

        var carga = CargarAsync(central, hermana, O1, E3, S3);
        var terminoSola = await Task.WhenAny(carga, Task.Delay(TimeSpan.FromSeconds(4))) == carga;
        Assert.False(terminoSola, "La carga no esperó la fila bloqueada de la organización: lee la dueña sin bloquear. " + (carga.IsFaulted ? carga.Exception!.GetBaseException().Message : "terminó sin error"));

        await transaccion.CommitAsync();
        await carga.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(E1, (await central.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(empresa_duena_id) FROM core_organizacion")).ToLowerInvariant());
    }

    private static Task<long> ContarAsync(EscenarioCore e, string tabla) => e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla}");

    [Fact(Timeout = 280_000)]
    public async Task AC_SYN_M4_03_04_la_version_de_una_hermana_se_rechaza_si_difiere_y_no_borra_parametros_de_organizacion()
    {
        using var origen = await NuevoAsync();
        using var central = await NuevoAsync(sembrar: false);
        await CargarAsync(central, await LineaBaseAsync(origen));
        await CargarAsync(central, await LineaBaseAsync(origen, E3, S3), O1, E3, S3);

        // M4-04: la hermana sin esos parámetros en su bloque los deja como están (solo la dueña reemplaza).
        var hermana = await VersionAsync(origen, E3);
        await ActivarAsync(central, SinParametrosDeOrganizacion(hermana));
        Assert.Equal(1, await central.ContarAsync($"core_parametro_valor WHERE nivel = 'organizacion' AND nivel_id = {Id(O1)}"));

        // M4-03: con otro valor se rechaza; la dueña lo aplica con bitácora.
        await SqlAsync(origen, [$"UPDATE core_parametro_valor SET valor = '8' WHERE nivel = 'organizacion' AND nivel_id = {Id(O1)}"]);
        var deLaHermana = await VersionAsync(origen, E3);
        var deLaDuena = await VersionAsync(origen, E1);
        var motivosHermana = await SeccionAsync(central, x => x.ValidarAsync(deLaHermana, CancellationToken.None));
        Assert.Contains(motivosHermana, m => m.StartsWith("core.version.organizacion_ajena: parametro " + CodigoParametroDeOrganizacion, StringComparison.Ordinal));
        Assert.DoesNotContain(await SeccionAsync(central, x => x.ValidarAsync(deLaDuena, CancellationToken.None)), m => m.Contains("organizacion_ajena", StringComparison.Ordinal));

        await ActivarAsync(central, deLaDuena);
        Assert.Equal("8", await central.ConsultarEscalarAsync<string>($"SELECT valor FROM core_parametro_valor WHERE nivel = 'organizacion' AND nivel_id = {Id(O1)}"));
        Assert.Equal(1, await central.ContarAsync("core_bitacora WHERE entidad = 'parametro_organizacion' AND valores_anteriores LIKE '%\"7\"%' AND valores_nuevos LIKE '%\"8\"%'"));
    }
}
