using System.Security.Cryptography;
using System.Text;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Infraestructura;

/// <summary>
/// Valores de la terminal de desarrollo, bajo <c>Plataforma:Dispositivo:Desarrollo</c>. Sin token configurado, el verificador
/// no reconoce a nadie.
/// </summary>
public sealed class OpcionesDeDispositivoDeDesarrollo
{
    public const string Seccion = "Plataforma:Dispositivo:Desarrollo";

    public const int LongitudMinimaToken = 32;

    /// <summary>El token fijo que acepta. Debe ser un valor ficticio de desarrollo, nunca uno real.</summary>
    public string? Token { get; set; }

    /// <summary>La sucursal a la que se asocia la terminal.</summary>
    public Guid SucursalId { get; set; }

    /// <summary>El identificador con el que la terminal queda en las columnas de origen.</summary>
    public Guid DispositivoId { get; set; }
}

/// <summary>
/// Implementación provisional de <see cref="IVerificadorDispositivo"/> mientras no exista SYN (IT-005 P1). Acepta un único token
/// tomado de la configuración y lo asocia a una sucursal configurada. Se declara de desarrollo: el arranque la rechaza en
/// producción. Sin token, o con uno distinto, no reconoce la terminal.
/// </summary>
internal sealed class DispositivoDeDesarrollo : IVerificadorDispositivo
{
    private readonly byte[]? _resumenDelToken;
    private readonly DispositivoVerificado? _dispositivo;

    public DispositivoDeDesarrollo(OpcionesDeDispositivoDeDesarrollo opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        if (string.IsNullOrWhiteSpace(opciones.Token))
        {
            return;
        }

        if (opciones.Token.Length < OpcionesDeDispositivoDeDesarrollo.LongitudMinimaToken)
        {
            throw new InvalidOperationException(
                $"{OpcionesDeDispositivoDeDesarrollo.Seccion}:Token debe tener al menos {OpcionesDeDispositivoDeDesarrollo.LongitudMinimaToken} caracteres.");
        }

        if (opciones.SucursalId == Guid.Empty || opciones.DispositivoId == Guid.Empty)
        {
            throw new InvalidOperationException(
                $"{OpcionesDeDispositivoDeDesarrollo.Seccion}: con un token configurado, SucursalId y DispositivoId son obligatorios.");
        }

        _resumenDelToken = SHA256.HashData(Encoding.UTF8.GetBytes(opciones.Token));
        _dispositivo = new DispositivoVerificado(opciones.DispositivoId, opciones.SucursalId, EstadoDeDispositivo.Activo);
    }

    public bool EsDeDesarrollo => true;

    public Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion)
    {
        if (_resumenDelToken is null || string.IsNullOrEmpty(token))
        {
            return Task.FromResult<DispositivoVerificado?>(null);
        }

        // Se comparan los resúmenes, que tienen siempre el mismo largo, en tiempo constante.
        var recibido = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Task.FromResult(CryptographicOperations.FixedTimeEquals(recibido, _resumenDelToken) ? _dispositivo : null);
    }
}
