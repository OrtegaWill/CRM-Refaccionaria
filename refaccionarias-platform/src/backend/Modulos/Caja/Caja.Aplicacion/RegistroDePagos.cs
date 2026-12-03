using Plataforma.Caja.Contratos;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>Un renglón de <c>pagos</c> de la petición. <c>importe</c> es lo que la persona entrega: en efectivo puede ser más de lo que falta.</summary>
public sealed record PagoPeticion(Guid? PagoId, string? FormaPagoId, decimal? Importe, string? Referencia);

public sealed record PagoRegistradoDto(Guid PagoId, string FormaPagoId, decimal Importe, decimal Cambio);

/// <summary>Un pago guardado, tal como está en <c>pos_pago</c>.</summary>
public sealed record PagoGuardado(Guid Id, Guid TurnoId, string FormaPagoId, decimal Importe, decimal Cambio, string? Referencia, string DocumentoTipo, Guid DocumentoId, string Estado, Guid? CreadoPor);

/// <summary>
/// Lo que comparten la venta con cobro y el cobro de un documento (SPEC-POS-001 §5.1): el turno del usuario (bloqueado con <c>FOR SHARE</c>, de modo que el corte, que lo toma con
/// <c>FOR UPDATE</c>, espera a un cobro en vuelo o lo deja fuera completo), la validación de los pagos contra el catálogo de formas de pago de CORE y el registro de cada pago con
/// su bitácora y su evento. Todo corre dentro de la transacción de quien llama (regla dura 11).
/// </summary>
public sealed class RegistroDePagos(ComandosSql sql, AccesoATurnos acceso, IFormasDePago formas, IUsuarios usuarios, RegistroDeCambios registro, IReloj reloj)
{
    public const string DocumentoDeVenta = "ven.documento";
    private const int MaximoDePagos = 20;

    private const string Seleccion =
        "SELECT p.id, p.turno_id, p.forma_pago_id, p.importe, p.cambio, p.referencia, p.pagado_tipo, p.pagado_id, p.estado, p.creado_por FROM pos_pago p ";

