using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Finanzas.Contratos;

namespace Plataforma.Finanzas.Api;

/// <summary>
/// Entrada del módulo FIN para el anfitrión (SPEC-FIN-001; IT-037 lo deja registrado y vacío). Las iteraciones de FIN agregan sus rutas en esta carpeta
/// (un archivo <c>RutasDeX</c> por grupo y una línea en <see cref="MapearRutas"/>), sus servicios en <see cref="RegistrarServicios"/> y sus migraciones en
/// <c>database/migrations/fin</c>; ningún otro archivo compartido cambia.
/// </summary>
public sealed class FinanzasModulo : IModulo
{
    public ModuloDeclaracion Declaracion => DeclaracionFinanzas.Declaracion;

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        // Sin implementaciones todavía: ICredito, ISaldosFavor e IAbonos se registran aquí cuando FIN las construya. Mientras falten, el consumidor
        // sigue la columna «Si falta» de la matriz (ver IntegracionesOpcionales de VEN y POS): nunca un error 500.
    }

    public void MapearRutas(IEndpointRouteBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
    }
}
