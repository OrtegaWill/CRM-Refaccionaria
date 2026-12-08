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
public sealed record PeticionDeProspecto(string? Nombre, string? Telefono, string? Correo, string? Origen, string? Interes, string? Calificacion);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeCorreccionDeProspecto(string? Origen, string? Interes, string? Calificacion, int? Version, [property: JsonIgnore] IReadOnlySet<string>? Presentes = null);

public sealed record FiltroDeProspectos(bool? Convertido);

public sealed record ProspectoDto(
    PersonaDto Tercero, string? Origen, string? Interes, string? Calificacion, IReadOnlyList<string> Roles, DateTimeOffset? ConvertidoEn, PersonaDto? ConvertidoPor, PersonaDto? RegistradoPor,
    DateTimeOffset RegistradoEn, int Version);

/// <summary>La fila de <c>crm_prospecto_dato</c> tal como está guardada. También es la foto completa del evento (DEC-139).</summary>
public sealed record FilaDeProspecto(
    Guid TerceroId, Guid EmpresaId, Guid SucursalId, string? Origen, string? Interes, string? Calificacion, DateTimeOffset? ConvertidoEn, Guid? ConvertidoPor, DateTimeOffset CreadoEn, Guid CreadoPor,
    Guid? DispositivoId, DateTimeOffset? ActualizadoEn, Guid? ActualizadoPor, int Version);

/// <summary>
/// Prospectos (SPEC-CRM-002 §4, §6.1 y §6.2; BR-CRM-001, BR-TER-001). El prospecto es un tercero con el rol <c>prospecto</c>: el alta, el rol y la detección de duplicado son de TER
/// (<see cref="IRolesDeTercero"/>, T-05) y aquí solo se guarda origen, interés y calificación. Alta y conversión son una sola transacción con TER. Se ve lo que se registró o tiene a cargo
/// (oportunidad o tarea) en la sucursal, y con <c>consultar_todas</c> toda la sucursal (T-09); lo ajeno es 404.
/// </summary>
public sealed class AdministrarProspectos(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCrm registro, IReloj reloj, IUsuarios usuarios, ITerceros terceros, IRolesDeTercero roles, IPermisos permisos, ApoyoDeSeguimiento apoyo)
{
    private const string Columnas =
        "p.tercero_id, p.empresa_id, p.sucursal_id, p.origen, p.interes, p.calificacion, p.convertido_en, p.convertido_por, p.creado_en, p.creado_por, p.dispositivo_id, p.actualizado_en, "
        + "p.actualizado_por, p.version";

