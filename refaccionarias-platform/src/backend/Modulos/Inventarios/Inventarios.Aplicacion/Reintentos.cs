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

/// <summary>Folios de los documentos internos de INV (conteo, ajuste y traspaso). La serie se crea sola en el primer uso de cada sucursal, con un prefijo técnico, y nunca toca una que el administrador ya configuró.</summary>
public sealed class FoliosDeInventarios(ComandosSql sql, IFolios folios, IGeneradorIdentificador identificadores, IReloj reloj)
{
    public const string Conteo = "inv.conteo";
    public const string Ajuste = "inv.ajuste";
    public const string Traspaso = "inv.traspaso";

    private static string? PrefijoInicial(string tipo) => tipo switch
    {
        Conteo => "CNT-",
        Ajuste => "AJU-",
        Traspaso => "TRP-",
        _ => null,
    };

    public async Task<Resultado<FolioAsignado>> SiguienteAsync(Guid sucursalId, string tipoDocumento, CancellationToken cancelacion)
    {
        // Solo documentos internos de INV: una serie de ventas o fiscal la crea quien administra la sucursal, nunca esta ruta.
        if (PrefijoInicial(tipoDocumento) is { } prefijo)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, activa, creado_en, version) "
                + "SELECT @id, s.empresa_id, s.id, @t, @p, 1, 6, 1, @ahora, 1 FROM core_sucursal s WHERE s.id = @s ON DUPLICATE KEY UPDATE tipo_documento = tipo_documento",
                cancelacion, ("@id", identificadores.Nuevo()), ("@t", tipoDocumento), ("@p", prefijo), ("@ahora", Utiles.Truncar(reloj.Ahora)), ("@s", sucursalId));
        }

        return await folios.SiguienteAsync(sucursalId, tipoDocumento, cancelacion);
    }
}
