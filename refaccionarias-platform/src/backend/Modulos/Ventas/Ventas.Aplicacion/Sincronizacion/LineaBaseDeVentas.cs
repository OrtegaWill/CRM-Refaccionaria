using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base y conciliación de VEN (SPEC-SYN-002 §7.2, §8.6 y §8.10; IT-542). <c>ExportarAsync</c> (sucursal) lee por la conexión de la operación, así que ve la
/// lectura consistente que abre SYN, y entrega las filas de la sucursal en bloques y en orden de carga (el padre antes que sus líneas). Las reglas de descuento son
/// de la empresa. <c>CargarAsync</c> (central) solo inserta lo que falta: repetir un bloque no cambia nada. Un bloque con una fila, un identificador o una referencia
/// de otra empresa o sucursal, o a un padre que no se ha cargado, se rechaza completo (lanza, y SYN revierte).
/// </summary>
public sealed class ExportadorDeLineaBaseDeVentas(ComandosSql sql, ISucursales sucursales, IPeriodosDeReporte periodos) : IExportadorDeLineaBase
{
    private const int Formato = 1;

    /// <summary>Filas por bloque. Valor técnico revisable.</summary>
    private const int FilasPorBloque = 500;

    /// <summary>Columnas: <c>g</c> identificador, <c>t</c> texto, <c>d</c> decimal, <c>n</c> entero, <c>f</c> fecha y hora universal, <c>a</c> fecha sin hora.</summary>
    private sealed record Columna(string Nombre, char Tipo);

    /// <summary>
    /// Una tabla que viaja: sus columnas (lista cerrada: ningún nombre de columna sale de lo recibido) y a qué filas de VEN apunta. Sin columna <c>sucursal_id</c>, la
    /// sucursal es la de su primer padre.
    /// </summary>
    private sealed record Tabla(string Nombre, IReadOnlyList<Columna> Columnas, IReadOnlyList<(string Columna, string Tabla)> Padres)
    {
        public bool TieneSucursal => Columnas.Any(c => c.Nombre == "sucursal_id");

        /// <summary>Las reglas de descuento son el único dato de empresa: no tienen sucursal ni padre.</summary>
        public bool DeEmpresa => !TieneSucursal && Padres.Count == 0;
    }

    private const string Alta = " creado_en:f creado_por:g dispositivo_id:g";
    private const string Cambio = " actualizado_en:f actualizado_por:g version:n";
    private const string Folio = " folio_serie:t folio_numero:n folio:t";
    private const string Totales4 = " subtotal:d descuento_total:d impuestos:d total:d";
    private const string Precios = " lista_precio_id:g precio_lista:d precio_manual:d precio_aplicado:d descuento_tipo:t descuento_porcentaje:d descuento_monto:d descuento_regla_id:g base:d importe:d precio_origen:t";

    /// <summary>
    /// Columnas agregadas después del formato 1 (IT-603; IT-608 con tabla, porque en <c>ven_documento</c> las de unidad sí son obligatorias): un bloque de una sucursal anterior que no las trae
    /// se carga con nulo; las demás siguen siendo obligatorias.
    /// </summary>
    private static readonly HashSet<string> Agregadas = new(["precio_origen", "ven_cotizacion.unidad_identificador", "ven_cotizacion.unidad_descripcion"], StringComparer.Ordinal);
    private const string Impuesto = " numero:n clave:t nombre:t tasa:d monto:d";
    private const string Autorizado = " accion:t excepcion:t autorizacion_id:g autorizador_id:g";

