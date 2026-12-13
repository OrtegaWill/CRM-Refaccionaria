using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;

/// <summary>
/// Serie, folio, RFC del receptor y total guardados del comprobante (SPEC-FIS-002 §6.2.1 paso 4 y §6.4): con ellos se filtra la búsqueda y se comprueba lo recibido. El puerto solo trae la
/// referencia y los bytes; lo demás se lee de la tabla propia del módulo.
/// </summary>
public interface IComprobanteGuardado
{
    Task<ComprobanteBuscado?> LeerAsync(ReferenciaDeEnvio referencia, CancellationToken cancelacion);
}

/// <summary>Lectura de <c>fis_comprobante</c> por su id (la referencia), en un alcance propio y sin transacción (las llamadas al proveedor ocurren sin bloqueos; punto 3).</summary>
public sealed class ComprobanteGuardadoEnSql(IServiceScopeFactory alcances) : IComprobanteGuardado
{
    public async Task<ComprobanteBuscado?> LeerAsync(ReferenciaDeEnvio referencia, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        await using var alcance = alcances.CreateAsyncScope();
        var sql = alcance.ServiceProvider.GetRequiredService<ComandosSql>();
        var filas = await sql.ListarAsync(
            "SELECT serie, folio, receptor_rfc, total, sucursal_id FROM fis_comprobante WHERE id = @id",
            l => (Comprobante: new ComprobanteBuscado(l.GetString(0), l.GetString(1), l.GetString(2), l.GetDecimal(3)), Sucursal: l.GetGuid(4)),
            cancelacion, ("@id", Guid.ParseExact(referencia.Valor, "N")));
        if (filas.Count != 1)
        {
            return null;
        }

        var parametros = alcance.ServiceProvider.GetRequiredService<IParametros>();
        return filas[0].Comprobante with { ToleranciaEnCentavos = await ToleranciaAsync(parametros, filas[0].Sucursal, cancelacion) };
    }

    /// <summary><c>fis.tolerancia_centavos</c> de la sucursal; vacío, ilegible o negativo: comparación exacta (0).</summary>
    internal static async Task<int> ToleranciaAsync(IParametros parametros, Guid sucursalId, CancellationToken cancelacion) =>
        await parametros.ObtenerAsync(ParametrosDeFiscal.ToleranciaCentavos, sucursalId, cancelacion) is { EsCorrecto: true } p
        && int.TryParse(p.Valor.Valor, NumberStyles.None, CultureInfo.InvariantCulture, out var centavos)
            ? centavos
            : 0;
}
