using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>IT-056 T7 (SPEC-REP-001 §6.1 punto 4): <see cref="IArchivosGenerados"/> guarda sin vínculo, no se publica por <c>GET /core/archivos/{id}</c>, borra el contenido y conserva la fila.</summary>
public sealed class ArchivosGeneradosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task AC_IT056_T7_se_guarda_se_abre_no_sale_por_la_ruta_publica_y_al_borrar_el_contenido_queda_la_fila()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await EscenarioCatalogo.UsuarioAsync(e, "generador", ["ven.venta.crear"]);
        var contenido = Encoding.UTF8.GetBytes("a;b\n1;2\n");

        var id = (await e.EnProcesoAsync(token, async s => Resultado.Correcto(await s.GetRequiredService<IArchivosGenerados>().GuardarAsync(
            EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, Guid.CreateVersion7(), new MemoryStream(contenido), "ventas_S1_2026-12-01_2026-12-02.csv", "text/csv", CancellationToken.None)))).Valor;

        var leido = (await e.EnProcesoAsync(token, async s =>
        {
            await using var flujo = await s.GetRequiredService<IArchivosGenerados>().AbrirAsync(EscenarioDeSesion.EmpresaId, id, CancellationToken.None);
            using var memoria = new MemoryStream();
            await flujo!.CopyToAsync(memoria);
            return Resultado.Correcto(memoria.ToArray());
        })).Valor;
        Assert.Equal(contenido, leido);
        Assert.Equal(contenido.Length, await e.ConsultarEscalarAsync<long>($"SELECT tamano FROM core_archivo WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/core/archivos/{id}", token)).Estado);

        var otraEmpresa = (await e.EnProcesoAsync(token, async s => Resultado.Correcto(await s.GetRequiredService<IArchivosGenerados>().AbrirAsync(EscenarioDeSesion.OtraEmpresaId, id, CancellationToken.None)))).Valor;
        Assert.Null(otraEmpresa);

        _ = await e.EnProcesoAsync(token, async s =>
        {
            var servicio = s.GetRequiredService<IArchivosGenerados>();
            await servicio.BorrarContenidoAsync(EscenarioDeSesion.EmpresaId, id, CancellationToken.None);
            await servicio.BorrarContenidoAsync(EscenarioDeSesion.EmpresaId, id, CancellationToken.None);
            return Resultado.Correcto(true);
        });
        var despues = (await e.EnProcesoAsync(token, async s => Resultado.Correcto(await s.GetRequiredService<IArchivosGenerados>().AbrirAsync(EscenarioDeSesion.EmpresaId, id, CancellationToken.None)))).Valor;
        Assert.Null(despues);
        Assert.Equal(1, await e.ContarAsync("core_archivo", $"id = UUID_TO_BIN('{id}')"));
    }
}
