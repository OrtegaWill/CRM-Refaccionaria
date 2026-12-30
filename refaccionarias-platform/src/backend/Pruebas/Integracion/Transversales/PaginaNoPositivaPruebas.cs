using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Aplicacion.Sincronizacion;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Crm;
using Plataforma.Pruebas.Integracion.Reportes;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Reportes.Aplicacion;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-1188: un <c>pagina</c> menor o igual que 0 da la primera página (en proceso) o 400 (reportes por HTTP) en los cinco sitios que corrigió IT-1170.
/// Solo datos ficticios. El servicio de fondo de exportaciones no interfiere (3600 s entre revisiones).
/// </summary>
public sealed class PaginaNoPositivaPruebas(MySqlDesechable mysql) : PruebaDeExportacion(mysql, "3600")
{
    private const string Fecha = "'2026-01-01 00:00:00.000'";

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    [Fact(Timeout = 180_000)]
    public async Task IT1188_A_diferencias_con_pagina_no_positiva_dan_la_primera()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var empresa = EscenarioDeSesion.EmpresaId;
        var unidad = Guid.CreateVersion7();
        await e.EjecutarAsync($"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({B(unidad)}, {B(empresa)}, 'PZA', 'Pieza ficticia', 1, {Fecha})");
        foreach (var codigo in new[] { "PAG-1", "PAG-2" })
        {
            await e.EjecutarAsync(
                "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) VALUES "
                + $"({B(Guid.CreateVersion7())}, {B(empresa)}, 'producto', '{codigo}', 'Producto ficticio {codigo}', {B(unidad)}, 1, 'activo', {Fecha})");
        }

        var bloque = await e.EnOperacionAsync(s => s.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCatalogo>().Single().ExportarAsync(empresa, CancellationToken.None));

        async Task<string> NuevosAsync(int pagina)
        {
            var d = await new DiferenciasDeCatalogo().CompararAsync(null, bloque, new ConsultaDeDiferencias(false, pagina, 1), CancellationToken.None);
            return JsonSerializer.SerializeToElement(d!.Detalle).GetProperty("conceptosNuevos").GetRawText();
        }

