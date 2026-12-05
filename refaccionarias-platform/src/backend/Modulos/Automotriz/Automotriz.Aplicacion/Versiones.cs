using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Plataforma.Automotriz.Contratos;
using Plataforma.Automotriz.Dominio;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

public sealed record ErrorDeFilaDto(string Seccion, int Fila, string? Columna, string Codigo, string Mensaje);

public sealed record UsuarioDeVersionDto(Guid Id, string? Nombre);

/// <summary>Versión del catálogo (SPEC-AUT-001 §5.1). <c>Errores</c> trae la página pedida (en la carga, los primeros 100); <c>TotalErrores</c> cuenta todos.</summary>
public sealed record VersionDto(
    Guid Id,
    int Numero,
    string Estado,
    string NombreArchivo,
    string Hash,
    int TotalFilas,
    int FilasProcesadas,
    int FilasConError,
    JsonElement Resumen,
    IReadOnlyList<ErrorDeFilaDto> Errores,
    int TotalErrores,
    UsuarioDeVersionDto? CreadoPor,
    DateTimeOffset CreadoEn,
    DateTimeOffset? ValidadaEn,
    DateTimeOffset? ActivadaEn,
    string? MotivoDescarte,
    string Origen,
    int Version,
    int Avance = 100);

public sealed record ResultadoDeCarga(VersionDto Version, bool Nueva, bool EnSegundoPlano = false);

public sealed record DatosDeActivacion(int? Version);

public sealed record DatosDeDescarte(string? Motivo, int? Version);

/// <summary>
/// Versiones del catálogo (SPEC-AUT-001 §5.1; FR-AUT-003, BR-AUT-005; DEC-123, DEC-156). Cada aplicación y referencia cruzada vive en el rango
/// <c>version_desde..version_hasta</c> contra la versión activa de su alcance: cargar una versión no cambia lo que se ve (lo nuevo nace con <c>desde</c> = N,
/// lo que el paquete ya no trae recibe <c>hasta</c> = N, que solo cuenta cuando N sea la activa) y activarla es cambiar el estado de dos versiones en una sola
/// transacción. Los cambios de contenido de filas ya visibles se guardan en la marca y se aplican al activar. Lo capturado a mano no se toca.
/// Todo (carga, activación y descarte) toma el cerrojo <c>version</c> de la empresa: una sola operación sobre las versiones a la vez.
/// </summary>
public sealed class AdministrarVersiones(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores, IUsuarios usuarios, IConceptos conceptos, LimitesDePaquete limites)
{
    private const string Columnas =
        "v.id, v.numero, v.estado, v.nombre_archivo, v.hash, v.total_filas, v.filas_procesadas, v.filas_con_error, v.resumen, v.creado_por, v.creado_en, v.validada_en, v.activada_en, v.motivo_descarte, v.empresa_id, v.version, v.avance";

    private const int ErroresEnLaCarga = 100;
    private const int ErroresGuardados = 1000;

