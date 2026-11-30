using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>Registra la organización licenciataria (FR-CORE-001, UC-CORE-01).</summary>
public sealed class RegistrarOrganizacion(
    IConexionOperacion operacion,
    IRepositorioOrganizaciones organizaciones,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<OrganizacionDto>> EjecutarAsync(string? nombre, OrigenDelCambio origen, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var creada = Organizacion.Crear(identificadores.Nuevo(), nombre, reloj.Ahora, origen);
                if (!creada.EsCorrecto)
                {
                    return Resultado.Fallo<OrganizacionDto>(creada.Error!);
                }

                var organizacion = creada.Valor;
                if (await organizaciones.ExisteNombreAsync(organizacion.Nombre, ct))
                {
                    return Resultado.Fallo<OrganizacionDto>(ErroresCore.NombreOrganizacionRepetido());
                }

                try
                {
                    await organizaciones.AgregarAsync(organizacion, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<OrganizacionDto>(ErroresCore.NombreOrganizacionRepetido());
                }

                return Resultado.Correcto(OrganizacionDto.De(organizacion));
            },
            cancelacion);
}
