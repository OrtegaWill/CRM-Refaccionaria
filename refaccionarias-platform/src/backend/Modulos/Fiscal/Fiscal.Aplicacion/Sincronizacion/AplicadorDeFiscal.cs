using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Contratos;
using static Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas;

namespace Plataforma.Fiscal.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen los eventos <c>fis.comprobante.*</c> (SPEC-SYN-002 §5, §7.3 y §8.3; IT-664). Cada evento trae en <c>filas</c> el comprobante
/// (<see cref="TablasDeFiscalReplicadas"/>): el central lo copia tal cual, sin recalcular importes ni volver a armar. <b>Nunca encola, timbra ni cancela</b>: no toca <c>fis_cola</c> ni
/// llama al proveedor. Corre en la transacción que abre SYN; no abre otra ni publica.
/// <para><b>Idempotente.</b> El comprobante y sus documentos se reescriben si su <c>version</c> es mayor o igual que la guardada (una foto vieja no regresa un estado); conceptos,
/// impuestos, relaciones y XML se insertan una vez. Nada se borra.</para>
/// <para><b>Referencias</b> (§8.3 punto 6): lo que se cita de FIS (comprobante sustituido o reintentado, relacionado, certificado y versión de catálogo) debe venir en el evento o
/// estar; si no, <c>Falta</c>. Un cambio de estado de un comprobante que el central no tiene es <c>Falta</c> (D2: lo trae la línea base). De otra empresa u otra sucursal:
/// <c>OtraEmpresa</c>. El documento de venta es de VEN: lo comprueba la llave foránea.</para>
/// </summary>
public sealed class AplicadorDeFiscal(ComandosSql sql) : IAplicadorDeEvento
{
    public IReadOnlyList<string> Tipos { get; } = TablasDeFiscalReplicadas.Tipos;

    public IReadOnlyList<int> Versiones { get; } = [EventosFiscales.Version];

    /// <summary>El comprobante, sus relacionados y sus documentos de venta (§8.3 punto 5). Un cuerpo ilegible no declara nada.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            var claves = new List<ReferenciaDeEvento>();
            if (ComprobanteDe(c) is { } id)
            {
                claves.Add(new ReferenciaDeEvento(Comprobante, id));
            }

