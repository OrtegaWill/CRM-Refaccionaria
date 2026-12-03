using Plataforma.Automotriz.Contratos;
using Plataforma.Automotriz.Dominio;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

public sealed record ConceptoResumenDto(string Codigo, string Nombre);

public sealed record VinculoDto(Guid Id, Guid ConceptoId, Guid ParteReferenciaId, ConceptoResumenDto Concepto, ParteResumenDto Parte, string TipoOpcion, bool Activo, int Version);

public sealed record DatosDeVinculoNuevo(Guid? ConceptoId, Guid? ParteReferenciaId, string? TipoOpcion);

public sealed record CambioDeVinculo(string? TipoOpcion, bool? Activo, int? Version);

/// <summary>Vínculos entre un concepto comercial de CAT y una parte de referencia (SPEC-AUT-001 §5.1; FR-AUT-004). Se desactivan con <c>activo: false</c>; no se borran. El concepto se pide a CAT por su contrato.</summary>
public sealed class AdministrarVinculos(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores, IConceptos conceptos)
{
    private const string Seleccion =
        "SELECT v.id, v.concepto_id, v.parte_referencia_id, p.numero, p.descripcion, v.tipo_opcion, v.activo, v.version FROM aut_vinculo_concepto v JOIN aut_parte_referencia p ON p.id = v.parte_referencia_id ";

    private sealed record Fila(Guid Id, Guid ConceptoId, Guid ParteReferenciaId, string Numero, string? Descripcion, string TipoOpcion, bool Activo, int Version);

    public async Task<PaginaDeDatos<VinculoDto>> ListarAsync(SesionActual sesion, Guid? conceptoId, Guid? parteReferenciaId, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        const string Donde = "WHERE v.empresa_id = @e AND (@c IS NULL OR v.concepto_id = @c) AND (@p IS NULL OR v.parte_referencia_id = @p) ";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@c", conceptoId), ("@p", parteReferenciaId) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM aut_vinculo_concepto v " + Donde, cancelacion, p);
        var filas = await sql.ListarAsync(Seleccion + Donde + "ORDER BY p.numero_normalizado, v.id LIMIT @t OFFSET @s", Mapa, cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return new PaginaDeDatos<VinculoDto>(await HidratarAsync(sesion.EmpresaId, filas, cancelacion), pagina.Pagina, pagina.Tamano, total);
    }

    public Task<Resultado<VinculoDto>> CrearAsync(SesionActual sesion, DatosDeVinculoNuevo datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.ConceptoId is null || datos.ConceptoId == Guid.Empty)
                {
                    errores.Add(new DetalleError("conceptoId", "Es obligatorio."));
                }

                if (datos.ParteReferenciaId is null || datos.ParteReferenciaId == Guid.Empty)
                {
                    errores.Add(new DetalleError("parteReferenciaId", "Es obligatorio."));
                }

