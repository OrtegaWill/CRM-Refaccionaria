using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;

namespace Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;

/// <summary>
/// De dónde toma el adaptador la llave de cada llamada (SPEC-FIS-002 §5.2; IT-592): la credencial capturada en la pantalla y guardada cifrada en <c>fis_credencial</c> (ambiente
/// <c>pruebas</c>). Nunca se guarda en memoria entre llamadas, ni se registra ni entra en un mensaje. El problema no lleva nada de la llave.
/// </summary>
public interface IFuenteDeLlave
{
    /// <summary>La empresa sale de la referencia (comprobante) o, sin ella, del RFC del emisor; sin ninguna de las dos, de la única credencial de pruebas guardada.</summary>
    Task<(string? Llave, string? Problema)> LeerAsync(ReferenciaDeEnvio? referencia, string? emisorRfc, CancellationToken cancelacion);
}

/// <summary>Lectura de la credencial cifrada en un alcance propio y sin transacción (las llamadas al proveedor ocurren sin bloqueos).</summary>
public sealed class LlaveDeLaCredencial(IServiceScopeFactory alcances) : IFuenteDeLlave
{
    public const string SinCredencial = "No hay credencial de pruebas guardada para el proveedor.";
    public const string NoCorresponde = "La llave del proveedor no corresponde al ambiente de pruebas.";

    public async Task<(string? Llave, string? Problema)> LeerAsync(ReferenciaDeEnvio? referencia, string? emisorRfc, CancellationToken cancelacion)
    {
        await using var alcance = alcances.CreateAsyncScope();
        var sql = alcance.ServiceProvider.GetRequiredService<ComandosSql>();
        var empresa = await EmpresaAsync(sql, referencia, emisorRfc, cancelacion);
        if (empresa is null)
        {
            return (null, SinCredencial);
        }

        var bytes = await alcance.ServiceProvider.GetRequiredService<AdministrarCredenciales>()
            .LeerAsync(empresa.Value, AdministrarProveedor.ClaveCfdiExpress, AmbientesFiscales.Pruebas, cancelacion);
        if (bytes is null)
        {
            return (null, SinCredencial);
        }

        try
        {
            return Aceptar(Encoding.UTF8.GetString(bytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>Candado de ambiente (mutación 3 de IT-592): en pruebas solo <c>sk_test_</c>; una <c>sk_live_</c> guardada por error nunca sale.</summary>
    public static (string? Llave, string? Problema) Aceptar(string llave) =>
        AdministrarProveedor.Validar(llave, AmbientesFiscales.Pruebas) is null ? (llave, null) : (null, NoCorresponde);

    private static async Task<Guid?> EmpresaAsync(ComandosSql sql, ReferenciaDeEnvio? referencia, string? emisorRfc, CancellationToken c)
    {
        if (referencia is not null)
        {
            var porComprobante = await sql.ListarAsync(
                "SELECT empresa_id FROM fis_comprobante WHERE id = @id", l => l.GetGuid(0), c, ("@id", Guid.ParseExact(referencia.Valor, "N")));
            if (porComprobante.Count == 1)
            {
                return porComprobante[0];
            }
        }

        if (!string.IsNullOrEmpty(emisorRfc))
        {
            var porEmisor = await sql.ListarAsync("SELECT empresa_id FROM fis_emisor WHERE rfc = @r", l => l.GetGuid(0), c, ("@r", emisorRfc));
            if (porEmisor.Count == 1)
            {
                return porEmisor[0];
            }
        }

        var unicas = await sql.ListarAsync(
            "SELECT empresa_id FROM fis_credencial WHERE proveedor = @p AND ambiente = @a", l => l.GetGuid(0), c, ("@p", AdministrarProveedor.ClaveCfdiExpress), ("@a", AmbientesFiscales.Pruebas));
        return unicas.Count == 1 ? unicas[0] : null;
    }
}
