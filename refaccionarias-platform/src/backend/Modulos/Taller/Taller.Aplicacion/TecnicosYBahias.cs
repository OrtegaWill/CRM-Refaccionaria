using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Catálogos de técnicos y bahías (SPEC-TAL-003 §6.1 puntos 3, 4 y 9; US-TAL-027). No se siembra ninguno: los captura el negocio. Un técnico es un usuario activo de la empresa, una sola vez por sucursal;
/// una bahía tiene código único por sucursal. Ninguno se borra: se desactiva, y no se desactiva lo que tiene una asignación vigente. Cada alta o cambio deja su bitácora y su evento en la misma transacción.
/// </summary>
public sealed class TecnicosYBahias(IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, IUsuarios usuarios, RegistroDeTaller registro, IReloj reloj, IGeneradorIdentificador identificadores, IUsuariosConPermiso conPermiso)
{
    public const int EspecialidadesMaximo = 300;
    public const int CodigoMaximo = 50;
    public const int NombreMaximo = 200;
    public const int TiposMaximo = 100;
    private const string OrdenAbierta = "o.estado NOT IN ('entregada', 'cancelada')";

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    // ---------- Técnicos ----------

    private sealed record FilaTecnico(Guid Id, Guid UsuarioId, string? Especialidades, bool Activo, int Version);

    private const string ColumnasDeTecnico = "id, usuario_id, especialidades, activo, version";

    private static FilaTecnico LeerTecnico(System.Data.Common.DbDataReader l) => new(l.GetGuid(0), l.GetGuid(1), Utiles.TextoONulo(l, 2), l.GetBoolean(3), l.GetInt32(4));

    private async Task<IReadOnlyList<TecnicoDto>> ATecnicosAsync(IReadOnlyList<FilaTecnico> filas, CancellationToken ct)
    {
        var nombres = await usuarios.ObtenerAsync(filas.Select(f => f.UsuarioId).Distinct(), ct);
        return [.. filas.Select(f => new TecnicoDto(f.Id, new ReferenciaDeTercero(f.UsuarioId, nombres.TryGetValue(f.UsuarioId, out var u) ? u.Nombre : string.Empty), f.Especialidades, f.Activo, f.Version))];
    }

