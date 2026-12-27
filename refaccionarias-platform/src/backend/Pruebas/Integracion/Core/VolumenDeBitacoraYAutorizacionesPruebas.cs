using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>Un <c>Fact</c> que sale como omitido si no se pide la medición con <c>PLATAFORMA_VOLUMEN_CORE=1</c> (no en la CI).</summary>
public sealed class PruebaDeVolumenDeCoreAttribute : FactAttribute
{
    public PruebaDeVolumenDeCoreAttribute()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_CORE") != "1")
        {
            Skip = "Medición de volumen: solo con PLATAFORMA_VOLUMEN_CORE=1.";
        }
    }
}

/// <summary>
/// IT-1042 (BR-CORE-001, BR-CORE-003, BR-CORE-004): volumen de <c>GET /core/bitacora</c> y de la bandeja <c>GET /core/autorizaciones</c>.
/// Supuesto técnico para medir, no dato del cliente: en doce meses, 1,000,000 de registros de bitácora de la empresa (10 usuarios, 40 entidades)
/// y 100,000 de otra, y 50,000 autorizaciones (2,000 pendientes) en tres sucursales. No hay cifra de tiempo aprobada: se mide y se anota;
/// 2,000 ms es solo la referencia declarada en la ficha. Los conteos esperados salen de SQL propio de la prueba y los planes, del SQL que
/// el producto mandó de verdad en la petición. Datos ficticios.
/// </summary>
public sealed class VolumenDeBitacoraYAutorizacionesPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int FilasPropias = 1_000_000;
    private const int FilasAjenas = 100_000;
    private const int Lote = 50_000;
    private const int Repeticiones = 5;
    private const int PlazoEnSegundos = 300;
    private const double ReferenciaMs = 2_000;
    private const string Accion = "prueba.excepcion.autorizar";
    private const string AccionSinPermiso = "prueba.otra.autorizar";
    private const string Desde = "2026-10-01T00:00:00.000Z";
    private const string Hasta = "2026-10-31T23:59:59.999Z";
    private const string RangoSql = "creado_en >= '2026-10-01 00:00:00.000' AND creado_en <= '2026-10-31 23:59:59.999'";
    private const string Usuario3 = "00000000-0000-7000-8000-0000000c0003";

    private static readonly string Empresa = Binario(EscenarioDeSesion.EmpresaId);
    private static readonly string OtraEmpresa = Binario(EscenarioDeSesion.OtraEmpresaId);
    private static readonly string Sucursal = Binario(EscenarioDeSesion.SucursalId);
    private static readonly string OtraSucursal = Binario(EscenarioDeSesion.OtraSucursalId);
    private static readonly string SucursalAjena = Binario(EscenarioDeSesion.SucursalDeOtraEmpresaId);

    /// <summary>Identificador de la entidad 07 (el número 3 de los 50 que tiene cada una), el que se consulta.</summary>
    private const string EntidadConsultada = "entidad_ficticia_07";

    [PruebaDeVolumenDeCore(Timeout = 580_000)]
    public async Task IT_1042_BR_CORE_001_003_004_volumen_de_bitacora_y_bandeja_de_autorizaciones()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.SembrarPermisoDePruebaAsync(Accion);
        await e.SembrarPermisoDePruebaAsync(AccionSinPermiso);
        _ = await e.CrearUsuarioConRolAsync("auditor", [PermisosDeCore.BitacoraConsultar]);
        _ = await e.CrearUsuarioConRolAsync("aprobador", [Accion], TipoDeAlcance.Sucursal);
        var auditor = await e.TokenDeAsync("auditor");
        var aprobador = await e.TokenDeAsync("aprobador");

        var reloj = Stopwatch.StartNew();
        await CargarAsync(e);
        Anotar(FormattableString.Invariant($"carga {reloj.Elapsed.TotalSeconds:F0} s; bitacora {await e.ContarAsync("core_bitacora")}; autorizaciones {await e.ContarAsync("core_autorizacion")}; pendientes {await e.ContarAsync("core_autorizacion", "estado = 'pendiente'")}"));

        var fuera = new List<string>();
        await BitacoraAsync(e, auditor, fuera);
        await BandejaAsync(e, aprobador, fuera);
        Anotar(fuera.Count == 0 ? $"ninguna consulta pasa de {ReferenciaMs:F0} ms" : $"FUERA de {ReferenciaMs:F0} ms: {string.Join(" | ", fuera)}");
    }

    private async Task BitacoraAsync(EscenarioDeSesion e, string token, List<string> fuera)
    {
        var propias = $"empresa_id = {Empresa} AND {RangoSql}";
        var delUsuario = $"{propias} AND usuario_id = {Binario(Guid.Parse(Usuario3))}";
        var deLaEntidad = $"{propias} AND entidad = '{EntidadConsultada}' AND entidad_id = {IdDeEntidad("'7-3'")}";
        var deLaAccion = $"{propias} AND accion = 'accion_05'";
        var idDeEntidad = await e.ConsultarEscalarAsync<string>($"SELECT LOWER(BIN_TO_UUID({IdDeEntidad("'7-3'")}))");
        var total = (int)await e.ContarAsync("core_bitacora", propias);
        var ultima = (total + 49) / 50;
        Assert.True(total > 80_000, $"El mes debe traer volumen: {total}");

        var casos = new (string Nombre, string Filtro, string Condicion, int Pagina, int Tamano, bool ConPlanAcotado, Action<JsonElement> Fila)[]
        {
            ("un mes", string.Empty, propias, 1, 50, true, _ => { }),
            ("por usuario", "&usuarioId=" + Usuario3, delUsuario, 1, 50, true, r => Assert.Equal(Usuario3, r.GetProperty("usuario").GetProperty("id").GetString())),
            ("por entidad e id", $"&entidad={EntidadConsultada}&entidadId={idDeEntidad}", deLaEntidad, 1, 50, true, r =>
            {
                Assert.Equal(EntidadConsultada, r.GetProperty("entidad").GetString());
                Assert.Equal(idDeEntidad, r.GetProperty("entidadId").GetString());
            }),
            ("por accion y rango (sin indice de accion)", "&accion=accion_05", deLaAccion, 1, 50, false, r => Assert.Equal("accion_05", r.GetProperty("accion").GetString())),
            ("pagina profunda (la ultima del mes)", string.Empty, propias, ultima, 50, true, _ => { }),
            ("tope de pagina", "&tamano=100000", propias, 1, 200, true, _ => { }),
        };

        foreach (var c in casos)
        {
            var ruta = $"/api/v1/core/bitacora?desde={Desde}&hasta={Hasta}{c.Filtro}&pagina={c.Pagina}";
            var esperado = (int)await e.ContarAsync("core_bitacora", c.Condicion);
            Assert.True(esperado > 0, $"{c.Nombre}: el caso no trae filas");

            var (mediana, peor, cuerpo, ordenes) = await MedirAsync(e, token, ruta);

            var filas = cuerpo.GetProperty("datos").EnumerateArray().ToList();
            Assert.Equal(esperado, cuerpo.GetProperty("total").GetInt32());
            Assert.Equal(c.Tamano, cuerpo.GetProperty("tamano").GetInt32());
            Assert.Equal(Math.Min(c.Tamano, esperado - (c.Pagina - 1) * c.Tamano), filas.Count);
            var inicio = DateTimeOffset.Parse(Desde, CultureInfo.InvariantCulture);
            var fin = DateTimeOffset.Parse(Hasta, CultureInfo.InvariantCulture);
            foreach (var fila in filas)
            {
                Assert.NotEqual("ruido", fila.GetProperty("correlacion").GetString());
                Assert.InRange(fila.GetProperty("creadoEn").GetDateTimeOffset(), inicio, fin);
                c.Fila(fila);
            }

            Registrar($"bitacora | {c.Nombre} (pagina {c.Pagina}, total {esperado}, filas {filas.Count})", mediana, peor, fuera);
            var planes = await PlanesAsync(e, ordenes, "core_bitacora", new()
            {
                ["@empresa"] = Bytes(EscenarioDeSesion.EmpresaId),
                ["@desde"] = inicio.UtcDateTime,
                ["@hasta"] = fin.UtcDateTime,
                ["@usuario"] = c.Nombre == "por usuario" ? Bytes(Guid.Parse(Usuario3)) : DBNull.Value,
                ["@entidad"] = c.Nombre == "por entidad e id" ? EntidadConsultada : DBNull.Value,
                ["@entidadId"] = c.Nombre == "por entidad e id" ? Bytes(Guid.Parse(idDeEntidad)) : DBNull.Value,
                ["@accion"] = c.Filtro.StartsWith("&accion", StringComparison.Ordinal) ? "accion_05" : DBNull.Value,
                ["@sucursal0"] = Bytes(EscenarioDeSesion.SucursalId),
                ["@sucursal1"] = Bytes(EscenarioDeSesion.OtraSucursalId),
                ["@tamano"] = c.Tamano,
                ["@saltar"] = (c.Pagina - 1) * c.Tamano,
            });
            if (c.ConPlanAcotado)
            {
                Assert.All(planes.Where(p => p.Tabla == "b"), p =>
                {
                    Assert.NotEqual("ALL", p.Tipo);
                    Assert.NotNull(p.Indice);
                });
            }
        }

        // El rango incluye su último instante y el primero, y excluye el día siguiente y el anterior.
        var limite = await e.ObtenerAsync($"/api/v1/core/bitacora?desde={Desde}&hasta={Hasta}&entidad=limite_ficticio", token);
        Assert.True(limite.Estado == HttpStatusCode.OK, limite.Texto);
        Assert.Equal(2, limite.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(
            [DateTimeOffset.Parse(Hasta, CultureInfo.InvariantCulture), DateTimeOffset.Parse(Desde, CultureInfo.InvariantCulture)],
            limite.Cuerpo.GetProperty("datos").EnumerateArray().Select(r => r.GetProperty("creadoEn").GetDateTimeOffset()).ToArray());
    }

    private async Task BandejaAsync(EscenarioDeSesion e, string token, List<string> fuera)
    {
        var mias = $"empresa_id = {Empresa} AND sucursal_id = {Sucursal} AND estado = 'pendiente' AND accion = '{Accion}'";
        var esperado = (int)await e.ContarAsync("core_autorizacion", mias);
        Assert.Equal(650, esperado);
        await using var conexion = await AbrirAsync(e);
        var propias = new HashSet<string>(StringComparer.Ordinal);
        await using (var orden = new MySqlCommand($"SELECT LOWER(BIN_TO_UUID(id)) FROM core_autorizacion WHERE {mias}", conexion))
        await using (var lector = await orden.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                propias.Add(lector.GetString(0));
            }
        }

        var ultima = (esperado + 49) / 50;
        var casos = new (string Nombre, string Filtro, int Pagina, int Tamano)[]
        {
            ("pendientes, pagina 1", "&pagina=1", 1, 50),
            ("pendientes, ultima pagina", $"&pagina={ultima}", ultima, 50),
            ("pendientes, tope de pagina", "&tamano=100000", 1, 200),
        };
        foreach (var c in casos)
        {
            var (mediana, peor, cuerpo, ordenes) = await MedirAsync(e, token, "/api/v1/core/autorizaciones?estado=pendiente" + c.Filtro);

            var filas = cuerpo.GetProperty("datos").EnumerateArray().ToList();
            Assert.Equal(esperado, cuerpo.GetProperty("total").GetInt32());
            Assert.Equal(c.Tamano, cuerpo.GetProperty("tamano").GetInt32());
            Assert.Equal(Math.Min(c.Tamano, esperado - (c.Pagina - 1) * c.Tamano), filas.Count);
            Assert.All(filas, f =>
            {
                Assert.Contains(f.GetProperty("id").GetString()!, propias);
                Assert.Equal("pendiente", f.GetProperty("estado").GetString());
                Assert.Equal(Accion, f.GetProperty("accion").GetString());
            });
            Registrar($"autorizaciones | {c.Nombre} (total {esperado}, filas {filas.Count})", mediana, peor, fuera);
            await PlanesAsync(e, ordenes, "core_autorizacion", new()
            {
                ["@e"] = Bytes(EscenarioDeSesion.EmpresaId),
                ["@s"] = Bytes(EscenarioDeSesion.SucursalId),
                ["@estado"] = "pendiente",
                ["@ahora"] = e.Reloj.Ahora.UtcDateTime,
            });
        }
    }

    /// <summary>Carga por lotes, con SQL directo: la bitácora reparte sus registros en los doce meses anteriores al reloj de la prueba.</summary>
    private static async Task CargarAsync(EscenarioDeSesion e)
    {
        await using var conexion = await AbrirAsync(e);
        await EjecutarAsync(conexion, "CREATE TABLE numeros_prueba (i INT NOT NULL PRIMARY KEY)");
        await EjecutarAsync(
            conexion,
            "INSERT INTO numeros_prueba (i) WITH d (x) AS (SELECT 0 UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9) "
            + $"SELECT a.x + b.x * 10 + c.x * 100 + d.x * 1000 + f.x * 10000 + 1 FROM d a, d b, d c, d d, d f WHERE a.x + b.x * 10 + c.x * 100 + d.x * 1000 + f.x * 10000 < {Lote}");

        // Diez usuarios ficticios, los que firman la bitácora y piden las autorizaciones.
        await EjecutarAsync(
            conexion,
            "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0000000c000', i - 1)), {Binario(EscenarioDeSesion.OrganizacionId)}, CONCAT('volumen-', i), CONCAT('Persona ficticia ', i), 'sin-contrasena', UTC_TIMESTAMP(3) "
            + "FROM numeros_prueba WHERE i <= 10");

        await BitacoraDeAsync(conexion, FilasPropias, 0, Empresa, $"CASE WHEN k.s < 6 THEN {Sucursal} WHEN k.s < 9 THEN {OtraSucursal} ELSE NULL END", "propia");

        // La otra empresa comparte usuarios, entidades, identificadores y acciones: solo la empresa (y la sucursal) la separan.
        await BitacoraDeAsync(conexion, FilasAjenas, FilasPropias, OtraEmpresa, $"CASE WHEN k.s < 9 THEN {SucursalAjena} ELSE NULL END", "ruido");

        foreach (var momento in new[] { "2026-09-30 23:59:59.999", "2026-10-01 00:00:00.000", "2026-10-31 23:59:59.999", "2026-11-01 00:00:00.000" })
        {
            await EjecutarAsync(
                conexion,
                "INSERT INTO core_bitacora (id, empresa_id, sucursal_id, entidad, entidad_id, accion, correlacion, creado_en) VALUES "
                + $"(UUID_TO_BIN(UUID()), {Empresa}, {Sucursal}, 'limite_ficticio', UUID_TO_BIN(UUID()), 'accion_01', 'propia', '{momento}')");
        }

        // Autorizaciones: 2,000 pendientes (650 + 50 de una acción sin permiso en la sucursal de la sesión, 700 en la otra y 600 en la ajena) y 48,000 ya resueltas o vencidas.
        await AutorizacionesDeAsync(conexion, 1, 650, Empresa, Sucursal, Accion, "'pendiente'");
        await AutorizacionesDeAsync(conexion, 651, 700, Empresa, Sucursal, AccionSinPermiso, "'pendiente'");
        await AutorizacionesDeAsync(conexion, 701, 1_400, Empresa, OtraSucursal, Accion, "'pendiente'");
        await AutorizacionesDeAsync(conexion, 1_401, 2_000, OtraEmpresa, SucursalAjena, Accion, "'pendiente'");
        const string Resuelta = "ELT(1 + n.i MOD 4, 'aprobada', 'usada', 'rechazada', 'vencida')";
        await AutorizacionesDeAsync(conexion, 2_001, 26_000, Empresa, Sucursal, Accion, Resuelta);
        await AutorizacionesDeAsync(conexion, 26_001, 38_000, Empresa, OtraSucursal, Accion, Resuelta);
        await AutorizacionesDeAsync(conexion, 38_001, 50_000, OtraEmpresa, SucursalAjena, Accion, Resuelta);

        await EjecutarAsync(conexion, "ANALYZE TABLE core_bitacora, core_autorizacion, core_usuario");
    }

    /// <summary>Usuario, entidad, identificador, acción y sucursal salen de huellas distintas del número de fila: no quedan correlacionados entre sí.</summary>
    private static async Task BitacoraDeAsync(MySqlConnection conexion, int filas, int corrimiento, string empresa, string sucursal, string marca)
    {
        for (var desde = 0; desde < filas; desde += Lote)
        {
            var indice = $"({desde} + n.i)";
            var momento = $"TIMESTAMPADD(MICROSECOND, {indice} * {31_536_000L * (FilasPropias / filas)}, '2025-11-30 12:00:00')";
            await EjecutarAsync(
                conexion,
                "INSERT INTO core_bitacora (id, empresa_id, sucursal_id, usuario_id, entidad, entidad_id, accion, valores_nuevos, correlacion, creado_en) "
                + $"SELECT UNHEX(LPAD(HEX({corrimiento} + {indice}), 32, '0')), {empresa}, {sucursal}, UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0000000c000', k.u)), "
                + $"CONCAT('entidad_ficticia_', LPAD(k.n, 2, '0')), {IdDeEntidad("CONCAT(k.n, '-', k.d)")}, CONCAT('accion_0', k.a), JSON_OBJECT('dato', 'ficticio'), '{marca}', {momento} "
                + "FROM numeros_prueba n JOIN LATERAL (SELECT "
                + $"CRC32(CONCAT('u', {indice})) MOD 10 AS u, CRC32(CONCAT('n', {indice})) MOD 40 AS n, CRC32(CONCAT('d', {indice})) MOD 50 AS d, "
                + $"1 + CRC32(CONCAT('a', {indice})) MOD 8 AS a, CRC32(CONCAT('s', {indice})) MOD 10 AS s) k WHERE n.i <= {filas - desde}");
        }
    }

    private static async Task AutorizacionesDeAsync(MySqlConnection conexion, int primera, int ultima, string empresa, string sucursal, string accion, string estado)
    {
        var pendiente = estado == "'pendiente'";
        var momento = pendiente
            ? "TIMESTAMPADD(SECOND, -n.i, '2026-11-30 11:00:00')"
            : "TIMESTAMPADD(SECOND, -n.i * 630, '2026-11-29 00:00:00')";
        await EjecutarAsync(
            conexion,
            "INSERT INTO core_autorizacion (id, empresa_id, sucursal_id, accion, documento_tipo, documento_id, valor_solicitado, unidad, motivo, solicitante_id, estado, solicitada_en, vence_en, creado_en) "
            + $"SELECT UNHEX(LPAD(HEX(n.i), 32, '0')), {empresa}, {sucursal}, '{accion}', 'documento_ficticio', UNHEX(MD5(CONCAT('doc', n.i))), 5, 'porcentaje', 'Motivo ficticio', "
            + $"UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-0000000c000', n.i MOD 10)), {estado}, {momento}, "
            + (pendiente ? "'2026-12-31 00:00:00'" : $"TIMESTAMPADD(MINUTE, 30, {momento})") + $", {momento} "
            + $"FROM numeros_prueba n WHERE n.i BETWEEN {primera} AND {ultima}");
    }

    private static string IdDeEntidad(string clave) => $"UNHEX(MD5(CONCAT('entidad', {clave})))";

    private static string Binario(Guid id) => $"UUID_TO_BIN('{id}')";

    private static byte[] Bytes(Guid id) => id.ToByteArray(bigEndian: true);

    private static async Task<MySqlConnection> AbrirAsync(EscenarioDeSesion e)
    {
        var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        return conexion;
    }

    private static async Task EjecutarAsync(MySqlConnection conexion, string sql)
    {
        await using var orden = new MySqlCommand(sql, conexion) { CommandTimeout = PlazoEnSegundos };
        await orden.ExecuteNonQueryAsync();
    }

    /// <summary>Mediana y peor de cinco peticiones, con el cuerpo de la última y el SQL que la petición mandó a la base.</summary>
    private static async Task<(double Mediana, double Peor, JsonElement Cuerpo, List<string> Ordenes)> MedirAsync(EscenarioDeSesion e, string token, string ruta)
    {
        var tiempos = new List<double>();
        RespuestaHttp? respuesta = null;
        for (var i = 0; i < Repeticiones; i++)
        {
            var reloj = Stopwatch.StartNew();
            respuesta = await e.ObtenerAsync(ruta, token);
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
            Assert.True(respuesta.Estado == HttpStatusCode.OK, respuesta.Texto);
        }

        var ordenes = await OrdenesAsync(e.Cadena, async () => respuesta = await e.ObtenerAsync(ruta, token));
        tiempos.Sort();
        return (tiempos[Repeticiones / 2], tiempos[^1], respuesta!.Cuerpo, ordenes);
    }

    /// <summary>El texto de las órdenes contra la base de la prueba que descienden de una petición (como <c>OrdenesDeLaPeticion</c>, que solo las cuenta).</summary>
    private static async Task<List<string>> OrdenesAsync(string cadena, Func<Task> accion)
    {
        var baseDeDatos = new MySqlConnectionStringBuilder(cadena).Database;
        var vistas = new ConcurrentQueue<string>();
        using var oyente = new ActivityListener
        {
            ShouldListenTo = origen => origen.Name is "MySqlConnector" or "Microsoft.AspNetCore",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a =>
            {
                if (a.Source.Name != "MySqlConnector" || !a.TagObjects.Any(x => string.Equals(x.Value as string, baseDeDatos, StringComparison.Ordinal)))
                {
                    return;
                }

                for (var padre = a.Parent; padre is not null; padre = padre.Parent)
                {
                    if (padre.Source.Name == "Microsoft.AspNetCore")
                    {
                        if (a.TagObjects.FirstOrDefault(x => x.Key is "db.statement" or "db.query.text").Value is string sql)
                        {
                            vistas.Enqueue(sql);
                        }

                        return;
                    }
                }
            },
        };
        ActivitySource.AddActivityListener(oyente);
        await accion();
        return [.. vistas];
    }

    private sealed record Plan(string Tabla, string Tipo, string? Indice);

    /// <summary>EXPLAIN de cada consulta del producto sobre <paramref name="tabla"/>, con los mismos valores de la petición.</summary>
    private async Task<List<Plan>> PlanesAsync(EscenarioDeSesion e, List<string> ordenes, string tabla, Dictionary<string, object> valores)
    {
        var consultas = ordenes.Where(o => o.Contains("FROM " + tabla + " ", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(consultas);
        var planes = new List<Plan>();
        await using var conexion = await AbrirAsync(e);
        foreach (var consulta in consultas)
        {
            await using var orden = new MySqlCommand("EXPLAIN " + consulta, conexion) { CommandTimeout = PlazoEnSegundos };
            foreach (var (nombre, valor) in valores)
            {
                orden.Parameters.AddWithValue(nombre, valor);
            }

            await using var lector = await orden.ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                string? Texto(string columna) => lector.IsDBNull(lector.GetOrdinal(columna)) ? null : lector.GetValue(lector.GetOrdinal(columna)).ToString();
                var plan = new Plan(Texto("table") ?? string.Empty, Texto("type") ?? string.Empty, Texto("key"));
                planes.Add(plan);
                var clase = consulta.StartsWith("SELECT COUNT(*)", StringComparison.Ordinal) ? "conteo" : "lista";
                Anotar($"  EXPLAIN {clase}: tabla {plan.Tabla}, tipo {plan.Tipo}, indice {plan.Indice ?? "ninguno"}, filas {Texto("rows")}, {Texto("Extra")}");
            }
        }

        return planes;
    }

    private void Registrar(string caso, double mediana, double peor, List<string> fuera)
    {
        Anotar(FormattableString.Invariant($"{caso}: mediana {mediana:F0} ms, peor {peor:F0} ms"));
        if (mediana > ReferenciaMs)
        {
            fuera.Add($"{caso}: {mediana.ToString("F0", CultureInfo.InvariantCulture)} ms");
        }
    }

    private void Anotar(string texto) => salida.WriteLine("MEDIDA " + texto);
}
