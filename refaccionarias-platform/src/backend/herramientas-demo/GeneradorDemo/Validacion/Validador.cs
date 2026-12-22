using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Contratos;

namespace Plataforma.Herramientas.GeneradorDemo.Validacion;

/// <summary>Lo que el validador concluyó: reglas propias y verificaciones del servidor (<c>verificar-datos</c>).</summary>
public sealed record InformeDeValidacion(
    DateOnly? Desde, DateOnly? Hasta, IReadOnlyList<ResultadoDeRegla> Reglas, IReadOnlyList<ResultadoDeRegla> Servidor, string VeredictoDelServidor)
{
    public int Violaciones => Reglas.Sum(r => r.Violaciones) + Servidor.Sum(r => r.Violaciones);

    public int TotalDeReglas => Reglas.Count + Servidor.Count;

    /// <summary>Lo que exigen <c>validar</c> y <c>volcar</c> (m3): cero violaciones y <c>verificar-datos</c> en PASA (que con ningún módulo es FALLA).</summary>
    public bool Aprobado => Violaciones == 0 && VeredictoDelServidor == "PASA" && Servidor.Count > 0;

    /// <summary>Por qué no se aprueba, o nulo si se aprueba.</summary>
    public string? MotivoDeRechazo =>
        Violaciones > 0 ? $"La validación tiene {Violaciones} violaciones (validacion.md)"
        : Servidor.Count == 0 ? "verificar-datos no encontró ningún módulo"
        : VeredictoDelServidor != "PASA" ? "verificar-datos dio " + VeredictoDelServidor
        : null;
}

/// <summary>
/// El mandato <c>validar</c> (SPEC-DEMO-001 §6.1, encargo §7): solo lee. Escribe <c>validacion.json</c> y <c>validacion.md</c>; código 5 si hay violaciones.
/// </summary>
public static class Validador
{
    private static readonly JsonSerializerOptions Indentado = new() { WriteIndented = true };

    /// <summary>
    /// IT-718 (D2) e IT-720 (DEC-291): RC-16 revisa también los teléfonos de ceros. Encendido desde que los maestros usan <see cref="DatosVerosimiles"/>.
    /// </summary>
    public static bool TelefonosVerosimiles => true;

    public static async Task<InformeDeValidacion> ValidarAsync(string cadena, string migraciones, string salida, CancellationToken cancelacion)
    {
        var (desde, hasta) = await HistorialDeclarado.LeerAsync(salida, cancelacion);
        var datos = await LeerAsync(cadena, desde, hasta, cancelacion);
        var reglas = ReglasDeConsistencia.Evaluar(datos);
        var (servidor, veredicto) = await VerificarEnElServidorAsync(cadena, migraciones, cancelacion);
        var informe = new InformeDeValidacion(desde, hasta, reglas, servidor, veredicto);
        Directory.CreateDirectory(salida);
        await File.WriteAllTextAsync(Path.Combine(salida, "validacion.json"), JsonSerializer.Serialize(new
        {
            violaciones = informe.Violaciones,
            reglas = informe.TotalDeReglas,
            verificarDatos = veredicto,
            historial = new { desde = desde?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), hasta = hasta?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
            resultados = reglas.Concat(servidor),
        }, Indentado), cancelacion);
        await File.WriteAllTextAsync(Path.Combine(salida, "validacion.md"), Markdown(informe), cancelacion);
        return informe;
    }

    private static string Markdown(InformeDeValidacion i)
    {
        var t = new StringBuilder();
        t.AppendLine("# Validación de la base DEMO (encargo §7)").AppendLine();
        t.AppendLine(CultureInfo.InvariantCulture, $"Violaciones: **{i.Violaciones}** en {i.TotalDeReglas} reglas. verificar-datos: **{i.VeredictoDelServidor}**.").AppendLine();
        t.AppendLine("| Regla | Descripción | Revisados | Violaciones | Muestras |").AppendLine("|---|---|---|---|---|");
        foreach (var r in i.Reglas.Concat(i.Servidor))
        {
            t.AppendLine(CultureInfo.InvariantCulture, $"| {r.Codigo} | {r.Descripcion} | {r.Revisados} | {r.Violaciones} | {string.Join(", ", r.Muestras)} |");
        }

        return t.ToString();
    }

