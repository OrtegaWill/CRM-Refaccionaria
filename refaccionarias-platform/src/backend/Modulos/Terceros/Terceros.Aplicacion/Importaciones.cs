using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>Una carga de terceros (SPEC-TER-001 §14.2). En la lista no viajan <c>errores</c> ni <c>advertencias</c>.</summary>
public sealed record ImportacionDeTercerosDto(
    Guid Id,
    string Estado,
    string NombreArchivo,
    bool Simular,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Huella,
    int TotalFilas,
    int FilasCorrectas,
    int FilasConError,
    int FilasConAdvertencia,
    int TercerosCreados,
    int TercerosActualizados,
    int FilasSinCambio,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ErrorDeFila>? Errores,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ErrorDeFila>? Advertencias,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TotalErrores,
    int Avance,
    PersonaDto CreadoPor,
    DateTimeOffset CreadoEn,
    DateTimeOffset? AplicadaEn);

/// <summary>Los valores de la importación que salen de la configuración del servidor (§14.9).</summary>
public sealed record OpcionesDeImportacionDeTerceros(int FilasInmediatas = 5000, int MinutosMaximosInmediata = 30);

internal sealed record Conteos(int Correctas, int ConError, int ConAdvertencia, int Creados, int Actualizados, int SinCambio)
{
    public static Conteos De(int total, PlanDeImportacion plan)
    {
        var conError = plan.Errores.Select(e => e.Fila).Distinct().Count();
        var advertidas = plan.Advertencias.Select(e => e.Fila).Distinct().Count();
        // Con un error no se escribe nada: los totales de terceros solo valen para un archivo correcto.
        return conError > 0
            ? new Conteos(total - conError, conError, advertidas, 0, 0, 0)
            : new Conteos(total, 0, advertidas, plan.Creados, plan.Actualizados, plan.SinCambio);
    }
}