        var primera = await NuevosAsync(1);
        var segunda = await NuevosAsync(2);
        Assert.Contains("PAG-", primera, StringComparison.Ordinal);
        Assert.Contains("PAG-", segunda, StringComparison.Ordinal);
        Assert.NotEqual(primera, segunda);
        foreach (var pagina in new[] { 0, -2 })
        {
            var nuevos = string.Empty;
            Assert.Null(await Record.ExceptionAsync(async () => nuevos = await NuevosAsync(pagina)));
            Assert.Equal(primera, nuevos);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1188_B_historial_de_seguimiento_con_pagina_no_positiva_da_la_primera()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes);
        var ana = await e.VendedorAsync("ana");
        var tercero = await e.NuevoTerceroAsync(ana, "Tercero Ficticio Paginado");
        foreach (var resumen in new[] { "Primera llamada ficticia", "Segunda llamada ficticia" })
        {
            var creada = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = tercero, tipo = "llamada", resumen });
            Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
            e.Reloj.Ahora = e.Reloj.Ahora.AddMinutes(1);
        }

        Task<PaginaDeSeccion> PaginaAsync(int pagina) => e.EnOperacionAsync(async s =>
        {
            var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(ana.Token, CancellationToken.None);
            var seccion = s.GetServices<ISeccionHistorialTercero>().OfType<HistorialDeSeguimiento>().Single();
            return await seccion.ObtenerAsync(sesion.Valor.EmpresaId, Guid.Parse(tercero), null, null, pagina, 1, CancellationToken.None);
        });

        var primera = await PaginaAsync(1);
        var segunda = await PaginaAsync(2);
        Assert.Equal(2, primera.Total);
        Assert.NotEqual(Assert.Single(primera.Elementos).Id, Assert.Single(segunda.Elementos).Id);
        foreach (var pagina in new[] { 0, -1 })
        {
            PaginaDeSeccion? obtenida = null;
            Assert.Null(await Record.ExceptionAsync(async () => obtenida = await PaginaAsync(pagina)));
            Assert.Equal(primera.Total, obtenida!.Total);
            Assert.Equal(primera.Elementos.Single().Id, Assert.Single(obtenida.Elementos).Id);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT1188_C_exportaciones_con_pagina_no_positiva_dan_la_primera()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("adm-paginas", ["rep.exportaciones.administrar"]);
        var token = await e.TokenDeAsync("adm-paginas");
        foreach (var solicitado in new[] { "2026-11-20 10:00:00", "2026-11-28 10:00:00" })
        {
            await e.EjecutarAsync(
                "INSERT INTO rep_exportacion (id, empresa_id, sucursal_id, reporte, filtros, formato, alcance, huella, estado, archivo_id, solicito_id, solicitado_en, terminado_en, vence_en, con_costo, "
                + "permisos, horas_de_vida, intentos, filas, creado_en) VALUES "
                + $"({B(Guid.CreateVersion7())}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, 'ventas', '{{}}', 'xlsx', 'sucursal', UNHEX(SHA2(UUID(), 256)), 'fallida', NULL, "
                + $"{B(usuario.Id)}, '{solicitado}', '{solicitado}', NULL, 0, '[]', 24, 0, 7, '{solicitado}')");
        }

        async Task<string> IdsAsync(bool deLaEmpresa, int pagina) => await e.EnOperacionAsync(async s =>
        {
            var sesion = (await s.GetRequiredService<ValidarSesion>().EjecutarAsync(token, CancellationToken.None)).Valor;
            var caso = s.GetRequiredService<ConsultarExportaciones>();
            var r = deLaEmpresa
                ? await caso.ListarDeLaEmpresaAsync(sesion, new ConsultaDeExportaciones(null, null, null, null, null, null), pagina, 1, CancellationToken.None)
                : await caso.ListarAsync(sesion, pagina, 1, CancellationToken.None);
            Assert.True(r.EsCorrecto, r.Error?.Mensaje);
            var cuerpo = JsonSerializer.SerializeToElement(r.Valor);
            Assert.Equal(2, cuerpo.GetProperty("total").GetInt32());
            return string.Join(",", cuerpo.GetProperty("datos").EnumerateArray().Select(f => f.GetProperty("id").GetString()));
        });

        foreach (var deLaEmpresa in new[] { false, true })
        {
            var primera = await IdsAsync(deLaEmpresa, 1);
            Assert.True(Guid.TryParse(primera, out _), primera);
            Assert.NotEqual(primera, await IdsAsync(deLaEmpresa, 2));
            foreach (var pagina in new[] { 0, -1 })
            {
                var ids = string.Empty;
                Assert.Null(await Record.ExceptionAsync(async () => ids = await IdsAsync(deLaEmpresa, pagina)));
                Assert.Equal(primera, ids);
            }
        }
    }

    [Fact(Timeout = 300_000)]
    public Task IT1188_D_reporte_con_pagina_cero_da_400() => PaginaCeroEsMalFormadaAsync("/api/v1/rep/ventas?desde=2026-11-01&hasta=2026-11-30");

    [Fact(Timeout = 300_000)]
    public Task IT1188_E_opciones_con_pagina_cero_dan_400() => PaginaCeroEsMalFormadaAsync("/api/v1/rep/ventas/opciones/clienteId?desde=2026-11-01&hasta=2026-11-30");

    private async Task PaginaCeroEsMalFormadaAsync(string ruta)
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var reportero = await EscenarioCatalogo.UsuarioAsync(e, "reportero", ["rep.ventas.consultar"]);

        var control = await e.ObtenerAsync(ruta + "&pagina=1", reportero);
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        var cero = await e.ObtenerAsync(ruta + "&pagina=0", reportero);
        Assert.True(cero.Estado == HttpStatusCode.BadRequest, $"{(int)cero.Estado} {cero.Texto}");
        Assert.Equal("core.peticion_mal_formada", cero.Codigo);
    }
}