            if (c.TryGetProperty("documentos", out var documentos) && documentos.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in documentos.EnumerateArray())
                {
                    if (d.ValueKind == JsonValueKind.Object && d.TryGetProperty("documentoId", out var v) && Guid.TryParse(v.GetString(), out var doc))
                    {
                        claves.Add(new ReferenciaDeEvento(Documento, doc));
                    }
                }
            }

            if (c.TryGetProperty("filas", out var filas) && filas.ValueKind == JsonValueKind.Object)
            {
                foreach (var (tabla, columna, tipo) in new[]
                {
                    ("fis_comprobante", "id", Comprobante), ("fis_comprobante", "sustituye_a_id", Comprobante), ("fis_comprobante", "reintento_de_id", Comprobante), ("fis_comprobante_relacion", "relacionado_id", Comprobante),
                    ("fis_comprobante_documento", "documento_venta_id", Documento),
                })
                {
                    if (filas.TryGetProperty(tabla, out var lista))
                    {
                        claves.AddRange(lista.EnumerateArray()
                            .Where(f => f.TryGetProperty(columna, out var v) && v.ValueKind == JsonValueKind.String)
                            .Select(f => new ReferenciaDeEvento(tipo, f.GetProperty(columna).GetGuid())));
                    }
                }
            }

            return [.. claves.Distinct()];
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (!Tipos.Contains(sobre.Tipo) || !Versiones.Contains(sobre.Version))
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que FIS no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            if (ComprobanteDe(c) is not { } comprobante)
            {
                return ResultadoDeAplicacion.Error($"{sobre.Tipo} no nombra su comprobante.");
            }

            return c.TryGetProperty("filas", out var filas) && filas.ValueKind == JsonValueKind.Object
                ? await CopiarAsync(sobre, comprobante, filas, cancelacion)
                : await ComprobarAsync(sobre, comprobante, cancelacion);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
        catch (DbException ex) when (ex.SqlState is "23000" or "HY000" && ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal))
        {
            // Un documento o una devolución de VEN que el central aún no tiene: el evento espera.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("fis.referencia", sobre.Id));
        }
        catch (DbException ex) when (ex.SqlState == "23000")
        {
            // Una llave de negocio repetida con otro identificador (serie y folio, folio fiscal, documento amparado dos veces): revisión, sin unir (§8.4).
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} repite una llave que ya existe.");
        }
    }

    private sealed record Escrita(Guid? Empresa, Guid? Sucursal, long? Version);

    /// <summary>Dueño y versión de una fila. Los certificados son de la empresa; las versiones de catálogo, del producto (sin empresa).</summary>
    private async Task<Escrita?> EscritaAsync(string tabla, Guid id, bool bloquear, CancellationToken ct)
    {
        var (empresa, sucursal, version) = tabla switch
        {
            "fis_catalogo_version" => ("NULL", "NULL", "NULL"),
            "fis_certificado" => ("empresa_id", "NULL", "NULL"),
            _ => ("empresa_id", "sucursal_id", PorNombre[tabla].Versionada ? "version" : "NULL"),
        };
        var filas = await sql.ListarAsync(
            $"SELECT {empresa}, {sucursal}, {version} FROM {tabla} WHERE id = @v LIMIT 1" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new Escrita(
                l.IsDBNull(0) ? null : l.GetGuid(0), l.IsDBNull(1) ? null : l.GetGuid(1), l.IsDBNull(2) ? null : Convert.ToInt64(l.GetValue(2), CultureInfo.InvariantCulture)),
            ct, ("@v", id));
        return filas.Count == 0 ? null : filas[0];
    }

    private static bool Ajena(Escrita e, SobreDeEvento sobre) =>
        (e.Empresa is { } empresa && empresa != sobre.EmpresaId) || (e.Sucursal is { } s && s != sobre.SucursalId);

    /// <summary>Un evento sin filas (publicado antes de IT-664): su comprobante ya debe estar en el central y ser de su empresa y sucursal.</summary>
    private async Task<ResultadoDeAplicacion> ComprobarAsync(SobreDeEvento sobre, Guid comprobante, CancellationToken ct)
    {
        var escrita = await EscritaAsync("fis_comprobante", comprobante, bloquear: false, ct);
        return escrita is null ? ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Comprobante, comprobante))
            : Ajena(escrita, sobre) ? ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Comprobante, comprobante))
            : ResultadoDeAplicacion.Aplicado;
    }

    private sealed record PorEscribir(Tabla Tabla, JsonElement Fila, Guid Id, Escrita? Escrita);

    private async Task<ResultadoDeAplicacion> CopiarAsync(SobreDeEvento sobre, Guid comprobante, JsonElement filas, CancellationToken ct)
    {
        foreach (var propiedad in filas.EnumerateObject())
        {
            if (!PorNombre.ContainsKey(propiedad.Name) && propiedad.Name != VersionDeCatalogoTabla.Nombre)
            {
                return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae filas de una tabla que FIS no aplica: {propiedad.Name}.");
            }
        }

        // D2: un cambio de estado no da de alta el comprobante; si el central no lo tiene, espera a su registro o a la línea base.
        var propio = await EscritaAsync("fis_comprobante", comprobante, bloquear: true, ct);
        if (propio is null && sobre.Tipo != EventosFiscales.Registrado)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Comprobante, comprobante));
        }

        if (propio is not null && Ajena(propio, sobre))
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Comprobante, comprobante));
        }

        // DEC-265 (1): la versión de catálogo que viene en el evento y el central no tiene se inserta (al escribir), con su mismo identificador.
        // Si el central ya tiene la versión del mismo archivo (mismo sha256) con otro identificador (la cargó otra sucursal), la reutiliza: el comprobante apunta a la existente. Mismo
        // sha256 con otra fecha de publicación u otro número de filas: revisión.
        var versiones = new List<JsonElement>();
        var reasignadas = new Dictionary<Guid, Guid>();
        if (filas.TryGetProperty(VersionDeCatalogoTabla.Nombre, out var delEvento))
        {
            foreach (var version in delEvento.EnumerateArray())
            {
                var suyaId = version.GetProperty("id").GetGuid();
                if (await EscritaAsync(VersionDeCatalogoTabla.Nombre, suyaId, bloquear: true, ct) is not null)
                {
                    continue;
                }

                var mismas = await sql.ListarAsync(
                    "SELECT id, publicado_en, filas FROM fis_catalogo_version WHERE sha256 = @sha LIMIT 1 FOR UPDATE",
                    l => (Id: l.GetGuid(0), Publicado: DateOnly.FromDateTime(l.GetDateTime(1)), Filas: Convert.ToInt64(l.GetValue(2), CultureInfo.InvariantCulture)), ct,
                    ("@sha", Valor(VersionDeCatalogoTabla.Col("sha256"), version)));
                if (mismas.Count == 0)
                {
                    versiones.Add(version);
                }
                else if (mismas[0].Publicado == (DateOnly)Valor(VersionDeCatalogoTabla.Col("publicado_en"), version)!
                    && mismas[0].Filas == (long)Valor(VersionDeCatalogoTabla.Col("filas"), version)!)
                {
                    reasignadas[suyaId] = mismas[0].Id;
                }
                else
                {
                    return ResultadoDeAplicacion.Error($"{sobre.Tipo}: la versión de catálogo repite el sha256 de otra con distinto contenido.");
                }
            }
        }

        // Primero se revisa todo (empresa, sucursal y referencias) y después se escribe: un evento detenido no deja nada a medias.
        var porEscribir = new List<PorEscribir>();
        var sinCertificado = new HashSet<Guid>();
        foreach (var tabla in Todas)
        {
            if (!filas.TryGetProperty(tabla.Nombre, out var lista))
            {
                continue;
            }

            foreach (var fila in lista.EnumerateArray())
            {
                var id = fila.GetProperty("id").GetGuid();
                var referencia = new ReferenciaDeEvento(tabla.Nombre, id);
                if (fila.GetProperty("sucursal_id").GetGuid() != sobre.SucursalId)
                {
                    return ResultadoDeAplicacion.OtraEmpresa(referencia);
                }

                // Solo el comprobante del evento y, en un cambio de estado, su sustituto (al acuse de una cancelación 01 el sustituto pasa a amparar).
                var deEste = tabla.Nombre switch
                {
                    "fis_comprobante" => id == comprobante
                        || (sobre.Tipo != EventosFiscales.Registrado && Valor(tabla.Col("sustituye_a_id"), fila) is Guid original && original == comprobante),
                    "fis_comprobante_impuesto" => porEscribir.Any(p => p.Tabla.Nombre == "fis_comprobante_concepto" && p.Id == fila.GetProperty("concepto_id").GetGuid()),
                    _ => fila.GetProperty("comprobante_id").GetGuid() is var suyo && (suyo == comprobante || porEscribir.Any(p => p.Tabla.Nombre == "fis_comprobante" && p.Id == suyo)),
                };
                if (!deEste)
                {
                    return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae filas de otro comprobante.");
                }

                var escrita = await EscritaAsync(tabla.Nombre, id, bloquear: true, ct);
                if (escrita is not null && Ajena(escrita, sobre))
                {
                    return ResultadoDeAplicacion.OtraEmpresa(referencia);
                }

                if (escrita is null && tabla.Nombre == "fis_comprobante" && id != comprobante)
                {
                    return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Comprobante, id)); // D2: el sustituto llega con su propio registro
                }

                foreach (var (columna, destino, tipo) in tabla.Referencias)
                {
                    if (Valor(tabla.Col(columna), fila) is not Guid referida || porEscribir.Any(p => p.Tabla.Nombre == destino && p.Id == referida)
                        || (destino == VersionDeCatalogoTabla.Nombre && (versiones.Any(v => v.GetProperty("id").GetGuid() == referida) || reasignadas.ContainsKey(referida))))
                    {
                        continue;
                    }

                    var suya = await EscritaAsync(destino, referida, bloquear: false, ct);
                    if (suya is null && destino == "fis_certificado")
                    {
                        _ = sinCertificado.Add(id); // DEC-265 (2): el certificado nunca viaja; el central guarda la referencia nula (el número del certificado sí se copia).
                        continue;
                    }

                    if (suya is null)
                    {
                        return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(tipo, referida));
                    }

                    if (Ajena(suya, sobre))
                    {
                        return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, referida));
                    }
                }

                porEscribir.Add(new PorEscribir(tabla, fila, id, escrita));
            }
        }

        foreach (var version in versiones)
        {
            await InsertarVersionAsync(version, ct);
        }

        foreach (var (tabla, fila, id, escrita) in porEscribir)
        {
            if (escrita is not null && (!tabla.Versionada || (long)Valor(tabla.Col("version"), fila)! < escrita.Version))
            {
                continue; // de solo inserción (el mismo identificador es la misma fila) o foto vieja: un evento atrasado no regresa nada
            }

            await EscribirFilaAsync(sobre, tabla, fila, id, escrita is not null, sinCertificado.Contains(id), reasignadas, ct);
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>
    /// La versión de catálogo de una sucursal, tal cual. Si el central ya tiene otra vigente (otra sucursal cargó otro archivo), esta entra como <c>reemplazada</c>: solo es la referencia
    /// del comprobante y la vigencia del central no la decide una sucursal. El mismo archivo con otro identificador choca con la llave del <c>sha256</c> y va a revisión.
    /// </summary>
    private async Task InsertarVersionAsync(JsonElement version, CancellationToken ct)
    {
        var tabla = VersionDeCatalogoTabla;
        var valores = tabla.Columnas.Select(c => ("@" + c.Nombre, Valor(c, version))).ToArray();
        if (Valor(tabla.Col("estado"), version) is "vigente" && await sql.ContarAsync("SELECT COUNT(*) FROM fis_catalogo_version WHERE estado = 'vigente'", ct) > 0)
        {
            valores[Array.FindIndex(tabla.Columnas, c => c.Nombre == "estado")] = ("@estado", "reemplazada");
        }

        _ = await sql.EjecutarAsync(
            $"INSERT INTO {tabla.Nombre} ({string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}) VALUES ({string.Join(", ", tabla.Columnas.Select(c => "@" + c.Nombre))})", ct, valores);
    }

    private async Task EscribirFilaAsync(
        SobreDeEvento sobre, Tabla tabla, JsonElement fila, Guid id, bool existe, bool sinCertificado, Dictionary<Guid, Guid> reasignadas, CancellationToken ct)
    {
        var columnas = tabla.Columnas.Where(c => c.Nombre != "id").ToList();
        object? ValorDe(Columna c) => c.Nombre switch
        {
            "certificado_id" when sinCertificado => null,
            "catalogo_version_id" when Valor(c, fila) is Guid v && reasignadas.TryGetValue(v, out var existente) => existente,
            _ => Valor(c, fila),
        };
        (string, object?)[] parametros = [("@id", id), ("@e", sobre.EmpresaId), .. columnas.Select(c => ("@" + c.Nombre, ValorDe(c)))];
        _ = existe
            ? await sql.EjecutarAsync(
                $"UPDATE {tabla.Nombre} SET {string.Join(", ", columnas.Select(c => $"{c.Nombre} = @{c.Nombre}"))} WHERE id = @id AND empresa_id = @e", ct, parametros)
            : await sql.EjecutarAsync(
                $"INSERT INTO {tabla.Nombre} (id, empresa_id, {string.Join(", ", columnas.Select(c => c.Nombre))}) VALUES (@id, @e, {string.Join(", ", columnas.Select(c => "@" + c.Nombre))})",
                ct, parametros);
    }
}