/// <summary>
/// Importación de clientes y proveedores (SPEC-TER-001 §14; DEC-207): simulación obligatoria, todo o nada en una sola transacción y, con más de
/// <see cref="OpcionesDeImportacionDeTerceros.FilasInmediatas"/> filas, aplicación en segundo plano.
/// </summary>
public sealed class ImportarTerceros(
    IConexionOperacion operacion,
    ComandosSql sql,
    FabricaDeOperaciones fabrica,
    PlanificadorDeImportacion planificador,
    AplicadorDeImportacion aplicador,
    IPermisos permisos,
    IUsuarios usuarios,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    OpcionesDeImportacionDeTerceros opciones)
{
    public const int ErroresEnLaRespuesta = 100;
    public const int IntentosMaximos = 3;
    private const int ErroresGuardados = 10_000;
    private const string Revertida = "No se aplicó: la operación se revirtió.";
    private const string RevertidaPorBloqueo = "La base estaba ocupada y revirtió la carga: no se aplicó nada y se puede volver a enviar.";

    private static readonly ConcurrentDictionary<Guid, byte> EnCurso = new();

    public async Task<Resultado<ImportacionDeTercerosDto>> EjecutarAsync(
        SesionActual sesion, string? nombreArchivo, byte[]? contenido, bool simular, string? huella, Guid? idSolicitado, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        // Los permisos se comprueban al recibir el archivo (§14.3); sin alguno no se registra la carga.
        if (!await permisos.TieneAsync(PermisosDeTerceros.TerceroCrear, cancelacion) || !await permisos.TieneAsync(PermisosDeTerceros.TerceroEditar, cancelacion))
        {
            return Resultado.Fallo<ImportacionDeTercerosDto>(ErroresTerceros.PermisoDenegado());
        }

        var preparado = LectorDePlantillaDeTerceros.Preparar(nombreArchivo, contenido);
        if (!preparado.EsCorrecto)
        {
            return Resultado.Fallo<ImportacionDeTercerosDto>(preparado.Error!);
        }

        var (nombre, filas) = preparado.Valor;
        if (filas.Any(f => LectorDePlantillaDeTerceros.ColumnasDeCondiciones.Any(c => f[c] is not null))
            && !await permisos.TieneAsync(PermisosDeTerceros.TerceroCondiciones, cancelacion))
        {
            return Resultado.Fallo<ImportacionDeTercerosDto>(ErroresTerceros.PermisoDenegado());
        }

        var huellaDelArchivo = LectorDePlantillaDeTerceros.Huella(contenido!);
        return await operacion.EjecutarAsync(
            async ct =>
            {
                if (!simular)
                {
                    if (string.IsNullOrWhiteSpace(huella))
                    {
                        return Resultado.Fallo<ImportacionDeTercerosDto>(ErroresTerceros.ImportacionSimulacionRequerida());
                    }

                    if (!string.Equals(huella, huellaDelArchivo, StringComparison.OrdinalIgnoreCase))
                    {
                        return Resultado.Fallo<ImportacionDeTercerosDto>(ErroresTerceros.ImportacionSimulacionObsoleta());
                    }

                    if (await sql.ContarAsync(
                        "SELECT COUNT(*) FROM ter_importacion WHERE empresa_id = @e AND huella = @h AND simular = 1", ct, ("@e", sesion.EmpresaId), ("@h", huellaDelArchivo)) == 0)
                    {
                        return Resultado.Fallo<ImportacionDeTercerosDto>(ErroresTerceros.ImportacionSimulacionRequerida());
                    }
                }

                var enCola = !simular && filas.Count > opciones.FilasInmediatas;
                var plan = await planificador.PlanificarAsync(sesion.EmpresaId, sesion.SucursalId, filas, !simular && !enCola, ct);
                var conteos = Conteos.De(filas.Count, plan);
                // Quien aplica puede elegir el identificador para consultar el avance mientras la petición sigue abierta.
                var id = !simular && idSolicitado is { } elegido && elegido != Guid.Empty ? elegido : identificadores.Nuevo();
                if (simular)
                {
                    return Resultado.Correcto(await GuardarAsync(sql, sesion, id, nombre, "simulada", true, huellaDelArchivo, filas.Count, conteos, plan, null, null, ct));
                }

                if (plan.Errores.Count > 0)
                {
                    // La carga real con errores no aplica nada; su registro se guarda aparte para que se pueda consultar.
                    return await EnOtraOperacionAsync(sesion, async (propio, c) => await GuardarAsync(propio, sesion, id, nombre, "fallida", false, huellaDelArchivo, filas.Count, conteos, plan, null, null, c), ct)
                        ? Resultado.Fallo<ImportacionDeTercerosDto>(ConErrores(id, plan.Errores))
                        : Resultado.Fallo<ImportacionDeTercerosDto>(IdRepetido());
                }

                if (enCola)
                {
                    try
                    {
                        // Los totales de terceros se escriben al aplicar.
                        return Resultado.Correcto(await GuardarAsync(
                            sql, sesion, id, nombre, "procesando", false, huellaDelArchivo, filas.Count, conteos with { Creados = 0, Actualizados = 0, SinCambio = 0 }, plan, contenido, null, ct));
                    }
                    catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                    {
                        return Resultado.Fallo<ImportacionDeTercerosDto>(IdRepetido());
                    }
                }

                // En la misma petición, pero el avance se ve desde otra: el registro se confirma antes de empezar, como «procesando» y sin contenido.
                var vacio = new PlanDeImportacion([], [], []);
                if (!await EnOtraOperacionAsync(
                    sesion,
                    async (propio, c) =>
                    {
                        if (!await ReabrirAsync(propio, sesion, id, nombre, huellaDelArchivo, c))
                        {
                            _ = await GuardarAsync(propio, sesion, id, nombre, "procesando", false, huellaDelArchivo, filas.Count, new Conteos(filas.Count, 0, 0, 0, 0, 0), vacio, null, null, c);
                        }
                    },
                    ct))
                {
                    return Resultado.Fallo<ImportacionDeTercerosDto>(IdRepetido());
                }

                var concluida = false;
                var bloqueada = false;
                ErrorDeFila? choque = null;
                _ = EnCurso.TryAdd(id, 0);
                try
                {
                    choque = await aplicador.AplicarAsync(sesion, nombre, plan, a => PublicarAvanceAsync(id, a, ct), ct);
                    if (choque is not null)
                    {
                        return Resultado.Fallo<ImportacionDeTercerosDto>(ConErrores(id, [choque]));
                    }

                    var aplicadaEn = Utiles.Truncar(reloj.Ahora);
                    // Solo desde «procesando»: si otro la cerró como fallida, no se pisa y lo aplicado se revierte.
                    if (await ConcluirAsync(id, sesion.EmpresaId, conteos, plan, aplicadaEn, ct) == 0)
                    {
                        return Resultado.Fallo<ImportacionDeTercerosDto>(ErroresTerceros.DatoInvalido("id", "La carga se cerró antes de terminar y se revirtió: envíe el archivo otra vez."));
                    }

                    concluida = true;
                    return Resultado.Correcto((await new ConsultarImportacionesDeTerceros(sql, usuarios).LeerAsync(sesion.EmpresaId, id, new ParametrosDePagina(1, ErroresEnLaRespuesta), ct))!);
                }
                catch (Exception ex) when (ErroresDeBloqueo.Es(ex))
                {
                    // Bloqueo mutuo o espera agotada: la operación se repite entera con el mismo identificador (DEC-139).
                    bloqueada = true;
                    throw;
                }
                finally
                {
                    _ = EnCurso.TryRemove(id, out _);
                    if (!concluida)
                    {
                        _ = await EnOtraOperacionAsync(sesion, async (propio, c) => await FallarAsync(
                            propio, id, bloqueada ? RevertidaPorBloqueo : Revertida, choque is null ? null : [choque], c), CancellationToken.None);
                    }
                }
            },
            cancelacion);
    }

    private static ErrorRegla IdRepetido() => ErroresTerceros.DatoInvalido("id", "Ya se usó.");

    /// <summary>
    /// La carga que un bloqueo revirtió no consumió su identificador: el reintento interno, o el reenvío tras «reintentable», vuelve a usar el mismo registro.
    /// Solo la de quien la envió, en su sucursal y con el mismo archivo.
    /// </summary>
    private async Task<bool> ReabrirAsync(ComandosSql destino, SesionActual sesion, Guid id, string nombre, string huella, CancellationToken ct) =>
        await destino.EjecutarAsync(
            "UPDATE ter_importacion SET estado = 'procesando', avance = 0, detalle = NULL, nombre_archivo = @n, creado_en = @ahora "
            + "WHERE id = @i AND empresa_id = @e AND sucursal_id = @s AND creado_por = @u AND huella = @h AND simular = 0 AND estado = 'fallida' AND detalle = @d",
            ct, ("@n", nombre), ("@ahora", Utiles.Truncar(reloj.Ahora)), ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", sesion.UsuarioId), ("@h", huella),
            ("@d", RevertidaPorBloqueo)) == 1;

    private static ErrorRegla ConErrores(Guid id, IReadOnlyList<ErrorDeFila> errores) =>
        ErroresTerceros.ImportacionConErrores(id, [.. errores.Take(ErroresEnLaRespuesta).Select(e => new DetalleError($"fila {e.Fila}", e.Mensaje))]);

    /// <returns>Falso si el identificador ya existía.</returns>
    private async Task<bool> EnOtraOperacionAsync(SesionActual sesion, Func<ComandosSql, CancellationToken, Task> trabajo, CancellationToken cancelacion)
    {
        await using var propia = fabrica.Nueva();
        propia.Auditoria.UsuarioId = sesion.UsuarioId;
        propia.Auditoria.DispositivoId = sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId;
        propia.Auditoria.EmpresaId = sesion.EmpresaId;
        propia.Auditoria.SucursalId = sesion.SucursalId;
        var propio = new ComandosSql(propia);
        var nuevo = true;
        _ = await propia.EjecutarAsync(
            async ct =>
            {
                try
                {
                    await trabajo(propio, ct);
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    nuevo = false;
                }

                return Resultado.Correcto();
            },
            cancelacion);
        return nuevo;
    }

    private async Task PublicarAvanceAsync(Guid id, int avance, CancellationToken cancelacion)
    {
        await using var propia = fabrica.Nueva();
        var propio = new ComandosSql(propia);
        _ = await propia.EjecutarAsync(
            async ct =>
            {
                _ = await propio.EjecutarAsync("UPDATE ter_importacion SET avance = @a WHERE id = @i AND avance < @a", ct, ("@a", avance), ("@i", id));
                return Resultado.Correcto();
            },
            cancelacion);
    }

    private async Task<int> ConcluirAsync(Guid id, Guid empresaId, Conteos c, PlanDeImportacion plan, DateTimeOffset aplicadaEn, CancellationToken ct) =>
        await sql.EjecutarAsync(
            "UPDATE ter_importacion SET estado = 'aplicada', avance = 100, filas_correctas = @c, filas_con_error = 0, filas_con_advertencia = @ad, terceros_creados = @cr, terceros_actualizados = @ac, "
            + "filas_sin_cambio = @sc, errores = '[]', advertencias = @av, aplicada_en = @ap, contenido = NULL, detalle = NULL WHERE id = @i AND empresa_id = @e AND estado = 'procesando'",
            ct, ("@c", c.Correctas), ("@ad", c.ConAdvertencia), ("@cr", c.Creados), ("@ac", c.Actualizados), ("@sc", c.SinCambio), ("@av", Serializar(plan.Advertencias)),
            ("@ap", aplicadaEn), ("@i", id), ("@e", empresaId));

    private static string Serializar(IEnumerable<ErrorDeFila> filas) => JsonSerializer.Serialize(filas.Take(ErroresGuardados), RespuestasApi.OpcionesJson);

    /// <summary>La carga termina fallida: su archivo se borra con cualquier resultado (IMP-P13).</summary>
    private static async Task FallarAsync(ComandosSql destino, Guid id, string detalle, IReadOnlyList<ErrorDeFila>? errores, CancellationToken ct)
    {
        var conError = errores?.Select(x => x.Fila).Distinct().Count() ?? 0;
        _ = await destino.EjecutarAsync(
            "UPDATE ter_importacion SET estado = 'fallida', detalle = @d, filas_con_error = @fe, filas_correctas = total_filas - @fe, errores = @err, contenido = NULL WHERE id = @i AND estado = 'procesando'",
            ct, ("@d", detalle.Length > 500 ? detalle[..500] : detalle), ("@fe", conError), ("@err", Serializar(errores ?? [])), ("@i", id));
    }

    /// <summary>Una carga inmediata que quedó «procesando» sin archivo se interrumpió: no se aplicó nada (§14.9).</summary>
    public async Task<int> CerrarInterrumpidasAsync(DateTimeOffset arranque, CancellationToken cancelacion)
    {
        var limite = Utiles.Truncar(reloj.Ahora).AddMinutes(-opciones.MinutosMaximosInmediata);
        var cerradas = 0;
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                var candidatas = await sql.ListarAsync(
                    "SELECT id FROM ter_importacion WHERE estado = 'procesando' AND contenido IS NULL AND (creado_en < @arranque OR creado_en < @limite)",
                    l => l.GetGuid(0), ct, ("@arranque", Utiles.Truncar(arranque)), ("@limite", limite));
                foreach (var candidata in candidatas.Where(c => !EnCurso.ContainsKey(c)))
                {
                    await FallarAsync(sql, candidata, "Se interrumpió antes de terminar: no se aplicó nada. Envíe el archivo otra vez.", null, ct);
                    cerradas++;
                }

                return Resultado.Correcto();
            },
            cancelacion);
        return cerradas;
    }

    private sealed record Pendiente(Guid Id, Guid EmpresaId, Guid SucursalId, Guid? UsuarioId, Guid? DispositivoId, int Intentos, string Nombre);

    /// <summary>Aplica la carga en cola más antigua, a nombre de quien la envió. Devuelve falso si no hay ninguna o si conviene reintentar más tarde.</summary>
    public async Task<bool> ProcesarSiguienteAsync(CancellationToken cancelacion)
    {
        var pendiente = await sql.PrimeroAsync(
            "SELECT id, empresa_id, sucursal_id, creado_por, dispositivo_id, intentos, nombre_archivo FROM ter_importacion WHERE estado = 'procesando' AND contenido IS NOT NULL ORDER BY creado_en, id LIMIT 1",
            l => new Pendiente(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), Lectura.GuidONulo(l, 3), Lectura.GuidONulo(l, 4), l.GetInt32(5), l.GetString(6)), cancelacion);
        if (pendiente is null)
        {
            return false;
        }

        var auditoria = operacion.Auditoria;
        auditoria.UsuarioId = pendiente.UsuarioId;
        auditoria.DispositivoId = pendiente.DispositivoId;
        auditoria.EmpresaId = pendiente.EmpresaId;
        auditoria.SucursalId = pendiente.SucursalId;
        var sesion = new SesionActual(Guid.Empty, pendiente.UsuarioId ?? Guid.Empty, Guid.Empty, pendiente.EmpresaId, pendiente.SucursalId, pendiente.DispositivoId ?? Guid.Empty, false);
        _ = await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.EjecutarAsync("UPDATE ter_importacion SET intentos = intentos + 1 WHERE id = @i", ct, ("@i", pendiente.Id))),
            cancelacion);

        List<ErrorDeFila>? conErrores = null;
        try
        {
            var resultado = await operacion.EjecutarAsync(
                async ct =>
                {
                    var contenido = (byte[]?)await sql.EscalarAsync("SELECT contenido FROM ter_importacion WHERE id = @i", ct, ("@i", pendiente.Id));
                    var preparado = LectorDePlantillaDeTerceros.Preparar(pendiente.Nombre, contenido);
                    if (!preparado.EsCorrecto)
                    {
                        return Resultado.Fallo(preparado.Error!);
                    }

                    var filas = preparado.Valor.Filas;
                    // Se valida otra vez contra los datos del momento.
                    var plan = await planificador.PlanificarAsync(pendiente.EmpresaId, pendiente.SucursalId, filas, true, ct);
                    if (plan.Errores.Count > 0)
                    {
                        conErrores = plan.Errores;
                        return Resultado.Fallo(ErroresTerceros.ImportacionConErrores(pendiente.Id, []));
                    }

                    if (await aplicador.AplicarAsync(sesion, pendiente.Nombre, plan, a => PublicarAvanceAsync(pendiente.Id, a, cancelacion), ct) is { } choque)
                    {
                        conErrores = [choque];
                        return Resultado.Fallo(ErroresTerceros.ImportacionConErrores(pendiente.Id, []));
                    }

                    _ = await ConcluirAsync(pendiente.Id, pendiente.EmpresaId, Conteos.De(filas.Count, plan), plan, Utiles.Truncar(reloj.Ahora), ct);
                    return Resultado.Correcto();
                },
                cancelacion);
            if (resultado.EsCorrecto)
            {
                return true;
            }

            await MarcarFallidaAsync(pendiente.Id, resultado.Error!.Codigo + ": " + resultado.Error.Mensaje, conErrores, cancelacion);
            return true;
        }
