using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>Un contacto (FR-TER-003). Son datos personales (§9); <c>consentimientoEn</c> lo fija el servidor cuando <c>consentimientoComunicaciones</c> cambia.</summary>
public sealed record ContactoDto(
    Guid Id,
    string Nombre,
    string? Puesto,
    string? Telefono,
    string? TelefonoAlterno,
    string? Correo,
    string? PreferenciaContacto,
    bool EsPrincipal,
    bool ConsentimientoComunicaciones,
    DateTimeOffset? ConsentimientoEn,
    bool Activo,
    int Version);

public sealed record PeticionDeContacto(
    string? Nombre,
    string? Puesto,
    string? Telefono,
    string? TelefonoAlterno,
    string? Correo,
    string? PreferenciaContacto,
    bool? EsPrincipal,
    bool? ConsentimientoComunicaciones,
    int? Version,
    [property: System.Text.Json.Serialization.JsonIgnore] IReadOnlySet<string>? Presentes = null);

public sealed record DireccionDto(
    Guid Id,
    string Tipo,
    string? Calle,
    string? NumeroExterior,
    string? NumeroInterior,
    string? Colonia,
    string? Municipio,
    string? Estado,
    string? CodigoPostal,
    string? Pais,
    string? Referencias,
    bool Activo,
    int Version);

public sealed record PeticionDeDireccion(
    string? Tipo,
    string? Calle,
    string? NumeroExterior,
    string? NumeroInterior,
    string? Colonia,
    string? Municipio,
    string? Estado,
    string? CodigoPostal,
    string? Pais,
    string? Referencias,
    int? Version,
    [property: System.Text.Json.Serialization.JsonIgnore] IReadOnlySet<string>? Presentes = null);

/// <summary>
/// Contactos y direcciones de un tercero (SPEC-TER-001 §5.1; FR-TER-003, 004). El tercero va en la ruta y debe ser de la empresa. Un solo contacto
/// principal: al marcar uno, el anterior deja de serlo automáticamente (DEC-116 punto 16). El borrado es lógico.
/// </summary>
public sealed class AdministrarContactosYDirecciones(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores, IPermisos permisos)
{
    /// <summary>Escribir contactos y direcciones pide el permiso limitado o el completo: quien tiene <c>editar</c> ya podía (copias de rol anteriores).</summary>
    private async Task<bool> PuedeEditarContactosAsync(CancellationToken ct) =>
        await permisos.TieneAsync(PermisosDeTerceros.TerceroEditarContacto, ct) || await permisos.TieneAsync(PermisosDeTerceros.TerceroEditar, ct);

    private const string SeleccionDeContacto =
        "SELECT id, nombre, puesto, telefono, telefono_alterno, correo, preferencia_contacto, es_principal, consentimiento_comunicaciones, consentimiento_en, activo, version FROM ter_contacto WHERE empresa_id = @e AND tercero_id = @t";

    private const string SeleccionDeDireccion =
        "SELECT id, tipo, calle, numero_exterior, numero_interior, colonia, municipio, estado, codigo_postal, pais, referencias, activo, version FROM ter_direccion WHERE empresa_id = @e AND tercero_id = @t";

