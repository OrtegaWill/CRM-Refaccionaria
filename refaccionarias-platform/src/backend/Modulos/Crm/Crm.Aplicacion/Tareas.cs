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
public sealed record PeticionRelacionado(string? Tipo, Guid? Id);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeTarea(Guid? TerceroId, string? Asunto, Guid? ResponsableId, DateOnly? FechaCompromiso, PeticionRelacionado? Relacionado);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeCorreccion(string? Asunto, DateOnly? FechaCompromiso, int? Version, [property: JsonIgnore] IReadOnlySet<string>? Presentes = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeReasignacion(Guid? ResponsableId, int? Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeCierre(string? Resultado, int? Version);

public sealed record FiltroDeTareas(string? Alcance, Guid? ResponsableId, bool? SinResponsable, string? Estado, string? Vencimiento, Guid? TerceroId);

public sealed record PersonaConNombre(Guid Id, string Nombre);

/// <summary>
/// Tareas de seguimiento (SPEC-CRM-001 §6.1 puntos 3 y 5; BR-CRM-002). <c>abierta</c> → <c>cerrada</c> y nada más; «vencida», «hoy» y «porVencer» se derivan de la fecha compromiso y el día local
/// de la sucursal. Toda lectura y escritura lleva empresa y sucursal de la sesión. Una tarea ajena es 404, no 403. Corregir, reasignar y cerrar bloquean la fila y comparan la versión.
/// </summary>
public sealed class AdministrarTareas(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCrm registro, IReloj reloj, IGeneradorIdentificador identificadores, IUsuarios usuarios, ITerceros terceros,
    IUsuariosConPermiso responsables, ApoyoDeSeguimiento apoyo)
{
    private ApoyoDeSeguimiento Apoyo => apoyo;

    private const string Columnas = Utiles.ColumnasDeTarea;

    // ---------- alta (la usan las rutas 1 y 4 y la tarea programada) ----------

    /// <summary>Inserta una tarea ya validada, deja su bitácora y publica <c>crm.tarea.creada</c>. Va dentro de la transacción del llamador.</summary>
    internal async Task<FilaDeTarea> InsertarAsync(
        SesionActual sesion, Guid terceroId, string asunto, DateOnly fecha, Guid responsableId, RelacionadoDto? relacionado, CancellationToken cancelacion)
    {
        var ahora = Utiles.Truncar(reloj.Ahora);
        var id = identificadores.Nuevo();
        _ = await sql.EjecutarAsync(
            "INSERT INTO crm_tarea (id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, estado, origen, relacionado_tipo, relacionado_id, relacionado_folio, "
            + "creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @s, @t, @asunto, @r, @f, 'abierta', 'manual', @rt, @ri, @rf, @ahora, @u, @dsp, 1)",
            cancelacion,
            [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", terceroId), ("@asunto", asunto), ("@r", responsableId),
                ("@f", Utiles.Dia(fecha)), ("@rt", relacionado?.Tipo), ("@ri", relacionado?.Id), ("@rf", relacionado?.Folio)]);
        var fila = await CargarAsync(sesion.EmpresaId, sesion.SucursalId, id, bloquear: false, cancelacion) ?? throw new InvalidOperationException("La tarea recién insertada no se encuentra.");
        await registro.BitacoraAsync(
            "crm_tarea", id, "alta", null,
            new Dictionary<string, object?> { ["terceroId"] = terceroId, ["responsableId"] = responsableId, ["fechaCompromiso"] = fecha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), ["estado"] = "abierta", ["origen"] = "manual" },
            cancelacion);
        await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.TareaCreada, fila, null, cancelacion);
        return fila;
    }

    internal async Task<FilaDeTarea?> CargarAsync(Guid empresaId, Guid sucursalId, Guid id, bool bloquear, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_tarea WHERE id = @i AND empresa_id = @e AND sucursal_id = @s" + (bloquear ? " FOR UPDATE" : string.Empty),
            Utiles.LeerTarea, cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId)));

    internal async Task<TareaDto> ComoDtoAsync(SesionActual sesion, FilaDeTarea fila, CancellationToken cancelacion)
    {
        var nombres = new Nombres(usuarios, terceros);
        await nombres.CargarAsync(sesion.EmpresaId, [fila.ResponsableId, fila.CerradaPor, fila.CreadoPor], [fila.TerceroId], cancelacion);
        return nombres.Tarea(fila, await Apoyo.HoyAsync(cancelacion), await Apoyo.DiasPorVencerAsync(cancelacion));
    }

    private async Task<bool> VisibleAsync(SesionActual sesion, FilaDeTarea fila, CancellationToken cancelacion) =>
        fila.ResponsableId == sesion.UsuarioId || await Apoyo.PuedeVerTodasAsync(cancelacion);

    // ---------- ruta 4 ----------

    public Task<Resultado<TareaDto>> CrearAsync(SesionActual sesion, PeticionDeTarea datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var asunto = ReglasDeSeguimiento.Texto("asunto", datos.Asunto, ReglasDeSeguimiento.MaximoAsunto, errores);
                if (datos.TerceroId is null)
                {
                    errores.Add(new DetalleError("terceroId", "Es obligatorio."));
                }

                if (datos.FechaCompromiso is null)
                {
                    errores.Add(new DetalleError("fechaCompromiso", "Es obligatoria."));
                }

                if (datos.Relacionado is { } r && (string.IsNullOrWhiteSpace(r.Tipo) || r.Id is null))
                {
                    errores.Add(new DetalleError("relacionado", "Lleva tipo e identificador."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TareaDto>(ErroresCrm.DatosInvalidos(errores));
                }

                var terceroId = datos.TerceroId!.Value;
                if (await Apoyo.ValidarTerceroAsync(sesion.EmpresaId, terceroId, ct) is { } malTercero)
                {
                    return Resultado.Fallo<TareaDto>(malTercero);
                }

                RelacionadoDto? relacionado = null;
                if (datos.Relacionado is { } rel)
                {
                    var resuelto = await Apoyo.ResolverRelacionadoAsync(sesion, rel.Tipo!, rel.Id!.Value, terceroId, ct);
                    if (!resuelto.EsCorrecto)
                    {
                        return Resultado.Fallo<TareaDto>(resuelto.Error!);
                    }

                    relacionado = resuelto.Valor;
                }

                var fecha = datos.FechaCompromiso!.Value;
                if (fecha < await Apoyo.HoyAsync(ct))
                {
                    return Resultado.Fallo<TareaDto>(ErroresCrm.FechaPasada());
                }

                var responsable = datos.ResponsableId ?? sesion.UsuarioId;
                if (!await Apoyo.PuedeAtenderAsync(sesion.EmpresaId, sesion.SucursalId, responsable, ct))
                {
                    return Resultado.Fallo<TareaDto>(ErroresCrm.ResponsableNoValido());
                }

                var fila = await InsertarAsync(sesion, terceroId, asunto, fecha, responsable, relacionado, ct);
                return Resultado.Correcto(await ComoDtoAsync(sesion, fila, ct));
            },
            cancelacion);
    }

    // ---------- rutas 5, 6 y 10 ----------

    public async Task<Resultado<PaginaDeDatos<TareaDto>>> ListarAsync(SesionActual sesion, FiltroDeTareas filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (await Apoyo.ExigirAlgunoAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<PaginaDeDatos<TareaDto>>(sinPermiso);
        }

        var alcance = filtro.Alcance ?? "mias";
        var estado = filtro.Estado ?? ReglasDeSeguimiento.Abierta;
        var errores = new List<DetalleError>();
        if (alcance is not ("mias" or "equipo"))
        {
            errores.Add(new DetalleError("alcance", "Es mias o equipo."));
        }

        // Diseño 2026-12: «todos» quita el filtro de estado; sin estado siguen siendo las abiertas, como siempre.
        var todos = estado == FiltroDeEstado.Todos;
        if (!todos && estado is not (ReglasDeSeguimiento.Abierta or ReglasDeSeguimiento.Cerrada))
        {
            errores.Add(new DetalleError("estado", "Es abierta, cerrada o todos."));
        }

        if (filtro.Vencimiento is not null && filtro.Vencimiento is not (ReglasDeSeguimiento.Vencida or ReglasDeSeguimiento.Hoy or ReglasDeSeguimiento.PorVencer))
        {
            errores.Add(new DetalleError("vencimiento", "Es vencida, hoy o porVencer."));
        }

        if (filtro.Vencimiento is not null && estado != ReglasDeSeguimiento.Abierta)
        {
            errores.Add(new DetalleError("vencimiento", "Solo aplica a tareas abiertas."));
        }

        if (filtro.SinResponsable == true && estado != ReglasDeSeguimiento.Abierta)
        {
            errores.Add(new DetalleError("sinResponsable", "Solo aplica a tareas abiertas."));
        }

        if (alcance == "mias" && (filtro.ResponsableId is not null || filtro.SinResponsable == true))
        {
            errores.Add(new DetalleError("alcance", "responsableId y sinResponsable solo aplican con alcance equipo."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeDatos<TareaDto>>(ErroresCrm.DatosInvalidos(errores));
        }

        if (alcance == "equipo" && !await Apoyo.PuedeVerTodasAsync(cancelacion))
        {
            return Resultado.Fallo<PaginaDeDatos<TareaDto>>(ErroresCrm.PermisoDenegado());
        }

        var hoy = await Apoyo.HoyAsync(cancelacion);
        var dias = await Apoyo.DiasPorVencerAsync(cancelacion);
        var donde = "empresa_id = @e AND sucursal_id = @s AND (@estado IS NULL OR estado = @estado)";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@estado", todos ? null : estado) };
        if (alcance == "mias")
        {
            donde += " AND responsable_id = @u";
            p.Add(("@u", sesion.UsuarioId));
        }
        else
        {
            if (filtro.ResponsableId is { } rid)
            {
                donde += " AND responsable_id = @rid";
                p.Add(("@rid", rid));
            }

            if (filtro.SinResponsable == true)
            {
                var abiertos = await sql.ListarAsync(
                    "SELECT DISTINCT responsable_id FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta'", l => l.GetGuid(0), cancelacion, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                var capaces = await responsables.FiltrarAsync(sesion.EmpresaId, sesion.SucursalId, PermisosDeCrm.ActividadRegistrar, abiertos, cancelacion);
                var sin = abiertos.Where(a => !capaces.Contains(a)).ToList();
                if (sin.Count == 0)
                {
                    return Resultado.Correcto(new PaginaDeDatos<TareaDto>([], pagina.Pagina, pagina.Tamano, 0));
                }

                donde += $" AND responsable_id IN ({Utiles.ListaDeParametros("@sr", sin.Count)})";
                p.AddRange(Utiles.Parametros("@sr", sin));
            }
        }

        if (filtro.TerceroId is { } tid)
        {
            donde += " AND tercero_id = @t";
            p.Add(("@t", tid));
        }

        switch (filtro.Vencimiento)
        {
            case ReglasDeSeguimiento.Vencida:
                donde += " AND fecha_compromiso < @hoy";
                p.Add(("@hoy", Utiles.Dia(hoy)));
                break;
            case ReglasDeSeguimiento.Hoy:
                donde += " AND fecha_compromiso = @hoy";
                p.Add(("@hoy", Utiles.Dia(hoy)));
                break;
            case ReglasDeSeguimiento.PorVencer:
                donde += " AND fecha_compromiso > @hoy AND fecha_compromiso <= @limite";
                p.Add(("@hoy", Utiles.Dia(hoy)));
                p.Add(("@limite", Utiles.Dia(hoy.AddDays(dias))));
                break;
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM crm_tarea WHERE " + donde, cancelacion, [.. p]);
        // Con «todos», primero las abiertas por compromiso y luego las cerradas de la más reciente a la más vieja.
        var orden = estado == ReglasDeSeguimiento.Abierta ? "fecha_compromiso, id"
            : todos ? "(estado <> 'abierta'), CASE WHEN estado = 'abierta' THEN fecha_compromiso END, cerrada_en DESC, id DESC"
            : "cerrada_en DESC, id DESC";
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_tarea WHERE {donde} ORDER BY {orden} LIMIT @n OFFSET @sal", Utiles.LeerTarea, cancelacion, [.. p, ("@n", pagina.Tamano), ("@sal", pagina.Saltar)]);
        var nombres = new Nombres(usuarios, terceros);
        await nombres.CargarAsync(sesion.EmpresaId, filas.SelectMany(f => new Guid?[] { f.ResponsableId, f.CerradaPor, f.CreadoPor }), filas.Select(f => f.TerceroId), cancelacion);
        return Resultado.Correcto(new PaginaDeDatos<TareaDto>([.. filas.Select(f => nombres.Tarea(f, hoy, dias))], pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<TareaDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await Apoyo.ExigirAlgunoAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<TareaDto>(sinPermiso);
        }

        var fila = await CargarAsync(sesion.EmpresaId, sesion.SucursalId, id, bloquear: false, cancelacion);
        return fila is null || !await VisibleAsync(sesion, fila, cancelacion)
            ? Resultado.Fallo<TareaDto>(ErroresCrm.NoExiste("Tarea"))
            : Resultado.Correcto(await ComoDtoAsync(sesion, fila, cancelacion));
    }

    public async Task<Resultado<PaginaDeDatos<PersonaConNombre>>> ListarResponsablesAsync(SesionActual sesion, string? q, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var (lista, total) = await responsables.ListarAsync(sesion.EmpresaId, sesion.SucursalId, PermisosDeCrm.ActividadRegistrar, q, pagina.Saltar, pagina.Tamano, cancelacion);
        return Resultado.Correcto(new PaginaDeDatos<PersonaConNombre>([.. lista.Select(u => new PersonaConNombre(u.Id, u.Nombre))], pagina.Pagina, pagina.Tamano, total));
    }

    // ---------- rutas 7, 8 y 9: SELECT … FOR UPDATE, visibilidad, estado, versión, validaciones, escritura, bitácora y evento ----------

    private async Task<Resultado<FilaDeTarea>> CargarParaEscribirAsync(SesionActual sesion, Guid id, int? version, CancellationToken cancelacion)
    {
        var fila = await CargarAsync(sesion.EmpresaId, sesion.SucursalId, id, bloquear: true, cancelacion);
        if (fila is null || !await VisibleAsync(sesion, fila, cancelacion))
        {
            return Resultado.Fallo<FilaDeTarea>(ErroresCrm.NoExiste("Tarea"));
        }

        if (fila.Estado != ReglasDeSeguimiento.Abierta)
        {
            return Resultado.Fallo<FilaDeTarea>(ErroresCrm.TransicionInvalida());
        }

        if (version is null)
        {
            return Resultado.Fallo<FilaDeTarea>(ErroresCrm.DatoInvalido("version", "Es obligatoria."));
        }

        return version != fila.Version ? Resultado.Fallo<FilaDeTarea>(ErroresCrm.VersionObsoleta()) : Resultado.Correcto(fila);
    }

    public Task<Resultado<TareaDto>> CorregirAsync(SesionActual sesion, Guid id, PeticionDeCorreccion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var cargada = await CargarParaEscribirAsync(sesion, id, datos.Version, ct);
                if (!cargada.EsCorrecto)
                {
                    return Resultado.Fallo<TareaDto>(cargada.Error!);
                }

                var actual = cargada.Valor;
                var errores = new List<DetalleError>();
                var asunto = actual.Asunto;
                var fecha = actual.FechaCompromiso;
                if (Presente(datos, "asunto"))
                {
                    asunto = ReglasDeSeguimiento.Texto("asunto", datos.Asunto, ReglasDeSeguimiento.MaximoAsunto, errores);
                }

                if (Presente(datos, "fechaCompromiso"))
                {
                    if (datos.FechaCompromiso is null)
                    {
                        errores.Add(new DetalleError("fechaCompromiso", "Es obligatoria."));
                    }
                    else
                    {
                        fecha = datos.FechaCompromiso.Value;
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TareaDto>(ErroresCrm.DatosInvalidos(errores));
                }

                if (fecha != actual.FechaCompromiso && fecha < await Apoyo.HoyAsync(ct))
                {
                    return Resultado.Fallo<TareaDto>(ErroresCrm.FechaPasada());
                }

                if (asunto == actual.Asunto && fecha == actual.FechaCompromiso)
                {
                    return Resultado.Correcto(await ComoDtoAsync(sesion, actual, ct));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var cambioFecha = fecha != actual.FechaCompromiso;
                _ = await sql.EjecutarAsync(
                    "UPDATE crm_tarea SET asunto = @asunto, fecha_compromiso = @f, vencida_avisada_para = " + (cambioFecha ? "NULL" : "vencida_avisada_para")
                    + ", actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s",
                    ct, [.. Utiles.Origen(sesion, ahora), ("@asunto", asunto), ("@f", Utiles.Dia(fecha)), ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)]);
                var nueva = (await CargarAsync(sesion.EmpresaId, sesion.SucursalId, id, bloquear: false, ct))!;
                var campos = new List<string>();
                var anteriores = new Dictionary<string, object?>();
                var nuevos = new Dictionary<string, object?>();
                if (asunto != actual.Asunto)
                {
                    campos.Add("asunto");
                }

                if (cambioFecha)
                {
                    campos.Add("fechaCompromiso");
                    anteriores["fechaCompromiso"] = actual.FechaCompromiso.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                    nuevos["fechaCompromiso"] = fecha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                }

                nuevos["camposCambiados"] = campos;
                await registro.BitacoraAsync("crm_tarea", id, "correccion", anteriores, nuevos, ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.TareaActualizada, nueva, actual.Version, ct);
                return Resultado.Correcto(await ComoDtoAsync(sesion, nueva, ct));
            },
            cancelacion);
    }

    private static bool Presente(PeticionDeCorreccion datos, string campo) => datos.Presentes is not null && datos.Presentes.Contains(campo);

    public Task<Resultado<TareaDto>> ReasignarAsync(SesionActual sesion, Guid id, PeticionDeReasignacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var cargada = await CargarParaEscribirAsync(sesion, id, datos.Version, ct);
                if (!cargada.EsCorrecto)
                {
                    return Resultado.Fallo<TareaDto>(cargada.Error!);
                }

                var actual = cargada.Valor;
                if (datos.ResponsableId is null)
                {
                    return Resultado.Fallo<TareaDto>(ErroresCrm.DatoInvalido("responsableId", "Es obligatorio."));
                }

                var nuevoResponsable = datos.ResponsableId.Value;
                if (nuevoResponsable == actual.ResponsableId || !await Apoyo.PuedeAtenderAsync(sesion.EmpresaId, actual.SucursalId, nuevoResponsable, ct))
                {
                    return Resultado.Fallo<TareaDto>(ErroresCrm.ResponsableNoValido());
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE crm_tarea SET responsable_id = @r, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s",
                    ct, [.. Utiles.Origen(sesion, ahora), ("@r", nuevoResponsable), ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)]);
                var nueva = (await CargarAsync(sesion.EmpresaId, sesion.SucursalId, id, bloquear: false, ct))!;
                await registro.BitacoraAsync(
                    "crm_tarea", id, "reasignacion", new Dictionary<string, object?> { ["responsableId"] = actual.ResponsableId }, new Dictionary<string, object?> { ["responsableId"] = nuevoResponsable }, ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.TareaActualizada, nueva, actual.Version, ct);
                return Resultado.Correcto(await ComoDtoAsync(sesion, nueva, ct));
            },
            cancelacion);
    }

    public Task<Resultado<TareaDto>> CerrarAsync(SesionActual sesion, Guid id, PeticionDeCierre datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var cargada = await CargarParaEscribirAsync(sesion, id, datos.Version, ct);
                if (!cargada.EsCorrecto)
                {
                    return Resultado.Fallo<TareaDto>(cargada.Error!);
                }

                var actual = cargada.Valor;
                var resultado = (datos.Resultado ?? string.Empty).Trim();
                if (resultado.Length == 0)
                {
                    return Resultado.Fallo<TareaDto>(ErroresCrm.ResultadoRequerido());
                }

                if (resultado.Length > ReglasDeSeguimiento.MaximoResultado)
                {
                    return Resultado.Fallo<TareaDto>(ErroresCrm.DatoInvalido("resultado", $"No puede pasar de {ReglasDeSeguimiento.MaximoResultado} caracteres."));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE crm_tarea SET estado = 'cerrada', resultado = @res, cerrada_en = @ahora, cerrada_por = @u, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 "
                    + "WHERE id = @i AND empresa_id = @e AND sucursal_id = @s",
                    ct, [.. Utiles.Origen(sesion, ahora), ("@res", resultado), ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)]);
                var nueva = (await CargarAsync(sesion.EmpresaId, sesion.SucursalId, id, bloquear: false, ct))!;
                await registro.BitacoraAsync(
                    "crm_tarea", id, "cierre", new Dictionary<string, object?> { ["estado"] = "abierta" }, new Dictionary<string, object?> { ["estado"] = "cerrada" }, ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.TareaCerrada, nueva, actual.Version, ct);
                return Resultado.Correcto(await ComoDtoAsync(sesion, nueva, ct));
            },
            cancelacion);
    }
}
