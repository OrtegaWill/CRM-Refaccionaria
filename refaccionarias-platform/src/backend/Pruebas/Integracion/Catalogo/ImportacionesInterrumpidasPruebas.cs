using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-034 (DEC-137, H7): una importación inmediata que quedó «procesando» por una caída no espera para siempre: al arrancar el proceso, o pasado el tope,
/// pasa a «fallida» y dice que no se aplicó nada. Una que sigue vigente, o una en cola con archivo, no se toca. Un solo reloj: el del escenario.
/// </summary>
public sealed class ImportacionesInterrumpidasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?>
    {
        ["Plataforma:Sesion:VidaAccesoMinutos"] = "600",
        ["Plataforma:Catalogo:SegundosEntreImportaciones"] = "1",
    };

    /// <summary>
    /// Igual que <see cref="Ajustes"/> pero con el proceso en segundo plano casi detenido (una revisión por hora): la prueba que llama a
    /// <c>CerrarInterrumpidasAsync</c> por su cuenta y espera que una importación «en cola» (con archivo) siga «procesando» no puede compartir la base con un
    /// proceso que cada segundo toma esa fila, la intenta aplicar con un contenido que no es un archivo y la deja «fallida».
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string?> AjustesSinProceso = new Dictionary<string, string?>
    {
        ["Plataforma:Sesion:VidaAccesoMinutos"] = "600",
        ["Plataforma:Catalogo:SegundosEntreImportaciones"] = "3600",
    };

    private Task<EscenarioDeSesion> EscenarioAsync(IReadOnlyDictionary<string, string?>? ajustes = null) =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes ?? Ajustes);

    private static async Task<Guid> InsertarAsync(EscenarioDeSesion e, DateTimeOffset creada, bool conArchivo)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO cat_importacion (id, empresa_id, nombre_archivo, estado, simular, total_filas, filas_correctas, filas_con_error, errores, avance, contenido, creado_en) "
            + $"VALUES (UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'plantilla.csv', 'procesando', 0, 10, 10, 0, '[]', 40, {(conArchivo ? "'x'" : "NULL")}, '{creada.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}')");
        return id;
    }

    private static async Task<(string Estado, string? Detalle)> LeerAsync(EscenarioDeSesion e, Guid id) =>
        (await e.ConsultarEscalarAsync<string>($"SELECT estado FROM cat_importacion WHERE id = UUID_TO_BIN('{id}')"),
         await e.ConsultarEscalarAsync<string?>($"SELECT detalle FROM cat_importacion WHERE id = UUID_TO_BIN('{id}')"));

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_3_al_arrancar_una_importacion_inmediata_anterior_al_proceso_pasa_a_fallida_y_dice_que_no_se_aplico_nada()
    {
        using var e = await EscenarioAsync(AjustesSinProceso);
        var ahora = e.Reloj.Ahora;
        var huerfana = await InsertarAsync(e, ahora.AddMinutes(-5), conArchivo: false);
        var enCola = await InsertarAsync(e, ahora.AddMinutes(-5), conArchivo: true);

        // El proceso «arranca» un minuto después: lo que se creó antes y no tiene archivo no puede seguir en curso.
        var cerradas = await e.EnOperacionAsync(s => s.GetRequiredService<ImportarConceptos>().CerrarInterrumpidasAsync(ahora.AddMinutes(1), CancellationToken.None));

        Assert.InRange(cerradas, 0, 1); // el proceso en segundo plano, que arrancó con el mismo reloj, pudo cerrarla antes
        var (estado, detalle) = await LeerAsync(e, huerfana);
        Assert.Equal("fallida", estado);
        Assert.Contains("no se aplicó nada", detalle, StringComparison.Ordinal);
        Assert.Equal("procesando", (await LeerAsync(e, enCola)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_3_pasado_el_tope_el_proceso_en_segundo_plano_la_marca_fallida_y_la_vigente_no_se_toca()
    {
        using var e = await EscenarioAsync();
        var ahora = e.Reloj.Ahora;
        var vieja = await InsertarAsync(e, ahora.AddHours(-2), conArchivo: false);
        var vigente = await InsertarAsync(e, ahora, conArchivo: false);

        string estado = "procesando";
        for (var i = 0; i < 40 && estado == "procesando"; i++)
        {
            await Task.Delay(500);
            estado = (await LeerAsync(e, vieja)).Estado;
        }

        Assert.Equal("fallida", estado);
        Assert.Contains("no se aplicó nada", (await LeerAsync(e, vieja)).Detalle, StringComparison.Ordinal);
        Assert.Equal("procesando", (await LeerAsync(e, vigente)).Estado);
    }
}
