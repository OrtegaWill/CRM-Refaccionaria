using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>Los conteos de <c>conteos.json</c> y del manifiesto: los de maestros (D1) más los del historial, con sentencias de solo lectura.</summary>
public static class ConteosDelHistorial
{
    private static readonly (string Concepto, string Sql)[] Consultas =
    [
        ("ven_documento", "SELECT COUNT(*) FROM ven_documento"),
        ("ven_documento_linea", "SELECT COUNT(*) FROM ven_documento_linea"),
        ("ven_documento.cancelado", "SELECT COUNT(*) FROM ven_documento WHERE estado = 'cancelado'"),
        ("ven_devolucion", "SELECT COUNT(*) FROM ven_devolucion"),
        ("pos_turno", "SELECT COUNT(*) FROM pos_turno"),
        ("pos_corte", "SELECT COUNT(*) FROM pos_corte WHERE tipo = 'corte'"),
        ("pos_corte.arqueo", "SELECT COUNT(*) FROM pos_corte WHERE tipo = 'arqueo'"),
        ("pos_corte.con_diferencia_autorizada", "SELECT COUNT(*) FROM pos_corte WHERE tipo = 'corte' AND autorizacion_id IS NOT NULL"),
        ("ven_cancelacion", "SELECT COUNT(*) FROM ven_cancelacion"),
        ("ven_documento.a_credito", "SELECT COUNT(*) FROM ven_documento WHERE a_credito = 1"),
        ("com_compra", "SELECT COUNT(*) FROM com_compra"),
        ("com_compra.parcial", "SELECT COUNT(*) FROM com_compra WHERE estado = 'parcial'"),
        ("com_recepcion", "SELECT COUNT(*) FROM com_recepcion"),
        ("com_compra.con_recepcion_parcial", "SELECT COUNT(*) FROM (SELECT compra_id FROM com_recepcion GROUP BY compra_id HAVING COUNT(*) > 1) r"),
        ("com_documento_proveedor", "SELECT COUNT(*) FROM com_documento_proveedor"),
        ("com_requisicion", "SELECT COUNT(*) FROM com_requisicion"),
        ("com_requisicion.rechazada", "SELECT COUNT(*) FROM com_requisicion WHERE estado_accion = 'rechazada'"),
        ("com_cotizacion_proveedor", "SELECT COUNT(*) FROM com_cotizacion_proveedor"),
        ("com_orden", "SELECT COUNT(*) FROM com_orden"),
        ("com_orden.enviada", "SELECT COUNT(*) FROM com_orden WHERE estado = 'enviada'"),
        ("ven_cotizacion", "SELECT COUNT(*) FROM ven_cotizacion"),
        ("ven_cotizacion.abierta", "SELECT COUNT(*) FROM ven_cotizacion WHERE estado = 'abierta'"),
        ("ven_cotizacion.convertida", "SELECT COUNT(*) FROM ven_cotizacion WHERE estado = 'convertida'"),
        ("ven_cotizacion.perdida", "SELECT COUNT(*) FROM ven_cotizacion WHERE estado = 'perdida'"),
        ("ven_cotizacion.vencida", "SELECT COUNT(*) FROM ven_cotizacion WHERE estado = 'vencida'"),
        ("fin_pago_proveedor", "SELECT COUNT(*) FROM fin_pago_proveedor"),
        ("fin_abono", "SELECT COUNT(*) FROM fin_abono"),
        ("inv_ajuste", "SELECT COUNT(*) FROM inv_ajuste"),
        ("inv_traspaso", "SELECT COUNT(*) FROM inv_traspaso"),
        ("inv_conteo", "SELECT COUNT(*) FROM inv_conteo"),
        ("crm_oportunidad", "SELECT COUNT(*) FROM crm_oportunidad"),
        ("crm_tarea", "SELECT COUNT(*) FROM crm_tarea"),
        ("crm_interaccion", "SELECT COUNT(*) FROM crm_interaccion"),
        ("core_autorizacion", "SELECT COUNT(*) FROM core_autorizacion"),
        ("pos_pago", "SELECT COUNT(*) FROM pos_pago"),
        ("pos_movimiento_caja", "SELECT COUNT(*) FROM pos_movimiento_caja"),
        ("fis_comprobante", "SELECT COUNT(*) FROM fis_comprobante"),
        ("tal_orden", "SELECT COUNT(*) FROM tal_orden"),
        ("tal_orden.entregada", "SELECT COUNT(*) FROM tal_orden WHERE estado = 'entregada'"),
        ("tal_tecnico", "SELECT COUNT(*) FROM tal_tecnico"),
        ("tal_bahia", "SELECT COUNT(*) FROM tal_bahia"),
        ("tal_cierre", "SELECT COUNT(*) FROM tal_cierre"),
        ("tal_garantia", "SELECT COUNT(*) FROM tal_garantia"),
        ("fin_devolucion_de_abono", "SELECT COUNT(*) FROM fin_devolucion_de_abono"),
        ("fin_saldo_favor", "SELECT COUNT(*) FROM fin_saldo_favor"),
        ("fin_saldo_favor_aplicacion", "SELECT COUNT(*) FROM fin_saldo_favor_aplicacion"),
        ("fin_saldo_favor_proveedor", "SELECT COUNT(*) FROM fin_saldo_favor_proveedor"),
        ("fin_saldo_favor_proveedor_aplicacion", "SELECT COUNT(*) FROM fin_saldo_favor_proveedor_aplicacion"),
        ("fin_saldo_inicial_carga", "SELECT COUNT(*) FROM fin_saldo_inicial_carga"),
        ("fin_saldo_inicial_partida", "SELECT COUNT(*) FROM fin_saldo_inicial_partida"),
        ("fin_saldo_inicial_partida.revertida", "SELECT COUNT(*) FROM fin_saldo_inicial_reversa_operacion"),
        ("com_devolucion", "SELECT COUNT(*) FROM com_devolucion"),
        ("inv_negativo_pendiente", "SELECT COUNT(*) FROM inv_negativo_pendiente"),
        ("pos_venta_espera", "SELECT COUNT(*) FROM pos_venta_espera"),
        ("core_aviso", "SELECT COUNT(*) FROM core_aviso"),
        ("core_aviso_lectura", "SELECT COUNT(*) FROM core_aviso_lectura"),
    ];

