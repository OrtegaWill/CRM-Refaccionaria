using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

/// <summary>
/// La sección «Facturas» de la vista única del cliente (SPEC-FIS-001 §6.1, SPEC-TER-001, <c>ISeccionHistorialTercero</c>): los comprobantes cuyo receptor es el tercero, de la empresa y la
/// sucursal de la sesión (BR-CORE-001), de lo más reciente a lo más antiguo. Solo lectura.
/// </summary>
public sealed class HistorialDeComprobantes(ComandosSql sql, IContextoOperacion contexto) : ISeccionHistorialTercero
{
    public string Modulo => DeclaracionFiscal.Codigo;

    public string Titulo => "Facturas";

    public string PermisoRequerido => PermisosDeFiscal.ComprobanteConsultar;

    public async Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        if (empresaId != sesion.EmpresaId)
        {
            return new PaginaDeSeccion(0, []);
        }

        const string Condicion =
            "empresa_id = @e AND sucursal_id = @s AND receptor_tercero_id = @t AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta)";
        (string, object?)[] parametros = [("@e", empresaId), ("@s", sesion.SucursalId), ("@t", terceroId), ("@desde", desde?.UtcDateTime), ("@hasta", hasta?.UtcDateTime)];
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM fis_comprobante WHERE {Condicion}", cancelacion, parametros);
        var filas = await sql.ListarAsync(
            "SELECT id, tipo, CONCAT(serie, folio), creado_en, total, estado, CONVERT(uuid USING utf8mb4) FROM fis_comprobante "
            + $"WHERE {Condicion} ORDER BY creado_en DESC, id DESC LIMIT @n OFFSET @o",
            l => new ElementoDeHistorial(
                l.GetString(1) == "egreso" ? "nota_credito" : "factura", l.GetGuid(0), l.GetString(2), ComandosSql.Fecha(l, 3),
                l.IsDBNull(6) ? "Sin folio fiscal" : $"Folio fiscal {l.GetString(6)}", l.GetDecimal(4), l.GetString(5)),
            cancelacion, [.. parametros, ("@n", tamano), ("@o", new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar)]);
        return new PaginaDeSeccion(total, filas);
    }
}
