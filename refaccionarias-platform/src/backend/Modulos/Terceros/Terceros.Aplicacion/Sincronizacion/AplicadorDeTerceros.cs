using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Terceros.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen los eventos <c>ter.tercero.*</c> y <c>ter.unidad.*</c> (SPEC-SYN-002 §7.2, §7.3, §8.3 y §13.3; IT-657). Cada evento trae la foto completa del
/// registro (<c>FotoDeRegistro</c>): el central la copia, no recalcula, salvo las dos columnas que TER deriva al escribir (<c>nombre_busqueda</c> e <c>identificador_fiscal_clave</c>).
/// Corre en la transacción que abre SYN; no abre otra ni publica eventos.
/// <para><b>Gana la versión mayor</b> (D1). Todo cambio de un hijo sube la versión del tercero o de la unidad, así que la foto del padre que gana reescribe a sus hijos (por su
/// identificador: aplicar dos veces no duplica un contacto ni una vigencia) y los roles; una foto vieja o repetida no cambia nada.</para>
/// <para><b>Referencias</b> (§8.3 punto 6): la clasificación, el tipo de unidad (D2: viajan como campo opcional de la foto y se escriben si faltan) y los propietarios deben estar;
/// si no, <c>Falta</c>. De otra empresa: <c>OtraEmpresa</c>. Mira todas las empresas a propósito: un identificador ajeno no se toca. Una llave de negocio repetida con otro
/// identificador (identificador fiscal, clave, público en general) va a revisión sin unir (D1).</para>
/// </summary>
public sealed class AplicadorDeTerceros(ComandosSql sql, IGeneradorIdentificador identificadores, IEnumerable<IIdentificadoresGenericos> genericos) : IAplicadorDeEvento
{
    private const string Tercero = "ter.tercero";
    private const string Unidad = "ter.unidad";
    private const string UnidadCreada = "ter.unidad.creada";
    private const string UnidadActualizada = "ter.unidad.actualizada";

    /// <summary>Columnas: <c>g</c> identificador, <c>t</c> texto, <c>d</c> decimal, <c>n</c> entero, <c>b</c> sí o no, <c>f</c> fecha y hora universal.</summary>
    private sealed record Columna(string Nombre, char Tipo)
    {
        public string Campo { get; } = string.Concat(Nombre.Split('_').Select((p, i) => i == 0 ? p : char.ToUpperInvariant(p[0]) + p[1..]));
    }

    private const string Auditoria = " creado_en:f creado_por:g dispositivo_id:g actualizado_en:f actualizado_por:g version:n";

    private static readonly Columna[] DelTercero = Columnas(
        "tipo_persona:t nombre:t nombre_comercial:t identificador_fiscal:t clave_externa:t clasificacion_id:g estado:t bloqueado_ventas:b bloqueado_compras:b incompleto:b" + Auditoria);

    private static readonly Columna[] DelContacto = Columnas(
        "nombre:t puesto:t telefono:t telefono_alterno:t correo:t preferencia_contacto:t es_principal:b consentimiento_comunicaciones:b consentimiento_en:f activo:b" + Auditoria);

    private static readonly Columna[] DeLaDireccion = Columnas(
        "tipo:t calle:t numero_exterior:t numero_interior:t colonia:t municipio:t estado:t codigo_postal:t pais:t referencias:t activo:b" + Auditoria);

    private static readonly Columna[] DeCondicionCliente = Columnas(
        "lista_precio_id:g descuento_porcentaje:d descuento_desde:f descuento_hasta:f descuento_tope:d vendedor_id:g exige_unidad:b" + Auditoria);

    private static readonly Columna[] DeCondicionProveedor = Columnas("condiciones_pago:t plazo_entrega_dias:n moneda_id:g" + Auditoria);

    private static readonly Columna[] DeClasificacion = Columnas("clave:t nombre:t activa:b" + Auditoria);

    private static readonly Columna[] DelTipoDeUnidad = Columnas("clave:t nombre:t medida_uso:t activo:b" + Auditoria);

    private static readonly Columna[] DeLaUnidad = Columnas("tipo_unidad_id:g identificador:t descripcion:t medida_uso:t lectura_uso:d estado:t" + Auditoria);

    private static readonly Columna[] DelPropietario = Columnas("tercero_id:g desde:f hasta:f motivo:t" + Auditoria);

