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
    /// <summary>La empresa sale de la referencia (comprobante); sin ella, de la sesión que llama (<see cref="EmpresaDeLaLlamada"/>); sin sesión, del RFC del emisor o de la única credencial de pruebas.</summary>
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

    private static Task<Guid?> EmpresaAsync(ComandosSql sql, ReferenciaDeEnvio? referencia, string? emisorRfc, CancellationToken c) =>
        Elegir(
            referencia is null ? null : () => UnaAsync(sql.ListarAsync("SELECT empresa_id FROM fis_comprobante WHERE id = @id", l => l.GetGuid(0), c, ("@id", Guid.ParseExact(referencia.Valor, "N")))),
            EmpresaDeLaLlamada.Actual,
            string.IsNullOrEmpty(emisorRfc) ? null : () => UnaAsync(sql.ListarAsync("SELECT empresa_id FROM fis_emisor WHERE rfc = @r", l => l.GetGuid(0), c, ("@r", emisorRfc))),
            () => UnaAsync(sql.ListarAsync(
                "SELECT empresa_id FROM fis_credencial WHERE proveedor = @p AND ambiente = @a", l => l.GetGuid(0), c, ("@p", AdministrarProveedor.ClaveCfdiExpress), ("@a", AmbientesFiscales.Pruebas))));

    /// <summary>
    /// Orden (revisión fiscal de IT-592): la empresa del comprobante; si no hay referencia, la de la sesión que llama (probar y descargar, <see cref="EmpresaDeLaLlamada"/>), sin caer nunca en la
    /// credencial de otra empresa; sin sesión (la cola), la del RFC del emisor y, al final, la única credencial de pruebas guardada.
    /// </summary>
    public static async Task<Guid?> Elegir(Func<Task<Guid?>>? porReferencia, Guid? deLaSesion, Func<Task<Guid?>>? porEmisor, Func<Task<Guid?>> unica)
    {
        ArgumentNullException.ThrowIfNull(unica);
        if (porReferencia is not null && await porReferencia() is { } delComprobante)
        {
            return delComprobante;
        }

        if (deLaSesion is not null)
        {
            return deLaSesion;
        }

        if (porEmisor is not null && await porEmisor() is { } delEmisor)
        {
            return delEmisor;
        }

        return await unica();
    }

    private static async Task<Guid?> UnaAsync(Task<IReadOnlyList<Guid>> lista)
    {
        var filas = await lista;
        return filas.Count == 1 ? filas[0] : null;
    }
}

/// <summary>
/// La empresa de la sesión que llama al proveedor sin referencia de comprobante (probar la conexión, descargar en la resolución manual). El puerto no lleva empresa: quien llama la fija
/// alrededor de la llamada y la fuente de la llave la lee. Fluye con la llamada asíncrona y se restaura al salir.
/// </summary>
public static class EmpresaDeLaLlamada
{
    private static readonly AsyncLocal<Guid?> Valor = new();

    public static Guid? Actual => Valor.Value;

    public static IDisposable Fijar(Guid empresa)
    {
        var anterior = Valor.Value;
        Valor.Value = empresa;
        return new Restaurar(anterior);
    }

    private sealed class Restaurar(Guid? anterior) : IDisposable
    {
        public void Dispose() => Valor.Value = anterior;
    }
}
