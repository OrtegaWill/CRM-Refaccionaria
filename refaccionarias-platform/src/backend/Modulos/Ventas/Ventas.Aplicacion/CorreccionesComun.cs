using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Un impuesto de la línea vendida tal como se copió: clave, nombre, tasa y monto (seis decimales).</summary>
public sealed record ImpuestoCopiado(string Clave, string Nombre, decimal Tasa, decimal Monto);

/// <summary>La fila del documento que cancelar y devolver necesitan, leída con o sin bloqueo.</summary>
public sealed record DocumentoAbierto(
    Guid Id, string Estado, string Folio, Guid ClienteId, string Moneda, bool PreciosConImpuesto, decimal Total, bool ACredito, decimal ImporteACredito, decimal Pagado, decimal Anticipos,
    decimal SaldoFavor, decimal Devuelto, decimal Saldo, DateOnly FechaLocal, Guid? TurnoId, int Version);

/// <summary>La línea vendida con su copia: todo se calcula con esto y nunca con el catálogo vivo (BR-VEN-007).</summary>
public sealed record LineaAbierta(
    Guid Id, int Numero, Guid ConceptoId, string TipoConcepto, decimal Cantidad, decimal CantidadDevuelta, decimal Base, decimal? Costo, Guid? AlmacenId, bool SurtidaPorOrigen,
    IReadOnlyList<ImpuestoCopiado> Impuestos);

/// <summary>Lectura del documento y sus líneas para cancelar y devolver. Con <c>bloquear</c> toma <c>FOR UPDATE</c> de la fila del documento: es el primer bloqueo de toda corrección.</summary>
public sealed class LectorDeDocumento(IContextoOperacion contexto, ComandosSql sql)
{
    public async Task<DocumentoAbierto?> CargarAsync(Guid documentoId, bool bloquear, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            "SELECT estado, folio, cliente_id, moneda, precios_con_impuesto, total, a_credito, importe_a_credito, importe_pagado, importe_anticipos, importe_saldo_favor, importe_devuelto, saldo_por_pagar, "
            + "fecha_local, turno_id, version FROM ven_documento WHERE id = @d AND empresa_id = @e AND sucursal_id = @s" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new DocumentoAbierto(
                documentoId, l.GetString(0), l.GetString(1), l.GetGuid(2), l.GetString(3), l.GetBoolean(4), l.GetDecimal(5), l.GetBoolean(6), l.GetDecimal(7), l.GetDecimal(8), l.GetDecimal(9),
                l.GetDecimal(10), l.GetDecimal(11), l.GetDecimal(12), DateOnly.FromDateTime(l.GetDateTime(13)), Utiles.GuidONulo(l, 14), l.GetInt32(15)),
            cancelacion, ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return filas.Count == 0 ? null : filas[0];
    }

    public async Task<IReadOnlyList<LineaAbierta>> LineasAsync(Guid documentoId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        (string, object?)[] p = [("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var impuestos = (await sql.ListarAsync(
            "SELECT i.linea_id, i.clave, i.nombre, i.tasa, i.monto FROM ven_documento_linea_impuesto i JOIN ven_documento_linea l ON l.id = i.linea_id "
            + "WHERE l.documento_id = @d AND l.empresa_id = @e AND l.sucursal_id = @s AND i.empresa_id = @e ORDER BY i.linea_id, i.numero",
            l => (Linea: l.GetGuid(0), Impuesto: new ImpuestoCopiado(l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4))), cancelacion, p)).ToLookup(x => x.Linea, x => x.Impuesto);
        return await sql.ListarAsync(
            "SELECT id, numero, concepto_id, tipo_concepto, cantidad, cantidad_devuelta, base, costo_unitario, almacen_id, surtida_por_origen FROM ven_documento_linea "
            + "WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s ORDER BY numero",
            l => new LineaAbierta(
                l.GetGuid(0), l.GetInt32(1), l.GetGuid(2), l.GetString(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), Utiles.DecimalONulo(l, 7), Utiles.GuidONulo(l, 8), l.GetBoolean(9),
                [.. impuestos[l.GetGuid(0)]]),
            cancelacion, p);
    }
}

/// <summary>Reglas comunes de cancelar y devolver: parámetros, plazo y autorizaciones de un solo uso.</summary>
internal static class Correcciones
{
    public const string TipoDeEntrada = "entrada_devolucion_cliente";
    public const string OrigenDeSalida = ConfirmarVenta.OrigenDeLinea;
    public const string OrigenDeCancelacion = "ven.cancelacion";
    public const string OrigenDeDevolucionLinea = "ven.devolucion_linea";
    public const string OrigenDeDevolucion = "ven.devolucion";
    public const string AccionCancelar = PermisosDeVentas.CancelacionAutorizar;
    public const string AccionDevolver = PermisosDeVentas.DevolucionAutorizar;
    public const string AccionFueraDePlazo = PermisosDeVentas.DevolucionAutorizarFueraDePlazo;
    public const int ObservacionesMaximo = 2000;

    /// <summary>Un parámetro de texto que guarda un entero de 0 a 3650; vacío o inválido es nulo (sin configurar).</summary>
    public static async Task<int?> DiasAsync(IParametros parametros, string codigo, CancellationToken cancelacion)
    {
        var r = await parametros.ObtenerAsync(codigo, cancelacion);
        return r.EsCorrecto && int.TryParse(r.Valor.Valor.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 0 and <= 3650 ? n : null;
    }

    public static async Task<Guid?> GuidAsync(IParametros parametros, string codigo, CancellationToken cancelacion)
    {
        var r = await parametros.ObtenerAsync(codigo, cancelacion);
        return r.EsCorrecto && Guid.TryParse(r.Valor.Valor, out var id) ? id : null;
    }

    /// <summary>Días naturales entre la fecha local del documento y hoy (nunca negativos).</summary>
    public static int DiasTranscurridos(DateOnly fechaDelDocumento, DateOnly hoy) => Math.Max(0, hoy.DayNumber - fechaDelDocumento.DayNumber);

    /// <summary>
    /// Consume una autorización de un solo uso para <paramref name="peticion"/> (acción, documento, valor y solicitante, DEC-125). Prueba las ofrecidas que aún no se usaron; si ninguna sirve
    /// pide la solicitud (428). Una ofrecida que no sirve para el primer requisito es 422 <c>core.autorizacion.no_valida</c> sin abrir una solicitud nueva.
    /// </summary>
    public static async Task<Resultado<Guid>> ExigirAsync(
        IAutorizaciones autorizaciones, PeticionDeAutorizacion peticion, IReadOnlyList<Guid> ofrecidas, ISet<Guid> consumidas, bool esElPrimero, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(autorizaciones);
        ArgumentNullException.ThrowIfNull(peticion);
        var pendientes = ofrecidas.Where(id => !consumidas.Contains(id)).Distinct().ToList();
        foreach (var id in pendientes)
        {
            var r = await autorizaciones.ExigirAsync(peticion with { AutorizacionId = id }, cancelacion);
            if (r.EsCorrecto)
            {
                _ = consumidas.Add(r.Valor);
                return r;
            }
        }

        if (pendientes.Count > 0 && esElPrimero)
        {
            return Resultado.Fallo<Guid>(ErroresVentas.AutorizacionNoValida());
        }

        var sola = await autorizaciones.ExigirAsync(peticion with { AutorizacionId = null }, cancelacion);
        if (sola.EsCorrecto)
        {
            _ = consumidas.Add(sola.Valor);
        }

        return sola;
    }
}
