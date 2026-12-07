using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeOportunidad(Guid? TerceroId, string? Titulo, decimal? MontoEstimado, string? Moneda, DateOnly? FechaEsperada, int? Probabilidad);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeCorreccionDeOportunidad(
    string? Titulo, decimal? MontoEstimado, string? Moneda, DateOnly? FechaEsperada, int? Probabilidad, int? Version, [property: JsonIgnore] IReadOnlySet<string>? Presentes = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeAvance(Guid? EtapaId, int? Probabilidad, int? Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeGanar(PeticionRelacionado? Relacionado, int? Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDePerdida(Guid? MotivoId, int? Version);

public sealed record FiltroDeOportunidades(string? Estado, Guid? EtapaId, Guid? TerceroId);

public sealed record EtapaResumenDto(Guid Id, string Nombre, string Tipo);

public sealed record HistorialDeOportunidadDto(int VersionResultante, EtapaResumenDto? EtapaAnterior, EtapaResumenDto? EtapaNueva, DateTimeOffset Momento, PersonaDto Usuario);

public sealed record OportunidadDto(
    Guid Id, PersonaDto Tercero, string Titulo, decimal MontoEstimado, string Moneda, EtapaResumenDto? Etapa, int Probabilidad, DateOnly? FechaEsperada, PersonaDto Responsable, string Estado,
    Guid? MotivoCierreId, DateTimeOffset? CerradaEn, RelacionadoDto? Relacionado, PersonaDto? CreadaPor, DateTimeOffset CreadaEn, int Version, IReadOnlyList<HistorialDeOportunidadDto>? Historial);

/// <summary>La fila de <c>crm_oportunidad</c> tal como está guardada. También es la foto completa del evento (DEC-139).</summary>
public sealed record FilaDeOportunidad(
    Guid Id, Guid EmpresaId, Guid SucursalId, Guid TerceroId, string Titulo, decimal MontoEstimado, string Moneda, Guid EtapaId, int Probabilidad, DateOnly? FechaEsperada, Guid ResponsableId,
    string Estado, Guid? MotivoCierreId, DateTimeOffset? CerradaEn, string? RelacionadoTipo, Guid? RelacionadoId, string? RelacionadoFolio, DateTimeOffset CreadoEn, Guid CreadoPor,
    Guid? DispositivoId, DateTimeOffset? ActualizadoEn, Guid? ActualizadoPor, int Version);

internal sealed record FilaDeHistorial(int VersionResultante, Guid? EtapaAnteriorId, Guid EtapaNuevaId, DateTimeOffset Momento, Guid UsuarioId);

/// <summary>
/// Oportunidades (SPEC-CRM-002 §4 a §9; BR-CRM-003 y BR-CRM-004). <c>abierta</c> → <c>ganada</c> o <c>perdida</c>, y cerrada nunca se reabre. Toda lectura y escritura lleva empresa y sucursal
/// de la sesión y solo ve lo que se tiene a cargo, salvo con <c>crm.actividad.consultar_todas</c> (T-09); lo ajeno es 404. Toda modificación bloquea la fila (<c>FOR UPDATE</c>), compara la
/// versión, y deja bitácora y evento en la misma transacción. Ganar no crea venta ni cotización: a lo más guarda una referencia opaca (BR-CRM-004).
/// </summary>
public sealed class AdministrarOportunidades(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCrm registro, IReloj reloj, IGeneradorIdentificador identificadores, IUsuarios usuarios, ITerceros terceros, IMotivos motivos,
    IPermisos permisos, ApoyoDeSeguimiento apoyo)
{
    private const string Columnas =
        "id, empresa_id, sucursal_id, tercero_id, titulo, monto_estimado, moneda, etapa_id, probabilidad, fecha_esperada, responsable_id, estado, motivo_cierre_id, cerrada_en, relacionado_tipo, "
        + "relacionado_id, relacionado_folio, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version";

    private static FilaDeOportunidad Leer(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetString(4), l.GetDecimal(5), l.GetString(6), l.GetGuid(7), l.GetInt32(8), Utiles.DiaONulo(l, 9), l.GetGuid(10), l.GetString(11),
        Utiles.GuidONulo(l, 12), Utiles.FechaONula(l, 13), Utiles.TextoONulo(l, 14), Utiles.GuidONulo(l, 15), Utiles.TextoONulo(l, 16), Utiles.Fecha(l, 17), l.GetGuid(18), Utiles.GuidONulo(l, 19),
        Utiles.FechaONula(l, 20), Utiles.GuidONulo(l, 21), l.GetInt32(22));

    private async Task<ErrorRegla?> ExigirLecturaAsync(CancellationToken cancelacion) =>
        await permisos.TieneAsync(PermisosDeCrm.OportunidadAdministrar, cancelacion) || await apoyo.PuedeVerTodasAsync(cancelacion) ? null : ErroresCrm.PermisoDenegado();

    /// <summary>
    /// La oportunidad de la empresa y la sucursal de la sesión que la persona puede ver: con <c>consultar_todas</c>, la de la sucursal; sin él, solo la que tiene a cargo. Con
    /// <paramref name="bloquear"/>, <c>FOR UPDATE</c>.
    /// </summary>
    private async Task<FilaDeOportunidad?> CargarAsync(SesionActual sesion, Guid id, bool verTodas, bool bloquear, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_oportunidad WHERE id = @i AND empresa_id = @e AND sucursal_id = @s" + (verTodas ? string.Empty : " AND responsable_id = @u") + (bloquear ? " FOR UPDATE" : string.Empty),
            Leer, cancelacion, ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", sesion.UsuarioId)));

    private async Task<IReadOnlyList<FilaDeHistorial>> HistorialAsync(SesionActual sesion, Guid id, CancellationToken cancelacion) =>
        await sql.ListarAsync(
            "SELECT version_resultante, etapa_anterior_id, etapa_nueva_id, momento, usuario_id FROM crm_oportunidad_historial WHERE oportunidad_id = @i AND empresa_id = @e AND sucursal_id = @s "
            + "ORDER BY version_resultante",
            l => new FilaDeHistorial(l.GetInt32(0), Utiles.GuidONulo(l, 1), l.GetGuid(2), Utiles.Fecha(l, 3), l.GetGuid(4)), cancelacion, ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    private async Task<IReadOnlyList<OportunidadDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<FilaDeOportunidad> filas, bool conHistorial, CancellationToken cancelacion)
    {
        var historiales = new Dictionary<Guid, IReadOnlyList<FilaDeHistorial>>();
        if (conHistorial)
        {
            foreach (var f in filas)
            {
                historiales[f.Id] = await HistorialAsync(sesion, f.Id, cancelacion);
            }
        }

        var nombres = new Nombres(usuarios, terceros);
        var usuariosAcargar = filas.SelectMany(f => new Guid?[] { f.ResponsableId, f.CreadoPor }).Concat(historiales.Values.SelectMany(h => h.Select(x => (Guid?)x.UsuarioId)));
        await nombres.CargarAsync(sesion.EmpresaId, usuariosAcargar, filas.Select(f => f.TerceroId), cancelacion);
        var etapas = await LectorDeEtapas.PorIdsAsync(
            sql, sesion.EmpresaId, filas.Select(f => f.EtapaId).Concat(historiales.Values.SelectMany(h => h.SelectMany(x => new[] { x.EtapaAnteriorId, x.EtapaNuevaId }).Where(i => i is not null).Select(i => i!.Value))), cancelacion);
        EtapaResumenDto? Etapa(Guid? id) => id is { } i && etapas.TryGetValue(i, out var e) ? new EtapaResumenDto(e.Id, e.Nombre, e.Tipo) : null;
        return
        [
            .. filas.Select(f => new OportunidadDto(
                f.Id, nombres.Tercero(f.TerceroId), f.Titulo, f.MontoEstimado, f.Moneda, Etapa(f.EtapaId), f.Probabilidad, f.FechaEsperada, nombres.Usuario(f.ResponsableId), f.Estado, f.MotivoCierreId,
                f.CerradaEn, Utiles.Relacionado(f.RelacionadoTipo, f.RelacionadoId, f.RelacionadoFolio), nombres.UsuarioONulo(f.CreadoPor), f.CreadoEn, f.Version,
                conHistorial ? [.. historiales[f.Id].Select(h => new HistorialDeOportunidadDto(h.VersionResultante, Etapa(h.EtapaAnteriorId), Etapa(h.EtapaNuevaId), h.Momento, nombres.Usuario(h.UsuarioId)))] : null)),
        ];
    }

    private async Task<OportunidadDto> ComoDtoAsync(SesionActual sesion, FilaDeOportunidad fila, bool conHistorial, CancellationToken cancelacion) =>
        (await ComoDtosAsync(sesion, [fila], conHistorial, cancelacion))[0];

    // ---------- crear ----------

    public Task<Resultado<OportunidadDto>> CrearAsync(SesionActual sesion, PeticionDeOportunidad datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var titulo = ReglasDeSeguimiento.Texto("titulo", datos.Titulo, ReglasDeOportunidades.MaximoTitulo, errores);
                var monto = ReglasDeOportunidades.Monto(datos.MontoEstimado, errores);
                var moneda = ReglasDeOportunidades.Moneda(datos.Moneda, errores);
                ReglasDeOportunidades.Probabilidad("probabilidad", datos.Probabilidad, errores);
                if (datos.TerceroId is null)
                {
                    errores.Add(new DetalleError("terceroId", "Es obligatorio."));
                }

                if (datos.FechaEsperada is { } esperada && esperada < await apoyo.HoyAsync(ct))
                {
                    errores.Add(new DetalleError("fechaEsperada", "No puede ser anterior a hoy."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.DatosInvalidos(errores));
                }

                var terceroId = datos.TerceroId!.Value;
                if (await apoyo.ValidarTerceroAsync(sesion.EmpresaId, terceroId, ct) is { } malTercero)
                {
                    return Resultado.Fallo<OportunidadDto>(malTercero);
                }

                // Compartido: quien desactiva la etapa espera a que esta oportunidad se confirme y entonces la cuenta (crm.etapa.en_uso).
                var etapa = await LectorDeEtapas.PrimeraActivaAsync(sql, sesion.EmpresaId, ReglasDeOportunidades.EtapaAbierta, BloqueoDeEtapa.Compartido, ct);
                if (etapa is null)
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.DatoInvalido("etapa", "La empresa no tiene una etapa abierta activa: configúrela antes de crear oportunidades."));
                }

                var id = identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "INSERT INTO crm_oportunidad (id, empresa_id, sucursal_id, tercero_id, titulo, monto_estimado, moneda, etapa_id, probabilidad, fecha_esperada, responsable_id, estado, creado_en, creado_por, "
                    + "dispositivo_id, version) VALUES (@id, @e, @s, @t, @titulo, @monto, @moneda, @etapa, @p, @f, @u, 'abierta', @ahora, @u, @dsp, 1)",
                    ct,
                    [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", terceroId), ("@titulo", titulo), ("@monto", monto), ("@moneda", moneda),
                        ("@etapa", etapa.Id), ("@p", datos.Probabilidad ?? etapa.ProbabilidadBase), ("@f", datos.FechaEsperada is { } fe ? Utiles.Dia(fe) : null)]);
                var fila = (await CargarAsync(sesion, id, verTodas: true, bloquear: false, ct))!;
                await registro.BitacoraAsync(
                    "crm_oportunidad", id, "alta", null,
                    new Dictionary<string, object?>
                    {
                        ["terceroId"] = terceroId,
                        ["etapaId"] = etapa.Id,
                        ["probabilidad"] = fila.Probabilidad,
                        ["montoEstimado"] = monto,
                        ["moneda"] = moneda,
                        ["responsableId"] = sesion.UsuarioId,
                        ["estado"] = ReglasDeOportunidades.EstadoAbierta,
                    },
                    ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.OportunidadCreada, fila, null, ct);
                return Resultado.Correcto(await ComoDtoAsync(sesion, fila, conHistorial: false, ct));
            },
            cancelacion);
    }

    // ---------- leer ----------

    public async Task<Resultado<PaginaDeDatos<OportunidadDto>>> ListarAsync(SesionActual sesion, FiltroDeOportunidades filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (await ExigirLecturaAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<PaginaDeDatos<OportunidadDto>>(sinPermiso);
        }

        if (filtro.Estado is not null and not (ReglasDeOportunidades.EstadoAbierta or ReglasDeOportunidades.EstadoGanada or ReglasDeOportunidades.EstadoPerdida))
        {
            return Resultado.Fallo<PaginaDeDatos<OportunidadDto>>(ErroresCrm.DatoInvalido("estado", "Es abierta, ganada o perdida."));
        }

        var donde = "empresa_id = @e AND sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (!await apoyo.PuedeVerTodasAsync(cancelacion))
        {
            donde += " AND responsable_id = @u";
            p.Add(("@u", sesion.UsuarioId));
        }

        if (filtro.Estado is not null)
        {
            donde += " AND estado = @estado";
            p.Add(("@estado", filtro.Estado));
        }

        if (filtro.EtapaId is { } etapa)
        {
            donde += " AND etapa_id = @etapa";
            p.Add(("@etapa", etapa));
        }

        if (filtro.TerceroId is { } tercero)
        {
            donde += " AND tercero_id = @t";
            p.Add(("@t", tercero));
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM crm_oportunidad WHERE " + donde, cancelacion, [.. p]);
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_oportunidad WHERE {donde} ORDER BY creado_en DESC, id DESC LIMIT @n OFFSET @sal", Leer, cancelacion, [.. p, ("@n", pagina.Tamano), ("@sal", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<OportunidadDto>([.. await ComoDtosAsync(sesion, filas, conHistorial: false, cancelacion)], pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<OportunidadDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await ExigirLecturaAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<OportunidadDto>(sinPermiso);
        }

        var fila = await CargarAsync(sesion, id, await apoyo.PuedeVerTodasAsync(cancelacion), bloquear: false, cancelacion);
        return fila is null ? Resultado.Fallo<OportunidadDto>(ErroresCrm.NoExiste("Oportunidad")) : Resultado.Correcto(await ComoDtoAsync(sesion, fila, conHistorial: true, cancelacion));
    }

    // ---------- escribir: SELECT … FOR UPDATE, visibilidad, estado, versión, validaciones, escritura, bitácora y evento ----------

    private async Task<Resultado<FilaDeOportunidad>> CargarParaEscribirAsync(SesionActual sesion, Guid id, int? version, CancellationToken cancelacion)
    {
        var fila = await CargarAsync(sesion, id, await apoyo.PuedeVerTodasAsync(cancelacion), bloquear: true, cancelacion);
        if (fila is null)
        {
            return Resultado.Fallo<FilaDeOportunidad>(ErroresCrm.NoExiste("Oportunidad"));
        }

        if (fila.Estado != ReglasDeOportunidades.EstadoAbierta)
        {
            return Resultado.Fallo<FilaDeOportunidad>(ErroresCrm.OportunidadTransicionInvalida());
        }

        if (version is null)
        {
            return Resultado.Fallo<FilaDeOportunidad>(ErroresCrm.DatoInvalido("version", "Es obligatoria."));
        }

        return version != fila.Version ? Resultado.Fallo<FilaDeOportunidad>(ErroresCrm.VersionObsoleta()) : Resultado.Correcto(fila);
    }

    private static bool Presente(PeticionDeCorreccionDeOportunidad datos, string campo) => datos.Presentes is not null && datos.Presentes.Contains(campo);

    public Task<Resultado<OportunidadDto>> CorregirAsync(SesionActual sesion, Guid id, PeticionDeCorreccionDeOportunidad datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var cargada = await CargarParaEscribirAsync(sesion, id, datos.Version, ct);
                if (!cargada.EsCorrecto)
                {
                    return Resultado.Fallo<OportunidadDto>(cargada.Error!);
                }

                var actual = cargada.Valor;
                var errores = new List<DetalleError>();
                var titulo = actual.Titulo;
                var monto = actual.MontoEstimado;
                var moneda = actual.Moneda;
                var fecha = actual.FechaEsperada;
                var probabilidad = actual.Probabilidad;
                if (Presente(datos, "titulo"))
                {
                    titulo = ReglasDeSeguimiento.Texto("titulo", datos.Titulo, ReglasDeOportunidades.MaximoTitulo, errores);
                }

                if (Presente(datos, "montoEstimado"))
                {
                    monto = ReglasDeOportunidades.Monto(datos.MontoEstimado, errores);
                }

                if (Presente(datos, "moneda"))
                {
                    moneda = ReglasDeOportunidades.Moneda(datos.Moneda, errores);
                }

                if (Presente(datos, "fechaEsperada"))
                {
                    fecha = datos.FechaEsperada;
                }

                if (Presente(datos, "probabilidad"))
                {
                    if (datos.Probabilidad is null)
                    {
                        errores.Add(new DetalleError("probabilidad", "Es obligatoria."));
                    }
                    else
                    {
                        ReglasDeOportunidades.Probabilidad("probabilidad", datos.Probabilidad, errores);
                        probabilidad = datos.Probabilidad.Value;
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.DatosInvalidos(errores));
                }

                if (titulo == actual.Titulo && monto == actual.MontoEstimado && moneda == actual.Moneda && fecha == actual.FechaEsperada && probabilidad == actual.Probabilidad)
                {
                    return Resultado.Correcto(await ComoDtoAsync(sesion, actual, conHistorial: true, ct));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var filas = await sql.EjecutarAsync(
                    "UPDATE crm_oportunidad SET titulo = @titulo, monto_estimado = @monto, moneda = @moneda, fecha_esperada = @f, probabilidad = @p, actualizado_en = @ahora, actualizado_por = @u, "
                    + "version = version + 1 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s AND version = @v",
                    ct,
                    [.. Utiles.Origen(sesion, ahora), ("@titulo", titulo), ("@monto", monto), ("@moneda", moneda), ("@f", fecha is { } fe ? Utiles.Dia(fe) : null), ("@p", probabilidad), ("@i", id),
                        ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@v", actual.Version)]);
                if (filas != 1)
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.VersionObsoleta());
                }

                var nueva = (await CargarAsync(sesion, id, verTodas: true, bloquear: false, ct))!;
                var campos = new List<string>();
                var anteriores = new Dictionary<string, object?>();
                var nuevos = new Dictionary<string, object?>();
                void Cambio(string campo, object? antes, object? despues, bool conValor)
                {
                    if (Equals(antes, despues))
                    {
                        return;
                    }

                    campos.Add(campo);
                    if (conValor)
                    {
                        anteriores[campo] = antes;
                        nuevos[campo] = despues;
                    }
                }

                // El texto del título no va a la bitácora (datos personales, NFR-PRO-01): solo se dice que cambió.
                Cambio("titulo", actual.Titulo, nueva.Titulo, conValor: false);
                Cambio("montoEstimado", actual.MontoEstimado, nueva.MontoEstimado, conValor: true);
                Cambio("moneda", actual.Moneda, nueva.Moneda, conValor: true);
                Cambio("fechaEsperada", actual.FechaEsperada is null ? null : ReglasDeOportunidades.Dia(actual.FechaEsperada.Value), nueva.FechaEsperada is null ? null : ReglasDeOportunidades.Dia(nueva.FechaEsperada.Value), conValor: true);
                Cambio("probabilidad", actual.Probabilidad, nueva.Probabilidad, conValor: true);
                nuevos["camposCambiados"] = campos;
                await registro.BitacoraAsync("crm_oportunidad", id, "correccion", anteriores, nuevos, ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.OportunidadActualizada, nueva, actual.Version, ct);
                return Resultado.Correcto(await ComoDtoAsync(sesion, nueva, conHistorial: true, ct));
            },
            cancelacion);
    }

    /// <summary>Pasa la oportunidad (ya bloqueada y validada) a otra etapa: actualiza con la versión, inserta el historial, deja bitácora y publica el evento.</summary>
    private async Task<Resultado<OportunidadDto>> MoverAsync(
        SesionActual sesion, FilaDeOportunidad actual, FilaDeEtapa destino, int probabilidad, Guid? motivoId, RelacionadoDto? relacionado, string accion, string evento,
        IReadOnlyDictionary<string, object?> anteriores, IReadOnlyDictionary<string, object?> nuevos, CancellationToken cancelacion)
    {
        var ahora = Utiles.Truncar(reloj.Ahora);
        var cierra = destino.Tipo != ReglasDeOportunidades.EtapaAbierta;
        var filas = await sql.EjecutarAsync(
            "UPDATE crm_oportunidad SET etapa_id = @et, probabilidad = @p, estado = @estado, motivo_cierre_id = @m, cerrada_en = @c, relacionado_tipo = @rt, relacionado_id = @ri, relacionado_folio = @rf, "
            + "actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s AND version = @v",
            cancelacion,
            [.. Utiles.Origen(sesion, ahora), ("@et", destino.Id), ("@p", probabilidad), ("@estado", ReglasDeOportunidades.EstadoDeTipo(destino.Tipo)), ("@m", motivoId), ("@c", cierra ? ahora : null),
                ("@rt", relacionado?.Tipo), ("@ri", relacionado?.Id), ("@rf", relacionado?.Folio), ("@i", actual.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@v", actual.Version)]);
        if (filas != 1)
        {
            return Resultado.Fallo<OportunidadDto>(ErroresCrm.VersionObsoleta());
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO crm_oportunidad_historial (id, empresa_id, sucursal_id, oportunidad_id, version_resultante, etapa_anterior_id, etapa_nueva_id, momento, usuario_id, dispositivo_id) "
            + "VALUES (@id, @e, @s, @o, @vr, @ea, @en, @ahora, @u, @dsp)",
            cancelacion,
            [.. Utiles.Origen(sesion, ahora), ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@o", actual.Id), ("@vr", actual.Version + 1), ("@ea", actual.EtapaId),
                ("@en", destino.Id)]);
        var nueva = (await CargarAsync(sesion, actual.Id, verTodas: true, bloquear: false, cancelacion))!;
        await registro.BitacoraAsync("crm_oportunidad", actual.Id, accion, anteriores, nuevos, cancelacion);
        await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, evento, nueva, actual.Version, cancelacion);
        return Resultado.Correcto(await ComoDtoAsync(sesion, nueva, conHistorial: true, cancelacion));
    }

    public Task<Resultado<OportunidadDto>> AvanzarAsync(SesionActual sesion, Guid id, PeticionDeAvance datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var cargada = await CargarParaEscribirAsync(sesion, id, datos.Version, ct);
                if (!cargada.EsCorrecto)
                {
                    return Resultado.Fallo<OportunidadDto>(cargada.Error!);
                }

                var actual = cargada.Valor;
                var errores = new List<DetalleError>();
                ReglasDeOportunidades.Probabilidad("probabilidad", datos.Probabilidad, errores);
                if (datos.EtapaId is null)
                {
                    errores.Add(new DetalleError("etapaId", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.DatosInvalidos(errores));
                }

                var destino = await LectorDeEtapas.CargarAsync(sql, sesion.EmpresaId, datos.EtapaId!.Value, BloqueoDeEtapa.Compartido, ct);
                if (destino is null || !destino.Activa || destino.Tipo != ReglasDeOportunidades.EtapaAbierta || destino.Id == actual.EtapaId)
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.DatoInvalido("etapaId", "Debe ser otra etapa abierta y activa de la empresa."));
                }

                var probabilidad = datos.Probabilidad ?? destino.ProbabilidadBase;
                return await MoverAsync(
                    sesion, actual, destino, probabilidad, null, null, "avance", EventosDeCrm.OportunidadAvanzada,
                    new Dictionary<string, object?> { ["etapaId"] = actual.EtapaId, ["probabilidad"] = actual.Probabilidad },
                    new Dictionary<string, object?> { ["etapaId"] = destino.Id, ["probabilidad"] = probabilidad }, ct);
            },
            cancelacion);
    }

    public Task<Resultado<OportunidadDto>> GanarAsync(SesionActual sesion, Guid id, PeticionDeGanar datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var cargada = await CargarParaEscribirAsync(sesion, id, datos.Version, ct);
                if (!cargada.EsCorrecto)
                {
                    return Resultado.Fallo<OportunidadDto>(cargada.Error!);
                }

                var actual = cargada.Valor;
                if (datos.Relacionado is { } r && (string.IsNullOrWhiteSpace(r.Tipo) || r.Id is null))
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.DatoInvalido("relacionado", "Lleva tipo e identificador."));
                }

                RelacionadoDto? relacionado = null;
                if (datos.Relacionado is { } rel)
                {
                    var resuelto = await apoyo.ResolverRelacionadoAsync(sesion, rel.Tipo!, rel.Id!.Value, actual.TerceroId, ct);
                    if (!resuelto.EsCorrecto)
                    {
                        return Resultado.Fallo<OportunidadDto>(resuelto.Error!);
                    }

                    relacionado = resuelto.Valor;
                }

                var destino = await LectorDeEtapas.PrimeraActivaAsync(sql, sesion.EmpresaId, ReglasDeOportunidades.EtapaGanada, BloqueoDeEtapa.Compartido, ct);
                if (destino is null)
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.DatoInvalido("etapa", "La empresa no tiene una etapa ganada activa: configúrela antes de ganar oportunidades."));
                }

                var nuevos = new Dictionary<string, object?> { ["estado"] = ReglasDeOportunidades.EstadoGanada, ["etapaId"] = destino.Id, ["probabilidad"] = destino.ProbabilidadBase };
                if (relacionado is not null)
                {
                    nuevos["relacionadoTipo"] = relacionado.Tipo;
                    nuevos["relacionadoFolio"] = relacionado.Folio;
                }

                return await MoverAsync(
                    sesion, actual, destino, destino.ProbabilidadBase, null, relacionado, "ganar", EventosDeCrm.OportunidadGanada,
                    new Dictionary<string, object?> { ["estado"] = actual.Estado, ["etapaId"] = actual.EtapaId, ["probabilidad"] = actual.Probabilidad }, nuevos, ct);
            },
            cancelacion);
    }

    public Task<Resultado<OportunidadDto>> PerderAsync(SesionActual sesion, Guid id, PeticionDePerdida datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var cargada = await CargarParaEscribirAsync(sesion, id, datos.Version, ct);
                if (!cargada.EsCorrecto)
                {
                    return Resultado.Fallo<OportunidadDto>(cargada.Error!);
                }

                var actual = cargada.Valor;
                if (datos.MotivoId is null)
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.MotivoRequerido());
                }

                if (!await motivos.ExisteActivoDeTipoAsync(sesion.EmpresaId, datos.MotivoId.Value, ReglasDeOportunidades.TipoDeMotivoPerdida, ct))
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.DatoInvalido("motivoId", "No es un motivo activo de pérdida de oportunidad."));
                }

                var destino = await LectorDeEtapas.PrimeraActivaAsync(sql, sesion.EmpresaId, ReglasDeOportunidades.EtapaPerdida, BloqueoDeEtapa.Compartido, ct);
                if (destino is null)
                {
                    return Resultado.Fallo<OportunidadDto>(ErroresCrm.DatoInvalido("etapa", "La empresa no tiene una etapa perdida activa: configúrela antes de perder oportunidades."));
                }

                return await MoverAsync(
                    sesion, actual, destino, destino.ProbabilidadBase, datos.MotivoId, null, "perder", EventosDeCrm.OportunidadPerdida,
                    new Dictionary<string, object?> { ["estado"] = actual.Estado, ["etapaId"] = actual.EtapaId, ["probabilidad"] = actual.Probabilidad },
                    new Dictionary<string, object?> { ["estado"] = ReglasDeOportunidades.EstadoPerdida, ["etapaId"] = destino.Id, ["probabilidad"] = destino.ProbabilidadBase, ["motivoId"] = datos.MotivoId }, ct);
            },
            cancelacion);
    }
}