                if (!CatalogosDeAutomotriz.EsTipoDeOpcion(datos.TipoOpcion))
                {
                    errores.Add(new DetalleError("tipoOpcion", "Valores: " + string.Join(", ", CatalogosDeAutomotriz.TiposDeOpcion) + "."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<VinculoDto>(ErroresAutomotriz.DatosInvalidos(errores));
                }

                var concepto = await conceptos.ObtenerAsync(sesion.EmpresaId, datos.ConceptoId!.Value, ct);
                if (concepto is null || concepto.Estado == "inactivo" || concepto.Tipo != "producto")
                {
                    return Resultado.Fallo<VinculoDto>(ErroresAutomotriz.VinculoConcepto());
                }

                if (await sql.ContarAsync($"SELECT COUNT(*) FROM aut_parte_referencia p WHERE p.id = @i AND {SqlDeAutomotriz.Visible("p")}", ct, ("@i", datos.ParteReferenciaId), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<VinculoDto>(ErroresAutomotriz.VinculoParte());
                }

                if (await BuscarParAsync(sesion.EmpresaId, datos.ConceptoId.Value, datos.ParteReferenciaId!.Value, ct) is { } existente)
                {
                    return Resultado.Fallo<VinculoDto>(ErroresAutomotriz.VinculoYaExiste(existente));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO aut_vinculo_concepto (id, empresa_id, concepto_id, parte_referencia_id, tipo_opcion, activo, " + Utiles.ColumnasDeCreacion + $") VALUES (@id, @e, @c, @p, @t, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", datos.ConceptoId), ("@p", datos.ParteReferenciaId), ("@t", datos.TipoOpcion)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<VinculoDto>(ErroresAutomotriz.VinculoYaExiste(await BuscarParAsync(sesion.EmpresaId, datos.ConceptoId.Value, datos.ParteReferenciaId!.Value, ct) ?? Guid.Empty));
                }

                var creado = (await BuscarAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("aut_vinculo_concepto", id, "alta", null, Foto(creado), ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.VinculoRegistrado, new { id, conceptoId = creado.ConceptoId, parteReferenciaId = creado.ParteReferenciaId, creado.TipoOpcion }, ct);
                return Resultado.Correcto(creado);
            },
            cancelacion);
    }

    public Task<Resultado<VinculoDto>> EditarAsync(SesionActual sesion, Guid id, CambioDeVinculo datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<VinculoDto>(ErroresAutomotriz.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await BuscarAsync(sesion.EmpresaId, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<VinculoDto>(ErroresAutomotriz.NoExiste("Vínculo"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<VinculoDto>(ErroresAutomotriz.VersionObsoleta("Vínculo"));
                }

                if (datos.TipoOpcion is not null && !CatalogosDeAutomotriz.EsTipoDeOpcion(datos.TipoOpcion))
                {
                    return Resultado.Fallo<VinculoDto>(ErroresAutomotriz.DatoInvalido("tipoOpcion", "Valores: " + string.Join(", ", CatalogosDeAutomotriz.TiposDeOpcion) + "."));
                }

                var tipo = datos.TipoOpcion ?? actual.TipoOpcion;
                var activo = datos.Activo ?? actual.Activo;
                _ = await sql.EjecutarAsync(
                    $"UPDATE aut_vinculo_concepto SET tipo_opcion = @t, activo = @a, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                    ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@t", tipo), ("@a", activo), ("@id", id), ("@e", sesion.EmpresaId)));
                var cambiado = (await BuscarAsync(sesion.EmpresaId, id, false, ct))!;
                var (a, d) = RegistroDeCambios.Diferencia(Foto(actual), Foto(cambiado));
                await registro.BitacoraAsync("aut_vinculo_concepto", id, "cambio", a, d, ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.VinculoActualizado, new { id, cambiado.TipoOpcion, cambiado.Activo }, ct);
                return Resultado.Correcto(cambiado);
            },
            cancelacion);
    }

    private async Task<Guid?> BuscarParAsync(Guid empresaId, Guid conceptoId, Guid parteId, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT v.id FROM aut_vinculo_concepto v WHERE v.empresa_id = @e AND v.concepto_id = @c AND v.parte_referencia_id = @p LIMIT 1", l => (Guid?)l.GetGuid(0), ct,
            ("@e", empresaId), ("@c", conceptoId), ("@p", parteId))) is { Count: > 0 } r ? r[0] : null;

    private async Task<VinculoDto?> BuscarAsync(Guid empresaId, Guid id, bool bloquear, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(Seleccion + "WHERE v.id = @i AND v.empresa_id = @e" + (bloquear ? " FOR UPDATE OF v" : string.Empty), Mapa, ct, ("@i", id), ("@e", empresaId));
        return filas.Count == 0 ? null : (await HidratarAsync(empresaId, filas, ct))[0];
    }

