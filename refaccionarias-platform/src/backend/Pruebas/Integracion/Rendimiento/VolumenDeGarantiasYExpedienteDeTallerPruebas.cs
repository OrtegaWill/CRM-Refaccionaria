using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Taller;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Rendimiento;

/// <summary>
/// IT-1182: volumen de las tres rutas paginadas de Taller que no lo tenían: <c>GET /tal/garantias</c>, <c>GET /tal/unidades/{unidadId}/expediente</c> y <c>GET /tal/mis-actividades</c>.
/// El número de consultas por página no crece con <c>tamano</c> ni al doblar el volumen, las páginas son estables y no salen filas ajenas. El tiempo solo se mide y se anota (mediana de 5),
/// sin umbral. Siembra por SQL, literales propios (L4) y datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class VolumenDeGarantiasYExpedienteDeTallerPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const string Garantias = "/api/v1/tal/garantias";
    private const string MisActividades = "/api/v1/tal/mis-actividades";

    private readonly List<string> lineas = [];

    private void Anotar(string linea)
    {
        salida.WriteLine(linea);
        lineas.Add(linea);
    }

    private static readonly string Digitos = "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";

    /// <summary>Los números de <paramref name="desde"/> (incluido) a <paramref name="hasta"/> (excluido), hasta 10 000.</summary>
    private static string Numeros(int desde, int hasta) =>
        $"(SELECT a.d + 10 * b.d + 100 * c.d + 1000 * f.d AS n FROM {Digitos} a, {Digitos} b, {Digitos} c, {Digitos} f WHERE a.d + 10 * b.d + 100 * c.d + 1000 * f.d >= {desde} AND a.d + 10 * b.d + 100 * c.d + 1000 * f.d < {hasta}) x";

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string IdSql(string expresion) => $"UNHEX(LPAD(HEX({expresion}), 32, '0'))";

    private static string IdTexto(long numero) => Guid.ParseExact(numero.ToString("x32", CultureInfo.InvariantCulture), "N").ToString();

    /// <summary>Órdenes con identificador <c>base + n</c> y folio <c>prefijo + n</c>.</summary>
    private static string Ordenes(
        Guid empresa, Guid sucursal, long baseId, string numeros, string prefijo, int folioBase, string estado, string unidad, string creadoEn = "UTC_TIMESTAMP(3) - INTERVAL n MINUTE",
        string prometida = "NULL") =>
        "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, unidad_descripcion, "
        + "motivo_ingreso, asesor_id, fecha_prometida, entregada_en, creado_en) "
        + $"SELECT {IdSql($"{baseId} + n")}, {Bin(empresa)}, {Bin(sucursal)}, '{prefijo}', {folioBase} + n, CONCAT('{prefijo}', {folioBase} + n), '{estado}', UTC_TIMESTAMP(3), "
        + $"{IdSql("7000000 + n")}, CONCAT('Cliente de volumen ', n), {unidad}, {IdSql("8000000")}, CONCAT('VOL-', n), 'Unidad de volumen', 'Motivo ficticio', (SELECT id FROM core_usuario LIMIT 1), "
        + $"{prometida}, {(estado == "entregada" ? "UTC_TIMESTAMP(3)" : "NULL")}, {creadoEn} FROM {numeros}";

    /// <summary>Una línea por orden, con el mismo número que la orden.</summary>
    private static string Lineas(Guid empresa, Guid sucursal, long baseLinea, long baseOrden, string numeros, string tipo) =>
        "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, "
        + "cantidad_presupuestada, cantidad_autorizada, estado, creado_en) "
        + $"SELECT {IdSql($"{baseLinea} + n")}, {Bin(empresa)}, {Bin(sucursal)}, {IdSql($"{baseOrden} + n")}, 1, {IdSql("8100000")}, '{tipo}', {IdSql("8200000")}, CONCAT('REF-', n), CONCAT('Trabajo ficticio ', n), "
        + $"'H87', 'Pieza', 0, 2, 2, 'autorizada', UTC_TIMESTAMP(3) FROM {numeros}";

    /// <summary>Garantías vigentes: las de n par con límite de uso (la lectura se pide a TER) y las demás solo por fecha. <c>desde</c> se repite para exigir el desempate por identificador.</summary>
    private static string GarantiasSql(Guid empresa, Guid sucursal, long baseId, long baseOrden, long baseLinea, string numeros, string unidad) =>
        "INSERT INTO tal_garantia (id, empresa_id, sucursal_id, orden_id, orden_linea_id, unidad_id, tipo, desde, vigente_hasta_fecha, uso_inicial, vigente_hasta_uso, creado_en) "
        + $"SELECT {IdSql($"{baseId} + n")}, {Bin(empresa)}, {Bin(sucursal)}, {IdSql($"{baseOrden} + n")}, {IdSql($"{baseLinea} + n")}, {unidad}, 'mano_obra', "
        + "DATE '2026-01-01' + INTERVAL (n % 200) DAY, DATE '2099-12-31', IF(n % 2 = 0, 100, NULL), IF(n % 2 = 0, 900000, NULL), UTC_TIMESTAMP(3) "
        + $"FROM {numeros}";

    private static Task SembrarSqlAsync(EscenarioDeSesion e, params string[] sentencias) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Join("; ", sentencias) + "; SET FOREIGN_KEY_CHECKS = 1");

    private static List<string> Textos(JsonElement datos, string campo) => [.. datos.EnumerateArray().Select(x => x.GetProperty(campo).GetString()!)];

    private static async Task<JsonElement> LeerAsync(EscenarioDeSesion e, string ruta, string token)
    {
        var r = await e.ObtenerAsync(ruta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo;
    }

    private static Task<int> ConsultasAsync(EscenarioDeSesion e, string ruta, string token) =>
        OrdenesDeLaPeticion.ContarAsync(e.Cadena, async () => Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, token)).Estado));

    private async Task AnotarTiempoAsync(EscenarioDeSesion e, string nombre, string ruta, string token)
    {
        _ = await LeerAsync(e, ruta, token);
        var tiempos = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var reloj = Stopwatch.StartNew();
            Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, token)).Estado);
            tiempos.Add(reloj.Elapsed.TotalMilliseconds);
        }

        Anotar(string.Create(
            CultureInfo.InvariantCulture, $"TIEMPO IT-1182 {nombre}: mediana {tiempos.OrderBy(t => t).ElementAt(2):0} ms (de {string.Join(", ", tiempos.Select(t => t.ToString("0", CultureInfo.InvariantCulture)))})"));
    }

    /// <summary>Consultas con 50 y con 5 renglones, bajo el tope.</summary>
    private async Task<int> MedirConsultasAsync(EscenarioDeSesion e, string nombre, Func<int, string> ruta, string token, int tope)
    {
        var con50 = await ConsultasAsync(e, ruta(50), token);
        var con5 = await ConsultasAsync(e, ruta(5), token);
        Anotar(string.Create(CultureInfo.InvariantCulture, $"CONSULTAS IT-1182 {nombre}: {con50} con 50 renglones y {con5} con 5"));
        Assert.True(Math.Abs(con50 - con5) <= 1, $"{nombre}: con 50 renglones hizo {con50} consultas y con 5, {con5}.");
        Assert.True(con50 < tope, $"{nombre}: hizo {con50} consultas por página (tope {tope}).");
        return con50;
    }

    [Fact(Timeout = 280_000)]
    public async Task AC_1182_garantias_con_5000_vigentes_consultas_fijas_por_pagina_orden_estable_y_sin_otra_sucursal()
    {
        const int Base = 5_000;
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var (emp, suc, otra) = (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId);

        // Una unidad por cada diez órdenes entregadas; 20 garantías más en otra sucursal de la misma empresa.
        string Unidad() => IdSql("9000000 + n DIV 10");
        Task LoteAsync(int desde, int hasta) => SembrarSqlAsync(
            e,
            Ordenes(emp, suc, 100_000, Numeros(desde, hasta), "G", 10_000, "entregada", Unidad()),
            Lineas(emp, suc, 200_000, 100_000, Numeros(desde, hasta), "mano_obra"),
            GarantiasSql(emp, suc, 300_000, 100_000, 200_000, Numeros(desde, hasta), Unidad()));
        await LoteAsync(0, Base);
        await SembrarSqlAsync(
            e,
            Ordenes(emp, otra, 400_000, Numeros(0, 20), "X", 90_000, "entregada", Unidad()),
            Lineas(emp, otra, 500_000, 400_000, Numeros(0, 20), "mano_obra"),
            GarantiasSql(emp, otra, 600_000, 400_000, 500_000, Numeros(0, 20), Unidad()));
        Assert.Equal(Base + 20, await e.ContarAsync("tal_garantia"));

        static string Ruta(int pagina, int tamano, string extra = "") => $"{Garantias}?pagina={pagina}&tamano={tamano}{extra}";

        var primera = await LeerAsync(e, Ruta(1, 50), m.Lector);
        Assert.Equal(Base, primera.GetProperty("total").GetInt32());
        var segunda = await LeerAsync(e, Ruta(2, 50), m.Lector);
        // Orden propio de la prueba: desde descendente y, a igualdad, identificador descendente.
        var esperado = Enumerable.Range(0, Base).OrderByDescending(n => n % 200).ThenByDescending(n => n).Take(100).Select(n => IdTexto(300_000 + n)).ToList();
        Assert.Equal(esperado, [.. Textos(primera.GetProperty("datos"), "id"), .. Textos(segunda.GetProperty("datos"), "id")]);
        Assert.All(Textos(primera.GetProperty("datos"), "folio"), f => Assert.StartsWith("G", f, StringComparison.Ordinal));
        var activas = await LeerAsync(e, Ruta(1, 50, "&activas=true"), m.Lector);
        Assert.Equal(Base, activas.GetProperty("total").GetInt32());
        Assert.All(Textos(activas.GetProperty("datos"), "folio"), f => Assert.StartsWith("G", f, StringComparison.Ordinal));

        await AnotarTiempoAsync(e, $"garantias ({Base})", Ruta(1, 50), m.Lector);
        await AnotarTiempoAsync(e, $"garantias activas=true ({Base})", Ruta(1, 50, "&activas=true"), m.Lector);
        var conBase = await MedirConsultasAsync(e, $"garantias ({Base})", t => Ruta(1, t), m.Lector, 30);

        // El doble de volumen no suma consultas.
        await LoteAsync(Base, 2 * Base);
        var doble = await MedirConsultasAsync(e, $"garantias ({2 * Base})", t => Ruta(1, t), m.Lector, 30);
        Assert.True(doble <= conBase + 1, $"Con {Base} garantías hizo {conBase} consultas y con el doble, {doble}.");
        Assert.Fail(string.Join("\n", lineas));
    }

    [Fact(Timeout = 280_000)]
    public async Task AC_1182_expediente_con_2000_ordenes_consultas_fijas_por_pagina_orden_estable_y_sin_otra_empresa()
    {
        const int Base = 2_000;
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        _ = await e.CrearUsuarioConRolAsync("jefe", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.importe.consultar"]);
        var jefe = await e.TokenDeAsync("jefe");
        var (emp, suc, otra) = (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId);
        var unidad = Bin(Guid.Parse(m.Unidad));

        // Fechas de cuarenta en cuarenta iguales: la paginación solo es estable si el identificador desempata.
        const string Fecha = "TIMESTAMP('2029-01-01 00:00:00') - INTERVAL (n DIV 40) HOUR";
        string Hallazgos(long baseOrden, long baseId, int desde, int hasta) =>
            "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, registro_id, creado_en) "
            + $"SELECT {IdSql($"{baseId} + n")}, {Bin(emp)}, {Bin(suc)}, {IdSql($"{baseOrden} + n")}, 1, CONCAT('Recomendación ficticia ', n), 'baja', 'recomendacion', 'diagnostico', 'abierto', "
            + $"(SELECT id FROM core_usuario LIMIT 1), UTC_TIMESTAMP(3) FROM {Numeros(desde, hasta)} WHERE n % 10 = 0";
        Task LoteAsync(int desde, int hasta) => SembrarSqlAsync(
            e,
            Ordenes(emp, suc, 100_000, Numeros(desde, hasta), "E", 10_000, "entregada", unidad, Fecha),
            Lineas(emp, suc, 200_000, 100_000, Numeros(desde, hasta), "mano_obra"),
            GarantiasSql(emp, suc, 300_000, 100_000, 200_000, $"(SELECT n FROM {Numeros(desde, hasta)} WHERE n % 20 = 0) g", unidad),
            Hallazgos(100_000, 400_000, desde, hasta));
        await LoteAsync(0, Base);

        // Otra empresa con la misma unidad no sale; otra sucursal de la empresa sí (BR-CORE-001: el expediente es por empresa).
        await SembrarSqlAsync(
            e,
            Ordenes(EscenarioDeSesion.OtraEmpresaId, suc, 600_000, Numeros(0, 20), "X", 90_000, "entregada", unidad, "TIMESTAMP('2030-01-01 00:00:00')"),
            Ordenes(emp, otra, 700_000, Numeros(0, 3), "O", 95_000, "entregada", unidad, "TIMESTAMP('2020-01-01 00:00:00')"));

        string Ruta(int pagina, int tamano) => $"/api/v1/tal/unidades/{m.Unidad}/expediente?pagina={pagina}&tamano={tamano}";

        var primera = (await LeerAsync(e, Ruta(1, 50), jefe)).GetProperty("ordenes");
        Assert.Equal(Base + 3, primera.GetProperty("total").GetInt32());
        var segunda = (await LeerAsync(e, Ruta(2, 50), jefe)).GetProperty("ordenes");
        var esperado = Enumerable.Range(0, Base).OrderBy(n => n / 40).ThenByDescending(n => n).Take(100).Select(n => IdTexto(100_000 + n)).ToList();
        Assert.Equal(esperado, [.. Textos(primera.GetProperty("datos"), "id"), .. Textos(segunda.GetProperty("datos"), "id")]);
        Assert.All(Textos(primera.GetProperty("datos"), "folio"), f => Assert.StartsWith("E", f, StringComparison.Ordinal));

        await AnotarTiempoAsync(e, $"expediente ({Base})", Ruta(1, 50), jefe);
        var conBase = await MedirConsultasAsync(e, $"expediente ({Base})", t => Ruta(1, t), jefe, 30);
        await LoteAsync(Base, 2 * Base);
        Assert.Equal(2 * Base + 3, (await LeerAsync(e, Ruta(1, 5), jefe)).GetProperty("ordenes").GetProperty("total").GetInt32());
        var doble = await MedirConsultasAsync(e, $"expediente ({2 * Base})", t => Ruta(1, t), jefe, 30);
        Assert.True(doble <= conBase + 1, $"Con {Base} órdenes hizo {conBase} consultas y con el doble, {doble}.");
        Assert.Fail(string.Join("\n", lineas));
    }

    [Fact(Timeout = 280_000)]
    public async Task AC_1182_mis_actividades_con_3000_consultas_fijas_por_pagina_orden_estable_y_sin_otra_sucursal()
    {
        const int Base = 3_000;
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await EscenarioTaller.MundoAsync(e);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar", "tal.actividad.registrar"]);
        var token = await e.TokenDeAsync("mecanico");
        var (emp, suc, otra) = (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId);
        var (propio, ajeno, deOtraSucursal) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());

        string Tecnico(Guid id, Guid sucursal, string usuario) =>
            $"INSERT INTO tal_tecnico (id, empresa_id, sucursal_id, usuario_id, creado_en) VALUES ({Bin(id)}, {Bin(emp)}, {Bin(sucursal)}, {usuario}, UTC_TIMESTAMP(3))";

        // Fechas prometidas y de creación repetidas; una de cada siete órdenes sin fecha.
        const string Prometida = "IF(n % 7 = 0, NULL, TIMESTAMP('2030-01-01 00:00:00') + INTERVAL (n % 50) HOUR)";
        string Actividades(long baseId, long baseOrden, Guid sucursal, Guid tecnico, string numeros) =>
            "INSERT INTO tal_actividad (id, empresa_id, sucursal_id, orden_id, clase, descripcion, tecnico_id, estado, creado_en) "
            + $"SELECT {IdSql($"{baseId} + n")}, {Bin(emp)}, {Bin(sucursal)}, {IdSql($"{baseOrden} + n")}, 'trabajo', CONCAT('Actividad ficticia ', n), {Bin(tecnico)}, "
            + $"IF(n % 2 = 0, 'pendiente', 'pausada'), TIMESTAMP('2029-01-01 00:00:00') + INTERVAL (n % 30) MINUTE FROM {numeros}";
        Task LoteAsync(int desde, int hasta) => SembrarSqlAsync(
            e,
            Ordenes(emp, suc, 100_000, Numeros(desde, hasta), "A", 10_000, "autorizada", IdSql("9000000 + n"), prometida: Prometida),
            Lineas(emp, suc, 200_000, 100_000, Numeros(desde, hasta), "refaccion"),
            Actividades(300_000, 100_000, suc, propio, Numeros(desde, hasta)));
        await SembrarSqlAsync(
            e, Tecnico(propio, suc, Bin(mecanico.Id)), Tecnico(ajeno, suc, "(SELECT id FROM core_usuario WHERE id <> " + Bin(mecanico.Id) + " LIMIT 1)"), Tecnico(deOtraSucursal, otra, Bin(mecanico.Id)));
        await LoteAsync(0, Base);
        await SembrarSqlAsync(
            e,
            Ordenes(emp, otra, 400_000, Numeros(0, 20), "X", 90_000, "autorizada", IdSql("9000000 + n")),
            Actividades(500_000, 400_000, otra, deOtraSucursal, Numeros(0, 20)),
            Ordenes(emp, suc, 600_000, Numeros(0, 20), "Y", 95_000, "autorizada", IdSql("9000000 + n")),
            Actividades(700_000, 600_000, suc, ajeno, Numeros(0, 20)));
        Assert.Equal(Base + 40, await e.ContarAsync("tal_actividad"));

        static string Ruta(int pagina, int tamano) => $"{MisActividades}?pagina={pagina}&tamano={tamano}";

        var primera = await LeerAsync(e, Ruta(1, 50), token);
        Assert.Equal(Base, primera.GetProperty("total").GetInt32());
        var segunda = await LeerAsync(e, Ruta(2, 50), token);
        var esperado = Enumerable.Range(0, Base).OrderBy(n => n % 7 == 0 ? 1 : 0).ThenBy(n => n % 7 == 0 ? 0 : n % 50).ThenBy(n => n % 30).ThenBy(n => n).Take(100)
            .Select(n => IdTexto(300_000 + n)).ToList();
        Assert.Equal(esperado, [.. Textos(primera.GetProperty("datos"), "id"), .. Textos(segunda.GetProperty("datos"), "id")]);
        Assert.All(Textos(primera.GetProperty("datos"), "folio"), f => Assert.StartsWith("A", f, StringComparison.Ordinal));

        await AnotarTiempoAsync(e, $"mis-actividades ({Base})", Ruta(1, 50), token);
        var conBase = await MedirConsultasAsync(e, $"mis-actividades ({Base})", t => Ruta(1, t), token, 20);
        await LoteAsync(Base, 2 * Base);
        Assert.Equal(2 * Base, (await LeerAsync(e, Ruta(1, 5), token)).GetProperty("total").GetInt32());
        var doble = await MedirConsultasAsync(e, $"mis-actividades ({2 * Base})", t => Ruta(1, t), token, 20);
        Assert.True(doble <= conBase + 1, $"Con {Base} actividades hizo {conBase} consultas y con el doble, {doble}.");
        Assert.Fail(string.Join("\n", lineas));
    }
}
