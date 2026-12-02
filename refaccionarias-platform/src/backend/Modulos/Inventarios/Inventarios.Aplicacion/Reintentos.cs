using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Reintento de la operación completa ante un bloqueo mutuo o una espera agotada de MySQL (1213 y 1205). Solo donde INV es dueño de la transacción: cada intento corre entero en una
/// transacción nueva (la anterior ya se revirtió, así que nada se repite), con un tope de intentos y una espera corta creciente. Si se agota, el resultado es
/// <c>inv.operacion.reintentable</c> (409): quien llama puede volver a enviarla. Dentro de la transacción de otro módulo (VEN, COM o TAL) no se reintenta nada: el error sube tal cual
/// para que lo reintente su dueño, que es el único que puede repetir todo el documento.
/// </summary>
public static class Reintento
{
    public const int Intentos = 3;

    public const string CodigoReintentable = "inv.operacion.reintentable";

    public static async Task<TResultado> EjecutarAsync<TResultado>(IConexionOperacion operacion, Func<CancellationToken, Task<TResultado>> trabajo, CancellationToken cancelacion)
        where TResultado : Resultado
    {
        ArgumentNullException.ThrowIfNull(operacion);
        ArgumentNullException.ThrowIfNull(trabajo);
        if (operacion.Transaccion is not null)
        {
            return await operacion.EjecutarAsync(trabajo, cancelacion);
        }

        for (var intento = 1; ; intento++)
        {
            try
            {
                return await operacion.EjecutarAsync(trabajo, cancelacion);
            }
            catch (Exception ex) when (ErroresDeBloqueo.Es(ex))
            {
                if (intento >= Intentos)
                {
                    return Agotado<TResultado>();
                }

                await Task.Delay(TimeSpan.FromMilliseconds((50 * intento) + Random.Shared.Next(0, 50)), cancelacion);
            }
        }
    }

    private static TResultado Agotado<TResultado>()
        where TResultado : Resultado
    {
        var error = new ErrorRegla(CodigoReintentable, "La base estaba ocupada y la operación se revirtió completa: vuelva a enviarla.");
        var tipo = typeof(TResultado);
        if (tipo == typeof(Resultado))
        {
            return (TResultado)Resultado.Fallo(error);
        }

        var fallo = typeof(Resultado).GetMethods().Single(m => m.Name == nameof(Resultado.Fallo) && m.IsGenericMethodDefinition).MakeGenericMethod(tipo.GetGenericArguments()[0]);
        return (TResultado)fallo.Invoke(null, [error])!;
    }
}

/// <summary>
/// Folios de los documentos internos de INV (conteo, ajuste y traspaso). La serie que falte la crea <c>IFolios</c> con la regla del prefijo de CORE
/// (código de sucursal, letra y guion; DEC-143): INV no lee ni escribe tablas de CORE.
/// </summary>
public sealed class FoliosDeInventarios(IFolios folios)
{
    public const string Conteo = "inv.conteo";
    public const string Ajuste = "inv.ajuste";
    public const string Traspaso = "inv.traspaso";

    public Task<Resultado<FolioAsignado>> SiguienteAsync(Guid sucursalId, string tipoDocumento, CancellationToken cancelacion) =>
        folios.SiguienteAsync(sucursalId, tipoDocumento, cancelacion);
}