    private static ContactoDto MapaContacto(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), Lectura.TextoONulo(l, 2), Lectura.TextoONulo(l, 3), Lectura.TextoONulo(l, 4), Lectura.TextoONulo(l, 5), Lectura.TextoONulo(l, 6), l.GetBoolean(7),
        l.GetBoolean(8), ComandosSql.FechaONula(l, 9), l.GetBoolean(10), l.GetInt32(11));

    private static DireccionDto MapaDireccion(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), Lectura.TextoONulo(l, 2), Lectura.TextoONulo(l, 3), Lectura.TextoONulo(l, 4), Lectura.TextoONulo(l, 5), Lectura.TextoONulo(l, 6),
        Lectura.TextoONulo(l, 7), Lectura.TextoONulo(l, 8), Lectura.TextoONulo(l, 9), Lectura.TextoONulo(l, 10), l.GetBoolean(11), l.GetInt32(12));

    private async Task<bool> ExisteTerceroAsync(Guid empresaId, Guid terceroId, bool bloquear, CancellationToken ct) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM ter_tercero WHERE id = @i AND empresa_id = @e" + (bloquear ? " FOR UPDATE" : string.Empty), ct, ("@i", terceroId), ("@e", empresaId)) > 0;

    // ---------- contactos ----------

    public async Task<Resultado<PaginaDeDatos<ContactoDto>>> ListarContactosAsync(SesionActual sesion, Guid terceroId, bool? activo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await ExisteTerceroAsync(sesion.EmpresaId, terceroId, false, cancelacion))
        {
            return Resultado.Fallo<PaginaDeDatos<ContactoDto>>(ErroresTerceros.NoExiste("Tercero"));
        }

        const string Filtro = " AND (@a IS NULL OR activo = @a)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@t", terceroId), ("@a", activo) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM ter_contacto WHERE empresa_id = @e AND tercero_id = @t" + Filtro, cancelacion, p);
        var datos = await sql.ListarAsync(SeleccionDeContacto + Filtro + " ORDER BY es_principal DESC, nombre, id LIMIT @n OFFSET @s", MapaContacto, cancelacion, [.. p, ("@n", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<ContactoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<ContactoDto>> CrearContactoAsync(SesionActual sesion, Guid terceroId, PeticionDeContacto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        // Antes de leer la ficha: sin permiso no se revela si el tercero existe (SPEC-TER-001 §5.2; DEC-219 H-29 A).
        if (!await PuedeEditarContactosAsync(cancelacion))
        {
            return Resultado.Fallo<ContactoDto>(ErroresTerceros.PermisoDeContactosDenegado());
        }

        return await operacion.EjecutarAsync(
            async ct =>
            {
                if (!await ExisteTerceroAsync(sesion.EmpresaId, terceroId, true, ct))
                {
                    return Resultado.Fallo<ContactoDto>(ErroresTerceros.NoExiste("Tercero"));
                }

                var errores = new List<DetalleError>();
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var puesto = Validacion.TextoOpcional("puesto", datos.Puesto, 100, errores);
                var telefono = Validacion.TextoOpcional("telefono", datos.Telefono, 30, errores);
                var alterno = Validacion.TextoOpcional("telefonoAlterno", datos.TelefonoAlterno, 30, errores);
                var correo = Validacion.TextoOpcional("correo", datos.Correo, 200, errores);
                var preferencia = Validacion.TextoOpcional("preferenciaContacto", datos.PreferenciaContacto, 100, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ContactoDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                if (telefono is null && correo is null)
                {
                    return Resultado.Fallo<ContactoDto>(ErroresTerceros.ContactoSinMedio());
                }

                var ahora = reloj.Ahora;
                var origen = Utiles.Origen(sesion, ahora);
                var principal = datos.EsPrincipal ?? false;
                if (principal)
                {
                    await QuitarPrincipalAsync(sesion, terceroId, null, origen, ct);
                }

                var consentimiento = datos.ConsentimientoComunicaciones ?? false;
                var id = identificadores.Nuevo();
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, puesto, telefono, telefono_alterno, correo, preferencia_contacto, es_principal, consentimiento_comunicaciones, consentimiento_en, activo, "
                    + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @t, @n, @pu, @te, @ta, @co, @pr, @pri, @cc, @ce, 1, " + Utiles.ValoresDeCreacion + ")",
                    ct, origen.Con(
                        ("@id", id), ("@e", sesion.EmpresaId), ("@t", terceroId), ("@n", nombre), ("@pu", puesto), ("@te", telefono), ("@ta", alterno), ("@co", correo), ("@pr", preferencia),
                        ("@pri", principal), ("@cc", consentimiento), ("@ce", consentimiento ? Utiles.Truncar(ahora) : null)));
                var creado = (await sql.ListarAsync(SeleccionDeContacto + " AND id = @i", MapaContacto, ct, ("@e", sesion.EmpresaId), ("@t", terceroId), ("@i", id)))[0];
                await registro.BitacoraAsync("ter_contacto", id, "alta", null, FotoContacto(creado, terceroId), ct);
                await AdministrarTerceros.AvisarCambioAsync(sql, registro, sesion, terceroId, ahora, ct);
                return Resultado.Correcto(creado);
            },
            cancelacion);
    }

    public async Task<Resultado<ContactoDto>> EditarContactoAsync(SesionActual sesion, Guid terceroId, Guid id, PeticionDeContacto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        // Antes de leer la ficha: sin permiso no se revela si el tercero existe (SPEC-TER-001 §5.2; DEC-219 H-29 A).
        if (!await PuedeEditarContactosAsync(cancelacion))
        {
            return Resultado.Fallo<ContactoDto>(ErroresTerceros.PermisoDeContactosDenegado());
        }

        return await operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<ContactoDto>(ErroresTerceros.DatoInvalido("version", "Es obligatoria."));
                }

                if (!await ExisteTerceroAsync(sesion.EmpresaId, terceroId, true, ct))
                {
                    return Resultado.Fallo<ContactoDto>(ErroresTerceros.NoExiste("Tercero"));
                }

                var actual = await sql.PrimeroAsync(SeleccionDeContacto + " AND id = @i FOR UPDATE", MapaContacto, ct, ("@e", sesion.EmpresaId), ("@t", terceroId), ("@i", id));
                if (actual is null)
                {
                    return Resultado.Fallo<ContactoDto>(ErroresTerceros.NoExiste("Contacto"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ContactoDto>(ErroresTerceros.VersionObsoleta("Contacto"));
                }

                var errores = new List<DetalleError>();
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var puesto = Utiles.Presente(datos.Presentes, "puesto") || datos.Puesto is not null ? Validacion.TextoOpcional("puesto", datos.Puesto, 100, errores) : actual.Puesto;
                var telefono = Utiles.Presente(datos.Presentes, "telefono") || datos.Telefono is not null ? Validacion.TextoOpcional("telefono", datos.Telefono, 30, errores) : actual.Telefono;
                var alterno = Utiles.Presente(datos.Presentes, "telefonoAlterno") || datos.TelefonoAlterno is not null ? Validacion.TextoOpcional("telefonoAlterno", datos.TelefonoAlterno, 30, errores) : actual.TelefonoAlterno;
                var correo = Utiles.Presente(datos.Presentes, "correo") || datos.Correo is not null ? Validacion.TextoOpcional("correo", datos.Correo, 200, errores) : actual.Correo;
                var preferencia = Utiles.Presente(datos.Presentes, "preferenciaContacto") || datos.PreferenciaContacto is not null ? Validacion.TextoOpcional("preferenciaContacto", datos.PreferenciaContacto, 100, errores) : actual.PreferenciaContacto;
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ContactoDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                if (telefono is null && correo is null)
                {
                    return Resultado.Fallo<ContactoDto>(ErroresTerceros.ContactoSinMedio());
                }

                var ahora = reloj.Ahora;
                var origen = Utiles.Origen(sesion, ahora);
                var principal = (datos.EsPrincipal ?? actual.EsPrincipal) && actual.Activo;
                if (principal && !actual.EsPrincipal)
                {
                    await QuitarPrincipalAsync(sesion, terceroId, id, origen, ct);
                }

                var consentimiento = datos.ConsentimientoComunicaciones ?? actual.ConsentimientoComunicaciones;
                var consentimientoEn = consentimiento != actual.ConsentimientoComunicaciones ? Utiles.Truncar(ahora) : actual.ConsentimientoEn;
                _ = await sql.EjecutarAsync(
                    "UPDATE ter_contacto SET nombre = @n, puesto = @pu, telefono = @te, telefono_alterno = @ta, correo = @co, preferencia_contacto = @pr, es_principal = @pri, "
                    + "consentimiento_comunicaciones = @cc, consentimiento_en = @ce, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                    ct, origen.Con(
                        ("@n", nombre), ("@pu", puesto), ("@te", telefono), ("@ta", alterno), ("@co", correo), ("@pr", preferencia), ("@pri", principal), ("@cc", consentimiento),
                        ("@ce", consentimientoEn), ("@id", id), ("@e", sesion.EmpresaId)));
                var cambiado = (await sql.ListarAsync(SeleccionDeContacto + " AND id = @i", MapaContacto, ct, ("@e", sesion.EmpresaId), ("@t", terceroId), ("@i", id)))[0];
                var (antes, despues) = RegistroDeCambios.Diferencia(FotoContacto(actual, terceroId), FotoContacto(cambiado, terceroId));
                await registro.BitacoraAsync("ter_contacto", id, "cambio", antes, despues, ct);
                await AdministrarTerceros.AvisarCambioAsync(sql, registro, sesion, terceroId, ahora, ct);
                return Resultado.Correcto(cambiado);
            },
            cancelacion);
    }

    public async Task<Resultado> EliminarContactoAsync(SesionActual sesion, Guid terceroId, Guid id, int? version, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        // Antes de leer la ficha: sin permiso no se revela si el tercero existe (SPEC-TER-001 §5.2; DEC-219 H-29 A).
        if (!await PuedeEditarContactosAsync(cancelacion))
        {
            return Resultado.Fallo(ErroresTerceros.PermisoDeContactosDenegado());
        }

        return await operacion.EjecutarAsync(
            async ct =>
            {
                if (version is null)
                {
                    return Resultado.Fallo(ErroresTerceros.DatoInvalido("version", "Es obligatoria (?version=)."));
                }

                if (!await ExisteTerceroAsync(sesion.EmpresaId, terceroId, true, ct))
                {
                    return Resultado.Fallo(ErroresTerceros.NoExiste("Tercero"));
                }

                var actual = await sql.PrimeroAsync(SeleccionDeContacto + " AND id = @i FOR UPDATE", MapaContacto, ct, ("@e", sesion.EmpresaId), ("@t", terceroId), ("@i", id));
                if (actual is null)
                {
                    return Resultado.Fallo(ErroresTerceros.NoExiste("Contacto"));
                }

                if (actual.Version != version)
                {
                    return Resultado.Fallo(ErroresTerceros.VersionObsoleta("Contacto"));
                }

                var ahora = reloj.Ahora;
                _ = await sql.EjecutarAsync(
                    $"UPDATE ter_contacto SET activo = 0, es_principal = 0, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, Utiles.Origen(sesion, ahora).Con(("@id", id), ("@e", sesion.EmpresaId)));
                await registro.BitacoraAsync(
                    "ter_contacto", id, "baja", new Dictionary<string, object?> { ["activo"] = true, ["terceroId"] = terceroId }, new Dictionary<string, object?> { ["activo"] = false }, ct);
                await AdministrarTerceros.AvisarCambioAsync(sql, registro, sesion, terceroId, ahora, ct);
                return Resultado.Correcto();
            },
            cancelacion);
    }

    private async Task QuitarPrincipalAsync(SesionActual sesion, Guid terceroId, Guid? salvo, (string, object?)[] origen, CancellationToken ct)
    {
        var anteriores = await sql.ListarAsync(
            "SELECT id FROM ter_contacto WHERE tercero_id = @t AND es_principal = 1 AND activo = 1 AND (@s IS NULL OR id <> @s) AND empresa_id = @e", l => l.GetGuid(0), ct, ("@t", terceroId), ("@s", salvo), ("@e", sesion.EmpresaId));
        foreach (var anterior in anteriores)
        {
            _ = await sql.EjecutarAsync($"UPDATE ter_contacto SET es_principal = 0, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, origen.Con(("@id", anterior), ("@e", sesion.EmpresaId)));
            await registro.BitacoraAsync(
                "ter_contacto", anterior, "cambio", new Dictionary<string, object?> { ["esPrincipal"] = true, ["terceroId"] = terceroId }, new Dictionary<string, object?> { ["esPrincipal"] = false }, ct);
        }
    }

    /// <summary>Marca opaca de un dato personal: dice si cambió sin guardar su valor.</summary>
    private static string? Marca(string? valor) =>
        valor is null ? null : "[dato personal " + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(valor)))[..8] + "]";

    // La bitácora no repite los datos personales: del teléfono y del correo anota que cambiaron, no su valor (§9).
    internal static Dictionary<string, object?> FotoContacto(ContactoDto c, Guid terceroId) => new()
    {
        ["terceroId"] = terceroId,
        ["nombre"] = c.Nombre,
        ["puesto"] = c.Puesto,
        ["telefono"] = Marca(c.Telefono),
        ["telefonoAlterno"] = Marca(c.TelefonoAlterno),
        ["correo"] = Marca(c.Correo),
        ["preferenciaContacto"] = c.PreferenciaContacto,
        ["esPrincipal"] = c.EsPrincipal,
        ["consentimientoComunicaciones"] = c.ConsentimientoComunicaciones,
        ["activo"] = c.Activo,
    };

    // ---------- direcciones ----------

    public async Task<Resultado<PaginaDeDatos<DireccionDto>>> ListarDireccionesAsync(SesionActual sesion, Guid terceroId, bool? activo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await ExisteTerceroAsync(sesion.EmpresaId, terceroId, false, cancelacion))
        {
            return Resultado.Fallo<PaginaDeDatos<DireccionDto>>(ErroresTerceros.NoExiste("Tercero"));
        }

        const string Filtro = " AND (@a IS NULL OR activo = @a)";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@t", terceroId), ("@a", activo) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM ter_direccion WHERE empresa_id = @e AND tercero_id = @t" + Filtro, cancelacion, p);
        var datos = await sql.ListarAsync(SeleccionDeDireccion + Filtro + " ORDER BY tipo, id LIMIT @n OFFSET @s", MapaDireccion, cancelacion, [.. p, ("@n", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<DireccionDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<DireccionDto>> CrearDireccionAsync(SesionActual sesion, Guid terceroId, PeticionDeDireccion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        // Antes de leer la ficha: sin permiso no se revela si el tercero existe (SPEC-TER-001 §5.2; DEC-219 H-29 A).
        if (!await PuedeEditarContactosAsync(cancelacion))
        {
            return Resultado.Fallo<DireccionDto>(ErroresTerceros.PermisoDeContactosDenegado());
        }

        return await operacion.EjecutarAsync(
            async ct =>
            {
                if (!await ExisteTerceroAsync(sesion.EmpresaId, terceroId, true, ct))
                {
                    return Resultado.Fallo<DireccionDto>(ErroresTerceros.NoExiste("Tercero"));
                }

                if (datos.Tipo is not ("fiscal" or "entrega" or "cobranza"))
                {
                    return Resultado.Fallo<DireccionDto>(ErroresTerceros.DireccionTipoNoValido());
                }

                var errores = new List<DetalleError>();
                var campos = Campos(datos, null, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<DireccionDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                var ahora = reloj.Ahora;
                var id = identificadores.Nuevo();
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ter_direccion (id, empresa_id, tercero_id, tipo, calle, numero_exterior, numero_interior, colonia, municipio, estado, codigo_postal, pais, referencias, activo, "
                    + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @t, @tipo, @ca, @ne, @ni, @co, @mu, @es, @cp, @pa, @re, 1, " + Utiles.ValoresDeCreacion + ")",
                    ct, Utiles.Origen(sesion, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@t", terceroId), ("@tipo", datos.Tipo)).Con(campos));
                var creada = (await sql.ListarAsync(SeleccionDeDireccion + " AND id = @i", MapaDireccion, ct, ("@e", sesion.EmpresaId), ("@t", terceroId), ("@i", id)))[0];
                await registro.BitacoraAsync("ter_direccion", id, "alta", null, FotoDireccion(creada, terceroId), ct);
                await AdministrarTerceros.AvisarCambioAsync(sql, registro, sesion, terceroId, ahora, ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public async Task<Resultado<DireccionDto>> EditarDireccionAsync(SesionActual sesion, Guid terceroId, Guid id, PeticionDeDireccion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        // Antes de leer la ficha: sin permiso no se revela si el tercero existe (SPEC-TER-001 §5.2; DEC-219 H-29 A).
        if (!await PuedeEditarContactosAsync(cancelacion))
        {
            return Resultado.Fallo<DireccionDto>(ErroresTerceros.PermisoDeContactosDenegado());
        }

        return await operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<DireccionDto>(ErroresTerceros.DatoInvalido("version", "Es obligatoria."));
                }

                if (!await ExisteTerceroAsync(sesion.EmpresaId, terceroId, true, ct))
                {
                    return Resultado.Fallo<DireccionDto>(ErroresTerceros.NoExiste("Tercero"));
                }

                var actual = await sql.PrimeroAsync(SeleccionDeDireccion + " AND id = @i FOR UPDATE", MapaDireccion, ct, ("@e", sesion.EmpresaId), ("@t", terceroId), ("@i", id));
                if (actual is null)
                {
                    return Resultado.Fallo<DireccionDto>(ErroresTerceros.NoExiste("Dirección"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<DireccionDto>(ErroresTerceros.VersionObsoleta("Dirección"));
                }

                if (datos.Tipo is not null and not ("fiscal" or "entrega" or "cobranza"))
                {
                    return Resultado.Fallo<DireccionDto>(ErroresTerceros.DireccionTipoNoValido());
                }

                var errores = new List<DetalleError>();
                var campos = Campos(datos, actual, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<DireccionDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                var ahora = reloj.Ahora;
                _ = await sql.EjecutarAsync(
                    "UPDATE ter_direccion SET tipo = @tipo, calle = @ca, numero_exterior = @ne, numero_interior = @ni, colonia = @co, municipio = @mu, estado = @es, codigo_postal = @cp, pais = @pa, "
                    + "referencias = @re, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                    ct, Utiles.Origen(sesion, ahora).Con(("@tipo", datos.Tipo ?? actual.Tipo), ("@id", id), ("@e", sesion.EmpresaId)).Con(campos));
                var cambiada = (await sql.ListarAsync(SeleccionDeDireccion + " AND id = @i", MapaDireccion, ct, ("@e", sesion.EmpresaId), ("@t", terceroId), ("@i", id)))[0];
                var (antes, despues) = RegistroDeCambios.Diferencia(FotoDireccion(actual, terceroId), FotoDireccion(cambiada, terceroId));
                await registro.BitacoraAsync("ter_direccion", id, "cambio", antes, despues, ct);
                await AdministrarTerceros.AvisarCambioAsync(sql, registro, sesion, terceroId, ahora, ct);
                return Resultado.Correcto(cambiada);
            },
            cancelacion);
    }

    public async Task<Resultado> EliminarDireccionAsync(SesionActual sesion, Guid terceroId, Guid id, int? version, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        // Antes de leer la ficha: sin permiso no se revela si el tercero existe (SPEC-TER-001 §5.2; DEC-219 H-29 A).
        if (!await PuedeEditarContactosAsync(cancelacion))
        {
            return Resultado.Fallo(ErroresTerceros.PermisoDeContactosDenegado());
        }

        return await operacion.EjecutarAsync(
            async ct =>
            {
                if (version is null)
                {
                    return Resultado.Fallo(ErroresTerceros.DatoInvalido("version", "Es obligatoria (?version=)."));
                }

                if (!await ExisteTerceroAsync(sesion.EmpresaId, terceroId, true, ct))
                {
                    return Resultado.Fallo(ErroresTerceros.NoExiste("Tercero"));
                }

                var actual = await sql.PrimeroAsync(SeleccionDeDireccion + " AND id = @i FOR UPDATE", MapaDireccion, ct, ("@e", sesion.EmpresaId), ("@t", terceroId), ("@i", id));
                if (actual is null)
                {
                    return Resultado.Fallo(ErroresTerceros.NoExiste("Dirección"));
                }

                if (actual.Version != version)
                {
                    return Resultado.Fallo(ErroresTerceros.VersionObsoleta("Dirección"));
                }

                var ahora = reloj.Ahora;
                _ = await sql.EjecutarAsync($"UPDATE ter_direccion SET activo = 0, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, Utiles.Origen(sesion, ahora).Con(("@id", id), ("@e", sesion.EmpresaId)));
                await registro.BitacoraAsync(
                    "ter_direccion", id, "baja", new Dictionary<string, object?> { ["activo"] = true, ["terceroId"] = terceroId }, new Dictionary<string, object?> { ["activo"] = false }, ct);
                await AdministrarTerceros.AvisarCambioAsync(sql, registro, sesion, terceroId, ahora, ct);
                return Resultado.Correcto();
            },
            cancelacion);
    }

    private static (string, object?)[] Campos(PeticionDeDireccion d, DireccionDto? actual, List<DetalleError> errores)
    {
        string? Campo(string nombre, string? nuevo, string? anterior, int maximo) =>
            Utiles.Presente(d.Presentes, nombre) || nuevo is not null ? Validacion.TextoOpcional(nombre, nuevo, maximo, errores) : anterior;
        return
        [
            ("@ca", Campo("calle", d.Calle, actual?.Calle, 200)),
            ("@ne", Campo("numeroExterior", d.NumeroExterior, actual?.NumeroExterior, 30)),
            ("@ni", Campo("numeroInterior", d.NumeroInterior, actual?.NumeroInterior, 30)),
            ("@co", Campo("colonia", d.Colonia, actual?.Colonia, 100)),
            ("@mu", Campo("municipio", d.Municipio, actual?.Municipio, 100)),
            ("@es", Campo("estado", d.Estado, actual?.Estado, 100)),
            ("@cp", Campo("codigoPostal", d.CodigoPostal, actual?.CodigoPostal, 10)),
            ("@pa", Campo("pais", d.Pais, actual?.Pais, 100)),
            ("@re", Campo("referencias", d.Referencias, actual?.Referencias, 500)),
        ];
    }

    internal static Dictionary<string, object?> FotoDireccion(DireccionDto d, Guid terceroId) => new()
    {
        ["terceroId"] = terceroId,
        ["tipo"] = d.Tipo,
        ["calle"] = d.Calle,
        ["numeroExterior"] = d.NumeroExterior,
        ["numeroInterior"] = d.NumeroInterior,
        ["colonia"] = d.Colonia,
        ["municipio"] = d.Municipio,
        ["estado"] = d.Estado,
        ["codigoPostal"] = d.CodigoPostal,
        ["pais"] = d.Pais,
        ["referencias"] = d.Referencias,
        ["activo"] = d.Activo,
    };
}
