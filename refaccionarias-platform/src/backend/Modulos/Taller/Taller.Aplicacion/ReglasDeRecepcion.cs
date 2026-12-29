using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>Un punto de una lista de verificación, como lo lee la validación.</summary>
public sealed record PuntoDeLista(Guid Id, int Numero, string Texto, string TipoRespuesta, bool Obligatorio, bool Activo);

/// <summary>La lista contra la que se valida una recepción y sus puntos (todos, también los inactivos: una respuesta ya guardada puede ser de uno).</summary>
public sealed record ListaResuelta(Guid Id, IReadOnlyList<PuntoDeLista> Puntos);

/// <summary>
/// Las validaciones de la recepción que comparten «Abrir» y «Editar recepción» (SPEC-TAL-001 §6.1 punto 4, validación 3; BR-TAL-020): forma de los datos, lista vigente, campos obligatorios
/// del tipo de unidad y puntos obligatorios de la lista. No inventa listas ni campos: lo que no está configurado no se exige (N1, N2).
/// </summary>
public sealed class ReglasDeRecepcion(ComandosSql sql)
{
    public const int TextoLargoMaximo = 2000;
    public const int NotaMaxima = 500;
    public const int NotaDeLecturaMaxima = 300;
    public const int PertenenciaMaxima = 300;
    public const int PertenenciasMaximas = 100;
    public const decimal LecturaMaxima = 9_999_999_999.9999m;

    /// <summary>La forma de lo recibido: tamaños, enumerados y repetidos. Todos los errores juntos, con el nombre del campo del cuerpo.</summary>
    public static List<DetalleError> ValidarForma(RecepcionPeticion r, string prefijo = "recepcion")
    {
        var e = new List<DetalleError>();
        if (r.LecturaUso is { } l && (l < 0m || l > LecturaMaxima || decimal.Round(l, 4) != l))
        {
            e.Add(new DetalleError($"{prefijo}.lecturaUso", "Va de 0 a 9999999999.9999, con hasta cuatro decimales."));
        }

        if (r.LecturaMenorNota is { } n && n.Trim().Length > NotaDeLecturaMaxima)
        {
            e.Add(new DetalleError($"{prefijo}.lecturaMenorNota", $"Admite hasta {NotaDeLecturaMaxima} caracteres."));
        }

        if (r.NivelCombustible is { } c && !NivelesDeCombustible.Todos.Contains(c))
        {
            e.Add(new DetalleError($"{prefijo}.nivelCombustible", "Debe ser vacio, 1/4, 1/2, 3/4 o lleno."));
        }

        foreach (var (campo, texto) in new[] { ("condiciones", r.Condiciones), ("observaciones", r.Observaciones) })
        {
            if (texto is { Length: > TextoLargoMaximo })
            {
                e.Add(new DetalleError($"{prefijo}.{campo}", $"Admite hasta {TextoLargoMaximo} caracteres."));
            }
        }

        var vistos = new HashSet<Guid>();
        const string sinPuntoId = "Cada respuesta lleva su puntoId.";
        foreach (var x in r.Respuestas ?? [])
        {
            if (x is null)
            {
                e.Add(new DetalleError($"{prefijo}.respuestas", sinPuntoId));
                continue;
            }

            if (x.PuntoId is not { } id || id == Guid.Empty)
            {
                e.Add(new DetalleError($"{prefijo}.respuestas", sinPuntoId));
            }
            else if (!vistos.Add(id))
            {
                e.Add(new DetalleError($"{prefijo}.respuestas[{id}]", "El punto viene repetido."));
            }

            if (x.Nota is { } nota && nota.Trim().Length > NotaMaxima)
            {
                e.Add(new DetalleError($"{prefijo}.respuestas[{x.PuntoId}]", $"La nota admite hasta {NotaMaxima} caracteres."));
            }
        }

        var lista = r.Pertenencias ?? [];
        if (lista.Count > PertenenciasMaximas)
        {
            e.Add(new DetalleError($"{prefijo}.pertenencias", $"Admite hasta {PertenenciasMaximas}."));
        }

        for (var i = 0; i < lista.Count; i++)
        {
            if (lista[i] is null)
            {
                e.Add(new DetalleError($"{prefijo}.pertenencias[{i}]", "Cada elemento lleva su clase y su descripcion."));
                continue;
            }

            if (lista[i].Clase is not ("pertenencia" or "dano"))
            {
                e.Add(new DetalleError($"{prefijo}.pertenencias[{i}].clase", "Debe ser pertenencia o dano."));
            }

            if (string.IsNullOrWhiteSpace(lista[i].Descripcion) || lista[i].Descripcion!.Trim().Length > PertenenciaMaxima)
            {
                e.Add(new DetalleError($"{prefijo}.pertenencias[{i}].descripcion", $"Es obligatoria y admite hasta {PertenenciaMaxima} caracteres."));
            }
        }

        return e;
    }

