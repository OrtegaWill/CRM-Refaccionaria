using System.Text.Json.Serialization;
using Plataforma.Automotriz.Contratos;
using Plataforma.Automotriz.Dominio;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

public sealed record ParteResumenDto(string Numero, string? Descripcion);

public sealed record DescripcionDeConfiguracionDto(string Marca, string Modelo, int Anio, string? Motor, string Region);

public sealed record PersonaDto(Guid Id, string Nombre);

public sealed record AplicacionDto(
    Guid Id,
    Guid ParteReferenciaId,
    ParteResumenDto Parte,
    Guid ConfiguracionId,
    DescripcionDeConfiguracionDto Configuracion,
    string Posicion,
    string Lado,
    string? Nota,
    string Fuente,
    string Estado,
    bool Revisada,
    PersonaDto? RevisadaPor,
    DateTimeOffset? RevisadaEn,
    Guid? VersionCatalogoId,
    string Origen,
    int Version,
    DateTimeOffset CreadoEn);

public sealed record DatosDeAplicacionNueva(Guid? ParteReferenciaId, Guid? ConfiguracionId, string? Posicion, string? Lado, string? Nota, string? Fuente);

/// <summary>Cambio de una aplicación. Un campo ausente no cambia; <c>nota: null</c> la borra. La parte y la configuración no se editan.</summary>
public sealed record CambioDeAplicacion(
    string? Posicion, string? Lado, string? Nota, string? Fuente, string? Estado, int? Version, [property: JsonIgnore] IReadOnlySet<string>? Presentes = null);

public sealed record RevisionDeAplicacion(string? Nota, int? Version);

public sealed record FiltroDeAplicaciones(
    Guid? ParteReferenciaId, Guid? ConfiguracionId, Guid? ConceptoId, bool? Revisada, string? Estado, Guid? VersionId, string? Origen);

/// <summary>
/// Aplicaciones: qué parte aplica a qué configuración, con posición y lado (SPEC-AUT-001 §5.1; FR-AUT-006; BR-AUT-001, BR-AUT-007). Una captura manual nace sin revisar,
/// es de la empresa y no pertenece a ninguna versión; cualquier cambio de posición o lado la devuelve a «sin revisar». Nunca se borran: se retiran.
/// </summary>
public sealed class AdministrarAplicaciones(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores, IUsuarios usuarios, IConceptos conceptos)
{
    private const int LongitudNota = 500;
    private const int LongitudFuente = 200;

    private const string Seleccion =
        "SELECT a.id, a.parte_referencia_id, p.numero, p.descripcion, a.configuracion_id, mv.nombre, mo.nombre, c.anio, c.motor, c.region, a.posicion, a.lado, a.nota, a.fuente, a.estado, "
        + "a.revisada, a.revisada_por, a.revisada_en, a.version_catalogo_id, a.empresa_id, a.version, a.creado_en ";

    private const string Union =
        "FROM aut_aplicacion a JOIN aut_parte_referencia p ON p.id = a.parte_referencia_id JOIN aut_configuracion c ON c.id = a.configuracion_id "
        + "JOIN aut_modelo_vehiculo mo ON mo.id = c.modelo_id JOIN aut_marca_vehiculo mv ON mv.id = mo.marca_id ";

    // ---------- consulta ----------

    public async Task<Resultado<PaginaDeDatos<AplicacionDto>>> ListarAsync(SesionActual sesion, FiltroDeAplicaciones filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.ParteReferenciaId is null && filtro.ConfiguracionId is null && filtro.ConceptoId is null)
        {
            return Resultado.Fallo<PaginaDeDatos<AplicacionDto>>(ErroresAutomotriz.DatoInvalido("parteReferenciaId", "Se exige al menos uno de parteReferenciaId, configuracionId o conceptoId."));
        }

        var errores = new List<DetalleError>();
        if (filtro.Estado is not null && filtro.Estado is not (CatalogosDeAutomotriz.Vigente or CatalogosDeAutomotriz.Retirada or FiltroDeEstado.Todos))
        {
            errores.Add(new DetalleError("estado", "Valores: vigente, retirada, todos."));
        }

