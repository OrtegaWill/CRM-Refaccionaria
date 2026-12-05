using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>Un saldo a favor tal como está en la base.</summary>
public sealed record SaldoFavorFila(Guid Id, Guid TerceroId, string OrigenTipo, Guid OrigenId, decimal Importe, decimal Saldo, DateTimeOffset CreadoEn)
{
    public SaldoFavorDeTercero Contrato => new(Id, new OrigenDeOperacion(OrigenTipo, OrigenId), Importe, Importe - Saldo, Saldo, Saldo > 0m ? "vigente" : "agotado", CreadoEn);
}

/// <summary>Una fila del libro de uso de un saldo a favor.</summary>
public sealed record UsoDeSaldoFavor(Guid Id, Guid SaldoFavorId, string DestinoTipo, Guid DestinoId, decimal Importe, Guid? CompensaAId, DateTimeOffset CreadoEn);

/// <summary>Lo común de los saldos a favor: alta idempotente por origen y el único camino que mueve su saldo (BR-FIN-004).</summary>
internal static class SaldosFavorInternos
{
    public const string Seleccion = "SELECT id, tercero_id, origen_tipo, origen_id, importe, saldo, creado_en FROM fin_saldo_favor WHERE empresa_id = @e";

    public static SaldoFavorFila Mapa(DbDataReader l) => new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetDecimal(4), l.GetDecimal(5), ComandosSql.Fecha(l, 6));

    public static UsoDeSaldoFavor MapaDeUso(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetDecimal(4), Lectura.GuidONulo(l, 5), ComandosSql.Fecha(l, 6));

    public const string SeleccionDeUso = "SELECT id, saldo_favor_id, destino_tipo, destino_id, importe, compensa_a_id, creado_en FROM fin_saldo_favor_aplicacion WHERE empresa_id = @e";

    public static object CuerpoDeSaldo(SaldoFavorFila s) => new { saldoFavorId = s.Id, origen = new OrigenDeOperacion(s.OrigenTipo, s.OrigenId), importe = s.Importe, saldo = s.Saldo, creadoEn = s.CreadoEn };

    public static object CuerpoDeUso(UsoDeSaldoFavor u) =>
        new { aplicacionId = u.Id, saldoFavorId = u.SaldoFavorId, destino = new OrigenDeOperacion(u.DestinoTipo, u.DestinoId), importe = u.Importe, compensaAId = u.CompensaAId, creadoEn = u.CreadoEn };

    /// <summary>Bloquea los saldos a favor por identificador, en una sola lectura y en orden de identificador: el único orden de FIN (SPEC-FIN-001 §5.1). Quien llama ya tiene la línea del cliente.</summary>
    public static async Task<IReadOnlyList<SaldoFavorFila>> BloquearAsync(ComandosSql sql, ClienteBloqueado cliente, IReadOnlyCollection<Guid> ids, CancellationToken cancelacion)
    {
        var empresaId = cliente.EmpresaId;
        if (ids.Count == 0)
        {
            return [];
        }

        var ordenados = ids.Distinct().OrderBy(i => i, Comparer<Guid>.Create(Utiles.Comparar)).ToList();
        return await sql.ListarAsync(
            Seleccion + " AND id IN (" + Utiles.Lista("@f", ordenados.Count) + ") ORDER BY id FOR UPDATE", Mapa, cancelacion, [("@e", empresaId), .. ordenados.Select((f, i) => ($"@f{i}", (object?)f))]);
    }

    public static async Task<Resultado<SaldoFavorRegistrado>> RegistrarAsync(
        ComandosSql sql, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj, Actor actor, ClienteBloqueado cliente, OrigenDeOperacion origen, decimal importe, string? motivo,
        CancellationToken cancelacion)
    {
        var terceroId = cliente.TerceroId;
        var existente = await sql.PrimeroAsync(Seleccion + " AND origen_tipo = @ot AND origen_id = @oi", Mapa, cancelacion, ("@e", actor.EmpresaId), ("@ot", origen.Tipo), ("@oi", origen.Id));
        if (existente is not null)
        {
            return existente.TerceroId == terceroId && existente.Importe == importe
                ? Resultado.Correcto(new SaldoFavorRegistrado(existente.Id))
                : Resultado.Fallo<SaldoFavorRegistrado>(ErroresFinanzas.SaldoFavorYaRegistradoConOtrosDatos(existente.Id));
        }

        var id = identificadores.Nuevo();
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fin_saldo_favor (id, empresa_id, tercero_id, origen_tipo, origen_id, importe, saldo, motivo, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @t, @ot, @oi, @imp, @imp, @mot, " + Utiles.ValoresDeCreacion + ")",
                cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@id", id), ("@e", actor.EmpresaId), ("@t", terceroId), ("@ot", origen.Tipo), ("@oi", origen.Id), ("@imp", importe), ("@mot", motivo)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            var otro = await sql.PrimeroAsync(Seleccion + " AND origen_tipo = @ot AND origen_id = @oi", Mapa, cancelacion, ("@e", actor.EmpresaId), ("@ot", origen.Tipo), ("@oi", origen.Id));
            return otro is not null && otro.TerceroId == terceroId && otro.Importe == importe
                ? Resultado.Correcto(new SaldoFavorRegistrado(otro.Id))
                : Resultado.Fallo<SaldoFavorRegistrado>(ErroresFinanzas.SaldoFavorYaRegistradoConOtrosDatos(otro?.Id ?? Guid.Empty));
        }

        var fila = new SaldoFavorFila(id, terceroId, origen.Tipo, origen.Id, importe, importe, Utiles.Truncar(reloj.Ahora));
        await registro.BitacoraAsync(
            "fin_saldo_favor", id, "crear", null, new Dictionary<string, object?> { ["tercero_id"] = terceroId, ["origen_tipo"] = origen.Tipo, ["origen_id"] = origen.Id, ["importe"] = importe }, cancelacion);
        await registro.EventoAsync(actor, EventosDeFinanzas.SaldoFavorMovido, new { terceroId, movimiento = "alta", saldos = new[] { CuerpoDeSaldo(fila) }, aplicaciones = Array.Empty<object>() }, cancelacion);
        return Resultado.Correcto(new SaldoFavorRegistrado(id));
    }

    /// <summary>Inserta una fila de uso (o su reversa), recalcula el saldo del saldo a favor con el libro completo y anota en bitácora ese saldo con su valor anterior y el nuevo (BR-CORE-003); la reversa de saldos iniciales anota una sola entrada suya (SPEC-FIN-001 §14 R14).</summary>
    public static async Task<(UsoDeSaldoFavor Uso, SaldoFavorFila Saldo)> UsarAsync(
        ComandosSql sql, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj, Actor actor, SaldoFavorFila saldo, OrigenDeOperacion destino, decimal importe, Guid? compensaAId, string accion,
        CancellationToken cancelacion, Guid? autorizacionId = null, bool anotar = true)
    {
        var id = identificadores.Nuevo();
        _ = await sql.EjecutarAsync(
            "INSERT INTO fin_saldo_favor_aplicacion (id, empresa_id, saldo_favor_id, destino_tipo, destino_id, importe, compensa_a_id, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @sf, @dt, @di, @imp, @c, " + Utiles.ValoresDeCreacion + ")",
            cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@id", id), ("@e", actor.EmpresaId), ("@sf", saldo.Id), ("@dt", destino.Tipo), ("@di", destino.Id), ("@imp", importe), ("@c", compensaAId)));
        var usado = Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(CASE WHEN compensa_a_id IS NOT NULL THEN -importe ELSE importe END), 0) FROM fin_saldo_favor_aplicacion WHERE empresa_id = @e AND saldo_favor_id = @sf", cancelacion,
                ("@e", actor.EmpresaId), ("@sf", saldo.Id)),
            System.Globalization.CultureInfo.InvariantCulture);
        var nuevo = saldo.Importe - usado;
        _ = await sql.EjecutarAsync(
            "UPDATE fin_saldo_favor SET saldo = @s, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e", cancelacion,
            Utiles.Origen(actor, reloj.Ahora).Con(("@s", nuevo), ("@id", saldo.Id), ("@e", actor.EmpresaId)));
        if (anotar)
        {
            await registro.BitacoraAsync(
                "fin_saldo_favor", saldo.Id, accion, new Dictionary<string, object?> { ["saldo"] = saldo.Saldo },
                new Dictionary<string, object?> { ["saldo"] = nuevo, ["tercero_id"] = saldo.TerceroId, ["destino_tipo"] = destino.Tipo, ["destino_id"] = destino.Id, ["importe"] = importe }, cancelacion, autorizacionId);
        }
        return (new UsoDeSaldoFavor(id, saldo.Id, destino.Tipo, destino.Id, importe, compensaAId, Utiles.Truncar(reloj.Ahora)), saldo with { Saldo = nuevo });
    }
}

