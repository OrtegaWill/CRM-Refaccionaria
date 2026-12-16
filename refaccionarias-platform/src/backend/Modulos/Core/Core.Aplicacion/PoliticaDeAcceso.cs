using System.Security.Cryptography;
using Plataforma.Compartido;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>Genera la contraseña temporal del restablecimiento (DEC-085). Es un puerto para que las pruebas fijen la que sale.</summary>
public interface IGeneradorDeContrasenaTemporal
{
    string Generar();
}

/// <summary>
/// Contraseña temporal de 8 caracteres, tomados con un generador criptográfico de un alfabeto sin los caracteres que se
/// confunden (0, O, 1, l, I). Quien la usa vuelve a comprobar la política y pide otra si no la cumple.
/// </summary>
public sealed class GeneradorDeContrasenaTemporal : IGeneradorDeContrasenaTemporal
{
    public const int Longitud = 8;

    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    public string Generar() => string.Create(Longitud, 0, static (destino, _) =>
    {
        for (var i = 0; i < destino.Length; i++)
        {
            destino[i] = Alfabeto[RandomNumberGenerator.GetInt32(Alfabeto.Length)];
        }
    });
}

/// <summary>
/// Deja en el historial de accesos cada bloqueo de cuenta, con el usuario, la hora y la terminal (DEC-085). Es una fila aparte
/// del rechazo que lo produjo y no pasa por el tope de rechazos por terminal: un bloqueo es raro y no lo provoca quien no se
/// autenticó. Hasta que llegue la bitácora de CORE-002 este es el registro. Con <c>accesos</c>, publica además core.sesion.registrada (IT-690).
/// </summary>
internal static class RegistroDeBloqueos
{
    public static async Task AnotarAsync(
        ResultadoDeFallo resultado,
        IRepositorioSesiones sesiones,
        IGeneradorIdentificador identificadores,
        Guid usuarioId,
        Guid sucursalId,
        Guid dispositivoId,
        DateTimeOffset ahora,
        CancellationToken cancelacion,
        AccesosDeSesion? accesos = null)
    {
        if (resultado == ResultadoDeFallo.Contado)
        {
            return;
        }

        var motivo = resultado == ResultadoDeFallo.ExigeAdministrador
            ? MotivosDeSesion.BloqueoExigeAdministrador
            : MotivosDeSesion.BloqueoTemporalAplicado;
        var fila = Sesion.Rechazar(identificadores.Nuevo(), motivo, usuarioId, sucursalId, dispositivoId, ahora);
        if (accesos is null)
        {
            await sesiones.AgregarAsync(fila, cancelacion);
            return;
        }

        // Con quien publica, la fila sale también como core.sesion.registrada «rechazada» (IT-690).
        await accesos.AgregarAsync(sesiones, fila, ahora, cancelacion);
    }
}
