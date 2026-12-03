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
public sealed record PeticionTareaEnInteraccion(string? Asunto, Guid? ResponsableId, DateOnly? FechaCompromiso);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeInteraccion(
    Guid? TerceroId, Guid? ContactoId, string? Tipo, DateTimeOffset? Momento, string? Resumen, PeticionRelacionado? Relacionado, PeticionTareaEnInteraccion? Tarea);

public sealed record ResultadoDeInteraccion(InteraccionDto Interaccion, TareaDto? Tarea);

public sealed record FiltroDeInteracciones(Guid TerceroId, string? Tipo, Guid? RelacionadoId, DateTimeOffset? Desde, DateTimeOffset? Hasta);

/// <summary>
/// Interacciones (SPEC-CRM-001 §6.1 puntos 3 y 5; FR-CRM-001). Se registran y no se editan ni se borran (N6). El autor es quien tiene la sesión. Registrar con una tarea guarda las dos
/// cosas en la misma transacción o ninguna, y publica <c>crm.interaccion.registrada</c> antes que <c>crm.tarea.creada</c>.
/// </summary>
public sealed class AdministrarInteracciones(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCrm registro, IReloj reloj, IGeneradorIdentificador identificadores, IUsuarios usuarios, ITerceros terceros, IContactos contactos,
    AdministrarTareas tareas, ApoyoDeSeguimiento apoyo)
{
    public Task<Resultado<ResultadoDeInteraccion>> RegistrarAsync(SesionActual sesion, PeticionDeInteraccion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var ahora = Utiles.Truncar(reloj.Ahora);
                if (datos.TerceroId is null)
                {
                    errores.Add(new DetalleError("terceroId", "Es obligatorio."));
                }

                var tipo = (datos.Tipo ?? string.Empty).Trim();
                if (!ReglasDeSeguimiento.TiposDeInteraccion.Contains(tipo))
                {
                    errores.Add(new DetalleError("tipo", "Es nota, llamada, visita, mensaje o queja."));
                }

                var resumen = ReglasDeSeguimiento.Texto("resumen", datos.Resumen, ReglasDeSeguimiento.MaximoResumen, errores);
                var momento = Utiles.Truncar(datos.Momento ?? ahora);
                if (momento > ahora + ReglasDeSeguimiento.ToleranciaDeMomento)
                {
                    errores.Add(new DetalleError("momento", "No puede ser futuro."));
                }

                if (datos.Relacionado is { } r && (string.IsNullOrWhiteSpace(r.Tipo) || r.Id is null))
                {
                    errores.Add(new DetalleError("relacionado", "Lleva tipo e identificador."));
                }

                string? asuntoTarea = null;
                if (datos.Tarea is { } t)
                {
                    asuntoTarea = ReglasDeSeguimiento.Texto("tarea.asunto", t.Asunto, ReglasDeSeguimiento.MaximoAsunto, errores);
                    if (t.FechaCompromiso is null)
                    {
                        errores.Add(new DetalleError("tarea.fechaCompromiso", "Es obligatoria."));
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ResultadoDeInteraccion>(ErroresCrm.DatosInvalidos(errores));
                }

                var terceroId = datos.TerceroId!.Value;
                if (await apoyo.ValidarTerceroAsync(sesion.EmpresaId, terceroId, ct) is { } malTercero)
                {
                    return Resultado.Fallo<ResultadoDeInteraccion>(malTercero);
                }

                if (datos.ContactoId is { } contactoId)
                {
                    var contacto = (await contactos.ObtenerAsync(sesion.EmpresaId, [contactoId], ct)).GetValueOrDefault(contactoId);
                    if (contacto is null || !contacto.Activo || contacto.TerceroId != terceroId)
                    {
                        return Resultado.Fallo<ResultadoDeInteraccion>(ErroresCrm.ContactoNoValido());
                    }
                }

                RelacionadoDto? relacionado = null;
                if (datos.Relacionado is { } rel)
                {
                    var resuelto = await apoyo.ResolverRelacionadoAsync(sesion, rel.Tipo!, rel.Id!.Value, terceroId, ct);
                    if (!resuelto.EsCorrecto)
                    {
                        return Resultado.Fallo<ResultadoDeInteraccion>(resuelto.Error!);
                    }

                    relacionado = resuelto.Valor;
                }

                Guid responsable = sesion.UsuarioId;
                if (datos.Tarea is { } tarea)
                {
                    if (tarea.FechaCompromiso!.Value < await apoyo.HoyAsync(ct))
                    {
                        return Resultado.Fallo<ResultadoDeInteraccion>(ErroresCrm.FechaPasada());
                    }

                    responsable = tarea.ResponsableId ?? sesion.UsuarioId;
                    if (!await apoyo.PuedeAtenderAsync(sesion.EmpresaId, sesion.SucursalId, responsable, ct))
                    {
                        return Resultado.Fallo<ResultadoDeInteraccion>(ErroresCrm.ResponsableNoValido());
                    }
                }

                var id = identificadores.Nuevo();
                _ = await sql.EjecutarAsync(
                    "INSERT INTO crm_interaccion (id, empresa_id, sucursal_id, tercero_id, contacto_id, tipo, momento, resumen, relacionado_tipo, relacionado_id, relacionado_folio, creado_en, creado_por, dispositivo_id) "
                    + "VALUES (@id, @e, @s, @t, @c, @tipo, @momento, @resumen, @rt, @ri, @rf, @ahora, @u, @dsp)",
                    ct,
                    [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", terceroId), ("@c", datos.ContactoId), ("@tipo", tipo), ("@momento", momento),
                        ("@resumen", resumen), ("@rt", relacionado?.Tipo), ("@ri", relacionado?.Id), ("@rf", relacionado?.Folio)]);
                var fila = (await CargarAsync(sesion.EmpresaId, id, ct))!;
                await registro.BitacoraAsync(
                    "crm_interaccion", id, "alta", null,
                    new Dictionary<string, object?> { ["terceroId"] = terceroId, ["contactoId"] = datos.ContactoId, ["tipo"] = tipo, ["relacionadoTipo"] = relacionado?.Tipo, ["relacionadoId"] = relacionado?.Id }, ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.InteraccionRegistrada, fila, null, ct);

                TareaDto? creada = null;
                if (datos.Tarea is { } t2)
                {
                    var filaTarea = await tareas.InsertarAsync(sesion, terceroId, asuntoTarea!, t2.FechaCompromiso!.Value, responsable, relacionado, ct);
                    creada = await tareas.ComoDtoAsync(sesion, filaTarea, ct);
                }

                return Resultado.Correcto(new ResultadoDeInteraccion(await ComoDtoAsync(sesion.EmpresaId, fila, ct), creada));
            },
            cancelacion);
    }

    private async Task<FilaDeInteraccion?> CargarAsync(Guid empresaId, Guid id, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync($"SELECT {Utiles.ColumnasDeInteraccion} FROM crm_interaccion WHERE id = @i AND empresa_id = @e", Utiles.LeerInteraccion, cancelacion, ("@i", id), ("@e", empresaId)));

    private async Task<InteraccionDto> ComoDtoAsync(Guid empresaId, FilaDeInteraccion f, CancellationToken cancelacion) => (await ComoDtosAsync(empresaId, [f], cancelacion))[0];

    private async Task<IReadOnlyList<InteraccionDto>> ComoDtosAsync(Guid empresaId, IReadOnlyList<FilaDeInteraccion> filas, CancellationToken cancelacion)
    {
        var nombres = new Nombres(usuarios, terceros);
        await nombres.CargarAsync(empresaId, filas.Select(f => (Guid?)f.CreadoPor), filas.Select(f => f.TerceroId), cancelacion);
        var contactoIds = filas.Where(f => f.ContactoId is not null).Select(f => f.ContactoId!.Value).Distinct().ToList();
        var porId = contactoIds.Count == 0 ? new Dictionary<Guid, ContactoResumen>() : (await contactos.ObtenerAsync(empresaId, contactoIds, cancelacion)).ToDictionary(c => c.Key, c => c.Value);
        return
        [
            .. filas.Select(f => new InteraccionDto(
                f.Id, nombres.Tercero(f.TerceroId), f.ContactoId is { } c ? new PersonaDto(c, porId.GetValueOrDefault(c)?.Nombre ?? string.Empty) : null, f.Tipo, f.Momento, f.Resumen,
                nombres.Usuario(f.CreadoPor), Utiles.Relacionado(f.RelacionadoTipo, f.RelacionadoId, f.RelacionadoFolio), f.CreadoEn)),
        ];
    }

    public async Task<Resultado<PaginaDeDatos<InteraccionDto>>> ListarAsync(SesionActual sesion, FiltroDeInteracciones filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (await apoyo.ExigirAlgunoAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<PaginaDeDatos<InteraccionDto>>(sinPermiso);
        }

        if (filtro.Tipo is not null && !ReglasDeSeguimiento.TiposDeInteraccion.Contains(filtro.Tipo))
        {
            return Resultado.Fallo<PaginaDeDatos<InteraccionDto>>(ErroresCrm.DatoInvalido("tipo", "Es nota, llamada, visita, mensaje o queja."));
        }

        if (await terceros.ObtenerAsync(sesion.EmpresaId, filtro.TerceroId, cancelacion) is null)
        {
            return Resultado.Fallo<PaginaDeDatos<InteraccionDto>>(ErroresCrm.NoExiste("Tercero"));
        }

        const string Donde = "empresa_id = @e AND tercero_id = @t AND (@tipo IS NULL OR tipo = @tipo) AND (@ri IS NULL OR relacionado_id = @ri) AND (@desde IS NULL OR momento >= @desde) AND (@hasta IS NULL OR momento <= @hasta)";
        var p = new (string, object?)[]
        {
            ("@e", sesion.EmpresaId), ("@t", filtro.TerceroId), ("@tipo", filtro.Tipo), ("@ri", filtro.RelacionadoId),
            ("@desde", filtro.Desde is { } d ? Utiles.Truncar(d) : null), ("@hasta", filtro.Hasta is { } h ? Utiles.Truncar(h) : null),
        };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM crm_interaccion WHERE " + Donde, cancelacion, p);
        var filas = await sql.ListarAsync(
            $"SELECT {Utiles.ColumnasDeInteraccion} FROM crm_interaccion WHERE {Donde} ORDER BY momento DESC, id DESC LIMIT @n OFFSET @sal", Utiles.LeerInteraccion, cancelacion, [.. p, ("@n", pagina.Tamano), ("@sal", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<InteraccionDto>(await ComoDtosAsync(sesion.EmpresaId, filas, cancelacion), pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<InteraccionDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await apoyo.ExigirAlgunoAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<InteraccionDto>(sinPermiso);
        }

        var fila = await CargarAsync(sesion.EmpresaId, id, cancelacion);
        return fila is null ? Resultado.Fallo<InteraccionDto>(ErroresCrm.NoExiste("Interacción")) : Resultado.Correcto(await ComoDtoAsync(sesion.EmpresaId, fila, cancelacion));
    }
}
