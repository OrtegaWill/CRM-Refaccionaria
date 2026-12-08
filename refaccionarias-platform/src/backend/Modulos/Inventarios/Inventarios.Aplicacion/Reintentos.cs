using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Reintento de la operación completa ante un bloqueo mutuo o una espera agotada de MySQL (1213 y 1205) donde INV es dueño de la transacción. El mecanismo es el común de la
/// plataforma (<see cref="ReintentoDeOperacion"/>, SPEC-SYN-002 §13.1): cada intento corre entero en una transacción nueva, con estado limpio y con tope. Aquí solo se traduce
/// el agotamiento a <c>inv.operacion.reintentable</c> (409): quien llama puede volver a enviarla. Dentro de la transacción de otro (el filtro de idempotencia, VEN, COM o TAL)
/// no se reintenta nada: el error sube tal cual para que lo reintente su dueño, que es el único que puede repetirlo todo.
/// </summary>
public static class Reintento
{
    public const int Intentos = ReintentoDeOperacion.Intentos;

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

        try
        {
            return await ReintentoDeOperacion.EjecutarAsync(operacion, "inv", (_, ct) => operacion.EjecutarAsync(trabajo, ct), null, cancelacion);
        }
        catch (Exception ex) when (ErroresDeBloqueo.Es(ex))
        {
            return Agotado<TResultado>();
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
    public const string SolicitudRed = "inv.solicitud_red";

    public Task<Resultado<FolioAsignado>> SiguienteAsync(Guid sucursalId, string tipoDocumento, CancellationToken cancelacion) =>
        folios.SiguienteAsync(sucursalId, tipoDocumento, cancelacion);
}