    private static PagoGuardado Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4), Lectura.TextoONulo(l, 5), l.GetString(6), l.GetGuid(7), l.GetString(8), Lectura.GuidONulo(l, 9));

    /// <summary>El turno abierto del propio usuario, con <c>FOR SHARE</c>. Sin turno, de un día anterior o en una PC con otra caja asignada, no se cobra (BR-POS-001).</summary>
    public async Task<Resultado<TurnoFila>> TurnoParaCobrarAsync(SesionActual sesion, CancellationToken ct, string bloqueo = "FOR SHARE")
    {
        ArgumentNullException.ThrowIfNull(sesion);
        // Se busca sin bloqueo y se bloquea por llave primaria, como el corte: tomar el bloqueo primero por el índice del usuario y luego por la fila cruza el orden con el
        // del corte (que cambia la fila y sus índices) y causa interbloqueos.
        var ids = await sql.ListarAsync(
            "SELECT id FROM pos_turno WHERE usuario_abierto_id = @u AND empresa_id = @e AND sucursal_id = @s", l => l.GetGuid(0), ct, ("@u", sesion.UsuarioId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var turno = ids.Count > 0 ? await acceso.LeerAsync(sesion, ids[0], bloqueo, ct) : null;
        if (turno is not null && (turno.Estado != "abierto" || turno.UsuarioId != sesion.UsuarioId))
        {
            turno = null;
        }

        if (turno is null)
        {
            return Resultado.Fallo<TurnoFila>(ErroresCaja.SinTurnoAbierto());
        }

        if (await acceso.DeDiaAnteriorAsync(turno.AbiertoEn, ct))
        {
            return Resultado.Fallo<TurnoFila>(ErroresCaja.TurnoDeDiaAnterior());
        }

        if (sesion.DispositivoId != Guid.Empty && await sql.EscalarAsync(
            "SELECT id FROM pos_caja WHERE empresa_id = @e AND sucursal_id = @s AND pc_id = @pc AND id <> @c LIMIT 1", ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@pc", sesion.DispositivoId), ("@c", turno.CajaId)) is not null)
        {
            return Resultado.Fallo<TurnoFila>(new ErrorRegla(ErroresCaja.CodigoCajaNoCorrespondeALaTerminal, "La PC de esta sesión tiene otra caja asignada: el turno es de otra caja."));
        }

        return Resultado.Correcto(turno);
    }

    /// <summary>Valida los pagos de la petición (forma, importe, referencia, una línea por forma) y los lleva a <see cref="PagoPorCobrar"/>. Sin pagos solo vale si <paramref name="permitirVacio"/>.</summary>
    public async Task<Resultado<IReadOnlyList<PagoPorCobrar>>> ValidarAsync(SesionActual sesion, IReadOnlyList<PagoPeticion>? pagos, bool permitirVacio, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (pagos is null || pagos.Count == 0)
        {
            return permitirVacio
                ? Resultado.Correcto<IReadOnlyList<PagoPorCobrar>>([])
                : Resultado.Fallo<IReadOnlyList<PagoPorCobrar>>(ErroresCaja.DatoInvalido("pagos", "Debe llevar al menos un pago."));
        }

        var errores = new List<DetalleError>();
        if (pagos.Count > MaximoDePagos)
        {
            errores.Add(new DetalleError("pagos", $"Máximo {MaximoDePagos} pagos."));
        }

        var vistos = new HashSet<Guid>();
        var formasVistas = new HashSet<string>(StringComparer.Ordinal);
        var preparados = new List<(Guid Id, string Forma, decimal Importe, string? Referencia)>();
        for (var i = 0; i < Math.Min(pagos.Count, MaximoDePagos); i++)
        {
            var p = pagos[i];
            var id = Validacion.Identificador($"pagos[{i}].pagoId", p.PagoId, errores);
            if (id is { } g && !vistos.Add(g))
            {
                errores.Add(new DetalleError($"pagos[{i}].pagoId", "Está repetido."));
            }

            var forma = Validacion.Texto($"pagos[{i}].formaPagoId", p.FormaPagoId, Validacion.MaximoClaveDeForma, true, errores);
            if (forma is not null && !formasVistas.Add(forma))
            {
                errores.Add(new DetalleError($"pagos[{i}].formaPagoId", "Una sola línea por forma de pago: si paga con dos tarjetas, son dos cobros."));
            }

            var importe = Validacion.Importe($"pagos[{i}].importe", p.Importe, false, errores);
            var referencia = Validacion.Texto($"pagos[{i}].referencia", p.Referencia, 50, false, errores);
            if (id is not null && forma is not null && importe is not null)
            {
                preparados.Add((id.Value, forma, importe.Value, referencia));
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<IReadOnlyList<PagoPorCobrar>>(ErroresCaja.DatosInvalidos(errores));
        }

        var resultado = new List<PagoPorCobrar>(preparados.Count);
        var sinReferencia = new List<string>();
        for (var i = 0; i < preparados.Count; i++)
        {
            var (id, clave, importe, referencia) = preparados[i];
            var forma = await formas.ObtenerAsync(sesion.EmpresaId, clave, ct);
            if (forma is null || !forma.Activa)
            {
                return Resultado.Fallo<IReadOnlyList<PagoPorCobrar>>(ErroresCaja.PagoFormaNoValida($"pagos[{i}].formaPagoId"));
            }

            if (forma.RequiereReferencia && referencia is null)
            {
                sinReferencia.Add($"pagos[{i}].referencia");
            }

            if (referencia is not null && RepartoDePagos.PareceNumeroDeTarjeta(referencia))
            {
                return Resultado.Fallo<IReadOnlyList<PagoPorCobrar>>(ErroresCaja.PagoReferenciaNoValida($"pagos[{i}].referencia"));
            }

            resultado.Add(new PagoPorCobrar(id, clave, importe, referencia, forma.EsEfectivo));
        }

        return sinReferencia.Count > 0
            ? Resultado.Fallo<IReadOnlyList<PagoPorCobrar>>(ErroresCaja.PagoSinReferencia(sinReferencia))
            : Resultado.Correcto<IReadOnlyList<PagoPorCobrar>>(resultado);
    }

    /// <summary>Los pagos ya guardados con esos identificadores, de la empresa y la sucursal de la sesión.</summary>
    public async Task<IReadOnlyList<PagoGuardado>> ExistentesAsync(SesionActual sesion, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (ids.Count == 0)
        {
            return [];
        }

        var marcas = string.Join(", ", ids.Select((_, i) => "@i" + i));
        return await sql.ListarAsync(
            Seleccion + $"WHERE p.id IN ({marcas}) AND p.empresa_id = @e AND p.sucursal_id = @s ORDER BY p.creado_en, p.id", Mapa, ct,
            [.. ids.Select((g, i) => ($"@i{i}", (object?)g)), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)]);
    }

    /// <summary>Los pagos positivos de un documento, del primero al último.</summary>
    public Task<IReadOnlyList<PagoGuardado>> DeDocumentoAsync(SesionActual sesion, string tipo, Guid documentoId, CancellationToken ct) =>
        sql.ListarAsync(
            Seleccion + "WHERE p.pagado_tipo = @t AND p.pagado_id = @d AND p.importe > 0 AND p.empresa_id = @e AND p.sucursal_id = @s ORDER BY p.creado_en, p.id", Mapa, ct,
            ("@t", tipo), ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    public async Task<PagoGuardado?> UnoAsync(SesionActual sesion, Guid pagoId, CancellationToken ct) => (await ExistentesAsync(sesion, [pagoId], ct)).SingleOrDefault();

    /// <summary>Quién cobró por última vez un documento (para decirle a la otra caja quién se le adelantó).</summary>
    public async Task<PersonaDto?> UltimoCobroAsync(SesionActual sesion, string tipo, Guid documentoId, CancellationToken ct)
    {
        var cobros = await DeDocumentoAsync(sesion, tipo, documentoId, ct);
        if (cobros.Count == 0 || cobros[^1].CreadoPor is not { } id)
        {
            return null;
        }

        var personas = await usuarios.ObtenerAsync([id], ct);
        return Lectura.Persona(personas, id);
    }

    /// <summary>
    /// Guarda un renglón por pago (<c>importe</c> lo entregado, <c>cambio</c> lo devuelto) y, por cada uno, la bitácora y <c>pos.pago.registrado</c>. El identificador del pago es su
    /// llave primaria: un reintento con otra clave de idempotencia no duplica el dinero. Devuelve el error de «ya registrado» si la base lo rechaza.
    /// </summary>
    public async Task<ErrorRegla?> GuardarAsync(
        SesionActual sesion, TurnoFila turno, string documentoTipo, Guid documentoId, string? folio, IReadOnlyList<PagoRepartido> pagos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(turno);
        ArgumentNullException.ThrowIfNull(pagos);
        var actor = Actor.De(sesion);
        var ahora = Utiles.Truncar(reloj.Ahora);
        foreach (var r in pagos)
        {
            var p = r.Pago;
            try
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, referencia, estado, pagado_tipo, pagado_id, " + Utiles.ColumnasDeCreacion
                    + ") VALUES (@id, @e, @s, @t, @f, @imp, @cam, @ref, 'confirmado', @pt, @pi, " + Utiles.ValoresDeCreacion + ")",
                    ct,
                    Utiles.Origen(actor, ahora).Con(
                        ("@id", p.PagoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", turno.Id), ("@f", p.FormaPagoId), ("@imp", p.Importe), ("@cam", r.Cambio),
                        ("@ref", p.Referencia), ("@pt", documentoTipo), ("@pi", documentoId)));
            }
            catch (Exception ex) when (Utiles.EsLlave(ex, "PRIMARY"))
            {
                return ErroresCaja.PagoYaRegistrado(p.PagoId, documentoId, folio);
            }

            // Ni la bitácora ni el evento llevan datos de tarjeta: la referencia es el folio de aprobación de la terminal (§9).
            await registro.BitacoraAsync(
                "pos_pago", p.PagoId, "registrar", null,
                new Dictionary<string, object?>
                {
                    ["turnoId"] = turno.Id,
                    ["documentoTipo"] = documentoTipo,
                    ["documentoId"] = documentoId,
                    ["formaPagoId"] = p.FormaPagoId,
                    ["importe"] = p.Importe,
                    ["cambio"] = r.Cambio,
                    ["referencia"] = p.Referencia,
                }, ct);
            await registro.EventoAsync(
                actor, EventosDeCaja.PagoRegistrado,
                new
                {
                    pagoId = p.PagoId,
                    turnoId = turno.Id,
                    cajaId = turno.CajaId,
                    documentoTipo,
                    documentoId,
                    formaPagoId = p.FormaPagoId,
                    importe = p.Importe,
                    cambio = r.Cambio,
                    referencia = p.Referencia,
                    estado = "confirmado",
                    compensaAId = (Guid?)null,
                    creadoEn = ahora,
                }, ct);
        }

        return null;
    }

    public static IReadOnlyList<PagoRegistradoDto> Dtos(IEnumerable<PagoRepartido> pagos) => [.. pagos.Select(r => new PagoRegistradoDto(r.Pago.PagoId, r.Pago.FormaPagoId, r.Pago.Importe + 0.00m, r.Cambio + 0.00m))];

    public static IReadOnlyList<PagoRegistradoDto> Dtos(IEnumerable<PagoGuardado> pagos) => [.. pagos.Select(p => new PagoRegistradoDto(p.Id, p.FormaPagoId, p.Importe, p.Cambio))];
}
