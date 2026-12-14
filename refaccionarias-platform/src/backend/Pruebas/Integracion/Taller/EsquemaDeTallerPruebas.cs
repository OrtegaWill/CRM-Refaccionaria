using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-388 (OC-06; SPEC-TAL-001 §4, modelo común D y §6.1 punto 3): <c>tal/0001</c> aplica sobre una base limpia y repetirlo no cambia nada; la base rechaza lo que las
/// reglas prohíben (estado fuera de la tabla B, cancelada sin su hora, dos listas activas para el mismo tipo, aceptación a medias, folio repetido). Datos ficticios; las
/// llaves foráneas se apagan solo en la conexión que arma la fila, porque lo que se prueba son las restricciones propias de TAL.
/// </summary>
public sealed class EsquemaDeTallerPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Id1 = "UNHEX('00000000000070008000000000000001')";
    private const string Id2 = "UNHEX('00000000000070008000000000000002')";
    private const string Id3 = "UNHEX('00000000000070008000000000000003')";
    private const string Ahora = "'2026-12-06 10:00:00.000'";

    private static readonly string[] TablasDeTaller =
    [
        "tal_actividad", "tal_actividad_tramo", "tal_asignacion", "tal_autorizacion", "tal_autorizacion_linea", "tal_bahia", "tal_cierre", "tal_cierre_linea", "tal_cita", "tal_consumo_no_cobrado", "tal_control_calidad", "tal_control_calidad_prueba", "tal_entrega", "tal_entrega_refaccion", "tal_garantia", "tal_hallazgo", "tal_linea_surtido", "tal_lista_verificacion", "tal_lista_verificacion_punto", "tal_orden",
        "tal_orden_evento",
        "tal_orden_linea", "tal_pertenencia", "tal_presupuesto", "tal_presupuesto_linea", "tal_presupuesto_linea_autorizacion", "tal_presupuesto_linea_impuesto", "tal_recepcion", "tal_recepcion_borrador",
        "tal_recepcion_campo", "tal_sustitucion", "tal_sustitucion_impuesto", "tal_tecnico", "tal_verificacion_respuesta",
    ];

    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);
        return cadena;
    }

    private static async Task<List<string>> LeerAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => Convert.ToString(lector.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand("SET FOREIGN_KEY_CHECKS = 0; " + sql, conexion);
        _ = await comando.ExecuteNonQueryAsync();
    }

    private static async Task<MySqlException> RechazoAsync(string cadena, string sql) => await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena, sql));

    /// <summary>Una orden válida; <paramref name="cambios"/> reemplaza columnas por nombre.</summary>
    private static string Orden(string id, int folio, params (string Columna, string Valor)[] cambios)
    {
        var columnas = new Dictionary<string, string>
        {
            ["id"] = id,
            ["empresa_id"] = Id1,
            ["sucursal_id"] = Id2,
            ["folio_serie"] = "'S1S-'",
            ["folio_numero"] = folio.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["folio"] = $"'S1S-{folio:D6}'",
            ["estado"] = "'recibida'",
            ["estado_desde"] = Ahora,
            ["cliente_id"] = Id3,
            ["cliente_nombre"] = "'Cliente de prueba'",
            ["unidad_id"] = Id3,
            ["unidad_tipo_id"] = Id3,
            ["unidad_identificador"] = "'U-0001'",
            ["unidad_descripcion"] = "'Unidad de prueba'",
            ["motivo_ingreso"] = "'Revisión'",
            ["asesor_id"] = Id3,
            ["creado_en"] = Ahora,
        };
        foreach (var (columna, valor) in cambios)
        {
            columnas[columna] = valor;
        }

        return $"INSERT INTO tal_orden ({string.Join(", ", columnas.Keys)}) VALUES ({string.Join(", ", columnas.Values)});";
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT388_2_tal_0001_aplica_sobre_una_base_limpia_y_repetir_no_cambia_nada()
    {
        var cadena = await BaseMigradaAsync();

        Assert.Equal(
            TablasDeTaller,
            await LeerAsync(cadena, "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name LIKE 'tal\\_%' AND table_name <> 'tal_migracion' ORDER BY table_name"));
        Assert.Equal(["1|orden_recepcion_y_listas"], await LeerAsync(cadena, "SELECT orden, nombre FROM tal_migracion WHERE orden = 1"));
        Assert.Empty(await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto));
        // No se siembra ninguna lista, campo, técnico, bahía ni importe: son datos del negocio.
        foreach (var tabla in TablasDeTaller)
        {
            Assert.Equal(["0"], await LeerAsync(cadena, $"SELECT COUNT(*) FROM {tabla}"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT388_2_la_base_rechaza_un_estado_fuera_de_la_lista_y_exige_la_hora_de_cancelacion_y_de_entrega()
    {
        var cadena = await BaseMigradaAsync();

        await EjecutarAsync(cadena, Orden(Id1, 1));
        Assert.Contains("ck_tal_orden_estado", (await RechazoAsync(cadena, Orden(Id2, 2, ("estado", "'inventado'")))).Message, StringComparison.Ordinal);
        Assert.Contains("ck_tal_orden_cancelada", (await RechazoAsync(cadena, Orden(Id2, 2, ("estado", "'cancelada'")))).Message, StringComparison.Ordinal);
        Assert.Contains("ck_tal_orden_cancelada", (await RechazoAsync(cadena, Orden(Id2, 2, ("cancelada_en", Ahora)))).Message, StringComparison.Ordinal);
        Assert.Contains("ck_tal_orden_entregada", (await RechazoAsync(cadena, Orden(Id2, 2, ("estado", "'entregada'")))).Message, StringComparison.Ordinal);
        Assert.Contains("ck_tal_orden_tipo", (await RechazoAsync(cadena, Orden(Id2, 2, ("tipo", "'otro'")))).Message, StringComparison.Ordinal);
        await EjecutarAsync(cadena, Orden(Id2, 2, ("estado", "'cancelada'"), ("cancelada_en", Ahora)));
        Assert.Equal(["2"], await LeerAsync(cadena, "SELECT COUNT(*) FROM tal_orden"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT388_2_el_folio_es_unico_por_sucursal_y_el_renglon_de_bitacora_por_orden()
    {
        var cadena = await BaseMigradaAsync();
        await EjecutarAsync(cadena, Orden(Id1, 1));

        Assert.Contains("uq_tal_orden_sucursal_id_folio_serie_folio_numero", (await RechazoAsync(cadena, Orden(Id2, 1))).Message, StringComparison.Ordinal);

        string Evento(string id, int numero) =>
            $"INSERT INTO tal_orden_evento (id, empresa_id, sucursal_id, orden_id, numero, accion, estado_anterior, estado_nuevo, momento) VALUES ({id}, {Id1}, {Id2}, {Id1}, {numero}, 'abrir', NULL, 'recibida', {Ahora});";
        await EjecutarAsync(cadena, Evento(Id1, 1));
        Assert.Contains("uq_tal_orden_evento_orden_id_numero", (await RechazoAsync(cadena, Evento(Id2, 1))).Message, StringComparison.Ordinal);
        Assert.Contains("ck_tal_orden_evento_estado_nuevo", (await RechazoAsync(cadena, Evento(Id2, 2).Replace("'recibida'", "'inventado'", StringComparison.Ordinal))).Message, StringComparison.Ordinal);
        await EjecutarAsync(cadena, Evento(Id2, 2));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT388_2_una_sola_lista_activa_por_momento_y_tipo_de_unidad_y_la_inactiva_no_cuenta()
    {
        var cadena = await BaseMigradaAsync();
        string Lista(string id, string tipo, int activa) =>
            $"INSERT INTO tal_lista_verificacion (id, empresa_id, nombre, momento, tipo_unidad_id, activa, creado_en) VALUES ({id}, {Id1}, 'Lista de prueba', 'ingreso', {tipo}, {activa}, {Ahora});";

        await EjecutarAsync(cadena, Lista(Id1, "NULL", 1));
        Assert.Contains("uq_tal_lista_verificacion_empresa_id_momento_vigente_clave", (await RechazoAsync(cadena, Lista(Id2, "NULL", 1))).Message, StringComparison.Ordinal);
        await EjecutarAsync(cadena, Lista(Id2, Id3, 1)); // otra lista, de un tipo de unidad concreto
        await EjecutarAsync(cadena, Lista(Id3, "NULL", 0)); // inactiva: no choca
        Assert.Equal(["3"], await LeerAsync(cadena, "SELECT COUNT(*) FROM tal_lista_verificacion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT388_2_la_aceptacion_va_completa_o_no_va_y_no_convive_con_su_motivo_y_el_combustible_es_de_la_lista()
    {
        var cadena = await BaseMigradaAsync();
        string Recepcion(string id, string extra, string valores) =>
            $"INSERT INTO tal_recepcion (id, empresa_id, sucursal_id, orden_id, medida_uso, recibio_id, recibida_en, creado_en{extra}) VALUES ({id}, {Id1}, {Id2}, {id}, 'km', {Id3}, {Ahora}, {Ahora}{valores});";

        Assert.Contains("ck_tal_recepcion_aceptacion", (await RechazoAsync(cadena, Recepcion(Id1, ", aceptacion_archivo_id", $", {Id3}"))).Message, StringComparison.Ordinal);
        Assert.Contains("ck_tal_recepcion_sin_aceptacion_motivo", (await RechazoAsync(cadena, Recepcion(Id1, ", aceptacion_archivo_id, aceptacion_nombre, aceptacion_momento, aceptacion_huella, sin_aceptacion_motivo",
            $", {Id3}, 'Quien acepta', {Ahora}, '{new string('a', 64)}', 'No quiso'"))).Message, StringComparison.Ordinal);
        Assert.Contains("ck_tal_recepcion_nivel_combustible", (await RechazoAsync(cadena, Recepcion(Id1, ", nivel_combustible", ", '2/3'"))).Message, StringComparison.Ordinal);
        await EjecutarAsync(cadena, Recepcion(Id1, ", aceptacion_archivo_id, aceptacion_nombre, aceptacion_momento, aceptacion_huella, nivel_combustible", $", {Id3}, 'Quien acepta', {Ahora}, '{new string('a', 64)}', '3/4'"));
        await EjecutarAsync(cadena, Recepcion(Id2, ", sin_aceptacion_motivo", ", 'Cliente ausente'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT388_2_la_cita_cancelada_exige_motivo_y_la_cumplida_exige_orden()
    {
        var cadena = await BaseMigradaAsync();
        string Cita(string id, string estado, string motivo, string orden) =>
            $"INSERT INTO tal_cita (id, empresa_id, sucursal_id, cliente_id, cliente_nombre, motivo, momento, duracion_min, estado, motivo_cancelacion, orden_id, creado_en) VALUES ({id}, {Id1}, {Id2}, {Id3}, 'Cliente de prueba', 'Revisión', {Ahora}, 60, '{estado}', {motivo}, {orden}, {Ahora});";

        Assert.Contains("ck_tal_cita_cancelada", (await RechazoAsync(cadena, Cita(Id1, "cancelada", "NULL", "NULL"))).Message, StringComparison.Ordinal);
        Assert.Contains("ck_tal_cita_cumplida", (await RechazoAsync(cadena, Cita(Id1, "cumplida", "NULL", "NULL"))).Message, StringComparison.Ordinal);
        await EjecutarAsync(cadena, Cita(Id1, "cancelada", "'Cambió de fecha'", "NULL"));
        await EjecutarAsync(cadena, Cita(Id2, "cumplida", "NULL", Id1));
        Assert.Contains("uq_tal_cita_orden_id", (await RechazoAsync(cadena, Cita(Id3, "cumplida", "NULL", Id1))).Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT_528_el_impuesto_copiado_de_una_sustitucion_no_es_negativo()
    {
        var cadena = await BaseMigradaAsync();
        static string Impuesto(string id, string clave, string tasa, string monto) =>
            "INSERT INTO tal_sustitucion_impuesto (id, empresa_id, sucursal_id, sustitucion_id, clave, nombre, tasa, monto, creado_en) "
            + $"VALUES ({id}, {Id1}, {Id2}, {Id3}, '{clave}', 'IVA ficticio', {tasa}, {monto}, {Ahora})";

        await EjecutarAsync(cadena, Impuesto(Id1, "002", "0.16", "127.9056"));
        Assert.Contains("ck_tal_sustitucion_impuesto_monto", (await RechazoAsync(cadena, Impuesto(Id2, "003", "0.16", "-0.0001"))).Message, StringComparison.Ordinal);
        Assert.Contains("ck_tal_sustitucion_impuesto_tasa", (await RechazoAsync(cadena, Impuesto(Id2, "003", "-0.01", "1"))).Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT_619_tal_0011_agrega_el_origen_del_precio_nulo_y_restringido_en_la_linea_y_en_su_copia()
    {
        var cadena = await BaseMigradaAsync();

        Assert.Equal(
            ["tal_orden_linea|YES|varchar(10)", "tal_presupuesto_linea|YES|varchar(10)"],
            await LeerAsync(cadena, "SELECT CONCAT(table_name, '|', is_nullable, '|', column_type) FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = 'precio_origen' "
                + "AND table_name LIKE 'tal\\_%' ORDER BY table_name"));
        var restricciones = await LeerAsync(
            cadena, "SELECT CONCAT(constraint_name, '|', check_clause) FROM information_schema.check_constraints WHERE constraint_schema = DATABASE() "
            + "AND constraint_name LIKE 'ck\\_tal\\_%precio\\_origen' ORDER BY constraint_name");
        Assert.Equal(["ck_tal_orden_linea_precio_origen", "ck_tal_presupuesto_linea_precio_origen"], restricciones.Select(r => r.Split('|')[0]));
        Assert.All(restricciones, r => Assert.True(r.Contains("'empresa'", StringComparison.Ordinal) && r.Contains("'sucursal'", StringComparison.Ordinal) && r.Contains("is null", StringComparison.Ordinal), r));
        Assert.Equal(["11|origen_del_precio"], await LeerAsync(cadena, "SELECT orden, nombre FROM tal_migracion WHERE orden = 11"));
    }
}