    /// <summary>En orden de carga.</summary>
    private static readonly Tabla[] Tablas =
    [
        Nueva("ven_regla_descuento", "id:g empresa_id:g tipo:t nombre:t concepto_id:g categoria_id:g cantidad_minima:d porcentaje:d vigente_desde:f vigente_hasta:f activa:n" + Alta + Cambio, ""),
        Nueva(
            "ven_cotizacion",
            "id:g empresa_id:g sucursal_id:g" + Folio + " cliente_id:g cliente_nombre:t unidad_id:g unidad_identificador:t unidad_descripcion:t estado:t vigente_hasta:a moneda:t precios_con_impuesto:n" + Totales4
            + " perdida_motivo_id:g perdida_comentario:t observaciones:t contexto_tipo:t contexto_id:g contexto_texto:t huella:t" + Alta + Cambio,
            ""),
        Nueva(
            "ven_cotizacion_linea",
            "id:g empresa_id:g sucursal_id:g cotizacion_id:g numero:n concepto_id:g tipo_concepto:t codigo:t descripcion:t unidad_clave:t unidad_nombre:t cantidad:d cantidad_convertida:d" + Precios,
            "cotizacion_id:ven_cotizacion"),
        Nueva("ven_cotizacion_linea_impuesto", "id:g empresa_id:g linea_id:g" + Impuesto, "linea_id:ven_cotizacion_linea"),
        Nueva("ven_cotizacion_linea_autorizacion", "id:g empresa_id:g linea_id:g" + Autorizado, "linea_id:ven_cotizacion_linea"),
        Nueva(
            "ven_documento",
            "id:g empresa_id:g sucursal_id:g" + Folio + " cliente_id:g cliente_nombre:t unidad_id:g unidad_identificador:t unidad_descripcion:t estado:t clase:t origen_tipo:t origen_id:g vendedor_id:g turno_id:g moneda:t precios_con_impuesto:n" + Totales4
            + " a_credito:n importe_a_credito:d importe_pagado:d importe_anticipos:d importe_saldo_favor:d importe_devuelto:d saldo_por_pagar:d fecha_local:a autorizacion_credito_id:g observaciones:t huella:t"
            + Alta + Cambio,
            ""),
        Nueva(
            "ven_documento_linea",
            "id:g empresa_id:g sucursal_id:g documento_id:g numero:n concepto_id:g tipo_concepto:t codigo:t descripcion:t unidad_clave:t unidad_nombre:t categoria_nombre:t marca_nombre:t cantidad:d" + Precios
            + " costo_unitario:d surtida_por_origen:n almacen_id:g cantidad_devuelta:d origen_linea_id:g creado_en:f",
            "documento_id:ven_documento"),
        Nueva("ven_documento_linea_impuesto", "id:g empresa_id:g linea_id:g" + Impuesto, "linea_id:ven_documento_linea"),
        Nueva("ven_documento_linea_autorizacion", "id:g empresa_id:g linea_id:g" + Autorizado + " heredada:n", "linea_id:ven_documento_linea"),
        Nueva("ven_documento_pago_aplicado", "id:g empresa_id:g sucursal_id:g documento_id:g tipo:t importe:d saldo_resultante:d pagado_resultante:d" + Alta, "documento_id:ven_documento"),
        Nueva(
            "ven_anticipo",
            "id:g empresa_id:g sucursal_id:g" + Folio + " cliente_id:g cliente_nombre:t origen_tipo:t origen_id:g importe:d moneda:t motivo_id:g turno_id:g" + Alta + Cambio,
            ""),
        Nueva(
            "ven_cancelacion",
            "id:g empresa_id:g sucursal_id:g documento_id:g motivo_id:g autorizacion_id:g importe:d importe_reembolsado:d saldo_favor_generado:d observaciones:t" + Alta,
            "documento_id:ven_documento"),
        Nueva(
            "ven_devolucion",
            "id:g empresa_id:g sucursal_id:g documento_id:g" + Folio + " resolucion:t motivo_id:g importe:d importe_saldo_pendiente:d importe_credito:d importe_caja:d importe_saldo_favor_aplicado:d "
            + "importe_anticipos:d importe_reembolsado:d importe_saldo_favor:d saldo_favor_id:g autorizacion_id:g autorizacion_plazo_id:g observaciones:t" + Alta,
            "documento_id:ven_documento"),
        Nueva(
            "ven_devolucion_linea",
            "id:g empresa_id:g sucursal_id:g devolucion_id:g documento_id:g linea_id:g numero:n concepto_id:g cantidad:d importe:d base:d destino:t almacen_id:g costo_unitario:d movimiento_id:g creado_en:f",
            "devolucion_id:ven_devolucion documento_id:ven_documento linea_id:ven_documento_linea"),
        Nueva("ven_devolucion_linea_impuesto", "id:g empresa_id:g devolucion_linea_id:g" + Impuesto, "devolucion_linea_id:ven_devolucion_linea"),
        Nueva(
            "ven_anticipo_aplicacion",
            "id:g empresa_id:g sucursal_id:g anticipo_id:g tipo:t documento_id:g importe:d compensa_a_id:g origen_tipo:t origen_id:g importe_reembolsado:d saldo_favor_id:g motivo_id:g autorizacion_id:g turno_id:g" + Alta,
            "anticipo_id:ven_anticipo documento_id:ven_documento compensa_a_id:ven_anticipo_aplicacion"),
    ];

