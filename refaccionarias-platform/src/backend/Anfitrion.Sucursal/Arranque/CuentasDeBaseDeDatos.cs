using Plataforma.Automotriz.Contratos;
using Plataforma.Caja.Contratos;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Fiscal.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Anfitrion.Sucursal.Arranque;

/// <summary>
/// Las dos cuentas de la base (IT-055, modelo-fisico.md §6): la de <b>operar</b>, con la que corre el servicio y que solo puede leer y escribir datos
/// tabla por tabla, y la de <b>migrar</b>, dueña de la estructura, que solo usan los comandos <c>migrar</c> y <c>primera-configuracion</c>.
/// <c>Plataforma:BaseDatos:CadenaConexion</c> es siempre la de operar; con <see cref="CadenaMigrar"/> presente hay dos cuentas, y sin ella el servidor se
/// comporta como antes (desarrollo y pruebas). <see cref="CadenaOperar"/> la ponen los comandos que cambian a la cuenta de migrar, para saber a qué cuenta conceder.
/// </summary>
public static class CuentasDeBaseDeDatos
{
    /// <summary>Variable de entorno equivalente: <c>Plataforma__BaseDatos__CadenaConexionMigrar</c>. El servicio no la lleva.</summary>
    public const string CadenaMigrar = "Plataforma:BaseDatos:CadenaConexionMigrar";

    /// <summary>La cuenta a la que se conceden privilegios cuando la cadena principal ya es la de migrar (la ponen los comandos).</summary>
    public const string CadenaOperar = "Plataforma:BaseDatos:CadenaConexionOperar";

    /// <summary>Las declaraciones de tablas de todos los módulos del producto (una por módulo).</summary>
    public static IReadOnlyList<DeclaracionDeTablas> Declaraciones { get; } =
    [
        TablasDeCore.Declaracion, TablasDeSincronizacion.Declaracion, TablasDeCatalogo.Declaracion, TablasDeTerceros.Declaracion, TablasDeInventarios.Declaracion,
        TablasDeAutomotriz.Declaracion, TablasDeVentas.Declaracion, TablasDeCaja.Declaracion, TablasDeFinanzas.Declaracion, TablasDeCompras.Declaracion, TablasDeReportes.Declaracion, TablasDeCrm.Declaracion, TablasFiscales.Declaracion, TablasDeTaller.Declaracion,
    ];
}