    public async Task<PaginaDeDatos<TecnicoDto>> ListarTecnicosAsync(bool? activo, ParametrosDePagina pagina, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var donde = "WHERE empresa_id = @e AND sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (activo is { } a)
        {
            donde += " AND activo = @a";
            p.Add(("@a", a));
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM tal_tecnico {donde}", ct, [.. p]);
        var filas = await sql.ListarAsync(
            $"SELECT {ColumnasDeTecnico} FROM tal_tecnico {donde} ORDER BY creado_en, id LIMIT @tomar OFFSET @saltar", LeerTecnico, ct, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        return new PaginaDeDatos<TecnicoDto>(await ATecnicosAsync(filas, ct), pagina.Pagina, pagina.Tamano, total);
    }

    /// <summary>A quién se le puede dar de alta como técnico: los usuarios activos que pueden registrar su trabajo en la sucursal de la sesión. Solo identificador y nombre (IT-567).</summary>
    public async Task<PaginaDeDatos<ReferenciaDeTercero>> ListarUsuariosAsignablesAsync(string? q, ParametrosDePagina pagina, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var (encontrados, total) = await conPermiso.ListarAsync(sesion.EmpresaId, sesion.SucursalId, PermisosDeTaller.ActividadRegistrar, q, pagina.Saltar, pagina.Tamano, ct);
        return new PaginaDeDatos<ReferenciaDeTercero>([.. encontrados.Select(u => new ReferenciaDeTercero(u.Id, u.Nombre))], pagina.Pagina, pagina.Tamano, total);
    }

    private async Task<TecnicoDto?> ObtenerTecnicoAsync(Guid id, bool bloquear, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var fila = await sql.PrimeroAsync(
            $"SELECT {ColumnasDeTecnico} FROM tal_tecnico WHERE id = @i AND empresa_id = @e AND sucursal_id = @s{(bloquear ? " FOR UPDATE" : string.Empty)}", LeerTecnico, ct,
            ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return fila is null ? null : (await ATecnicosAsync([fila], ct))[0];
    }

    private static object CuerpoDeTecnico(TecnicoDto t) => new { id = t.Id, usuarioId = t.Usuario.Id, especialidades = t.Especialidades, activo = t.Activo, version = t.Version };

    public async Task<Resultado<TecnicoDto>> CrearTecnicoAsync(TecnicoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var especialidades = Utiles.Limpio(p.Especialidades);
        var errores = new List<DetalleError>();
        if (p.UsuarioId is null || p.UsuarioId == Guid.Empty)
        {
            errores.Add(new DetalleError("usuarioId", "Es obligatorio."));
        }

        if (especialidades is { Length: > EspecialidadesMaximo })
        {
            errores.Add(new DetalleError("especialidades", $"Admite hasta {EspecialidadesMaximo} caracteres."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<TecnicoDto>(ErroresTaller.DatosInvalidos(errores));
        }

        var usuarioId = p.UsuarioId!.Value;
        if (!await usuarios.ExisteActivoEnEmpresaAsync(actor.EmpresaId, usuarioId, ct))
        {
            return Resultado.Fallo<TecnicoDto>(ErroresTaller.UsuarioDeTecnicoNoValido());
        }

        var repetido = await sql.ContarAsync("SELECT COUNT(*) FROM tal_tecnico WHERE sucursal_id = @s AND usuario_id = @u FOR UPDATE", ct, ("@s", actor.SucursalId), ("@u", usuarioId));
        if (repetido > 0)
        {
            return Resultado.Fallo<TecnicoDto>(ErroresTaller.TecnicoRepetido());
        }

        var id = identificadores.Nuevo();
        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_tecnico (id, empresa_id, sucursal_id, usuario_id, especialidades, activo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @us, @esp, 1, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@us", usuarioId), ("@esp", especialidades)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otro alta del mismo usuario se confirmó mientras esta trabajaba: se repite entera y la segunda vuelta responde ya_registrado.
            throw new OperacionGanadaPorOtraException("Otro alta del mismo técnico.", ex);
        }

        var guardado = (await ObtenerTecnicoAsync(id, false, ct))!;
        await registro.BitacoraAsync("tal_tecnico", id, "crear", null, new Dictionary<string, object?> { ["usuarioId"] = usuarioId, ["activo"] = true }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.TecnicoRegistrado, CuerpoDeTecnico(guardado), ct);
        return Resultado.Correcto(guardado);
    }

    public async Task<Resultado<TecnicoDto>> EditarTecnicoAsync(Guid id, TecnicoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var actual = await ObtenerTecnicoAsync(id, bloquear: true, ct);
        if (actual is null)
        {
            return Resultado.Fallo<TecnicoDto>(ErroresTaller.NoExiste("El técnico"));
        }

        if (p.Version is not { } version)
        {
            return Resultado.Fallo<TecnicoDto>(ErroresTaller.DatoInvalido("version", "Es obligatoria: la que se consultó."));
        }

        if (version != actual.Version)
        {
            return Resultado.Fallo<TecnicoDto>(ErroresTaller.VersionObsoleta("El técnico"));
        }

        bool Presente(string campo) => p.Presentes?.Contains(campo) == true;
        var especialidades = Presente("especialidades") ? Utiles.Limpio(p.Especialidades) : actual.Especialidades;
        if (especialidades is { Length: > EspecialidadesMaximo })
        {
            return Resultado.Fallo<TecnicoDto>(ErroresTaller.DatoInvalido("especialidades", $"Admite hasta {EspecialidadesMaximo} caracteres."));
        }

        var activo = Presente("activo") && p.Activo is { } nuevo ? nuevo : actual.Activo;
        if (actual.Activo && !activo)
        {
            var folios = await sql.ListarAsync(
                "SELECT o.folio FROM tal_asignacion a INNER JOIN tal_orden o ON o.id = a.orden_id WHERE a.tecnico_id = @t AND a.hasta IS NULL AND a.empresa_id = @e AND a.sucursal_id = @s "
                + "UNION SELECT o.folio FROM tal_actividad x INNER JOIN tal_orden o ON o.id = x.orden_id WHERE x.tecnico_id = @t AND x.estado IN ('pendiente', 'en_curso', 'pausada') "
                + "AND x.empresa_id = @e AND x.sucursal_id = @s ORDER BY folio", l => l.GetString(0), ct,
                ("@t", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            if (folios.Count > 0)
            {
                return Resultado.Fallo<TecnicoDto>(ErroresTaller.TecnicoConTrabajo(folios));
            }
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_tecnico SET especialidades = @esp, activo = @a, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@esp", especialidades), ("@a", activo), ("@i", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var guardado = (await ObtenerTecnicoAsync(id, false, ct))!;
        await registro.BitacoraAsync(
            "tal_tecnico", id, "editar", new Dictionary<string, object?> { ["activo"] = actual.Activo, ["especialidades"] = actual.Especialidades },
            new Dictionary<string, object?> { ["activo"] = guardado.Activo, ["especialidades"] = guardado.Especialidades }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.TecnicoActualizado, CuerpoDeTecnico(guardado), ct);
        return Resultado.Correcto(guardado);
    }

    // ---------- Bahías ----------

    private sealed record FilaBahia(Guid Id, string Codigo, string Nombre, IReadOnlyList<Guid>? Tipos, bool Activa, int Version);

    private const string ColumnasDeBahia = "id, codigo, nombre, tipos_unidad, activa, version";

    private static FilaBahia LeerBahia(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), Utiles.TextoONulo(l, 3) is { } json ? JsonSerializer.Deserialize<List<Guid>>(json) : null, l.GetBoolean(4), l.GetInt32(5));

    /// <summary>Las órdenes abiertas con asignación vigente en cada bahía. Solo las de esta empresa y sucursal (la bahía es de una sola).</summary>
    private async Task<Dictionary<Guid, List<OrdenOcupante>>> OcupantesAsync(IReadOnlyList<Guid> bahias, CancellationToken ct)
    {
        var resultado = new Dictionary<Guid, List<OrdenOcupante>>();
        if (bahias.Count == 0)
        {
            return resultado;
        }

        var sesion = contexto.SesionRequerida;
        var parametros = bahias.Select((b, i) => ($"@b{i}", (object?)b)).ToList();
        var filas = await sql.ListarAsync(
            $"SELECT DISTINCT a.bahia_id, o.id, o.folio FROM tal_asignacion a INNER JOIN tal_orden o ON o.id = a.orden_id WHERE a.hasta IS NULL AND a.empresa_id = @e AND a.sucursal_id = @s AND o.empresa_id = @e AND o.sucursal_id = @s "
            + $"AND {OrdenAbierta} AND a.bahia_id IN ({string.Join(", ", parametros.Select(x => x.Item1))}) ORDER BY o.folio",
            l => (Bahia: l.GetGuid(0), Orden: new OrdenOcupante(l.GetGuid(1), l.GetString(2))), ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. parametros]);
        foreach (var f in filas)
        {
            if (!resultado.TryGetValue(f.Bahia, out var lista))
            {
                resultado[f.Bahia] = lista = [];
            }

            lista.Add(f.Orden);
        }

        return resultado;
    }

    private async Task<IReadOnlyList<BahiaDto>> ABahiasAsync(IReadOnlyList<FilaBahia> filas, CancellationToken ct)
    {
        var ocupantes = await OcupantesAsync([.. filas.Select(f => f.Id)], ct);
        return [.. filas.Select(f => new BahiaDto(f.Id, f.Codigo, f.Nombre, f.Tipos, f.Activa, ocupantes.TryGetValue(f.Id, out var o) ? o : [], f.Version))];
    }

    public async Task<PaginaDeDatos<BahiaDto>> ListarBahiasAsync(bool? activa, ParametrosDePagina pagina, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var donde = "WHERE empresa_id = @e AND sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (activa is { } a)
        {
            donde += " AND activa = @a";
            p.Add(("@a", a));
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM tal_bahia {donde}", ct, [.. p]);
        var filas = await sql.ListarAsync(
            $"SELECT {ColumnasDeBahia} FROM tal_bahia {donde} ORDER BY codigo, id LIMIT @tomar OFFSET @saltar", LeerBahia, ct, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        return new PaginaDeDatos<BahiaDto>(await ABahiasAsync(filas, ct), pagina.Pagina, pagina.Tamano, total);
    }

    private async Task<BahiaDto?> ObtenerBahiaAsync(Guid id, bool bloquear, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var fila = await sql.PrimeroAsync(
            $"SELECT {ColumnasDeBahia} FROM tal_bahia WHERE id = @i AND empresa_id = @e AND sucursal_id = @s{(bloquear ? " FOR UPDATE" : string.Empty)}", LeerBahia, ct,
            ("@i", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return fila is null ? null : (await ABahiasAsync([fila], ct))[0];
    }

    private static object CuerpoDeBahia(BahiaDto b) => new { id = b.Id, codigo = b.Codigo, nombre = b.Nombre, tiposUnidad = b.TiposUnidad, activa = b.Activa, version = b.Version };

    private static string? TiposComoJson(IReadOnlyList<Guid>? tipos) => tipos is null ? null : JsonSerializer.Serialize(tipos.Distinct().Select(t => t.ToString("D")));

    private static List<DetalleError> ValidarBahia(string? codigo, string? nombre, IReadOnlyList<Guid>? tipos)
    {
        var errores = new List<DetalleError>();
        if (codigo is null || codigo.Length > CodigoMaximo)
        {
            errores.Add(new DetalleError("codigo", $"Es obligatorio y admite hasta {CodigoMaximo} caracteres."));
        }

        if (nombre is null || nombre.Length > NombreMaximo)
        {
            errores.Add(new DetalleError("nombre", $"Es obligatorio y admite hasta {NombreMaximo} caracteres."));
        }

        if (tipos is { Count: > TiposMaximo } || tipos?.Any(t => t == Guid.Empty) == true)
        {
            errores.Add(new DetalleError("tiposUnidad", $"Admite hasta {TiposMaximo} identificadores de tipo de unidad."));
        }

        return errores;
    }

    public async Task<Resultado<BahiaDto>> CrearBahiaAsync(BahiaPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var codigo = Utiles.Limpio(p.Codigo);
        var nombre = Utiles.Limpio(p.Nombre);
        var errores = ValidarBahia(codigo, nombre, p.TiposUnidad);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<BahiaDto>(ErroresTaller.DatosInvalidos(errores));
        }

        if (await sql.ContarAsync("SELECT COUNT(*) FROM tal_bahia WHERE sucursal_id = @s AND codigo = @c FOR UPDATE", ct, ("@s", actor.SucursalId), ("@c", codigo)) > 0)
        {
            return Resultado.Fallo<BahiaDto>(ErroresTaller.BahiaRepetida());
        }

        var id = identificadores.Nuevo();
        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_bahia (id, empresa_id, sucursal_id, codigo, nombre, tipos_unidad, activa, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @c, @n, @t, 1, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", codigo), ("@n", nombre), ("@t", TiposComoJson(p.TiposUnidad))));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra alta de la misma bahía.", ex);
        }

        var guardada = (await ObtenerBahiaAsync(id, false, ct))!;
        await registro.BitacoraAsync("tal_bahia", id, "crear", null, new Dictionary<string, object?> { ["codigo"] = codigo, ["activa"] = true }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.BahiaRegistrada, CuerpoDeBahia(guardada), ct);
        return Resultado.Correcto(guardada);
    }

    public async Task<Resultado<BahiaDto>> EditarBahiaAsync(Guid id, BahiaPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var actual = await ObtenerBahiaAsync(id, bloquear: true, ct);
        if (actual is null)
        {
            return Resultado.Fallo<BahiaDto>(ErroresTaller.NoExiste("La bahía"));
        }

        if (p.Version is not { } version)
        {
            return Resultado.Fallo<BahiaDto>(ErroresTaller.DatoInvalido("version", "Es obligatoria: la que se consultó."));
        }

        if (version != actual.Version)
        {
            return Resultado.Fallo<BahiaDto>(ErroresTaller.VersionObsoleta("La bahía"));
        }

        bool Presente(string campo) => p.Presentes?.Contains(campo) == true;
        var codigo = Presente("codigo") ? Utiles.Limpio(p.Codigo) : actual.Codigo;
        var nombre = Presente("nombre") ? Utiles.Limpio(p.Nombre) : actual.Nombre;
        var tipos = Presente("tiposUnidad") ? p.TiposUnidad : actual.TiposUnidad;
        var errores = ValidarBahia(codigo, nombre, tipos);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<BahiaDto>(ErroresTaller.DatosInvalidos(errores));
        }

        var activa = Presente("activa") && p.Activa is { } nueva ? nueva : actual.Activa;
        if (actual.Activa && !activa && actual.OcupadaPor.Count > 0)
        {
            return Resultado.Fallo<BahiaDto>(ErroresTaller.BahiaConOrdenes([.. actual.OcupadaPor.Select(o => o.Folio)]));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_bahia SET codigo = @c, nombre = @n, tipos_unidad = @t, activa = @a, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(("@c", codigo), ("@n", nombre), ("@t", TiposComoJson(tipos)), ("@a", activa), ("@i", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<BahiaDto>(ErroresTaller.BahiaRepetida());
        }

        var guardada = (await ObtenerBahiaAsync(id, false, ct))!;
        await registro.BitacoraAsync(
            "tal_bahia", id, "editar", new Dictionary<string, object?> { ["codigo"] = actual.Codigo, ["activa"] = actual.Activa },
            new Dictionary<string, object?> { ["codigo"] = guardada.Codigo, ["activa"] = guardada.Activa }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.BahiaActualizada, CuerpoDeBahia(guardada), ct);
        return Resultado.Correcto(guardada);
    }
}
