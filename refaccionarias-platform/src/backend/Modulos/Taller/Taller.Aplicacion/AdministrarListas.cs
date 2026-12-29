using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Listas de verificación y campos obligatorios de la recepción (SPEC-TAL-001 §6.1 puntos 3 y 4, «Listas y campos»; US-TAL-027). El sistema no inventa listas ni campos: los captura el negocio
/// (N1, N2). Una lista no se borra: se desactiva; un punto que ya no viene queda inactivo, y las respuestas guardadas conservan su copia del texto.
/// </summary>
public sealed class AdministrarListas(IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, RegistroDeTaller registro, IReloj reloj, IGeneradorIdentificador identificadores, ITiposDeUnidad tiposDeUnidad)
{
    public const int NombreMaximo = 200;
    public const int TextoDePuntoMaximo = 300;
    public const int PuntosMaximos = 100;

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    // ---------- Listas ----------

    public async Task<PaginaDeDatos<ListaDto>> ListarAsync(string? momento, bool? activa, Guid? tipoUnidadId, ParametrosDePagina pagina, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var donde = "WHERE empresa_id = @e";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId) };
        if (momento is not null)
        {
            donde += " AND momento = @m";
            p.Add(("@m", momento));
        }

        if (activa is { } a)
        {
            donde += " AND activa = @a";
            p.Add(("@a", a));
        }

        if (tipoUnidadId is { } t)
        {
            donde += " AND tipo_unidad_id = @t";
            p.Add(("@t", t));
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM tal_lista_verificacion {donde}", ct, [.. p]);
        var cabeceras = await sql.ListarAsync(
            $"SELECT id, nombre, momento, tipo_unidad_id, activa, version FROM tal_lista_verificacion {donde} ORDER BY nombre, id LIMIT @tomar OFFSET @saltar",
            l => (Id: l.GetGuid(0), Nombre: l.GetString(1), Momento: l.GetString(2), Tipo: Utiles.GuidONulo(l, 3), Activa: l.GetBoolean(4), Version: l.GetInt32(5)), ct, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        var ids = cabeceras.Select(c => c.Id).ToList();
        var puntos = new Dictionary<Guid, List<PuntoDto>>();
        if (ids.Count > 0)
        {
            // Una sola consulta para todas las listas de la página (no una por lista).
            var parametros = ids.Select((id, i) => ($"@l{i}", (object?)id)).ToList();
            var filas = await sql.ListarAsync(
                $"SELECT lista_id, id, numero, texto, tipo_respuesta, obligatorio, activo FROM tal_lista_verificacion_punto WHERE empresa_id = @e AND lista_id IN ({string.Join(", ", parametros.Select(x => x.Item1))}) ORDER BY lista_id, numero",
                l => (Lista: l.GetGuid(0), Punto: new PuntoDto(l.GetGuid(1), l.GetInt32(2), l.GetString(3), l.GetString(4), l.GetBoolean(5), l.GetBoolean(6))), ct, [("@e", sesion.EmpresaId), .. parametros]);
            foreach (var f in filas)
            {
                if (!puntos.TryGetValue(f.Lista, out var lista))
                {
                    puntos[f.Lista] = lista = [];
                }

                lista.Add(f.Punto);
            }
        }

        return new PaginaDeDatos<ListaDto>(
            [.. cabeceras.Select(c => new ListaDto(c.Id, c.Nombre, c.Momento, c.Tipo, c.Activa, puntos.TryGetValue(c.Id, out var ps) ? ps : [], c.Version))], pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<ListaDto?> ObtenerAsync(Guid id, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var cabecera = await sql.ListarAsync(
            "SELECT id, nombre, momento, tipo_unidad_id, activa, version FROM tal_lista_verificacion WHERE id = @i AND empresa_id = @e", l => (Id: l.GetGuid(0), Nombre: l.GetString(1), Momento: l.GetString(2), Tipo: Utiles.GuidONulo(l, 3),
                Activa: l.GetBoolean(4), Version: l.GetInt32(5)), ct, ("@i", id), ("@e", sesion.EmpresaId));
        if (cabecera.Count == 0)
        {
            return null;
        }

        var puntos = await sql.ListarAsync(
            "SELECT id, numero, texto, tipo_respuesta, obligatorio, activo FROM tal_lista_verificacion_punto WHERE lista_id = @i AND empresa_id = @e ORDER BY numero",
            l => new PuntoDto(l.GetGuid(0), l.GetInt32(1), l.GetString(2), l.GetString(3), l.GetBoolean(4), l.GetBoolean(5)), ct, ("@i", id), ("@e", sesion.EmpresaId));
        var c = cabecera[0];
        return new ListaDto(c.Id, c.Nombre, c.Momento, c.Tipo, c.Activa, puntos, c.Version);
    }

    private static Resultado<(string Nombre, string Momento, bool Activa, List<(Guid? Id, string Texto, string Tipo, bool Obligatorio)> Puntos)> Validar(ListaPeticion p)
    {
        var errores = new List<DetalleError>();
        var nombre = Utiles.Limpio(p.Nombre);
        if (nombre is null || nombre.Length > NombreMaximo)
        {
            errores.Add(new DetalleError("nombre", $"Es obligatorio y admite hasta {NombreMaximo} caracteres."));
        }

        if (p.Momento is not ("ingreso" or "calidad"))
        {
            errores.Add(new DetalleError("momento", "Debe ser ingreso o calidad."));
        }

        var puntos = new List<(Guid?, string, string, bool)>();
        var lista = p.Puntos ?? [];
        if (lista.Count > PuntosMaximos)
        {
            errores.Add(new DetalleError("puntos", $"Admite hasta {PuntosMaximos}."));
        }

        for (var i = 0; i < lista.Count; i++)
        {
            var texto = Utiles.Limpio(lista[i].Texto);
            var tipo = TiposDeRespuesta.Normalizar(lista[i].TipoRespuesta);
            if (texto is null || texto.Length > TextoDePuntoMaximo)
            {
                errores.Add(new DetalleError($"puntos[{i}].texto", $"Es obligatorio y admite hasta {TextoDePuntoMaximo} caracteres."));
            }

            if (tipo is null)
            {
                errores.Add(new DetalleError($"puntos[{i}].tipoRespuesta", "Debe ser si_no, bien_regular_mal o texto."));
            }

            puntos.Add((lista[i].Id, texto ?? string.Empty, tipo ?? string.Empty, lista[i].Obligatorio == true));
        }

        return errores.Count > 0
            ? Resultado.Fallo<(string, string, bool, List<(Guid?, string, string, bool)>)>(ErroresTaller.DatosInvalidos(errores))
            : Resultado.Correcto((nombre!, p.Momento!, p.Activa != false, puntos));
    }

    public async Task<Resultado<ListaDto>> CrearAsync(Guid? id, ListaPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var valida = Validar(p);
        if (!valida.EsCorrecto)
        {
            return Resultado.Fallo<ListaDto>(valida.Error!);
        }

        if (await TipoAjenoEnElCuerpoAsync(p.TipoUnidadId, ct) is { } tipoAjeno)
        {
            return Resultado.Fallo<ListaDto>(tipoAjeno);
        }

        var nueva = id ?? identificadores.Nuevo();
        var (nombre, momento, activa, puntos) = valida.Valor;
        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_lista_verificacion (id, empresa_id, nombre, momento, tipo_unidad_id, activa, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @n, @m, @t, @a, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(("@id", nueva), ("@e", actor.EmpresaId), ("@n", nombre), ("@m", momento), ("@t", p.TipoUnidadId), ("@a", activa)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<ListaDto>(ErroresTaller.ListaDuplicada());
        }

        var numero = 0;
        foreach (var (_, texto, tipo, obligatorio) in puntos)
        {
            await InsertarPuntoAsync(actor, nueva, ++numero, texto, tipo, obligatorio, ahora, ct);
        }

        var guardada = (await ObtenerAsync(nueva, ct))!;
        await registro.BitacoraAsync("tal_lista_verificacion", nueva, "crear", null, Resumen(guardada), ct);
        return Resultado.Correcto(guardada);
    }

    public async Task<Resultado<ListaDto>> EditarAsync(Guid id, ListaPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var bloqueada = await sql.ListarAsync("SELECT version FROM tal_lista_verificacion WHERE id = @i AND empresa_id = @e FOR UPDATE", l => l.GetInt32(0), ct, ("@i", id), ("@e", actor.EmpresaId));
        if (bloqueada.Count == 0)
        {
            return Resultado.Fallo<ListaDto>(ErroresTaller.NoExiste("La lista de verificación"));
        }

        if (p.Version is not { } version)
        {
            return Resultado.Fallo<ListaDto>(ErroresTaller.DatoInvalido("version", "Es obligatoria: la que se consultó."));
        }

        if (version != bloqueada[0])
        {
            return Resultado.Fallo<ListaDto>(ErroresTaller.VersionObsoleta("La lista"));
        }

        var valida = Validar(p);
        if (!valida.EsCorrecto)
        {
            return Resultado.Fallo<ListaDto>(valida.Error!);
        }

        if (await TipoAjenoEnElCuerpoAsync(p.TipoUnidadId, ct) is { } tipoAjeno)
        {
            return Resultado.Fallo<ListaDto>(tipoAjeno);
        }

        var anterior = (await ObtenerAsync(id, ct))!;
        var (nombre, momento, activa, puntos) = valida.Valor;
        var existentes = anterior.Puntos.ToDictionary(x => x.Id);
        foreach (var (pid, _, _, _) in puntos)
        {
            if (pid is { } x && !existentes.ContainsKey(x))
            {
                return Resultado.Fallo<ListaDto>(ErroresTaller.DatoInvalido("puntos", "Un punto no es de esta lista."));
            }
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        try
        {
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_lista_verificacion SET nombre = @n, momento = @m, tipo_unidad_id = @t, activa = @a, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e", ct,
                Utiles.Origen(actor, ahora).Con(("@n", nombre), ("@m", momento), ("@t", p.TipoUnidadId), ("@a", activa), ("@i", id), ("@e", actor.EmpresaId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<ListaDto>(ErroresTaller.ListaDuplicada());
        }

        // Un punto que ya no viene queda inactivo; los que vienen se actualizan o se agregan al final.
        var vienen = puntos.Where(x => x.Id is not null).Select(x => x.Id!.Value).ToHashSet();
        foreach (var quitado in anterior.Puntos.Where(x => x.Activo && !vienen.Contains(x.Id)))
        {
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_lista_verificacion_punto SET activo = 0, {Utiles.AsignacionDeCambio} WHERE id = @p AND empresa_id = @e AND lista_id = @l", ct, Utiles.Origen(actor, ahora).Con(("@p", quitado.Id), ("@e", actor.EmpresaId), ("@l", id)));
        }

        var numero = anterior.Puntos.Count == 0 ? 0 : anterior.Puntos.Max(x => x.Numero);
        foreach (var (pid, texto, tipo, obligatorio) in puntos)
        {
            if (pid is { } existente)
            {
                _ = await sql.EjecutarAsync(
                    $"UPDATE tal_lista_verificacion_punto SET texto = @t, tipo_respuesta = @tr, obligatorio = @o, activo = 1, {Utiles.AsignacionDeCambio} WHERE id = @p AND empresa_id = @e AND lista_id = @l", ct,
                    Utiles.Origen(actor, ahora).Con(("@t", texto), ("@tr", tipo), ("@o", obligatorio), ("@p", existente), ("@e", actor.EmpresaId), ("@l", id)));
            }
            else
            {
                await InsertarPuntoAsync(actor, id, ++numero, texto, tipo, obligatorio, ahora, ct);
            }
        }

        var guardada = (await ObtenerAsync(id, ct))!;
        await registro.BitacoraAsync("tal_lista_verificacion", id, "editar", Resumen(anterior), Resumen(guardada), ct);
        return Resultado.Correcto(guardada);
    }

    private async Task InsertarPuntoAsync(Actor actor, Guid listaId, int numero, string texto, string tipo, bool obligatorio, DateTimeOffset ahora, CancellationToken ct) =>
        _ = await sql.EjecutarAsync(
            $"INSERT INTO tal_lista_verificacion_punto (id, empresa_id, lista_id, numero, texto, tipo_respuesta, obligatorio, activo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @l, @n, @t, @tr, @o, 1, {Utiles.ValoresDeCreacion})",
            ct, Utiles.Origen(actor, ahora).Con(("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@l", listaId), ("@n", numero), ("@t", texto), ("@tr", tipo), ("@o", obligatorio)));

    private static Dictionary<string, object?> Resumen(ListaDto l) => new Dictionary<string, object?>
    {
        ["nombre"] = l.Nombre,
        ["momento"] = l.Momento,
        ["tipoUnidadId"] = l.TipoUnidadId,
        ["activa"] = l.Activa,
        ["version"] = l.Version,
        ["puntos"] = l.Puntos.Select(p => new { p.Id, p.Numero, p.Texto, p.TipoRespuesta, p.Obligatorio, p.Activo }).ToList(),
    };

    // ---------- Tipo de unidad (IT-1233; BR-CORE-001): lo resuelve TER por su contrato, con la empresa de la sesión ----------

    private Task<bool> TipoExisteAsync(Guid tipoUnidadId, CancellationToken ct) => tiposDeUnidad.ExisteAsync(contexto.SesionRequerida.EmpresaId, tipoUnidadId, ct);

    /// <summary>Como referencia en el cuerpo es un dato inválido; el texto no distingue el que no existe del que es de otra empresa.</summary>
    private async Task<ErrorRegla?> TipoAjenoEnElCuerpoAsync(Guid? tipoUnidadId, CancellationToken ct) =>
        tipoUnidadId is { } t && !await TipoExisteAsync(t, ct) ? ErroresTaller.DatoInvalido("tipoUnidadId", "No es un tipo de unidad válido.") : null;

    // ---------- Campos obligatorios ----------

    /// <summary>Nulo si el tipo de unidad no existe en la empresa.</summary>
    public async Task<CamposDeRecepcionDto?> CamposAsync(Guid tipoUnidadId, CancellationToken ct) =>
        await TipoExisteAsync(tipoUnidadId, ct) ? await LeerCamposAsync(tipoUnidadId, ct) : null;

    private async Task<CamposDeRecepcionDto> LeerCamposAsync(Guid tipoUnidadId, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            "SELECT campo, obligatorio FROM tal_recepcion_campo WHERE empresa_id = @e AND tipo_unidad_id = @t", l => new CampoDto(l.GetString(0), l.GetBoolean(1)), ct, ("@e", sesion.EmpresaId), ("@t", tipoUnidadId));
        // Los seis campos siempre salen, en un orden fijo; el que no se configuró no es obligatorio.
        return new CamposDeRecepcionDto(tipoUnidadId, [.. CamposDeRecepcion.Todos.Select(c => new CampoDto(c, filas.FirstOrDefault(f => f.Campo == c)?.Obligatorio ?? false))]);
    }

    public async Task<Resultado<CamposDeRecepcionDto>> GuardarCamposAsync(Guid tipoUnidadId, CamposPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        var nuevos = new Dictionary<string, bool>();
        var lista = p.Campos ?? [];
        for (var i = 0; i < lista.Count; i++)
        {
            var campo = CamposDeRecepcion.Normalizar(lista[i].Campo);
            if (campo is null)
            {
                errores.Add(new DetalleError($"campos[{i}].campo", "No es uno de los campos de la recepción."));
            }
            else if (lista[i].Obligatorio is not { } obligatorio)
            {
                errores.Add(new DetalleError($"campos[{i}].obligatorio", "Es obligatorio."));
            }
            else if (!nuevos.TryAdd(campo, obligatorio))
            {
                errores.Add(new DetalleError($"campos[{i}].campo", "Viene repetido."));
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<CamposDeRecepcionDto>(ErroresTaller.DatosInvalidos(errores));
        }

        if (!await TipoExisteAsync(tipoUnidadId, ct))
        {
            return Resultado.Fallo<CamposDeRecepcionDto>(ErroresTaller.NoExiste("El tipo de unidad"));
        }

        var antes = await LeerCamposAsync(tipoUnidadId, ct);
        var ahora = Utiles.Truncar(reloj.Ahora);
        foreach (var (campo, obligatorio) in nuevos)
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_recepcion_campo (id, empresa_id, tipo_unidad_id, campo, obligatorio, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @t, @c, @o, {Utiles.ValoresDeCreacion}) "
                + "ON DUPLICATE KEY UPDATE obligatorio = VALUES(obligatorio), actualizado_en = @ahora, actualizado_por = @u, version = version + 1",
                ct, Utiles.Origen(actor, ahora).Con(("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@t", tipoUnidadId), ("@c", campo), ("@o", obligatorio)));
        }

        var despues = await LeerCamposAsync(tipoUnidadId, ct);
        await registro.BitacoraAsync(
            "tal_recepcion_campo", tipoUnidadId, "editar", antes.Campos.ToDictionary(c => c.Campo, c => (object?)c.Obligatorio), despues.Campos.ToDictionary(c => c.Campo, c => (object?)c.Obligatorio), ct);
        return Resultado.Correcto(despues);
    }
}
