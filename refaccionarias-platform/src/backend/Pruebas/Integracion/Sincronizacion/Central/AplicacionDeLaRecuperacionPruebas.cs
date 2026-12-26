using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Infraestructura;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// Restaurador de prueba (doble) del contrato <see cref="IRestauradorDeEvento"/>: copia por id las filas del sobre en <c>prueba_restaurada</c> y cuenta en
/// <c>veces</c> cuántas veces se escribió cada una. El cuerpo manda: <c>padre</c> (falta si no está), <c>publicar</c> (publica un evento, que sin eco no sale),
/// <c>falla</c> (lanza después de escribir) y <c>folios</c>.
/// </summary>
internal sealed class RestauradorDePrueba(IConexionOperacion operacion, IEventos eventos) : IRestauradorDeEvento
{
    public const string TipoDeEvento = "pruebar.pieza.guardada";

    public IReadOnlyList<string> Tipos => [TipoDeEvento];

    public IReadOnlyList<int> Versiones => [1];

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre) =>
        [new ReferenciaDeEvento("pruebar.agregado", Guid.Parse((string)JsonNode.Parse(sobre.Datos)!["agregado"]!))];

    public async Task<ResultadoDeRestauracion> RestaurarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        var sql = new ComandosSql(operacion);
        if ((string?)cuerpo["padre"] is { } padre
            && await sql.ContarAsync("SELECT COUNT(*) FROM prueba_restaurada WHERE id = @id", cancelacion, ("@id", Guid.Parse(padre))) == 0)
        {
            return ResultadoDeRestauracion.Falta(new ReferenciaDeEvento("pruebar.pieza", Guid.Parse(padre)));
        }

        foreach (var fila in cuerpo["filas"]!.AsArray())
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO prueba_restaurada (id, agregado, valor, veces) VALUES (@id, @agregado, @valor, 1) AS n "
                + "ON DUPLICATE KEY UPDATE valor = n.valor, veces = prueba_restaurada.veces + 1",
                cancelacion, ("@id", Guid.Parse((string)fila!["id"]!)), ("@agregado", Guid.Parse((string)cuerpo["agregado"]!)), ("@valor", (int)fila["valor"]!));
        }

        if ((bool?)cuerpo["publicar"] == true)
        {
            _ = await eventos.PublicarAsync(new EventoNuevo(sobre.EmpresaId, sobre.SucursalId, "pruebar.pieza.restaurada", 1, "{}", sobre.Ocurrio), cancelacion);
        }

        if ((bool?)cuerpo["falla"] == true)
        {
            throw new InvalidOperationException("Server=servidor-ficticio;Password=clave-ficticia-912");
        }

        return ResultadoDeRestauracion.RestauradoConFolios(
            [.. (cuerpo["folios"]?.AsArray() ?? []).Select(f => new FolioRestaurado((string)f!["tipo"]!, (long)f["numero"]!))]);
    }
}