    private static Fila Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), Lectura.TextoONulo(l, 4), l.GetString(5), l.GetBoolean(6), l.GetInt32(7));

    private async Task<IReadOnlyList<VinculoDto>> HidratarAsync(Guid empresaId, IReadOnlyList<Fila> filas, CancellationToken ct)
    {
        var ids = filas.Select(f => f.ConceptoId).Distinct().ToArray();
        var resumenes = ids.Length == 0 ? new Dictionary<Guid, ConceptoResumen>() : (await conceptos.ObtenerVariosAsync(empresaId, ids, ct)).ToDictionary(k => k.Key, v => v.Value);
        return
        [
            .. filas.Select(f => new VinculoDto(
                f.Id, f.ConceptoId, f.ParteReferenciaId,
                resumenes.TryGetValue(f.ConceptoId, out var c) ? new ConceptoResumenDto(c.Codigo, c.Nombre) : new ConceptoResumenDto(string.Empty, string.Empty),
                new ParteResumenDto(f.Numero, f.Descripcion), f.TipoOpcion, f.Activo, f.Version)),
        ];
    }

    private static Dictionary<string, object?> Foto(VinculoDto v) => new() { ["tipoOpcion"] = v.TipoOpcion, ["activo"] = v.Activo };
}

public sealed record NumeroAlternoDto(Guid Id, Guid ConceptoId, string Numero, string NumeroNormalizado, bool Activo, int Version);

public sealed record DatosDeNumeroAlternoNuevo(Guid? ConceptoId, string? Numero);

public sealed record CambioDeNumeroAlterno(string? Numero, bool? Activo, int? Version);

/// <summary>Números alternos de un concepto (SPEC-AUT-001 §5.1; FR-AUT-004; BR-AUT-003). El normalizado lo calcula el servidor con <see cref="NormalizadorNumeroParte"/>; nunca se envía.</summary>
public sealed class AdministrarNumerosAlternos(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores, IConceptos conceptos)
{
    private const string Columnas = "n.id, n.concepto_id, n.numero, n.numero_normalizado, n.activo, n.version";

    public async Task<Resultado<PaginaDeDatos<NumeroAlternoDto>>> ListarAsync(SesionActual sesion, Guid? conceptoId, string? numero, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var normalizado = string.IsNullOrWhiteSpace(numero) ? null : NormalizadorNumeroParte.Normalizar(numero);
        if (normalizado is { Length: 0 })
        {
            return Resultado.Fallo<PaginaDeDatos<NumeroAlternoDto>>(ErroresAutomotriz.NumeroVacioError("numero"));
        }

        const string Donde = "WHERE n.empresa_id = @e AND (@c IS NULL OR n.concepto_id = @c) AND (@n IS NULL OR n.numero_normalizado = @n) ";
        var p = new (string, object?)[] { ("@e", sesion.EmpresaId), ("@c", conceptoId), ("@n", normalizado) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM aut_numero_alterno n " + Donde, cancelacion, p);
        var datos = await sql.ListarAsync(
            $"SELECT {Columnas} FROM aut_numero_alterno n " + Donde + "ORDER BY n.numero_normalizado, n.id LIMIT @t OFFSET @s", Mapa, cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<NumeroAlternoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public Task<Resultado<NumeroAlternoDto>> CrearAsync(SesionActual sesion, DatosDeNumeroAlternoNuevo datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.ConceptoId is null || datos.ConceptoId == Guid.Empty)
                {
                    errores.Add(new DetalleError("conceptoId", "Es obligatorio."));
                }

                var numero = ValidacionAutomotriz.Numero("numero", datos.Numero, errores, out var normalizado);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.DatosInvalidos(errores));
                }

                if (normalizado.Length == 0)
                {
                    return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.NumeroVacioError("numero"));
                }

