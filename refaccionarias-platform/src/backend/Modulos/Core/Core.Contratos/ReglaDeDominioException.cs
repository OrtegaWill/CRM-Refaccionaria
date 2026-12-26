using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>
/// Una regla de dominio que no se puede devolver como <see cref="Resultado"/> porque se rompe dentro de una pieza transversal (por ejemplo, al publicar un evento en la transacción del hecho).
/// El anfitrión la responde como el error de regla que lleva (422 <c>regla-negocio</c>, como <c>RespuestasApi.ErrorDeRegla</c>), nunca como un 500, y la operación se revierte (IT-876).
/// Cada módulo hereda la suya con su código; el anfitrión no conoce a los módulos.
/// </summary>
public class ReglaDeDominioException(ErrorRegla error) : Exception(error?.Mensaje)
{
    public ErrorRegla Error { get; } = error ?? throw new ArgumentNullException(nameof(error));
}
