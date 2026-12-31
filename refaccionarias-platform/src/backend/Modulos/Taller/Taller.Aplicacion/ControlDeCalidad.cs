using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Control de calidad y regreso a trabajo (SPEC-TAL-004 §6.1 punto 4; BR-TAL-018 y BR-TAL-020; IT-536, OC-17). Registrar es una transacción en el orden del modelo común E: la orden
/// (<c>FOR UPDATE</c>) primero, sus líneas, los técnicos; al final renglones, bitácora y eventos. La lista es un dato de la sucursal (no se inventa) y la revisión independiente, un
/// parámetro. No mueve inventario, ni cambia líneas, presupuesto o precios: el retrabajo se mide y no se cobra.
/// </summary>
public sealed class ControlDeCalidad(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, IParametros parametros, IUsuarios usuarios,
    IGeneradorIdentificador identificadores)
{
    public const string ParametroRevisionIndependiente = "tal.calidad_revision_independiente";

    private sealed record Punto(Guid Id, int Numero, string Texto, string Tipo, bool Obligatorio);

    private sealed record Respondido(Punto Punto, string? Respuesta, string? Nota);

    private sealed record Retrabajo(Guid ActividadId, Guid? LineaId, string Descripcion, Guid TecnicoId);

    private sealed record Forma(string Resultado, IReadOnlyList<PruebaDeCalidad> Pruebas, IReadOnlyList<Retrabajo> Retrabajos, string? Motivo, string? Observaciones);

    // ---------- Consultar ----------

    /// <summary>Las rondas de la orden, de la primera a la última. Nulo si la orden no existe para el usuario (alcance del técnico).</summary>
    public async Task<IReadOnlyList<ControlCalidadDto>?> ListarAsync(Guid ordenId, CancellationToken ct)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        return await consulta.CargarAsync(ordenId, bloquear: false, ct) is null ? null : await RondasAsync(actor, ordenId, null, ct);
    }

    // ---------- Registrar ----------

    public async Task<Resultado<ControlCalidadRespuesta>> RegistrarAsync(Guid ordenId, ControlCalidadPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }

        var actor = Actor.De(contexto.SesionRequerida);
        var forma = Validar(p);
        if (!forma.EsCorrecto)
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(forma.Error!);
        }

        var (resultado, pruebas, retrabajos, motivo, observaciones) = forma.Valor;
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var controlId = p.ControlId!.Value;
        if ((await sql.ListarAsync(
            "SELECT orden_id FROM tal_control_calidad WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", l => (Guid?)l.GetGuid(0), ct,
            ("@i", controlId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).Primero() is { } deLaOrden)
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(
                ErroresTaller.ControlRepetido(deLaOrden == ordenId ? (await RondasAsync(actor, ordenId, controlId, ct))[0] : null));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Calidad.AdmiteRevisar(orden.Estado))
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        // Vale la última ronda.
        var ultima = (await sql.ListarAsync(
            "SELECT ronda, resultado FROM tal_control_calidad WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY ronda DESC LIMIT 1",
            l => ((int Ronda, string Resultado)?)(l.GetInt32(0), l.GetString(1)), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).Primero();
        if (!Calidad.AdmiteRonda(ultima?.Resultado, resultado))
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(ErroresTaller.CalidadAprobada());
        }

        // BR-TAL-018: encendido, quien revisa no trabajó en la orden (tramos de trabajo o retrabajo), aunque ya no esté asignado. Sin autorización que lo salte.
        var independiente = await parametros.ObtenerAsync(ParametroRevisionIndependiente, ct) is not { EsCorrecto: true } parametro || parametro.Valor.EsVerdadero;
        if (independiente && await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_actividad_tramo r INNER JOIN tal_actividad a ON a.id = r.actividad_id INNER JOIN tal_tecnico t ON t.id = r.tecnico_id "
            + "WHERE a.orden_id = @o AND a.clase IN ('trabajo', 'retrabajo') AND t.usuario_id = @usr AND r.empresa_id = @e AND r.sucursal_id = @s", ct,
            ("@o", ordenId), ("@usr", actor.UsuarioId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) > 0)
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(ErroresTaller.RevisorTrabajoEnLaOrden());
        }

        var lista = await ResponderListaAsync(actor, orden.UnidadTipoId, p, ct);
        if (!lista.EsCorrecto)
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(lista.Error!);
        }

        var (listaId, respondidos) = lista.Valor;
        if (listaId is null && pruebas.Count == 0 && observaciones is null)
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(ErroresTaller.SinContenidoDeCalidad());
        }

        if (!Calidad.PruebasPermitenPasar(resultado, pruebas))
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(ErroresTaller.PruebaIncorrecta());
        }

        if (await ValidarRetrabajosAsync(actor, ordenId, retrabajos, ct) is { } malRetrabajo)
        {
            return Resultado.Fallo<ControlCalidadRespuesta>(malRetrabajo);
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var ronda = (ultima?.Ronda ?? 0) + 1;
        await InsertarAsync(actor, ahora, controlId, ordenId, ronda, listaId, resultado, motivo, observaciones, independiente, respondidos, pruebas, retrabajos, ct);

        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        var detalle = JsonSerializer.Serialize(new { controlId, ronda, retrabajos = retrabajos.Select(r => r.ActividadId) });
        var renglon = new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, motivo, detalle);
        if (resultado == Calidad.NoPasa)
        {
            var cambio = dominio.CambiarEstado(EstadosDeOrden.EnProceso, "calidad_no_pasa", renglon);
            if (!cambio.EsCorrecto)
            {
                return Resultado.Fallo<ControlCalidadRespuesta>(cambio.Error!);
            }
        }
        else
        {
            dominio.Registrar("calidad_pasa", renglon);
        }

        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        await registro.BitacoraAsync(
            "tal_control_calidad", controlId, "registrar", null,
            new Dictionary<string, object?>
            {
                ["ordenId"] = ordenId,
                ["ronda"] = ronda,
                ["resultado"] = Calidad.ResultadoApi(resultado),
                ["motivo"] = motivo,
                ["revisionIndependiente"] = independiente,
            }, ct);

        var control = (await RondasAsync(actor, ordenId, controlId, ct))[0];
        var detalleDeOrden = (await consulta.ObtenerAsync(ordenId, ct, conAlcance: false))!;
        await registro.EventoAsync(actor, EventosDeTaller.CalidadRegistrada, new { control, orden = AbrirOrden.CuerpoDeEvento(detalleDeOrden) }, ct);
        if (dominio.Estado != orden.Estado)
        {
            await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento(detalleDeOrden), ct);
        }

        return Resultado.Correcto(new ControlCalidadRespuesta(
            controlId, ronda, Calidad.ResultadoApi(resultado), EstadosDeOrden.ACamelCase(dominio.Estado!), detalleDeOrden.Acciones, orden.Version + 1));
    }

    // ---------- Comunes ----------

    /// <summary>La forma de lo recibido; lo que depende de la orden se valida después, con ella bloqueada.</summary>
    private static Resultado<Forma> Validar(ControlCalidadPeticion p)
    {
        var errores = new List<DetalleError>();
        if (p.ControlId is null || p.ControlId == Guid.Empty)
        {
            errores.Add(new DetalleError("controlId", "Es obligatorio: el identificador del control, generado por la terminal."));
        }

        var resultado = Calidad.Resultado(p.Resultado);
        if (resultado is null)
        {
            errores.Add(new DetalleError("resultado", "Debe ser pasa o noPasa."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        var motivo = Utiles.Limpio(p.Motivo);
        if (motivo is { Length: > Calidad.MotivoMaximo })
        {
            errores.Add(new DetalleError("motivo", $"Admite hasta {Calidad.MotivoMaximo} caracteres."));
        }

        var observaciones = Utiles.Limpio(p.Observaciones);
        if (observaciones is { Length: > Calidad.ObservacionesMaximas })
        {
            errores.Add(new DetalleError("observaciones", $"Admite hasta {Calidad.ObservacionesMaximas} caracteres."));
        }

        var pruebas = new List<PruebaDeCalidad>();
        var pedidas = p.Pruebas ?? [];
        if (pedidas.Count > Calidad.PruebasMaximas)
        {
            errores.Add(new DetalleError("pruebas", $"Admite hasta {Calidad.PruebasMaximas}."));
        }

        for (var i = 0; i < pedidas.Count; i++)
        {
            var (descripcion, medicion, nota) = (Utiles.Limpio(pedidas[i]?.Descripcion), Utiles.Limpio(pedidas[i]?.Medicion), Utiles.Limpio(pedidas[i]?.Nota));
            var de = Calidad.ResultadoDePrueba(pedidas[i]?.Resultado);
            if (descripcion is null || descripcion.Length > Calidad.DescripcionMaxima)
            {
                errores.Add(new DetalleError($"pruebas[{i}].descripcion", $"Es obligatoria, hasta {Calidad.DescripcionMaxima} caracteres."));
            }

            if (de is null)
            {
                errores.Add(new DetalleError($"pruebas[{i}].resultado", "Debe ser correcta, incorrecta o noAplica."));
            }

            if (medicion is { Length: > Calidad.MedicionMaxima })
            {
                errores.Add(new DetalleError($"pruebas[{i}].medicion", $"Admite hasta {Calidad.MedicionMaxima} caracteres."));
            }

            if (nota is { Length: > Calidad.NotaMaxima })
            {
                errores.Add(new DetalleError($"pruebas[{i}].nota", $"Admite hasta {Calidad.NotaMaxima} caracteres."));
            }

            pruebas.Add(new PruebaDeCalidad(descripcion ?? string.Empty, de ?? string.Empty, medicion, nota));
        }

        var retrabajos = new List<Retrabajo>();
        var trabajos = p.Retrabajos ?? [];
        if (trabajos.Count > Calidad.RetrabajosMaximos)
        {
            errores.Add(new DetalleError("retrabajos", $"Admite hasta {Calidad.RetrabajosMaximos}."));
        }

        var vistos = new HashSet<Guid>();
        for (var i = 0; i < trabajos.Count; i++)
        {
            var r = trabajos[i];
            var descripcion = Utiles.Limpio(r?.Descripcion);
            if (r?.ActividadId is not { } id || id == Guid.Empty || !vistos.Add(id))
            {
                errores.Add(new DetalleError($"retrabajos[{i}].actividadId", "Es obligatorio y no se repite: lo genera la terminal."));
            }

            if (descripcion is null || descripcion.Length > Actividades.DescripcionMaxima)
            {
                errores.Add(new DetalleError($"retrabajos[{i}].descripcion", $"Es obligatoria, hasta {Actividades.DescripcionMaxima} caracteres."));
            }

            if (r?.TecnicoId is not { } tecnico || tecnico == Guid.Empty)
            {
                errores.Add(new DetalleError($"retrabajos[{i}].tecnicoId", "Es obligatorio."));
            }

            retrabajos.Add(new Retrabajo(r?.ActividadId ?? Guid.Empty, r?.LineaId, descripcion ?? string.Empty, r?.TecnicoId ?? Guid.Empty));
        }

        if (resultado == Calidad.Pasa && trabajos.Count > 0)
        {
            errores.Add(new DetalleError("retrabajos", "Solo al regresar la orden a trabajo (noPasa)."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<Forma>(ErroresTaller.DatosInvalidos(errores));
        }

        if (resultado == Calidad.NoPasa)
        {
            var faltan = new List<DetalleError>();
            if (motivo is null)
            {
                faltan.Add(new DetalleError("motivo", "Es obligatorio."));
            }

            if (retrabajos.Count == 0)
            {
                faltan.Add(new DetalleError("retrabajos", "Se necesita al menos uno."));
            }

            if (faltan.Count > 0)
            {
                return Resultado.Fallo<Forma>(ErroresTaller.RetrabajoRequerido(faltan));
            }
        }

        // El motivo es del regreso a trabajo: una ronda que pasa no lo guarda.
        return Resultado.Correcto(new Forma(resultado!, pruebas, retrabajos, resultado == Calidad.NoPasa ? motivo : null, observaciones));
    }

    /// <summary>La lista de calidad vigente para el tipo de unidad (la del tipo o, si no hay, la general) y lo contestado. Sin lista vigente, ninguna.</summary>
    private async Task<Resultado<(Guid? ListaId, IReadOnlyList<Respondido> Respondidos)>> ResponderListaAsync(Actor actor, Guid tipoUnidadId, ControlCalidadPeticion p, CancellationToken ct)
    {
        var vigente = (await sql.ListarAsync(
            "SELECT id FROM tal_lista_verificacion WHERE empresa_id = @e AND momento = 'calidad' AND activa = 1 AND (tipo_unidad_id = @t OR tipo_unidad_id IS NULL) ORDER BY tipo_unidad_id IS NULL, id LIMIT 1",
            l => (Guid?)l.GetGuid(0), ct, ("@e", actor.EmpresaId), ("@t", tipoUnidadId))).Primero();
        var pedidas = p.Respuestas ?? [];
        if (vigente is null)
        {
            return p.ListaId is null && pedidas.Count == 0
                ? Resultado.Correcto<(Guid?, IReadOnlyList<Respondido>)>((null, []))
                : Fallo(ErroresTaller.ListaDeCalidadNoVigente());
        }

        if (p.ListaId is { } otra && otra != vigente)
        {
            return Fallo(ErroresTaller.ListaDeCalidadNoVigente());
        }

        var puntos = await sql.ListarAsync(
            "SELECT id, numero, texto, tipo_respuesta, obligatorio FROM tal_lista_verificacion_punto WHERE lista_id = @l AND empresa_id = @e AND activo = 1 ORDER BY numero",
            l => new Punto(l.GetGuid(0), l.GetInt32(1), l.GetString(2), l.GetString(3), l.GetBoolean(4)), ct, ("@l", vigente), ("@e", actor.EmpresaId));
        var errores = new List<DetalleError>();
        var contestados = new Dictionary<Guid, Respondido>();
        foreach (var x in pedidas)
        {
            if (x?.PuntoId is not { } id || puntos.FirstOrDefault(q => q.Id == id) is not { } punto || contestados.ContainsKey(id))
            {
                errores.Add(new DetalleError($"respuestas[{x?.PuntoId}]", "Cada respuesta es de un punto vigente de la lista, sin repetir."));
                continue;
            }

            var (respuesta, nota) = (Utiles.Limpio(x.Respuesta), Utiles.Limpio(x.Nota));
            if (respuesta is not null && !TiposDeRespuesta.EsValida(punto.Tipo, respuesta))
            {
                errores.Add(new DetalleError($"respuestas[{id}]", "La respuesta no es de las que admite el punto."));
            }

            if (nota is { Length: > Calidad.NotaMaxima })
            {
                errores.Add(new DetalleError($"respuestas[{id}].nota", $"Admite hasta {Calidad.NotaMaxima} caracteres."));
            }
            else if (Calidad.ExigeNota(respuesta) && nota is null)
            {
                errores.Add(new DetalleError($"respuestas[{id}].nota", "Es obligatoria con una respuesta «no» o «mal»."));
            }

            contestados[id] = new Respondido(punto, respuesta, nota);
        }

        if (errores.Count > 0)
        {
            return Fallo(ErroresTaller.DatosInvalidos(errores));
        }

        var faltan = new List<DetalleError>();
        if (p.ListaId is null)
        {
            faltan.Add(new DetalleError("listaId", "Es obligatoria: hay una lista de calidad vigente."));
        }

        faltan.AddRange(puntos.Where(q => q.Obligatorio && contestados.GetValueOrDefault(q.Id)?.Respuesta is null)
            .Select(q => new DetalleError($"respuestas[{q.Id}]", "El punto es obligatorio.")));
        if (faltan.Count > 0)
        {
            return Fallo(ErroresTaller.FaltanDatosDeCalidad(faltan));
        }

        return Resultado.Correcto<(Guid?, IReadOnlyList<Respondido>)>(
            (vigente, [.. contestados.Values.Where(r => r.Respuesta is not null || r.Nota is not null).OrderBy(r => r.Punto.Numero)]));

        static Resultado<(Guid?, IReadOnlyList<Respondido>)> Fallo(ErrorRegla error) => Resultado.Fallo<(Guid?, IReadOnlyList<Respondido>)>(error);
    }

    /// <summary>
    /// Las reglas de crear una actividad (SPEC-TAL-003 §6.1 puntos 2 y 4) aplicadas a cada retrabajo: identificador sin usar, línea de la orden autorizada o ya realizada
    /// (BR-TAL-003) y técnico de la sucursal, activo y asignado a la orden.
    /// </summary>
    private async Task<ErrorRegla?> ValidarRetrabajosAsync(Actor actor, Guid ordenId, IReadOnlyList<Retrabajo> retrabajos, CancellationToken ct)
    {
        if (retrabajos.Count == 0)
        {
            return null;
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        foreach (var r in retrabajos)
        {
            if (await sql.ContarAsync(
                "SELECT COUNT(*) FROM tal_actividad WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", ct, ("@a", r.ActividadId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) > 0)
            {
                return ErroresTaller.ActividadRepetida(null);
            }

            if (r.LineaId is { } lineaId
                && lineas.FirstOrDefault(l => l.Id == lineaId) is not { Estado: AutorizacionesDelCliente.Autorizada or Refacciones.Realizada })
            {
                return ErroresTaller.LineaNoAutorizada();
            }

            var tecnico = (await sql.ListarAsync(
                "SELECT activo FROM tal_tecnico WHERE id = @t AND empresa_id = @e AND sucursal_id = @s FOR SHARE", l => (bool?)l.GetBoolean(0), ct,
                ("@t", r.TecnicoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).Primero();
            if (tecnico is null)
            {
                return ErroresTaller.NoExiste("El técnico");
            }

            if (tecnico == false)
            {
                return ErroresTaller.TecnicoNoActivo();
            }

            if (await sql.ContarAsync(
                "SELECT COUNT(*) FROM tal_asignacion WHERE orden_id = @o AND tecnico_id = @t AND hasta IS NULL AND empresa_id = @e AND sucursal_id = @s", ct,
                ("@o", ordenId), ("@t", r.TecnicoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) == 0)
            {
                return ErroresTaller.NoAsignado();
            }
        }

        return null;
    }

    private async Task InsertarAsync(
        Actor actor, DateTimeOffset ahora, Guid controlId, Guid ordenId, int ronda, Guid? listaId, string resultado, string? motivo, string? observaciones, bool independiente,
        IReadOnlyList<Respondido> respondidos, IReadOnlyList<PruebaDeCalidad> pruebas, IReadOnlyList<Retrabajo> retrabajos, CancellationToken ct)
    {
        (string, object?)[] comun = [.. Utiles.Origen(actor, ahora), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)];
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_control_calidad (id, empresa_id, sucursal_id, orden_id, ronda, lista_id, resultado, motivo, observaciones, reviso_id, revision_independiente, momento, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @r, @l, @res, @m, @obs, @u, @ind, @ahora, {Utiles.ValoresDeCreacion})", ct,
                comun.Con(("@id", controlId), ("@o", ordenId), ("@r", ronda), ("@l", listaId), ("@res", resultado), ("@m", motivo), ("@obs", observaciones), ("@ind", independiente)));
            foreach (var r in respondidos)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO tal_verificacion_respuesta (id, empresa_id, sucursal_id, orden_id, momento, punto_id, numero, punto_texto, tipo_respuesta, obligatorio, respuesta, nota, ronda, "
                    + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, 'calidad', @p, @n, @t, @tr, @ob, @res, @nota, @r, {Utiles.ValoresDeCreacion})", ct,
                    comun.Con(("@id", identificadores.Nuevo()), ("@o", ordenId), ("@p", r.Punto.Id), ("@n", r.Punto.Numero), ("@t", r.Punto.Texto), ("@tr", r.Punto.Tipo),
                        ("@ob", r.Punto.Obligatorio), ("@res", r.Respuesta), ("@nota", r.Nota), ("@r", ronda)));
            }

            for (var i = 0; i < pruebas.Count; i++)
            {
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO tal_control_calidad_prueba (id, empresa_id, sucursal_id, control_id, numero, descripcion, resultado, medicion, nota, {Utiles.ColumnasDeCreacion}) "
                    + $"VALUES (@id, @e, @s, @c, @n, @d, @res, @med, @nota, {Utiles.ValoresDeCreacion})", ct,
                    comun.Con(("@id", identificadores.Nuevo()), ("@c", controlId), ("@n", i + 1), ("@d", pruebas[i].Descripcion), ("@res", pruebas[i].Resultado),
                        ("@med", pruebas[i].Medicion), ("@nota", pruebas[i].Nota)));
            }

            foreach (var r in retrabajos)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO tal_actividad (id, empresa_id, sucursal_id, orden_id, orden_linea_id, control_calidad_id, clase, descripcion, tecnico_id, estado, "
                    + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @l, @c, 'retrabajo', @d, @t, 'pendiente', {Utiles.ValoresDeCreacion})", ct,
                    comun.Con(("@id", r.ActividadId), ("@o", ordenId), ("@l", r.LineaId), ("@c", controlId), ("@d", r.Descripcion), ("@t", r.TecnicoId)));
            }
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otro aparato registró la ronda (o alguno de sus identificadores) en este instante: se repite entera.
            throw new OperacionGanadaPorOtraException("Otra petición registró este control de calidad.", ex);
        }
    }

    /// <summary>Las rondas de la orden (o solo la pedida) con sus respuestas, pruebas y retrabajos.</summary>
    private async Task<IReadOnlyList<ControlCalidadDto>> RondasAsync(Actor actor, Guid ordenId, Guid? controlId, CancellationToken ct)
    {
        (string, object?)[] k = [("@o", ordenId), ("@c", controlId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)];
        var rondas = await sql.ListarAsync(
            "SELECT id, ronda, resultado, lista_id, motivo, observaciones, reviso_id, revision_independiente, momento FROM tal_control_calidad "
            + "WHERE orden_id = @o AND (@c IS NULL OR id = @c) AND empresa_id = @e AND sucursal_id = @s ORDER BY ronda",
            l => (Id: l.GetGuid(0), Ronda: l.GetInt32(1), Resultado: l.GetString(2), Lista: Utiles.GuidONulo(l, 3), Motivo: Utiles.TextoONulo(l, 4), Observaciones: Utiles.TextoONulo(l, 5),
                Reviso: l.GetGuid(6), Independiente: l.GetBoolean(7), Momento: ComandosSql.Fecha(l, 8)), ct, k);
        if (rondas.Count == 0)
        {
            return [];
        }

        var respuestas = (await sql.ListarAsync(
            "SELECT ronda, punto_id, numero, punto_texto, tipo_respuesta, obligatorio, respuesta, nota FROM tal_verificacion_respuesta "
            + "WHERE orden_id = @o AND momento = 'calidad' AND empresa_id = @e AND sucursal_id = @s ORDER BY ronda, numero, punto_id",
            l => (Ronda: l.GetInt32(0), Dto: new RespuestaGuardadaDto(l.GetGuid(1), l.GetInt32(2), l.GetString(3), l.GetString(4), l.GetBoolean(5), Utiles.TextoONulo(l, 6), Utiles.TextoONulo(l, 7))), ct,
            k)).ToLookup(x => x.Ronda, x => x.Dto);
        var pruebas = (await sql.ListarAsync(
            "SELECT p.control_id, p.numero, p.descripcion, p.resultado, p.medicion, p.nota FROM tal_control_calidad_prueba p INNER JOIN tal_control_calidad c ON c.id = p.control_id "
            + "WHERE c.orden_id = @o AND p.empresa_id = @e AND p.sucursal_id = @s ORDER BY p.numero",
            l => (Control: l.GetGuid(0), Dto: new PruebaDeCalidadDto(l.GetInt32(1), l.GetString(2), Calidad.ResultadoDePruebaApi(l.GetString(3)), Utiles.TextoONulo(l, 4), Utiles.TextoONulo(l, 5))), ct,
            k)).ToLookup(x => x.Control, x => x.Dto);
        var retrabajos = await sql.ListarAsync(
            "SELECT a.control_calidad_id, a.id, a.orden_linea_id, a.descripcion, a.tecnico_id, t.usuario_id, a.estado FROM tal_actividad a INNER JOIN tal_tecnico t ON t.id = a.tecnico_id "
            + "WHERE a.orden_id = @o AND a.control_calidad_id IS NOT NULL AND a.empresa_id = @e AND a.sucursal_id = @s ORDER BY a.creado_en, a.id",
            l => (Control: l.GetGuid(0), Id: l.GetGuid(1), Linea: Utiles.GuidONulo(l, 2), Descripcion: l.GetString(3), Tecnico: l.GetGuid(4), Usuario: l.GetGuid(5), Estado: l.GetString(6)), ct, k);
        var nombres = await usuarios.ObtenerAsync(rondas.Select(r => r.Reviso).Concat(retrabajos.Select(r => r.Usuario)).Distinct(), ct);
        string Nombre(Guid usuario) => nombres.TryGetValue(usuario, out var u) ? u.Nombre : string.Empty;
        return [.. rondas.Select(r => new ControlCalidadDto(
            r.Id, r.Ronda, Calidad.ResultadoApi(r.Resultado), r.Lista, r.Motivo, r.Observaciones, new ReferenciaDeTercero(r.Reviso, Nombre(r.Reviso)), r.Independiente, r.Momento,
            [.. respuestas[r.Ronda]], [.. pruebas[r.Id]],
            [.. retrabajos.Where(t => t.Control == r.Id).Select(t => new RetrabajoDto(t.Id, t.Linea, t.Descripcion, new ReferenciaDeTercero(t.Tecnico, Nombre(t.Usuario)), Actividades.EstadoApi(t.Estado)))]))];
    }
}