    private static FilaDeProspecto Leer(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), Utiles.TextoONulo(l, 3), Utiles.TextoONulo(l, 4), Utiles.TextoONulo(l, 5), Utiles.FechaONula(l, 6), Utiles.GuidONulo(l, 7), Utiles.Fecha(l, 8),
        l.GetGuid(9), Utiles.GuidONulo(l, 10), Utiles.FechaONula(l, 11), Utiles.GuidONulo(l, 12), l.GetInt32(13));

    /// <summary>
    /// Lo que la sesión puede ver: con <c>consultar_todas</c>, lo registrado en la sucursal o con oportunidad o tarea en ella; sin él, lo que registró aquí o tiene a cargo aquí (T-09). Solo tablas de CRM.
    /// </summary>
    private static string Visibilidad(bool verTodas) => verTodas
        ? "p.empresa_id = @e AND (p.sucursal_id = @s OR EXISTS (SELECT 1 FROM crm_oportunidad o WHERE o.empresa_id = @e AND o.sucursal_id = @s AND o.tercero_id = p.tercero_id) "
            + "OR EXISTS (SELECT 1 FROM crm_tarea t WHERE t.empresa_id = @e AND t.sucursal_id = @s AND t.tercero_id = p.tercero_id))"
        : "p.empresa_id = @e AND ((p.sucursal_id = @s AND p.creado_por = @u) "
            + "OR EXISTS (SELECT 1 FROM crm_oportunidad o WHERE o.empresa_id = @e AND o.sucursal_id = @s AND o.tercero_id = p.tercero_id AND o.responsable_id = @u) "
            + "OR EXISTS (SELECT 1 FROM crm_tarea t WHERE t.empresa_id = @e AND t.sucursal_id = @s AND t.tercero_id = p.tercero_id AND t.responsable_id = @u))";

    private async Task<ErrorRegla?> ExigirLecturaAsync(CancellationToken cancelacion) =>
        await permisos.TieneAsync(PermisosDeCrm.OportunidadAdministrar, cancelacion) || await apoyo.PuedeRegistrarAsync(cancelacion) || await apoyo.PuedeVerTodasAsync(cancelacion)
            ? null
            : ErroresCrm.PermisoDenegado();

    private async Task<FilaDeProspecto?> CargarAsync(SesionActual sesion, Guid id, bool verTodas, bool bloquear, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_prospecto_dato p WHERE p.tercero_id = @i AND {Visibilidad(verTodas)}" + (bloquear ? " FOR UPDATE" : string.Empty),
            Leer, cancelacion, ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", sesion.UsuarioId)));

    private async Task<IReadOnlyList<ProspectoDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<FilaDeProspecto> filas, CancellationToken cancelacion)
    {
        var nombres = new Nombres(usuarios, terceros);
        await nombres.CargarAsync(sesion.EmpresaId, filas.SelectMany(f => new Guid?[] { f.CreadoPor, f.ConvertidoPor }), filas.Select(f => f.TerceroId), cancelacion);
        var lista = new List<ProspectoDto>();
        foreach (var f in filas)
        {
            var rolesDelTercero = await roles.RolesAsync(sesion.EmpresaId, f.TerceroId, cancelacion) ?? [];
            lista.Add(new ProspectoDto(
                nombres.Tercero(f.TerceroId), f.Origen, f.Interes, f.Calificacion, rolesDelTercero, f.ConvertidoEn, nombres.UsuarioONulo(f.ConvertidoPor), nombres.UsuarioONulo(f.CreadoPor), f.CreadoEn, f.Version));
        }

        return lista;
    }

    private async Task<ProspectoDto> ComoDtoAsync(SesionActual sesion, FilaDeProspecto fila, CancellationToken cancelacion) => (await ComoDtosAsync(sesion, [fila], cancelacion))[0];

    // ---------- alta ----------

    public Task<Resultado<ProspectoDto>> CrearAsync(SesionActual sesion, PeticionDeProspecto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var origen = ReglasDeProspectos.TextoOpcional("origen", datos.Origen, ReglasDeProspectos.MaximoOrigen, errores);
                var interes = ReglasDeProspectos.TextoOpcional("interes", datos.Interes, ReglasDeProspectos.MaximoInteres, errores);
                var calificacion = ReglasDeProspectos.TextoOpcional("calificacion", datos.Calificacion, ReglasDeProspectos.MaximoCalificacion, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ProspectoDto>(ErroresCrm.DatosInvalidos(errores));
                }

                // BR-TER-001: la detección y el alta del tercero son de TER, en esta misma transacción; nombre y medio de contacto los valida TER (core.datos_invalidos).
                var registrado = await roles.RegistrarProspectoAsync(sesion.EmpresaId, new DatosMinimosDeProspecto(datos.Nombre, datos.Telefono, datos.Correo), ct);
                if (!registrado.EsCorrecto)
                {
                    return Resultado.Fallo<ProspectoDto>(registrado.Error!);
                }

                if (registrado.Valor.EsDuplicado)
                {
                    return Resultado.Fallo<ProspectoDto>(ErroresCrm.ProspectoPosibleDuplicado(registrado.Valor.TerceroId));
                }

                var id = registrado.Valor.TerceroId;
                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "INSERT INTO crm_prospecto_dato (tercero_id, empresa_id, sucursal_id, origen, interes, calificacion, creado_en, creado_por, dispositivo_id, version) "
                    + "VALUES (@id, @e, @s, @o, @i, @c, @ahora, @u, @dsp, 1)",
                    ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@o", origen), ("@i", interes), ("@c", calificacion)]);
                var fila = (await CargarAsync(sesion, id, verTodas: true, bloquear: false, ct))!;
                await registro.BitacoraAsync(
                    "crm_prospecto_dato", id, "alta", null,
                    new Dictionary<string, object?> { ["terceroId"] = id, ["origen"] = origen, ["registradoPor"] = sesion.UsuarioId }, ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.ProspectoRegistrado, fila, null, ct);
                return Resultado.Correcto(await ComoDtoAsync(sesion, fila, ct));
            },
            cancelacion);
    }

    // ---------- leer ----------

    public async Task<Resultado<PaginaDeDatos<ProspectoDto>>> ListarAsync(SesionActual sesion, FiltroDeProspectos filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (await ExigirLecturaAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<PaginaDeDatos<ProspectoDto>>(sinPermiso);
        }

        var donde = Visibilidad(await apoyo.PuedeVerTodasAsync(cancelacion));
        if (filtro.Convertido is { } convertido)
        {
            donde += convertido ? " AND p.convertido_en IS NOT NULL" : " AND p.convertido_en IS NULL";
        }

        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", sesion.UsuarioId)];
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM crm_prospecto_dato p WHERE {donde}", cancelacion, p);
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_prospecto_dato p WHERE {donde} ORDER BY p.creado_en DESC, p.tercero_id DESC LIMIT @n OFFSET @sal", Leer, cancelacion, [.. p, ("@n", pagina.Tamano), ("@sal", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<ProspectoDto>([.. await ComoDtosAsync(sesion, filas, cancelacion)], pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<ProspectoDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await ExigirLecturaAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<ProspectoDto>(sinPermiso);
        }

        var fila = await CargarAsync(sesion, id, await apoyo.PuedeVerTodasAsync(cancelacion), bloquear: false, cancelacion);
        return fila is null ? Resultado.Fallo<ProspectoDto>(ErroresCrm.NoExiste("Prospecto")) : Resultado.Correcto(await ComoDtoAsync(sesion, fila, cancelacion));
    }

    // ---------- corregir ----------

    private static bool Presente(PeticionDeCorreccionDeProspecto datos, string campo) => datos.Presentes is not null && datos.Presentes.Contains(campo);

    public Task<Resultado<ProspectoDto>> CorregirAsync(SesionActual sesion, Guid id, PeticionDeCorreccionDeProspecto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var cargada = await CargarParaEscribirAsync(sesion, id, datos.Version, ct);
                if (!cargada.EsCorrecto)
                {
                    return Resultado.Fallo<ProspectoDto>(cargada.Error!);
                }

                var actual = cargada.Valor;
                var errores = new List<DetalleError>();
                var origen = Presente(datos, "origen") ? ReglasDeProspectos.TextoOpcional("origen", datos.Origen, ReglasDeProspectos.MaximoOrigen, errores) : actual.Origen;
                var interes = Presente(datos, "interes") ? ReglasDeProspectos.TextoOpcional("interes", datos.Interes, ReglasDeProspectos.MaximoInteres, errores) : actual.Interes;
                var calificacion = Presente(datos, "calificacion") ? ReglasDeProspectos.TextoOpcional("calificacion", datos.Calificacion, ReglasDeProspectos.MaximoCalificacion, errores) : actual.Calificacion;
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ProspectoDto>(ErroresCrm.DatosInvalidos(errores));
                }

                if (origen == actual.Origen && interes == actual.Interes && calificacion == actual.Calificacion)
                {
                    return Resultado.Correcto(await ComoDtoAsync(sesion, actual, ct));
                }

                var filas = await sql.EjecutarAsync(
                    "UPDATE crm_prospecto_dato SET origen = @o, interes = @i, calificacion = @c, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 "
                    + "WHERE tercero_id = @id AND empresa_id = @e AND sucursal_id = @sucursal AND version = @v",
                    ct,
                    [.. Utiles.Origen(sesion, reloj.Ahora), ("@o", origen), ("@i", interes), ("@c", calificacion), ("@id", id), ("@e", sesion.EmpresaId), ("@sucursal", actual.SucursalId), ("@v", actual.Version)]);
                if (filas != 1)
                {
                    return Resultado.Fallo<ProspectoDto>(ErroresCrm.VersionObsoleta());
                }

                var nueva = (await CargarAsync(sesion, id, verTodas: true, bloquear: false, ct))!;
                var anteriores = new Dictionary<string, object?>();
                var nuevos = new Dictionary<string, object?>();
                var campos = new List<string>();
                if (origen != actual.Origen)
                {
                    campos.Add("origen");
                    anteriores["origen"] = actual.Origen;
                    nuevos["origen"] = origen;
                }

                // El texto del interés no va a la bitácora (datos personales, NFR-PRO-01): solo se dice que cambió.
                if (interes != actual.Interes)
                {
                    campos.Add("interes");
                }

                if (calificacion != actual.Calificacion)
                {
                    campos.Add("calificacion");
                    anteriores["calificacion"] = actual.Calificacion;
                    nuevos["calificacion"] = calificacion;
                }

                nuevos["camposCambiados"] = campos;
                await registro.BitacoraAsync("crm_prospecto_dato", id, "correccion", anteriores, nuevos, ct);
                await registro.EventoAsync(sesion.EmpresaId, nueva.SucursalId, EventosDeCrm.ProspectoActualizado, nueva, actual.Version, ct);
                return Resultado.Correcto(await ComoDtoAsync(sesion, nueva, ct));
            },
            cancelacion);
    }

    private async Task<Resultado<FilaDeProspecto>> CargarParaEscribirAsync(SesionActual sesion, Guid id, int? version, CancellationToken cancelacion)
    {
        var fila = await CargarAsync(sesion, id, await apoyo.PuedeVerTodasAsync(cancelacion), bloquear: true, cancelacion);
        if (fila is null)
        {
            return Resultado.Fallo<FilaDeProspecto>(ErroresCrm.NoExiste("Prospecto"));
        }

        if (version is null)
        {
            return Resultado.Fallo<FilaDeProspecto>(ErroresCrm.DatoInvalido("version", "Es obligatoria."));
        }

        return version != fila.Version ? Resultado.Fallo<FilaDeProspecto>(ErroresCrm.VersionObsoleta()) : Resultado.Correcto(fila);
    }

    // ---------- convertir ----------

    /// <summary>
    /// Convierte el prospecto en cliente: agrega el rol <c>cliente</c> por TER (conserva <c>prospecto</c>) y marca <c>convertido_en</c>, todo en una transacción; ninguna ficha nueva (BR-CRM-001).
    /// Quien ya lo es (por esta conversión o porque el tercero ya tenía el rol) recibe 422 <c>crm.prospecto.ya_es_cliente</c>.
    /// </summary>
    public Task<Resultado<ProspectoDto>> ConvertirAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var actual = await CargarAsync(sesion, id, await apoyo.PuedeVerTodasAsync(ct), bloquear: true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<ProspectoDto>(ErroresCrm.NoExiste("Prospecto"));
                }

                var rolesActuales = await roles.RolesAsync(sesion.EmpresaId, id, ct);
                if (rolesActuales is null)
                {
                    return Resultado.Fallo<ProspectoDto>(ErroresCrm.NoExiste("Prospecto"));
                }

                if (actual.ConvertidoEn is not null || rolesActuales.Contains(ReglasDeProspectos.RolCliente))
                {
                    return Resultado.Fallo<ProspectoDto>(ErroresCrm.ProspectoYaEsCliente());
                }

                var agregado = await roles.AgregarRolAsync(sesion.EmpresaId, id, ReglasDeProspectos.RolCliente, ct);
                if (!agregado.EsCorrecto)
                {
                    return Resultado.Fallo<ProspectoDto>(agregado.Error!);
                }

                var filas = await sql.EjecutarAsync(
                    "UPDATE crm_prospecto_dato SET convertido_en = @ahora, convertido_por = @u, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 "
                    + "WHERE tercero_id = @id AND empresa_id = @e AND sucursal_id = @sucursal AND version = @v",
                    ct, [.. Utiles.Origen(sesion, reloj.Ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@sucursal", actual.SucursalId), ("@v", actual.Version)]);
                if (filas != 1)
                {
                    return Resultado.Fallo<ProspectoDto>(ErroresCrm.VersionObsoleta());
                }

                var nueva = (await CargarAsync(sesion, id, verTodas: true, bloquear: false, ct))!;
                await registro.BitacoraAsync(
                    "crm_prospecto_dato", id, "conversion", new Dictionary<string, object?> { ["roles"] = rolesActuales },
                    new Dictionary<string, object?> { ["roles"] = agregado.Valor, ["convertidoPor"] = sesion.UsuarioId }, ct);
                await registro.EventoAsync(sesion.EmpresaId, nueva.SucursalId, EventosDeCrm.ProspectoConvertido, nueva, actual.Version, ct);
                return Resultado.Correcto(await ComoDtoAsync(sesion, nueva, ct));
            },
            cancelacion);
    }
}
