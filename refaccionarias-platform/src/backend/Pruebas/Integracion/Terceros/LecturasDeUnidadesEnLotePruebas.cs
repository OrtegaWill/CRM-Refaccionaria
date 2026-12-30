using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-1206 (contrato de TER para TAL, BR-CORE-001): <c>IUnidades.LecturasAsync</c> da la misma lectura que <c>ObtenerAsync</c>, solo de unidades de la empresa con propietario vigente,
/// una consulta por cada 500 identificadores. Datos ficticios.
/// </summary>
public sealed class LecturasDeUnidadesEnLotePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task AC_1206_el_lote_da_las_lecturas_de_la_empresa_como_ObtenerAsync_y_una_consulta_por_cada_500()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var cliente = await e.TerceroOkAsync(admin, "Cliente Ficticio Lote");
        var (tipo, primera) = await e.TipoYUnidadAsync(admin, cliente, "LOTE-1");
        var conLectura = Guid.Parse(primera);
        var sinLectura = await OtraUnidadAsync(e, admin, tipo, cliente, "LOTE-2");
        var sinPropietario = await OtraUnidadAsync(e, admin, tipo, cliente, "LOTE-3");
        var ajena = Guid.CreateVersion7();
        var inexistente = Guid.CreateVersion7();
        await e.EjecutarAsync($"UPDATE ter_unidad SET lectura_uso = 2417.63 WHERE id = UUID_TO_BIN('{conLectura}')");
        await e.EjecutarAsync($"UPDATE ter_unidad SET lectura_uso = NULL WHERE id = UUID_TO_BIN('{sinLectura}')");
        await e.EjecutarAsync($"UPDATE ter_unidad SET lectura_uso = 10 WHERE id = UUID_TO_BIN('{sinPropietario}')");
        await e.EjecutarAsync($"UPDATE ter_unidad_propietario SET hasta = desde WHERE unidad_id = UUID_TO_BIN('{sinPropietario}')");
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; "
            + "INSERT INTO ter_unidad (id, empresa_id, tipo_unidad_id, identificador, descripcion, medida_uso, lectura_uso, estado, creado_en) "
            + $"SELECT UUID_TO_BIN('{ajena}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), tipo_unidad_id, identificador, descripcion, medida_uso, 999, estado, creado_en FROM ter_unidad WHERE id = UUID_TO_BIN('{conLectura}'); "
            + "INSERT INTO ter_unidad_propietario (id, empresa_id, unidad_id, tercero_id, desde, creado_en) "
            + $"SELECT UUID_TO_BIN('{Guid.CreateVersion7()}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{ajena}'), tercero_id, desde, creado_en FROM ter_unidad_propietario WHERE unidad_id = UUID_TO_BIN('{conLectura}'); "
            + "SET FOREIGN_KEY_CHECKS = 1");
        await using var alcance = e.Servicios.CreateAsyncScope();
        var unidades = alcance.ServiceProvider.GetRequiredService<IUnidades>();
        var empresa = EscenarioDeSesion.EmpresaId;

        Guid[] pedidas = [conLectura, sinLectura, sinPropietario, ajena, inexistente, conLectura];
        var lecturas = await unidades.LecturasAsync(empresa, pedidas, default);

        Assert.Equal(2, lecturas.Count);
        Assert.Equal(2417.63m, lecturas[conLectura]);
        Assert.Null(lecturas[sinLectura]);
        foreach (var id in pedidas)
        {
            var una = await unidades.ObtenerAsync(empresa, id, default);
            Assert.Equal(una is not null, lecturas.ContainsKey(id));
            Assert.Equal(una?.LecturaUso, lecturas.GetValueOrDefault(id));
        }

        Assert.Equal(0, await ConsultasAsync(async () => Assert.Empty(await unidades.LecturasAsync(empresa, [], default))));

        // 501 distintos (con repetidos de más) son dos consultas; la que existe va en el segundo lote.
        List<Guid> muchas = [.. Enumerable.Range(0, 500).Select(_ => Guid.CreateVersion7()), conLectura];
        muchas.AddRange(muchas.Take(20));
        Assert.Equal(2, await ConsultasAsync(async () => Assert.Equal(2417.63m, Assert.Single(await unidades.LecturasAsync(empresa, muchas, default)).Value)));
        Assert.Equal(1, await ConsultasAsync(async () => _ = await unidades.LecturasAsync(empresa, [.. muchas.Take(500)], default)));
    }

    private static async Task<Guid> OtraUnidadAsync(EscenarioDeSesion e, string token, string tipo, string cliente, string identificador)
    {
        var r = await e.PublicarAsync("/api/v1/ter/unidades", token, new { tipoUnidadId = tipo, identificador, descripcion = "Unidad ficticia", propietarioId = cliente });
        Assert.True(r.Estado == System.Net.HttpStatusCode.Created, r.Texto);
        return Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!);
    }

    /// <summary>Las órdenes de MySQL que descienden de la acción. <see cref="OrdenesDeLaPeticion"/> solo cuenta peticiones HTTP y aquí el contrato se llama en proceso.</summary>
    private static async Task<int> ConsultasAsync(Func<Task> accion)
    {
        using var propio = new ActivitySource("Pruebas.IT1206." + Guid.NewGuid().ToString("N"));
        var vistas = 0;
        string? raiz = null;
        using var oyente = new ActivityListener
        {
            ShouldListenTo = origen => origen.Name == "MySqlConnector" || origen.Name == propio.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a =>
            {
                if (a.OperationName == "Execute" && a.RootId == raiz)
                {
                    _ = Interlocked.Increment(ref vistas);
                }
            },
        };
        ActivitySource.AddActivityListener(oyente);
        using var medida = propio.StartActivity("medida");
        Assert.NotNull(medida);
        raiz = medida.RootId;
        await accion();
        return vistas;
    }
}
