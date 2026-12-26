using System.Data.Common;
using System.Text.Json;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen los eventos <c>pos.*</c> (SPEC-SYN-002 §7.2, §8.3 y §14 paso 4; SPEC-POS-001 §5.1; IT-653). El central copia, no recalcula: cada importe, el esperado y la
/// diferencia del corte salen del cuerpo del evento; el usuario y la PC, del sobre. Corre en la transacción que abre SYN; no abre otra ni publica eventos.
/// <para><b>Idempotente.</b> Una caja, un turno, un movimiento, un arqueo, un corte o un pago que ya están no se repiten; la caja y el turno solo avanzan de versión (D2: gana la mayor).</para>
/// <para><b>Referencias</b> (§8.3 punto 6): la caja del turno, el turno de lo que cuelga de él, el pago que compensa un reembolso y el corte que anula una reapertura deben estar; si no,
/// <c>Falta</c> (D1: una caja anterior al enlace la resuelve la línea base; no hay filas de relleno). Si son de otra empresa o sucursal, <c>OtraEmpresa</c>. Mira todas las empresas a propósito:
/// un identificador ajeno no se toca.</para>
/// <para><b>Con <c>filas</c></b> (IT-833): las filas del hecho se copian tal como las dejó la sucursal, con sus ids (los renglones del corte, incluidos) y el rastro de declaraciones
/// (<c>pos_corte_intento</c>); el cuerpo solo se compara con ellas. Sin <c>filas</c> (eventos anteriores), los renglones del corte llevan un identificador propio del central. Las copias de
/// abonos y anticipos cobrados y las ventas en espera no tienen evento propio todavía.</para>
/// </summary>
public sealed class AplicadorDeCaja(ComandosSql sql, IGeneradorIdentificador identificadores) : IAplicadorDeEvento
{
    private const string Caja = "pos.caja";
    private const string Turno = "pos.turno";
    private const string Pago = "pos.pago";
    private const string Corte = "pos.corte";