#pragma warning disable CA1031 // Un fallo inesperado se reintenta (la transacción se revirtió) y, agotados los intentos, queda registrado.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            if (pendiente.Intentos + 1 >= IntentosMaximos)
            {
                await MarcarFallidaAsync(pendiente.Id, ex.GetType().Name, null, cancelacion);
                return true;
            }

            return false;
        }
    }

    private async Task MarcarFallidaAsync(Guid id, string detalle, IReadOnlyList<ErrorDeFila>? errores, CancellationToken cancelacion) =>
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                await FallarAsync(sql, id, detalle, errores, ct);
                return Resultado.Correcto();
            },
            cancelacion);

    private async Task<ImportacionDeTercerosDto> GuardarAsync(
        ComandosSql destino, SesionActual sesion, Guid id, string nombre, string estado, bool simular, string huella, int total, Conteos c, PlanDeImportacion plan,
        byte[]? contenido, DateTimeOffset? aplicadaEn, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var avance = estado == "procesando" ? 0 : 100;
        _ = await destino.EjecutarAsync(
            "INSERT INTO ter_importacion (id, empresa_id, sucursal_id, nombre_archivo, estado, simular, huella, total_filas, filas_correctas, filas_con_error, filas_con_advertencia, "
            + $"terceros_creados, terceros_actualizados, filas_sin_cambio, errores, advertencias, contenido, avance, aplicada_en, {Utiles.ColumnasDeCreacion}) "
            + $"VALUES (@id, @e, @s, @n, @est, @sim, @h, @t, @c, @fe, @ad, @cr, @ac, @sc, @err, @av, @con, @avance, @ap, {Utiles.ValoresDeCreacion})",
            ct,
            Utiles.Origen(sesion, ahora).Con(
                ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@n", nombre), ("@est", estado), ("@sim", simular), ("@h", huella), ("@t", total), ("@c", c.Correctas),
                ("@fe", c.ConError), ("@ad", c.ConAdvertencia), ("@cr", c.Creados), ("@ac", c.Actualizados), ("@sc", c.SinCambio), ("@err", Serializar(plan.Errores)),
                ("@av", Serializar(plan.Advertencias)), ("@con", contenido), ("@avance", avance), ("@ap", aplicadaEn)));
        var nombres = await usuarios.ObtenerAsync([sesion.UsuarioId], ct);
        return new ImportacionDeTercerosDto(
            id, estado, nombre, simular, simular ? huella : null, total, c.Correctas, c.ConError, c.ConAdvertencia, c.Creados, c.Actualizados, c.SinCambio,
            [.. plan.Errores.Take(ErroresEnLaRespuesta)], [.. plan.Advertencias.Take(ErroresEnLaRespuesta)], plan.Errores.Count, avance,
            nombres.TryGetValue(sesion.UsuarioId, out var u) ? new PersonaDto(u.Id, u.Nombre) : new PersonaDto(sesion.UsuarioId, string.Empty), Utiles.Truncar(ahora), aplicadaEn);
    }
}

