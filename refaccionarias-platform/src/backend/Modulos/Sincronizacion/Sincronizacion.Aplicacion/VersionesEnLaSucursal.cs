using System.Globalization;
using System.Text;
using System.Text.Json;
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
    IGeneradorIdentificador identificadores)
{
    public const string Candado = "syn.version";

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
        if (recibida is null || recibida.Estado is "rechazada" or "activa")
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

            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_version_recibida SET estado = 'validada', actualizado_en = @ahora, version = version + 1 WHERE id = @id AND estado = 'descargando'",
                        ct, ("@ahora", llamadas.Reloj.Ahora), ("@id", recibida.Id));
                    return Resultado.Correcto();
                },
                cancelacion);
        }

        return await ActivarAsync(enlace, recibida.Id, ambito, numero, cancelacion);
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

/// <summary>Lo que el latido de la sucursal informa de las versiones: la activa de cada ámbito y las rechazadas que el central aún no conoce.</summary>
internal static class VersionesParaElLatido
{
    public static async Task<(IReadOnlyList<VersionActiva> Activas, IReadOnlyList<VersionRechazada> Rechazadas, IReadOnlyList<Guid> Ids)> LeerAsync(
        ComandosSql sql, Guid sucursalId, CancellationToken ct)
    {
        var activas = await sql.ListarAsync(
            "SELECT ambito, MAX(numero) FROM syn_version_recibida WHERE sucursal_id = @s AND estado = 'activa' GROUP BY ambito ORDER BY ambito",
            l => new VersionActiva(l.GetString(0), l.GetInt64(1)), ct, ("@s", sucursalId));
        var rechazadas = await sql.ListarAsync(
            "SELECT ambito, numero, motivo, id FROM syn_version_recibida WHERE sucursal_id = @s AND estado = 'rechazada' AND informada = 0 ORDER BY numero, id LIMIT 20",
            l => (Version: new VersionRechazada(l.GetString(0), l.GetInt64(1), ComandosSql.TextoONulo(l, 2)), Id: l.GetGuid(3)), ct, ("@s", sucursalId));
        return (activas, [.. rechazadas.Select(r => r.Version)], [.. rechazadas.Select(r => r.Id)]);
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
