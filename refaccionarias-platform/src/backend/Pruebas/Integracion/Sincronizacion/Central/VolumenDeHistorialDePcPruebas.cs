using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-775 (volumen del historial de una PC; SPEC-SYN-003 §6, DEC-292): <c>GET /pcs/{id}/historial</c> con un año de datos de una sucursal grande
/// (100 PCs, 20 000 órdenes, 50 000 accesos, 2 000 rechazos, y 20 000 órdenes de otra sucursal como ruido). Umbral: 1 s por página (mejor de 3 intentos tras un
/// calentamiento), la misma clase que NFR-REN-01. Literales propios (L4); datos ficticios. Sin migraciones: solo mide.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeHistorialDePcPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const double UmbralMs = 1000;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid E1 = EscenarioDeSesion.EmpresaId;
    private static readonly Guid Usuario = Guid.Parse("00000000-0000-7000-8000-000000775d01");
    private static readonly DateTimeOffset Ref = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private const long BasePc = 0x7750_0000;
    private const long BaseOrdenes = 0x1000_0000;
    private const long BaseOrdenesAjenas = 0x2000_0000;
    private const long BaseAccesos = 0x3000_0000;
    private const long BaseSesiones = 0x3800_0000;
    private const long BaseRechazos = 0x4000_0000;
    private const long BaseExplicitos = 0x5000_0000;

    private sealed record Esperado(string Id, DateTimeOffset Ocurrio, string Clase);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Fecha(DateTimeOffset f) => $"'{f.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'";

    private static Guid IdDe(long n) => Guid.Parse($"00000000-0000-7000-8000-{n:x12}");

    /// <summary>Id en SQL con la misma forma que <see cref="IdDe"/>, a partir de una expresión numérica.</summary>
    private static string IdSql(string expresion) => $"UNHEX(CONCAT('0000000000007000', '8000', LPAD(HEX({expresion}), 12, '0')))";

    private static string TextoDeIdSql(string expresion) => $"LOWER(CONCAT('00000000-0000-7000-8000-', LPAD(HEX({expresion}), 12, '0')))";

    private static string Numeros(long cuantos)
    {
        const string digitos = "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";
        return "(SELECT t0.d + 10 * t1.d + 100 * t2.d + 1000 * t3.d + 10000 * t4.d AS n FROM "
            + $"{digitos} t0 CROSS JOIN {digitos} t1 CROSS JOIN {digitos} t2 CROSS JOIN {digitos} t3 CROSS JOIN {digitos} t4) x WHERE x.n < {cuantos}";
    }

    private static string HaceSegundos(string expresion) => $"DATE_SUB({Fecha(Ref)}, INTERVAL ({expresion}) SECOND)";

    private static readonly string[] Estados = ["pendiente", "ejecutada", "rechazada", "cancelada", "vencida"];

    /// <summary>
    /// Siembra la sucursal medida. La PC medida (P0) tiene 200 elementos: 80 accesos (uno por hora), 20 rechazos y 100 órdenes; diez de ellas comparten una misma fecha
    /// que cae en el elemento 46 a 55, de modo que el corte de la primera página (50) queda dentro del empate. Devuelve lo esperado de P0, ya ordenado.
    /// </summary>
    private static async Task<List<Esperado>> SembrarAsync(EscenarioCentral c)
    {
        var pc0 = IdDe(BasePc);
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en, version) "
            + $"VALUES ({Bin(pc0)}, {Bin(E1)}, {Bin(S1)}, 'caja-775-0', 'caja', 'revocada', NULL, {Fecha(Ref.AddDays(-400))}, {Fecha(Ref.AddDays(-400))}, 2)");

        var esperados = new List<Esperado>();
        var accesos = new List<string>();
        var rechazos = new List<string>();
        var ordenes = new List<string>();
        var n = BaseExplicitos;
        for (var i = 0; i < 80; i++)
        {
            var id = IdDe(n++);
            var cuando = Ref.AddHours(-i);
            var motivo = i % 3 == 0 ? "NULL" : "'credenciales'";
            var resultado = i % 3 == 0 ? "iniciada" : "rechazada";
            accesos.Add($"({Bin(id)}, {Bin(E1)}, {Bin(S1)}, {Bin(pc0)}, {Bin(IdDe(n++))}, {Bin(Usuario)}, '{resultado}', {motivo}, {Fecha(cuando)}, {Fecha(cuando)})");
            esperados.Add(new(id.ToString(), cuando, "sesion"));
        }

        for (var j = 0; j < 20; j++)
        {
            var id = IdDe(n++);
            var cuando = Ref.AddDays(-4).AddHours(-j);
            rechazos.Add($"({Bin(id)}, {Bin(E1)}, {Bin(S1)}, {Bin(pc0)}, 'suspendida', {Fecha(cuando)}, {Fecha(cuando.AddMinutes(40))}, 7, {Fecha(cuando)})");
            esperados.Add(new(id.ToString(), cuando, "rechazo"));
        }

        for (var g = 0; g < 10; g++)
        {
            // Grupo 0: diez órdenes con la misma fecha entre el acceso 44 (hace 44 h) y el 45 (hace 45 h). Los demás grupos: un día distinto cada uno.
            var cuando = g == 0 ? Ref.AddHours(-44).AddMinutes(-30) : Ref.AddDays(-10 - g * 30);
            for (var k = 0; k < 10; k++)
            {
                var id = IdDe(n++);
                ordenes.Add($"({Bin(id)}, {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(E1)}, {Bin(S1)}, 'suspenderPc', JSON_OBJECT('dispositivoId', '{pc0}'), "
                    + $"{Bin(Usuario)}, {Fecha(cuando.AddDays(3))}, '{Estados[(g * 10 + k) % Estados.Length]}', 'detalle', {Fecha(cuando)})");
                esperados.Add(new(id.ToString(), cuando, "orden"));
            }
        }

        const string columnasDeAcceso = "(id, empresa_id, sucursal_id, dispositivo_id, sesion_id, usuario_id, resultado, motivo, ocurrio, recibido_en)";
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_acceso_de_sucursal {columnasDeAcceso} VALUES {string.Join(", ", accesos)}");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO syn_pc_rechazo_recibido (id, empresa_id, sucursal_id, dispositivo_id, motivo, primera, ultima, cuantas, recibido_en) VALUES {string.Join(", ", rechazos)}");
        const string columnasDeOrden = "(id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, detalle, creado_en)";
        _ = await c.EjecutarSqlAsync($"INSERT INTO syn_orden {columnasDeOrden} VALUES {string.Join(", ", ordenes)}");

        // Volumen: 19 900 órdenes en las otras 99 PCs (más las 100 de P0 = 20 000), 20 000 de otra sucursal repartidas entre las 100 PCs (200 son de P0),
        // 50 000 accesos y 2 000 rechazos, todo a lo largo de un año (31 536 000 s).
        var org = Bin(EscenarioDeSesion.OrganizacionId);
        var estado = "ELT(1 + x.n % 4, 'pendiente', 'ejecutada', 'rechazada', 'cancelada')";
        var segundos = "(x.n * 7919) % 31536000";
        string Orden(long baseId, string sucursal, string pc) =>
            $"INSERT INTO syn_orden {columnasDeOrden} SELECT {IdSql($"{baseId} + x.n")}, {org}, {Bin(E1)}, {sucursal}, 'suspenderPc', "
            + $"JSON_OBJECT('dispositivoId', {TextoDeIdSql($"{BasePc} + {pc}")}), {Bin(Usuario)}, DATE_ADD({HaceSegundos(segundos)}, INTERVAL 3 DAY), {estado}, 'detalle', {HaceSegundos(segundos)} ";
        _ = await c.EjecutarSqlAsync(Orden(BaseOrdenes, Bin(S1), "1 + x.n % 99") + $"FROM {Numeros(19_900)}");
        _ = await c.EjecutarSqlAsync(Orden(BaseOrdenesAjenas, Bin(EscenarioDeSesion.OtraSucursalId), "x.n % 100") + $"FROM {Numeros(20_000)}");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_acceso_de_sucursal {columnasDeAcceso} SELECT {IdSql($"{BaseAccesos} + x.n")}, {Bin(E1)}, {Bin(S1)}, {IdSql($"{BasePc} + 1 + x.n % 99")}, "
            + $"{IdSql($"{BaseSesiones} + x.n")}, NULL, ELT(1 + x.n % 3, 'iniciada', 'cerrada', 'rechazada'), IF(x.n % 3 = 0, NULL, 'credenciales'), "
            + $"{HaceSegundos("(x.n * 6151) % 31536000")}, {HaceSegundos("(x.n * 6151) % 31536000")} FROM {Numeros(50_000)}");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO syn_pc_rechazo_recibido (id, empresa_id, sucursal_id, dispositivo_id, motivo, primera, ultima, cuantas, recibido_en) "
            + $"SELECT {IdSql($"{BaseRechazos} + x.n")}, {Bin(E1)}, {Bin(S1)}, {IdSql($"{BasePc} + 1 + x.n % 99")}, ELT(1 + x.n % 2, 'suspendida', 'revocada'), "
            + $"{HaceSegundos("(x.n * 4673) % 31536000")}, {HaceSegundos("(x.n * 4673) % 31536000 - 2400")}, 3, {HaceSegundos("(x.n * 4673) % 31536000")} FROM {Numeros(2_000)}");

        // Orden total propio (L4): fecha descendente y, con la misma fecha, el texto del id descendente (en este formato es el orden de BINARY(16)).
        return [.. esperados.OrderByDescending(x => x.Ocurrio).ThenByDescending(x => x.Id, StringComparer.Ordinal)];
    }

    private static async Task<NavegadorDePortal> DuenoAsync(EscenarioCentral c)
    {
        const string correo = "dueno.775@ficticia.invalid";
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    /// <summary>Pide la página, la mide (un calentamiento y el mejor de 3) y devuelve el cuerpo de la última respuesta.</summary>
    private async Task<(double Ms, JsonElement Cuerpo)> MedirAsync(NavegadorDePortal n, string ruta, string nombre)
    {
        _ = await n.EnviarAsync("GET", ruta);
        var mejor = double.MaxValue;
        JsonElement cuerpo = default;
        for (var i = 0; i < 3; i++)
        {
            var reloj = Stopwatch.StartNew();
            var r = await n.EnviarAsync("GET", ruta);
            reloj.Stop();
            Assert.True(r.Estado == HttpStatusCode.OK, $"{(int)r.Estado} {r.Cuerpo}");
            mejor = Math.Min(mejor, reloj.Elapsed.TotalMilliseconds);
            cuerpo = r.Cuerpo;
        }

        salida.WriteLine($"{nombre}: mejor de 3 = {mejor:0.0} ms (umbral {UmbralMs:0} ms)");
        return (mejor, cuerpo);
    }

    private static IEnumerable<string?> Ids(JsonElement cuerpo) => cuerpo.GetProperty("elementos").EnumerateArray().Select(e => e.GetProperty("id").GetString());

    [Fact(Timeout = 540_000)]
    public async Task IT775_1_dos_paginas_de_50_de_una_pc_con_200_elementos_tardan_1_s_o_menos_en_orden_total_sin_repetidos_ni_huecos()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var esperados = await SembrarAsync(c);
        Assert.Equal(200, esperados.Count);
        var n = await DuenoAsync(c);
        var pc = IdDe(BasePc);

        var (ms1, pagina1) = await MedirAsync(n, $"/pcs/{pc}/historial?tamano=50", "página 1");
        var siguiente = pagina1.GetProperty("siguiente").GetString();
        Assert.NotNull(siguiente);
        var (ms2, pagina2) = await MedirAsync(n, $"/pcs/{pc}/historial?tamano=50&antesDe={Uri.EscapeDataString(siguiente)}", "página 2");

        // El corte de la primera página cae dentro del empate de 10 órdenes con la misma fecha (L4: lo esperado sale de la siembra, no del código).
        Assert.Equal(esperados.Take(100).Select(x => x.Id), Ids(pagina1).Concat(Ids(pagina2)));
        Assert.Equal(50, Ids(pagina1).Count());
        Assert.Equal(50, Ids(pagina2).Count());
        Assert.True(ms1 <= UmbralMs, $"Página 1: {ms1:0.0} ms > {UmbralMs:0} ms");
        Assert.True(ms2 <= UmbralMs, $"Página 2: {ms2:0.0} ms > {UmbralMs:0} ms");
    }

    [Fact(Timeout = 540_000)]
    public async Task IT775_2_tamano_200_tarda_1_s_o_menos_sin_elementos_de_la_otra_sucursal_y_tamano_mayor_da_422()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var esperados = await SembrarAsync(c);
        var n = await DuenoAsync(c);
        var pc = IdDe(BasePc);

        var (ms, cuerpo) = await MedirAsync(n, $"/pcs/{pc}/historial?tamano=200", "tamano=200");
        Assert.Equal(esperados.Select(x => x.Id), Ids(cuerpo));
        Assert.Equal(JsonValueKind.Null, cuerpo.GetProperty("siguiente").ValueKind);
        var ajenas = await c.EscalarAsync($"SELECT COUNT(*) FROM syn_orden WHERE sucursal_id = {Bin(EscenarioDeSesion.OtraSucursalId)}");
        Assert.Equal(20_000L, Convert.ToInt64(ajenas, System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(ms <= UmbralMs, $"tamano=200: {ms:0.0} ms > {UmbralMs:0} ms");

        // El máximo sigue siendo 200 (M3).
        foreach (var tamano in new[] { 201, 500 })
        {
            var r = await n.EnviarAsync("GET", $"/pcs/{pc}/historial?tamano={tamano}");
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"tamano={tamano}: {(int)r.Estado} {r.Cuerpo}");
            Assert.Equal("syn.datos_invalidos", r.Cuerpo.GetProperty("codigo").GetString());
        }
    }

    [Fact(Timeout = 540_000)]
    public async Task IT775_3_registra_el_explain_de_la_consulta_de_ordenes_y_solo_ve_las_de_su_sucursal()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        _ = await SembrarAsync(c);
        var pc = IdDe(BasePc);

        // La misma consulta de órdenes de HistorialDePc.cs (primera página, sin cursor), con los valores en el texto.
        var consulta = "SELECT o.id, o.creado_en, o.estado, o.detalle, o.solicitada_por, o.tipo FROM syn_orden o "
            + $"WHERE o.empresa_id = {Bin(E1)} AND o.sucursal_id = {Bin(S1)} AND LOWER(JSON_UNQUOTE(JSON_EXTRACT(o.cuerpo, '$.dispositivoId'))) = '{pc}' "
            + "ORDER BY o.creado_en DESC, o.id DESC LIMIT 51";
        await using var conexion = new MySqlConnection(c.Cadena);
        await conexion.OpenAsync();
        var texto = new StringBuilder("EXPLAIN de la consulta de órdenes:\n");
        await using (var explain = new MySqlCommand("EXPLAIN " + consulta, conexion))
        await using (var lector = await explain.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                for (var i = 0; i < lector.FieldCount; i++)
                {
                    _ = texto.Append(lector.GetName(i)).Append('=').Append(lector.IsDBNull(i) ? "NULL" : lector.GetValue(i)).Append("; ");
                }

                _ = texto.AppendLine();
            }
        }

        await using (var analiza = new MySqlCommand("EXPLAIN ANALYZE " + consulta, conexion))
        {
            _ = texto.Append("EXPLAIN ANALYZE:\n").Append(Convert.ToString(await analiza.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        }

        salida.WriteLine(texto.ToString());
        Assert.Contains("syn_orden", texto.ToString(), StringComparison.Ordinal);

        // M1: el filtro por sucursal deja fuera las 200 órdenes de P0 sembradas en la otra sucursal.
        var propias = await c.EscalarAsync($"SELECT COUNT(*) FROM syn_orden o WHERE o.empresa_id = {Bin(E1)} AND o.sucursal_id = {Bin(S1)} AND LOWER(JSON_UNQUOTE(JSON_EXTRACT(o.cuerpo, '$.dispositivoId'))) = '{pc}'");
        Assert.Equal(100L, Convert.ToInt64(propias, System.Globalization.CultureInfo.InvariantCulture));
        var n = await DuenoAsync(c);
        var r = await n.EnviarAsync("GET", $"/pcs/{pc}/historial?tamano=200");
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(100, r.Cuerpo.GetProperty("elementos").EnumerateArray().Count(e => e.GetProperty("clase").GetString() == "orden"));
    }
}
