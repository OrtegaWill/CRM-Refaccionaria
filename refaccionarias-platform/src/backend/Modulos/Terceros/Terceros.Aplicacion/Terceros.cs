using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

public sealed record ContactoPrincipalDto(Guid Id, string Nombre, string? Telefono);

/// <summary>Un tercero (SPEC-TER-001 §5.1). <c>Incompleto</c> lo calcula el servidor: una alta rápida lo deja en verdadero hasta que se confirma el tipo de persona.</summary>
public sealed record TerceroDto(
    Guid Id,
    string TipoPersona,
    string Nombre,
    string? NombreComercial,
    string? IdentificadorFiscal,
    Guid? ClasificacionId,
    string Estado,
    bool BloqueadoVentas,
    bool BloqueadoCompras,
    bool EsPublicoGeneral,
    bool Incompleto,
    IReadOnlyList<string> Roles,
    ContactoPrincipalDto? ContactoPrincipal,
    int Version,
    DateTimeOffset CreadoEn,
    string? ClaveExterna);

/// <summary>Cuerpo del alta y del cambio. Alta rápida: basta <c>nombre</c> y <c>telefono</c>. En el cambio, un campo ausente no cambia.</summary>
public sealed record PeticionDeTercero(
    string? TipoPersona,
    string? Nombre,
    string? NombreComercial,
    string? IdentificadorFiscal,
    Guid? ClasificacionId,
    IReadOnlyList<string>? Roles,
    string? Telefono,
    bool? ConfirmaDistinto,
    int? Version,
    [property: System.Text.Json.Serialization.JsonIgnore] IReadOnlySet<string>? Presentes = null);

public sealed record PeticionDeRol(string? Rol, int? Version);

public sealed record PeticionDeEstadoDeTercero(string? Motivo, int? Version);

public sealed record PeticionDeBloqueo(bool? BloqueadoVentas, bool? BloqueadoCompras, string? Motivo, int? Version);

public sealed record PeticionDeDuplicados(string? Nombre, string? IdentificadorFiscal, string? Telefono, Guid? ExcluirId);

public sealed record TerceroDeCoincidencia(Guid Id, string Nombre, string? IdentificadorFiscal, IReadOnlyList<string> Roles, string Estado);

public sealed record CoincidenciaDto(TerceroDeCoincidencia Tercero, IReadOnlyList<string> Criterios);

public sealed record ResultadoDeDuplicados(IReadOnlyList<CoincidenciaDto> Coincidencias);

public sealed record FiltroDeTerceros(string? Texto, string? Rol, string? Estado, Guid? ClasificacionId, bool? Incompleto, bool? Bloqueado);

/// <summary>Lee terceros con sus roles y su contacto principal.</summary>
internal sealed class LectorDeTerceros(ComandosSql sql)
{
    public const string Columnas =
        "t.id, t.tipo_persona, t.nombre, t.nombre_comercial, t.identificador_fiscal, t.clasificacion_id, t.estado, t.bloqueado_ventas, t.bloqueado_compras, t.es_publico_general, t.incompleto, t.version, t.creado_en, t.clave_externa";

    private sealed record Fila(
        Guid Id, string Tipo, string Nombre, string? Comercial, string? Identificador, Guid? Clasificacion, string Estado, bool BloqueoVentas, bool BloqueoCompras, bool Publico,
        bool Incompleto, int Version, DateTimeOffset CreadoEn, string? ClaveExterna);

    private static Fila Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), Lectura.TextoONulo(l, 3), Lectura.TextoONulo(l, 4), Lectura.GuidONulo(l, 5), l.GetString(6), l.GetBoolean(7), l.GetBoolean(8),
        l.GetBoolean(9), l.GetBoolean(10), l.GetInt32(11), ComandosSql.Fecha(l, 12), Lectura.TextoONulo(l, 13));

    public async Task<IReadOnlyList<TerceroDto>> CargarAsync(Guid empresaId, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var lista = Utiles.ListaDeParametros("@i", ids.Count);
        var parametros = Utiles.Parametros("@i", ids);
        var filas = (await sql.ListarAsync(
            $"SELECT {Columnas} FROM ter_tercero t WHERE t.empresa_id = @e AND t.id IN ({lista})", Mapa, ct, [("@e", empresaId), .. parametros])).ToDictionary(f => f.Id);
        var roles = (await sql.ListarAsync(
            $"SELECT tercero_id, rol FROM ter_tercero_rol WHERE empresa_id = @e AND tercero_id IN ({lista}) ORDER BY rol", l => (Tercero: l.GetGuid(0), Rol: l.GetString(1)), ct, [("@e", empresaId), .. parametros]))
            .ToLookup(x => x.Tercero, x => x.Rol);
        var principales = (await sql.ListarAsync(
            $"SELECT tercero_id, id, nombre, telefono FROM ter_contacto WHERE empresa_id = @e AND tercero_id IN ({lista}) AND es_principal = 1 AND activo = 1",
            l => (Tercero: l.GetGuid(0), Dto: new ContactoPrincipalDto(l.GetGuid(1), l.GetString(2), Lectura.TextoONulo(l, 3))), ct, [("@e", empresaId), .. parametros]))
            .ToDictionary(x => x.Tercero, x => x.Dto);
        var resultado = new List<TerceroDto>(ids.Count);
        foreach (var id in ids)
        {
            if (filas.TryGetValue(id, out var f))
            {
                resultado.Add(new TerceroDto(
                    f.Id, f.Tipo, f.Nombre, f.Comercial, f.Identificador, f.Clasificacion, f.Estado, f.BloqueoVentas, f.BloqueoCompras, f.Publico, f.Incompleto, [.. roles[id]],
                    principales.GetValueOrDefault(id), f.Version, f.CreadoEn, f.ClaveExterna));
            }
        }

        return resultado;
    }

    public async Task<TerceroDto?> UnoAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        await CargarAsync(empresaId, [id], ct) is { Count: > 0 } lista ? lista[0] : null;
}

