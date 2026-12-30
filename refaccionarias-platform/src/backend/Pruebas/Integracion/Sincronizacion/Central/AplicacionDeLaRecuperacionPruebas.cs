using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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
/// <c>falla</c> (lanza después de escribir), <c>bloqueos</c> (MySQL responde 1213 esas veces), <c>corte</c> (el proceso se interrumpe) y <c>folios</c>. Escribe a través de
/// <see cref="UnidadDePrueba"/>, que guarda lo pendiente como un contexto de datos: lo que un restaurador fallido dejó sin guardar lo escribiría el siguiente del mismo alcance.
/// </summary>
internal sealed class RestauradorDePrueba(IConexionOperacion operacion, IEventos eventos, UnidadDePrueba unidad, BloqueosDePrueba bloqueos) : IRestauradorDeEvento
{
    public const string TipoDeEvento = "pruebar.pieza.guardada";

    public IReadOnlyList<string> Tipos => [TipoDeEvento];

    public IReadOnlyList<int> Versiones => [1];

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        return [.. new[] { cuerpo["agregado"]! }.Concat((cuerpo["otros"]?.AsArray() ?? []).Select(a => a!)).Select(a => new ReferenciaDeEvento("pruebar.agregado", Guid.Parse((string)a!)))];
    }

    public async Task<ResultadoDeRestauracion> RestaurarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        bloqueos.Restaurados.Add(sobre.Id);
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        var sql = new ComandosSql(operacion);
        if ((string?)cuerpo["padre"] is { } padre
            && await sql.ContarAsync("SELECT COUNT(*) FROM prueba_restaurada WHERE id = @id", cancelacion, ("@id", Guid.Parse(padre))) == 0)
        {
            return ResultadoDeRestauracion.Falta(new ReferenciaDeEvento("pruebar.pieza", Guid.Parse(padre)));
        }

        unidad.Pendientes.AddRange(cuerpo["filas"]!.AsArray().Select(f => (Guid.Parse((string)f!["id"]!), Guid.Parse((string)cuerpo["agregado"]!), (int)f["valor"]!)));
        if ((bool?)cuerpo["fallaAntesDeGuardar"] == true)
        {
            throw new InvalidOperationException("falla ficticia antes de guardar");
        }

        foreach (var (id, agregado, valor) in unidad.Pendientes)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO prueba_restaurada (id, agregado, valor, veces) VALUES (@id, @agregado, @valor, 1) AS n "
                + "ON DUPLICATE KEY UPDATE valor = n.valor, veces = prueba_restaurada.veces + 1",
                cancelacion, ("@id", id), ("@agregado", agregado), ("@valor", valor));
        }

        unidad.Pendientes.Clear();
        if (bloqueos.Dados < ((int?)cuerpo["bloqueos"] ?? 0))
        {
            bloqueos.Dados++;

            // Como en un bloqueo mutuo de verdad: MySQL revierte la transacción entera, con sus puntos de retorno, y después responde 1213.
            _ = await sql.EjecutarAsync("ROLLBACK", cancelacion);
            _ = await sql.EjecutarAsync("SIGNAL SQLSTATE '40001' SET MYSQL_ERRNO = 1213, MESSAGE_TEXT = 'bloqueo ficticio 912'", cancelacion);
        }

        if ((bool?)cuerpo["corte"] == true)
        {
            throw new OperationCanceledException("corte ficticio");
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

/// <summary>Lo que un restaurador tiene por guardar; vive en el alcance, como un contexto de datos.</summary>
internal sealed class UnidadDePrueba
{
    public List<(Guid Id, Guid Agregado, int Valor)> Pendientes { get; } = [];
}

/// <summary>Cuántos bloqueos mutuos se han provocado y qué sobres se han pedido restaurar; vive fuera de los alcances para que un reintento lo recuerde.</summary>
internal sealed class BloqueosDePrueba
{
    public int Dados { get; set; }

    public List<Guid> Restaurados { get; } = [];
}

/// <summary>Una tarea de arranque que falla: el comando se corta antes de empezar la corrida.</summary>
internal sealed class ArranqueQueFalla : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("arranque ficticio 912");

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Conversor de la versión 3 que no entiende el cuerpo: así llega un sobre dañado.</summary>
internal sealed class ConversorQueFalla : IConversorDeEvento
{
    public string Tipo => RestauradorDePrueba.TipoDeEvento;

    public int DeVersion => 3;

    public string Convertir(string datos) => throw new FormatException("cuerpo ficticio dañado");
}

/// <summary>
/// IT-912 (SPEC-SYN-002 §8.9, DEC-304, DEC-308; R6): <c>AplicacionDeLaRecuperacion</c> y el comando <c>aplicar-recuperacion</c> con un restaurador de prueba.
/// Orden (época, secuencia), idempotencia, sin eco, folios con salto de 100, una transacción por operación y una operación detenida que detiene solo a las de su agregado.
/// Literales propios (L4); datos ficticios.
/// </summary>
public sealed class AplicacionDeLaRecuperacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    internal const string Serie = "prueba.recuperacion";

    internal static readonly Guid AgregadoA = Guid.Parse("00000000-0000-7912-8000-0000000000a1");
    internal static readonly Guid AgregadoB = Guid.Parse("00000000-0000-7912-8000-0000000000b1");
    internal static readonly Guid AgregadoC = Guid.Parse("00000000-0000-7912-8000-0000000000c1");
    internal static readonly Guid AgregadoD = Guid.Parse("00000000-0000-7912-8000-0000000000d1");

    internal sealed class Escenario : IAsyncDisposable
    {
        public required EscenarioCentral Central { get; init; }

        public required EscenarioDeSesion Sucursal { get; init; }

        public required string Archivo { get; init; }

        /// <summary>Aplica con la opción y, si falta la firma del salto, la da por la base (la firma real la prueba SaltosDeFoliosPruebas) y repite.</summary>
        public async Task<ResultadoDeAplicacionDeRecuperacion> AplicarAsync()
        {
            var resultado = await AplicarConOpcionAsync();
            if (resultado.Fin == FinDeAplicacionDeRecuperacion.FaltaConfirmarElSalto)
            {
                await FirmarPorLaBaseAsync();
                resultado = await AplicarConOpcionAsync();
            }

            return resultado;
        }

        public async Task FirmarPorLaBaseAsync()
        {
            var firmante = await Sucursal.CrearUsuarioAsync("firma-" + Guid.NewGuid().ToString("N")[..12]);
            await Sucursal.EjecutarAsync(
                $"UPDATE syn_salto_folios SET estado = 'firmado', autorizacion_id = UUID_TO_BIN(UUID()), solicitante_id = UUID_TO_BIN('{firmante.Id}'), "
                + "firmado_en = UTC_TIMESTAMP(3) WHERE estado = 'pendiente'");
        }

        public async Task<ResultadoDeAplicacionDeRecuperacion> AplicarConOpcionAsync()
        {
            await using var alcance = Sucursal.Servicios.CreateAsyncScope();
            return await alcance.ServiceProvider.GetRequiredService<AplicacionDeLaRecuperacion>()
                .EjecutarAsync(new ConfirmacionDeSalto("Operador Ficticio 912", "restauración de prueba 912"), CancellationToken.None);
        }

        public async Task<ResultadoDeAplicacionDeRecuperacion> AplicarSinConfirmarAsync()
        {
            await using var alcance = Sucursal.Servicios.CreateAsyncScope();
            return await alcance.ServiceProvider.GetRequiredService<AplicacionDeLaRecuperacion>().EjecutarAsync(null, CancellationToken.None);
        }

        /// <summary>Los rangos del asiento vigente de la serie: «desde-hasta» separados por comas.</summary>
        public async Task<string> SaltadosAsync()
        {
            var json = await Sucursal.ConsultarEscalarAsync<string>(
                "SELECT CAST(JSON_EXTRACT(valores_nuevos, '$.rangos') AS CHAR) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'folios_saltados_restauracion' "
                + $"AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.tipoDocumento')) = '{Serie}' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.motivo')) = 'no usados por restauración' "
                + "ORDER BY CAST(JSON_EXTRACT(valores_nuevos, '$.maximoRecuperado') AS SIGNED) DESC LIMIT 1");
            Assert.True(json is not null, "Falta el asiento de folios saltados de la serie.");
            return string.Join(',', JsonNode.Parse(json!)!.AsArray().Select(r => $"{(long)r!["desde"]!}-{(long)r["hasta"]!}"));
        }

        public Task<long> SiguienteAsync() => NumeroAsync($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{Serie}'");

        public Task<long> AsientosAsync() => NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'folios_saltados_restauracion'");

        public Task<long> NumeroAsync(string sql) => Sucursal.ConsultarEscalarAsync<long>(sql);

        public async ValueTask DisposeAsync()
        {
            Sucursal.Dispose();
            await Central.DisposeAsync();
            File.Delete(Archivo);
        }
    }

    /// <summary>Sucursal enlazada con un central de mentira, época vigente <paramref name="epoca"/>, la tabla de prueba y una serie de folios que empieza en 1.</summary>
    internal static async Task<Escenario> CrearAsync(MySqlDesechable mysql, int epoca = 2)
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
                AgregarDobles(x);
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

    private static void AgregarDobles(IServiceCollection servicios)
    {
        _ = servicios.AddScoped<IRestauradorDeEvento, RestauradorDePrueba>();
        _ = servicios.AddScoped<IConversorDeEvento, ConversorQueFalla>();
        _ = servicios.AddScoped<UnidadDePrueba>();
        _ = servicios.AddSingleton<BloqueosDePrueba>();
    }

    private static Task SembrarSerieAsync(EscenarioDeSesion s, long siguiente) =>
        s.EjecutarAsync(
            "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, activa, creado_en, version) "
            + $"SELECT UUID_TO_BIN('00000000-0000-7912-8000-0000000000e1'), empresa_id, sucursal_id, '{Serie}', 'R-', {siguiente}, 6, 1, '2026-11-30 10:00:00.000', 1 FROM syn_enlace WHERE vigente = 1");

    internal static Task SembrarAsync(Escenario e, int epoca, long secuencia, int n, object cuerpo, string tipo = RestauradorDePrueba.TipoDeEvento, int? operacion = null, int version = 1)
    {
        var id = Id(n);
        var json = JsonSerializer.Serialize(cuerpo);
        return e.Sucursal.EjecutarAsync(
            "INSERT INTO syn_bandeja_entrada (id, organizacion_id, empresa_id, sucursal_id, epoca, secuencia, tipo, version_tipo, operacion_id, cuerpo, resumen, ocurrio_en, recibido_en, estado) "
            + $"SELECT UUID_TO_BIN('{id}'), organizacion_id, empresa_id, sucursal_id, {epoca}, {secuencia}, '{tipo}', {version}, {(operacion is { } o ? $"UUID_TO_BIN('{Id(o)}')" : "NULL")}, CAST('{json}' AS JSON), UNHEX(SHA2('{id}', 256)), "
            + "'2026-11-30 11:00:00.000', '2026-11-30 11:05:00.000', 'recibido' FROM syn_enlace WHERE vigente = 1");
    }

    internal static Guid Id(int n) => Guid.Parse("00000000-0000-7912-8000-" + n.ToString("x12", System.Globalization.CultureInfo.InvariantCulture));

    internal static Dictionary<string, object?> Cuerpo(Guid agregado, int n, int valor = 10, Dictionary<string, object?>? extra = null) =>
        new()
        {
            ["agregado"] = agregado,
            ["filas"] = new[] { new { id = Id(1000 + n), valor } },
            ["padre"] = extra?.GetValueOrDefault("padre"),
            ["publicar"] = extra?.GetValueOrDefault("publicar"),
            ["falla"] = extra?.GetValueOrDefault("falla"),
            ["fallaAntesDeGuardar"] = extra?.GetValueOrDefault("fallaAntesDeGuardar"),
            ["bloqueos"] = extra?.GetValueOrDefault("bloqueos"),
            ["corte"] = extra?.GetValueOrDefault("corte"),
            ["otros"] = extra?.GetValueOrDefault("otros"),
            ["folios"] = extra?.GetValueOrDefault("folios") ?? Array.Empty<object>(),
        };

    internal static Dictionary<string, object?> Con(string clave, object? valor) => new() { [clave] = valor };

    internal static object[] Folios(params long[] numeros) => [.. numeros.Select(n => new { tipo = Serie, numero = n })];

    internal static Task CambiarCuerpoAsync(Escenario e, int n, object cuerpo) =>
        e.Sucursal.EjecutarAsync($"UPDATE syn_bandeja_entrada SET cuerpo = CAST('{JsonSerializer.Serialize(cuerpo)}' AS JSON) WHERE id = UUID_TO_BIN('{Id(n)}')");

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
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("folios", Folios(40, 17))));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20, Con("folios", Folios(55, 3))));

        var r = await e.AplicarAsync();

        // Máximo recuperado 55; usado 155 (55 + 100); el siguiente a emitir es 156. Saltados: 56 a 155.
        Assert.Equal(156, await e.NumeroAsync($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{Serie}'"));
        Assert.Equal(100, r.FoliosSaltados);
        Assert.Equal("56-155", await e.SaltadosAsync());
        Assert.Equal(2, await e.AsientosAsync());
        Assert.Equal(1, await e.NumeroAsync(
            "SELECT COUNT(*) FROM core_bitacora WHERE accion = 'folios_saltados_restauracion' AND JSON_EXTRACT(valores_nuevos, '$.maximoRecuperado') = 55 AND JSON_EXTRACT(valores_nuevos, '$.sustituyeAlAnterior') = TRUE"));

        // Otro sobre con un folio menor no retrocede la serie ni da por no usados los folios 17, 40 y 55: no hay asiento nuevo. Repetir tampoco cambia nada.
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoA, 3, 30, Con("folios", Folios(10, 9))));
        Assert.Equal(0, (await e.AplicarAsync()).FoliosSaltados);
        _ = await e.AplicarAsync();
        Assert.Equal(156, await e.NumeroAsync($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{Serie}'"));
        Assert.Equal(2, await e.AsientosAsync());
        Assert.Equal("56-155", await e.SaltadosAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_8_si_falla_un_sobre_de_la_operacion_no_queda_ninguno_y_al_repetir_entran_todos()
    {
        await using var e = await CrearAsync(MySql);

        // Una venta: tres sobres de la misma operación (90), con uno de otra operación en medio. El último falla.
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("folios", Folios(40))), operacion: 90);
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20), operacion: 91);
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoC, 3, 30), operacion: 90);
        await SembrarAsync(e, 1, 4, 4, Cuerpo(AgregadoD, 4, 40, Con("falla", true)), operacion: 90);

        // Comparte agregado solo con el segundo sobre de la operación detenida: también espera.
        await SembrarAsync(e, 1, 5, 5, Cuerpo(AgregadoC, 5, 50));

        var r = await e.AplicarAsync();

        Assert.Equal(FinDeAplicacionDeRecuperacion.ConRevision, r.Fin);
        Assert.Equal(1, r.Aplicados);
        Assert.Equal(1, r.Detenidos);
        Assert.Equal(["1:operacion", "3:operacion", "4:error"], r.EnRevision.Select(s => $"{s.Secuencia}:{s.Motivo}"));
        Assert.Equal(20, await e.NumeroAsync("SELECT CAST(SUM(valor) AS SIGNED) FROM prueba_restaurada"));
        Assert.Equal(1, await e.SiguienteAsync());
        Assert.Equal(0, await e.AsientosAsync());
        Assert.Equal(3, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'enRevision'"));
        Assert.Equal(1, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'recuperacion_en_revision' AND JSON_EXTRACT(valores_nuevos, '$.sobres') = 3"));

        await CambiarCuerpoAsync(e, 4, Cuerpo(AgregadoD, 4, 40));
        var segunda = await e.AplicarAsync();

        Assert.Equal(FinDeAplicacionDeRecuperacion.Limpia, segunda.Fin);
        Assert.Equal(4, segunda.Aplicados);
        Assert.Equal(5, await e.NumeroAsync("SELECT CAST(SUM(veces) AS SIGNED) FROM prueba_restaurada"));
        Assert.Equal("41-140", await e.SaltadosAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_9_los_folios_no_usados_no_incluyen_lo_vendido_ni_lo_que_aparece_despues()
    {
        await using var e = await CrearAsync(MySql);

        // Antes de aplicar, la sucursal ya vendió hasta el folio 59: 56 a 59 están usados.
        await e.Sucursal.EjecutarAsync($"UPDATE core_serie_folio SET siguiente = 60 WHERE tipo_documento = '{Serie}'");
        var faltante = Id(1999);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, new Dictionary<string, object?> { ["padre"] = faltante, ["folios"] = Folios(30) }));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20, Con("folios", Folios(55))));
        Assert.Equal(96, (await e.AplicarAsync()).FoliosSaltados);
        Assert.Equal("60-155", await e.SaltadosAsync());

        // Se venden 156 a 159 y después se resuelve la revisión del folio 30: no cambia nada.
        await e.Sucursal.EjecutarAsync($"UPDATE core_serie_folio SET siguiente = 160 WHERE tipo_documento = '{Serie}'");
        await e.Sucursal.EjecutarAsync($"INSERT INTO prueba_restaurada (id, agregado, valor, veces) VALUES (UUID_TO_BIN('{faltante}'), UUID_TO_BIN('{AgregadoA}'), 5, 1)");
        Assert.Equal(1, (await e.AplicarAsync()).Aplicados);
        Assert.Equal("60-155", await e.SaltadosAsync());
        Assert.Equal(160, await e.SiguienteAsync());

        // Aparece el folio 70, que se creía sin usar: sale de la lista, y lo vendido (156 a 159) tampoco entra.
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoC, 3, 30, Con("folios", Folios(70))));
        Assert.Equal(96, (await e.AplicarAsync()).FoliosSaltados);
        Assert.Equal("71-155,160-170", await e.SaltadosAsync());
        Assert.Equal(171, await e.SiguienteAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_10_si_el_proceso_se_corta_no_queda_nada_aplicado_y_al_repetir_termina()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("folios", Folios(40))));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20, Con("corte", true)));

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(e.AplicarAsync);

        Assert.Equal(1, await e.SiguienteAsync());
        Assert.Equal(0, await e.AsientosAsync());
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
        Assert.Equal(2, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'recibido'"));

        // Al repetir entra todo.
        await CambiarCuerpoAsync(e, 2, Cuerpo(AgregadoB, 2, 20, Con("folios", Folios(55))));
        Assert.Equal(FinDeAplicacionDeRecuperacion.Limpia, (await e.AplicarAsync()).Fin);
        Assert.Equal("56-155", await e.SaltadosAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_11_lo_detenido_detiene_a_su_vez_lo_suyo_y_una_version_sin_conversor_tambien()
    {
        await using var e = await CrearAsync(MySql);

        // 1 espera a su padre (A); 2 toca A y B y queda detrás; 3 solo toca B, pero 2 no se aplicó: también espera.
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("padre", Id(1999))));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoA, 2, 20, Con("otros", new[] { AgregadoB })));
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoB, 3, 30));

        // 4 viene en una versión sin conversor (C) y detiene a 5; 6 es de otro agregado.
        await SembrarAsync(e, 1, 4, 4, Cuerpo(AgregadoC, 4, 40), version: 2);
        await SembrarAsync(e, 1, 5, 5, Cuerpo(AgregadoC, 5, 50));
        await SembrarAsync(e, 1, 6, 6, Cuerpo(AgregadoD, 6, 60));

        var r = await e.AplicarAsync();

        Assert.Equal(["1:falta", "4:version"], r.EnRevision.Select(s => $"{s.Secuencia}:{s.Motivo}"));
        Assert.Equal(3, r.Detenidos);
        Assert.Equal(1, r.Aplicados);
        Assert.Equal(60, await e.NumeroAsync("SELECT CAST(SUM(valor) AS SIGNED) FROM prueba_restaurada"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_12_un_sobre_danado_queda_en_revision_y_no_aborta_la_corrida()
    {
        await using var e = await CrearAsync(MySql);

        // Sin agregado (fallan las claves) y con un cuerpo que su conversor no entiende.
        await SembrarAsync(e, 1, 1, 1, new { roto = true });
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoA, 2, 20), version: 3);
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoB, 3, 30));

        var r = await e.AplicarAsync();

        Assert.Equal(FinDeAplicacionDeRecuperacion.ConRevision, r.Fin);
        Assert.Equal(["1:error", "2:error"], r.EnRevision.Select(s => $"{s.Secuencia}:{s.Motivo}"));
        Assert.Equal(1, r.Aplicados);
        Assert.Equal("aplicado", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(3)));
        Assert.Equal(1, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'recuperacion_en_revision' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.detalle')) = 'FormatException'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_13_un_bloqueo_mutuo_repite_la_operacion_completa_y_si_no_cede_el_comando_sale_con_uno_sin_pila()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("bloqueos", 2)));

        var r = await e.AplicarAsync();

        Assert.Equal(FinDeAplicacionDeRecuperacion.Limpia, r.Fin);
        Assert.Equal(1, await e.NumeroAsync("SELECT CAST(SUM(veces) AS SIGNED) FROM prueba_restaurada"));

        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20, Con("bloqueos", 99)));
        var agotado = await CorrerAsync(e, true, "aplicar-recuperacion");

        Assert.Equal(ComandosDelServidor.Rechazado, agotado.Salida);
        Assert.Contains("se interrumpió (MySqlException)", agotado.Errores, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", agotado.Errores + agotado.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("bloqueo ficticio 912", agotado.Errores + agotado.Texto, StringComparison.Ordinal);
        Assert.Equal("recibido", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(2)));
        Assert.Equal(1, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_14_lo_que_un_restaurador_fallido_dejo_por_guardar_no_se_escribe_con_la_operacion_siguiente()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("fallaAntesDeGuardar", true)));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20));

        var r = await e.AplicarAsync();

        Assert.Equal(1, r.Aplicados);
        Assert.Equal(20, await e.NumeroAsync("SELECT CAST(SUM(valor) AS SIGNED) FROM prueba_restaurada"));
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

    [Fact(Timeout = 240_000)]
    public async Task IT912_15_lo_fiscal_el_nucleo_y_los_informativos_se_avisan_sin_contar_como_error_y_un_tipo_desconocido_si()
    {
        await using var e = await CrearAsync(MySql);

        // Una venta con su comprobante en la misma operación: la venta entra y el comprobante solo se avisa.
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10), operacion: 90);
        await SembrarAsync(e, 1, 2, 2, new { x = 1 }, "fis.prueba.registrado", operacion: 90);
        await SembrarAsync(e, 1, 3, 3, new { x = 1 }, "fis.prueba.registrado");
        await SembrarAsync(e, 1, 4, 4, new { x = 1 }, "core.sesion.registrada");
        await SembrarAsync(e, 1, 5, 5, new { x = 1 }, "aut.aplicacion.registrada");
        await SembrarAsync(e, 1, 6, 6, new { x = 1 }, "rep.exportacion.solicitada");
        await SembrarAsync(e, 1, 7, 7, new { x = 1 }, "syn.pc.actualizada");
        await SembrarAsync(e, 1, 8, 8, new { x = 1 }, "syn.pc.rechazada");

        var bien = await CorrerAsync(e, true, "aplicar-recuperacion");

        Assert.True(bien.Salida == 0, bien.Errores + bien.Texto);
        Assert.Contains("Recuperación aplicada: 1 sobres", bien.Texto, StringComparison.Ordinal);
        Assert.Contains("AVISO: no restaurados a propósito: 2 sobres fis.prueba.registrado (lo fiscal está fuera de la restauración, DEC-310)", bien.Texto, StringComparison.Ordinal);
        Assert.Contains("1 sobres core.sesion.registrada", bien.Texto, StringComparison.Ordinal);
        Assert.Contains("1 sobres aut.aplicacion.registrada (evento informativo, DEC-299)", bien.Texto, StringComparison.Ordinal);
        Assert.Contains("1 sobres rep.exportacion.solicitada", bien.Texto, StringComparison.Ordinal);
        Assert.Contains("AVISO: no restaurados a propósito: 1 sobres syn.pc.actualizada (registro de PCs de la sucursal)", bien.Texto, StringComparison.Ordinal);
        Assert.Contains("1 sobres syn.pc.rechazada (registro de PCs de la sucursal)", bien.Texto, StringComparison.Ordinal);

        // No se pierden: siguen guardados para cuando haya restaurador.
        Assert.Equal(7, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'recibido'"));
        Assert.Equal(1, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'recuperacion_aplicada' AND JSON_EXTRACT(valores_nuevos, '$.noRestauradosAProposito') = 7"));

        // Un tipo que no está en las listas literales (ni de DEC-299 ni de PCs) es un tipo desconocido: revisión y salida 1.
        await SembrarAsync(e, 1, 9, 9, new { x = 1 }, "aut.prueba.desconocida");
        await SembrarAsync(e, 1, 10, 10, new { x = 1 }, "syn.pc.desconocida");
        var mal = await CorrerAsync(e, true, "aplicar-recuperacion");
        Assert.Equal(ComandosDelServidor.Rechazado, mal.Salida);
        Assert.Contains("aut.prueba.desconocida (época 1, secuencia 9): sinRestaurador", mal.Errores, StringComparison.Ordinal);
        Assert.Contains("syn.pc.desconocida (época 1, secuencia 10): sinRestaurador", mal.Errores, StringComparison.Ordinal);
        Assert.DoesNotContain("fis.", mal.Errores, StringComparison.Ordinal);
    }

    internal static Task<(int Salida, string Texto, string Errores)> CorrerAsync(Escenario e, bool conRestaurador, params string[] args) =>
        CorrerConAsync(e, conRestaurador ? AgregarDobles : _ => { }, args);

    private static async Task<(int Salida, string Texto, string Errores)> CorrerConAsync(Escenario e, Action<IServiceCollection> servicios, params string[] args)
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
            servicios(constructor.Services);
        });
        return (codigo, salida.ToString(), errores.ToString());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_16_si_falla_el_asiento_de_folios_saltados_no_quedan_ni_la_serie_ni_las_filas_ni_el_sobre()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("folios", Folios(40))));

        // La base rechaza solo el asiento de los folios saltados; todo lo demás de la operación se escribe.
        await e.Sucursal.EjecutarAsync("ALTER TABLE core_bitacora ADD CONSTRAINT ck_prueba_912 CHECK (accion <> 'folios_saltados_restauracion')");
        _ = await Assert.ThrowsAnyAsync<DbException>(e.AplicarAsync);

        Assert.Equal(1, await e.SiguienteAsync());
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
        Assert.Equal("recibido", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(1)));
        Assert.Equal(0, await e.AsientosAsync());

        await e.Sucursal.EjecutarAsync("ALTER TABLE core_bitacora DROP CHECK ck_prueba_912");
        Assert.Equal(1, (await e.AplicarAsync()).Aplicados);
        Assert.Equal(141, await e.SiguienteAsync());
        Assert.Equal("41-140", await e.SaltadosAsync());
    }

    internal static readonly string[] ConConfirmacion =
        ["aplicar-recuperacion", "--confirmar-salto-de-folios", "--operador", "Operador Ficticio 912", "--motivo", "disco ficticio dañado 912"];

    private const string FaltaLaFirma = "Falta la firma del salto de folios: Administración → Saltos de folios";

    [Fact(Timeout = 240_000)]
    public async Task IT912_17_sin_la_opcion_de_confirmar_el_salto_no_se_aplica_nada_y_el_mensaje_dice_que_falta()
    {
        await using var e = await CrearAsync(MySql);

        // La primera operación no usa folios: aun así no entra, porque la segunda obligaría a saltarlos.
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20, Con("folios", Folios(55, 40))));

        var r = await CorrerAsync(e, true, "aplicar-recuperacion");

        Assert.True(r.Salida == ComandosDelServidor.NecesitaConfirmacion, r.Salida + " " + r.Errores + r.Texto);
        Assert.Contains($"{Serie} del 56 al 155", r.Errores, StringComparison.Ordinal);
        Assert.Contains("No se aplicó nada", r.Errores, StringComparison.Ordinal);
        Assert.Contains("--confirmar-salto-de-folios --operador <nombre> --motivo <texto>", r.Errores, StringComparison.Ordinal);
        Assert.Contains(FaltaLaFirma, r.Errores, StringComparison.Ordinal);
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
        Assert.Equal(1, await e.SiguienteAsync());
        Assert.Equal(2, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'recibido'"));
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion IN ('folios_saltados_restauracion', 'recuperacion_aplicada', 'recuperacion_en_revision')"));

        // Basta con que falte un folio por saltar: con la serie en 155 todavía se saltaría el 155.
        await e.Sucursal.EjecutarAsync($"UPDATE core_serie_folio SET siguiente = 155 WHERE tipo_documento = '{Serie}'");
        var uno = await CorrerAsync(e, true, "aplicar-recuperacion");
        Assert.True(uno.Salida == ComandosDelServidor.NecesitaConfirmacion, uno.Salida + " " + uno.Errores + uno.Texto);
        Assert.Contains($"{Serie} del 155 al 155", uno.Errores, StringComparison.Ordinal);
        Assert.Contains("No se aplicó nada", uno.Errores, StringComparison.Ordinal);
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_18_si_no_hay_que_saltar_folios_no_se_pide_la_confirmacion()
    {
        await using var e = await CrearAsync(MySql);

        // La serie ya va en 141 (40 + 101): el folio 40 no obliga a saltar nada.
        await e.Sucursal.EjecutarAsync($"UPDATE core_serie_folio SET siguiente = 141 WHERE tipo_documento = '{Serie}'");
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("folios", Folios(40))));

        // Lo que no va a entrar tampoco cuenta: la 2 escribe y falla, la 3 esperaba la fila de la 2 y la 4 queda detrás de la 2.
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20, Con("falla", true)));
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoC, 3, 30, new Dictionary<string, object?> { ["padre"] = Id(1002), ["folios"] = Folios(900) }));
        await SembrarAsync(e, 1, 4, 4, Cuerpo(AgregadoB, 4, 40, Con("folios", Folios(800))));

        var r = await CorrerAsync(e, true, "aplicar-recuperacion");

        Assert.True(r.Salida == ComandosDelServidor.Rechazado, r.Salida + " " + r.Errores + r.Texto);
        Assert.Contains("1 sobres aplicados, 2 en revisión, 1 detenidos", r.Errores, StringComparison.Ordinal);
        Assert.Equal(10, await e.NumeroAsync("SELECT CAST(SUM(valor) AS SIGNED) FROM prueba_restaurada"));
        Assert.Equal(141, await e.SiguienteAsync());
        Assert.Equal(0, await e.AsientosAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_19_confirmar_el_salto_exige_operador_y_motivo_y_quedan_en_bitacora_con_los_folios_y_la_hora()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("folios", Folios(40))));

        string[][] malos =
        [
            ["aplicar-recuperacion", "--confirmar-salto-de-folios", "--motivo", "m"],
            ["aplicar-recuperacion", "--confirmar-salto-de-folios", "--operador", "o"],
            ["aplicar-recuperacion", "--confirmar-salto-de-folios", "--operador", "o", "--motivo", "   "],
            ["aplicar-recuperacion", "--confirmar-salto-de-folios=no", "--operador", "o", "--motivo", "m"],
            ["aplicar-recuperacion", "--operador", "o", "--motivo", "m"],
            ["aplicar-recuperacion", "--confirmar-salto-de-folios", "--operador", new string('o', 101), "--motivo", "m"],
            ["aplicar-recuperacion", "--confirmar-salto-de-folios", "--operador", "o", "--motivo", new string('m', 501)],
        ];
        foreach (var args in malos)
        {
            var mal = await CorrerAsync(e, true, args);
            Assert.True(mal.Salida == ComandosDelServidor.UsoIncorrecto, string.Join(' ', args) + ": " + mal.Salida + " " + mal.Errores);
        }

        Assert.Contains("--operador admite hasta 100 caracteres y trae 101.", (await CorrerAsync(e, true, malos[5])).Errores, StringComparison.Ordinal);
        Assert.Contains("--motivo admite hasta 500 caracteres y trae 501.", (await CorrerAsync(e, true, malos[6])).Errores, StringComparison.Ordinal);
        Assert.Equal("recibido", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(1)));
        Assert.Equal(1, await e.SiguienteAsync());

        Assert.Equal(ComandosDelServidor.NecesitaConfirmacion, (await CorrerAsync(e, true, ConConfirmacion)).Salida);
        await e.FirmarPorLaBaseAsync();
        var bien = await CorrerAsync(e, true, ConConfirmacion);

        Assert.True(bien.Salida == 0, bien.Errores + bien.Texto);
        Assert.Equal(141, await e.SiguienteAsync());
        Assert.Equal(1, await e.NumeroAsync(
            "SELECT COUNT(*) FROM core_bitacora WHERE accion = 'folios_saltados_restauracion' "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.operador')) = 'Operador Ficticio 912' "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.motivoDelOperador')) = 'disco ficticio dañado 912' "
            + "AND JSON_EXTRACT(valores_nuevos, '$.saltoDesde') = 41 AND JSON_EXTRACT(valores_nuevos, '$.saltoHasta') = 140 "
            + "AND creado_en BETWEEN UTC_TIMESTAMP() - INTERVAL 10 MINUTE AND UTC_TIMESTAMP() + INTERVAL 10 MINUTE"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_20_lo_que_dejo_en_memoria_una_operacion_rechazada_no_esconde_el_salto_y_sin_la_opcion_no_queda_nada()
    {
        await using var e = await CrearAsync(MySql);

        // La base rechaza la fila de la 1, que se queda por guardar en la memoria de su alcance; la 2 está sana y la 3 obliga a saltar folios.
        await e.Sucursal.EjecutarAsync("ALTER TABLE prueba_restaurada ADD CONSTRAINT ck_valor_912 CHECK (valor <> 666)");
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 666));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20));
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoC, 3, 30, Con("folios", Folios(40))));

        var r = await CorrerAsync(e, true, "aplicar-recuperacion");

        Assert.True(r.Salida == ComandosDelServidor.NecesitaConfirmacion, r.Salida + " " + r.Errores + r.Texto);
        Assert.Contains($"{Serie} del 41 al 140", r.Errores, StringComparison.Ordinal);
        Assert.Contains("No se aplicó nada", r.Errores, StringComparison.Ordinal);
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
        Assert.Equal(1, await e.SiguienteAsync());

        // Tampoco quedan la revisión de la 1 ni su bitácora.
        Assert.Equal(3, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'recibido'"));
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion IN ('folios_saltados_restauracion', 'recuperacion_aplicada', 'recuperacion_en_revision')"));

        // Con la firma y la confirmación entra lo mismo que se miró: la 2 y la 3.
        await e.FirmarPorLaBaseAsync();
        var bien = await CorrerAsync(e, true, ConConfirmacion);
        Assert.Contains("2 sobres aplicados, 1 en revisión, 0 detenidos", bien.Errores, StringComparison.Ordinal);
        Assert.Equal(141, await e.SiguienteAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_21_lo_que_dejo_en_memoria_una_operacion_rechazada_no_inventa_un_salto_ni_pide_confirmarlo()
    {
        await using var e = await CrearAsync(MySql);

        // La 1 falla con su fila por guardar. Si la 2 la escribiera, la 3 encontraría a su padre y pediría saltar folios; en realidad le falta.
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10, Con("fallaAntesDeGuardar", true)));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20));
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoC, 3, 30, new Dictionary<string, object?> { ["padre"] = Id(1001), ["folios"] = Folios(40) }));

        // Lo mismo con una serie que no existe: la 4 se revierte y la 5, que espera su fila, no salta nada.
        await SembrarAsync(e, 1, 4, 4, Cuerpo(AgregadoD, 4, 40, Con("folios", new[] { new { tipo = "prueba.sin.serie", numero = 7 } })));
        await SembrarAsync(e, 1, 5, 5, Cuerpo(Id(905), 5, 50, new Dictionary<string, object?> { ["padre"] = Id(1004), ["folios"] = Folios(60) }));

        var r = await CorrerAsync(e, true, "aplicar-recuperacion");

        Assert.True(r.Salida == ComandosDelServidor.Rechazado, r.Salida + " " + r.Errores + r.Texto);
        Assert.Contains("1 sobres aplicados, 4 en revisión, 0 detenidos", r.Errores, StringComparison.Ordinal);
        Assert.Contains("secuencia 4): serie", r.Errores, StringComparison.Ordinal);
        Assert.Equal(20, await e.NumeroAsync("SELECT CAST(SUM(valor) AS SIGNED) FROM prueba_restaurada"));
        Assert.Equal("aplicado", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(2)));
        Assert.Equal("enRevision", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(3)));
        Assert.Equal(4, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'recuperacion_en_revision'"));
        Assert.Equal(1, await e.SiguienteAsync());
        Assert.Equal(0, await e.AsientosAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_22_al_interrumpirse_el_mensaje_dice_lo_que_de_verdad_quedo_en_cada_modo()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20, Con("bloqueos", 99)));

        // Sin la opción, la primera operación ya se había restaurado y se revierte con toda la corrida.
        var sin = await CorrerAsync(e, true, "aplicar-recuperacion");

        Assert.Equal(ComandosDelServidor.Rechazado, sin.Salida);
        Assert.Contains("se interrumpió (MySqlException)", sin.Errores, StringComparison.Ordinal);
        Assert.Contains("no quedó nada aplicado", sin.Errores, StringComparison.Ordinal);
        Assert.DoesNotContain("Lo ya aplicado se queda", sin.Errores, StringComparison.Ordinal);
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
        Assert.Equal(2, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'recibido'"));

        // Con la opción también es una sola transacción: tampoco queda nada.
        var con = await CorrerAsync(e, true, ConConfirmacion);

        Assert.Equal(ComandosDelServidor.Rechazado, con.Salida);
        Assert.Contains("no quedó nada aplicado", con.Errores, StringComparison.Ordinal);
        Assert.DoesNotContain("Lo ya aplicado se queda", con.Errores, StringComparison.Ordinal);
        Assert.Equal(0, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
        Assert.Equal("recibido", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(1)));
        Assert.Equal("recibido", await e.Sucursal.ConsultarEscalarAsync<string>(Estado(2)));

        // Si falla al arrancar, ni siquiera empezó.
        var arranque = await CorrerConAsync(e, x => x.AddSingleton<IHostedService, ArranqueQueFalla>(), ConConfirmacion);

        Assert.Equal(ComandosDelServidor.Rechazado, arranque.Salida);
        Assert.Contains("se interrumpió (InvalidOperationException). Esta corrida no llegó a aplicar nada", arranque.Errores, StringComparison.Ordinal);
        Assert.DoesNotContain("arranque ficticio 912", arranque.Errores + arranque.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT912_23_sin_la_opcion_un_bloqueo_mutuo_repite_toda_la_corrida_y_cada_fila_entra_una_sola_vez()
    {
        await using var e = await CrearAsync(MySql);
        await SembrarAsync(e, 1, 1, 1, Cuerpo(AgregadoA, 1, 10));
        await SembrarAsync(e, 1, 2, 2, Cuerpo(AgregadoB, 2, 20, Con("bloqueos", 1)));
        await SembrarAsync(e, 1, 3, 3, Cuerpo(AgregadoC, 3, 30));

        ResultadoDeAplicacionDeRecuperacion? r = null;
        var falla = await Record.ExceptionAsync(async () => r = await e.AplicarSinConfirmarAsync());

        Assert.Null(falla);
        Assert.Equal(FinDeAplicacionDeRecuperacion.Limpia, r!.Fin);
        Assert.Equal(3, r.Aplicados);

        // El bloqueo revirtió también a la primera, que se vuelve a restaurar: no basta con repetir la que chocó.
        Assert.Equal([Id(1), Id(2), Id(1), Id(2), Id(3)], e.Sucursal.Servicios.GetRequiredService<BloqueosDePrueba>().Restaurados);
        Assert.Equal(3, await e.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada WHERE veces = 1"));
        Assert.Equal(60, await e.NumeroAsync("SELECT CAST(SUM(valor) AS SIGNED) FROM prueba_restaurada"));
        Assert.Equal(3, await e.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado = 'aplicado'"));
        Assert.Equal(1, await e.NumeroAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'recuperacion_aplicada'"));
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
