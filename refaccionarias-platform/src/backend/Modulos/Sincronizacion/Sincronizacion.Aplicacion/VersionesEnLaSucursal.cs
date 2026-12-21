using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Cómo terminó una vuelta de versiones en la sucursal.</summary>
public enum VueltaDeVersiones
{
    SinEnlace,
    AlDia,
    Ocupada,
    Falla,
    Activada,
    Rechazada,

    /// <summary>Enlace «adoptar» sin línea base aceptada y conciliada: la versión queda validada, sin activar, hasta que lo esté (§8.6 pasos 5 y 6).</summary>
    EsperaLineaBase,

    /// <summary>La proporción de precios que cambian frente a la activa pasa el umbral de la sucursal: espera confirmación (E7; IT-704).</summary>
    EnEspera,
}

/// <summary>
/// Baja, valida y activa la versión que anuncia el latido (SPEC-SYN-002 §8.5 pasos 1 a 4; §8.6 paso 6). Por ámbito, solo la última y solo si su número
/// es mayor que el de la activa (el número nunca baja). La descarga se reanuda donde iba: el índice y cada parte se guardan al llegar. La firma del central
/// se verifica sobre los bytes exactos del índice ANTES de leerlo; después, que sea de la empresa del enlace y del ámbito y número pedidos, y cada parte
/// contra su resumen firmado. Luego la versión mínima de la aplicación y <see cref="ISeccionDeVersion.ValidarAsync"/> de cada sección. La activación
/// es UNA transacción con todas las secciones: si una falla no queda nada, la versión queda <c>rechazada</c> con su motivo y sigue la anterior. Una
/// falla de red o un paro deja todo para la vuelta siguiente. En un enlace «adoptar» nada se activa sin línea base aceptada (§8.6 pasos 5 y 6); con la
/// primera versión activada, el central pasa a ser dueño de los datos de empresa (<c>syn_enlace.propiedad_central_en</c>).
/// </summary>
public sealed class BajarVersiones(
    LlamadasDelEnlace llamadas, IEnumerable<ISeccionDeVersion> secciones, IVerificadorDeVersiones verificador, ICandadoPorClave candado,
    IGeneradorIdentificador identificadores, IEnumerable<IEvaluadorDeCambioDeVersion> evaluadores, IParametros parametros)
{
    public const string Candado = "syn.version";

    public const string AccionEnEspera = "version_en_espera";

    public const string AccionActivar = "version_activada";

    public const string AccionRechazar = "version_rechazada";

    public const string AccionPropiedad = "propiedad_central";

    private sealed record Recibida(Guid Id, string Estado, string? Indice, int Partes);

    public async Task<VueltaDeVersiones> EjecutarAsync(CancellationToken cancelacion)
    {
        if (await llamadas.LeerAsync(cancelacion) is not { Estado: "enlazado" } enlace)
        {
            return VueltaDeVersiones.SinEnlace;
        }

        return await candado.EnExclusivaAsync(Candado, enlace.SucursalId.ToString(), ct => VueltaAsync(enlace, ct), VueltaDeVersiones.Ocupada, cancelacion);
    }

    private async Task<VueltaDeVersiones> VueltaAsync(EnlaceVigente enlace, CancellationToken cancelacion)
    {
        var sql = new ComandosSql(llamadas.Operacion);
        var disponibles = (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto((string?)await sql.EscalarAsync("SELECT CAST(versiones_disponibles AS CHAR) FROM syn_enlace WHERE id = @id", ct, ("@id", enlace.Id))),
            cancelacion)).Valor;
        var lista = string.IsNullOrEmpty(disponibles) ? [] : JsonSerializer.Deserialize<List<VersionActiva>>(disponibles, IndiceDeVersion.Json) ?? [];
        var resultado = VueltaDeVersiones.AlDia;
        foreach (var disponible in lista.Where(v => AmbitosDeVersion.Es(v.Ambito)))
        {
            try
            {
                var vuelta = await UnaAsync(enlace, disponible.Ambito, disponible.Numero, cancelacion);
                resultado = vuelta == VueltaDeVersiones.AlDia ? resultado : vuelta;
            }
            catch (Exception ex) when (ex is CentralNoDisponibleException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                await llamadas.FallaAsync(enlace, null, cancelacion);
                return VueltaDeVersiones.Falla;
            }
        }

        return resultado;
    }

    private async Task<VueltaDeVersiones> UnaAsync(EnlaceVigente enlace, string ambito, long numero, CancellationToken cancelacion)
    {
        var operacion = llamadas.Operacion;
        var sql = new ComandosSql(operacion);
        var recibida = (await operacion.EjecutarAsync(
            async ct =>
            {
                var activa = await sql.ContarAsync(
                    "SELECT COALESCE(MAX(numero), 0) FROM syn_version_recibida WHERE sucursal_id = @s AND ambito = @a AND estado = 'activa'", ct, ("@s", enlace.SucursalId), ("@a", ambito));
                if (numero <= activa)
                {
                    return Resultado.Correcto<Recibida?>(null);
                }

                var ahora = llamadas.Reloj.Ahora;
                _ = await sql.EjecutarAsync(
                    "INSERT IGNORE INTO syn_version_recibida (id, empresa_id, sucursal_id, ambito, numero, estado, creado_en, actualizado_en) VALUES (@id, @e, @s, @a, @n, 'descargando', @ahora, @ahora)",
                    ct, ("@id", identificadores.Nuevo()), ("@e", enlace.EmpresaId), ("@s", enlace.SucursalId), ("@a", ambito), ("@n", numero), ("@ahora", ahora));
                return Resultado.Correcto(await sql.PrimeroAsync(
                    "SELECT id, estado, indice, partes FROM syn_version_recibida WHERE sucursal_id = @s AND ambito = @a AND numero = @n",
                    l => new Recibida(l.GetGuid(0), l.GetString(1), ComandosSql.TextoONulo(l, 2), l.GetInt32(3)), ct, ("@s", enlace.SucursalId), ("@a", ambito), ("@n", numero)));
            },
            cancelacion)).Valor;
        // Una versión en espera no se vuelve a bajar ni a medir: solo la confirma o la rechaza alguien en la sucursal, o la reemplaza una más nueva (E7).
        if (recibida is null || recibida.Estado is "rechazada" or "activa" or "en_espera")
        {
            return VueltaDeVersiones.AlDia;
        }

        var ruta = "versiones/" + Uri.EscapeDataString(ambito) + "/" + numero.ToString(CultureInfo.InvariantCulture);
        IndiceDeVersion? indice;
        if (recibida.Indice is null)
        {
            var respuesta = await llamadas.LlamarAsync(enlace, ruta, "{}", cancelacion, "GET");
            if (respuesta is not { Estado: 200 })
            {
                return await NoRespondioAsync(enlace, respuesta, cancelacion);
            }

            var cuerpo = JsonElement.Parse(respuesta.Cuerpo);
            var texto = cuerpo.GetProperty("indice").GetString() ?? string.Empty;
            var firma = cuerpo.GetProperty("firma").GetString();

            // La firma se comprueba sobre los bytes exactos ANTES de leer el índice: nada sin firma válida decide qué se baja o se activa.
            if (!verificador.Verificar(Encoding.UTF8.GetBytes(texto), firma))
            {
                return await RechazarAsync(enlace, recibida.Id, ambito, numero, ErroresSincronizacion.CodigoVersionFirmaNoValida + ": la firma del índice no corresponde a la clave del central.", cancelacion);
            }

            indice = IndiceDeVersion.Leer(texto);
            if (IndiceNoValido(indice, enlace, ambito, numero) is { } motivo)
            {
                return await RechazarAsync(enlace, recibida.Id, ambito, numero, ErroresSincronizacion.CodigoVersionIndiceNoValido + ": " + motivo, cancelacion);
            }

            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_version_recibida SET indice = @i, firma = @f, partes = @p, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND indice IS NULL",
                        ct, ("@i", texto), ("@f", firma), ("@p", indice!.Partes.Count), ("@ahora", llamadas.Reloj.Ahora), ("@id", recibida.Id));
                    return Resultado.Correcto();
                },
                cancelacion);
        }
        else
        {
            indice = IndiceDeVersion.Leer(recibida.Indice);
        }

        if (indice is null)
        {
            return await RechazarAsync(enlace, recibida.Id, ambito, numero, ErroresSincronizacion.CodigoVersionIndiceNoValido + ": formato", cancelacion);
        }

        if (recibida.Estado == "descargando")
        {
            var tenidas = (await operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await sql.ListarAsync(
                    "SELECT numero FROM syn_version_recibida_parte WHERE version_recibida_id = @id", l => l.GetInt32(0), ct, ("@id", recibida.Id))),
                cancelacion)).Valor.ToHashSet();
            foreach (var parte in indice.Partes.Where(p => !tenidas.Contains(p.Numero)))
            {
                var respuesta = await llamadas.LlamarAsync(enlace, ruta + "/partes/" + parte.Numero.ToString(CultureInfo.InvariantCulture), "{}", cancelacion, "GET");
                if (respuesta is not { Estado: 200 })
                {
                    return await NoRespondioAsync(enlace, respuesta, cancelacion);
                }

                var contenido = JsonElement.Parse(respuesta.Cuerpo).GetProperty("contenido").GetString() ?? string.Empty;
                if (!string.Equals(TomarLineaBase.Hex(TomarLineaBase.ResumenDe(contenido)), parte.Resumen, StringComparison.OrdinalIgnoreCase))
                {
                    return await RechazarAsync(enlace, recibida.Id, ambito, numero, ErroresSincronizacion.CodigoVersionResumenDistinto + ": parte " + parte.Numero.ToString(CultureInfo.InvariantCulture), cancelacion);
                }

                _ = await operacion.EjecutarAsync(
                    async ct =>
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT IGNORE INTO syn_version_recibida_parte (version_recibida_id, numero, ambito, resumen, contenido) VALUES (@id, @n, @a, @r, @c)",
                            ct, ("@id", recibida.Id), ("@n", parte.Numero), ("@a", parte.Ambito), ("@r", Convert.FromHexString(parte.Resumen)), ("@c", contenido));
                        return Resultado.Correcto();
                    },
                    cancelacion);
            }

            if (VersionDeLaSucursal.NoSoportada(EnlazarSucursal.VersionDeLaAplicacion, indice.VersionMinima))
            {
                return await RechazarAsync(enlace, recibida.Id, ambito, numero, ErroresSincronizacion.CodigoVersionNoSoportada + ": requiere la aplicación " + indice.VersionMinima, cancelacion);
            }

            var motivos = new List<string>();
            foreach (var bloque in await BloquesAsync(recibida.Id, cancelacion))
            {
                foreach (var seccion in secciones.Where(s => s.Ambito == bloque.Ambito))
                {
                    motivos.AddRange(await seccion.ValidarAsync(bloque, cancelacion));
                }
            }

            if (motivos.Count > 0)
            {
                return await RechazarAsync(enlace, recibida.Id, ambito, numero, ErroresSincronizacion.CodigoVersionNoValida + ": " + string.Join("; ", motivos), cancelacion);
            }

            // E7 (IT-704): con versión activa del ámbito y umbral de la sucursal, la sucursal mide por su cuenta cuántos precios cambian frente a la ACTIVA.
            // Si la proporción (en porcentaje) pasa el umbral, la versión queda en espera sin activar y se sigue vendiendo con la anterior.
            var medicion = await MedirAsync(enlace, ambito, recibida.Id, cancelacion);
            var enEspera = medicion is { } m && m.Cambio.Proporcion * 100m > m.UmbralPct;
            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    var ahora = llamadas.Reloj.Ahora;
                    var cambio = await sql.EjecutarAsync(
                        "UPDATE syn_version_recibida SET estado = @estado, proporcion_pct = @p, precios_cambian = @c, precios_comparados = @t, "
                        + "en_espera_desde = @desde, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND estado = 'descargando'",
                        ct, ("@estado", enEspera ? "en_espera" : "validada"), ("@p", medicion is null ? null : medicion.Cambio.Proporcion * 100m),
                        ("@c", medicion?.Cambio.PreciosQueCambian), ("@t", medicion?.Cambio.PreciosComparados), ("@desde", enEspera ? ahora : null), ("@ahora", ahora), ("@id", recibida.Id));
                    if (cambio > 0)
                    {
                        await ReemplazarEnEsperaAsync(sql, enlace, ambito, numero, ahora, ct);
                        if (enEspera)
                        {
                            await EscritorDeBitacora.EscribirAsync(
                                operacion, LlamadasDelEnlace.Bitacora, enlace.Id, AccionEnEspera, null,
                                EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                                {
                                    ["ambito"] = ambito,
                                    ["numero"] = numero,
                                    ["proporcionPct"] = medicion!.Cambio.Proporcion * 100m,
                                    ["umbralPct"] = medicion.UmbralPct,
                                    ["preciosQueCambian"] = medicion.Cambio.PreciosQueCambian,
                                    ["preciosComparados"] = medicion.Cambio.PreciosComparados,
                                }),
                                null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, ahora);
                        }
                    }

                    return Resultado.Correcto();
                },
                cancelacion);
            if (enEspera)
            {
                return VueltaDeVersiones.EnEspera;
            }
        }

        return await ActivarAsync(enlace, recibida.Id, ambito, numero, cancelacion);
    }

    private sealed record Medicion(decimal UmbralPct, CambioDePreciosDeVersion Cambio);

    /// <summary>
    /// Mide la versión recibida contra la ACTIVA del ámbito con los evaluadores de cada módulo (E7). Nulo, y se activa como siempre, si la sucursal no
    /// tiene umbral, si no hay versión activa (la primera, o en un enlace «adoptar») o si ningún evaluador reconoce un bloque. El umbral es el parámetro
    /// de nivel sucursal (la versión no lo puede traer) y la proporción la calcula la sucursal con los bloques que ya validó. Los bloques se emparejan
    /// por su campo <c>seccion</c>; con varios, manda el que más cambia.
    /// </summary>
    private async Task<Medicion?> MedirAsync(EnlaceVigente enlace, string ambito, Guid id, CancellationToken cancelacion)
    {
        var operacion = llamadas.Operacion;
        var (umbral, activaId) = (await operacion.EjecutarAsync(
            async ct =>
            {
                var activa = await new ComandosSql(operacion).EscalarAsync(
                    "SELECT id FROM syn_version_recibida WHERE sucursal_id = @s AND ambito = @a AND estado = 'activa' ORDER BY numero DESC LIMIT 1", ct,
                    ("@s", enlace.SucursalId), ("@a", ambito)) as Guid?;
                var valor = await parametros.ObtenerAsync(ParametrosDeVersion.ConfirmarSiCambianPct, enlace.SucursalId, ct);
                return Resultado.Correcto((UmbralDe(valor), activa));
            },
            cancelacion)).Valor;
        if (umbral is null || activaId is null)
        {
            return null;
        }

        var activos = await BloquesAsync(activaId.Value, cancelacion);
        CambioDePreciosDeVersion? mayor = null;
        foreach (var bloque in await BloquesAsync(id, cancelacion))
        {
            var seccion = SeccionDe(bloque);
            var activo = seccion is null ? null : activos.FirstOrDefault(a => a.Ambito == bloque.Ambito && SeccionDe(a) == seccion);
            foreach (var evaluador in evaluadores.Where(e => e.Ambito == bloque.Ambito))
            {
                if (await evaluador.ProporcionAsync(activo, bloque, cancelacion) is { } cambio && (mayor is null || cambio.Proporcion > mayor.Proporcion))
                {
                    mayor = cambio;
                }
            }
        }

        return mayor is null ? null : new Medicion(umbral.Value, mayor);
    }

    /// <summary>El umbral de la sucursal en porcentaje; nulo si no tiene valor (o no se puede leer): sin umbral no se pide confirmación.</summary>
    internal static decimal? UmbralDe(Resultado<ParametroResuelto> valor) =>
        valor.EsCorrecto && decimal.TryParse(valor.Valor.Valor, NumberStyles.Number, CultureInfo.InvariantCulture, out var umbral) ? umbral : null;

    private static string? SeccionDe(BloqueDeVersion bloque)
    {
        try
        {
            var raiz = JsonElement.Parse(bloque.Contenido);
            return raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("seccion", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Una versión más nueva y válida reemplaza a las que esperaban confirmación en su ámbito: quedan rechazadas con su motivo (D2 de IT-704).</summary>
    private async Task ReemplazarEnEsperaAsync(ComandosSql sql, EnlaceVigente enlace, string ambito, long numero, DateTimeOffset ahora, CancellationToken ct)
    {
        var motivo = "reemplazada por la " + numero.ToString(CultureInfo.InvariantCulture);
        foreach (var (id, anterior) in await sql.ListarAsync(
            "SELECT id, numero FROM syn_version_recibida WHERE sucursal_id = @s AND ambito = @a AND estado = 'en_espera' AND numero < @n ORDER BY numero FOR UPDATE",
            l => (l.GetGuid(0), l.GetInt64(1)), ct, ("@s", enlace.SucursalId), ("@a", ambito), ("@n", numero)))
        {
            _ = await sql.EjecutarAsync(
                "UPDATE syn_version_recibida SET estado = 'rechazada', motivo = @m, informada = 0, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND estado = 'en_espera'",
                ct, ("@m", motivo), ("@ahora", ahora), ("@id", id));
            await EscritorDeBitacora.EscribirAsync(
                llamadas.Operacion, LlamadasDelEnlace.Bitacora, enlace.Id, AccionRechazar, null,
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["ambito"] = ambito, ["numero"] = anterior, ["motivo"] = motivo }), null, null, null, ct,
                enlace.EmpresaId, enlace.SucursalId, ahora);
        }
    }

    private static string? IndiceNoValido(IndiceDeVersion? indice, EnlaceVigente enlace, string ambito, long numero)
    {
        if (indice is null || indice.Formato != IndiceDeVersion.FormatoActual || indice.Partes is null)
        {
            return "formato";
        }

        if (indice.EmpresaId != enlace.EmpresaId || indice.OrganizacionId != enlace.OrganizacionId)
        {
            return "es de otra empresa";
        }

        if (indice.Ambito != ambito || indice.Numero != numero)
        {
            return "no es la versión pedida";
        }

        return indice.Partes.Select((p, i) => p.Numero == i + 1 && p.Ambito == ambito && p.Resumen is { Length: 64 }).Contains(false) ? "partes" : null;
    }

    private async Task<IReadOnlyList<BloqueDeVersion>> BloquesAsync(Guid id, CancellationToken cancelacion) =>
        (await llamadas.Operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(llamadas.Operacion).ListarAsync(
                "SELECT ambito, contenido FROM syn_version_recibida_parte WHERE version_recibida_id = @id ORDER BY numero",
                l => new BloqueDeVersion(l.GetString(0), l.GetString(1)), ct, ("@id", id))),
            cancelacion)).Valor;

    /// <summary>Activa en UNA transacción (§8.5 punto 3): todas las secciones, el estado, la propiedad y la bitácora, o nada.</summary>
    private async Task<VueltaDeVersiones> ActivarAsync(EnlaceVigente enlace, Guid id, string ambito, long numero, CancellationToken cancelacion)
    {
        var operacion = llamadas.Operacion;
        Resultado<VueltaDeVersiones> resultado;
        try
        {
            resultado = await operacion.EjecutarAsync(
                async ct =>
                {
                    var sql = new ComandosSql(operacion);
                    var ahora = llamadas.Reloj.Ahora;
                    var estado = (string?)await sql.EscalarAsync("SELECT estado FROM syn_version_recibida WHERE id = @id FOR UPDATE", ct, ("@id", id));
                    var activa = await sql.ContarAsync(
                        "SELECT COALESCE(MAX(numero), 0) FROM syn_version_recibida WHERE sucursal_id = @s AND ambito = @a AND estado = 'activa'", ct, ("@s", enlace.SucursalId), ("@a", ambito));
                    if (estado != "validada" || numero <= activa)
                    {
                        return Resultado.Correcto(VueltaDeVersiones.AlDia);
                    }

                    // §8.6 pasos 5 y 6: en un enlace «adoptar» que aún no pasa la propiedad, sin línea base aceptada (conciliada por el central) o con
                    // una sin resolver, no se activa nada ni cambia la propiedad. La versión queda validada y se reintenta en la vuelta siguiente.
                    var sinLineaBase = await sql.ContarAsync(
                        "SELECT COUNT(*) FROM syn_enlace WHERE id = @id AND modo = 'adoptar' AND propiedad_central_en IS NULL AND ("
                        + "NOT EXISTS (SELECT 1 FROM syn_linea_base WHERE sucursal_id = @s AND estado = 'aceptada') "
                        + "OR EXISTS (SELECT 1 FROM syn_linea_base WHERE sucursal_id = @s AND estado = 'preparada'))",
                        ct, ("@id", enlace.Id), ("@s", enlace.SucursalId));
                    if (sinLineaBase > 0)
                    {
                        return Resultado.Correcto(VueltaDeVersiones.EsperaLineaBase);
                    }

                    foreach (var bloque in await sql.ListarAsync(
                        "SELECT ambito, contenido FROM syn_version_recibida_parte WHERE version_recibida_id = @id ORDER BY numero",
                        l => new BloqueDeVersion(l.GetString(0), l.GetString(1)), ct, ("@id", id)))
                    {
                        foreach (var seccion in secciones.Where(s => s.Ambito == bloque.Ambito))
                        {
                            await seccion.ActivarAsync(bloque, ct);
                        }
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_version_recibida SET estado = 'activa', activada_en = @ahora, informada = 0, actualizado_en = @ahora, version = version + 1 WHERE id = @id",
                        ct, ("@ahora", ahora), ("@id", id));
                    await EscritorDeBitacora.EscribirAsync(
                        operacion, LlamadasDelEnlace.Bitacora, enlace.Id, AccionActivar, null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["ambito"] = ambito, ["numero"] = numero }), null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, ahora);

                    // §8.6 paso 6: con la primera versión activada en un enlace «adoptar», la propiedad de los datos de empresa pasa al central.
                    var cambio = await sql.EjecutarAsync(
                        "UPDATE syn_enlace SET propiedad_central_en = @ahora, actualizado_en = @ahora WHERE id = @id AND modo = 'adoptar' AND propiedad_central_en IS NULL",
                        ct, ("@ahora", ahora), ("@id", enlace.Id));
                    if (cambio > 0)
                    {
                        await EscritorDeBitacora.EscribirAsync(
                            operacion, LlamadasDelEnlace.Bitacora, enlace.Id, AccionPropiedad, null,
                            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["ambito"] = ambito, ["numero"] = numero }), null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, ahora);
                    }

                    return Resultado.Correcto(VueltaDeVersiones.Activada);
                },
                cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not MySqlConnector.MySqlException)
        {
            // Una sección no pudo activar: la transacción ya se revirtió y sigue la versión anterior (§8.5 punto 4). Un paro o una falla de la base
            // no la rechazan: queda validada y se reintenta (§9.3, «corte a media activación»).
            return await RechazarAsync(enlace, id, ambito, numero, ErroresSincronizacion.CodigoVersionActivacionFallida + ": " + ex.GetType().Name + ": " + ex.Message, cancelacion);
        }

        return resultado.Valor;
    }

    private async Task<VueltaDeVersiones> RechazarAsync(EnlaceVigente enlace, Guid id, string ambito, long numero, string motivo, CancellationToken cancelacion)
    {
        var recortado = motivo.Length > 1000 ? motivo[..1000] : motivo;
        _ = await llamadas.Operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = llamadas.Reloj.Ahora;
                var n = await new ComandosSql(llamadas.Operacion).EjecutarAsync(
                    "UPDATE syn_version_recibida SET estado = 'rechazada', motivo = @m, informada = 0, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND estado IN ('descargando', 'validada')",
                    ct, ("@m", recortado), ("@ahora", ahora), ("@id", id));
                if (n > 0)
                {
                    await EscritorDeBitacora.EscribirAsync(
                        llamadas.Operacion, LlamadasDelEnlace.Bitacora, enlace.Id, AccionRechazar, null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["ambito"] = ambito, ["numero"] = numero, ["motivo"] = recortado }), null, null, null, ct,
                        enlace.EmpresaId, enlace.SucursalId, ahora);
                }

                return Resultado.Correcto();
            },
            cancelacion);
        return VueltaDeVersiones.Rechazada;
    }

    private async Task<VueltaDeVersiones> NoRespondioAsync(EnlaceVigente enlace, RespuestaDelCentral? respuesta, CancellationToken cancelacion)
    {
        if (respuesta is { Estado: 403 })
        {
            _ = await llamadas.AnotarEstadoAsync(enlace, respuesta.Codigo, cancelacion);
        }
        else if (respuesta is { Estado: 429 or >= 500 })
        {
            await llamadas.FallaAsync(enlace, respuesta.Estado is 429 or 503 ? respuesta.ReintentarTras : null, cancelacion);
        }

        return VueltaDeVersiones.Falla;
    }
}

