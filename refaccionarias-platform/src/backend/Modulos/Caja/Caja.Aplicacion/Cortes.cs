using System.Globalization;
using Plataforma.Caja.Contratos;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

public sealed record DeclaradoPeticion(string? FormaPagoId, decimal? Importe);

public sealed record PeticionDeArqueo(Guid? ArqueoId, IReadOnlyList<DeclaradoPeticion>? Declarado);

public sealed record PeticionDeCorte(Guid? CorteId, IReadOnlyList<DeclaradoPeticion>? Declarado, string? Observaciones, Guid? AutorizacionId, int? Version, string? Motivo = null);

public sealed record PeticionDeReapertura(string? Motivo, int? Version);

/// <summary>
/// Arqueo, corte y reapertura (SPEC-POS-001 §5.1, BR-POS-003 y BR-POS-004). <b>El corte es a ciegas (FR-POS-007):</b> el cajero declara sin saber cuánto debería haber; el
/// esperado y la diferencia solo salen para quien tiene <c>pos.corte.autorizar_diferencia</c> y, ya cerrado el turno, para todos. El corte bloquea el turno con
/// <c>FOR UPDATE</c>: un movimiento o un cobro en vuelo (que lo toman antes) termina antes o encuentra el turno cerrado, y nunca queda fuera del corte (criterio 4).
/// </summary>
public sealed class AdministrarCortes(
    IConexionOperacion operacion, ComandosSql sql, FabricaDeOperaciones fabrica, AccesoATurnos acceso, IPermisos permisos, IParametros parametros, IAutorizaciones autorizaciones,
    IUsuarios usuarios, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj)
{
    public const string ParametroDeTolerancia = "pos.tolerancia_diferencia";

    private const int MaximoDeFormas = 50;

    // ---- validación y lectura compartidas ----

    private static Dictionary<string, decimal>? Declarado(IReadOnlyList<DeclaradoPeticion>? lista, List<DetalleError> errores)
    {
        if (lista is null)
        {
            errores.Add(new DetalleError("declarado", "Es obligatorio."));
            return null;
        }

        if (lista.Count > MaximoDeFormas)
        {
            errores.Add(new DetalleError("declarado", $"Máximo {MaximoDeFormas} formas de pago."));
            return null;
        }

        var resultado = new Dictionary<string, decimal>(StringComparer.Ordinal);
        for (var i = 0; i < lista.Count; i++)
        {
            var forma = lista[i].FormaPagoId?.Trim();
            if (string.IsNullOrEmpty(forma) || forma.Length > Validacion.MaximoClaveDeForma)
            {
                errores.Add(new DetalleError($"declarado[{i}].formaPagoId", "Es la clave de la forma de pago, de 1 a 20 caracteres."));
                continue;
            }

            if (resultado.ContainsKey(forma))
            {
                errores.Add(new DetalleError($"declarado[{i}].formaPagoId", "Esa forma de pago ya está declarada."));
                continue;
            }

            if (Validacion.Importe($"declarado[{i}].importe", lista[i].Importe, true, errores) is { } importe)
            {
                resultado[forma] = importe;
            }
        }

        return resultado;
    }

    private static IReadOnlyList<ImporteDeFormaDto> Importes(IEnumerable<RenglonDeCorte> r, Func<RenglonDeCorte, decimal> valor) =>
        [.. r.Select(x => new ImporteDeFormaDto(x.FormaPagoId, valor(x)))];

    private static IReadOnlyList<DiferenciaDeFormaDto> Diferencias(IEnumerable<RenglonDeCorte> r) => [.. r.Select(x => new DiferenciaDeFormaDto(x.FormaPagoId, x.Diferencia))];

    /// <summary>
    /// El documento de la autorización de un corte (como VEN con sus líneas): sale de la huella del turno y de la diferencia con su signo en cada forma fuera de tolerancia.
    /// Un faltante autorizado no sirve para un sobrante del mismo valor ni para otra forma, y lo de un turno no sirve en otro.
    /// </summary>
    internal static Guid HuellaDeLaDiferencia(Guid turnoId, IEnumerable<RenglonDeCorte> renglones, decimal tolerancia)
    {
        var texto = new System.Text.StringBuilder();
        _ = texto.Append(CultureInfo.InvariantCulture, $"pos.corte|{turnoId}");
        foreach (var r in renglones.Where(r => Math.Abs(r.Diferencia) > tolerancia).OrderBy(r => r.FormaPagoId, StringComparer.Ordinal))
        {
            _ = texto.Append(CultureInfo.InvariantCulture, $"\n{r.FormaPagoId}|{r.Diferencia.ToString("0.######", CultureInfo.InvariantCulture)}");
        }

        return new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(texto.ToString()))[..16]);
    }

    private async Task<decimal?> ToleranciaAsync(CancellationToken ct)
    {
        var p = await parametros.ObtenerAsync(ParametroDeTolerancia, ct);
        return p.EsCorrecto && decimal.TryParse(p.Valor.Valor, NumberStyles.Number, CultureInfo.InvariantCulture, out var t) && t >= 0 ? t : null;
    }

    private async Task<IReadOnlyList<RenglonDeCorte>> RenglonesAsync(SesionActual sesion, TurnoFila turno, IReadOnlyDictionary<string, decimal> declarado, CancellationToken ct) =>
        CalculoDelCorte.Renglones(await acceso.EsperadoAsync(sesion, turno, ct), declarado);

    private async Task InsertarRenglonesAsync(SesionActual sesion, Guid corteId, IEnumerable<RenglonDeCorte> renglones, bool conEsperado, CancellationToken ct)
    {
        foreach (var r in renglones)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO pos_corte_forma (id, empresa_id, sucursal_id, corte_id, forma_pago_id, declarado, esperado, diferencia) VALUES (@id, @e, @s, @c, @f, @d, @esp, @dif)", ct,
                ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", corteId), ("@f", r.FormaPagoId), ("@d", r.Declarado),
                ("@esp", conEsperado ? r.Esperado : null), ("@dif", conEsperado ? r.Diferencia : null));
        }
    }

    private sealed record CorteFila(Guid Id, string Tipo, string Estado, Guid TurnoId, decimal? DiferenciaTotal, decimal? Tolerancia, Guid? AutorizacionId, int Declaraciones, Guid? CreadoPor, DateTimeOffset CreadoEn, string? Motivo);

    private const string SeleccionDeCorte = "SELECT id, tipo, estado, turno_id, diferencia_total, tolerancia, autorizacion_id, declaraciones, creado_por, creado_en, motivo FROM pos_corte ";

    private static CorteFila MapaDeCorte(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetGuid(3), Lectura.DecimalONulo(l, 4), Lectura.DecimalONulo(l, 5), Lectura.GuidONulo(l, 6), l.GetInt32(7), Lectura.GuidONulo(l, 8), ComandosSql.Fecha(l, 9), Lectura.TextoONulo(l, 10));

    private Task<CorteFila?> CorteAsync(SesionActual sesion, Guid id, CancellationToken ct) =>
        sql.PrimeroAsync(SeleccionDeCorte + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", MapaDeCorte, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    private async Task<IReadOnlyList<RenglonDeCorte>> RenglonesGuardadosAsync(SesionActual sesion, Guid corteId, CancellationToken ct) =>
        await sql.ListarAsync(
            "SELECT forma_pago_id, declarado, esperado, diferencia FROM pos_corte_forma WHERE corte_id = @c AND empresa_id = @e AND sucursal_id = @s ORDER BY forma_pago_id",
            l => new RenglonDeCorte(l.GetString(0), l.GetDecimal(1), Lectura.DecimalONulo(l, 2) ?? 0m, Lectura.DecimalONulo(l, 3) ?? 0m), ct, ("@c", corteId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    private async Task<CorteDto> ComoCorteAsync(SesionActual sesion, CorteFila c, CancellationToken ct)
    {
        var r = await RenglonesGuardadosAsync(sesion, c.Id, ct);
        var personas = await usuarios.ObtenerAsync(new[] { c.CreadoPor }.OfType<Guid>(), ct);
        return new CorteDto(
            c.Id, c.Tipo, c.Estado, Importes(r, x => x.Declarado), Importes(r, x => x.Esperado), Diferencias(r), c.DiferenciaTotal ?? 0m, c.Tolerancia ?? 0m, c.AutorizacionId,
            Lectura.Persona(personas, c.CreadoPor), c.CreadoEn, c.Declaraciones, c.Motivo);
    }

    // ---- arqueo ----

    public Task<Resultado<ArqueoDto>> ArqueoAsync(SesionActual sesion, Guid turnoId, PeticionDeArqueo datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var id = Validacion.Identificador("arqueoId", datos.ArqueoId, errores);
                var declarado = Declarado(datos.Declarado, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ArqueoDto>(ErroresCaja.DatosInvalidos(errores));
                }

                if (await CorteAsync(sesion, id!.Value, ct) is { } repetido)
                {
                    return Resultado.Fallo<ArqueoDto>(new ErrorRegla(ErroresCaja.CodigoArqueoYaRegistrado, "Ese arqueo ya se registró.")
                    {
                        Datos = new Dictionary<string, object?> { ["arqueoId"] = repetido.Id },
                    });
                }

                // FOR SHARE: un arqueo no cambia el turno, pero un corte en vuelo (FOR UPDATE) lo deja terminar antes.
                var turno = await acceso.LeerAsync(sesion, turnoId, "FOR SHARE", ct);
                if (turno is null)
                {
                    return Resultado.Fallo<ArqueoDto>(ErroresCaja.NoExiste());
                }

                if (turno.Estado != "abierto" || turno.UsuarioId != sesion.UsuarioId)
                {
                    return Resultado.Fallo<ArqueoDto>(ErroresCaja.SinTurnoAbierto());
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var numero = (int)await sql.ContarAsync("SELECT COUNT(*) FROM pos_corte WHERE turno_id = @t AND tipo = 'arqueo' AND empresa_id = @e AND sucursal_id = @s", ct, ("@t", turnoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) + 1;
                _ = await sql.EjecutarAsync(
                    "INSERT INTO pos_corte (id, empresa_id, sucursal_id, turno_id, tipo, estado, declaraciones, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @t, 'arqueo', 'vigente', @n, " + Utiles.ValoresDeCreacion + ")",
                    ct, Utiles.Origen(actor, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", turnoId), ("@n", numero)));
                var guardado = CalculoDelCorte.Renglones(new Dictionary<string, decimal>(), declarado!);
                await InsertarRenglonesAsync(sesion, id!.Value, guardado, false, ct);

                // Cada arqueo queda en bitácora, porque de otro modo servirían para adivinar el esperado; la bitácora y el evento no llevan el esperado ni la diferencia.
                var formas = guardado.Select(r => new { formaPagoId = r.FormaPagoId, declarado = r.Declarado }).ToList();
                await registro.BitacoraAsync("pos_corte", id.Value, "arqueo", null, new Dictionary<string, object?> { ["turnoId"] = turnoId, ["declaraciones"] = numero, ["formas"] = formas }, ct);
                await registro.EventoAsync(
                    actor, EventosDeCaja.ArqueoRegistrado,
                    new { arqueoId = id, turnoId, cajaId = turno.CajaId, cajeroId = turno.UsuarioId, estado = "vigente", declaraciones = numero, formas, observaciones = (string?)null, creadoEn = ahora }, ct);

                IReadOnlyList<ImporteDeFormaDto> dec = Importes(guardado, r => r.Declarado);
                if (!await acceso.VeTodosAsync(ct))
                {
                    return Resultado.Correcto(new ArqueoDto(id.Value, "arqueo", ahora, dec, null, null));
                }

                var renglones = await RenglonesAsync(sesion, turno, declarado!, ct);
                return Resultado.Correcto(new ArqueoDto(id.Value, "arqueo", ahora, Importes(renglones, r => r.Declarado), Importes(renglones, r => r.Esperado), Diferencias(renglones)));
            },
            cancelacion);
    }

    // ---- corte ----

    public Task<Resultado<RespuestaDeCorteDto>> CortarAsync(SesionActual sesion, Guid turnoId, PeticionDeCorte datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(ct => CortarEnOperacionAsync(sesion, turnoId, datos, ct), cancelacion);
    }

    /// <summary>
    /// La declaración del corte, sin nada del esperado: sale del turno y de lo declarado por forma de pago (DEC-157). Dos declaraciones iguales tienen la misma huella aunque cambie
    /// el <c>corteId</c> o la clave de idempotencia.
    /// </summary>
    internal static Guid HuellaDeLaDeclaracion(Guid turnoId, IEnumerable<RenglonDeCorte> renglones)
    {
        var texto = new System.Text.StringBuilder();
        _ = texto.Append(CultureInfo.InvariantCulture, $"pos.corte.declaracion|{turnoId}");
        foreach (var r in renglones.OrderBy(r => r.FormaPagoId, StringComparer.Ordinal))
        {
            _ = texto.Append(CultureInfo.InvariantCulture, $"\n{r.FormaPagoId}|{r.Declarado.ToString("0.######", CultureInfo.InvariantCulture)}");
        }

        return new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(texto.ToString()))[..16]);
    }

    private sealed record IntentoFila(decimal Valor, Guid? Huella, DateTimeOffset CreadoEn);

    /// <summary>
    /// Los intentos del turno se leen y se escriben en una conexión aparte, con su propia transacción: el 428 deshace la del corte, y la lectura de esta no vería los intentos que
    /// otra confirmó después de abrir su instantánea. El turno está bloqueado <c>FOR UPDATE</c> durante todo el corte, así que dos declaraciones simultáneas se ordenan: la segunda ve
    /// el intento de la primera. La tabla no tiene llaves foráneas, por eso la conexión aparte no espera al bloqueo del turno.
    /// </summary>
    private async Task<IReadOnlyList<IntentoFila>> IntentosAsync(SesionActual sesion, Guid turnoId, CancellationToken cancelacion)
    {
        await using var conexion = fabrica.Nueva();
        var propio = new ComandosSql(conexion);
        var leidos = await conexion.EjecutarAsync(
            async ct => Resultado.Correcto(await propio.ListarAsync(
                "SELECT valor_solicitado, huella_declaracion, creado_en FROM pos_corte_intento WHERE turno_id = @t AND empresa_id = @e AND sucursal_id = @s",
                l => new IntentoFila(l.GetDecimal(0), Lectura.GuidONulo(l, 1), ComandosSql.Fecha(l, 2)), ct, ("@t", turnoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))),
            cancelacion);
        return leidos.Valor;
    }

    private async Task RastrearDeclaracionAsync(SesionActual sesion, Guid turnoId, decimal valor, Guid huella, CancellationToken cancelacion)
    {
        await using var conexion = fabrica.Nueva();
        var propio = new ComandosSql(conexion);
        _ = await conexion.EjecutarAsync<Resultado>(
            async ct =>
            {
                _ = await propio.EjecutarAsync(
                    "INSERT INTO pos_corte_intento (id, empresa_id, sucursal_id, turno_id, valor_solicitado, huella_declaracion, creado_en, creado_por) VALUES (@id, @e, @s, @t, @v, @h, @ahora, @u)", ct,
                    ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", turnoId), ("@v", valor), ("@h", huella), ("@ahora", Utiles.Truncar(reloj.Ahora)), ("@u", sesion.UsuarioId));
                return Resultado.Correcto();
            },
            cancelacion);
    }

    private async Task<Resultado<RespuestaDeCorteDto>> CortarEnOperacionAsync(SesionActual sesion, Guid turnoId, PeticionDeCorte datos, CancellationToken ct)
    {
        var errores = new List<DetalleError>();
        var corteId = Validacion.Identificador("corteId", datos.CorteId, errores);
        var declarado = Declarado(datos.Declarado, errores);
        var observaciones = Validacion.Texto("observaciones", datos.Observaciones, 2000, false, errores);
        var motivo = Validacion.Texto("motivo", datos.Motivo, 300, false, errores);
        if (datos.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<RespuestaDeCorteDto>(ErroresCaja.DatosInvalidos(errores));
        }

        if (await CorteAsync(sesion, corteId!.Value, ct) is { } repetido)
        {
            // Solo quien hizo ese corte, en ese turno, lo recibe de vuelta (lleva el esperado); para los demás no existe.
            if (repetido.TurnoId != turnoId || repetido.CreadoPor != sesion.UsuarioId)
            {
                return Resultado.Fallo<RespuestaDeCorteDto>(ErroresCaja.NoExiste());
            }

            return Resultado.Fallo<RespuestaDeCorteDto>(new ErrorRegla(ErroresCaja.CodigoCorteYaRegistrado, "Ese corte ya se registró.")
            {
                Datos = new Dictionary<string, object?> { ["corte"] = await ComoCorteAsync(sesion, repetido, ct) },
            });
        }

        var turno = await acceso.LeerAsync(sesion, turnoId, "FOR UPDATE", ct);
        if (turno is null)
        {
            return Resultado.Fallo<RespuestaDeCorteDto>(ErroresCaja.NoExiste());
        }

        // El cajero opera solo su turno (§9): el de otra persona no existe para él, salvo para quien corta con alcance de sucursal (DEC-149), que da su motivo.
        var ajeno = turno.UsuarioId != sesion.UsuarioId;
        if (ajeno && !await acceso.PuedeCortarAjenosAsync(ct))
        {
            return Resultado.Fallo<RespuestaDeCorteDto>(ErroresCaja.NoExiste());
        }

        if (ajeno && motivo is null)
        {
            return Resultado.Fallo<RespuestaDeCorteDto>(ErroresCaja.CorteAjenoMotivoRequerido());
        }

        if (turno.Version != datos.Version)
        {
            return Resultado.Fallo<RespuestaDeCorteDto>(ErroresCaja.VersionObsoleta());
        }

        if (turno.Estado != "abierto")
        {
            return Resultado.Fallo<RespuestaDeCorteDto>(ErroresCaja.TurnoTransicionInvalida("cerrado"));
        }

        var renglones = await RenglonesAsync(sesion, turno, declarado!, ct);
        var tolerancia = await ToleranciaAsync(ct);
        var fuera = CalculoDelCorte.FueraDeTolerancia(renglones, tolerancia);

        // Fuera de tolerancia pide autorización (BR-POS-003, BR-CORE-004). Con la tolerancia sin definir vale 0: toda diferencia la pide (criterio 5).
        // DEC-157: tras una declaración con diferencia, otra distinta en el turno también la pide aunque cuadre, salvo a quien ya puede autorizar; si no, se podría tantear
        // hasta que el sistema aceptara una y deducir el esperado. La misma declaración ya autorizada no cambia. La regla es del turno, no del corteId ni de la clave de idempotencia.
        var concedido = (await permisos.DeLaSesionAsync(ct)).De(PermisosDeCaja.CorteAutorizarDiferencia);
        var huellaDeclarada = HuellaDeLaDeclaracion(turnoId, renglones);
        // Solo cuentan los intentos desde la última apertura o reapertura: el corte anulado por la reapertura marca dónde empezó la cuenta (y la regla de DEC-157: reabrir es un acto de quien tiene permiso, con motivo).
        var desde = (await sql.ListarAsync(
            "SELECT MAX(anulado_en) FROM pos_corte WHERE turno_id = @t AND tipo = 'corte' AND estado = 'anulado' AND empresa_id = @e AND sucursal_id = @s", l => (DateTimeOffset?)Lectura.FechaONula(l, 0), ct,
            ("@t", turnoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).SingleOrDefault();
        var intentos = await IntentosAsync(sesion, turnoId, ct);
        var tanteo = fuera == 0 && concedido is null && intentos.Any(i => i.Valor > 0 && i.Huella != huellaDeclarada && (desde is null || i.CreadoEn > desde));
        Guid? autorizacionId = null;
        if (fuera > 0 || tanteo)
        {
            if (concedido is null || (concedido.Limite is { } limite && limite < fuera))
            {
                // Para quien resuelve: caja, cajero, formas de pago con diferencia e importe. Quien corta sin poder autorizar no lee nada de eso (corte a ciegas, DEC-153): va reservada,
                // y la del tanteo (sin diferencia) es idéntica por fuera: mismo permiso, mismo documento, misma forma de 428.
                var nombreDeCaja = await sql.EscalarAsync("SELECT nombre FROM pos_caja WHERE id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", turno.CajaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) as string ?? string.Empty;
                var cajero = (await usuarios.ObtenerAsync([turno.UsuarioId], ct)).GetValueOrDefault(turno.UsuarioId)?.Nombre ?? string.Empty;
                var formasConDiferencia = string.Join(", ", renglones.Where(r => Math.Abs(r.Diferencia) > (tolerancia ?? 0m)).Select(r => r.FormaPagoId));
                var huellaPedida = fuera > 0 ? HuellaDeLaDiferencia(turnoId, renglones, tolerancia ?? 0m) : huellaDeclarada;
                try
                {
                    var autorizada = await autorizaciones.ExigirAsync(
                        new PeticionDeAutorizacion(
                            PermisosDeCaja.CorteAutorizarDiferencia, "pos.turno", huellaPedida, fuera, UnidadDeValor.Importe, tolerancia ?? 0m, true, datos.AutorizacionId, observaciones,
                            "Diferencia en el corte de caja",
                            [new DetalleDeAutorizacion("Caja", nombreDeCaja), new DetalleDeAutorizacion("Cajero", cajero), new DetalleDeAutorizacion("Formas de pago con diferencia", formasConDiferencia)],
                            ReservadoParaQuienAutoriza: concedido is null), ct);
                    if (!autorizada.EsCorrecto)
                    {
                        return Resultado.Fallo<RespuestaDeCorteDto>(autorizada.Error!);
                    }

                    autorizacionId = autorizada.Valor;
                }
                catch (RequiereAutorizacionException ex)
                {
                    // El 428 deshace esta transacción: el rastro de cada declaración se escribe antes, en su propia transacción y con el turno aún bloqueado, así que otra declaración
                    // simultánea, con otro corteId o con otra clave, ya lo ve.
                    await RastrearDeclaracionAsync(sesion, turnoId, ex.Solicitud.ValorSolicitado, huellaDeclarada, ct);
                    throw;
                }
            }
        }

        var actor = Actor.De(sesion);
        var ahora = Utiles.Truncar(reloj.Ahora);
        motivo = ajeno ? motivo : null;

        var previos = intentos.Count(i => desde is null || i.CreadoEn > desde);
        var declaraciones = previos + 1;
        var diferenciaTotal = renglones.Sum(r => r.Diferencia);
        _ = await sql.EjecutarAsync(
            "INSERT INTO pos_corte (id, empresa_id, sucursal_id, turno_id, tipo, estado, diferencia_total, tolerancia, autorizacion_id, declaraciones, observaciones, motivo, " + Utiles.ColumnasDeCreacion
            + ") VALUES (@id, @e, @s, @t, 'corte', 'vigente', @dt, @tol, @aut, @n, @obs, @mot, " + Utiles.ValoresDeCreacion + ")",
            ct, Utiles.Origen(actor, ahora).Con(
                ("@id", corteId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", turnoId), ("@dt", diferenciaTotal), ("@tol", tolerancia ?? 0m), ("@aut", autorizacionId), ("@n", declaraciones), ("@obs", observaciones), ("@mot", motivo)));
        await InsertarRenglonesAsync(sesion, corteId.Value, renglones, true, ct);
        _ = await sql.EjecutarAsync(
            "UPDATE pos_turno SET estado = 'cerrado', cerrado_en = @ahora, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, Utiles.Origen(actor, ahora).Con(("@id", turnoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));

        var cerrado = (await acceso.LeerAsync(sesion, turnoId, null, ct))!;
        var formas = renglones.Select(r => new { formaPagoId = r.FormaPagoId, declarado = r.Declarado, esperado = r.Esperado, diferencia = r.Diferencia }).ToList();

        // El turno conserva a su cajero; quien corta queda aparte, con su nombre y el del cajero (DEC-149).
        var nombres = await usuarios.ObtenerAsync([turno.UsuarioId, sesion.UsuarioId], ct);
        var cajeroNombre = nombres.GetValueOrDefault(turno.UsuarioId)?.Nombre;
        var cortadoPorNombre = nombres.GetValueOrDefault(sesion.UsuarioId)?.Nombre;
        var bitacora = new Dictionary<string, object?>
        {
            ["estado"] = "cerrado",
            ["corteId"] = corteId,
            ["diferenciaTotal"] = diferenciaTotal,
            ["tolerancia"] = tolerancia ?? 0m,
            ["declaraciones"] = declaraciones,
            ["formas"] = formas,
        };
        if (ajeno)
        {
            bitacora["cajeroId"] = turno.UsuarioId;
            bitacora["cajero"] = cajeroNombre;
            bitacora["realizadoPorId"] = sesion.UsuarioId;
            bitacora["realizadoPor"] = cortadoPorNombre;
            bitacora["motivo"] = motivo;
        }

        await registro.BitacoraAsync("pos_turno", turnoId, "cerrar", AccesoATurnos.Valores(turno), bitacora, ct, autorizacionId);
        await registro.EventoAsync(
            actor, EventosDeCaja.TurnoCerrado,
            new
            {
                turnoId,
                cajaId = cerrado.CajaId,
                cajeroId = cerrado.UsuarioId,
                estado = "cerrado",
                abiertoEn = cerrado.AbiertoEn,
                cerradoEn = cerrado.CerradoEn,
                fondoInicial = cerrado.FondoInicial,
                reaperturas = cerrado.Reaperturas,
                version = cerrado.Version,
                corteId,
                diferenciaTotal,
                autorizada = autorizacionId is not null,
                corte = new
                {
                    estado = "vigente",
                    tolerancia = tolerancia ?? 0m,
                    autorizacionId,
                    declaraciones,
                    observaciones,
                    creadoEn = ahora,
                    formas,
                    realizadoPorId = sesion.UsuarioId,
                    realizadoPor = cortadoPorNombre,
                    cajero = cajeroNombre,
                    motivo,
                },
            }, ct);

        var corte = await ComoCorteAsync(sesion, (await CorteAsync(sesion, corteId.Value, ct))!, ct);

        // Documentos pendientes de cobro que capturó el mismo cajero (§7): no bloquean el corte, solo se advierten.
        var pendientes = await acceso.PendientesCapturadosAsync(cerrado.UsuarioId, ct);
        IReadOnlyList<AdvertenciaDto> advertencias =
            pendientes > 0 ? [new AdvertenciaDto("pos.corte.pendientes_de_cobro", pendientes, "Hay documentos pendientes de cobro capturados por el cajero.")] : [];
        return Resultado.Correcto(new RespuestaDeCorteDto(corte, await acceso.ComoDtoAsync(sesion, cerrado, ct), advertencias));
    }

    // ---- reapertura ----

    public Task<Resultado<TurnoDto>> ReabrirAsync(SesionActual sesion, Guid turnoId, PeticionDeReapertura datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (datos.Version is null)
                {
                    errores.Add(new DetalleError("version", "Es obligatoria."));
                }

                var motivo = Validacion.Texto("motivo", datos.Motivo, 300, false, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.DatosInvalidos(errores));
                }

                var turno = await acceso.LeerAsync(sesion, turnoId, "FOR UPDATE", ct);
                if (turno is null)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.NoExiste());
                }

                if (turno.Version != datos.Version)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.VersionObsoleta());
                }

                if (turno.Estado != "cerrado")
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.TurnoTransicionInvalida("abierto"));
                }

                if (motivo is null)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.TurnoMotivoRequerido());
                }

                // La caja se bloquea para que dos reaperturas, o una apertura, no se crucen (BR-POS-005).
                _ = await sql.EscalarAsync("SELECT id FROM pos_caja WHERE id = @c AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", ct, ("@c", turno.CajaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (await sql.ContarAsync("SELECT COUNT(*) FROM pos_turno WHERE caja_id = @c AND estado = 'abierto' AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", turno.CajaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.CajaConTurnoAbiertoYa());
                }

                if (await sql.PrimeroAsync(AccesoATurnos.Seleccion + "WHERE usuario_id = @u AND estado = 'abierto' AND empresa_id = @e AND sucursal_id = @s", AccesoATurnos.Mapa, ct, ("@u", turno.UsuarioId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) is { } otro)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.UsuarioConTurnoAbierto(otro.Id, await acceso.DeDiaAnteriorAsync(otro.AbiertoEn, ct)));
                }

                // Solo el último turno de la caja, para no reordenar el dinero (N6): ninguno posterior.
                var posteriores = await sql.ContarAsync(
                    "SELECT COUNT(*) FROM pos_turno WHERE caja_id = @c AND empresa_id = @e AND sucursal_id = @s AND id <> @id AND (abierto_en > @ab OR (abierto_en = @ab AND id > @id))", ct,
                    ("@c", turno.CajaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@id", turnoId), ("@ab", Utiles.Truncar(turno.AbiertoEn)));
                if (posteriores > 0)
                {
                    return Resultado.Fallo<TurnoDto>(ErroresCaja.TurnoNoEsElUltimo());
                }

                var actor = Actor.De(sesion);
                var ahora = Utiles.Truncar(reloj.Ahora);
                var vigente = await sql.PrimeroAsync(
                    SeleccionDeCorte + "WHERE turno_id = @t AND tipo = 'corte' AND estado = 'vigente' AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", MapaDeCorte, ct, ("@t", turnoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

                // El corte anterior no se borra: queda anulado con quién, cuándo y por qué.
                if (vigente is not null)
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE pos_corte SET estado = 'anulado', anulado_por = @u, anulado_en = @ahora, anulado_motivo = @m, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                        ct, Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@id", vigente.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE pos_turno SET estado = 'abierto', cerrado_en = NULL, reaperturas = reaperturas + 1, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
                    ct, Utiles.Origen(actor, ahora).Con(("@id", turnoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));

                var reabierto = (await acceso.LeerAsync(sesion, turnoId, null, ct))!;
                await registro.BitacoraAsync(
                    "pos_turno", turnoId, "reabrir", AccesoATurnos.Valores(turno),
                    new Dictionary<string, object?> { ["estado"] = "abierto", ["reaperturas"] = reabierto.Reaperturas, ["motivo"] = motivo, ["corteAnuladoId"] = vigente?.Id }, ct);
                await registro.EventoAsync(
                    actor, EventosDeCaja.TurnoReabierto,
                    new
                    {
                        turnoId,
                        cajaId = reabierto.CajaId,
                        cajeroId = reabierto.UsuarioId,
                        estado = "abierto",
                        cerradoEn = reabierto.CerradoEn,
                        reaperturas = reabierto.Reaperturas,
                        version = reabierto.Version,
                        corteAnulado = new { corteId = vigente?.Id, estado = "anulado", anuladoPor = sesion.UsuarioId, anuladoEn = ahora, anuladoMotivo = motivo },
                    }, ct);
                return Resultado.Correcto(await acceso.ComoDtoAsync(sesion, reabierto, ct));
            },
            cancelacion);
    }
}