/// <summary><see cref="ISaldosFavor"/> (SPEC-FIN-001 §5.1): se llama dentro de la transacción de VEN. Toma primero la línea (o el candado) del cliente y bloquea sus saldos por identificador; decide en memoria cuál consumir primero.</summary>
public sealed class SaldosFavor(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LibroDeCobranza libro, ValidacionDeCliente clientes, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores) : ISaldosFavor
{
    public async Task<Resultado<SaldoFavorRegistrado>> RegistrarAsync(Guid terceroId, OrigenDeOperacion origen, decimal importe, string? motivo, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (importe <= 0 || !ReglasDeFinanzas.EsImporteValido(importe))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        if (origen is null || string.IsNullOrWhiteSpace(origen.Tipo) || origen.Tipo.Length > 60 || origen.Id == Guid.Empty)
        {
            errores.Add(new DetalleError("origen", "Es obligatorio: tipo (60 caracteres como máximo) e identificador."));
        }

        if (motivo is { Length: > 200 })
        {
            errores.Add(new DetalleError("motivo", "No puede pasar de 200 caracteres."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<SaldoFavorRegistrado>(ErroresFinanzas.DatosInvalidos(errores));
        }

        if (await clientes.ClienteAsync(actor.EmpresaId, terceroId, cancelacion) is null)
        {
            return Resultado.Fallo<SaldoFavorRegistrado>(ErroresFinanzas.SaldoFavorClienteInvalido());
        }

        var cliente = await libro.BloquearClienteAsync(actor.EmpresaId, terceroId, cancelacion);
        return await SaldosFavorInternos.RegistrarAsync(sql, registro, identificadores, reloj, actor, cliente, origen!, importe, string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(), cancelacion);
    }

    public async Task<Resultado<SaldoFavorAplicado>> AplicarAsync(Guid terceroId, OrigenDeOperacion destino, decimal importe, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (importe <= 0 || !ReglasDeFinanzas.EsImporteValido(importe))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        if (destino is null || string.IsNullOrWhiteSpace(destino.Tipo) || destino.Tipo.Length > 60 || destino.Id == Guid.Empty)
        {
            errores.Add(new DetalleError("destino", "Es obligatorio: tipo (60 caracteres como máximo) e identificador."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<SaldoFavorAplicado>(ErroresFinanzas.DatosInvalidos(errores));
        }

        // Primero la línea (o el candado) del cliente; después sus saldos, por identificador y en una sola lectura. El más antiguo se decide en memoria: dos ventas que quieran gastar
        // lo mismo se ponen en fila en la línea y la segunda ve lo que quedó.
        var cliente = await libro.BloquearClienteAsync(actor.EmpresaId, terceroId, cancelacion);
        var idsConSaldo = await sql.ListarAsync(
            "SELECT id FROM fin_saldo_favor WHERE empresa_id = @e AND tercero_id = @t AND saldo > 0", l => l.GetGuid(0), cancelacion, ("@e", actor.EmpresaId), ("@t", terceroId));
        var filas = (await SaldosFavorInternos.BloquearAsync(sql, cliente, idsConSaldo, cancelacion)).Where(f => f.TerceroId == terceroId && f.Saldo > 0m)
            .OrderBy(f => f.CreadoEn).ThenBy(f => f.Id, Comparer<Guid>.Create(Utiles.Comparar)).ToList();
        // Un uso revertido (compensado por otra fila) ya no cuenta como previo: aplicar, revertir y aplicar de nuevo al mismo destino consume otra vez.
        var previos = await sql.ListarAsync(
            "SELECT u.importe, u.saldo_favor_id FROM fin_saldo_favor_aplicacion u JOIN fin_saldo_favor f ON f.id = u.saldo_favor_id AND f.empresa_id = u.empresa_id "
            + "WHERE u.empresa_id = @e AND u.destino_tipo = @dt AND u.destino_id = @di AND u.compensa_a_id IS NULL AND f.tercero_id = @t "
            + "AND NOT EXISTS (SELECT 1 FROM fin_saldo_favor_aplicacion c WHERE c.empresa_id = u.empresa_id AND c.compensa_a_id = u.id)",
            l => l.GetDecimal(0), cancelacion, ("@e", actor.EmpresaId), ("@dt", destino!.Tipo), ("@di", destino.Id), ("@t", terceroId));
        if (previos.Count > 0)
        {
            var total = previos.Sum();
            return total == importe
                ? Resultado.Correcto(new SaldoFavorAplicado(total, filas.Sum(f => f.Saldo)))
                : Resultado.Fallo<SaldoFavorAplicado>(ErroresFinanzas.DestinoConDatosDistintos());
        }

        var disponible = filas.Sum(f => f.Saldo);
        if (disponible < importe)
        {
            return Resultado.Fallo<SaldoFavorAplicado>(ErroresFinanzas.SaldoFavorInsuficienteDe(disponible));
        }

        var restante = importe;
        var saldos = new List<object>();
        var usos = new List<object>();
        foreach (var fila in filas)
        {
            if (restante <= 0m)
            {
                break;
            }

            var toma = Math.Min(restante, fila.Saldo);
            var (uso, nuevo) = await SaldosFavorInternos.UsarAsync(sql, registro, identificadores, reloj, actor, fila, destino, toma, null, "aplicar", cancelacion);
            saldos.Add(SaldosFavorInternos.CuerpoDeSaldo(nuevo));
            usos.Add(SaldosFavorInternos.CuerpoDeUso(uso));
            restante -= toma;
        }

        await registro.EventoAsync(actor, EventosDeFinanzas.SaldoFavorMovido, new { terceroId, movimiento = "aplicacion", saldos, aplicaciones = usos }, cancelacion);
        return Resultado.Correcto(new SaldoFavorAplicado(importe, disponible - importe));
    }

    public async Task<Resultado<AplicacionRevertida>> RevertirAplicacionAsync(OrigenDeOperacion destino, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        if (destino is null || string.IsNullOrWhiteSpace(destino.Tipo) || destino.Id == Guid.Empty)
        {
            return Resultado.Fallo<AplicacionRevertida>(ErroresFinanzas.DatoInvalido("destino", "Es obligatorio: tipo e identificador."));
        }

        var candidatos = await sql.ListarAsync(
            "SELECT DISTINCT u.saldo_favor_id, f.tercero_id FROM fin_saldo_favor_aplicacion u JOIN fin_saldo_favor f ON f.id = u.saldo_favor_id AND f.empresa_id = u.empresa_id "
            + "WHERE u.empresa_id = @e AND u.destino_tipo = @dt AND u.destino_id = @di",
            l => (SaldoFavorId: l.GetGuid(0), TerceroId: l.GetGuid(1)), cancelacion, ("@e", actor.EmpresaId), ("@dt", destino.Tipo), ("@di", destino.Id));
        if (candidatos.Count == 0)
        {
            return Resultado.Correcto(new AplicacionRevertida(0m));
        }

        // Mismo orden que aplicar: primero la línea (o el candado) del cliente, después los saldos por identificador en una sola lectura.
        var cliente = await libro.BloquearClienteAsync(actor.EmpresaId, candidatos[0].TerceroId, cancelacion);
        var filas = await SaldosFavorInternos.BloquearAsync(sql, cliente, [.. candidatos.Select(c => c.SaldoFavorId)], cancelacion);
        var usos = await sql.ListarAsync(
            SaldosFavorInternos.SeleccionDeUso + " AND destino_tipo = @dt AND destino_id = @di ORDER BY creado_en, id", SaldosFavorInternos.MapaDeUso, cancelacion,
            ("@e", actor.EmpresaId), ("@dt", destino.Tipo), ("@di", destino.Id));
        var compensados = usos.Where(u => u.CompensaAId is not null).Select(u => u.CompensaAId!.Value).ToHashSet();
        var pendientes = usos.Where(u => u.CompensaAId is null && !compensados.Contains(u.Id)).ToList();
        if (pendientes.Count == 0)
        {
            return Resultado.Correcto(new AplicacionRevertida(0m));
        }

        var terceroId = filas[0].TerceroId;
        var saldos = new List<object>();
        var reversas = new List<object>();
        foreach (var uso in pendientes)
        {
            var fila = filas.First(f => f.Id == uso.SaldoFavorId);
            var (reversa, nuevo) = await SaldosFavorInternos.UsarAsync(sql, registro, identificadores, reloj, actor, fila, destino, uso.Importe, uso.Id, "revertir_aplicacion", cancelacion);
            reversas.Add(SaldosFavorInternos.CuerpoDeUso(reversa));
            saldos.Add(SaldosFavorInternos.CuerpoDeSaldo(nuevo));
            filas = [.. filas.Select(f => f.Id == nuevo.Id ? nuevo : f)];
        }

        var total = pendientes.Sum(p => p.Importe);
        await registro.EventoAsync(actor, EventosDeFinanzas.SaldoFavorMovido, new { terceroId, movimiento = "reversa", saldos, aplicaciones = reversas }, cancelacion);
        return Resultado.Correcto(new AplicacionRevertida(total));
    }

    public async Task<SaldosFavorConsultados> ConsultarAsync(Guid terceroId, CancellationToken cancelacion)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        var filas = await sql.ListarAsync(
            SaldosFavorInternos.Seleccion + " AND tercero_id = @t ORDER BY creado_en, id", SaldosFavorInternos.Mapa, cancelacion, ("@e", actor.EmpresaId), ("@t", terceroId));
        return new SaldosFavorConsultados(filas.Sum(f => f.Saldo), [.. filas.Select(f => f.Contrato)]);
    }

    private void ExigirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("El contrato de saldos a favor se llama dentro de la transacción del documento que lo usa (SPEC-FIN-001 §5.1).");
        }
    }
}