/// <summary>Una versión que espera confirmación en la sucursal, con lo que midió la sucursal (E7; IT-704).</summary>
public sealed record VersionEnEsperaDto(string Ambito, long Numero, decimal? ProporcionPct, int? PreciosQueCambian, int? PreciosComparados, DateTimeOffset? EnEsperaDesde);

/// <summary>Respuesta de <c>GET /syn/versiones/en-espera</c>: el umbral de la sucursal (nulo = sin capturar) y las versiones en espera.</summary>
public sealed record VersionesEnEsperaDto(decimal? UmbralPct, IReadOnlyList<VersionEnEsperaDto> Elementos);

/// <summary>Resultado de confirmar o rechazar una versión en espera. <c>Motivo</c> solo al rechazar.</summary>
public sealed record VersionResueltaDto(string Ambito, long Numero, string Estado, string? Motivo = null);

/// <summary>
/// Confirmar o rechazar en la sucursal una versión en espera (enmienda de la política de precios E7, DEC-284 N3, DEC-286; IT-704), con el permiso
/// local <c>syn.version.confirmar</c>. La empresa y la sucursal salen de la sesión. Confirmar activa la versión en UNA transacción (todas las secciones,
/// el estado y la bitácora con el usuario) o nada; rechazar la deja rechazada con su motivo (el latido lo informa). Ya no en espera: 409.
/// </summary>
public sealed class VersionesEnEspera(IConexionOperacion operacion, IParametros parametros, IEnumerable<ISeccionDeVersion> secciones, IReloj reloj, ILogger<VersionesEnEspera> registro)
{
    /// <summary>La versión ya no está en espera (otra persona la resolvió o la reemplazó una más nueva). Se responde 409.</summary>
    public const string CodigoTransicionInvalida = "syn.version.transicion_invalida";

