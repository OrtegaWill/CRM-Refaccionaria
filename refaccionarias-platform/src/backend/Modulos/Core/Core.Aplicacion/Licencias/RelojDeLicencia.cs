using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Dominio.Licencias;

namespace Plataforma.Core.Aplicacion.Licencias;

/// <summary>Lo guardado en <c>core_licencia_tiempo</c> para una organización: el tiempo de la licencia, la última lectura y el contador monotónico.</summary>
internal sealed record TiempoGuardado(TiempoDeLicencia Tiempo, LecturaDelReloj Lectura, Guid? Arranque, TimeSpan Marca, bool Existe);

/// <summary>
/// Lee y guarda el tiempo de la licencia (SPEC-SYN-004 §9.3; IT-599, punto 6). Siempre dentro de la transacción de quien llama y con la fila bloqueada
/// (<c>FOR UPDATE</c>): dos lecturas a la vez se turnan y cada una suma solo lo suyo. Orden de bloqueos: organización (si la toma quien llama), luego tiempo.
/// </summary>
internal sealed class RelojDeLicencia(ComandosSql sql, IReloj reloj, IRelojMonotonico monotonico, OpcionesDeLicencia opciones)
{
    public async Task<TiempoGuardado> CargarAsync(Guid organizacionId, CancellationToken ct, bool bloquear = true)
    {
        var guardado = await LeerFilaAsync(organizacionId, bloquear, ct);
        if (!guardado.Existe && bloquear)
        {
            // La primera lectura crea la fila; dos primeras lecturas a la vez no chocan (INSERT IGNORE) y la segunda espera el bloqueo de la primera.
            _ = await sql.EjecutarAsync(
                "INSERT IGNORE INTO core_licencia_tiempo (organizacion_id, actualizado_en, version) VALUES (@o, @ahora, 1)", ct, ("@o", organizacionId), ("@ahora", reloj.Ahora));
            guardado = await LeerFilaAsync(organizacionId, bloquear, ct);
        }

        return guardado;
    }

    private async Task<TiempoGuardado> LeerFilaAsync(Guid organizacionId, bool bloquear, CancellationToken ct)
    {
        var fila = await sql.ListarAsync(
            "SELECT ultima_hora_confiable, mayor_hora_vista, dias_operados, ultima_lectura, reloj_dudoso, operado_monotonico_ms, arranque, marca_monotonica_ms, "
            + "ultima_lectura_estado FROM core_licencia_tiempo WHERE organizacion_id = @o" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new TiempoGuardado(
                new TiempoDeLicencia(
                    ComandosSql.FechaONula(l, 0), ComandosSql.FechaONula(l, 1), l.GetInt32(2), ComandosSql.FechaONula(l, 3), l.GetBoolean(4),
                    TimeSpan.FromMilliseconds(l.GetInt64(5))),
                l.GetString(8) switch { "atrasado" => LecturaDelReloj.Atrasado, "dudoso" => LecturaDelReloj.Dudoso, _ => LecturaDelReloj.Normal },
                ComandosSql.GuidONulo(l, 6),
                TimeSpan.FromMilliseconds(l.GetInt64(7)),
                true),
            ct,
            ("@o", organizacionId));
        return fila.Count > 0 ? fila[0] : new TiempoGuardado(TiempoDeLicencia.Inicial, LecturaDelReloj.Normal, null, TimeSpan.Zero, false);
    }

    /// <summary>Lee el reloj, suma lo que avanzó el contador monotónico desde la lectura anterior de este mismo arranque y guarda el estado.</summary>
    public async Task<TiempoGuardado> LeerYGuardarAsync(Guid organizacionId, UmbralesDelReloj umbrales, CancellationToken ct)
    {
        var guardado = await CargarAsync(organizacionId, ct);
        var ahora = monotonico.Transcurrido;
        var transcurrido = guardado.Arranque == monotonico.Arranque ? ahora - guardado.Marca : TimeSpan.Zero;
        var (tiempo, lectura) = guardado.Tiempo.Leer(reloj.Ahora, transcurrido, umbrales);
        var nuevo = new TiempoGuardado(tiempo, lectura, monotonico.Arranque, ahora, true);
        await GuardarAsync(organizacionId, nuevo, guardado.Existe, ct);
        return nuevo;
    }

    /// <summary>Registra una hora confiable (la de emisión de la licencia que se instala) y guarda (§9.3.1).</summary>
    public async Task ConHoraConfiableAsync(Guid organizacionId, DateTimeOffset hora, CancellationToken ct)
    {
        var guardado = await CargarAsync(organizacionId, ct);
        var nuevo = guardado with { Tiempo = guardado.Tiempo.ConHoraConfiable(hora), Lectura = LecturaDelReloj.Normal };
        await GuardarAsync(organizacionId, nuevo, guardado.Existe, ct);
    }

    public UmbralesDelReloj Umbrales(TimeZoneInfo zona) =>
        new(TimeSpan.FromHours(Math.Max(opciones.ToleranciaDeAtrasoHoras, 0)), Math.Max(opciones.MargenDeSaltoDias, 0), zona);

    private async Task GuardarAsync(Guid organizacionId, TiempoGuardado g, bool existe, CancellationToken ct)
    {
        var t = g.Tiempo;
        (string, object?)[] parametros =
        [
            ("@o", organizacionId), ("@c", t.UltimaHoraConfiable), ("@m", t.MayorHoraVista), ("@d", t.DiasOperados), ("@l", t.UltimaLectura),
            ("@du", t.RelojDudoso), ("@e", g.Lectura switch { LecturaDelReloj.Atrasado => "atrasado", LecturaDelReloj.Dudoso => "dudoso", _ => "normal" }),
            ("@mo", (long)t.OperadoMonotonico.TotalMilliseconds), ("@a", g.Arranque), ("@ma", Math.Max((long)g.Marca.TotalMilliseconds, 0L)), ("@ahora", reloj.Ahora),
        ];
        _ = existe
            ? await sql.EjecutarAsync(
                "UPDATE core_licencia_tiempo SET ultima_hora_confiable = @c, mayor_hora_vista = @m, dias_operados = @d, ultima_lectura = @l, reloj_dudoso = @du, "
                + "ultima_lectura_estado = @e, operado_monotonico_ms = @mo, arranque = @a, marca_monotonica_ms = @ma, actualizado_en = @ahora, version = version + 1 "
                + "WHERE organizacion_id = @o", ct, parametros)
            : await sql.EjecutarAsync(
                "INSERT INTO core_licencia_tiempo (organizacion_id, ultima_hora_confiable, mayor_hora_vista, dias_operados, ultima_lectura, reloj_dudoso, "
                + "ultima_lectura_estado, operado_monotonico_ms, arranque, marca_monotonica_ms, actualizado_en, version) "
                + "VALUES (@o, @c, @m, @d, @l, @du, @e, @mo, @a, @ma, @ahora, 1)", ct, parametros);
    }
}