/// <summary>Busca terceros que parecen el mismo (SPEC-TER-001 §6.1): identificador fiscal exacto, teléfono exacto y nombre parecido.</summary>
public sealed class BuscadorDeDuplicados(ComandosSql sql, IEnumerable<IIdentificadoresGenericos> genericos)
{
    private const int LoteDeCandidatos = 5_000;

    public bool EsGenerico(string identificador) => genericos.Any(g => g.EsGenerico(identificador));

    public async Task<IReadOnlyList<CoincidenciaDto>> BuscarAsync(Guid empresaId, string? nombre, string? identificadorFiscal, string? telefono, Guid? excluirId, CancellationToken ct)
    {
        var criterios = new Dictionary<Guid, List<string>>();
        void Anotar(Guid id, string criterio)
        {
            if (id == excluirId)
            {
                return;
            }

            if (!criterios.TryGetValue(id, out var lista))
            {
                criterios[id] = lista = [];
            }

            if (!lista.Contains(criterio))
            {
                lista.Add(criterio);
            }
        }

        var identificador = Validacion.IdentificadorFiscal(identificadorFiscal);
        if (identificador is not null && !EsGenerico(identificador))
        {
            foreach (var id in await sql.ListarAsync(
                "SELECT id FROM ter_tercero WHERE empresa_id = @e AND identificador_fiscal_clave = @i", l => l.GetGuid(0), ct, ("@e", empresaId), ("@i", identificador)))
            {
                Anotar(id, "identificadorFiscal");
            }
        }

        if (!string.IsNullOrWhiteSpace(telefono))
        {
            foreach (var id in await sql.ListarAsync(
                "SELECT DISTINCT tercero_id FROM ter_contacto WHERE empresa_id = @e AND activo = 1 AND (telefono = @t OR telefono_alterno = @t)", l => l.GetGuid(0), ct, ("@e", empresaId), ("@t", telefono.Trim())))
            {
                Anotar(id, "telefono");
            }
        }

        var normalizado = TextoDeBusqueda.Normalizar(nombre);
        if (normalizado.Length > 0)
        {
            // Todos los candidatos, por lotes con cursor (longitud, id): ninguno se pierde por un tope (SPEC-TER-001 §14.9).
            var maximo = normalizado.Length + 1;
            var (largo, ultimo) = (normalizado.Length - 1, Guid.Empty);
            while (true)
            {
                var lote = await sql.ListarAsync(
                    "SELECT id, longitud_busqueda, nombre_busqueda FROM ter_tercero WHERE empresa_id = @e AND longitud_busqueda <= @max "
                    + $"AND (longitud_busqueda > @l OR (longitud_busqueda = @l AND id > @u)) ORDER BY longitud_busqueda, id LIMIT {LoteDeCandidatos}",
                    l => (Id: l.GetGuid(0), Largo: Convert.ToInt32(l.GetValue(1), System.Globalization.CultureInfo.InvariantCulture), Nombre: l.GetString(2)), ct,
                    ("@e", empresaId), ("@max", maximo), ("@l", largo), ("@u", ultimo));
                foreach (var (id, _, candidato) in lote)
                {
                    if (TextoDeBusqueda.DiferenAComoMucho1(normalizado, candidato))
                    {
                        Anotar(id, "nombre");
                    }
                }

                if (lote.Count < LoteDeCandidatos)
                {
                    break;
                }

                (largo, ultimo) = (lote[^1].Largo, lote[^1].Id);
            }
        }

        if (criterios.Count == 0)
        {
            return [];
        }

        var detalle = await sql.ListarAsync(
            $"SELECT id, nombre, identificador_fiscal, estado FROM ter_tercero WHERE empresa_id = @e AND id IN ({Utiles.ListaDeParametros("@i", criterios.Count)})",
            l => (Id: l.GetGuid(0), Nombre: l.GetString(1), Identificador: Lectura.TextoONulo(l, 2), Estado: l.GetString(3)), ct, [("@e", empresaId), .. Utiles.Parametros("@i", criterios.Keys)]);
        var roles = (await sql.ListarAsync(
            $"SELECT tercero_id, rol FROM ter_tercero_rol WHERE empresa_id = @e AND tercero_id IN ({Utiles.ListaDeParametros("@r", criterios.Count)}) ORDER BY rol", l => (Tercero: l.GetGuid(0), Rol: l.GetString(1)), ct,
            [("@e", empresaId), .. Utiles.Parametros("@r", criterios.Keys)])).ToLookup(x => x.Tercero, x => x.Rol);
        return [.. detalle.OrderBy(d => d.Nombre, StringComparer.Ordinal).Select(d => new CoincidenciaDto(new TerceroDeCoincidencia(d.Id, d.Nombre, d.Identificador, [.. roles[d.Id]], d.Estado), criterios[d.Id]))];
    }
}