    public IReadOnlyList<string> Tipos { get; } =
        [EventosDeTerceros.TerceroCreado, EventosDeTerceros.TerceroActualizado, UnidadCreada, UnidadActualizada, EventosDeTerceros.UnidadPropietarioCambiado];

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeCambios.VersionDeEvento];

    /// <summary>El tercero; o la unidad y los terceros que fueron sus propietarios: si uno se detiene, lo posterior espera detrás. Un cuerpo ilegible no declara nada.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            if (sobre.Tipo is EventosDeTerceros.TerceroCreado or EventosDeTerceros.TerceroActualizado)
            {
                return [new ReferenciaDeEvento(Tercero, Id(c, "terceroId"))];
            }

            var terceros = sobre.Tipo == EventosDeTerceros.UnidadPropietarioCambiado
                ? new[] { Opcional(c, "propietarioAnteriorId"), Opcional(c, "propietarioNuevoId") }.Where(p => p is not null).Select(p => p!.Value.GetGuid())
                : c.GetProperty("propietarios").EnumerateArray().Select(p => Id(p, "terceroId"));
            return [new ReferenciaDeEvento(Unidad, Id(c, "unidadId")), .. terceros.Distinct().Select(t => new ReferenciaDeEvento(Tercero, t))];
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
            return ResultadoDeAplicacion.Error($"Tipo o versión que TER no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            return sobre.Tipo switch
            {
                EventosDeTerceros.TerceroCreado or EventosDeTerceros.TerceroActualizado => await TerceroAsync(sobre, c, cancelacion),
                EventosDeTerceros.UnidadPropietarioCambiado => await PropietarioCambiadoAsync(sobre, c, cancelacion),
                _ => await UnidadAsync(sobre, c, cancelacion),
            };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
        catch (DbException ex) when (ex.SqlState is "23000" or "HY000" && ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal))
        {
            // Una referencia que el central aún no tiene (un usuario, una moneda): el evento espera.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("ter.referencia", sobre.Id));
        }
        catch (DbException ex) when (ex.SqlState == "23000")
        {
            // Una llave de negocio repetida con otro identificador (D1): revisión, sin unir.
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} repite una llave que ya existe.");
        }
    }

    private static Guid Id(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetGuid();

    private static Columna[] Columnas(string texto) =>
        [.. texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))];

    private static object? Valor(Columna columna, JsonElement fila)
    {
        if (!fila.TryGetProperty(columna.Campo, out var v) || v.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return columna.Tipo switch
        {
            'g' => v.GetGuid(),
            'd' => v.GetDecimal(),
            'n' => v.GetInt64(),
            'b' => v.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => v.GetInt32() != 0,
            },
            'f' => Utiles.Truncar(v.GetDateTimeOffset().ToUniversalTime()),
            _ => v.GetString(),
        };
    }

    private static int Version(JsonElement fila) => fila.GetProperty("version").GetInt32();

    private sealed record Escrita(Guid Empresa, int Version, Guid? Padre);

    /// <summary>De qué empresa es la fila, en qué versión va y, si se pide, de qué padre cuelga; nulo si no está. Bloquea la fila.</summary>
    private async Task<Escrita?> EscritaAsync(string tabla, Guid id, string? padre, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT empresa_id, version, {padre ?? "NULL"} FROM {tabla} WHERE id = @id FOR UPDATE",
            l => new Escrita(l.GetGuid(0), Convert.ToInt32(l.GetValue(1), CultureInfo.InvariantCulture), l.IsDBNull(2) ? null : l.GetGuid(2)), ct, ("@id", id));
        return filas.Count == 0 ? null : filas[0];
    }

    /// <summary>Inserta la fila o reescribe todas sus columnas. <paramref name="fijas"/> son las que no salen de la foto (empresa, padre y derivadas).</summary>
    private async Task EscribirAsync(string tabla, Columna[] columnas, JsonElement fila, Guid id, bool existe, Guid empresaId, CancellationToken ct, params (string Columna, object? Valor)[] fijas)
    {
        (string, object?)[] parametros =
            [("@id", id), ("@e", empresaId), .. columnas.Select(c => ("@" + c.Nombre, Valor(c, fila))), .. fijas.Select(f => ("@" + f.Columna, f.Valor))];
        var nombres = columnas.Select(c => c.Nombre).Concat(fijas.Select(f => f.Columna)).ToList();
        _ = existe
            ? await sql.EjecutarAsync($"UPDATE {tabla} SET {string.Join(", ", nombres.Select(n => $"{n} = @{n}"))} WHERE id = @id AND empresa_id = @e", ct, parametros)
            : await sql.EjecutarAsync($"INSERT INTO {tabla} (id, empresa_id, {string.Join(", ", nombres)}) VALUES (@id, @e, {string.Join(", ", nombres.Select(n => "@" + n))})", ct, parametros);
    }

    /// <summary>
    /// Una referencia sin evento propio (clasificación, tipo de unidad; D2): si no está y la foto la trae, se escribe; si la foto trae una versión mayor, se actualiza. <c>null</c> si
    /// queda lista; si no, el resultado que detiene el evento.
    /// </summary>
    private async Task<ResultadoDeAplicacion?> ReferenciaAsync(
        SobreDeEvento sobre, string tabla, string tipo, string nombreDelId, Columna[] columnas, Guid id, JsonElement? foto, CancellationToken ct)
    {
        var escrita = await EscritaAsync(tabla, id, null, ct);
        if (escrita is not null && escrita.Empresa != sobre.EmpresaId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, id));
        }

        if (foto is not { ValueKind: JsonValueKind.Object } f || Id(f, nombreDelId) != id)
        {
            return escrita is null ? ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(tipo, id)) : null;
        }

        if (escrita is null || Version(f) > escrita.Version)
        {
            // DEC-265: la misma clave con otro identificador (otra sucursal de la empresa) se guarda con un sufijo estable derivado del identificador.
            var clave = f.GetProperty("clave").GetString() ?? throw new FormatException("clave");
            clave = await ClavesDelCentral.SinChoqueAsync(sql, tabla, sobre.EmpresaId, id, clave, ct);
            await EscribirAsync(tabla, [.. columnas.Where(x => x.Nombre != "clave")], f, id, escrita is not null, sobre.EmpresaId, ct, ("clave", clave));
        }

        return null;
    }

    private static JsonElement? Opcional(JsonElement c, string propiedad) =>
        c.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;

    // ---- tercero ----

    private async Task<ResultadoDeAplicacion> TerceroAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "terceroId");
        var escrito = await EscritaAsync("ter_tercero", id, null, ct);
        if (escrito is not null && escrito.Empresa != sobre.EmpresaId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Tercero, id));
        }

        // Una foto vieja o repetida no cambia nada: la guardada ya es esa o una posterior.
        if (escrito is not null && Version(c) <= escrito.Version)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        if (Valor(DelTercero.Single(x => x.Nombre == "clasificacion_id"), c) is Guid clasificacion
            && await ReferenciaAsync(sobre, "ter_clasificacion", "ter.clasificacion", "clasificacionId", DeClasificacion, clasificacion, Opcional(c, "clasificacion"), ct) is { } detiene)
        {
            return detiene;
        }

        // Los hijos: cada uno debe ser de este tercero (y de la empresa) antes de escribir nada.
        var hijos = new List<(string Tabla, Columna[] Columnas, JsonElement Fila, Guid Id, bool Existe)>();
        foreach (var (tabla, columnas, campo, nombreDelId) in new[]
        {
            ("ter_contacto", DelContacto, "contactos", "contactoId"), ("ter_direccion", DeLaDireccion, "direcciones", "direccionId"),
            ("ter_condicion_cliente", DeCondicionCliente, "condicionesCliente", "condicionId"), ("ter_condicion_proveedor", DeCondicionProveedor, "condicionesProveedor", "condicionId"),
        })
        {
            var filas = Opcional(c, campo) is { } valor ? valor.ValueKind == JsonValueKind.Array ? valor.EnumerateArray().ToList() : [valor] : [];

            // El contacto que deja de ser principal se escribe antes que el nuevo principal (una sola principal por tercero).
            foreach (var fila in filas.OrderBy(f => Valor(DelContacto.Single(x => x.Nombre == "es_principal"), f) is true))
            {
                var hijo = Id(fila, nombreDelId);
                var suyo = await EscritaAsync(tabla, hijo, "tercero_id", ct);
                if (suyo is not null && suyo.Empresa != sobre.EmpresaId)
                {
                    return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tabla, hijo));
                }

                if (suyo is not null && suyo.Padre != id)
                {
                    return ResultadoDeAplicacion.Error($"{sobre.Tipo}: un registro de {tabla} ya es de otro tercero.");
                }

                hijos.Add((tabla, columnas, fila, hijo, suyo is not null));
            }
        }

        var nombre = Valor(DelTercero.Single(x => x.Nombre == "nombre"), c) as string ?? throw new FormatException("nombre");
        var identificador = Valor(DelTercero.Single(x => x.Nombre == "identificador_fiscal"), c) as string;
        var clave = identificador is not null && !genericos.Any(g => g.EsGenerico(identificador)) ? identificador : null;
        // DEC-265: si la empresa ya tiene otro «público en general» (el de otra sucursal), este se guarda como tercero común, también en sus eventos posteriores.
        var publico = Valor(new Columna("es_publico_general", 'b'), c) is true && !await ClavesDelCentral.HayOtroPublicoAsync(sql, sobre.EmpresaId, id, ct);
        // DEC-305 P8: el mismo identificador fiscal que ya tiene otro tercero de la empresa se acepta con la marca de revisión; no se une ni se rechaza (BR-TER: sin fusión automática).
        // Solo se marca el que llega DESPUÉS: el que ya tenía la llave (sin marca y con el mismo identificador) la conserva aunque reciba una versión nueva.
        var duplicado = clave is not null && (await sql.ListarAsync(
            "SELECT 1 FROM ter_tercero WHERE empresa_id = @e AND identificador_fiscal_clave = @c AND id <> @id LIMIT 1", l => l.GetInt32(0), ct,
            ("@e", sobre.EmpresaId), ("@c", clave), ("@id", id))).Count > 0
            && (escrito is null || await sql.ContarAsync(
                "SELECT COUNT(*) FROM ter_tercero WHERE id = @id AND posible_duplicado = 0 AND identificador_fiscal_clave <=> @c", ct, ("@id", id), ("@c", clave)) == 0);
        await EscribirAsync(
            "ter_tercero", DelTercero, c, id, escrito is not null, sobre.EmpresaId, ct,
            ("nombre_busqueda", TextoDeBusqueda.Normalizar(nombre)), ("identificador_fiscal_clave", clave), ("es_publico_general", publico), ("posible_duplicado", duplicado));

        foreach (var (tabla, columnas, fila, hijo, existe) in hijos)
        {
            await EscribirAsync(tabla, columnas, fila, hijo, existe, sobre.EmpresaId, ct, ("tercero_id", id));
        }

        await RolesAsync(sobre, id, c.GetProperty("roles").EnumerateArray().Select(r => r.GetString() ?? throw new FormatException("roles")).ToHashSet(StringComparer.Ordinal), ct);
        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>Los roles de la foto: los que ya no están se quitan (como en TER, es una relación); los nuevos llevan la hora del evento, porque la foto no trae su «desde».</summary>
    private async Task RolesAsync(SobreDeEvento sobre, Guid terceroId, HashSet<string> roles, CancellationToken ct)
    {
        var actuales = await sql.ListarAsync(
            "SELECT rol FROM ter_tercero_rol WHERE tercero_id = @t AND empresa_id = @e FOR UPDATE", l => l.GetString(0), ct, ("@t", terceroId), ("@e", sobre.EmpresaId));
        foreach (var quitado in actuales.Where(r => !roles.Contains(r)))
        {
            _ = await sql.EjecutarAsync("DELETE FROM ter_tercero_rol WHERE tercero_id = @t AND rol = @r AND empresa_id = @e", ct, ("@t", terceroId), ("@r", quitado), ("@e", sobre.EmpresaId));
        }

        var ahora = Utiles.Truncar(sobre.Ocurrio);
        foreach (var nuevo in roles.Where(r => !actuales.Contains(r)).Order(StringComparer.Ordinal))
        {
            // El identificador es del central; el rol se reconoce por tercero y rol (también en la línea base).
            _ = await sql.EjecutarAsync(
                "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en, creado_por, dispositivo_id) VALUES (@id, @e, @t, @r, @en, @en, @u, @dsp)",
                ct, ("@id", identificadores.Nuevo()), ("@e", sobre.EmpresaId), ("@t", terceroId), ("@r", nuevo), ("@en", ahora), ("@u", sobre.UsuarioId), ("@dsp", sobre.DispositivoId));
        }
    }

    // ---- unidad ----

    private async Task<ResultadoDeAplicacion> UnidadAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "unidadId");
        var escrita = await EscritaAsync("ter_unidad", id, null, ct);
        if (escrita is not null && escrita.Empresa != sobre.EmpresaId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Unidad, id));
        }

        if (escrita is not null && Version(c) <= escrita.Version)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        if (await ReferenciaAsync(sobre, "ter_tipo_unidad", "ter.tipo_unidad", "tipoUnidadId", DelTipoDeUnidad, Id(c, "tipoUnidadId"), Opcional(c, "tipoUnidad"), ct) is { } detiene)
        {
            return detiene;
        }

        var vigencias = new List<(JsonElement Fila, Guid Id, bool Existe)>();

        // La vigencia que se cierra se escribe antes que la nueva vigente (una sola vigente por unidad).
        foreach (var fila in c.GetProperty("propietarios").EnumerateArray().OrderBy(f => Valor(DelPropietario.Single(x => x.Nombre == "hasta"), f) is null))
        {
            if (await PropietarioAsync(sobre, Id(fila, "terceroId"), ct) is { } falta)
            {
                return falta;
            }

            var vigencia = Id(fila, "vigenciaId");
            var suya = await EscritaAsync("ter_unidad_propietario", vigencia, "unidad_id", ct);
            if (suya is not null && suya.Empresa != sobre.EmpresaId)
            {
                return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento("ter_unidad_propietario", vigencia));
            }

            if (suya is not null && suya.Padre != id)
            {
                return ResultadoDeAplicacion.Error($"{sobre.Tipo}: una vigencia ya es de otra unidad.");
            }

            vigencias.Add((fila, vigencia, suya is not null));
        }

        await EscribirAsync("ter_unidad", DeLaUnidad, c, id, escrita is not null, sobre.EmpresaId, ct);
        foreach (var (fila, vigencia, existe) in vigencias)
        {
            await EscribirAsync("ter_unidad_propietario", DelPropietario, fila, vigencia, existe, sobre.EmpresaId, ct, ("unidad_id", id));
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>El propietario de una vigencia: <c>null</c> si está y es de la empresa; si no, el resultado que detiene el evento.</summary>
    private async Task<ResultadoDeAplicacion?> PropietarioAsync(SobreDeEvento sobre, Guid terceroId, CancellationToken ct)
    {
        var tercero = await sql.ListarAsync("SELECT empresa_id FROM ter_tercero WHERE id = @id", l => l.GetGuid(0), ct, ("@id", terceroId));
        return tercero.Count == 0 ? ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Tercero, terceroId))
            : tercero[0] != sobre.EmpresaId ? ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Tercero, terceroId))
            : null;
    }

    /// <summary>
    /// <c>ter.unidad.propietario_cambiado</c> es el aviso del cambio: las vigencias viajan completas en el <c>ter.unidad.creada</c> o <c>.actualizada</c> de la misma operación. Aquí
    /// solo se comprueba que la unidad y los propietarios estén y sean de la empresa; no escribe nada.
    /// </summary>
    private async Task<ResultadoDeAplicacion> PropietarioCambiadoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "unidadId");
        var unidad = await sql.ListarAsync("SELECT empresa_id FROM ter_unidad WHERE id = @id", l => l.GetGuid(0), ct, ("@id", id));
        if (unidad.Count == 0)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Unidad, id));
        }

        if (unidad[0] != sobre.EmpresaId)
        {
            return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(Unidad, id));
        }

        foreach (var propietario in new[] { Opcional(c, "propietarioAnteriorId"), Opcional(c, "propietarioNuevoId") }.Where(p => p is not null).Select(p => p!.Value.GetGuid()))
        {
            if (await PropietarioAsync(sobre, propietario, ct) is { } falta)
            {
                return falta;
            }
        }

        return ResultadoDeAplicacion.Aplicado;
    }
}