/// <summary>Consulta de las cargas de la empresa: la lista sin errores ni advertencias, y una con ambas listas paginadas.</summary>
public sealed class ConsultarImportacionesDeTerceros(ComandosSql sql, IUsuarios usuarios)
{
    private const string Seleccion =
        "SELECT id, estado, nombre_archivo, simular, huella, total_filas, filas_correctas, filas_con_error, filas_con_advertencia, terceros_creados, terceros_actualizados, filas_sin_cambio, "
        + "avance, creado_por, creado_en, aplicada_en, errores, advertencias FROM ter_importacion WHERE empresa_id = @e";

    private sealed record Cruda(ImportacionDeTercerosDto Dto, string Errores, string Advertencias, Guid? CreadoPor);

    private static Cruda Mapa(DbDataReader l) => new(
        new ImportacionDeTercerosDto(
            l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetBoolean(3), l.GetBoolean(3) ? l.GetString(4) : null, l.GetInt32(5), l.GetInt32(6), l.GetInt32(7), l.GetInt32(8),
            l.GetInt32(9), l.GetInt32(10), l.GetInt32(11), null, null, null, l.GetString(1) == "procesando" ? l.GetInt32(12) : 100,
            new PersonaDto(Guid.Empty, string.Empty), ComandosSql.Fecha(l, 14), ComandosSql.FechaONula(l, 15)),
        l.GetString(16), l.GetString(17), Lectura.GuidONulo(l, 13));

