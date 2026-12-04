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
/// el 3 (un comprobante <c>simulado</c> en la base impide arrancar fuera de desarrollo y pruebas) y el 4 (<c>PUT /emisor</c> no acepta <c>simulado</c>).
/// </summary>
public sealed class CandadosDelSimuladorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static Dictionary<string, string?> ParaVerificar(string cadena) => new()
    {
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
        ["Plataforma:Migraciones:Ruta"] = AppContext.BaseDirectory,
    };

    /// <summary>Una base nueva con todas las migraciones del producto, aplicadas por un anfitrión del entorno de pruebas.</summary>
    private async Task<string> BaseMigradaAsync()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
        });
        using var cliente = fabrica.CreateClient();
        return cadena;
    }

    /// <summary>Un comprobante del ambiente indicado, con datos inventados y sin sus llaves (solo importa el ambiente).</summary>
    private static async Task InsertarComprobanteAsync(string cadena, string ambiente)
    {
        await using var conexion = new MySqlConnector.MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SET FOREIGN_KEY_CHECKS = 0; "
            + "INSERT INTO fis_comprobante (id, empresa_id, sucursal_id, tipo, estado, ambiente, proveedor, serie, folio, fecha, zona_horaria, emisor_rfc, emisor_nombre, emisor_regimen, "
            + "lugar_expedicion, receptor_rfc, receptor_nombre, receptor_regimen, receptor_codigo_postal, uso_cfdi, moneda, subtotal, descuento, impuestos, total, certificado_id, "
            + "certificado_numero, catalogo_version_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), 'ingreso', 'pendiente', @a, 'simulado', 'F', "
            + "CAST(FLOOR(RAND() * 1000000) AS CHAR), '2026-12-03 10:00:00', 'America/Mexico_City', 'AAA010101AAA', 'Empresa Inventada', 'R-PM', '00000', 'XAXX010101000', "
            + "'Publico Inventado', 'R-X', '00000', 'U-X', 'MXN', 100.00, 0.00, 16.00, 116.00, UUID_TO_BIN(UUID()), '30001000000500000001', UUID_TO_BIN(UUID()), UTC_TIMESTAMP(3)); "
            + "SET FOREIGN_KEY_CHECKS = 1";
        comando.Parameters.AddWithValue("@a", ambiente);
        await comando.ExecuteNonQueryAsync();
    }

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

    private static FabricaAnfitrion EnProduccion(string cadena, bool conProveedorDeDesarrollo = false, string entorno = "Production") =>
        new FabricaAnfitrion().ConConfiguracion(ParaVerificar(cadena)).ConEntorno(entorno).ConServicios(s =>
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
        var cadena = await BaseMigradaAsync();

        var conDesarrollo = Arrancar(EnProduccion(cadena, conProveedorDeDesarrollo: true));
        var sinProveedor = Arrancar(EnProduccion(cadena, conProveedorDeDesarrollo: false));

        Assert.Contains("de-desarrollo", conDesarrollo, StringComparison.Ordinal);
        Assert.Contains("solo de desarrollo", conDesarrollo, StringComparison.Ordinal);
        Assert.Equal(string.Empty, sinProveedor);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_candado3_un_comprobante_simulado_en_la_base_impide_arrancar_fuera_de_desarrollo_y_pruebas()
    {
        var cadena = await BaseMigradaAsync();
        await InsertarComprobanteAsync(cadena, "pruebas");
        await InsertarComprobanteAsync(cadena, "produccion");

        var sinSimulados = Arrancar(EnProduccion(cadena));
        await InsertarComprobanteAsync(cadena, "simulado");
        var conSimulado = Arrancar(EnProduccion(cadena));
        var enStaging = Arrancar(EnProduccion(cadena, entorno: "Staging"));
        var enPruebas = Arrancar(EnProduccion(cadena, entorno: "Pruebas"));

        Assert.Equal(string.Empty, sinSimulados);
        Assert.Contains("ArranqueFiscalInvalidoException", conSimulado, StringComparison.Ordinal);
        Assert.Contains("candado 3", conSimulado, StringComparison.Ordinal);
        Assert.Contains("candado 3", enStaging, StringComparison.Ordinal);
        Assert.Equal(string.Empty, enPruebas);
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