/// <summary>
/// Lo que el central resuelve al juntar las filas de varias sucursales de la misma empresa (DEC-265, IT-657): cada fila conserva su identificador, porque las ventas la
/// referencian. Lo usan el aplicador y la línea base, así que las dos vías dan lo mismo.
/// </summary>
internal static class ClavesDelCentral
{
    private const int LargoDeClave = 50;

    /// <summary>La clave tal cual o, si otra fila de la empresa ya la usa, con el sufijo <c>~</c> y los últimos 12 dígitos del identificador (estable: el mismo en cada evento).</summary>
    public static async Task<string> SinChoqueAsync(ComandosSql sql, string tabla, Guid empresaId, Guid id, string clave, CancellationToken ct)
    {
        if (await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla} WHERE empresa_id = @e AND clave = @c AND id <> @id FOR UPDATE", ct, ("@e", empresaId), ("@c", clave), ("@id", id)) == 0)
        {
            return clave;
        }

        var sufijo = "~" + id.ToString("N")[^12..];
        return clave[..Math.Min(clave.Length, LargoDeClave - sufijo.Length)] + sufijo;
    }

    /// <summary>La empresa ya tiene otro «público en general». Lee con bloqueo por la llave única, para que dos sucursales a la vez no lo marquen las dos.</summary>
    public static async Task<bool> HayOtroPublicoAsync(ComandosSql sql, Guid empresaId, Guid id, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT id FROM ter_tercero WHERE empresa_id = @e AND publico_general_clave = 1 FOR UPDATE", l => l.GetGuid(0), ct, ("@e", empresaId))).Any(otro => otro != id);
}