    public const string AccionConfirmar = "version_confirmada";

    public const string AccionRechazar = "version_rechazada_en_sucursal";

    public const int LargoMaximoDelMotivo = 500;

    private sealed record Fila(Guid Id, string Estado);

    public async Task<VersionesEnEsperaDto> ConsultarAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var umbral = BajarVersiones.UmbralDe(await parametros.ObtenerAsync(ParametrosDeVersion.ConfirmarSiCambianPct, sesion.SucursalId, cancelacion));
        var elementos = await new ComandosSql(operacion).ListarAsync(
            "SELECT ambito, numero, proporcion_pct, precios_cambian, precios_comparados, en_espera_desde FROM syn_version_recibida "
            + "WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'en_espera' ORDER BY ambito, numero",
            l => new VersionEnEsperaDto(
                l.GetString(0), l.GetInt64(1), l.IsDBNull(2) ? null : l.GetDecimal(2), l.IsDBNull(3) ? null : l.GetInt32(3), l.IsDBNull(4) ? null : l.GetInt32(4),
                ComandosSql.FechaONula(l, 5)),
            cancelacion, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return new VersionesEnEsperaDto(umbral, elementos);
    }

    public async Task<Resultado<VersionResueltaDto>> ConfirmarAsync(SesionActual sesion, string ambito, long numero, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        try
        {
            return await operacion.EjecutarAsync(
                async ct =>
                {
                    var sql = new ComandosSql(operacion);
                    if (await EnEsperaAsync(sql, sesion, ambito, numero, ct) is not { } fila)
                    {
                        return Resultado.Fallo<VersionResueltaDto>(await NoEnEsperaAsync(sql, sesion, ambito, numero, ct));
                    }

                    var activa = await sql.ContarAsync(
                        "SELECT COALESCE(MAX(numero), 0) FROM syn_version_recibida WHERE empresa_id = @e AND sucursal_id = @s AND ambito = @a AND estado = 'activa'", ct,
                        ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", ambito));
                    if (numero <= activa)
                    {
                        return Resultado.Fallo<VersionResueltaDto>(TransicionInvalida("activa"));
                    }

                    // Todas las secciones dentro de esta transacción: si una lanza, no queda nada y la versión sigue en espera (§8.5 punto 3).
                    foreach (var bloque in await sql.ListarAsync(
                        "SELECT ambito, contenido FROM syn_version_recibida_parte WHERE version_recibida_id = @id ORDER BY numero",
                        l => new BloqueDeVersion(l.GetString(0), l.GetString(1)), ct, ("@id", fila.Id)))
                    {
                        foreach (var seccion in secciones.Where(x => x.Ambito == bloque.Ambito))
                        {
                            await seccion.ActivarAsync(bloque, ct);
                        }
                    }

                    var ahora = reloj.Ahora;
                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_version_recibida SET estado = 'activa', activada_en = @ahora, informada = 0, actualizado_en = @ahora, version = version + 1 WHERE id = @id",
                        ct, ("@ahora", ahora), ("@id", fila.Id));
                    await BitacoraAsync(sql, sesion, fila.Id, AccionConfirmar, new Dictionary<string, object?> { ["ambito"] = ambito, ["numero"] = numero, ["estado"] = "activa" }, ahora, ct);
                    return Resultado.Correcto(new VersionResueltaDto(ambito, numero, "activa"));
                },
                cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not MySqlConnector.MySqlException)
        {
            // Una sección no pudo activar: la transacción ya se revirtió, la versión sigue en espera y se sigue vendiendo con la anterior.
            // El detalle va solo al registro del servidor; la respuesta no repite el mensaje de la excepción (IT-736).
            registro.LogWarning("No se pudo activar la versión {Ambito} {Numero}: {Tipo}: {Mensaje}", ambito, numero, ex.GetType().Name, ex.Message);
            return Resultado.Fallo<VersionResueltaDto>(new ErrorRegla(
                ErroresSincronizacion.CodigoVersionActivacionFallida, "La versión no se pudo activar; sigue en espera y rige la anterior (SPEC-SYN-002 §8.5)."));
        }
    }

    public Task<Resultado<VersionResueltaDto>> RechazarAsync(SesionActual sesion, string ambito, long numero, string? motivo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var texto = motivo?.Trim();
        if (string.IsNullOrEmpty(texto) || texto.Length > LargoMaximoDelMotivo)
        {
            return Task.FromResult(Resultado.Fallo<VersionResueltaDto>(ErroresSincronizacion.DatosInvalidos(
                [new DetalleError("motivo", "Es obligatorio, de 1 a " + LargoMaximoDelMotivo.ToString(CultureInfo.InvariantCulture) + " caracteres.")])));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                if (await EnEsperaAsync(sql, sesion, ambito, numero, ct) is not { } fila)
                {
                    return Resultado.Fallo<VersionResueltaDto>(await NoEnEsperaAsync(sql, sesion, ambito, numero, ct));
                }

                var ahora = reloj.Ahora;
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_version_recibida SET estado = 'rechazada', motivo = @m, informada = 0, actualizado_en = @ahora, version = version + 1 WHERE id = @id",
                    ct, ("@m", texto), ("@ahora", ahora), ("@id", fila.Id));
                await BitacoraAsync(
                    sql, sesion, fila.Id, AccionRechazar, new Dictionary<string, object?> { ["ambito"] = ambito, ["numero"] = numero, ["estado"] = "rechazada", ["motivo"] = texto }, ahora, ct);
                return Resultado.Correcto(new VersionResueltaDto(ambito, numero, "rechazada", texto));
            },
            cancelacion);
    }

    /// <summary>La fila de la versión, bloqueada, solo si es de la empresa y la sucursal de la sesión y está en espera.</summary>
    private static async Task<Fila?> EnEsperaAsync(ComandosSql sql, SesionActual sesion, string ambito, long numero, CancellationToken ct) =>
        await sql.PrimeroAsync(
            "SELECT id, estado FROM syn_version_recibida WHERE empresa_id = @e AND sucursal_id = @s AND ambito = @a AND numero = @n FOR UPDATE",
            l => new Fila(l.GetGuid(0), l.GetString(1)), ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", ambito), ("@n", numero))
        is { Estado: "en_espera" } fila ? fila : null;

    private static async Task<ErrorRegla> NoEnEsperaAsync(ComandosSql sql, SesionActual sesion, string ambito, long numero, CancellationToken ct)
    {
        var estado = (string?)await sql.EscalarAsync(
            "SELECT estado FROM syn_version_recibida WHERE empresa_id = @e AND sucursal_id = @s AND ambito = @a AND numero = @n", ct,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", ambito), ("@n", numero));
        return estado is null ? ErroresSincronizacion.NoExiste("Versión") : TransicionInvalida(estado);
    }

    private static ErrorRegla TransicionInvalida(string estado) =>
        new(CodigoTransicionInvalida, "La versión ya no está en espera de confirmación (estado: " + estado + "); vuelva a consultar (IT-704, E7).");

    private async Task BitacoraAsync(
        ComandosSql sql, SesionActual sesion, Guid versionId, string accion, Dictionary<string, object?> nuevos, DateTimeOffset ahora, CancellationToken ct)
    {
        // Misma entidad que la activación automática (el enlace vigente), ahora con el usuario y la PC de quien decidió.
        var enlace = await sql.EscalarAsync("SELECT id FROM syn_enlace WHERE vigente = 1 AND sucursal_id = @s", ct, ("@s", sesion.SucursalId)) as Guid?;
        await EscritorDeBitacora.EscribirAsync(
            operacion, LlamadasDelEnlace.Bitacora, enlace ?? versionId, accion,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = "en_espera" }), EscritorDeBitacora.Serializar(nuevos),
            sesion.UsuarioId, sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId, null, ct, sesion.EmpresaId, sesion.SucursalId, ahora);
    }
}