    public IReadOnlyList<string> Tipos { get; } =
    [
        EventosDeCaja.CajaRegistrada, EventosDeCaja.CajaActualizada, EventosDeCaja.TurnoAbierto, EventosDeCaja.TurnoCerrado, EventosDeCaja.TurnoReabierto,
        EventosDeCaja.MovimientoRegistrado, EventosDeCaja.ArqueoRegistrado, EventosDeCaja.PagoRegistrado, EventosDeCaja.PagoDevuelto,
    ];

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeCambios.VersionDeEvento];

    /// <summary>La caja, el turno y el pago (y el pago que compensa): si una operación suya se detiene, las posteriores esperan detrás. Un cuerpo ilegible no declara nada.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            var claves = new List<ReferenciaDeEvento>();
            if (IdOpcional(c, "cajaId") is { } caja)
            {
                claves.Add(new ReferenciaDeEvento(Caja, caja));
            }

            if (IdOpcional(c, "turnoId") is { } turno)
            {
                claves.Add(new ReferenciaDeEvento(Turno, turno));
            }

            if (sobre.Tipo is EventosDeCaja.PagoRegistrado or EventosDeCaja.PagoDevuelto)
            {
                claves.Add(new ReferenciaDeEvento(Pago, Id(c, "pagoId")));
                if (IdOpcional(c, "compensaAId") is { } compensa)
                {
                    claves.Add(new ReferenciaDeEvento(Pago, compensa));
                }
            }

            return claves;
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
            return ResultadoDeAplicacion.Error($"Tipo o versión que POS no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            if (c.TryGetProperty("filas", out var delEvento) && delEvento.ValueKind == JsonValueKind.Object && CopiaDeFilasDeCaja.Revisar(sobre, delEvento) is { } motivo)
            {
                return ResultadoDeAplicacion.Error(motivo);
            }

            return sobre.Tipo switch
            {
                EventosDeCaja.CajaRegistrada or EventosDeCaja.CajaActualizada => await CajaAsync(sobre, c, cancelacion),
                EventosDeCaja.TurnoAbierto => await AbiertoAsync(sobre, c, cancelacion),
                EventosDeCaja.TurnoCerrado => await CerradoAsync(sobre, c, cancelacion),
                EventosDeCaja.TurnoReabierto => await ReabiertoAsync(sobre, c, cancelacion),
                EventosDeCaja.MovimientoRegistrado => await MovimientoAsync(sobre, c, cancelacion),
                EventosDeCaja.ArqueoRegistrado => await ArqueoAsync(sobre, c, cancelacion),
                _ => await PagoAsync(sobre, c, cancelacion),
            };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
        catch (FilasDeOtraSucursalException)
        {
            return ResultadoDeAplicacion.Error($"Una fila de {sobre.Tipo} no es de la sucursal que envía el evento.");
        }
        catch (DbException ex) when (ex.SqlState == "23000")
        {
            // Una referencia que el central aún no tiene (un usuario): el evento espera. Una llave de negocio repetida (clave de caja, turno abierto) va a revisión (§9.1).
            return ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal)
                ? ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("pos.referencia", sobre.Id))
                : ResultadoDeAplicacion.Error($"{sobre.Tipo} repite una llave que ya existe.");
        }
    }

    private static Guid Id(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetGuid();

    /// <summary>Ausente o <c>null</c> es nulo: un campo opcional no sube la versión del evento.</summary>
    private static Guid? IdOpcional(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetGuid() : null;

    private static string? TextoOpcional(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;

    private static decimal? NumeroOpcional(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetDecimal() : null;

    private static decimal Numero(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetDecimal();

    private static string Texto(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetString() ?? throw new FormatException(propiedad);

    private static int Entero(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetInt32();

    private static DateTimeOffset Momento(JsonElement e, string propiedad) => Utiles.Truncar(e.GetProperty(propiedad).GetDateTimeOffset());

    private static DateTimeOffset? MomentoOpcional(JsonElement e, string propiedad) =>
        e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? Utiles.Truncar(v.GetDateTimeOffset()) : null;

    private static ResultadoDeAplicacion Ajena(string tipo, Guid id) => ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, id));

    private static ResultadoDeAplicacion Falta(string tipo, Guid id) => ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(tipo, id));

    private sealed record Dueno(Guid Empresa, Guid Sucursal, int Version)
    {
        public bool De(SobreDeEvento sobre) => Empresa == sobre.EmpresaId && Sucursal == sobre.SucursalId;
    }

    /// <summary>De quién es la fila y en qué versión va (1 si la tabla no la lleva); nulo si no está.</summary>
    private async Task<Dueno?> DuenoAsync(string tabla, Guid id, bool conVersion, bool bloquear, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT empresa_id, sucursal_id, {(conVersion ? "version" : "1")} FROM {tabla} WHERE id = @id" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new Dueno(l.GetGuid(0), l.GetGuid(1), Convert.ToInt32(l.GetValue(2), System.Globalization.CultureInfo.InvariantCulture)), ct, ("@id", id));
        return filas.Count == 0 ? null : filas[0];
    }

    /// <summary>El turno del que cuelga el evento: <c>null</c> si está y es de la sucursal del sobre; si no, el resultado que detiene el evento.</summary>
    private async Task<ResultadoDeAplicacion?> TurnoPropioAsync(SobreDeEvento sobre, Guid turnoId, CancellationToken ct) =>
        await DuenoAsync("pos_turno", turnoId, false, false, ct) switch
        {
            null => Falta(Turno, turnoId),
            var d when !d.De(sobre) => Ajena(Turno, turnoId),
            _ => null,
        };

    // ---- caja ----

    private async Task<ResultadoDeAplicacion> CajaAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "cajaId");
        var version = Entero(c, "version");
        var escrita = await DuenoAsync("pos_caja", id, true, true, ct);
        if (escrita is not null && !escrita.De(sobre))
        {
            return Ajena(Caja, id);
        }

        if (escrita is null)
        {
            // Solo el alta trae la caja desde su primera versión: un cambio sin la caja espera a la línea base (D1).
            if (sobre.Tipo != EventosDeCaja.CajaRegistrada)
            {
                return Falta(Caja, id);
            }

            if (CopiaDeFilasDeCaja.Trae(sobre, c, TablasDeCajaReplicadas.Caja, id, out var filas))
            {
                var fila = CopiaDeFilasDeCaja.Buscar(filas, TablasDeCajaReplicadas.Caja, id)!.Value;
                if (!CopiaDeFilasDeCaja.Coinciden(c, fila, ("version", "version"), ("clave", "clave"), ("nombre", "nombre"), ("dispositivoId", "pc_id"), ("activa", "activa")))
                {
                    return NoCoincide(sobre);
                }

                await CopiaDeFilasDeCaja.InsertarAsync(sql, sobre.EmpresaId, TablasDeCajaReplicadas.Caja, fila, ct);
                return ResultadoDeAplicacion.Aplicado;
            }

            _ = await sql.EjecutarAsync(
                "INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, pc_id, activa, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @s, @clave, @nombre, @pc, @activa, @en, @u, @dsp, @v)",
                ct,
                ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@clave", Texto(c, "clave")), ("@nombre", Texto(c, "nombre")), ("@pc", IdOpcional(c, "dispositivoId")),
                ("@activa", c.GetProperty("activa").GetBoolean()), ("@en", Momento(c, "creadoEn")), ("@u", sobre.UsuarioId), ("@dsp", sobre.DispositivoId), ("@v", version));
            return ResultadoDeAplicacion.Aplicado;
        }

        if (version > escrita.Version && CopiaDeFilasDeCaja.Trae(sobre, c, TablasDeCajaReplicadas.Caja, id, out var delCambio))
        {
            var fila = CopiaDeFilasDeCaja.Buscar(delCambio, TablasDeCajaReplicadas.Caja, id)!.Value;
            if (!CopiaDeFilasDeCaja.Coinciden(c, fila, ("version", "version"), ("clave", "clave"), ("nombre", "nombre"), ("dispositivoId", "pc_id"), ("activa", "activa")))
            {
                return NoCoincide(sobre);
            }

            var t = TablasDeCajaReplicadas.Caja;
            _ = await sql.EjecutarAsync(
                "UPDATE pos_caja SET clave = @clave, nombre = @nombre, pc_id = @pc, activa = @activa, actualizado_en = @aen, actualizado_por = @apor, version = @v WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                ct,
                ("@clave", TablasDeCajaReplicadas.Valor(t.Col("clave"), fila)), ("@nombre", TablasDeCajaReplicadas.Valor(t.Col("nombre"), fila)), ("@pc", TablasDeCajaReplicadas.Valor(t.Col("pc_id"), fila)),
                ("@activa", TablasDeCajaReplicadas.Valor(t.Col("activa"), fila)), ("@aen", TablasDeCajaReplicadas.Valor(t.Col("actualizado_en"), fila)),
                ("@apor", TablasDeCajaReplicadas.Valor(t.Col("actualizado_por"), fila)), ("@v", version), ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        }
        else if (version > escrita.Version)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE pos_caja SET clave = @clave, nombre = @nombre, pc_id = @pc, activa = @activa, actualizado_en = @en, actualizado_por = @u, version = @v WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                ct,
                ("@clave", Texto(c, "clave")), ("@nombre", Texto(c, "nombre")), ("@pc", IdOpcional(c, "dispositivoId")), ("@activa", c.GetProperty("activa").GetBoolean()),
                ("@en", Utiles.Truncar(sobre.Ocurrio)), ("@u", sobre.UsuarioId), ("@v", version), ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    // ---- turno ----

    private async Task<ResultadoDeAplicacion> AbiertoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "turnoId");
        if (await DuenoAsync("pos_turno", id, false, false, ct) is { } escrito)
        {
            // Abierto es la primera versión: lo guardado ya es ese o uno posterior.
            return escrito.De(sobre) ? ResultadoDeAplicacion.Aplicado : Ajena(Turno, id);
        }

        var cajaId = Id(c, "cajaId");
        switch (await DuenoAsync("pos_caja", cajaId, false, false, ct))
        {
            case null:
                return Falta(Caja, cajaId);
            case var caja when !caja.De(sobre):
                return Ajena(Caja, cajaId);
        }

        if (CopiaDeFilasDeCaja.Trae(sobre, c, TablasDeCajaReplicadas.Turno, id, out var filas))
        {
            var fila = CopiaDeFilasDeCaja.Buscar(filas, TablasDeCajaReplicadas.Turno, id)!.Value;
            if (!CopiaDeFilasDeCaja.Coinciden(c, fila, ("cajaId", "caja_id"), ("cajeroId", "usuario_id"), ("fondoInicial", "fondo_inicial"), ("reaperturas", "reaperturas"), ("version", "version")))
            {
                return NoCoincide(sobre);
            }

            await CopiaDeFilasDeCaja.InsertarAsync(sql, sobre.EmpresaId, TablasDeCajaReplicadas.Turno, fila, ct);
            return ResultadoDeAplicacion.Aplicado;
        }

        var abiertoEn = Momento(c, "abiertoEn");
        _ = await sql.EjecutarAsync(
            "INSERT INTO pos_turno (id, empresa_id, sucursal_id, caja_id, usuario_id, estado, abierto_en, fondo_inicial, reaperturas, creado_en, creado_por, dispositivo_id, version) "
            + "VALUES (@id, @e, @s, @c, @cajero, @estado, @en, @fondo, @reap, @en, @u, @dsp, @v)",
            ct,
            ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@c", cajaId), ("@cajero", Id(c, "cajeroId")), ("@estado", Texto(c, "estado")), ("@en", abiertoEn),
            ("@fondo", Numero(c, "fondoInicial")), ("@reap", Entero(c, "reaperturas")), ("@u", sobre.UsuarioId), ("@dsp", sobre.DispositivoId), ("@v", Entero(c, "version")));
        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>El turno bloqueado, para un cierre o una reapertura: <c>Falta</c> u <c>OtraEmpresa</c> si no se puede.</summary>
    private async Task<(Dueno? Turno, ResultadoDeAplicacion? Detiene)> TurnoBloqueadoAsync(SobreDeEvento sobre, Guid id, CancellationToken ct) =>
        await DuenoAsync("pos_turno", id, true, true, ct) switch
        {
            null => (null, Falta(Turno, id)),
            var d when !d.De(sobre) => (null, Ajena(Turno, id)),
            var d => (d, null),
        };

    private async Task<ResultadoDeAplicacion> CerradoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "turnoId");
        var (turno, detiene) = await TurnoBloqueadoAsync(sobre, id, ct);
        if (detiene is not null)
        {
            return detiene;
        }

        // El corte es un hecho que solo se agrega; si ya está (este evento repetido), no se toca: una reapertura posterior pudo anularlo.
        var corteId = Id(c, "corteId");
        var corte = c.GetProperty("corte");
        var conFilas = CopiaDeFilasDeCaja.Trae(sobre, c, TablasDeCajaReplicadas.Turno, id, out var filas);
        switch (await DuenoAsync("pos_corte", corteId, false, false, ct))
        {
            case null:
                if (conFilas)
                {
                    if (await CorteConFilasAsync(sobre, c, corte, corteId, filas, ct) is { } rechazo)
                    {
                        return rechazo;
                    }

                    break;
                }

                var creadoEn = Momento(corte, "creadoEn");
                _ = await sql.EjecutarAsync(
                    "INSERT INTO pos_corte (id, empresa_id, sucursal_id, turno_id, tipo, estado, diferencia_total, tolerancia, autorizacion_id, declaraciones, observaciones, motivo, creado_en, creado_por, "
                    + "dispositivo_id) VALUES (@id, @e, @s, @t, 'corte', @estado, @dt, @tol, @aut, @n, @obs, @mot, @en, @quien, @dsp)",
                    ct,
                    ("@id", corteId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@t", id), ("@estado", Texto(corte, "estado")), ("@dt", Numero(c, "diferenciaTotal")),
                    ("@tol", Numero(corte, "tolerancia")), ("@aut", IdOpcional(corte, "autorizacionId")), ("@n", Entero(corte, "declaraciones")), ("@obs", TextoOpcional(corte, "observaciones")),
                    ("@mot", TextoOpcional(corte, "motivo")), ("@en", creadoEn), ("@quien", IdOpcional(corte, "realizadoPorId") ?? sobre.UsuarioId), ("@dsp", sobre.DispositivoId));
                await RenglonesAsync(sobre, corteId, corte.GetProperty("formas"), true, ct);
                break;
            case var otro when !otro.De(sobre):
                return Ajena(Corte, corteId);
        }

        if (conFilas && await IntentosAsync(sobre, id, filas, ct) is { } detiene2)
        {
            return detiene2;
        }

        return await AvanzarTurnoAsync(sobre, c, id, turno!, conFilas ? filas : null, ct);
    }

    /// <summary>El corte con las filas del evento: el corte, sus renglones con los ids del origen (esperado y diferencia tal cual) y nada se recalcula. <c>null</c> si quedó escrito.</summary>
    private async Task<ResultadoDeAplicacion?> CorteConFilasAsync(SobreDeEvento sobre, JsonElement c, JsonElement corte, Guid corteId, JsonElement filas, CancellationToken ct)
    {
        if (CopiaDeFilasDeCaja.Buscar(filas, TablasDeCajaReplicadas.Corte, corteId) is not { } fila || Texto(fila, "tipo") != "corte"
            || !CopiaDeFilasDeCaja.Coinciden(c, fila, ("diferenciaTotal", "diferencia_total"), ("turnoId", "turno_id"))
            || !CopiaDeFilasDeCaja.Coinciden(corte, fila, ("tolerancia", "tolerancia"), ("estado", "estado"), ("declaraciones", "declaraciones"), ("autorizacionId", "autorizacion_id")))
        {
            return NoCoincide(sobre);
        }

        var renglones = CopiaDeFilasDeCaja.Lista(filas, TablasDeCajaReplicadas.CorteForma);
        var formas = corte.GetProperty("formas").EnumerateArray().ToList();
        if (renglones.Count != formas.Count || renglones.Any(r => Id(r, "corte_id") != corteId)
            || !formas.All(f => renglones.SingleOrDefault(r => Texto(r, "forma_pago_id") == Texto(f, "formaPagoId")) is { } r
                && CopiaDeFilasDeCaja.Coinciden(f, r, ("declarado", "declarado"), ("esperado", "esperado"), ("diferencia", "diferencia"))))
        {
            return NoCoincide(sobre);
        }

        await CopiaDeFilasDeCaja.InsertarAsync(sql, sobre.EmpresaId, TablasDeCajaReplicadas.Corte, fila, ct);
        foreach (var renglon in renglones)
        {
            await CopiaDeFilasDeCaja.InsertarAsync(sql, sobre.EmpresaId, TablasDeCajaReplicadas.CorteForma, renglon, ct);
        }

        return null;
    }

    /// <summary>Los intentos de declaración del turno que viajan con el cierre: los que ya están no se repiten; uno de otra empresa no se toca.</summary>
    private async Task<ResultadoDeAplicacion?> IntentosAsync(SobreDeEvento sobre, Guid turnoId, JsonElement filas, CancellationToken ct)
    {
        foreach (var intento in CopiaDeFilasDeCaja.Lista(filas, TablasDeCajaReplicadas.CorteIntento))
        {
            var id = Id(intento, "id");
            if (Id(intento, "turno_id") != turnoId)
            {
                return NoCoincide(sobre);
            }

            switch (await DuenoAsync("pos_corte_intento", id, false, false, ct))
            {
                case null:
                    await CopiaDeFilasDeCaja.InsertarAsync(sql, sobre.EmpresaId, TablasDeCajaReplicadas.CorteIntento, intento, ct);
                    break;
                case var otro when !otro.De(sobre):
                    return Ajena("pos.corte_intento", id);
            }
        }

        return null;
    }

    /// <summary>El corte a ciegas no lleva esperado ni diferencia: una columna con valor es un evento alterado.</summary>
    private static bool NoEsNulo(JsonElement fila, string columna) => fila.TryGetProperty(columna, out var v) && v.ValueKind != JsonValueKind.Null;

    private static ResultadoDeAplicacion NoCoincide(SobreDeEvento sobre) => ResultadoDeAplicacion.Error($"Las filas de {sobre.Tipo} no coinciden con su cuerpo.");

    /// <summary>El turno avanza solo si el evento trae una versión mayor (D2); con <c>filas</c> se copia la fila y su auditoría tal cual.</summary>
    private async Task<ResultadoDeAplicacion> AvanzarTurnoAsync(SobreDeEvento sobre, JsonElement c, Guid id, Dueno turno, JsonElement? filas, CancellationToken ct)
    {
        if (Entero(c, "version") <= turno.Version)
        {
            return ResultadoDeAplicacion.Aplicado;
        }

        if (filas is { } f)
        {
            var fila = CopiaDeFilasDeCaja.Buscar(f, TablasDeCajaReplicadas.Turno, id)!.Value;
            if (!CopiaDeFilasDeCaja.Coinciden(c, fila, ("version", "version"), ("estado", "estado"), ("reaperturas", "reaperturas"), ("turnoId", "id")))
            {
                return NoCoincide(sobre);
            }

            var t = TablasDeCajaReplicadas.Turno;
            _ = await sql.EjecutarAsync(
                "UPDATE pos_turno SET estado = @estado, cerrado_en = @cerrado, reaperturas = @reap, actualizado_en = @aen, actualizado_por = @apor, version = @v WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                ct,
                ("@estado", TablasDeCajaReplicadas.Valor(t.Col("estado"), fila)), ("@cerrado", TablasDeCajaReplicadas.Valor(t.Col("cerrado_en"), fila)),
                ("@reap", TablasDeCajaReplicadas.Valor(t.Col("reaperturas"), fila)), ("@aen", TablasDeCajaReplicadas.Valor(t.Col("actualizado_en"), fila)),
                ("@apor", TablasDeCajaReplicadas.Valor(t.Col("actualizado_por"), fila)), ("@v", TablasDeCajaReplicadas.Valor(t.Col("version"), fila)), ("@id", id), ("@e", sobre.EmpresaId),
                ("@s", sobre.SucursalId));
            return ResultadoDeAplicacion.Aplicado;
        }

        _ = await sql.EjecutarAsync(
            "UPDATE pos_turno SET estado = @estado, cerrado_en = @cerrado, reaperturas = @reap, actualizado_en = @en, actualizado_por = @u, version = @v WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct,
            ("@estado", Texto(c, "estado")), ("@cerrado", MomentoOpcional(c, "cerradoEn")), ("@reap", Entero(c, "reaperturas")), ("@en", Utiles.Truncar(sobre.Ocurrio)),
            ("@u", sobre.UsuarioId), ("@v", Entero(c, "version")), ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task<ResultadoDeAplicacion> ReabiertoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "turnoId");
        var (turno, detiene) = await TurnoBloqueadoAsync(sobre, id, ct);
        if (detiene is not null)
        {
            return detiene;
        }

        // El corte anulado: debe estar (lo trajo el cierre); se anula una sola vez, con quién, cuándo y por qué.
        var anulado = c.GetProperty("corteAnulado");
        var conFilas = CopiaDeFilasDeCaja.Trae(sobre, c, TablasDeCajaReplicadas.Turno, id, out var filas);
        if (IdOpcional(anulado, "corteId") is { } corteId)
        {
            switch (await DuenoAsync("pos_corte", corteId, true, true, ct))
            {
                case null:
                    return Falta(Corte, corteId);
                case var otro when !otro.De(sobre):
                    return Ajena(Corte, corteId);
            }

            if (conFilas && CopiaDeFilasDeCaja.Buscar(filas, TablasDeCajaReplicadas.Corte, corteId) is { } filaDelCorte)
            {
                // Con filas: el corte anulado tal como quedó en el origen (quién, cuándo, por qué y su versión); solo si trae una versión mayor.
                var t = TablasDeCajaReplicadas.Corte;
                if (Texto(filaDelCorte, "estado") != "anulado" || !CopiaDeFilasDeCaja.Coinciden(anulado, filaDelCorte, ("anuladoPor", "anulado_por"), ("anuladoMotivo", "anulado_motivo")))
                {
                    return NoCoincide(sobre);
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE pos_corte SET estado = @estado, anulado_por = @por, anulado_en = @aen, anulado_motivo = @m, actualizado_en = @uen, actualizado_por = @upor, version = @v "
                    + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND version < @v",
                    ct,
                    ("@estado", TablasDeCajaReplicadas.Valor(t.Col("estado"), filaDelCorte)), ("@por", TablasDeCajaReplicadas.Valor(t.Col("anulado_por"), filaDelCorte)),
                    ("@aen", TablasDeCajaReplicadas.Valor(t.Col("anulado_en"), filaDelCorte)), ("@m", TablasDeCajaReplicadas.Valor(t.Col("anulado_motivo"), filaDelCorte)),
                    ("@uen", TablasDeCajaReplicadas.Valor(t.Col("actualizado_en"), filaDelCorte)), ("@upor", TablasDeCajaReplicadas.Valor(t.Col("actualizado_por"), filaDelCorte)),
                    ("@v", TablasDeCajaReplicadas.Valor(t.Col("version"), filaDelCorte)), ("@id", corteId), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
            }
            else
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE pos_corte SET estado = 'anulado', anulado_por = @por, anulado_en = @en, anulado_motivo = @m, actualizado_en = @en, actualizado_por = @por, version = version + 1 "
                    + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND estado = 'vigente'",
                    ct,
                    ("@por", IdOpcional(anulado, "anuladoPor") ?? sobre.UsuarioId), ("@en", Momento(anulado, "anuladoEn")), ("@m", TextoOpcional(anulado, "anuladoMotivo")), ("@id", corteId),
                    ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
            }
        }

        return await AvanzarTurnoAsync(sobre, c, id, turno!, conFilas ? filas : null, ct);
    }

    private async Task RenglonesAsync(SobreDeEvento sobre, Guid corteId, JsonElement formas, bool conEsperado, CancellationToken ct)
    {
        foreach (var f in formas.EnumerateArray())
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO pos_corte_forma (id, empresa_id, sucursal_id, corte_id, forma_pago_id, declarado, esperado, diferencia) VALUES (@id, @e, @s, @c, @f, @d, @esp, @dif)",
                ct,
                ("@id", identificadores.Nuevo()), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@c", corteId), ("@f", Texto(f, "formaPagoId")), ("@d", Numero(f, "declarado")),
                ("@esp", conEsperado ? NumeroOpcional(f, "esperado") : null), ("@dif", conEsperado ? NumeroOpcional(f, "diferencia") : null));
        }
    }

    // ---- lo que cuelga del turno ----

    private async Task<ResultadoDeAplicacion> MovimientoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "movimientoId");
        var turnoId = Id(c, "turnoId");
        if (await DuenoAsync("pos_movimiento_caja", id, false, false, ct) is { } escrito)
        {
            return escrito.De(sobre) ? ResultadoDeAplicacion.Aplicado : Ajena("pos.movimiento", id);
        }

        if (await TurnoPropioAsync(sobre, turnoId, ct) is { } detiene)
        {
            return detiene;
        }

        if (CopiaDeFilasDeCaja.Trae(sobre, c, TablasDeCajaReplicadas.Movimiento, id, out var filas))
        {
            var fila = CopiaDeFilasDeCaja.Buscar(filas, TablasDeCajaReplicadas.Movimiento, id)!.Value;
            if (!CopiaDeFilasDeCaja.Coinciden(c, fila, ("turnoId", "turno_id"), ("tipo", "tipo"), ("importe", "importe"), ("motivoId", "motivo_id")))
            {
                return NoCoincide(sobre);
            }

            await CopiaDeFilasDeCaja.InsertarAsync(sql, sobre.EmpresaId, TablasDeCajaReplicadas.Movimiento, fila, ct);
            return ResultadoDeAplicacion.Aplicado;
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO pos_movimiento_caja (id, empresa_id, sucursal_id, turno_id, tipo, importe, motivo_id, observaciones, creado_en, creado_por, dispositivo_id) "
            + "VALUES (@id, @e, @s, @t, @tipo, @imp, @m, @obs, @en, @u, @dsp)",
            ct,
            ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@t", turnoId), ("@tipo", Texto(c, "tipo")), ("@imp", Numero(c, "importe")), ("@m", Id(c, "motivoId")),
            ("@obs", TextoOpcional(c, "observaciones")), ("@en", Momento(c, "creadoEn")), ("@u", sobre.UsuarioId), ("@dsp", sobre.DispositivoId));
        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task<ResultadoDeAplicacion> ArqueoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "arqueoId");
        var turnoId = Id(c, "turnoId");
        if (await DuenoAsync("pos_corte", id, false, false, ct) is { } escrito)
        {
            return escrito.De(sobre) ? ResultadoDeAplicacion.Aplicado : Ajena(Corte, id);
        }

        if (await TurnoPropioAsync(sobre, turnoId, ct) is { } detiene)
        {
            return detiene;
        }

        if (CopiaDeFilasDeCaja.Trae(sobre, c, TablasDeCajaReplicadas.Corte, id, out var filas))
        {
            var fila = CopiaDeFilasDeCaja.Buscar(filas, TablasDeCajaReplicadas.Corte, id)!.Value;
            var renglones = CopiaDeFilasDeCaja.Lista(filas, TablasDeCajaReplicadas.CorteForma);
            var formas = c.GetProperty("formas").EnumerateArray().ToList();
            if (Texto(fila, "tipo") != "arqueo" || !CopiaDeFilasDeCaja.Coinciden(c, fila, ("turnoId", "turno_id"), ("declaraciones", "declaraciones"), ("estado", "estado"))
                || NoEsNulo(fila, "diferencia_total")
                || renglones.Count != formas.Count || renglones.Any(r => Id(r, "corte_id") != id || NoEsNulo(r, "esperado") || NoEsNulo(r, "diferencia"))
                || !formas.All(f => renglones.SingleOrDefault(r => Texto(r, "forma_pago_id") == Texto(f, "formaPagoId")) is { } r && CopiaDeFilasDeCaja.Coinciden(f, r, ("declarado", "declarado"))))
            {
                return NoCoincide(sobre);
            }

            await CopiaDeFilasDeCaja.InsertarAsync(sql, sobre.EmpresaId, TablasDeCajaReplicadas.Corte, fila, ct);
            foreach (var renglon in renglones)
            {
                await CopiaDeFilasDeCaja.InsertarAsync(sql, sobre.EmpresaId, TablasDeCajaReplicadas.CorteForma, renglon, ct);
            }

            return ResultadoDeAplicacion.Aplicado;
        }

        // Corte a ciegas: el arqueo no lleva esperado ni diferencia, tampoco en el central.
        _ = await sql.EjecutarAsync(
            "INSERT INTO pos_corte (id, empresa_id, sucursal_id, turno_id, tipo, estado, declaraciones, observaciones, creado_en, creado_por, dispositivo_id) "
            + "VALUES (@id, @e, @s, @t, 'arqueo', @estado, @n, @obs, @en, @u, @dsp)",
            ct,
            ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@t", turnoId), ("@estado", Texto(c, "estado")), ("@n", Entero(c, "declaraciones")),
            ("@obs", TextoOpcional(c, "observaciones")), ("@en", Momento(c, "creadoEn")), ("@u", sobre.UsuarioId), ("@dsp", sobre.DispositivoId));
        await RenglonesAsync(sobre, id, c.GetProperty("formas"), false, ct);
        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary><c>pos.pago.registrado</c> (importe positivo, sin compensar) y <c>pos.pago.devuelto</c> (negativo, compensa a un pago que ya está). El pago original no cambia.</summary>
    private async Task<ResultadoDeAplicacion> PagoAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        var id = Id(c, "pagoId");
        var turnoId = Id(c, "turnoId");
        var importe = Numero(c, "importe");
        var compensa = IdOpcional(c, "compensaAId");
        var devuelto = sobre.Tipo == EventosDeCaja.PagoDevuelto;
        if (devuelto ? importe >= 0m || compensa is null : importe <= 0m || compensa is not null)
        {
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} con importe o pago compensado que no corresponde.");
        }

        if (await DuenoAsync("pos_pago", id, false, false, ct) is { } escrito)
        {
            return escrito.De(sobre) ? ResultadoDeAplicacion.Aplicado : Ajena(Pago, id);
        }

        if (await TurnoPropioAsync(sobre, turnoId, ct) is { } detiene)
        {
            return detiene;
        }

        if (compensa is { } original)
        {
            switch (await DuenoAsync("pos_pago", original, false, false, ct))
            {
                case null:
                    return Falta(Pago, original);
                case var otro when !otro.De(sobre):
                    return Ajena(Pago, original);
            }
        }

        if (CopiaDeFilasDeCaja.Trae(sobre, c, TablasDeCajaReplicadas.Pago, id, out var filas))
        {
            // El importe y el cambio son los de la fila del origen: aquí solo se comparan con el cuerpo, nunca se recalculan.
            var fila = CopiaDeFilasDeCaja.Buscar(filas, TablasDeCajaReplicadas.Pago, id)!.Value;
            if (!CopiaDeFilasDeCaja.Coinciden(
                c, fila, ("turnoId", "turno_id"), ("formaPagoId", "forma_pago_id"), ("importe", "importe"), ("cambio", "cambio"), ("documentoTipo", "pagado_tipo"), ("documentoId", "pagado_id"),
                ("compensaAId", "compensa_a_id"), ("estado", "estado")))
            {
                return NoCoincide(sobre);
            }

            await CopiaDeFilasDeCaja.InsertarAsync(sql, sobre.EmpresaId, TablasDeCajaReplicadas.Pago, fila, ct);
            return ResultadoDeAplicacion.Aplicado;
        }

        _ = await sql.EjecutarAsync(
            "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, referencia, estado, pagado_tipo, pagado_id, compensa_a_id, creado_en, creado_por, dispositivo_id) "
            + "VALUES (@id, @e, @s, @t, @f, @imp, @cam, @ref, @estado, @pt, @pi, @c, @en, @u, @dsp)",
            ct,
            ("@id", id), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId), ("@t", turnoId), ("@f", Texto(c, "formaPagoId")), ("@imp", importe), ("@cam", Numero(c, "cambio")),
            ("@ref", TextoOpcional(c, "referencia")), ("@estado", Texto(c, "estado")), ("@pt", Texto(c, "documentoTipo")), ("@pi", Id(c, "documentoId")), ("@c", compensa),
            ("@en", Momento(c, "creadoEn")), ("@u", sobre.UsuarioId), ("@dsp", sobre.DispositivoId));
        return ResultadoDeAplicacion.Aplicado;
    }
}