        if (filtro.Origen is not null && filtro.Origen is not (CatalogosDeAutomotriz.OrigenPlataforma or CatalogosDeAutomotriz.OrigenEmpresa))
        {
            errores.Add(new DetalleError("origen", "Valores: plataforma, empresa."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeDatos<AplicacionDto>>(ErroresAutomotriz.DatosInvalidos(errores));
        }

        if (filtro.ParteReferenciaId is { } parte && await ExisteVisibleAsync("aut_parte_referencia", parte, sesion.EmpresaId, cancelacion) is false)
        {
            return Resultado.Fallo<PaginaDeDatos<AplicacionDto>>(ErroresAutomotriz.NoExiste("Parte de referencia"));
        }

        if (filtro.ConfiguracionId is { } cfg && await ExisteVisibleAsync("aut_configuracion", cfg, sesion.EmpresaId, cancelacion) is false)
        {
            return Resultado.Fallo<PaginaDeDatos<AplicacionDto>>(ErroresAutomotriz.NoExiste("Configuración"));
        }

        if (filtro.ConceptoId is { } concepto && await conceptos.ObtenerAsync(sesion.EmpresaId, concepto, cancelacion) is null)
        {
            return Resultado.Fallo<PaginaDeDatos<AplicacionDto>>(ErroresAutomotriz.NoExiste("Concepto"));
        }

        // Por omisión, las efectivas; pedir una versión o las retiradas muestra lo que esa petición nombra.
        // Diseño 2026-12: «todos» son las efectivas más las retiradas.
        var todos = filtro.VersionId is null && filtro.Estado == FiltroDeEstado.Todos;
        var soloEfectivas = filtro.VersionId is null && filtro.Estado is not (CatalogosDeAutomotriz.Retirada or FiltroDeEstado.Todos);
        var donde = $"WHERE {SqlDeAutomotriz.Visible("a")}"
            + " AND (@pr IS NULL OR a.parte_referencia_id = @pr) AND (@cf IS NULL OR a.configuracion_id = @cf)"
            + " AND (@cp IS NULL OR a.parte_referencia_id IN (SELECT v.parte_referencia_id FROM aut_vinculo_concepto v WHERE v.concepto_id = @cp AND v.empresa_id = @e AND v.activo = 1))"
            + " AND (@rv IS NULL OR a.revisada = @rv) AND (@ver IS NULL OR a.version_catalogo_id = @ver)"
            + " AND (@org IS NULL OR (@org = 'plataforma' AND a.empresa_id IS NULL) OR (@org = 'empresa' AND a.empresa_id IS NOT NULL))"
            + (filtro.Estado == CatalogosDeAutomotriz.Retirada ? " AND a.estado = 'retirada'" : string.Empty)
            + (soloEfectivas ? $" AND {SqlDeAutomotriz.Efectiva("a", "va")}" : string.Empty)
            + (todos ? $" AND ({SqlDeAutomotriz.Efectiva("a", "va")} OR a.estado = 'retirada')" : string.Empty);
        var unir = Union + (soloEfectivas || todos ? SqlDeAutomotriz.UnirVersionActiva("a", "va") + " " : string.Empty);
        var p = new (string, object?)[]
        {
            ("@e", sesion.EmpresaId), ("@pr", filtro.ParteReferenciaId), ("@cf", filtro.ConfiguracionId), ("@cp", filtro.ConceptoId),
            ("@rv", filtro.Revisada), ("@ver", filtro.VersionId), ("@org", filtro.Origen),
        };
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) " + unir + donde, cancelacion, p);
        var filas = await sql.ListarAsync(
            Seleccion + unir + donde + " ORDER BY p.numero_normalizado, c.anio, a.posicion, a.lado, a.id LIMIT @t OFFSET @s", Mapa, cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<AplicacionDto>(await HidratarAsync(filas, cancelacion), pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<AplicacionDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var fila = await sql.PrimeroAsync(Seleccion + Union + $"WHERE a.id = @i AND {SqlDeAutomotriz.Visible("a")}", Mapa, cancelacion, ("@i", id), ("@e", sesion.EmpresaId));
        return fila is null ? Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.NoExiste("Aplicación")) : Resultado.Correcto((await HidratarAsync([fila], cancelacion))[0]);
    }

    // ---------- alta ----------

    public Task<Resultado<AplicacionDto>> CrearAsync(SesionActual sesion, DatosDeAplicacionNueva datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.ParteReferenciaId is null || datos.ParteReferenciaId == Guid.Empty)
                {
                    errores.Add(new DetalleError("parteReferenciaId", "Es obligatorio."));
                }

                if (datos.ConfiguracionId is null || datos.ConfiguracionId == Guid.Empty)
                {
                    errores.Add(new DetalleError("configuracionId", "Es obligatorio."));
                }

                var fuente = ValidacionAutomotriz.Texto("fuente", datos.Fuente, LongitudFuente, errores);
                var nota = ValidacionAutomotriz.TextoOpcional("nota", datos.Nota, LongitudNota, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.DatosInvalidos(errores));
                }

