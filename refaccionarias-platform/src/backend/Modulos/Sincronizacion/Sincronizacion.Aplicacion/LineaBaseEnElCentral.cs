using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Apertura de una línea base: <c>POST /linea-base</c> (SPEC-SYN-002 §7.1). <c>Totales</c> son los de la sucursal por módulo, tomados en la misma lectura que el corte.</summary>
public sealed record AperturaDeLineaBase(Guid Id, int Epoca, long Corte, int Partes, JsonElement Totales);

/// <summary>Una parte: <c>PUT /linea-base/{id}/partes/{n}</c>. <c>Resumen</c> es el SHA-256 hexadecimal del contenido en UTF-8; <c>Numero</c> es el del bloque en su módulo.</summary>
public sealed record ParteDeLineaBase(string? Modulo, int Numero, string? Resumen, string? Contenido);

/// <summary>Un rechazo de la línea base: estado HTTP, error de regla y, en el cierre, las diferencias por módulo.</summary>
public sealed record RechazoDeLineaBase(int Estado, ErrorRegla Error, IReadOnlyList<DiferenciaDeTotal>? Diferencias = null);

/// <summary>Resultado de una operación de línea base en el central: el cuerpo de la respuesta o el rechazo.</summary>
public sealed record RespuestaDeLineaBase(object? Valor, RechazoDeLineaBase? Rechazo)
{
    public static RespuestaDeLineaBase Con(object valor) => new(valor, null);

    public static RespuestaDeLineaBase Sin(int estado, ErrorRegla error, IReadOnlyList<DiferenciaDeTotal>? diferencias = null) => new(null, new RechazoDeLineaBase(estado, error, diferencias));
}

/// <summary>Una diferencia entre los totales de la sucursal y los del central: módulo, nombre del total, y los dos valores (nulo = no existe).</summary>
public sealed record DiferenciaDeTotal(string Modulo, string Total, decimal? Sucursal, decimal? Central);

/// <summary>Comparación de totales por módulo (línea base y conciliación): una clave que falta en un lado cuenta como 0.</summary>
public static class ComparadorDeTotales
{
    public static IReadOnlyList<DiferenciaDeTotal> Comparar(string modulo, IReadOnlyDictionary<string, decimal> sucursal, IReadOnlyDictionary<string, decimal> central)
    {
        var diferencias = new List<DiferenciaDeTotal>();
        foreach (var clave in sucursal.Keys.Union(central.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var s = sucursal.TryGetValue(clave, out var vs) ? vs : 0m;
            var c = central.TryGetValue(clave, out var vc) ? vc : 0m;
            if (s != c)
            {
                diferencias.Add(new DiferenciaDeTotal(modulo, clave, sucursal.TryGetValue(clave, out var a) ? a : null, central.TryGetValue(clave, out var b) ? b : null));
            }
        }

        return diferencias;
    }

    public static IReadOnlyDictionary<string, decimal> Leer(JsonElement totales) =>
        totales.ValueKind == JsonValueKind.Object
            ? totales.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDecimal(), StringComparer.Ordinal)
            : new Dictionary<string, decimal>();
}

/// <summary>
/// Tope de una parte de línea base en el central (IT-684). La sucursal manda bloques de 500 filas; 5,000 filas es 10 veces eso (y el tope por evento de
/// IT-680). Los bytes (UTF-8 del contenido completo) cubren también las partes sin <c>filas</c> (CORE, PCs): 8 MiB son 16 KB por fila de 500 y 1/8 del PUT.
/// Justo en el tope se acepta; solo se rechaza lo que lo pasa.
/// </summary>
public static class TopeDeParteDeLineaBase
{
    public const int Filas = 5_000;

    public const int Bytes = 8_388_608;

    /// <summary>Filas y bytes de una parte. Las filas son la suma de las listas <c>filas</c> del contenido (arreglo, o un objeto cuyas propiedades son arreglos).</summary>
    public static (int Filas, int Bytes) Medir(string contenido)
    {
        var bytes = System.Text.Encoding.UTF8.GetByteCount(contenido);
        if (bytes > Bytes)
        {
            return (0, bytes);
        }

        try
        {
            var raiz = JsonElement.Parse(contenido);
            if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("filas", out var filas))
            {
                return (0, bytes);
            }

            return filas.ValueKind switch
            {
                JsonValueKind.Array => (filas.GetArrayLength(), bytes),
                JsonValueKind.Object => (filas.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Array).Sum(p => p.Value.GetArrayLength()), bytes),
                _ => (0, bytes),
            };
        }
        catch (JsonException)
        {
            return (0, bytes);
        }
    }

    public static bool Excede((int Filas, int Bytes) medida) => medida.Filas > Filas || medida.Bytes > Bytes;
}

