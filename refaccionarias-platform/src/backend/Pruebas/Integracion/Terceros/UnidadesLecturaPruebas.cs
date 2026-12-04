using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>Registro de la lectura de uso de una unidad por contrato en proceso (SPEC-TAL-001 §F, K7; §6.1, punto 7). Datos ficticios.</summary>
public sealed class UnidadesLecturaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TAL_001_K7_guarda_la_lectura_con_version_bitacora_y_evento_y_una_menor_sin_permiso_no_cambia_nada()
    {
        using var e = await EscenarioAsync();
        var (admin, unidad) = await UnidadNuevaAsync(e);

        var primera = await RegistrarAsync(e, admin, unidad, 1500.5m);
        var igual = await RegistrarAsync(e, admin, unidad, 1500.5m);
        var menor = await RegistrarAsync(e, admin, unidad, 900m);

        Assert.Equal([1500.5m, 1500.5m, 1500.5m], [primera.Valor, igual.Valor, menor.Valor]);
        await AfirmarAsync(e, admin, unidad, 1500.5m, version: 2, cambios: 1);

        var corregida = await RegistrarAsync(e, admin, unidad, 900m, permitirMenor: true);

        Assert.Equal(900m, corregida.Valor);
        await AfirmarAsync(e, admin, unidad, 900m, version: 3, cambios: 2);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ter_unidad' AND accion = 'cambio' AND valores_anteriores LIKE '%1500.5%' AND valores_nuevos LIKE '%900%'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_K7_otra_empresa_o_una_unidad_inexistente_no_existe_y_una_lectura_fuera_de_rango_es_invalida()
    {
        using var e = await EscenarioAsync();
        var (admin, unidad) = await UnidadNuevaAsync(e);

        var otraEmpresa = await RegistrarAsync(e, admin, unidad, 10m, empresa: EscenarioDeSesion.OtraEmpresaId);
        var inexistente = await RegistrarAsync(e, admin, Guid.NewGuid(), 10m);
        var negativa = await RegistrarAsync(e, admin, unidad, -1m, permitirMenor: true);
        var enorme = await RegistrarAsync(e, admin, unidad, 10_000_000_000m);

        Assert.Equal("core.no_existe", otraEmpresa.Error!.Codigo);
        Assert.Equal("core.no_existe", inexistente.Error!.Codigo);
        Assert.Equal("core.datos_invalidos", negativa.Error!.Codigo);
        Assert.Equal("core.datos_invalidos", enorme.Error!.Codigo);
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.unidad.actualizada'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TAL_001_K7_va_en_la_transaccion_de_quien_llama_y_si_esta_falla_no_queda_nada()
    {
        using var e = await EscenarioAsync();
        var (admin, unidad) = await UnidadNuevaAsync(e);

        var r = await ComoAsync(e, admin, async s =>
        {
            var dentro = await s.GetRequiredService<IUnidades>().RegistrarLecturaAsync(Empresa, unidad, 700m, false, default);
            Assert.Equal(700m, dentro.Valor);
            return Resultado.Fallo<decimal>(new ErrorRegla("prueba.falla", "Falla de prueba.", []));
        });

        Assert.False(r.EsCorrecto);
        await AfirmarAsync(e, admin, unidad, null, version: 1, cambios: 0);
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TAL_001_K7_dos_registros_a_la_vez_no_dejan_la_lectura_menor()
    {
        using var e = await EscenarioAsync();
        var (admin, unidad) = await UnidadNuevaAsync(e);
        Assert.True((await RegistrarAsync(e, admin, unidad, 100m)).EsCorrecto);
        Task<Resultado<decimal>>? segundo = null;

        var primero = await ComoAsync(e, admin, async s =>
        {
            var r = await s.GetRequiredService<IUnidades>().RegistrarLecturaAsync(Empresa, unidad, 500m, false, default);
            segundo = Task.Run(() => RegistrarAsync(e, admin, unidad, 400m));
            using var cancelarRetraso = new CancellationTokenSource();
            var retraso = Task.Delay(TimeSpan.FromSeconds(3), cancelarRetraso.Token);
            var ganador = await Task.WhenAny(segundo, retraso);
            cancelarRetraso.Cancel(); // libera el temporizador
            Assert.NotSame(segundo, ganador); // espera a que el primero confirme
            return r;
        });

        Assert.Equal(500m, primero.Valor);
        Assert.Equal(500m, (await segundo!).Valor);
        await AfirmarAsync(e, admin, unidad, 500m, version: 3, cambios: 2);
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TAL_001_K7_una_lectura_que_redondea_a_la_guardada_no_cambia_nada()
    {
        using var e = await EscenarioAsync();
        var (admin, unidad) = await UnidadNuevaAsync(e);
        Assert.True((await RegistrarAsync(e, admin, unidad, 100.0001m)).EsCorrecto);

        var casiIgual = await RegistrarAsync(e, admin, unidad, 100.00012m);
        var casiIgualPorAbajo = await RegistrarAsync(e, admin, unidad, 100.00006m);

        Assert.Equal([100.0001m, 100.0001m], [casiIgual.Valor, casiIgualPorAbajo.Valor]);
        await AfirmarAsync(e, admin, unidad, 100.0001m, version: 2, cambios: 1);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_K7_una_unidad_que_existe_en_otra_empresa_no_existe_para_la_sesion_propia()
    {
        using var e = await EscenarioAsync();
        var (admin, unidad) = await UnidadNuevaAsync(e);
        await e.EjecutarAsync($"UPDATE ter_unidad SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{unidad}')");

        var r = await RegistrarAsync(e, admin, unidad, 10m);

        Assert.Equal("core.no_existe", r.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("ter_unidad", "lectura_uso IS NULL AND version = 1"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.unidad.actualizada'"));
    }

    private static async Task<(string Token, Guid Unidad)> UnidadNuevaAsync(EscenarioDeSesion e)
    {
        var admin = await e.UsuarioAsync("admin");
        var (_, unidad) = await e.TipoYUnidadAsync(admin, await e.TerceroOkAsync(admin, "Ana"));
        return (admin, Guid.Parse(unidad));
    }

    private static Task<Resultado<decimal>> RegistrarAsync(EscenarioDeSesion e, string token, Guid unidad, decimal lectura, bool permitirMenor = false, Guid? empresa = null) =>
        ComoAsync(e, token, s => s.GetRequiredService<IUnidades>().RegistrarLecturaAsync(empresa ?? Empresa, unidad, lectura, permitirMenor, default));

    private static Task<Resultado<decimal>> ComoAsync(EscenarioDeSesion e, string token, Func<IServiceProvider, Task<Resultado<decimal>>> trabajo) =>
        e.EnOperacionAsync(async s =>
        {
            var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(token, CancellationToken.None);
            Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
            return await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(_ => trabajo(s), CancellationToken.None);
        });

    private static async Task AfirmarAsync(EscenarioDeSesion e, string token, Guid unidad, decimal? lectura, int version, int cambios)
    {
        var r = await e.ObtenerAsync($"/api/v1/ter/unidades/{unidad}", token);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var guardada = r.Cuerpo.GetProperty("lecturaUso");
        Assert.Equal(lectura, guardada.ValueKind == System.Text.Json.JsonValueKind.Null ? null : guardada.GetDecimal());
        Assert.Equal(version, r.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(cambios, await e.ContarAsync("core_bitacora", "entidad = 'ter_unidad' AND accion = 'cambio'"));
        Assert.Equal(cambios, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.unidad.actualizada'"));
    }
}