/// <summary>
/// Lo que el latido de la sucursal informa de las versiones: la activa de cada ámbito, las rechazadas que el central aún no conoce y las que esperan
/// confirmación (IT-705; 20 como máximo, por ámbito y número). Las en espera no se marcan como informadas: se repiten mientras esperen.
/// </summary>
internal static class VersionesParaElLatido
{
    public static async Task<(IReadOnlyList<VersionActiva> Activas, IReadOnlyList<VersionRechazada> Rechazadas, IReadOnlyList<Guid> Ids, IReadOnlyList<VersionActiva> EnEspera)> LeerAsync(
        ComandosSql sql, Guid sucursalId, CancellationToken ct)
    {
        var activas = await sql.ListarAsync(
            "SELECT ambito, MAX(numero) FROM syn_version_recibida WHERE sucursal_id = @s AND estado = 'activa' GROUP BY ambito ORDER BY ambito",
            l => new VersionActiva(l.GetString(0), l.GetInt64(1)), ct, ("@s", sucursalId));
        var rechazadas = await sql.ListarAsync(
            "SELECT ambito, numero, motivo, id FROM syn_version_recibida WHERE sucursal_id = @s AND estado = 'rechazada' AND informada = 0 ORDER BY numero, id LIMIT 20",
            l => (Version: new VersionRechazada(l.GetString(0), l.GetInt64(1), ComandosSql.TextoONulo(l, 2)), Id: l.GetGuid(3)), ct, ("@s", sucursalId));
        var enEspera = await sql.ListarAsync(
            "SELECT ambito, numero FROM syn_version_recibida WHERE sucursal_id = @s AND estado = 'en_espera' ORDER BY ambito, numero LIMIT 20",
            l => new VersionActiva(l.GetString(0), l.GetInt64(1)), ct, ("@s", sucursalId));
        return (activas, [.. rechazadas.Select(r => r.Version)], [.. rechazadas.Select(r => r.Id)], enEspera);
    }

    /// <summary>Tras un latido correcto: guarda lo disponible y da por informadas las rechazadas que viajaron en él.</summary>
    public static async Task GuardarAsync(ComandosSql sql, Guid enlaceId, IReadOnlyList<Guid> informadas, JsonElement respuesta, CancellationToken ct)
    {
        var disponibles = respuesta.TryGetProperty("versionesDisponibles", out var v) && v.ValueKind == JsonValueKind.Array ? v.GetRawText() : "[]";
        _ = await sql.EjecutarAsync("UPDATE syn_enlace SET versiones_disponibles = @v WHERE id = @id", ct, ("@v", disponibles), ("@id", enlaceId));
        foreach (var id in informadas)
        {
            _ = await sql.EjecutarAsync("UPDATE syn_version_recibida SET informada = 1 WHERE id = @id AND estado = 'rechazada'", ct, ("@id", id));
        }
    }
}
