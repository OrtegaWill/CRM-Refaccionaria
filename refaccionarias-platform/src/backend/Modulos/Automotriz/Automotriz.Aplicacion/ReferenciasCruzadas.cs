using System.Text.Json.Serialization;
using Plataforma.Automotriz.Contratos;
using Plataforma.Automotriz.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

public sealed record ReferenciaCruzadaDto(
    Guid Id,
    string NumeroOrigen,
    string NumeroOrigenNormalizado,
    string NumeroDestino,
    string NumeroDestinoNormalizado,
    string Tipo,
    string Direccion,
    string? Nota,
    string Fuente,
    string Estado,
    Guid? VersionCatalogoId,
    string Origen,
    int Version);

public sealed record DatosDeReferenciaNueva(string? NumeroOrigen, string? NumeroDestino, string? Tipo, string? Nota, string? Fuente);

/// <summary>Cambio de una referencia cruzada: los extremos y el tipo no se editan. Un campo ausente no cambia; <c>nota: null</c> la borra.</summary>
public sealed record CambioDeReferencia(string? Nota, string? Fuente, string? Estado, int? Version, [property: JsonIgnore] IReadOnlySet<string>? Presentes = null);

/// <summary>
/// Referencias cruzadas entre números (SPEC-AUT-001 §5.1; FR-AUT-005; BR-AUT-003, BR-AUT-004). Una equivalencia es bidireccional; en una sustitución el destino
/// sustituye al origen y no al revés. Los dos extremos se normalizan con la misma función que todo número (<see cref="NormalizadorNumeroParte"/>) y se guarda el
/// original. Una sola fila por par: la bidireccionalidad se resuelve al buscar, no con filas espejo.
/// </summary>
public sealed class AdministrarReferenciasCruzadas(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private const int LongitudNota = 500;
    private const int LongitudFuente = 200;
    private const int ProfundidadMaximaDeCadena = 50;

    private const string Columnas =
        "r.id, r.numero_origen, r.numero_origen_normalizado, r.numero_destino, r.numero_destino_normalizado, r.tipo, r.direccion, r.nota, r.fuente, r.estado, r.version_catalogo_id, r.empresa_id, r.version";

    public async Task<Resultado<PaginaDeDatos<ReferenciaCruzadaDto>>> ListarAsync(
        SesionActual sesion, string? numero, string? tipo, string? estado, Guid? versionId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var errores = new List<DetalleError>();
        if (tipo is not null && tipo is not (CatalogosDeAutomotriz.TipoEquivalente or CatalogosDeAutomotriz.TipoSustitucion))
        {
            errores.Add(new DetalleError("tipo", "Valores: equivalente, sustitucion."));
        }

        if (estado is not null && estado is not (CatalogosDeAutomotriz.Vigente or CatalogosDeAutomotriz.Retirada or FiltroDeEstado.Todos))
        {
            errores.Add(new DetalleError("estado", "Valores: vigente, retirada, todos."));
        }

        var normalizado = string.IsNullOrWhiteSpace(numero) ? null : NormalizadorNumeroParte.Normalizar(numero);
        if (normalizado is { Length: 0 })
        {
            errores.Add(new DetalleError("numero", "No deja ningún carácter al normalizarlo."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeDatos<ReferenciaCruzadaDto>>(ErroresAutomotriz.DatosInvalidos(errores));
        }

        // Diseño 2026-12: «todos» son las efectivas más las retiradas.
        var todos = versionId is null && estado == FiltroDeEstado.Todos;
        var soloEfectivas = versionId is null && estado is not (CatalogosDeAutomotriz.Retirada or FiltroDeEstado.Todos);
        var donde = $"WHERE {SqlDeAutomotriz.Visible("r")} AND (@n IS NULL OR r.numero_origen_normalizado = @n OR r.numero_destino_normalizado = @n) AND (@tp IS NULL OR r.tipo = @tp) AND (@ver IS NULL OR r.version_catalogo_id = @ver)"
            + (estado == CatalogosDeAutomotriz.Retirada ? " AND r.estado = 'retirada'" : string.Empty)
            + (soloEfectivas ? $" AND {SqlDeAutomotriz.Efectiva("r", "va")}" : string.Empty)
            + (todos ? $" AND ({SqlDeAutomotriz.Efectiva("r", "va")} OR r.estado = 'retirada')" : string.Empty);
        var desde = "FROM aut_referencia_cruzada r " + (soloEfectivas || todos ? SqlDeAutomotriz.UnirVersionActiva("r", "va") + " " : string.Empty);
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@n", normalizado), ("@tp", tipo), ("@ver", versionId) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) " + desde + donde, cancelacion, p);
        var datos = await sql.ListarAsync(
            "SELECT " + Columnas + " " + desde + donde + " ORDER BY r.numero_origen_normalizado, r.numero_destino_normalizado, r.tipo, r.id LIMIT @t OFFSET @s", Mapa, cancelacion,
            [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<ReferenciaCruzadaDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public Task<Resultado<ReferenciaCruzadaDto>> CrearAsync(SesionActual sesion, DatosDeReferenciaNueva datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var origen = ValidacionAutomotriz.Numero("numeroOrigen", datos.NumeroOrigen, errores, out var origenNormalizado);
                var destino = ValidacionAutomotriz.Numero("numeroDestino", datos.NumeroDestino, errores, out var destinoNormalizado);
                var fuente = ValidacionAutomotriz.Texto("fuente", datos.Fuente, LongitudFuente, errores);
                var nota = ValidacionAutomotriz.TextoOpcional("nota", datos.Nota, LongitudNota, errores);
                if (datos.Tipo is not (CatalogosDeAutomotriz.TipoEquivalente or CatalogosDeAutomotriz.TipoSustitucion))
                {
                    errores.Add(new DetalleError("tipo", "Valores: equivalente, sustitucion."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.DatosInvalidos(errores));
                }

                if (origenNormalizado.Length == 0)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.NumeroVacioError("numeroOrigen"));
                }

                if (destinoNormalizado.Length == 0)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.NumeroVacioError("numeroDestino"));
                }

                if (origenNormalizado == destinoNormalizado)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.ReferenciaConsigo());
                }

                var tipo = datos.Tipo!;
                if (await BuscarParAsync(sesion.EmpresaId, tipo, origenNormalizado, destinoNormalizado, ct) is { } existente)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.ReferenciaYaExiste(existente));
                }

                if (tipo == CatalogosDeAutomotriz.TipoSustitucion)
                {
                    await TomarCerrojoDeSustitucionesAsync(sesion, ct);
                }

                if (tipo == CatalogosDeAutomotriz.TipoSustitucion && await FormaCicloAsync(sesion.EmpresaId, origenNormalizado, destinoNormalizado, null, ct))
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.CicloDeSustitucion());
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO aut_referencia_cruzada (id, empresa_id, numero_origen, numero_origen_normalizado, numero_destino, numero_destino_normalizado, tipo, direccion, nota, fuente, estado, " + Utiles.ColumnasDeCreacion + ") "
                        + $"VALUES (@id, @e, @no, @non, @nd, @ndn, @tp, @di, @nt, @fu, 'vigente', {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(
                            ("@id", id), ("@e", sesion.EmpresaId), ("@no", origen), ("@non", origenNormalizado), ("@nd", destino), ("@ndn", destinoNormalizado), ("@tp", tipo),
                            ("@di", tipo == CatalogosDeAutomotriz.TipoEquivalente ? CatalogosDeAutomotriz.DireccionBidireccional : CatalogosDeAutomotriz.DireccionOrigenADestino), ("@nt", nota), ("@fu", fuente)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    var otro = await BuscarParAsync(sesion.EmpresaId, tipo, origenNormalizado, destinoNormalizado, ct);
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.ReferenciaYaExiste(otro ?? Guid.Empty));
                }

                var creada = (await BuscarAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("aut_referencia_cruzada", id, "alta", null, Foto(creada), ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.ReferenciaCruzadaRegistrada, new { id, creada.Tipo, creada.Direccion, creada.NumeroOrigenNormalizado, creada.NumeroDestinoNormalizado }, ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<ReferenciaCruzadaDto>> EditarAsync(SesionActual sesion, Guid id, CambioDeReferencia datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await BuscarAsync(sesion.EmpresaId, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.NoExiste("Referencia cruzada"));
                }

                if (actual.Origen == CatalogosDeAutomotriz.OrigenPlataforma)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.DeLaPlataforma("Referencia cruzada"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.VersionObsoleta("Referencia cruzada"));
                }

                var errores = new List<DetalleError>();
                var nota = Utiles.Presente(datos.Presentes, "nota") ? ValidacionAutomotriz.TextoOpcional("nota", datos.Nota, LongitudNota, errores) : actual.Nota;
                var fuente = Utiles.Presente(datos.Presentes, "fuente") ? ValidacionAutomotriz.Texto("fuente", datos.Fuente, LongitudFuente, errores) : actual.Fuente;
                var estado = datos.Estado ?? actual.Estado;
                if (estado is not (CatalogosDeAutomotriz.Vigente or CatalogosDeAutomotriz.Retirada))
                {
                    errores.Add(new DetalleError("estado", "Valores: vigente, retirada."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.DatosInvalidos(errores));
                }

                if (actual.Estado == CatalogosDeAutomotriz.Retirada && estado == CatalogosDeAutomotriz.Vigente && actual.Tipo == CatalogosDeAutomotriz.TipoSustitucion)
                {
                    await TomarCerrojoDeSustitucionesAsync(sesion, ct);
                }

                if (actual.Estado == CatalogosDeAutomotriz.Retirada && estado == CatalogosDeAutomotriz.Vigente && actual.Tipo == CatalogosDeAutomotriz.TipoSustitucion
                    && await FormaCicloAsync(sesion.EmpresaId, actual.NumeroOrigenNormalizado, actual.NumeroDestinoNormalizado, id, ct))
                {
                    return Resultado.Fallo<ReferenciaCruzadaDto>(ErroresAutomotriz.CicloDeSustitucion());
                }

                _ = await sql.EjecutarAsync(
                    $"UPDATE aut_referencia_cruzada SET nota = @nt, fuente = @fu, estado = @es, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                    ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@nt", nota), ("@fu", fuente), ("@es", estado), ("@id", id), ("@e", sesion.EmpresaId)));
                var cambiada = (await BuscarAsync(sesion.EmpresaId, id, false, ct))!;
                var (a, d) = RegistroDeCambios.Diferencia(Foto(actual), Foto(cambiada));
                await registro.BitacoraAsync("aut_referencia_cruzada", id, "cambio", a, d, ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.ReferenciaCruzadaActualizada, new { id, cambiada.Estado }, ct);
                return Resultado.Correcto(cambiada);
            },
            cancelacion);
    }

    // ---------- apoyo ----------

    /// <summary>
    /// Serializa las operaciones que agregan o reactivan sustituciones de la empresa: la regla del ciclo mira varias filas y ninguna llave única la protege. El cerrojo
    /// es una fila por empresa que se bloquea hasta confirmar o revertir; quien llega después ve lo que confirmó el primero.
    /// </summary>
    private Task TomarCerrojoDeSustitucionesAsync(SesionActual sesion, CancellationToken ct) =>
        Cerrojos.TomarAsync(sql, reloj, sesion.EmpresaId, Cerrojos.Sustitucion, ct);

    /// <summary>El mismo par y tipo en cualquier estado; en una equivalencia (A, B) es lo mismo que (B, A). Solo dentro de lo que la empresa ve.</summary>
    private async Task<Guid?> BuscarParAsync(Guid empresaId, string tipo, string origen, string destino, CancellationToken ct) =>
        (await sql.ListarAsync(
            $"SELECT r.id FROM aut_referencia_cruzada r WHERE {SqlDeAutomotriz.Visible("r")} AND r.tipo = @tp AND ((r.numero_origen_normalizado = @o AND r.numero_destino_normalizado = @d) OR (@tp = 'equivalente' AND r.numero_origen_normalizado = @d AND r.numero_destino_normalizado = @o)) ORDER BY r.id LIMIT 1",
            l => (Guid?)l.GetGuid(0), ct, ("@tp", tipo), ("@o", origen), ("@d", destino), ("@e", empresaId))) is { Count: > 0 } r ? r[0] : null;

    /// <summary>
    /// ¿Agregar «<paramref name="origen"/> sustituida por <paramref name="destino"/>» cierra un ciclo? Sí si desde el destino se llega al origen siguiendo sustituciones
    /// efectivas. Quien llama ya tiene el cerrojo de sustituciones de la empresa, así que dos sustituciones opuestas a la vez no se cruzan.
    /// </summary>
    private async Task<bool> FormaCicloAsync(Guid empresaId, string origen, string destino, Guid? excluirId, CancellationToken ct)
    {
        var visitados = new HashSet<string>(StringComparer.Ordinal) { destino };
        var frontera = new List<string> { destino };
        for (var nivel = 0; nivel < ProfundidadMaximaDeCadena && frontera.Count > 0; nivel++)
        {
            var siguientes = new List<string>();
            foreach (var lote in frontera.Chunk(200))
            {
                var lista = string.Join(", ", lote.Select((_, i) => "@x" + i));
                var parametros = new List<(string, object?)> { ("@e", empresaId), ("@ex", excluirId) };
                parametros.AddRange(lote.Select((v, i) => ("@x" + i, (object?)v)));
                var destinos = await sql.ListarAsync(
                    $"SELECT DISTINCT r.numero_destino_normalizado FROM aut_referencia_cruzada r {SqlDeAutomotriz.UnirVersionActiva("r", "va")} WHERE r.tipo = 'sustitucion' AND {SqlDeAutomotriz.Visible("r")} "
                    + $"AND {SqlDeAutomotriz.Efectiva("r", "va")} AND (@ex IS NULL OR r.id <> @ex) AND r.numero_origen_normalizado IN ({lista})",
                    l => l.GetString(0), ct, [.. parametros]);
                foreach (var d in destinos)
                {
                    if (d == origen)
                    {
                        return true;
                    }

                    if (visitados.Add(d))
                    {
                        siguientes.Add(d);
                    }
                }
            }

            frontera = siguientes;
        }

        return false;
    }

    private async Task<ReferenciaCruzadaDto?> BuscarAsync(Guid empresaId, Guid id, bool bloquear, CancellationToken ct) =>
        await sql.PrimeroAsync(
            $"SELECT {Columnas} FROM aut_referencia_cruzada r WHERE r.id = @i AND {SqlDeAutomotriz.Visible("r")}" + (bloquear ? " FOR UPDATE" : string.Empty), Mapa, ct, ("@i", id), ("@e", empresaId));

    private static ReferenciaCruzadaDto Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetString(4), l.GetString(5), l.GetString(6), Lectura.TextoONulo(l, 7), l.GetString(8), l.GetString(9),
            Lectura.GuidONulo(l, 10), Utiles.OrigenDe(Lectura.GuidONulo(l, 11)), l.GetInt32(12));

    private static Dictionary<string, object?> Foto(ReferenciaCruzadaDto r) =>
        new() { ["numeroOrigen"] = r.NumeroOrigen, ["numeroDestino"] = r.NumeroDestino, ["tipo"] = r.Tipo, ["direccion"] = r.Direccion, ["nota"] = r.Nota, ["fuente"] = r.Fuente, ["estado"] = r.Estado };
}