    public string Modulo => "ven";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in Tablas)
        {
            // La reversa de un anticipo apunta a la aplicación que compensa: las originales van primero.
            string[] pasadas = tabla.Nombre == "ven_anticipo_aplicacion" ? [" AND t.compensa_a_id IS NULL", " AND t.compensa_a_id IS NOT NULL"] : [string.Empty];
            foreach (var pasada in pasadas)
            {
                await foreach (var filas in LeerAsync(tabla, pasada, empresaId, sucursalId, cancelacion))
                {
                    yield return new BloqueDeLineaBase(Modulo, ++numero, Escribir(tabla, filas));
                }
            }
        }
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        var (tabla, filas) = Interpretar(bloque.Contenido);

        // BR-CORE-001 y 002: todo el bloque es de la sucursal autenticada, o no se escribe nada.
        if (filas.Any(f => f["empresa_id"] is not Guid e || e != contexto.EmpresaId || (tabla.TieneSucursal && (f["sucursal_id"] is not Guid s || s != contexto.SucursalId))))
        {
            throw Rechazo("trae una fila de otra empresa o sucursal");
        }

        var comprobados = new HashSet<(string, Guid)>();
        foreach (var fila in filas)
        {
            foreach (var (columna, padre) in tabla.Padres)
            {
                if (fila[columna] is Guid id && !comprobados.Contains((padre, id)))
                {
                    await ComprobarPadreAsync(padre, id, contexto, cancelacion);
                    _ = comprobados.Add((padre, id));
                }
            }

            if (await YaEstaAsync(tabla, fila, contexto, cancelacion))
            {
                continue;
            }

            try
            {
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO {tabla.Nombre} ({string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}) VALUES ({string.Join(", ", tabla.Columnas.Select(c => "@" + c.Nombre))})",
                    cancelacion, [.. tabla.Columnas.Select(c => ("@" + c.Nombre, fila[c.Nombre]))]);
            }
            catch (DbException ex) when (ex.SqlState == "23000" || ex is MySqlException { Number: 3819 })
            {
                throw new InvalidOperationException("ven.linea_base.rechazada: una fila rompe una llave o una regla de " + tabla.Nombre + ".", ex);
            }
        }
    }

    /// <summary>
    /// Totales para la conciliación (§8.10): número e importe de ventas (por la fecha local del documento), cancelaciones y devoluciones (por el día en que se hicieron,
    /// con la zona de la sucursal) y el neto. De todo el historial (la línea base), además las filas de cada tabla y sus importes.
    /// </summary>
    public async Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        var todo = desde == DateOnly.MinValue && hasta == DateOnly.MaxValue;
        var totales = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        if ((await sucursales.ListarTodasAsync(cancelacion)).FirstOrDefault(s => s.Id == sucursalId) is not { } sucursal)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        DateTimeOffset? inicio = null;
        DateTimeOffset? fin = null;
        if (!todo)
        {
            var periodo = await periodos.ResolverAsync(sucursal.EmpresaId, sucursalId, desde, hasta, cancelacion);
            (inicio, fin) = (periodo.Inicio, periodo.FinExcluido);
        }

        (totales["ventas"], totales["importeVentas"]) = await ContarYSumarAsync(
            "SELECT COUNT(*), COALESCE(SUM(total), 0) FROM ven_documento WHERE empresa_id = @e AND sucursal_id = @s AND (@d IS NULL OR fecha_local >= @d) AND (@h IS NULL OR fecha_local <= @h)",
            cancelacion, ("@e", sucursal.EmpresaId), ("@s", sucursalId), ("@d", todo ? null : desde.ToDateTime(TimeOnly.MinValue)), ("@h", todo ? null : hasta.ToDateTime(TimeOnly.MinValue)));
        (totales["cancelaciones"], totales["importeCancelaciones"]) = await ContarYSumarAsync(
            "SELECT COUNT(*), COALESCE(SUM(importe), 0) FROM ven_cancelacion WHERE empresa_id = @e AND sucursal_id = @s AND (@i IS NULL OR creado_en >= @i) AND (@f IS NULL OR creado_en < @f)",
            cancelacion, ("@e", sucursal.EmpresaId), ("@s", sucursalId), ("@i", inicio), ("@f", fin));
        (totales["devoluciones"], totales["importeDevoluciones"]) = await ContarYSumarAsync(
            "SELECT COUNT(*), COALESCE(SUM(importe), 0) FROM ven_devolucion WHERE empresa_id = @e AND sucursal_id = @s AND (@i IS NULL OR creado_en >= @i) AND (@f IS NULL OR creado_en < @f)",
            cancelacion, ("@e", sucursal.EmpresaId), ("@s", sucursalId), ("@i", inicio), ("@f", fin));
        totales["importeNeto"] = totales["importeVentas"] - totales["importeCancelaciones"] - totales["importeDevoluciones"];

        if (!todo)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        foreach (var tabla in Tablas)
        {
            totales["filas." + tabla.Nombre] = await sql.ContarAsync(
                $"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE " + Alcance(tabla), cancelacion, ("@e", sucursal.EmpresaId), ("@s", sucursalId));
        }

        foreach (var (nombre, tabla, columna) in new[]
        {
            ("saldoPorPagar", "ven_documento", "saldo_por_pagar"), ("importePagado", "ven_documento", "importe_pagado"), ("importeLineas", "ven_documento_linea", "importe"),
            ("importeImpuestosDeLineas", "ven_documento_linea_impuesto", "monto"), ("importePagosAplicados", "ven_documento_pago_aplicado", "importe"),
            ("importeCotizado", "ven_cotizacion", "total"), ("importeDeAnticipos", "ven_anticipo", "importe"), ("importeAplicadoDeAnticipos", "ven_anticipo_aplicacion", "importe"),
        })
        {
            totales[nombre] = (await ContarYSumarAsync(
                $"SELECT COUNT(*), COALESCE(SUM(t.{columna}), 0) FROM {tabla} t WHERE " + Alcance(Tablas.First(x => x.Nombre == tabla)),
                cancelacion, ("@e", sucursal.EmpresaId), ("@s", sucursalId))).Suma;
        }

        return new TotalesDeModulo(Modulo, totales);
    }

    private async Task<(decimal Numero, decimal Suma)> ContarYSumarAsync(string consulta, CancellationToken ct, params (string Nombre, object? Valor)[] parametros) =>
        (await sql.ListarAsync(consulta, l => (Convert.ToDecimal(l.GetValue(0), CultureInfo.InvariantCulture), l.GetDecimal(1)), ct, parametros))[0];

    /// <summary>Las filas de esta sucursal (o de la empresa, en las reglas), con los parámetros <c>@e</c> y <c>@s</c>.</summary>
    private static string Alcance(Tabla tabla)
    {
        if (tabla.DeEmpresa)
        {
            return "t.empresa_id = @e";
        }

        if (tabla.TieneSucursal)
        {
            return "t.empresa_id = @e AND t.sucursal_id = @s";
        }

        var (columna, padre) = tabla.Padres[0];
        return $"t.empresa_id = @e AND EXISTS (SELECT 1 FROM {padre} p WHERE p.id = t.{columna} AND p.sucursal_id = @s)";
    }

    /// <summary>El padre ya está cargado y es de la sucursal: si no, sus líneas no entran.</summary>
    private async Task ComprobarPadreAsync(string padre, Guid id, ContextoDeCarga contexto, CancellationToken ct)
    {
        var filas = await sql.ListarAsync($"SELECT t.empresa_id, t.sucursal_id FROM {padre} t WHERE t.id = @id", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct, ("@id", id));
        if (filas.Count == 0)
        {
            throw Rechazo("trae una fila cuyo origen en " + padre + " no se ha cargado");
        }

        if (filas[0] != (contexto.EmpresaId, contexto.SucursalId))
        {
            throw Rechazo("apunta a una fila de otra empresa o sucursal");
        }
    }

    /// <summary>
    /// Si el identificador ya está. Mira todas las empresas a propósito: un identificador ajeno no se toca y rechaza el bloque. Una tabla sin sucursal compara su primer
    /// padre, que ya se comprobó que es de la sucursal.
    /// </summary>
    private async Task<bool> YaEstaAsync(Tabla tabla, Dictionary<string, object?> fila, ContextoDeCarga contexto, CancellationToken ct)
    {
        var segunda = tabla.TieneSucursal ? "sucursal_id" : tabla.DeEmpresa ? "empresa_id" : tabla.Padres[0].Columna;
        var esperada = tabla.TieneSucursal ? contexto.SucursalId : tabla.DeEmpresa ? contexto.EmpresaId : fila[segunda];
        var filas = await sql.ListarAsync(
            $"SELECT t.empresa_id, t.{segunda} FROM {tabla.Nombre} t WHERE t.id = @id", l => (Empresa: l.GetGuid(0), Segunda: l.GetGuid(1)), ct, ("@id", fila["id"]));
        if (filas.Count == 0)
        {
            return false;
        }

        return filas[0].Empresa == contexto.EmpresaId && Equals(filas[0].Segunda, esperada) ? true : throw Rechazo("un identificador ya es de otra empresa o sucursal");
    }

    private static (Tabla Tabla, List<Dictionary<string, object?>> Filas) Interpretar(string contenido)
    {
        try
        {
            var raiz = JsonElement.Parse(contenido);
            var tabla = raiz.GetProperty("formato").GetInt32() == Formato ? Tablas.FirstOrDefault(t => t.Nombre == raiz.GetProperty("tabla").GetString()) : null;
            return tabla is null
                ? throw new InvalidOperationException("ven.linea_base.formato_no_soportado")
                : (tabla, [.. raiz.GetProperty("filas").EnumerateArray().Select(f => tabla.Columnas.ToDictionary(c => c.Nombre, c => (Agregadas.Contains(c.Nombre) || Agregadas.Contains(tabla.Nombre + "." + c.Nombre)) && !f.TryGetProperty(c.Nombre, out _) ? null : Valor(c, f.GetProperty(c.Nombre)), StringComparer.Ordinal))]);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException)
        {
            throw new InvalidOperationException("ven.linea_base.formato_no_soportado", ex);
        }
    }

    private static object? Valor(Columna columna, JsonElement e) => e.ValueKind == JsonValueKind.Null
        ? null
        : columna.Tipo switch
        {
            'g' => e.GetGuid(),
            'd' => e.GetDecimal(),
            'n' => e.GetInt64(),
            'f' => Utiles.Truncar(e.GetDateTimeOffset().ToUniversalTime()),
            'a' => DateOnly.ParseExact(e.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue),
            _ => e.GetString(),
        };

    private static InvalidOperationException Rechazo(string motivo) => new("ven.linea_base.rechazada: " + motivo + ".");

    /// <summary>Las filas en bloques, paginadas por identificador (BINARY(16): el orden es estable).</summary>
    private async IAsyncEnumerable<IReadOnlyList<object?[]>> LeerAsync(
        Tabla tabla, string pasada, Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var columnas = string.Join(", ", tabla.Columnas.Select(c => "t." + c.Nombre));
        object? desde = null;
        while (true)
        {
            var filas = await sql.ListarAsync(
                $"SELECT {columnas} FROM {tabla.Nombre} t WHERE " + Alcance(tabla) + pasada + (desde is null ? string.Empty : " AND t.id > @k")
                + " ORDER BY t.id LIMIT " + FilasPorBloque.ToString(CultureInfo.InvariantCulture),
                l => tabla.Columnas.Select((c, i) => l.IsDBNull(i)
                    ? null
                    : c.Tipo switch
                    {
                        'g' => l.GetGuid(i),
                        'd' => l.GetDecimal(i),
                        'n' => Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture),
                        'f' => new DateTimeOffset(DateTime.SpecifyKind(l.GetDateTime(i), DateTimeKind.Utc)),
                        'a' => l.GetDateTime(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        _ => (object)l.GetString(i),
                    }).ToArray(),
                ct, [("@e", empresaId), ("@s", sucursalId), ("@k", desde)]);
            if (filas.Count > 0)
            {
                yield return filas;
            }

            if (filas.Count < FilasPorBloque)
            {
                yield break;
            }

            desde = filas[^1][0];
        }
    }

    private static string Escribir(Tabla tabla, IReadOnlyList<object?[]> filas)
    {
        using var memoria = new MemoryStream();
        using (var json = new Utf8JsonWriter(memoria))
        {
            json.WriteStartObject();
            json.WriteNumber("formato", Formato);
            json.WriteString("tabla", tabla.Nombre);
            json.WriteStartArray("filas");
            foreach (var fila in filas)
            {
                json.WriteStartObject();
                for (var i = 0; i < tabla.Columnas.Count; i++)
                {
                    json.WritePropertyName(tabla.Columnas[i].Nombre);
                    switch (fila[i])
                    {
                        case null: json.WriteNullValue(); break;
                        case Guid g: json.WriteStringValue(g); break;
                        case decimal d: json.WriteNumberValue(d); break;
                        case long n: json.WriteNumberValue(n); break;
                        case DateTimeOffset f: json.WriteStringValue(f); break;
                        case string t: json.WriteStringValue(t); break;
                        default: throw new InvalidOperationException("Tipo de columna sin conversión.");
                    }
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    private static Tabla Nueva(string nombre, string columnas, string padres) => new(
        nombre,
        [.. columnas.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))],
        [.. padres.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r => (r[..r.IndexOf(':', StringComparison.Ordinal)], r[(r.IndexOf(':', StringComparison.Ordinal) + 1)..]))]);
}