                if (!CatalogosDeAutomotriz.EsPosicion(datos.Posicion))
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.PosicionOLadoNoValido("posicion", CatalogosDeAutomotriz.Posiciones));
                }

                if (!CatalogosDeAutomotriz.EsLado(datos.Lado))
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.PosicionOLadoNoValido("lado", CatalogosDeAutomotriz.Lados));
                }

                var parteDe = await sql.PrimeroAsync(
                    $"SELECT p.tipo_parte_id, t.depende_de_motor FROM aut_parte_referencia p JOIN aut_tipo_parte t ON t.id = p.tipo_parte_id WHERE p.id = @i AND {SqlDeAutomotriz.Visible("p")}",
                    l => new ParteDeAplicacion(l.GetGuid(0), l.GetBoolean(1)), ct, ("@i", datos.ParteReferenciaId), ("@e", sesion.EmpresaId));
                if (parteDe is null)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.AplicacionSinReferencia("parteReferenciaId"));
                }

                var configuracion = await sql.PrimeroAsync(
                    $"SELECT c.modelo_id, c.anio, c.region, c.motor FROM aut_configuracion c WHERE c.id = @i AND {SqlDeAutomotriz.Visible("c")}",
                    l => new ConfiguracionDeAplicacion(l.GetGuid(0), l.GetInt32(1), l.GetString(2), Lectura.TextoONulo(l, 3)), ct, ("@i", datos.ConfiguracionId), ("@e", sesion.EmpresaId));
                if (configuracion is null)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.AplicacionSinReferencia("configuracionId"));
                }

                // BR-AUT-002: una parte que depende del motor no se aplica a una configuración sin motor; se ofrecen los motores que sí existen para ese modelo y año.
                if (parteDe.DependeDeMotor && configuracion.Motor is null)
                {
                    var motores = await sql.ListarAsync(
                        $"SELECT c.id, c.motor FROM aut_configuracion c WHERE c.modelo_id = @m AND c.anio = @a AND c.region = @r AND c.motor IS NOT NULL AND {SqlDeAutomotriz.Visible("c")} ORDER BY c.motor_clave, c.id",
                        l => new MotorDisponible(l.GetGuid(0), l.GetString(1)), ct, ("@m", configuracion.ModeloId), ("@a", configuracion.Anio), ("@r", configuracion.Region), ("@e", sesion.EmpresaId));
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.MotorRequerido(motores));
                }

                if (await BuscarRepetidaAsync(sesion.EmpresaId, datos.ParteReferenciaId!.Value, datos.ConfiguracionId!.Value, datos.Posicion!, datos.Lado!, ct) is { } existente)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.AplicacionYaExiste(existente));
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO aut_aplicacion (id, empresa_id, parte_referencia_id, configuracion_id, tipo_parte_id, posicion, lado, nota, fuente, estado, revisada, " + Utiles.ColumnasDeCreacion + ") "
                        + $"VALUES (@id, @e, @pr, @cf, @tp, @po, @la, @no, @fu, 'vigente', 0, {Utiles.ValoresDeCreacion})",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(
                            ("@id", id), ("@e", sesion.EmpresaId), ("@pr", datos.ParteReferenciaId), ("@cf", datos.ConfiguracionId), ("@tp", parteDe.TipoParteId), ("@po", datos.Posicion), ("@la", datos.Lado), ("@no", nota), ("@fu", fuente)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    var otro = await BuscarRepetidaAsync(sesion.EmpresaId, datos.ParteReferenciaId!.Value, datos.ConfiguracionId!.Value, datos.Posicion!, datos.Lado!, ct);
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.AplicacionYaExiste(otro ?? Guid.Empty));
                }

                var creada = (await ObtenerAsync(sesion, id, ct)).Valor;
                await registro.BitacoraAsync("aut_aplicacion", id, "alta", null, Foto(creada), ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.AplicacionRegistrada, new { id, parteReferenciaId = creada.ParteReferenciaId, configuracionId = creada.ConfiguracionId, creada.Posicion, creada.Lado }, ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    // ---------- cambio ----------

    public Task<Resultado<AplicacionDto>> EditarAsync(SesionActual sesion, Guid id, CambioDeAplicacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.DatoInvalido("version", "Es obligatoria."));
                }

                var actual = await BloquearAsync(sesion.EmpresaId, id, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.NoExiste("Aplicación"));
                }

                if (actual.EmpresaId is null)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.DeLaPlataforma("Aplicación"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.VersionObsoleta("Aplicación"));
                }

                var errores = new List<DetalleError>();
                var posicion = Utiles.Presente(datos.Presentes, "posicion") ? datos.Posicion : actual.Posicion;
                var lado = Utiles.Presente(datos.Presentes, "lado") ? datos.Lado : actual.Lado;
                var fuente = Utiles.Presente(datos.Presentes, "fuente") ? ValidacionAutomotriz.Texto("fuente", datos.Fuente, LongitudFuente, errores) : actual.Fuente;
                var nota = Utiles.Presente(datos.Presentes, "nota") ? ValidacionAutomotriz.TextoOpcional("nota", datos.Nota, LongitudNota, errores) : actual.Nota;
                var estado = datos.Estado ?? actual.Estado;
                if (estado is not (CatalogosDeAutomotriz.Vigente or CatalogosDeAutomotriz.Retirada))
                {
                    errores.Add(new DetalleError("estado", "Valores: vigente, retirada."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.DatosInvalidos(errores));
                }

                if (!CatalogosDeAutomotriz.EsPosicion(posicion))
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.PosicionOLadoNoValido("posicion", CatalogosDeAutomotriz.Posiciones));
                }

                if (!CatalogosDeAutomotriz.EsLado(lado))
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.PosicionOLadoNoValido("lado", CatalogosDeAutomotriz.Lados));
                }

                var cambioDeLugar = posicion != actual.Posicion || lado != actual.Lado;
                if (cambioDeLugar && await BuscarRepetidaAsync(sesion.EmpresaId, actual.ParteReferenciaId, actual.ConfiguracionId, posicion!, lado!, ct) is { } existente && existente != id)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.AplicacionYaExiste(existente));
                }

                var antes = (await ObtenerAsync(sesion, id, ct)).Valor;
                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE aut_aplicacion SET posicion = @po, lado = @la, nota = @no, fuente = @fu, estado = @es, "
                        + "revisada = IF(@cl = 1, 0, revisada), revisada_por = IF(@cl = 1, NULL, revisada_por), revisada_en = IF(@cl = 1, NULL, revisada_en), "
                        + $"{Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                        ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@po", posicion), ("@la", lado), ("@no", nota), ("@fu", fuente), ("@es", estado), ("@cl", cambioDeLugar ? 1 : 0), ("@id", id), ("@e", sesion.EmpresaId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.AplicacionYaExiste(Guid.Empty));
                }

                var cambiada = (await ObtenerAsync(sesion, id, ct)).Valor;
                var (a, d) = RegistroDeCambios.Diferencia(Foto(antes), Foto(cambiada));
                await registro.BitacoraAsync("aut_aplicacion", id, "cambio", a, d, ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.AplicacionActualizada, new { id, cambiada.Posicion, cambiada.Lado, cambiada.Estado, cambiada.Revisada }, ct);
                return Resultado.Correcto(cambiada);
            },
            cancelacion);
    }

    /// <summary>Marca la aplicación como revisada por quien la revisa y la fecha; queda en bitácora (SPEC-AUT-001 §9; BR-AUT-007).</summary>
    public Task<Resultado<AplicacionDto>> RevisarAsync(SesionActual sesion, Guid id, RevisionDeAplicacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.DatoInvalido("version", "Es obligatoria."));
                }

                // Mismo cerrojo que la carga, la activación y el descarte: una carga que reabre o cierra esta fila no corre a la vez que su revisión.
                await Cerrojos.TomarAsync(sql, reloj, sesion.EmpresaId, Cerrojos.Version, ct);
                var actual = await BloquearAsync(sesion.EmpresaId, id, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.NoExiste("Aplicación"));
                }

                if (actual.EmpresaId is null)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.DeLaPlataforma("Aplicación"));
                }

                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.VersionObsoleta("Aplicación"));
                }

                if (actual.Revisada || actual.Estado == CatalogosDeAutomotriz.Retirada)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.AplicacionTransicion(actual.Revisada ? "revisada" : "retirada"));
                }

                var errores = new List<DetalleError>();
                var nota = datos.Nota is null ? actual.Nota : ValidacionAutomotriz.TextoOpcional("nota", datos.Nota, LongitudNota, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<AplicacionDto>(ErroresAutomotriz.DatosInvalidos(errores));
                }

                var antes = (await ObtenerAsync(sesion, id, ct)).Valor;
                _ = await sql.EjecutarAsync(
                    $"UPDATE aut_aplicacion SET revisada = 1, revisada_por = @u, revisada_en = @ahora, nota = @no, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                    ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@no", nota), ("@id", id), ("@e", sesion.EmpresaId)));
                var revisada = (await ObtenerAsync(sesion, id, ct)).Valor;
                var (a, d) = RegistroDeCambios.Diferencia(Foto(antes), Foto(revisada));
                await registro.BitacoraAsync("aut_aplicacion", id, "revisar", a, d, ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.AplicacionRevisada, new { id, revisadaPor = sesion.UsuarioId, revisadaEn = revisada.RevisadaEn }, ct);
                return Resultado.Correcto(revisada);
            },
            cancelacion);
    }

    // ---------- apoyo ----------

    private async Task<bool> ExisteVisibleAsync(string tabla, Guid id, Guid empresaId, CancellationToken ct) =>
        await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla} x WHERE x.id = @i AND {SqlDeAutomotriz.Visible("x")}", ct, ("@i", id), ("@e", empresaId)) > 0;

    private async Task<Guid?> BuscarRepetidaAsync(Guid empresaId, Guid parteId, Guid configuracionId, string posicion, string lado, CancellationToken ct) =>
        (await sql.ListarAsync(
            $"SELECT a.id FROM aut_aplicacion a WHERE a.parte_referencia_id = @pr AND a.configuracion_id = @cf AND a.posicion = @po AND a.lado = @la AND {SqlDeAutomotriz.Visible("a")} ORDER BY a.id LIMIT 1",
            l => (Guid?)l.GetGuid(0), ct, ("@pr", parteId), ("@cf", configuracionId), ("@po", posicion), ("@la", lado), ("@e", empresaId))) is { Count: > 0 } r ? r[0] : null;

    private sealed record ParteDeAplicacion(Guid TipoParteId, bool DependeDeMotor);

    private sealed record ConfiguracionDeAplicacion(Guid ModeloId, int Anio, string Region, string? Motor);

    private sealed record Bloqueada(Guid Id, Guid? EmpresaId, Guid ParteReferenciaId, Guid ConfiguracionId, string Posicion, string Lado, string? Nota, string Fuente, string Estado, bool Revisada, int Version);

    private async Task<Bloqueada?> BloquearAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        await sql.PrimeroAsync(
            $"SELECT a.id, a.empresa_id, a.parte_referencia_id, a.configuracion_id, a.posicion, a.lado, a.nota, a.fuente, a.estado, a.revisada, a.version FROM aut_aplicacion a WHERE a.id = @i AND {SqlDeAutomotriz.Visible("a")} FOR UPDATE",
            l => new Bloqueada(l.GetGuid(0), Lectura.GuidONulo(l, 1), l.GetGuid(2), l.GetGuid(3), l.GetString(4), l.GetString(5), Lectura.TextoONulo(l, 6), l.GetString(7), l.GetString(8), l.GetBoolean(9), l.GetInt32(10)),
            ct, ("@i", id), ("@e", empresaId));

    private sealed record Fila(
        Guid Id, Guid ParteReferenciaId, string Numero, string? Descripcion, Guid ConfiguracionId, string Marca, string Modelo, int Anio, string? Motor, string Region, string Posicion, string Lado,
        string? Nota, string Fuente, string Estado, bool Revisada, Guid? RevisadaPor, DateTimeOffset? RevisadaEn, Guid? VersionCatalogoId, Guid? EmpresaId, int Version, DateTimeOffset CreadoEn);

    private static Fila Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), Lectura.TextoONulo(l, 3), l.GetGuid(4), l.GetString(5), l.GetString(6), l.GetInt32(7), Lectura.TextoONulo(l, 8), l.GetString(9), l.GetString(10), l.GetString(11),
            Lectura.TextoONulo(l, 12), l.GetString(13), l.GetString(14), l.GetBoolean(15), Lectura.GuidONulo(l, 16), ComandosSql.FechaONula(l, 17), Lectura.GuidONulo(l, 18), Lectura.GuidONulo(l, 19), l.GetInt32(20), ComandosSql.Fecha(l, 21));

    private async Task<IReadOnlyList<AplicacionDto>> HidratarAsync(IReadOnlyList<Fila> filas, CancellationToken ct)
    {
        var ids = filas.Where(f => f.RevisadaPor is not null).Select(f => f.RevisadaPor!.Value).Distinct().ToArray();
        var nombres = ids.Length == 0 ? new Dictionary<Guid, UsuarioResumen>() : (await usuarios.ObtenerAsync(ids, ct)).ToDictionary(k => k.Key, v => v.Value);
        return
        [
            .. filas.Select(f => new AplicacionDto(
                f.Id, f.ParteReferenciaId, new ParteResumenDto(f.Numero, f.Descripcion), f.ConfiguracionId, new DescripcionDeConfiguracionDto(f.Marca, f.Modelo, f.Anio, f.Motor, f.Region),
                f.Posicion, f.Lado, f.Nota, f.Fuente, f.Estado, f.Revisada,
                f.RevisadaPor is { } u ? new PersonaDto(u, nombres.TryGetValue(u, out var n) ? n.Nombre : string.Empty) : null,
                f.RevisadaEn, f.VersionCatalogoId, Utiles.OrigenDe(f.EmpresaId), f.Version, f.CreadoEn)),
        ];
    }

    private static Dictionary<string, object?> Foto(AplicacionDto a) =>
        new() { ["posicion"] = a.Posicion, ["lado"] = a.Lado, ["nota"] = a.Nota, ["fuente"] = a.Fuente, ["estado"] = a.Estado, ["revisada"] = a.Revisada, ["revisadaPor"] = a.RevisadaPor?.Id };
}