    public async Task<Resultado<ResultadoDeCarga>> CargarAsync(SesionActual sesion, int numero, string? nombreArchivo, byte[] contenido, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(contenido);
        if (numero < 1)
        {
            return Resultado.Fallo<ResultadoDeCarga>(ErroresAutomotriz.DatoInvalido("numero", "Debe ser un entero positivo."));
        }

        var leido = LectorDePaquete.Leer(contenido, limites, Math.Max(limites.Filas, limites.FilasEnSegundoPlano));
        if (!leido.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeCarga>(leido.Error!);
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(contenido));
        var nombre = string.IsNullOrWhiteSpace(nombreArchivo) ? "paquete.zip" : Path.GetFileName(nombreArchivo.Trim());
        nombre = nombre.Length > 255 ? nombre[..255] : nombre;
        var secciones = leido.Valor;
        return await operacion.EjecutarAsync(
            async ct =>
            {
                await TomarCerrojoAsync(sesion, ct);
                await Cerrojos.TomarAsync(sql, reloj, sesion.EmpresaId, Cerrojos.Sustitucion, ct);
                var existente = (await sql.ListarAsync(
                    "SELECT id, hash, estado FROM aut_version_catalogo WHERE empresa_id = @e AND numero = @n AND estado <> 'descartada'", l => (l.GetGuid(0), l.GetString(1), l.GetString(2)), ct, ("@e", sesion.EmpresaId), ("@n", numero))).Primero();
                if (existente != default)
                {
                    if (existente.Item2 != hash)
                    {
                        return Resultado.Fallo<ResultadoDeCarga>(ErroresAutomotriz.NumeroDeVersionConOtroContenido(numero));
                    }

                    if (existente.Item3 == "incompleta")
                    {
                        return Resultado.Correcto(new ResultadoDeCarga(await ReanudarAsync(sesion, existente.Item1, numero, contenido, ct), false, true));
                    }

                    var igual = (await ObtenerInternoAsync(sesion.EmpresaId, existente.Item1, ParametrosDePagina.Normalizar(1, ErroresEnLaCarga), ct))!;
                    return Resultado.Correcto(new ResultadoDeCarga(igual with { Resumen = Json("{}") }, false));
                }

                var mayor = Convert.ToInt32(await sql.EscalarAsync("SELECT COALESCE(MAX(numero), 0) FROM aut_version_catalogo WHERE empresa_id = @e AND estado IN ('activa', 'reemplazada')", ct, ("@e", sesion.EmpresaId)), CultureInfo.InvariantCulture);
                if (numero <= mayor)
                {
                    return Resultado.Fallo<ResultadoDeCarga>(ErroresAutomotriz.NumeroDeVersionNoValido(mayor));
                }

                var pendiente = (await sql.ListarAsync(
                    "SELECT numero FROM aut_version_catalogo WHERE empresa_id = @e AND estado IN ('cargando', 'incompleta', 'validada') LIMIT 1", l => l.GetInt32(0), ct, ("@e", sesion.EmpresaId))).Primero();
                if (pendiente != 0)
                {
                    return Resultado.Fallo<ResultadoDeCarga>(ErroresAutomotriz.VersionPendienteError(pendiente));
                }

                var id = identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                var total = secciones.Sum(s => s.Filas.Count);
                if (total > limites.Filas)
                {
                    // Más de 5,000 filas: se guarda el archivo y se aplica en segundo plano, por lotes (ProcesadorDeVersiones). La respuesta es 202 con la versión «cargando».
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO aut_version_catalogo (id, empresa_id, sucursal_id, numero, estado, nombre_archivo, hash, total_filas, filas_procesadas, filas_con_error, resumen, contenido, avance, " + Utiles.ColumnasDeCreacion + ") "
                        + "VALUES (@id, @e, @s, @n, 'cargando', @na, @h, @t, 0, 0, @r, @c, 0, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(sesion, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@n", numero), ("@na", nombre), ("@h", hash), ("@t", total), ("@r", "{}"), ("@c", contenido)));
                    var enCola = (await ObtenerInternoAsync(sesion.EmpresaId, id, ParametrosDePagina.Normalizar(1, ErroresEnLaCarga), ct))!;
                    await registro.BitacoraAsync(
                        "aut_version_catalogo", id, "alta", null,
                        new Dictionary<string, object?> { ["numero"] = numero, ["estado"] = "cargando", ["hash"] = hash, ["totalFilas"] = total }, ct);
                    return Resultado.Correcto(new ResultadoDeCarga(enCola, true, true));
                }