                var concepto = await conceptos.ObtenerAsync(sesion.EmpresaId, datos.ConceptoId!.Value, ct);
                if (concepto is null)
                {
                    return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.DatoInvalido("conceptoId", "No existe."));
                }

                if (await BuscarRepetidoAsync(sesion.EmpresaId, datos.ConceptoId.Value, normalizado, ct) is { } existente)
                {
                    return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.NumeroYaExiste(existente));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO aut_numero_alterno (id, empresa_id, concepto_id, numero, numero_normalizado, activo, " + Utiles.ColumnasDeCreacion + $") VALUES (@id, @e, @c, @n, @nn, 1, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", datos.ConceptoId), ("@n", numero), ("@nn", normalizado)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.NumeroYaExiste(await BuscarRepetidoAsync(sesion.EmpresaId, datos.ConceptoId.Value, normalizado, ct) ?? Guid.Empty));
                }

                var creado = (await BuscarAsync(sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("aut_numero_alterno", id, "alta", null, Foto(creado), ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.NumeroAlternoRegistrado, new { id, conceptoId = creado.ConceptoId, creado.NumeroNormalizado }, ct);
                return Resultado.Correcto(creado);
            },
            cancelacion);
    }

    public Task<Resultado<NumeroAlternoDto>> EditarAsync(SesionActual sesion, Guid id, CambioDeNumeroAlterno datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await BuscarAsync(sesion.EmpresaId, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.NoExiste("Número alterno"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.VersionObsoleta("Número alterno"));
                }

                var numero = actual.Numero;
                var normalizado = actual.NumeroNormalizado;
                if (datos.Numero is not null)
                {
                    var errores = new List<DetalleError>();
                    numero = ValidacionAutomotriz.Numero("numero", datos.Numero, errores, out normalizado);
                    if (errores.Count > 0)
                    {
                        return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.DatosInvalidos(errores));
                    }

                    if (normalizado.Length == 0)
                    {
                        return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.NumeroVacioError("numero"));
                    }

                    if (normalizado != actual.NumeroNormalizado && await BuscarRepetidoAsync(sesion.EmpresaId, actual.ConceptoId, normalizado, ct) is { } existente)
                    {
                        return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.NumeroYaExiste(existente));
                    }
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        $"UPDATE aut_numero_alterno SET numero = @n, numero_normalizado = @nn, activo = @a, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@n", numero), ("@nn", normalizado), ("@a", datos.Activo ?? actual.Activo), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<NumeroAlternoDto>(ErroresAutomotriz.NumeroYaExiste(await BuscarRepetidoAsync(sesion.EmpresaId, actual.ConceptoId, normalizado, ct) ?? Guid.Empty));
                }

                var cambiado = (await BuscarAsync(sesion.EmpresaId, id, false, ct))!;
                var (a, d) = RegistroDeCambios.Diferencia(Foto(actual), Foto(cambiado));
                await registro.BitacoraAsync("aut_numero_alterno", id, "cambio", a, d, ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.NumeroAlternoActualizado, new { id, cambiado.NumeroNormalizado, cambiado.Activo }, ct);
                return Resultado.Correcto(cambiado);
            },
            cancelacion);
    }

    private async Task<Guid?> BuscarRepetidoAsync(Guid empresaId, Guid conceptoId, string normalizado, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT n.id FROM aut_numero_alterno n WHERE n.empresa_id = @e AND n.concepto_id = @c AND n.numero_normalizado = @n LIMIT 1", l => (Guid?)l.GetGuid(0), ct,
            ("@e", empresaId), ("@c", conceptoId), ("@n", normalizado))) is { Count: > 0 } r ? r[0] : null;

    private async Task<NumeroAlternoDto?> BuscarAsync(Guid empresaId, Guid id, bool bloquear, CancellationToken ct) =>
        await sql.PrimeroAsync($"SELECT {Columnas} FROM aut_numero_alterno n WHERE n.id = @i AND n.empresa_id = @e" + (bloquear ? " FOR UPDATE" : string.Empty), Mapa, ct, ("@i", id), ("@e", empresaId));

    private static NumeroAlternoDto Mapa(System.Data.Common.DbDataReader l) => new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetBoolean(4), l.GetInt32(5));

    private static Dictionary<string, object?> Foto(NumeroAlternoDto n) => new() { ["numero"] = n.Numero, ["numeroNormalizado"] = n.NumeroNormalizado, ["activo"] = n.Activo };
}