    /// <summary>Las verificaciones de datos de cada módulo, las mismas que corre el comando <c>verificar-datos</c>, en el servidor en proceso (solo leen).</summary>
    private static async Task<(List<ResultadoDeRegla> Resultados, string Veredicto)> VerificarEnElServidorAsync(string cadena, string migraciones, CancellationToken cancelacion)
    {
        var resultados = new List<ResultadoDeRegla>();
        await using var anfitrion = new AnfitrionDeGeneracion(cadena, migraciones, new RelojDeGeneracion(DateTimeOffset.UtcNow));
        await using var alcance = anfitrion.Services.CreateAsyncScope();
        var verificaciones = alcance.ServiceProvider.GetServices<IVerificacionDeDatos>().OrderBy(v => v.Modulo, StringComparer.Ordinal).ToList();
        foreach (var verificacion in verificaciones)
        {
            foreach (var c in await verificacion.ComprobarAsync(cancelacion))
            {
                resultados.Add(new ResultadoDeRegla("verificar-datos." + c.Codigo, "verificar-datos del módulo " + verificacion.Modulo, (int)c.Revisados, c.Pasa ? 0 : Math.Max(1, (int)c.Fallas), [.. c.Muestras.Take(5)]));
            }
        }

        var veredicto = verificaciones.Count == 0 ? "FALLA" : resultados.All(r => r.Violaciones == 0) ? "PASA" : "FALLA";
        return (resultados, veredicto);
    }