    private async Task<IReadOnlyList<ImportacionDeTercerosDto>> ConAutorAsync(IReadOnlyList<Cruda> crudas, CancellationToken ct)
    {
        var nombres = await usuarios.ObtenerAsync(crudas.Where(c => c.CreadoPor is not null).Select(c => c.CreadoPor!.Value), ct);
        return [.. crudas.Select(c => c.Dto with { CreadoPor = c.CreadoPor is { } u && nombres.TryGetValue(u, out var n) ? new PersonaDto(n.Id, n.Nombre) : new PersonaDto(Guid.Empty, "Sistema") })];
    }

    public async Task<PaginaDeDatos<ImportacionDeTercerosDto>> ListarAsync(SesionActual sesion, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM ter_importacion WHERE empresa_id = @e", cancelacion, ("@e", sesion.EmpresaId));
        var crudas = await sql.ListarAsync(Seleccion + " ORDER BY creado_en DESC, id DESC LIMIT @t OFFSET @s", Mapa, cancelacion, ("@e", sesion.EmpresaId), ("@t", pagina.Tamano), ("@s", pagina.Saltar));
        return new PaginaDeDatos<ImportacionDeTercerosDto>(await ConAutorAsync(crudas, cancelacion), pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<Resultado<ImportacionDeTercerosDto>> ObtenerAsync(SesionActual sesion, Guid id, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return await LeerAsync(sesion.EmpresaId, id, pagina, cancelacion) is { } dto
            ? Resultado.Correcto(dto)
            : Resultado.Fallo<ImportacionDeTercerosDto>(ErroresTerceros.NoExiste("Importación"));
    }

    internal async Task<ImportacionDeTercerosDto?> LeerAsync(Guid empresaId, Guid id, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var cruda = await sql.PrimeroAsync(Seleccion + " AND id = @i", Mapa, cancelacion, ("@e", empresaId), ("@i", id));
        if (cruda is null)
        {
            return null;
        }

        var errores = JsonSerializer.Deserialize<List<ErrorDeFila>>(cruda.Errores, RespuestasApi.OpcionesJson) ?? [];
        var advertencias = JsonSerializer.Deserialize<List<ErrorDeFila>>(cruda.Advertencias, RespuestasApi.OpcionesJson) ?? [];
        return (await ConAutorAsync([cruda], cancelacion))[0] with
        {
            Errores = [.. errores.Skip(pagina.Saltar).Take(pagina.Tamano)],
            Advertencias = [.. advertencias.Skip(pagina.Saltar).Take(pagina.Tamano)],
            TotalErrores = errores.Count,
        };
    }
}