                var carga = new Carga(sesion, id, numero, ahora, await ReglasAsync(sesion.EmpresaId, ct));
                var errores = await new ValidadorDePaquete(sql, sesion.EmpresaId, carga.Reglas, conceptos).ValidarAsync(secciones, ct);
                var filasConError = errores.Select(e => (e.Seccion, e.Fila)).Distinct().Count();
                _ = await sql.EjecutarAsync(
                    "INSERT INTO aut_version_catalogo (id, empresa_id, numero, estado, nombre_archivo, hash, total_filas, filas_procesadas, filas_con_error, resumen, validada_en, " + Utiles.ColumnasDeCreacion + ") "
                    + "VALUES (@id, @e, @n, @es, @na, @h, @t, @p, @fe, @r, @va, " + Utiles.ValoresDeCreacion + ")",
                    ct, Utiles.Origen(sesion, ahora).Con(
                        ("@id", id), ("@e", sesion.EmpresaId), ("@n", numero), ("@es", errores.Count > 0 ? "conErrores" : "validada"), ("@na", nombre), ("@h", hash), ("@t", total),
                        ("@p", errores.Count > 0 ? 0 : total), ("@fe", filasConError), ("@r", "{}"), ("@va", errores.Count > 0 ? null : ahora)));
                if (errores.Count > 0)
                {
                    foreach (var e in errores.Take(ErroresGuardados))
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO aut_version_error (id, version_catalogo_id, seccion, fila, columna, codigo, mensaje, creado_en) VALUES (@id, @v, @s, @f, @c, @co, @m, @ahora)",
                            ct, ("@id", identificadores.Nuevo()), ("@v", id), ("@s", e.Seccion), ("@f", e.Fila), ("@c", e.Columna), ("@co", e.Codigo), ("@m", e.Mensaje), ("@ahora", ahora));
                    }
                }
                else
                {
                    var resumen = await new AplicadorDePaquete(sql, identificadores, carga, conceptos).AplicarAsync(secciones, ct);
                    _ = await sql.EjecutarAsync("UPDATE aut_version_catalogo SET resumen = @r WHERE id = @id AND empresa_id = @e", ct, ("@r", JsonSerializer.Serialize(resumen)), ("@id", id), ("@e", sesion.EmpresaId));
                }

                var creada = (await ObtenerInternoAsync(sesion.EmpresaId, id, ParametrosDePagina.Normalizar(1, ErroresEnLaCarga), ct))!;
                await registro.BitacoraAsync(
                    "aut_version_catalogo", id, "alta", null,
                    new Dictionary<string, object?> { ["numero"] = numero, ["estado"] = creada.Estado, ["hash"] = hash, ["totalFilas"] = total, ["filasConError"] = filasConError }, ct);
                return Resultado.Correcto(new ResultadoDeCarga(creada, true));
            },
            cancelacion);
    }

    /// <summary>
    /// Reanuda una versión «incompleta» con el mismo archivo (SPEC-AUT-001 §5.1): vuelve a «cargando» y a la cola. <c>filas_procesadas</c> y el resumen no se tocan,
    /// así que el procesador sigue en el lote que falta. Corre dentro de la transacción de la carga, bajo el cerrojo de versión.
    /// </summary>
    private async Task<VersionDto> ReanudarAsync(SesionActual sesion, Guid id, int numero, byte[] contenido, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            $"UPDATE aut_version_catalogo SET estado = 'cargando', contenido = @c, intentos = 0, detalle = NULL, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e AND estado = 'incompleta'",
            ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@c", contenido)));
        var reanudada = (await ObtenerInternoAsync(sesion.EmpresaId, id, ParametrosDePagina.Normalizar(1, ErroresEnLaCarga), ct, propia: true))!;
        await registro.BitacoraAsync(
            "aut_version_catalogo", id, "reanudar", new Dictionary<string, object?> { ["estado"] = "incompleta" },
            new Dictionary<string, object?> { ["estado"] = "cargando", ["numero"] = numero, ["filasProcesadas"] = reanudada.FilasProcesadas }, ct);
        return reanudada;
    }

    public async Task<Resultado<PaginaDeDatos<VersionDto>>> ListarAsync(SesionActual sesion, string? estado, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        string[] validos = ["cargando", "incompleta", "conErrores", "validada", "activa", "reemplazada", "descartada"];
        if (estado is not null && !validos.Contains(estado))
        {
            return Resultado.Fallo<PaginaDeDatos<VersionDto>>(ErroresAutomotriz.DatoInvalido("estado", "Valores: " + string.Join(", ", validos) + "."));
        }

        var donde = $"WHERE {SqlDeAutomotriz.Visible("v")}" + (estado is null ? string.Empty : " AND v.estado = @es");
        (string, object?)[] p = estado is null ? [("@e", sesion.EmpresaId)] : [("@e", sesion.EmpresaId), ("@es", estado)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM aut_version_catalogo v " + donde, cancelacion, p);
        var filas = await sql.ListarAsync(
            "SELECT " + Columnas + " FROM aut_version_catalogo v " + donde + " ORDER BY v.numero DESC, v.creado_en DESC LIMIT @t OFFSET @s", Mapa, cancelacion, [.. p, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
        var lista = new List<VersionDto>();
        foreach (var f in filas)
        {
            lista.Add(await CompletarAsync(sesion.EmpresaId, f, ParametrosDePagina.Normalizar(1, ErroresEnLaCarga), cancelacion));
        }

        return Resultado.Correcto(new PaginaDeDatos<VersionDto>(lista, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<VersionDto>> ObtenerAsync(SesionActual sesion, Guid id, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var v = await ObtenerInternoAsync(sesion.EmpresaId, id, pagina, cancelacion);
        return v is null ? Resultado.Fallo<VersionDto>(ErroresAutomotriz.NoExiste("Versión del catálogo")) : Resultado.Correcto(v);
    }

    /// <summary>Activa una versión validada: una sola transacción en la que la activa pasa a «reemplazada» y esta a «activa» (SPEC-AUT-001 §7).</summary>
    public Task<Resultado<VersionDto>> ActivarAsync(SesionActual sesion, Guid id, DatosDeActivacion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                await TomarCerrojoAsync(sesion, ct);
                var actual = await ObtenerInternoAsync(sesion.EmpresaId, id, ParametrosDePagina.Normalizar(1, 1), ct, propia: true);
                var error = Comprobar(actual, datos.Version, "activar");
                if (error is not null)
                {
                    return Resultado.Fallo<VersionDto>(error);
                }

                var v = actual!;
                if (v.Estado != "validada")
                {
                    return Resultado.Fallo<VersionDto>(v.Estado switch
                    {
                        "cargando" => ErroresAutomotriz.VersionEnProcesoError(),
                        "incompleta" => ErroresAutomotriz.VersionIncompletaError(),
                        "conErrores" => ErroresAutomotriz.VersionConErroresError(),
                        _ => ErroresAutomotriz.VersionTransicion(v.Estado, "activar"),
                    });
                }

                // BR-AUT-004: lo que será efectivo con esta versión (su rango, lo manual y la plataforma) no puede tener un ciclo, aunque alguien haya agregado una sustitución a mano después de la carga.
                await Cerrojos.TomarAsync(sql, reloj, sesion.EmpresaId, Cerrojos.Sustitucion, ct);
                var aristas = await sql.ListarAsync(
                    "SELECT r.numero_origen_normalizado, r.numero_destino_normalizado FROM aut_referencia_cruzada r WHERE r.tipo = 'sustitucion' AND r.estado = 'vigente' AND r.empresa_id = @e "
                    + "AND (r.version_desde IS NULL OR (r.version_desde <= @n AND (r.version_hasta IS NULL OR r.version_hasta > @n))) "
                    + "UNION SELECT r.numero_origen_normalizado, r.numero_destino_normalizado FROM aut_referencia_cruzada r " + SqlDeAutomotriz.UnirVersionActiva("r", "va")
                    + $" WHERE r.tipo = 'sustitucion' AND r.empresa_id IS NULL AND {SqlDeAutomotriz.Efectiva("r", "va")}",
                    l => (l.GetString(0), l.GetString(1)), ct, ("@e", sesion.EmpresaId), ("@n", v.Numero));
                if (CiclosDeSustitucion.Tiene(aristas))
                {
                    return Resultado.Fallo<VersionDto>(ErroresAutomotriz.CicloDeSustitucion());
                }

                var origen = Utiles.Origen(sesion, reloj.Ahora);
                var anterior = (await sql.ListarAsync("SELECT id, numero FROM aut_version_catalogo WHERE empresa_id = @e AND estado = 'activa'", l => (l.GetGuid(0), l.GetInt32(1)), ct, ("@e", sesion.EmpresaId))).Primero();
                if (anterior != default)
                {
                    _ = await sql.EjecutarAsync($"UPDATE aut_version_catalogo SET estado = 'reemplazada', {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, origen.Con(("@id", anterior.Item1), ("@e", sesion.EmpresaId)));
                }

                _ = await sql.EjecutarAsync($"UPDATE aut_version_catalogo SET estado = 'activa', activada_en = @ahora, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, origen.Con(("@id", id), ("@e", sesion.EmpresaId)));
                await AplicadorDePaquete.AplicarCambiosDeContenidoAsync(sql, id, origen, ct);
                await AplicadorDePaquete.AplicarPendientesAsync(sql, id, sesion.EmpresaId, origen, ct);
                var activada = (await ObtenerInternoAsync(sesion.EmpresaId, id, ParametrosDePagina.Normalizar(1, 1), ct, propia: true))!;
                await registro.BitacoraAsync(
                    "aut_version_catalogo", id, "activar", new Dictionary<string, object?> { ["estado"] = "validada", ["activaAnterior"] = anterior == default ? null : anterior.Item2 },
                    new Dictionary<string, object?> { ["estado"] = "activa", ["numero"] = v.Numero }, ct);
                await registro.EventoAsync(sesion, EventosDeAutomotriz.VersionActivada, new { id, v.Numero, reemplaza = anterior == default ? (int?)null : anterior.Item2 }, ct);
                return Resultado.Correcto(activada);
            },
            cancelacion);
    }

    /// <summary>Descarta una versión que no está activa ni reemplazada: deshace sus marcas sin borrado físico.</summary>
    public Task<Resultado<VersionDto>> DescartarAsync(SesionActual sesion, Guid id, DatosDeDescarte datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var motivo = (datos.Motivo ?? string.Empty).Trim();
                if (motivo.Length == 0)
                {
                    return Resultado.Fallo<VersionDto>(ErroresAutomotriz.MotivoDeDescarteRequerido());
                }

                if (motivo.Length > 500)
                {
                    return Resultado.Fallo<VersionDto>(ErroresAutomotriz.DatoInvalido("motivo", "No puede pasar de 500 caracteres."));
                }

                await TomarCerrojoAsync(sesion, ct);
                var actual = await ObtenerInternoAsync(sesion.EmpresaId, id, ParametrosDePagina.Normalizar(1, 1), ct, propia: true);
                var error = Comprobar(actual, datos.Version, "descartar");
                if (error is not null)
                {
                    return Resultado.Fallo<VersionDto>(error);
                }

                var v = actual!;
                if (v.Estado == "cargando")
                {
                    return Resultado.Fallo<VersionDto>(ErroresAutomotriz.VersionEnProcesoError());
                }

                if (v.Estado is "activa" or "reemplazada" or "descartada")
                {
                    return Resultado.Fallo<VersionDto>(ErroresAutomotriz.VersionTransicion(v.Estado, "descartar"));
                }

                var origen = Utiles.Origen(sesion, reloj.Ahora);
                await AplicadorDePaquete.DeshacerAsync(sql, id, origen, ct);
                _ = await sql.EjecutarAsync(
                    $"UPDATE aut_version_catalogo SET estado = 'descartada', descartada_en = @ahora, motivo_descarte = @mo, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, origen.Con(("@id", id), ("@mo", motivo), ("@e", sesion.EmpresaId)));
                var descartada = (await ObtenerInternoAsync(sesion.EmpresaId, id, ParametrosDePagina.Normalizar(1, 1), ct, propia: true))!;
                await registro.BitacoraAsync(
                    "aut_version_catalogo", id, "descartar", new Dictionary<string, object?> { ["estado"] = v.Estado }, new Dictionary<string, object?> { ["estado"] = "descartada", ["motivo"] = motivo }, ct);
                return Resultado.Correcto(descartada);
            },
            cancelacion);
    }

    private static ErrorRegla? Comprobar(VersionDto? v, int? version, string accion)
    {
        if (v is null)
        {
            return ErroresAutomotriz.NoExiste("Versión del catálogo");
        }

        if (version is null)
        {
            return ErroresAutomotriz.DatoInvalido("version", "Es obligatoria.");
        }

        return v.Version != version ? ErroresAutomotriz.VersionObsoleta("Versión del catálogo") : (v.Estado == "descartada" ? ErroresAutomotriz.VersionTransicion(v.Estado, accion) : null);
    }

    private Task TomarCerrojoAsync(SesionActual sesion, CancellationToken ct) => Cerrojos.TomarAsync(sql, reloj, sesion.EmpresaId, Cerrojos.Version, ct);

    private async Task<IReadOnlyList<ReglaDeMarca>> ReglasAsync(Guid empresaId, CancellationToken ct) =>
        await sql.ListarAsync(
            $"SELECT r.marca_parte, r.tipo_regla FROM aut_regla_normalizacion r WHERE {SqlDeAutomotriz.Visible("r")} AND r.activa = 1 ORDER BY r.marca_parte, r.id",
            l => new ReglaDeMarca(l.GetString(0), l.GetString(1) == "quitarCerosIzquierda"), ct, ("@e", empresaId));

    // La tabla de errores no tiene empresa: se llega a ella por su versión, de la empresa de la sesión o de la plataforma.
    private static readonly string ErroresDeVersionVisible =
        $"version_catalogo_id = @v AND EXISTS (SELECT 1 FROM aut_version_catalogo c WHERE c.id = aut_version_error.version_catalogo_id AND {SqlDeAutomotriz.Visible("c")})";

    private async Task<VersionDto?> ObtenerInternoAsync(Guid empresaId, Guid id, ParametrosDePagina pagina, CancellationToken ct, bool propia = false)
    {
        var donde = propia ? "v.empresa_id = @e" : SqlDeAutomotriz.Visible("v");
        var v = await sql.PrimeroAsync($"SELECT {Columnas} FROM aut_version_catalogo v WHERE v.id = @id AND {donde}", Mapa, ct, ("@id", id), ("@e", empresaId));
        return v is null ? null : await CompletarAsync(empresaId, v, pagina, ct);
    }

    private async Task<VersionDto> CompletarAsync(Guid empresaId, VersionDto v, ParametrosDePagina pagina, CancellationToken ct)
    {
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM aut_version_error WHERE " + ErroresDeVersionVisible, ct, ("@v", v.Id), ("@e", empresaId));
        var errores = await sql.ListarAsync(
            "SELECT seccion, fila, columna, codigo, mensaje FROM aut_version_error WHERE " + ErroresDeVersionVisible + " ORDER BY seccion, fila, codigo, id LIMIT @t OFFSET @s",
            l => new ErrorDeFilaDto(l.GetString(0), l.GetInt32(1), Lectura.TextoONulo(l, 2), l.GetString(3), l.GetString(4)), ct, ("@v", v.Id), ("@e", empresaId), ("@t", pagina.Tamano), ("@s", pagina.Saltar));
        UsuarioDeVersionDto? creador = null;
        if (v.CreadoPor is { } c)
        {
            var nombres = await usuarios.ObtenerAsync([c.Id], ct);
            creador = new UsuarioDeVersionDto(c.Id, nombres.TryGetValue(c.Id, out var u) ? u.Nombre : null);
        }

        return v with { Errores = errores, TotalErrores = total, CreadoPor = creador };
    }

    private static JsonElement Json(string texto)
    {
        using var d = JsonDocument.Parse(texto);
        return d.RootElement.Clone();
    }

    private static VersionDto Mapa(System.Data.Common.DbDataReader l) =>
        new(
            l.GetGuid(0), l.GetInt32(1), l.GetString(2), l.GetString(3), l.GetString(4), l.GetInt32(5), l.GetInt32(6), l.GetInt32(7), Json(l.IsDBNull(8) ? "{}" : l.GetString(8)), [], 0,
            Lectura.GuidONulo(l, 9) is { } cp ? new UsuarioDeVersionDto(cp, null) : null, ComandosSql.Fecha(l, 10), Lectura.FechaONula(l, 11), Lectura.FechaONula(l, 12), Lectura.TextoONulo(l, 13),
            Utiles.OrigenDe(Lectura.GuidONulo(l, 14)), l.GetInt32(15), l.GetString(2) is "cargando" or "incompleta" ? l.GetInt32(16) : 100);
}
