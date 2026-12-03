using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Fiscal.EscenarioFiscal;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 8 (IT-072), candados del simulador por el anfitrión: el 2 (CP-FIS-77, un adaptador de desarrollo en <c>Production</c> no arranca; sin adaptador, sí)
/// y el 4 (<c>PUT /emisor</c> no acepta <c>simulado</c>).
/// </summary>
public sealed class CandadosDelSimuladorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Dictionary<string, string?> ParaVerificar = new()
    {
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        ["Plataforma:BaseDatos:CadenaConexion"] = "Server=127.0.0.1;Port=1;Database=no_se_usa;User=nadie;Password=nada",
        ["Plataforma:Migraciones:Ruta"] = AppContext.BaseDirectory,
    };

    private sealed class EsquemaAlDia : IVerificadorDeEsquema
    {
        public Task VerificarAsync(EjecutorMigraciones ejecutor, IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion) => Task.CompletedTask;
    }

    private sealed class VerificadorReal : IVerificadorDispositivo
    {
        public Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion) => Task.FromResult<DispositivoVerificado?>(null);
    }

    private sealed class ProveedorDeDesarrollo : IProveedorTimbrado
    {
        public string Clave => "de-desarrollo";

        public bool EsDeDesarrollo => true;

        public CapacidadesDeProveedor Capacidades => new(true, true, 1000, false);

        public Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c) => throw new NotSupportedException();

        public Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c) => throw new NotSupportedException();

        public Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c) => throw new NotSupportedException();

        public Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c) => throw new NotSupportedException();

        public Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c) => throw new NotSupportedException();

        public Task<ResultadoDePrueba> ProbarAsync(CancellationToken c) => throw new NotSupportedException();
    }

    private static string Arrancar(FabricaAnfitrion fabrica)
    {
        using (fabrica)
        {
            try
            {
                using var cliente = fabrica.CreateClient();
                return string.Empty;
            }
            catch (Exception ex)
            {
                return ex.ToString();
            }
        }
    }

    private static FabricaAnfitrion EnProduccion(bool conProveedorDeDesarrollo) =>
        new FabricaAnfitrion().ConConfiguracion(ParaVerificar).ConEntorno("Production").ConServicios(s =>
        {
            s.AddSingleton<IVerificadorDispositivo, VerificadorReal>();
            s.AddSingleton<IVerificadorDeEsquema, EsquemaAlDia>();
            if (conProveedorDeDesarrollo)
            {
                s.AddSingleton<IProveedorTimbrado, ProveedorDeDesarrollo>();
            }
        });

    [Fact(Timeout = 120_000)]
    public async Task CP_FIS_77_en_produccion_un_proveedor_de_desarrollo_impide_arrancar_y_sin_proveedor_arranca()
    {
        await Task.Yield();

        var conDesarrollo = Arrancar(EnProduccion(conProveedorDeDesarrollo: true));
        var sinProveedor = Arrancar(EnProduccion(conProveedorDeDesarrollo: false));

        Assert.Contains("de-desarrollo", conDesarrollo, StringComparison.Ordinal);
        Assert.Contains("solo de desarrollo", conDesarrollo, StringComparison.Ordinal);
        Assert.Equal(string.Empty, sinProveedor);
    }

    [Fact(Timeout = 180_000)]
    public async Task Candado4_PUT_emisor_no_acepta_el_ambiente_simulado()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conLlaveMaestra: true);

        var simulado = await f.E.ReemplazarAsync("/api/v1/fis/emisor", f.Admin, new { rfc = Rfc, nombre = "Empresa Inventada", regimenFiscal = "R-PM", ambiente = "simulado" });
        var pruebas = await f.E.ReemplazarAsync("/api/v1/fis/emisor", f.Admin, new { rfc = Rfc, nombre = "Empresa Inventada", regimenFiscal = "R-PM", ambiente = "pruebas" });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (simulado.Estado, simulado.Codigo));
        Assert.Contains("ambiente", simulado.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, pruebas.Estado);
    }
}