    /// <summary>La lista vigente de ingreso: la del tipo de unidad o, si no tiene propia, la general. Nulo si el negocio no ha capturado ninguna.</summary>
    public async Task<Guid?> ListaVigenteAsync(Guid empresaId, Guid tipoUnidadId, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT id FROM tal_lista_verificacion WHERE empresa_id = @e AND momento = 'ingreso' AND activa = 1 AND (tipo_unidad_id = @t OR tipo_unidad_id IS NULL) ORDER BY (tipo_unidad_id IS NULL), id LIMIT 1",
            l => l.GetGuid(0), cancelacion, ("@e", empresaId), ("@t", tipoUnidadId));
        return filas.Count == 0 ? null : filas[0];
    }

    public async Task<ListaResuelta?> CargarListaAsync(Guid empresaId, Guid listaId, CancellationToken cancelacion)
    {
        var existe = await sql.ListarAsync("SELECT 1 FROM tal_lista_verificacion WHERE id = @i AND empresa_id = @e", l => l.GetInt32(0), cancelacion, ("@i", listaId), ("@e", empresaId));
        if (existe.Count == 0)
        {
            return null;
        }

        var puntos = await sql.ListarAsync(
            "SELECT id, numero, texto, tipo_respuesta, obligatorio, activo FROM tal_lista_verificacion_punto WHERE lista_id = @l AND empresa_id = @e ORDER BY numero",
            l => new PuntoDeLista(l.GetGuid(0), l.GetInt32(1), l.GetString(2), l.GetString(3), l.GetBoolean(4), l.GetBoolean(5)), cancelacion, ("@l", listaId), ("@e", empresaId));
        return new ListaResuelta(listaId, puntos);
    }

    /// <summary>
    /// Valida la lista pedida y los campos obligatorios. <paramref name="listaYaGuardada"/> es la lista de la recepción existente (al editar): seguir en ella no exige que siga vigente
    /// y, si no se pide lista, las respuestas se validan contra ella.
    /// Devuelve la lista resuelta (nula si no hay) o el error: <c>tal.lista.no_vigente</c> o <c>BR-TAL-020</c> con un renglón por faltante.
    /// </summary>
    public async Task<Resultado<ListaResuelta?>> ValidarAsync(
        Guid empresaId, Guid tipoUnidadId, string? sintomas, DateTimeOffset? fechaPrometida, RecepcionPeticion r, Guid? listaYaGuardada, CancellationToken cancelacion)
    {
        var vigente = await ListaVigenteAsync(empresaId, tipoUnidadId, cancelacion);
        ListaResuelta? lista = null;
        if (r.ListaId is { } pedida)
        {
            if (pedida != vigente && pedida != listaYaGuardada)
            {
                return Resultado.Fallo<ListaResuelta?>(ErroresTaller.ListaFueraDeVigencia());
            }

            lista = await CargarListaAsync(empresaId, pedida, cancelacion);
            if (lista is null)
            {
                return Resultado.Fallo<ListaResuelta?>(ErroresTaller.ListaFueraDeVigencia());
            }
        }

        var faltan = new List<DetalleError>();
        var obligatorios = await sql.ListarAsync(
            "SELECT campo FROM tal_recepcion_campo WHERE empresa_id = @e AND tipo_unidad_id = @t AND obligatorio = 1", l => l.GetString(0), cancelacion, ("@e", empresaId), ("@t", tipoUnidadId));
        foreach (var campo in CamposDeRecepcion.Todos.Where(obligatorios.Contains))
        {
            var presente = campo switch
            {
                CamposDeRecepcion.LecturaUso => r.LecturaUso is not null,
                CamposDeRecepcion.NivelCombustible => r.NivelCombustible is not null,
                CamposDeRecepcion.Condiciones => !string.IsNullOrWhiteSpace(r.Condiciones),
                CamposDeRecepcion.Sintomas => !string.IsNullOrWhiteSpace(sintomas),
                CamposDeRecepcion.FechaPrometida => fechaPrometida is not null,
                _ => (r.Pertenencias ?? []).Count > 0,
            };
            if (!presente)
            {
                faltan.Add(new DetalleError(CamposDeRecepcion.RutaDeError(campo), "Es obligatorio para este tipo de unidad."));
            }
        }

        // Una lista vigente con puntos obligatorios activos exige elegirla: omitir listaId no salta los puntos obligatorios.
        if (lista is null && vigente is { } v && (await CargarListaAsync(empresaId, v, cancelacion)) is { } deLaVigente && deLaVigente.Puntos.Any(p => p.Activo && p.Obligatorio))
        {
            faltan.Add(new DetalleError("recepcion.listaId", "Es obligatoria: la lista vigente tiene puntos obligatorios."));
        }

        // Sin listaId, al editar, los valores se revisan contra la lista guardada, que es donde se escriben (IT-1242). Los puntos obligatorios siguen saliendo solo de la pedida.
        var deLosValores = lista ?? (r.Respuestas is { Count: > 0 } && listaYaGuardada is { } guardada ? await CargarListaAsync(empresaId, guardada, cancelacion) : null);
        var respuestas = (r.Respuestas ?? []).Where(x => x.PuntoId is not null).ToDictionary(x => x.PuntoId!.Value);
        if (deLosValores is not null)
        {
            foreach (var x in respuestas.Values)
            {
                var punto = deLosValores.Puntos.FirstOrDefault(p => p.Id == x.PuntoId);
                if (punto is null)
                {
                    return Resultado.Fallo<ListaResuelta?>(ErroresTaller.DatoInvalido($"recepcion.respuestas[{x.PuntoId}]", "El punto no es de la lista."));
                }

                if (!string.IsNullOrWhiteSpace(x.Respuesta) && !TiposDeRespuesta.EsValida(punto.TipoRespuesta, x.Respuesta.Trim()))
                {
                    return Resultado.Fallo<ListaResuelta?>(ErroresTaller.DatoInvalido($"recepcion.respuestas[{x.PuntoId}]", "La respuesta no es de las que admite el punto."));
                }
            }
        }

        if (lista is not null)
        {
            foreach (var p in lista.Puntos.Where(p => p.Activo && p.Obligatorio))
            {
                if (!respuestas.TryGetValue(p.Id, out var x) || string.IsNullOrWhiteSpace(x.Respuesta))
                {
                    faltan.Add(new DetalleError($"recepcion.respuestas[{p.Id}]", "El punto es obligatorio."));
                }
            }
        }

        return faltan.Count > 0 ? Resultado.Fallo<ListaResuelta?>(ErroresTaller.Faltantes(faltan)) : Resultado.Correcto<ListaResuelta?>(lista);
    }
}