/// <summary>
/// Lado del central de la línea base (SPEC-SYN-002 §8.6 pasos 4 y 5). Cada operación bloquea primero la fila de <c>syn_estado_sucursal</c> (el mismo primer
/// bloqueo que la recepción) y después la línea base. Las partes se guardan sin cargar; el cierre las carga y compara los totales en UNA transacción: si
/// no cuadra, no queda nada cargado y la línea base queda <c>rechazada</c> con sus diferencias.
/// </summary>
public sealed class LineaBaseEnElCentral(
    IConexionOperacion operacion, IEnumerable<IExportadorDeLineaBase> exportadores, ICandadoPorClave candado, IReloj reloj)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<RespuestaDeLineaBase> AbrirAsync(IdentidadDelEnlace identidad, AperturaDeLineaBase apertura, CancellationToken cancelacion)
    {
        if (apertura.Id == Guid.Empty || apertura.Corte < 0 || apertura.Partes < 0 || apertura.Totales.ValueKind != JsonValueKind.Array)
        {
            return RespuestaDeLineaBase.Sin(400, ErroresSincronizacion.PeticionMalFormada());
        }

        if (apertura.Epoca != identidad.Epoca)
        {
            return RespuestaDeLineaBase.Sin(409, ErroresSincronizacion.LoteDeOtraEpoca());
        }

        var ahora = reloj.Ahora;
        await EstadoDeLaSucursal.AsegurarAsync(operacion, identidad, ahora, cancelacion);
        return (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var recibido = await sql.ContarAsync("SELECT recibido_hasta FROM syn_estado_sucursal WHERE sucursal_id = @s FOR UPDATE", ct, ("@s", identidad.SucursalId));
                var existente = await sql.PrimeroAsync(
                    "SELECT estado, sucursal_id FROM syn_linea_base WHERE id = @id FOR UPDATE", l => new ExistenteDeLinea(l.GetString(0), l.GetGuid(1)), ct, ("@id", apertura.Id));
                if (existente is { } previa)
                {
                    if (previa.Sucursal != identidad.SucursalId)
                    {
                        return Resultado.Correcto(RespuestaDeLineaBase.Sin(404, ErroresSincronizacion.LineaBaseNoExiste()));
                    }

                    // Reanudar: la misma línea base abierta de nuevo dice qué partes ya tiene.
                    return Resultado.Correcto(previa.Estado == "abierta"
                        ? RespuestaDeLineaBase.Con(new { id = apertura.Id, recibidas = await RecibidasAsync(sql, apertura.Id, ct) })
                        : RespuestaDeLineaBase.Sin(409, ErroresSincronizacion.LineaBaseCerrada()));
                }

                if (recibido > 0)
                {
                    return Resultado.Correcto(RespuestaDeLineaBase.Sin(409, ErroresSincronizacion.LineaBaseYaHayEnvio()));
                }

                // Repetir desde cero: la que seguía abierta de esta sucursal se abandona.
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_linea_base SET estado = 'abandonada', cerrada_en = @ahora, actualizado_en = @ahora, version = version + 1 WHERE sucursal_id = @s AND estado = 'abierta'",
                    ct, ("@ahora", ahora), ("@s", identidad.SucursalId));
                _ = await sql.EjecutarAsync(
                    "INSERT INTO syn_linea_base (id, organizacion_id, empresa_id, sucursal_id, epoca, corte, partes, totales, estado, creado_en, actualizado_en) "
                    + "VALUES (@id, @o, @e, @s, @ep, @corte, @partes, @totales, 'abierta', @ahora, @ahora)",
                    ct, ("@id", apertura.Id), ("@o", identidad.OrganizacionId), ("@e", identidad.EmpresaId), ("@s", identidad.SucursalId), ("@ep", apertura.Epoca),
                    ("@corte", apertura.Corte), ("@partes", apertura.Partes), ("@totales", apertura.Totales.GetRawText()), ("@ahora", ahora));
                return Resultado.Correcto(RespuestaDeLineaBase.Con(new { id = apertura.Id, recibidas = Array.Empty<int>() }));
            },
            cancelacion)).Valor;
    }

    public async Task<RespuestaDeLineaBase> RecibirParteAsync(IdentidadDelEnlace identidad, Guid id, int numero, ParteDeLineaBase parte, CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(parte.Modulo) || parte.Contenido is null || string.IsNullOrWhiteSpace(parte.Resumen) || numero < 1 || parte.Numero < 1)
        {
            return RespuestaDeLineaBase.Sin(400, ErroresSincronizacion.PeticionMalFormada());
        }

        // El resumen se comprueba antes de tocar nada: una parte con resumen distinto no se guarda (SPEC-SYN-002 §8.6 paso 4).
        var resumen = TomarLineaBase.ResumenDe(parte.Contenido);
        if (!string.Equals(TomarLineaBase.Hex(resumen), parte.Resumen.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return RespuestaDeLineaBase.Sin(422, ErroresSincronizacion.LineaBaseResumenDistinto());
        }

        // El tope también va antes de abrir la transacción: una parte que lo pasa no se guarda (IT-684).
        var medida = TopeDeParteDeLineaBase.Medir(parte.Contenido);
        if (TopeDeParteDeLineaBase.Excede(medida))
        {
            return RespuestaDeLineaBase.Sin(422, ErroresSincronizacion.LineaBaseParteExcedeElTope(medida.Filas, medida.Bytes, TopeDeParteDeLineaBase.Filas, TopeDeParteDeLineaBase.Bytes));
        }

        return (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                _ = await sql.ContarAsync("SELECT recibido_hasta FROM syn_estado_sucursal WHERE sucursal_id = @s FOR UPDATE", ct, ("@s", identidad.SucursalId));
                var linea = await LeerAsync(sql, identidad, id, ct);
                if (linea is null)
                {
                    return Resultado.Correcto(RespuestaDeLineaBase.Sin(404, ErroresSincronizacion.LineaBaseNoExiste()));
                }

                if (linea.Estado != "abierta")
                {
                    return Resultado.Correcto(RespuestaDeLineaBase.Sin(409, ErroresSincronizacion.LineaBaseCerrada()));
                }

                if (numero > linea.Partes)
                {
                    return Resultado.Correcto(RespuestaDeLineaBase.Sin(400, ErroresSincronizacion.PeticionMalFormada()));
                }

                var previa = await sql.PrimeroAsync(
                    "SELECT resumen FROM syn_linea_base_parte WHERE linea_base_id = @id AND numero = @n", l => (byte[])l.GetValue(0), ct, ("@id", id), ("@n", numero));
                if (previa is not null)
                {
                    return Resultado.Correcto(previa.AsSpan().SequenceEqual(resumen)
                        ? RespuestaDeLineaBase.Con(new { numero, recibida = true })
                        : RespuestaDeLineaBase.Sin(409, ErroresSincronizacion.LineaBaseParteDistinta()));
                }

                _ = await sql.EjecutarAsync(
                    "INSERT INTO syn_linea_base_parte (linea_base_id, numero, modulo, numero_modulo, resumen, contenido, confirmada) VALUES (@id, @n, @m, @nm, @r, @c, 1)",
                    ct, ("@id", id), ("@n", numero), ("@m", parte.Modulo), ("@nm", parte.Numero), ("@r", resumen), ("@c", parte.Contenido));
                return Resultado.Correcto(RespuestaDeLineaBase.Con(new { numero, recibida = true }));
            },
            cancelacion)).Valor;
    }

    public async Task<RespuestaDeLineaBase> CerrarAsync(IdentidadDelEnlace identidad, Guid id, CancellationToken cancelacion)
    {
        // El mismo candado que la aplicación de la sucursal: no se carga la línea base mientras se aplican eventos de esa sucursal.
        var respuesta = await candado.EnExclusivaAsync(
            AplicarPendientes.Candado, identidad.SucursalId.ToString(), ct => CerrarEnExclusivaAsync(identidad, id, ct),
            RespuestaDeLineaBase.Sin(409, ErroresSincronizacion.LineaBaseOcupada()), cancelacion);
        return respuesta;
    }

    private async Task<RespuestaDeLineaBase> CerrarEnExclusivaAsync(IdentidadDelEnlace identidad, Guid id, CancellationToken cancelacion)
    {
        IReadOnlyList<DiferenciaDeTotal> diferencias = [];
        RechazoDeLineaBase? rechazo = null;
        long corte = 0;
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = reloj.Ahora;
                var sql = new ComandosSql(operacion);
                _ = await sql.ContarAsync("SELECT recibido_hasta FROM syn_estado_sucursal WHERE sucursal_id = @s FOR UPDATE", ct, ("@s", identidad.SucursalId));
                var linea = await LeerAsync(sql, identidad, id, ct);
                if (linea is null)
                {
                    rechazo = new RechazoDeLineaBase(404, ErroresSincronizacion.LineaBaseNoExiste());
                    return Resultado.Fallo(rechazo.Error);
                }

                if (linea.Estado != "abierta")
                {
                    rechazo = new RechazoDeLineaBase(409, ErroresSincronizacion.LineaBaseCerrada());
                    return Resultado.Fallo(rechazo.Error);
                }

                var partes = await sql.ListarAsync(
                    "SELECT numero, modulo, numero_modulo, contenido FROM syn_linea_base_parte WHERE linea_base_id = @id ORDER BY numero",
                    l => (Numero: l.GetInt32(0), Modulo: l.GetString(1), NumeroModulo: l.GetInt32(2), Contenido: l.GetString(3)), ct, ("@id", id));
                if (partes.Count != linea.Partes || partes.Select((p, i) => p.Numero == i + 1).Contains(false))
                {
                    rechazo = new RechazoDeLineaBase(409, ErroresSincronizacion.LineaBaseIncompleta());
                    return Resultado.Fallo(rechazo.Error);
                }

                // Una parte guardada antes del tope (IT-684) que lo pase: se rechaza la línea base sin cargar nada, como carga_rechazada.
                var excedida = partes.FirstOrDefault(p => TopeDeParteDeLineaBase.Excede(TopeDeParteDeLineaBase.Medir(p.Contenido)));
                if (excedida.Modulo is not null)
                {
                    diferencias = [new DiferenciaDeTotal(excedida.Modulo, "parte_excede_el_tope", null, null)];
                    rechazo = new RechazoDeLineaBase(422, ErroresSincronizacion.LineaBaseNoCuadra(), diferencias);
                    return Resultado.Fallo(rechazo.Error);
                }

                var porModulo = exportadores.ToDictionary(e => e.Modulo, StringComparer.Ordinal);
                var faltan = new List<DiferenciaDeTotal>();
                foreach (var parte in partes)
                {
                    if (!porModulo.TryGetValue(parte.Modulo, out var exportador))
                    {
                        faltan.Add(new DiferenciaDeTotal(parte.Modulo, "sin_exportador", null, null));
                        continue;
                    }

                    try
                    {
                        await exportador.CargarAsync(new BloqueDeLineaBase(parte.Modulo, parte.NumeroModulo, parte.Contenido), new ContextoDeCarga(identidad.OrganizacionId, identidad.EmpresaId, identidad.SucursalId), ct);
                    }
                    catch (InvalidOperationException)
                    {
                        // El módulo rechazó una parte (otra empresa, llave repetida, referencia rota): no se carga nada y la línea base queda rechazada con el
                        // módulo, sin el detalle interno; se puede repetir (§8.6 paso 5; IT-524). Antes salía un error interno y quedaba abierta.
                        faltan.Add(new DiferenciaDeTotal(parte.Modulo, "carga_rechazada", null, null));
                        break;
                    }
                }

                if (faltan.Any(f => f.Total == "carga_rechazada"))
                {
                    // Sin comparar totales: lo cargado hasta aquí se revierte completo.
                    diferencias = faltan;
                    rechazo = new RechazoDeLineaBase(422, ErroresSincronizacion.LineaBaseNoCuadra(), faltan);
                    return Resultado.Fallo(rechazo.Error);
                }

                var encontradas = new List<DiferenciaDeTotal>(faltan);
                foreach (var modulo in JsonElement.Parse(linea.Totales).EnumerateArray())
                {
                    var nombre = modulo.GetProperty("modulo").GetString()!;
                    if (!porModulo.TryGetValue(nombre, out var exportador))
                    {
                        if (!faltan.Any(f => f.Modulo == nombre))
                        {
                            encontradas.Add(new DiferenciaDeTotal(nombre, "sin_exportador", null, null));
                        }

                        continue;
                    }

                    var delCentral = await exportador.TotalesAsync(identidad.SucursalId, TomarLineaBase.Desde, TomarLineaBase.Hasta, ct);
                    encontradas.AddRange(ComparadorDeTotales.Comparar(nombre, ComparadorDeTotales.Leer(modulo.GetProperty("totales")), delCentral.Totales));
                }

                // Un módulo con partes cargadas que no trae totales no se puede comprobar: se rechaza en vez de aceptarlo sin comparar.
                var conTotales = JsonElement.Parse(linea.Totales).EnumerateArray().Select(m => m.GetProperty("modulo").GetString()).ToHashSet();
                foreach (var modulo in partes.Select(p => p.Modulo).Distinct(StringComparer.Ordinal))
                {
                    if (!conTotales.Contains(modulo) && !encontradas.Any(d => d.Modulo == modulo))
                    {
                        encontradas.Add(new DiferenciaDeTotal(modulo, "sin_totales", null, null));
                    }
                }

                if (encontradas.Count > 0)
                {
                    // Se revierte la carga completa: el central no conserva nada de una línea base que no cuadra.
                    diferencias = encontradas;
                    rechazo = new RechazoDeLineaBase(422, ErroresSincronizacion.LineaBaseNoCuadra(), encontradas);
                    return Resultado.Fallo(rechazo.Error);
                }

                corte = linea.Corte;
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_linea_base SET estado = 'aceptada', cerrada_en = @ahora, actualizado_en = @ahora, version = version + 1 WHERE id = @id", ct, ("@ahora", ahora), ("@id", id));
                _ = await sql.EjecutarAsync("UPDATE syn_linea_base_parte SET contenido = '' WHERE linea_base_id = @id", ct, ("@id", id));

                // El envío de la sucursal sigue en corte + 1 (§8.6 paso 6): lo recibido y lo aplicado llegan hasta el corte.
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_estado_sucursal SET recibido_hasta = @c, aplicado_hasta = @c, actualizado_en = @ahora WHERE sucursal_id = @s",
                    ct, ("@c", corte), ("@ahora", ahora), ("@s", identidad.SucursalId));
                return Resultado.Correcto();
            },
            cancelacion);
        if (resultado.EsCorrecto)
        {
            return RespuestaDeLineaBase.Con(new { aceptada = true, corte });
        }

        if (rechazo is { Estado: 422 })
        {
            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    var ahora = reloj.Ahora;
                    _ = await new ComandosSql(operacion).EjecutarAsync(
                        "UPDATE syn_linea_base SET estado = 'rechazada', diferencias = @d, cerrada_en = @ahora, actualizado_en = @ahora, version = version + 1 WHERE id = @id AND estado = 'abierta'",
                        ct, ("@d", JsonSerializer.Serialize(diferencias, Json)), ("@ahora", ahora), ("@id", id));
                    return Resultado.Correcto();
                },
                cancelacion);
        }

        return new RespuestaDeLineaBase(null, rechazo);
    }

    private sealed record ExistenteDeLinea(string Estado, Guid Sucursal);

    private sealed record Fila(string Estado, int Partes, long Corte, string Totales);

    private static Task<Fila?> LeerAsync(ComandosSql sql, IdentidadDelEnlace identidad, Guid id, CancellationToken ct) =>
        sql.PrimeroAsync(
            "SELECT estado, partes, corte, CAST(totales AS CHAR) FROM syn_linea_base WHERE id = @id AND sucursal_id = @s FOR UPDATE",
            l => new Fila(l.GetString(0), l.GetInt32(1), l.GetInt64(2), l.GetString(3)), ct, ("@id", id), ("@s", identidad.SucursalId));

    private static async Task<int[]> RecibidasAsync(ComandosSql sql, Guid id, CancellationToken ct) =>
        [.. await sql.ListarAsync("SELECT numero FROM syn_linea_base_parte WHERE linea_base_id = @id ORDER BY numero", l => l.GetInt32(0), ct, ("@id", id))];
}