    /// <summary>Las filas de la base DEMO, con sentencias SELECT (R1: nada se escribe).</summary>
    public static async Task<DatosDeValidacion> LeerAsync(string cadena, DateOnly? desde, DateOnly? hasta, CancellationToken cancelacion)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);

        async Task<List<T>> Filas<T>(string sql, Func<MySqlDataReader, T> leer)
        {
            var filas = new List<T>();
            await using var comando = new MySqlCommand(sql, conexion);
            await using var lector = await comando.ExecuteReaderAsync(cancelacion);
            while (await lector.ReadAsync(cancelacion))
            {
                filas.Add(leer(lector));
            }

            return filas;
        }

        static Guid G(MySqlDataReader l, int i) => Guid.Parse(l.GetString(i));
        static Guid? GN(MySqlDataReader l, int i) => l.IsDBNull(i) ? null : Guid.Parse(l.GetString(i));
        static DateTime? FN(MySqlDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDateTime(i);

        var sucursal = await Filas("SELECT BIN_TO_UUID(empresa_id), BIN_TO_UUID(id) FROM core_sucursal ORDER BY creado_en LIMIT 1", l => (G(l, 0), G(l, 1)));
        var documentos = await Filas(
            "SELECT BIN_TO_UUID(d.id), d.folio, d.estado, d.total, d.impuestos, d.importe_pagado, d.a_credito, d.fecha_local, d.creado_en, BIN_TO_UUID(d.empresa_id), BIN_TO_UUID(d.sucursal_id), d.origen_tipo, " +
            "COALESCE((SELECT SUM(a.importe - a.importe_reembolsado) FROM ven_anticipo_aplicacion a WHERE a.documento_id = d.id AND a.tipo = 'aplicacion'), 0), " +
            "(SELECT o.estado FROM tal_orden o WHERE d.origen_tipo = 'tal.orden' AND o.id = d.origen_id), " +
            // Saldo a favor vigente: usos de FIN (destino = la aplicación registrada en el documento) que no son reversa y no tienen reversa (IT-763).
            "COALESCE((SELECT SUM(u.importe) FROM ven_documento_pago_aplicado pa JOIN fin_saldo_favor_aplicacion u ON u.destino_tipo = 'ven.aplicacion_saldo_favor' AND u.destino_id = pa.id " +
            "WHERE pa.documento_id = d.id AND pa.tipo = 'saldoFavor' AND u.compensa_a_id IS NULL " +
            "AND NOT EXISTS (SELECT 1 FROM fin_saldo_favor_aplicacion c WHERE c.compensa_a_id = u.id)), 0) FROM ven_documento d",
            l => new DocumentoV(G(l, 0), l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), l.GetBoolean(6), DateOnly.FromDateTime(l.GetDateTime(7)), l.GetDateTime(8), G(l, 9), G(l, 10),
                l.IsDBNull(11) ? null : l.GetString(11), l.GetDecimal(12), l.IsDBNull(13) ? null : l.GetString(13), l.GetDecimal(14)));
        var lineas = await Filas(
            "SELECT BIN_TO_UUID(l.id), BIN_TO_UUID(l.documento_id), l.base, COALESCE(i.monto, 0) FROM ven_documento_linea l " +
            "LEFT JOIN (SELECT linea_id, SUM(monto) AS monto FROM ven_documento_linea_impuesto GROUP BY linea_id) i ON i.linea_id = l.id",
            l => new LineaV(G(l, 0), G(l, 1), l.GetDecimal(2), l.GetDecimal(3)));
        var pagos = await Filas(
            "SELECT BIN_TO_UUID(id), BIN_TO_UUID(turno_id), importe, cambio, pagado_tipo, BIN_TO_UUID(pagado_id), BIN_TO_UUID(compensa_a_id), creado_en, BIN_TO_UUID(empresa_id), BIN_TO_UUID(sucursal_id), forma_pago_id FROM pos_pago",
            l => new PagoV(G(l, 0), G(l, 1), l.GetDecimal(2), l.GetDecimal(3), l.GetString(4), G(l, 5), GN(l, 6), l.GetDateTime(7), G(l, 8), G(l, 9), l.GetString(10)));
        var turnos = await Filas(
            "SELECT BIN_TO_UUID(id), estado, abierto_en, cerrado_en, BIN_TO_UUID(empresa_id), BIN_TO_UUID(sucursal_id), fondo_inicial FROM pos_turno",
            l => new TurnoV(G(l, 0), l.GetString(1), l.GetDateTime(2), FN(l, 3), G(l, 4), G(l, 5), l.GetDecimal(6)));
        var movimientos = await Filas(
            "SELECT BIN_TO_UUID(id), secuencia, BIN_TO_UUID(concepto_id), BIN_TO_UUID(almacen_id), sentido, cantidad, existencia_resultante, creado_en, BIN_TO_UUID(empresa_id), BIN_TO_UUID(sucursal_id) FROM inv_movimiento",
            l => new MovimientoV(G(l, 0), l.GetInt64(1), G(l, 2), G(l, 3), l.GetInt32(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDateTime(7), G(l, 8), G(l, 9)));
        var saldos = await Filas(
            "SELECT BIN_TO_UUID(concepto_id), BIN_TO_UUID(almacen_id), existencia FROM inv_saldo",
            l => new SaldoV(G(l, 0), G(l, 1), l.GetDecimal(2)));
        static decimal? DN(MySqlDataReader l, int i) => l.IsDBNull(i) ? null : l.GetDecimal(i);
        var cortes = await Filas(
            "SELECT BIN_TO_UUID(id), BIN_TO_UUID(turno_id), COALESCE(diferencia_total, 0), COALESCE(tolerancia, 0), BIN_TO_UUID(autorizacion_id) FROM pos_corte WHERE tipo = 'corte' AND estado = 'vigente'",
            l => new CorteV(G(l, 0), G(l, 1), l.GetDecimal(2), l.GetDecimal(3), GN(l, 4)));
        var formas = await Filas(
            "SELECT BIN_TO_UUID(f.corte_id), f.forma_pago_id, f.declarado, f.esperado, f.diferencia FROM pos_corte_forma f JOIN pos_corte c ON c.id = f.corte_id WHERE c.tipo = 'corte' AND c.estado = 'vigente'",
            l => new CorteFormaV(G(l, 0), l.GetString(1), l.GetDecimal(2), DN(l, 3), DN(l, 4)));
        var caja = await Filas("SELECT BIN_TO_UUID(turno_id), tipo, importe FROM pos_movimiento_caja", l => new MovimientoDeCajaV(G(l, 0), l.GetString(1), l.GetDecimal(2)));
        var versionesVigentes = await Filas("SELECT COUNT(*), CAST(COALESCE(SUM(filas), 0) AS SIGNED) FROM fis_catalogo_version WHERE estado = 'vigente'", l => (l.GetInt32(0), l.GetInt32(1)));
        var catalogosSat = await Filas(
            "SELECT v.catalogo, COUNT(*) FROM fis_catalogo_valor v JOIN fis_catalogo_version r ON r.id = v.version_id WHERE r.estado = 'vigente' GROUP BY v.catalogo ORDER BY v.catalogo",
            l => (l.GetString(0), l.GetInt32(1)));
        // Taller (§2 bis): los escenarios que el historial alcanza a producir con sus días (todos con 20 o más); el consumo contra INV, siempre.
        List<EscenarioDeTallerV>? escenarios = null;
        if (desde is { } d0 && hasta is { } d1)
        {
            escenarios = [];
            foreach (var (escenario, _, sql) in ReglasDeConsistencia.EscenariosDelTaller.Where(x => x.DiasMinimos <= d1.DayNumber - d0.DayNumber + 1))
            {
                escenarios.Add(new EscenarioDeTallerV(escenario, (await Filas(sql, l => Convert.ToInt64(l.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)))[0]));
            }
        }

        // IT-595 (RC-19 y RC-20): escenarios de cotizaciones y compra por orden (los que caben en los días del historial) y lo recibido de cada orden.
        List<EscenarioComercialV>? comerciales = null;
        if (desde is { } c0 && hasta is { } c1)
        {
            comerciales = [];
            foreach (var (escenario, _, sql) in ReglasDeConsistencia.EscenariosComerciales.Where(x => x.DiasMinimos <= c1.DayNumber - c0.DayNumber + 1))
            {
                comerciales.Add(new EscenarioComercialV(escenario, (await Filas(sql, l => Convert.ToInt64(l.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)))[0]));
            }
        }

        var lineasDeOrden = await Filas(
            "SELECT BIN_TO_UUID(cl.id), ol.cantidad, COALESCE(SUM(rl.cantidad_recibida), 0) FROM com_orden o JOIN com_compra_linea cl ON cl.compra_id = o.compra_id " +
            "JOIN com_orden_linea ol ON ol.orden_id = o.id AND ol.orden = cl.orden LEFT JOIN com_recepcion_linea rl ON rl.compra_linea_id = cl.id GROUP BY cl.id, ol.cantidad",
            l => new LineaDeOrdenV(G(l, 0), l.GetDecimal(1), l.GetDecimal(2)));
        var recepcionesDeOrden = await Filas(
            "SELECT BIN_TO_UUID(rl.id), rl.cantidad_recibida, rl.cantidad_danada, m.cantidad, m.sentido FROM com_recepcion_linea rl JOIN com_compra_linea cl ON cl.id = rl.compra_linea_id " +
            "JOIN com_orden o ON o.compra_id = cl.compra_id LEFT JOIN inv_movimiento m ON m.id = rl.movimiento_id",
            l => new RecepcionDeOrdenV(G(l, 0), l.GetDecimal(1), l.GetDecimal(2), DN(l, 3), l.IsDBNull(4) ? null : l.GetInt32(4)));

        var consumos = await Filas(
            "SELECT BIN_TO_UUID(l.id), l.cantidad_consumida, COALESCE(SUM(CASE WHEN r.sentido = 'entrega' THEN r.cantidad END), 0), COALESCE(SUM(CASE WHEN r.sentido = 'devolucion' THEN r.cantidad END), 0) " +
            "FROM tal_orden_linea l LEFT JOIN tal_entrega_refaccion r ON r.orden_linea_id = l.id WHERE l.tipo = 'refaccion' GROUP BY l.id, l.cantidad_consumida",
            l => new ConsumoDeTallerV(G(l, 0), l.GetDecimal(1), l.GetDecimal(2), l.GetDecimal(3)));
        var entregas = await Filas(
            "SELECT BIN_TO_UUID(r.id), r.sentido, r.cantidad, m.cantidad, m.sentido FROM tal_entrega_refaccion r LEFT JOIN inv_movimiento m ON m.id = r.movimiento_id",
            l => new EntregaDeTallerV(G(l, 0), l.GetString(1), l.GetDecimal(2), DN(l, 3), l.IsDBNull(4) ? null : l.GetInt32(4)));
        // IT-588 e IT-718 (RC-16): toda columna de texto, salvo catálogos del SAT, XML timbrado, idempotencia y bitácora (copias de lo que ya se revisa)
        // y las tablas de ReglasDeConsistencia.TablasExcluidasDeRc16 (cada exclusión está documentada allí).
        var columnas = await Filas(
            ReglasDeConsistencia.ConsultaDeColumnasDeTexto,
            l => (Tabla: l.GetString(0), Columna: l.GetString(1)));
        var textos = new List<TextoRevisadoV>();
        foreach (var (tabla, columna) in columnas)
        {
            var conMarca = (await Filas(ReglasDeConsistencia.ConsultaDeTexto(tabla, columna, TelefonosVerosimiles), l => Convert.ToInt64(l.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)))[0];
            textos.Add(new TextoRevisadoV(tabla + "." + columna, conMarca));
        }

        // IT-720 (DEC-291, RC-16): ningún RFC de tercero es el genérico ni trae dígito verificador válido. Quedan fuera el público en general (mostrador)
        // y los receptores fiscales de prueba del SAT (RC-18), que son datos del SAT y sí lo traen válido.
        var delSat = DatosDeLaDemo.Actual.Terceros.GetProperty("fiscal").GetProperty("receptores").EnumerateArray().Select(r => r.GetProperty("rfc").GetString()!).ToHashSet(StringComparer.Ordinal);
        var rfcs = await Filas("SELECT identificador_fiscal FROM ter_tercero WHERE es_publico_general = 0 AND identificador_fiscal IS NOT NULL", l => l.GetString(0));
        textos.Add(new TextoRevisadoV("ter_tercero.identificador_fiscal (RFC genérico o con dígito válido)",
            DatosVerosimiles.CuantosDelatan(rfcs, delSat)));

        // IT-588 (RC-17): las tablas de pantallas de Datos/pantallas.json; las de historial, solo con historial declarado.
        var tablasDeModulos = new List<TablaDeModuloV>();
        // IT-763: el saldo a favor se aplica al documento del cierre técnico del taller, que con menos de 8 días de historial no llega (ReglasDeConsistencia.TablaExigidaConDias).
        var diasDelHistorial = desde is { } t0 && hasta is { } t1 ? t1.DayNumber - t0.DayNumber + 1 : 0;
        foreach (var (modulo, tabla) in TablasDePantallas(desde is not null && hasta is not null))
        {
            if (!ReglasDeConsistencia.TablaExigidaConDias(tabla, diasDelHistorial))
            {
                continue;
            }

            tablasDeModulos.Add(new TablaDeModuloV(modulo, tabla, (await Filas($"SELECT COUNT(*) FROM `{tabla}`", l => Convert.ToInt64(l.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)))[0]));
        }

        // IT-591 (RC-18): la facturación queda lista para el sandbox sin llave en la base (la captura el dueño en Configuración fiscal → Proveedor).
        var emisorDeLaDemo = DatosDeLaDemo.Actual.Terceros.GetProperty("fiscal").GetProperty("emisor");
        var emisores = await Filas("SELECT rfc, ambiente FROM fis_emisor", l => (Rfc: l.GetString(0), Ambiente: l.GetString(1)));
        var codigos = await Filas("SELECT codigo_postal FROM fis_sucursal", l => l.GetString(0));
        var credenciales = (await Filas("SELECT COUNT(*) FROM fis_credencial", l => Convert.ToInt64(l.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)))[0];
        var fiscalDeLaDemo = new List<FiscalDeLaDemoV>
        {
            new("emisor de pruebas del sandbox", emisores.Count != 1 || emisores[0].Rfc != emisorDeLaDemo.GetProperty("rfc").GetString()),
            new("emisor en ambiente pruebas", emisores.Count != 1 || emisores[0].Ambiente != "pruebas"),
            new("sin credencial del proveedor en la base", credenciales != 0),
            new("sucursal con el código postal del emisor", codigos.Count == 0 || codigos.Any(c => c != emisorDeLaDemo.GetProperty("codigoPostal").GetString())),
        };

        var (empresa, suc) = sucursal.Count > 0 ? sucursal[0] : (Guid.Empty, Guid.Empty);
        return new DatosDeValidacion(documentos, lineas, pagos, turnos, movimientos, saldos, empresa, suc, desde, hasta, Cortes: cortes, FormasDeCorte: formas, MovimientosDeCaja: caja,
            CatalogosSat: new CatalogosSatV(versionesVigentes[0].Item1, versionesVigentes[0].Item2, catalogosSat),
            EscenariosDeTaller: escenarios, ConsumosDeTaller: consumos, EntregasDeTaller: entregas, Textos: textos, TablasDeModulos: tablasDeModulos, FiscalDeLaDemo: fiscalDeLaDemo,
            EscenariosComerciales: comerciales, LineasDeOrden: lineasDeOrden, RecepcionesDeOrden: recepcionesDeOrden);
    }

    /// <summary>(módulo, tabla) que exige RC-17, de <c>Datos/pantallas.json</c>; los nombres solo admiten minúsculas, dígitos y guion bajo.</summary>
    public static IReadOnlyList<(string Modulo, string Tabla)> TablasDePantallas(bool conHistorial)
    {
        using var documento = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Datos", "pantallas.json")));
        var lista = new List<(string, string)>();
        foreach (var m in documento.RootElement.GetProperty("exigidas").EnumerateArray())
        {
            var modulo = m.GetProperty("modulo").GetString()!;
            foreach (var grupo in conHistorial ? new[] { "tablas", "historial" } : ["tablas"])
            {
                if (m.TryGetProperty(grupo, out var tablas))
                {
                    lista.AddRange(tablas.EnumerateArray().Select(t => t.GetString()!).Where(t => t.All(ch => ch is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')).Select(t => (modulo, t)));
                }
            }
        }

        return lista;
    }
}

/// <summary><c>historial.json</c>: lo que <c>generar</c> declara del historial (desde, hasta, días, semilla). Lo leen <c>validar</c> y <c>volcar</c>.</summary>
public static class HistorialDeclarado
{
    public const string Archivo = "historial.json";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public sealed record Datos(string Desde, string Hasta, int Dias, int Semilla);

    public static async Task EscribirAsync(string salida, Opciones o, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(o);
        var datos = new Datos(o.Fin.AddDays(1 - o.Dias).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), o.Fin.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), o.Dias, o.Semilla);
        await File.WriteAllTextAsync(Path.Combine(salida, Archivo), JsonSerializer.Serialize(datos, Web), cancelacion);
    }

    public static async Task<Datos?> LeerDatosAsync(string salida, CancellationToken cancelacion)
    {
        var ruta = Path.Combine(salida, Archivo);
        return File.Exists(ruta) ? JsonSerializer.Deserialize<Datos>(await File.ReadAllTextAsync(ruta, cancelacion), Web) : null;
    }

    public static async Task<(DateOnly? Desde, DateOnly? Hasta)> LeerAsync(string salida, CancellationToken cancelacion)
    {
        var d = await LeerDatosAsync(salida, cancelacion);
        return d is null ? (null, null)
            : (DateOnly.ParseExact(d.Desde, "yyyy-MM-dd", CultureInfo.InvariantCulture), DateOnly.ParseExact(d.Hasta, "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }
}