/// <summary>
/// El cliente «público en general» de cada empresa (BR-TER-005): uno por empresa, bajo una llave única. Lo crea la primera vez que se necesita,
/// con el origen de la sesión, su bitácora y el evento <c>ter.tercero.creado</c> en la misma transacción (BR-CORE-007, regla dura 11).
/// Sin sesión (solo comandos del servidor y pruebas) no hay sucursal a la que publicar: queda la bitácora, sin evento.
/// </summary>
public sealed class PublicoEnGeneral(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IContextoOperacion contexto, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public async Task<Guid> AsegurarAsync(Guid empresaId, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var existente = await sql.ListarAsync("SELECT id FROM ter_tercero WHERE empresa_id = @e AND es_publico_general = 1", l => l.GetGuid(0), ct, ("@e", empresaId));
                if (existente.Count > 0)
                {
                    return Resultado.Correcto(existente[0]);
                }

                var id = identificadores.Nuevo();
                try
                {
                    var sesion = contexto.Sesion;
                    (string, object?)[] origen = sesion is null
                        ? [("@ahora", Utiles.Truncar(reloj.Ahora)), ("@u", operacion.Auditoria.UsuarioId), ("@dsp", operacion.Auditoria.DispositivoId)]
                        : Utiles.Origen(sesion, reloj.Ahora);
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, es_publico_general, nombre_busqueda, {Utiles.ColumnasDeCreacion}) "
                        + $"VALUES (@id, @e, 'fisica', 'Público en general', 'activo', 1, 'publico en general', {Utiles.ValoresDeCreacion})",
                        ct, origen.Con(("@id", id), ("@e", empresaId)));
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, {Utiles.ColumnasDeCreacion}) VALUES (@r, @e, @id, 'cliente', @ahora, {Utiles.ValoresDeCreacion})",
                        ct, origen.Con(("@r", identificadores.Nuevo()), ("@e", empresaId), ("@id", id)));
                    var creado = (await new LectorDeTerceros(sql).UnoAsync(empresaId, id, ct))!;
                    await registro.BitacoraAsync("ter_tercero", id, "alta", null, AdministrarTerceros.Foto(creado), ct);
                    if (sesion is not null)
                    {
                        await registro.EventoAsync(sesion, EventosDeTerceros.TerceroCreado, await FotoDeRegistro.TerceroAsync(sql, empresaId, id, null, ct), ct);
                    }

                    return Resultado.Correcto(id);
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    // Otra operación lo creó entre la lectura y la escritura: vale el suyo.
                    return Resultado.Correcto(Guid.Empty);
                }
            },
            cancelacion)).Valor is { } creado && creado != Guid.Empty
            ? creado
            : (await sql.ListarAsync("SELECT id FROM ter_tercero WHERE empresa_id = @e AND es_publico_general = 1", l => l.GetGuid(0), cancelacion, ("@e", empresaId)))[0];
}