    public static async Task<SortedDictionary<string, long>> LeerTodoAsync(string cadena, CancellationToken cancelacion)
    {
        var conteos = await ConteosDeLaBase.LeerAsync(cadena, cancelacion);
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        foreach (var (concepto, sql) in Consultas)
        {
            await using var comando = new MySqlCommand(sql, conexion);
            conteos[concepto] = Convert.ToInt64(await comando.ExecuteScalarAsync(cancelacion), System.Globalization.CultureInfo.InvariantCulture);
        }

        return conteos;
    }

    /// <summary>Totales por día local (ventas confirmadas y su suma): la huella de reproducibilidad de AC-DEMO-11 y CP-DEMO-204.</summary>
    public static async Task<SortedDictionary<string, string>> TotalesPorDiaAsync(string cadena, CancellationToken cancelacion)
    {
        var totales = new SortedDictionary<string, string>(StringComparer.Ordinal);
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        await using var comando = new MySqlCommand(
            "SELECT DATE_FORMAT(fecha_local, '%Y-%m-%d'), COUNT(*), CAST(SUM(total) AS CHAR) FROM ven_documento GROUP BY fecha_local ORDER BY fecha_local", conexion);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        while (await lector.ReadAsync(cancelacion))
        {
            totales[lector.GetString(0)] = $"{lector.GetInt64(1)}|{lector.GetString(2)}";
        }

        return totales;
    }
}