/// <summary>
/// IT-912 (SPEC-SYN-002 §8.9, DEC-304, DEC-308; R6): <c>AplicacionDeLaRecuperacion</c> y el comando <c>aplicar-recuperacion</c> con un restaurador de prueba.
/// Orden (época, secuencia), idempotencia, sin eco, folios con salto de 100, una transacción por sobre y un sobre en revisión que detiene solo su agregado.
/// Literales propios (L4); datos ficticios.
/// </summary>
public sealed class AplicacionDeLaRecuperacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Serie = "prueba.recuperacion";

    private static readonly Guid AgregadoA = Guid.Parse("00000000-0000-7912-8000-0000000000a1");
    private static readonly Guid AgregadoB = Guid.Parse("00000000-0000-7912-8000-0000000000b1");

    private sealed class Escenario : IAsyncDisposable
    {
        public required EscenarioCentral Central { get; init; }

        public required EscenarioDeSesion Sucursal { get; init; }

        public required string Archivo { get; init; }

        public async Task<ResultadoDeAplicacionDeRecuperacion> AplicarAsync()
        {
            await using var alcance = Sucursal.Servicios.CreateAsyncScope();
            return await alcance.ServiceProvider.GetRequiredService<AplicacionDeLaRecuperacion>().EjecutarAsync(CancellationToken.None);
        }

        public Task<long> NumeroAsync(string sql) => Sucursal.ConsultarEscalarAsync<long>(sql);

        public async ValueTask DisposeAsync()
        {
            Sucursal.Dispose();
            await Central.DisposeAsync();
            File.Delete(Archivo);
        }
    }

    /// <summary>Sucursal enlazada con un central de mentira, época vigente <paramref name="epoca"/>, la tabla de prueba y una serie de folios que empieza en 1.</summary>
    private static async Task<Escenario> CrearAsync(MySqlDesechable mysql, int epoca = 2)
    {
        var c = await EscenarioCentral.CrearAsync(mysql, RutaDeMigracionesDelProducto);
        var archivo = Path.Combine(Path.GetTempPath(), "it912-" + Guid.NewGuid().ToString("N") + ".key");
        var s = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioDeSesion.CrearAsync(
            mysql, RutaDeMigracionesDelProducto,
            new Dictionary<string, string?>
            {
                ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = archivo,
                ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
            },
            servicios: x =>
            {
                _ = x.AddScoped<IRestauradorDeEvento, RestauradorDePrueba>();
                _ = x.AddSingleton<IManejadorDelCentral>(new ManejadorDePrueba(c.Red));
            }));
        var codigo = await c.CodigoAsync(EscenarioDeSesion.SucursalId);
        await using (var alcance = s.Servicios.CreateAsyncScope())
        {
            var enlace = await alcance.ServiceProvider.GetRequiredService<EnlazarSucursal>().EjecutarAsync(EscenarioCentral.Url, codigo.Codigo, CancellationToken.None);
            Assert.True(enlace.EsCorrecto, enlace.Error?.Codigo);
        }

        await s.EjecutarAsync($"UPDATE syn_enlace SET epoca = {epoca}");
        await s.EjecutarAsync("CREATE TABLE prueba_restaurada (orden INT AUTO_INCREMENT PRIMARY KEY, id BINARY(16) NOT NULL UNIQUE, agregado BINARY(16) NOT NULL, valor INT NOT NULL, veces INT NOT NULL)");
        await SembrarSerieAsync(s, 1);
        return new Escenario { Central = c, Sucursal = s, Archivo = archivo };
    }

    private static Task SembrarSerieAsync(EscenarioDeSesion s, long siguiente) =>
        s.EjecutarAsync(
            "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, activa, creado_en, version) "
            + $"SELECT UUID_TO_BIN('00000000-0000-7912-8000-0000000000e1'), empresa_id, sucursal_id, '{Serie}', 'R-', {siguiente}, 6, 1, '2026-11-30 10:00:00.000', 1 FROM syn_enlace WHERE vigente = 1");

    private static Task SembrarAsync(Escenario e, int epoca, long secuencia, int n, object cuerpo, string tipo = RestauradorDePrueba.TipoDeEvento)
    {
        var id = Id(n);
        var json = JsonSerializer.Serialize(cuerpo);
        return e.Sucursal.EjecutarAsync(
            "INSERT INTO syn_bandeja_entrada (id, organizacion_id, empresa_id, sucursal_id, epoca, secuencia, tipo, version_tipo, cuerpo, resumen, ocurrio_en, recibido_en, estado) "
            + $"SELECT UUID_TO_BIN('{id}'), organizacion_id, empresa_id, sucursal_id, {epoca}, {secuencia}, '{tipo}', 1, CAST('{json}' AS JSON), UNHEX(SHA2('{id}', 256)), "
            + "'2026-11-30 11:00:00.000', '2026-11-30 11:05:00.000', 'recibido' FROM syn_enlace WHERE vigente = 1");
    }

    private static Guid Id(int n) => Guid.Parse("00000000-0000-7912-8000-" + n.ToString("x12", System.Globalization.CultureInfo.InvariantCulture));

    private static Dictionary<string, object?> Cuerpo(Guid agregado, int n, int valor = 10, Dictionary<string, object?>? extra = null) =>
        new()
        {
            ["agregado"] = agregado,
            ["filas"] = new[] { new { id = Id(1000 + n), valor } },
            ["padre"] = extra?.GetValueOrDefault("padre"),
            ["publicar"] = extra?.GetValueOrDefault("publicar"),
            ["falla"] = extra?.GetValueOrDefault("falla"),
            ["folios"] = extra?.GetValueOrDefault("folios") ?? Array.Empty<object>(),
        };

    private static Dictionary<string, object?> Con(string clave, object? valor) => new() { [clave] = valor };

    private static string Estado(int n) => $"SELECT estado FROM syn_bandeja_entrada WHERE id = UUID_TO_BIN('{Id(n)}')";

    [Fact(Timeout = 240_000)]
    public async Task IT912_1_se_aplica_en_orden_de_epoca_y_secuencia_y_el_hijo_no_va_antes_que_su_padre()
    {
        await using var e = await CrearAsync(MySql, epoca: 3);

        // El padre es (época 1, secuencia 5); el hijo, (época 2, secuencia 1): por secuencia sola el hijo iría primero y no encontraría a su padre.
        await SembrarAsync(e, 2, 1, 2, Cuerpo(AgregadoA, 2, 20, Con("padre", Id(1001))));
        await SembrarAsync(e, 1, 5, 1, Cuerpo(AgregadoA, 1, 10));
        await SembrarAsync(e, 1, 6, 3, Cuerpo(AgregadoB, 3, 30));

        var r = await e.AplicarAsync();

        Assert.Equal(FinDeAplicacionDeRecuperacion.Limpia, r.Fin);
        Assert.Equal(3, r.Aplicados);
        Assert.Empty(r.EnRevision);
        Assert.Equal(3, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'aplicado' AND aplicado_en IS NOT NULL"));
        Assert.Equal("1001,1003,1002", await e.Sucursal.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(valor DIV 10 + 1000 ORDER BY orden) FROM prueba_restaurada"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_2_aplicar_dos_veces_el_mismo_lote_no_cambia_nada()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20));

        var primera = await e.AplicarAsync();
        var filas = await e.Sucursal.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(BIN_TO_UUID(id), ':', valor, ':', veces ORDER BY orden) FROM prueba_restaurada");
        var segunda = await e.AplicarAsync();

        Assert.Equal(2, primera.Aplicados);
        Assert.Equal(FinDeAplicacionDeRecuperacion.Limpia, segunda.Fin);
        Assert.Equal(0, segunda.Aplicados);
        Assert.Equal(filas, await e.Sucursal.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(BIN_TO_UUID(id), ':', valor, ':', veces ORDER BY orden) FROM prueba_restaurada"));
        Assert.Equal(2, await e.NumeroAsync("SELECT CAST(SUM(veces) AS SIGNED) FROM prueba_restaurada"));
        Assert.Equal(1, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'recuperacion_aplicada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_3_lo_aplicado_no_sale_hacia_el_central()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("publicar", true)));

        var r = await e.AplicarAsync();

        // El restaurador pidió publicar un evento: con la bandeja de salida apagada no queda nada ni se consume una secuencia.
        Assert.Equal(1, r.Aplicados);
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_salida"));
        Assert.Equal(0, await e.NumeroAsync("SELECT CAST(COALESCE(SUM(ultima_secuencia), 0) AS SIGNED) FROM syn_bandeja_contador"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_4_la_serie_queda_en_el_maximo_mas_cien_no_retrocede_y_los_saltados_quedan_en_bitacora()
    {
        await using var e = await CrearAsync(MySql);
        object[] folios(long a, long b) => [new { tipo = Serie, numero = a }, new { tipo = Serie, numero = b }];
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("folios", folios(40, 17))));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20, Con("folios", folios(55, 3))));

        var r = await e.AplicarAsync();

        // Máximo recuperado 55; usado 155 (55 + 100); el siguiente a emitir es 156. Saltados: 56 a 155.
        Assert.Equal(156, await e.NumeroAsync($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{Serie}'"));
        Assert.Equal(100, r.FoliosSaltados);
        Assert.Equal(1, await e.NumeroAsync(
            "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'folios_saltados_restauracion' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.tipoDocumento')) = '{Serie}' AND JSON_EXTRACT(valores_nuevos, '$.desde') = 56 AND JSON_EXTRACT(valores_nuevos, '$.hasta') = 155 "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.motivo')) = 'no usados por restauración'"));

        // Otro sobre con un folio menor no retrocede la serie; repetir tampoco la mueve.
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoA, 3, 30, Con("folios", folios(10, 9))));
        _ = await e.AplicarAsync();
        _ = await e.AplicarAsync();
        Assert.Equal(156, await e.NumeroAsync($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{Serie}'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_5_un_sobre_fallido_no_deja_filas_ni_folios_a_medias_y_el_mensaje_no_filtra_nada()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, new Dictionary<string, object?> { ["falla"] = true, ["folios"] = new[] { new { tipo = Serie, numero = 70 } } }));

        var r = await e.AplicarAsync();

        // El restaurador escribió la fila y después lanzó: todo el sobre se revierte (filas y serie) y queda en revisión con un código, no con el texto de la excepción.
        Assert.Equal(FinDeAplicacionDeRecuperacion.ConRevision, r.Fin);
        Assert.Equal(0, r.Aplicados);
        Assert.Equal(new SobreEnRevision(Id(1), RestauradorDePrueba.TipoDeEvento, 1, 1, "error"), Assert.Single(r.EnRevision));
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
        Assert.Equal(1, await e.NumeroAsync($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{Serie}'"));
        Assert.Equal("enRevision", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(1)));
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'folios_saltados_restauracion'"));
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE valores_nuevos LIKE '%clave-ficticia-912%' OR valores_nuevos LIKE '%servidor-ficticio%'"));
        Assert.Equal(1, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'recuperacion_en_revision' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.motivo')) = 'error'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_6_un_sobre_en_revision_detiene_a_los_siguientes_de_su_agregado_pero_no_a_los_de_otros_y_se_reintenta()
    {
        await using var e = await CrearAsync(MySql);
        var faltante = Id(1999);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("padre", faltante)));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoA, 2, 20));
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoB, 3, 30));

        var r = await e.AplicarAsync();

        Assert.Equal(FinDeAplicacionDeRecuperacion.ConRevision, r.Fin);
        Assert.Equal(1, r.Aplicados);
        Assert.Equal(1, r.Detenidos);
        Assert.Equal(new SobreEnRevision(Id(1), RestauradorDePrueba.TipoDeEvento, 1, 1, "falta"), Assert.Single(r.EnRevision));
        Assert.Equal("enRevision", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(1)));
        Assert.Equal("recibido", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(2)));
        Assert.Equal("aplicado", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(3)));
        Assert.Equal(1, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));

        // Llega la referencia que faltaba: al repetir se reintenta el sobre en revisión y, en orden, el que esperaba detrás.
        await e.Sucursal.EjecutarAsync($"INSERT INTO prueba_restaurada (id, agregado, valor, veces) VALUES (UUID_TO_BIN('{faltante}'), UUID_TO_BIN('{AgregadoA}'), 5, 1)");
        var segunda = await e.AplicarAsync();
        Assert.Equal(FinDeAplicacionDeRecuperacion.Limpia, segunda.Fin);
        Assert.Equal(2, segunda.Aplicados);
        Assert.Equal(3, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'aplicado'"));
    }

    private static async Task<(int Salida, string Texto, string Errores)> CorrerAsync(Escenario e, bool conRestaurador, params string[] args)
    {
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(args, salida, errores, constructor =>
        {
            constructor.Environment.EnvironmentName = "Production";
            constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = e.Sucursal.Cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
                ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
                ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = e.Archivo,
            });
            if (conRestaurador)
            {
                _ = constructor.Services.AddScoped<IRestauradorDeEvento, RestauradorDePrueba>();
            }
        });
        return (codigo, salida.ToString(), errores.ToString());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_7_el_comando_sale_con_cero_si_aplico_todo_y_con_uno_sin_restaurador_sin_filtrar_cadenas_ni_pila()
    {
        await using var e = await CrearAsync(MySql);

        var nada = await CorrerAsync(e, true, "aplicar-recuperacion");
        Assert.True(nada.Salida == 0, nada.Errores + nada.Texto);
        Assert.Contains("0 sobres", nada.Texto, StringComparison.Ordinal);
        Assert.Equal(ComandosDelServidor.UsoIncorrecto, (await CorrerAsync(e, true, "aplicar-recuperacion", "--epoca", "3")).Salida);

        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20), "pruebar.sin.restaurador");

        // Sin restaurador para el segundo tipo: sale con 1, lo del primero queda aplicado y el mensaje solo trae cuentas, tipo y código.
        var sin = await CorrerAsync(e, true, "aplicar-recuperacion");
        Assert.Equal(ComandosDelServidor.Rechazado, sin.Salida);
        Assert.Contains("1 sobres aplicados, 1 en revisión", sin.Errores, StringComparison.Ordinal);
        Assert.Contains("pruebar.sin.restaurador", sin.Errores, StringComparison.Ordinal);
        Assert.Contains("sinRestaurador", sin.Errores, StringComparison.Ordinal);
        Assert.DoesNotContain(e.Sucursal.Cadena, sin.Errores + sin.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", sin.Errores + sin.Texto, StringComparison.Ordinal);
        Assert.Equal("aplicado", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(1)));
        Assert.Equal("enRevision", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(2)));

        // Un host sin restauradores tampoco aplica el primero y sale con 1 (sobre pendiente sin restaurador).
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoA, 3, 30));
        var ninguno = await CorrerAsync(e, false, "aplicar-recuperacion");
        Assert.Equal(ComandosDelServidor.Rechazado, ninguno.Salida);
        Assert.Contains("sinRestaurador", ninguno.Errores, StringComparison.Ordinal);
    }
}
