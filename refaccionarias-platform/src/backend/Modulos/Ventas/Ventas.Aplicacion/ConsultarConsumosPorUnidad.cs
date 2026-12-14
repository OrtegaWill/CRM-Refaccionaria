using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Filtros de <c>GET /ven/consumos-por-unidad</c>: cliente obligatorio, unidad opcional y días locales de la sucursal, los dos incluidos.</summary>
public sealed record FiltroDeConsumosPorUnidad(Guid? ClienteId, Guid? UnidadId, DateOnly? Desde, DateOnly? Hasta);

/// <summary>
/// Un documento confirmado con unidad (SPEC-VEN-004 §5; FR-VEN-017). <see cref="Importe"/> es el total menos lo devuelto. <see cref="SaldoPorPagar"/> es el de VEN (lo que falta cobrar en caja)
/// y <see cref="SaldoACredito"/> el adeudo en FIN, nulo si el documento no es a crédito o FIN no está (IT-608 D3). Sin costo ni margen.
/// </summary>
public sealed record ConsumoPorUnidad(
    Guid DocumentoId, string Folio, DateOnly Fecha, UnidadDelDocumento Unidad, decimal Total, decimal ImporteDevuelto, decimal Importe, bool ACredito, decimal SaldoPorPagar, decimal? SaldoACredito);

/// <summary>Totales de todo el filtro (no solo de la página): cuántos documentos y su importe neto. Sin total de saldos (IT-608 D3).</summary>
public sealed record TotalesDeConsumos(int Documentos, decimal Importe);

/// <summary>La página de consumos con los totales del filtro.</summary>
public sealed record PaginaDeConsumosPorUnidad(IReadOnlyList<ConsumoPorUnidad> Datos, int Pagina, int Tamano, int Total, TotalesDeConsumos Totales);

/// <summary>
/// Consumos por unidad del cliente (SPEC-VEN-004 §5, IT-608): los documentos confirmados que guardaron unidad, de la empresa y la sucursal de la sesión, por fecha local (la del documento,
/// no un corte en hora universal), en orden (fecha, id). La unidad sale de la copia del documento, nunca de TER. El saldo a crédito se pide a FIN solo para la página.
/// </summary>
public sealed class ConsultarConsumosPorUnidad(IContextoOperacion contexto, ComandosSql sql, IIntegracionOpcional<ICredito> credito)
{
    public async Task<Resultado<PaginaDeConsumosPorUnidad>> ListarAsync(FiltroDeConsumosPorUnidad filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var errores = new List<DetalleError>();
        if (filtro.ClienteId is not { } cliente || cliente == Guid.Empty)
        {
            errores.Add(new DetalleError("clienteId", "Es obligatorio."));
            cliente = Guid.Empty;
        }

        if (filtro.Desde is null)
        {
            errores.Add(new DetalleError("desde", "Es obligatorio: un día (yyyy-MM-dd)."));
        }

        if (filtro.Hasta is null)
        {
            errores.Add(new DetalleError("hasta", "Es obligatorio: un día (yyyy-MM-dd)."));
        }

        if (filtro.Desde is { } d && filtro.Hasta is { } h && h < d)
        {
            errores.Add(new DetalleError("hasta", "No puede ser anterior a desde."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeConsumosPorUnidad>(ErroresVentas.DatosInvalidos(errores));
        }

        var sesion = contexto.SesionRequerida;
        var condicion = "empresa_id = @e AND sucursal_id = @s AND cliente_id = @cli AND estado = 'confirmado' AND unidad_id IS NOT NULL AND fecha_local >= @desde AND fecha_local <= @hasta";
        var p = new List<(string, object?)>
        {
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@cli", cliente),
            ("@desde", filtro.Desde!.Value.ToDateTime(TimeOnly.MinValue)), ("@hasta", filtro.Hasta!.Value.ToDateTime(TimeOnly.MinValue)),
        };
        if (filtro.UnidadId is { } unidad)
        {
            condicion += " AND unidad_id = @unidad";
            p.Add(("@unidad", unidad));
        }

        var totales = (await sql.ListarAsync(
            $"SELECT COUNT(*), COALESCE(SUM(total - importe_devuelto), 0) FROM ven_documento WHERE {condicion}",
            l => new TotalesDeConsumos(Convert.ToInt32(l.GetInt64(0)), l.GetDecimal(1)), cancelacion, [.. p]))[0];
        var filas = await sql.ListarAsync(
            "SELECT id, folio, fecha_local, unidad_id, unidad_identificador, unidad_descripcion, total, importe_devuelto, a_credito, saldo_por_pagar FROM ven_documento "
            + $"WHERE {condicion} ORDER BY fecha_local, id LIMIT @tomar OFFSET @saltar",
            l => (Id: l.GetGuid(0), Folio: l.GetString(1), Fecha: DateOnly.FromDateTime(l.GetDateTime(2)),
                Unidad: new UnidadDelDocumento(l.GetGuid(3), Utiles.TextoONulo(l, 4) ?? string.Empty, Utiles.TextoONulo(l, 5) ?? string.Empty),
                Total: l.GetDecimal(6), Devuelto: l.GetDecimal(7), ACredito: l.GetBoolean(8), Saldo: l.GetDecimal(9)),
            cancelacion, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);

        var finanzas = filas.Any(f => f.ACredito) ? await credito.ObtenerAsync(cancelacion) : null;
        var consumos = new List<ConsumoPorUnidad>(filas.Count);
        foreach (var f in filas)
        {
            decimal? aCredito = f.ACredito && finanzas is not null ? (await finanzas.SaldoDeDocumentoAsync(f.Id, cancelacion))?.Saldo : null;
            consumos.Add(new ConsumoPorUnidad(f.Id, f.Folio, f.Fecha, f.Unidad, f.Total, f.Devuelto, f.Total - f.Devuelto, f.ACredito, f.Saldo, aCredito));
        }

        return Resultado.Correcto(new PaginaDeConsumosPorUnidad(consumos, pagina.Pagina, pagina.Tamano, totales.Documentos, totales));
    }
}