/// <summary>Alta, cambio, roles, inactivar y bloquear terceros (SPEC-TER-001 §5.1, §6, §7, §8; BR-TER-001, 002, 005; DEC-115, DEC-116).</summary>
public sealed class AdministrarTerceros(
    IConexionOperacion operacion,
    ComandosSql sql,
    RegistroDeCambios registro,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    BuscadorDeDuplicados duplicados,
    IPermisos permisos)
{
    private static readonly string[] RolesValidos = ["cliente", "proveedor", "prospecto"];
    private readonly LectorDeTerceros _lector = new(sql);

    public Task<Resultado<TerceroDto>> CrearAsync(SesionActual sesion, PeticionDeTercero datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var comercial = Validacion.TextoOpcional("nombreComercial", datos.NombreComercial, 200, errores);
                var telefono = Validacion.TextoOpcional("telefono", datos.Telefono, 30, errores);
                var identificador = Validacion.IdentificadorFiscal(datos.IdentificadorFiscal);
                if (identificador is { Length: > 20 })
                {
                    errores.Add(new DetalleError("identificadorFiscal", "No puede pasar de 20 caracteres."));
                }

                var rapida = datos.TipoPersona is null;
                if (!rapida && datos.TipoPersona is not ("fisica" or "moral"))
                {
                    errores.Add(new DetalleError("tipoPersona", "Debe ser «fisica» o «moral»."));
                }

                if (rapida && telefono is null)
                {
                    errores.Add(new DetalleError("telefono", "El alta rápida necesita nombre y teléfono (§6.2)."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TerceroDto>(ErroresTerceros.DatosInvalidos(errores));
                }

                // Sin roles en el cuerpo, la ficha nace como cliente: es lo que pide una alta de mostrador.
                var roles = (datos.Roles is { Count: > 0 } r ? r : ["cliente"]).Select(x => x.Trim()).Distinct().ToList();
                if (roles.Any(x => !RolesValidos.Contains(x)))
                {
                    return Resultado.Fallo<TerceroDto>(ErroresTerceros.RolNoValido("Debe ser «cliente», «proveedor» o «prospecto»."));
                }

                if (datos.ClasificacionId is { } clasificacion && !await ClasificacionActivaAsync(sesion.EmpresaId, clasificacion, ct))
                {
                    return Resultado.Fallo<TerceroDto>(ErroresTerceros.ClasificacionNoValida());
                }

                var clave = identificador is not null && !duplicados.EsGenerico(identificador) ? identificador : null;
                if (clave is not null && await ExistenteConIdentificadorAsync(sesion.EmpresaId, clave, ct) is { } existente)
                {
                    return Resultado.Fallo<TerceroDto>(ErroresTerceros.IdentificadorRepetido(existente));
                }

                if (datos.ConfirmaDistinto != true)
                {
                    var coincidencias = await duplicados.BuscarAsync(sesion.EmpresaId, nombre, null, telefono, null, ct);
                    if (coincidencias.Count > 0)
                    {
                        return Resultado.Fallo<TerceroDto>(ErroresTerceros.PosibleDuplicado(coincidencias));
                    }
                }

                var id = identificadores.Nuevo();
                var origen = Utiles.Origen(sesion, reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_comercial, identificador_fiscal, identificador_fiscal_clave, clasificacion_id, estado, incompleto, nombre_busqueda, "
                        + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @tp, @n, @nc, @if, @ifc, @cl, 'activo', @inc, @nb, " + Utiles.ValoresDeCreacion + ")",
                        ct,
                        origen.Con(
                            ("@id", id), ("@e", sesion.EmpresaId), ("@tp", datos.TipoPersona ?? "fisica"), ("@n", nombre), ("@nc", comercial), ("@if", identificador), ("@ifc", clave),
                            ("@cl", datos.ClasificacionId), ("@inc", rapida), ("@nb", TextoDeBusqueda.Normalizar(nombre))));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    // Dos altas simultáneas del mismo identificador: la segunda recibe conflicto y la ficha existente (§8).
                    var carrera = clave is null ? null : await ExistenteConIdentificadorAsync(sesion.EmpresaId, clave, ct);
                    return Resultado.Fallo<TerceroDto>(ErroresTerceros.IdentificadorRepetido(carrera ?? new { }));
                }

                foreach (var rol in roles)
                {
                    await InsertarRolAsync(sesion, id, rol, origen, ct);
                }

                if (telefono is not null)
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, telefono, es_principal, activo, {Utiles.ColumnasDeCreacion}) VALUES (@c, @e, @id, @n, @t, 1, 1, {Utiles.ValoresDeCreacion})",
                        ct, origen.Con(("@c", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@id", id), ("@n", nombre), ("@t", telefono)));
                }

                var creado = (await _lector.UnoAsync(sesion.EmpresaId, id, ct))!;
                await registro.BitacoraAsync("ter_tercero", id, "alta", null, Foto(creado), ct);
                await registro.EventoAsync(sesion, EventosDeTerceros.TerceroCreado, await FotoDeRegistro.TerceroAsync(sql, sesion.EmpresaId, id, null, ct), ct);
                return Resultado.Correcto(creado);
            },
            cancelacion);
    }

    public Task<Resultado<TerceroDto>> EditarAsync(SesionActual sesion, Guid id, PeticionDeTercero datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Cambiar(
            sesion, id, datos.Version, "cambio", null,
            async (actual, ct) =>
            {
                var errores = new List<DetalleError>();
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var tocaComercial = Utiles.Presente(datos.Presentes, "nombreComercial");
                var tocaIdentificador = Utiles.Presente(datos.Presentes, "identificadorFiscal");
                var comercial = tocaComercial || datos.NombreComercial is not null ? Validacion.TextoOpcional("nombreComercial", datos.NombreComercial, 200, errores) : actual.NombreComercial;
                var identificador = tocaIdentificador || datos.IdentificadorFiscal is not null ? Validacion.IdentificadorFiscal(datos.IdentificadorFiscal) : actual.IdentificadorFiscal;
                if (identificador is { Length: > 20 })
                {
                    errores.Add(new DetalleError("identificadorFiscal", "No puede pasar de 20 caracteres."));
                }

                if (datos.TipoPersona is not null and not ("fisica" or "moral"))
                {
                    errores.Add(new DetalleError("tipoPersona", "Debe ser «fisica» o «moral»."));
                }

                if (errores.Count > 0)
                {
                    return ErroresTerceros.DatosInvalidos(errores);
                }

                if (actual.EsPublicoGeneral
                    && (((tocaIdentificador || datos.IdentificadorFiscal is not null) && identificador != actual.IdentificadorFiscal) || (datos.TipoPersona is not null && datos.TipoPersona != actual.TipoPersona)))
                {
                    return ErroresTerceros.PublicoNoEditable();
                }

                var clasificacion = Utiles.Presente(datos.Presentes, "clasificacionId") ? datos.ClasificacionId : datos.ClasificacionId ?? actual.ClasificacionId;
                if (clasificacion is { } c && c != actual.ClasificacionId && !await ClasificacionActivaAsync(sesion.EmpresaId, c, ct))
                {
                    return ErroresTerceros.ClasificacionNoValida();
                }

                var clave = identificador is not null && !duplicados.EsGenerico(identificador) ? identificador : null;
                if (clave is not null && clave != actual.IdentificadorFiscal && await ExistenteConIdentificadorAsync(sesion.EmpresaId, clave, ct) is { } existente)
                {
                    return ErroresTerceros.IdentificadorRepetido(existente);
                }

                // Confirmar el tipo de persona completa la ficha de una alta rápida.
                var incompleto = datos.TipoPersona is not null ? false : actual.Incompleto;
                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE ter_tercero SET tipo_persona = @tp, nombre = @n, nombre_comercial = @nc, identificador_fiscal = @if, identificador_fiscal_clave = @ifc, clasificacion_id = @cl, "
                        + "incompleto = @inc, nombre_busqueda = @nb, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                        ct,
                        Utiles.Origen(sesion, reloj.Ahora).Con(
                            ("@tp", datos.TipoPersona ?? actual.TipoPersona), ("@n", nombre), ("@nc", comercial), ("@if", identificador), ("@ifc", clave), ("@cl", clasificacion), ("@inc", incompleto),
                            ("@nb", TextoDeBusqueda.Normalizar(nombre)), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return ErroresTerceros.IdentificadorRepetido(new { });
                }

                return null;
            },
            cancelacion);
    }

    /// <summary>Agrega un rol. El de cliente pide <c>ter.tercero.crear</c>; cualquier otro valor, <c>ter.tercero.editar</c> (DEC-219 H-28 A).</summary>
    public async Task<Resultado<TerceroDto>> AgregarRolAsync(SesionActual sesion, Guid id, PeticionDeRol datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        // Antes de leer la ficha: sin permiso no se revela si existe.
        var exigido = datos.Rol == "cliente" ? PermisosDeTerceros.TerceroCrear : PermisosDeTerceros.TerceroEditar;
        if (!await permisos.TieneAsync(exigido, cancelacion))
        {
            return Resultado.Fallo<TerceroDto>(ErroresTerceros.PermisoDeRolDenegado());
        }

        return await Cambiar(
            sesion, id, datos.Version, "rol_alta", null,
            async (actual, ct) =>
            {
                if (datos.Rol is null || !RolesValidos.Contains(datos.Rol))
                {
                    return ErroresTerceros.RolNoValido("Debe ser «cliente», «proveedor» o «prospecto».");
                }

                if (actual.EsPublicoGeneral)
                {
                    return ErroresTerceros.RolNoValido("El público en general solo admite el rol «cliente».");
                }

                if (actual.Roles.Contains(datos.Rol))
                {
                    return ErroresTerceros.RolRepetido();
                }

                await InsertarRolAsync(sesion, id, datos.Rol, Utiles.Origen(sesion, reloj.Ahora), ct);
                await TocarAsync(sesion, id, ct);
                return null;
            },
            cancelacion,
            nuevos: _ => new Dictionary<string, object?> { ["rol"] = datos.Rol });
    }

    /// <summary>Quita un rol (DEC-116 punto 15): permiso de editar y bitácora. Es la única fila que se borra: una relación, no una operación.</summary>
    public Task<Resultado<TerceroDto>> QuitarRolAsync(SesionActual sesion, Guid id, string? rol, int? version, CancellationToken cancelacion) =>
        Cambiar(
            sesion, id, version, "rol_baja", null,
            async (actual, ct) =>
            {
                if (actual.EsPublicoGeneral)
                {
                    return ErroresTerceros.PublicoProtegido("quitarle el rol");
                }

                if (rol is null || !actual.Roles.Contains(rol))
                {
                    return ErroresTerceros.RolNoAsignado();
                }

                _ = await sql.EjecutarAsync("DELETE FROM ter_tercero_rol WHERE tercero_id = @t AND rol = @r AND empresa_id = @e", ct, ("@t", id), ("@r", rol), ("@e", sesion.EmpresaId));
                await TocarAsync(sesion, id, ct);
                return null;
            },
            cancelacion,
            nuevos: _ => new Dictionary<string, object?> { ["rolQuitado"] = rol });

    public Task<Resultado<TerceroDto>> InactivarAsync(SesionActual sesion, Guid id, PeticionDeEstadoDeTercero datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return CambiarEstado(sesion, id, datos, "inactivo", "inactivar", cancelacion);
    }

    public Task<Resultado<TerceroDto>> ReactivarAsync(SesionActual sesion, Guid id, PeticionDeEstadoDeTercero datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return CambiarEstado(sesion, id, datos, "activo", "reactivar", cancelacion);
    }

    private Task<Resultado<TerceroDto>> CambiarEstado(SesionActual sesion, Guid id, PeticionDeEstadoDeTercero datos, string nuevo, string accion, CancellationToken cancelacion)
    {
        var motivo = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim();
        return Cambiar(
            sesion, id, datos.Version, accion, motivo,
            async (actual, ct) =>
            {
                if (nuevo == "inactivo" && motivo is null)
                {
                    return ErroresTerceros.MotivoRequerido();
                }

                if (actual.EsPublicoGeneral)
                {
                    return ErroresTerceros.PublicoProtegido("inactivar");
                }

                if (actual.Estado == nuevo)
                {
                    return ErroresTerceros.TerceroTransicion(accion, actual.Estado);
                }

                _ = await sql.EjecutarAsync(
                    $"UPDATE ter_tercero SET estado = @s, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct,
                    Utiles.Origen(sesion, reloj.Ahora).Con(("@s", nuevo), ("@id", id), ("@e", sesion.EmpresaId)));
                return null;
            },
            cancelacion);
    }

    public Task<Resultado<TerceroDto>> BloquearAsync(SesionActual sesion, Guid id, PeticionDeBloqueo datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var motivo = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim();
        return Cambiar(
            sesion, id, datos.Version, "bloqueo", motivo,
            async (actual, ct) =>
            {
                if (actual.EsPublicoGeneral)
                {
                    return ErroresTerceros.PublicoNoBloqueable();
                }

                if (motivo is null)
                {
                    return ErroresTerceros.MotivoRequerido();
                }

                if (datos.BloqueadoVentas is null || datos.BloqueadoCompras is null)
                {
                    return ErroresTerceros.DatosInvalidos([new DetalleError("bloqueadoVentas", "Envíe «bloqueadoVentas» y «bloqueadoCompras»: son los valores finales.")]);
                }

                _ = await sql.EjecutarAsync(
                    $"UPDATE ter_tercero SET bloqueado_ventas = @v, bloqueado_compras = @c, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct,
                    Utiles.Origen(sesion, reloj.Ahora).Con(("@v", datos.BloqueadoVentas), ("@c", datos.BloqueadoCompras), ("@id", id), ("@e", sesion.EmpresaId)));
                return null;
            },
            cancelacion);
    }

    /// <summary>
    /// Lee el tercero bloqueado, compara la versión, aplica el cambio y deja la bitácora (con el motivo, si lo hay) y el evento
    /// <c>ter.tercero.actualizado</c> en la misma transacción. <paramref name="aplicar"/> devuelve un error, o nulo si cambió algo.
    /// </summary>
    private Task<Resultado<TerceroDto>> Cambiar(
        SesionActual sesion,
        Guid id,
        int? version,
        string accion,
        string? motivo,
        Func<TerceroDto, CancellationToken, Task<ErrorRegla?>> aplicar,
        CancellationToken cancelacion,
        Func<TerceroDto, Dictionary<string, object?>>? nuevos = null)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (version is null)
                {
                    return Resultado.Fallo<TerceroDto>(ErroresTerceros.DatoInvalido("version", "Es obligatoria."));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM ter_tercero WHERE id = @i AND empresa_id = @e FOR UPDATE", ct, ("@i", id), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<TerceroDto>(ErroresTerceros.NoExiste("Tercero"));
                }

                var actual = (await _lector.UnoAsync(sesion.EmpresaId, id, ct))!;
                if (actual.Version != version)
                {
                    return Resultado.Fallo<TerceroDto>(ErroresTerceros.VersionObsoleta("Tercero"));
                }

                if (await aplicar(actual, ct) is { } error)
                {
                    return Resultado.Fallo<TerceroDto>(error);
                }

                var cambiado = (await _lector.UnoAsync(sesion.EmpresaId, id, ct))!;
                var (antes, despues) = RegistroDeCambios.Diferencia(Foto(actual), Foto(cambiado));
                if (nuevos?.Invoke(cambiado) is { } extra)
                {
                    foreach (var (k, v) in extra)
                    {
                        despues[k] = v;
                    }
                }

                if (motivo is not null)
                {
                    despues["motivo"] = motivo;
                }

                await registro.BitacoraAsync("ter_tercero", id, accion, antes, despues, ct);
                await registro.EventoAsync(sesion, EventosDeTerceros.TerceroActualizado, await FotoDeRegistro.TerceroAsync(sql, sesion.EmpresaId, id, actual.Version, ct), ct);
                return Resultado.Correcto(cambiado);
            },
            cancelacion);
    }

    private async Task TocarAsync(SesionActual sesion, Guid id, CancellationToken ct) =>
        _ = await sql.EjecutarAsync(
            $"UPDATE ter_tercero SET {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId)));

    private async Task InsertarRolAsync(SesionActual sesion, Guid terceroId, string rol, (string, object?)[] origen, CancellationToken ct) =>
        _ = await sql.EjecutarAsync(
            $"INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, {Utiles.ColumnasDeCreacion}) VALUES (@r, @e, @t, @rol, @ahora, {Utiles.ValoresDeCreacion})",
            ct, origen.Con(("@r", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@t", terceroId), ("@rol", rol)));

    private async Task<bool> ClasificacionActivaAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM ter_clasificacion WHERE id = @i AND empresa_id = @e AND activa = 1", ct, ("@i", id), ("@e", empresaId)) > 0;

    private async Task<object?> ExistenteConIdentificadorAsync(Guid empresaId, string clave, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT id, nombre FROM ter_tercero WHERE empresa_id = @e AND identificador_fiscal_clave = @c", l => (Id: l.GetGuid(0), Nombre: l.GetString(1)), ct, ("@e", empresaId), ("@c", clave));
        if (filas.Count == 0)
        {
            return null;
        }

        var roles = await sql.ListarAsync("SELECT rol FROM ter_tercero_rol WHERE tercero_id = @t AND empresa_id = @e ORDER BY rol", l => l.GetString(0), ct, ("@t", filas[0].Id), ("@e", empresaId));
        return new { id = filas[0].Id, nombre = filas[0].Nombre, roles };
    }

    internal static Dictionary<string, object?> Foto(TerceroDto t) => new()
    {
        ["tipoPersona"] = t.TipoPersona,
        ["nombre"] = t.Nombre,
        ["nombreComercial"] = t.NombreComercial,
        ["identificadorFiscal"] = t.IdentificadorFiscal,
        ["clasificacionId"] = t.ClasificacionId,
        ["estado"] = t.Estado,
        ["bloqueadoVentas"] = t.BloqueadoVentas,
        ["bloqueadoCompras"] = t.BloqueadoCompras,
        ["incompleto"] = t.Incompleto,
        ["roles"] = string.Join(",", t.Roles),
        ["claveExterna"] = t.ClaveExterna,
    };

    /// <summary>Registra un cambio de un tercero hecho desde otro caso de uso del módulo (contactos, direcciones, condiciones): bitácora propia y el evento.</summary>
    internal static async Task AvisarCambioAsync(ComandosSql sql, RegistroDeCambios registro, SesionActual sesion, Guid terceroId, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            $"UPDATE ter_tercero SET {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, Utiles.Origen(sesion, ahora).Con(("@id", terceroId), ("@e", sesion.EmpresaId)));
        var dto = (await new LectorDeTerceros(sql).UnoAsync(sesion.EmpresaId, terceroId, ct))!;
        await registro.EventoAsync(sesion, EventosDeTerceros.TerceroActualizado, await FotoDeRegistro.TerceroAsync(sql, sesion.EmpresaId, terceroId, dto.Version - 1, ct), ct);
    }
}

/// <summary>Consultas de terceros: lista con búsqueda sin acentos ni mayúsculas, uno, y duplicados.</summary>
public sealed class ConsultarTerceros(ComandosSql sql, PublicoEnGeneral publico, BuscadorDeDuplicados duplicados)
{
    private readonly LectorDeTerceros _lector = new(sql);

    public async Task<Resultado<PaginaDeDatos<TerceroDto>>> ListarAsync(SesionActual sesion, FiltroDeTerceros f, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(f);
        var errores = new List<DetalleError>();
        if (f.Rol is not null and not ("cliente" or "proveedor" or "prospecto"))
        {
            errores.Add(new DetalleError("rol", "No es un rol."));
        }

        if (f.Estado is not null and not ("activo" or "inactivo"))
        {
            errores.Add(new DetalleError("estado", "No es un estado."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeDatos<TerceroDto>>(ErroresTerceros.DatosInvalidos(errores));
        }

        _ = await publico.AsegurarAsync(sesion.EmpresaId, cancelacion);
        var condiciones = "t.empresa_id = @e";
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId) };
        if (f.Rol is not null)
        {
            condiciones += " AND EXISTS (SELECT 1 FROM ter_tercero_rol r WHERE r.tercero_id = t.id AND r.rol = @rol)";
            parametros.Add(("@rol", f.Rol));
        }

        if (f.Estado is not null)
        {
            condiciones += " AND t.estado = @estado";
            parametros.Add(("@estado", f.Estado));
        }

        if (f.ClasificacionId is { } cl)
        {
            condiciones += " AND t.clasificacion_id = @cl";
            parametros.Add(("@cl", cl));
        }

        if (f.Incompleto is { } inc)
        {
            condiciones += " AND t.incompleto = @inc";
            parametros.Add(("@inc", inc));
        }

        if (f.Bloqueado is { } blo)
        {
            condiciones += blo ? " AND (t.bloqueado_ventas = 1 OR t.bloqueado_compras = 1)" : " AND t.bloqueado_ventas = 0 AND t.bloqueado_compras = 0";
        }

        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            // La intercalación de la tabla ignora acentos y mayúsculas, así que LIKE ya compara «sin acentos ni mayúsculas».
            condiciones += " AND (t.nombre LIKE @q OR t.nombre_comercial LIKE @q OR t.identificador_fiscal LIKE @q OR t.nombre_busqueda LIKE @qn "
                // Los teléfonos, en una subconsulta que se evalúa una sola vez: correlacionada costaba una sonda por tercero (IT-1079).
                + "OR t.id IN (SELECT c.tercero_id FROM ter_contacto c WHERE c.empresa_id = @e AND c.activo = 1 AND (c.telefono LIKE @q OR c.telefono_alterno LIKE @q)))";
            parametros.Add(("@q", "%" + Utiles.EscaparLike(f.Texto.Trim()) + "%"));
            parametros.Add(("@qn", "%" + Utiles.EscaparLike(TextoDeBusqueda.Normalizar(f.Texto)) + "%"));
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM ter_tercero t WHERE " + condiciones, cancelacion, [.. parametros]);
        var ids = await sql.ListarAsync(
            "SELECT t.id FROM ter_tercero t WHERE " + condiciones + " ORDER BY t.nombre, t.id LIMIT @t OFFSET @s", l => l.GetGuid(0), cancelacion, [.. parametros, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<TerceroDto>(await _lector.CargarAsync(sesion.EmpresaId, ids, cancelacion), pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<TerceroDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return await _lector.UnoAsync(sesion.EmpresaId, id, cancelacion) is { } t ? Resultado.Correcto(t) : Resultado.Fallo<TerceroDto>(ErroresTerceros.NoExiste("Tercero"));
    }

    public async Task<Resultado<ResultadoDeDuplicados>> BuscarDuplicadosAsync(SesionActual sesion, PeticionDeDuplicados datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        if (string.IsNullOrWhiteSpace(datos.Nombre) && string.IsNullOrWhiteSpace(datos.IdentificadorFiscal) && string.IsNullOrWhiteSpace(datos.Telefono))
        {
            return Resultado.Fallo<ResultadoDeDuplicados>(ErroresTerceros.DatoInvalido("nombre", "Indique al menos un campo: nombre, identificadorFiscal o telefono."));
        }

        return Resultado.Correcto(new ResultadoDeDuplicados(
            await duplicados.BuscarAsync(sesion.EmpresaId, datos.Nombre, datos.IdentificadorFiscal, datos.Telefono, datos.ExcluirId, cancelacion)));
    }

    /// <summary>Los posibles duplicados de un tercero que ya existe: <c>GET /ter/terceros/{id}/duplicados</c> (DEC-115 punto 2).</summary>
    public async Task<Resultado<ResultadoDeDuplicados>> DuplicadosDeAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var tercero = await _lector.UnoAsync(sesion.EmpresaId, id, cancelacion);
        if (tercero is null)
        {
            return Resultado.Fallo<ResultadoDeDuplicados>(ErroresTerceros.NoExiste("Tercero"));
        }

        var telefono = tercero.ContactoPrincipal?.Telefono;
        return Resultado.Correcto(new ResultadoDeDuplicados(
            await duplicados.BuscarAsync(sesion.EmpresaId, tercero.Nombre, tercero.IdentificadorFiscal, telefono, id, cancelacion)));
    }
}

/// <summary>Contrato en proceso de terceros (<see cref="ITerceros"/>) para los módulos que lo consultan.</summary>
public sealed class TercerosEnProceso(ComandosSql sql, PublicoEnGeneral publico) : ITerceros
{
    private readonly LectorDeTerceros _lector = new(sql);

    private static TerceroResumen Resumen(TerceroDto t) => new(t.Id, t.Nombre, t.Estado, t.BloqueadoVentas, t.BloqueadoCompras, t.EsPublicoGeneral, t.Roles);

    public async Task<TerceroResumen?> ObtenerAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion) =>
        await _lector.UnoAsync(empresaId, terceroId, cancelacion) is { } t ? Resumen(t) : null;

    public async Task<TerceroResumen> PublicoEnGeneralAsync(Guid empresaId, CancellationToken cancelacion) =>
        Resumen((await _lector.UnoAsync(empresaId, await publico.AsegurarAsync(empresaId, cancelacion), cancelacion))!);

    public async Task<IReadOnlyDictionary<Guid, string>> NombresAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var nombres = new Dictionary<Guid, string>();
        foreach (var lote in ids.Distinct().Chunk(500))
        {
            var marcas = string.Join(", ", lote.Select((_, i) => "@i" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var parametros = new List<(string, object?)> { ("@e", empresaId) };
            parametros.AddRange(lote.Select((id, i) => ("@i" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), (object?)id)));
            foreach (var (id, nombre) in await sql.ListarAsync($"SELECT id, nombre FROM ter_tercero WHERE empresa_id = @e AND id IN ({marcas})", l => (l.GetGuid(0), l.GetString(1)), cancelacion, [.. parametros]))
            {
                nombres[id] = nombre;
            }
        }

        return nombres;
    }

    public async Task<IReadOnlyDictionary<string, TerceroResumen>> BuscarPorClavesExternasAsync(Guid empresaId, IReadOnlyCollection<string> claves, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(claves);
        var pedidas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var clave in claves.Where(c => !string.IsNullOrWhiteSpace(c)))
        {
            _ = pedidas.TryAdd(clave.Trim().Normalize(), clave);
        }

        var resultado = new Dictionary<string, TerceroResumen>(StringComparer.OrdinalIgnoreCase);
        foreach (var lote in pedidas.Keys.Chunk(500))
        {
            var encontradas = await sql.ListarAsync(
                $"SELECT clave_externa, id FROM ter_tercero WHERE empresa_id = @e AND clave_externa IN ({Utiles.ListaDeParametros("@c", lote.Length)})",
                l => (Clave: l.GetString(0), Id: l.GetGuid(1)), cancelacion, [("@e", empresaId), .. Utiles.Parametros("@c", lote)]);
            var terceros = (await _lector.CargarAsync(empresaId, [.. encontradas.Select(x => x.Id)], cancelacion)).ToDictionary(t => t.Id);
            foreach (var (clave, id) in encontradas)
            {
                if (pedidas.TryGetValue(clave.Normalize(), out var pedida))
                {
                    resultado[pedida] = Resumen(terceros[id]);
                }
            }
        }

        return resultado;
    }

    public async Task<CondicionesDeCliente?> CondicionesDeClienteAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion) =>
        await sql.PrimeroAsync(
            "SELECT c.tercero_id, c.lista_precio_id, c.descuento_porcentaje, c.descuento_desde, c.descuento_hasta, c.descuento_tope, c.vendedor_id, c.exige_unidad FROM ter_condicion_cliente c "
            + "JOIN ter_tercero t ON t.id = c.tercero_id WHERE t.empresa_id = @e AND c.tercero_id = @t AND EXISTS (SELECT 1 FROM ter_tercero_rol r WHERE r.tercero_id = t.id AND r.rol = 'cliente')",
            l => new CondicionesDeCliente(
                l.GetGuid(0), Lectura.GuidONulo(l, 1), Lectura.DecimalONulo(l, 2), ComandosSql.FechaONula(l, 3), ComandosSql.FechaONula(l, 4), Lectura.DecimalONulo(l, 5), Lectura.GuidONulo(l, 6), l.GetBoolean(7)),
            cancelacion, ("@e", empresaId), ("@t", terceroId));
}
