using Plataforma.Compartido;

namespace Plataforma.Core.Aplicacion;

/// <summary>Lo que cualquier usuario con sesión puede saber de su empresa y su sucursal activas (IT-492): nada fiscal ni de otras empresas.</summary>
public sealed record EmpresaDelContexto(Guid Id, string Nombre);

/// <summary>
/// La sucursal activa de la sesión, con el código y el nombre que se muestran en la cabecera. <c>ZonaHoraria</c> es la zona IANA
/// efectiva: la propia de la sucursal o, si no tiene, la de su empresa (IT-562).
/// </summary>
public sealed record SucursalDelContexto(Guid Id, string Codigo, string Nombre, string ZonaHoraria);

/// <summary>La empresa y la sucursal de la sesión.</summary>
public sealed record ContextoConsultado(EmpresaDelContexto Empresa, SucursalDelContexto Sucursal);

/// <summary>Lectura del contexto: la empresa y la sucursal son las ÚNICAS claves de la consulta, y salen de la sesión (BR-CORE-001, BR-CORE-002).</summary>
public interface IConsultaDeContextoDeSesion
{
    /// <returns>El contexto, o nulo si la sucursal no existe en esa empresa o la empresa ya no existe.</returns>
    Task<ContextoConsultado?> ConsultarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);
}

/// <summary>Caso de uso de solo lectura de <c>GET /core/sesiones/contexto</c> (SPEC-CORE-001, IT-492). No escribe bitácora ni publica evento.</summary>
public sealed class ConsultarContextoDeSesion(IConsultaDeContextoDeSesion consulta)
{
    public const string CodigoSinContexto = "core.sesion.sin_contexto";

    public async Task<Resultado<ContextoConsultado>> EjecutarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var contexto = await consulta.ConsultarAsync(empresaId, sucursalId, cancelacion);
        return contexto is null
            ? Resultado.Fallo<ContextoConsultado>(new ErrorRegla(CodigoSinContexto, "La sesión ya no tiene empresa o sucursal."))
            : Resultado.Correcto(contexto);
    }
}
