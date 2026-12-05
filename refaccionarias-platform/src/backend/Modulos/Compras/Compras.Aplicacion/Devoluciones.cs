using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Contratos;
using Plataforma.Compras.Dominio;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Compras.Aplicacion;

public sealed record LineaDeDevolucionNueva(Guid? DevolucionLineaId, Guid? RecepcionLineaId, decimal? Cantidad, Guid? AlmacenId, string? Origen);

/// <summary><see cref="AutorizacionId"/> se acepta por contrato, pero COM nunca ofrece la autorización de negativo en una devolución: no la usa.</summary>
public sealed record PeticionDeDevolucion(Guid? DevolucionId, Guid? RecepcionId, Guid? MotivoId, string? Observaciones, IReadOnlyList<LineaDeDevolucionNueva>? Lineas, Guid? AutorizacionId = null);

public sealed record LineaDeDevolucionDto(
    Guid DevolucionLineaId, Guid RecepcionLineaId, decimal Cantidad, Guid MovimientoId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoUnitario,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ImporteAFavor);

public sealed record DevolucionDto(
    Guid Id, string Folio, Guid RecepcionId, string RecepcionFolio, Guid CompraId, PersonaDto Proveedor, IReadOnlyList<LineaDeDevolucionDto> Lineas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ImporteAFavor, PersonaDto CreadoPor, DateTimeOffset CreadoEn);

public sealed record FiltroDeDevoluciones(Guid? ProveedorId, DateTimeOffset? Desde, DateTimeOffset? Hasta);

/// <summary>
/// Devolución a proveedor (SPEC-COM-001 §5.1; BR-COM-003; CP-COM-51). Documento nuevo referido a una recepción: nunca la edita. Bloquea la compra; con ella bloqueada calcula lo devolvible
/// (recibido menos corregido y devuelto) y llama a INV <c>RegistrarSalidas</c> una sola vez, al costo promedio vigente. El saldo a favor es a costo de compra y es informativo (duda T2).
/// </summary>
public sealed class DevolverAProveedores(
    IConexionOperacion operacion, ComandosSql sql, IUsuarios usuarios, ITerceros terceros, IPermisos permisos, IMotivos motivos, FoliosDeCompras folios,
    IIntegracionOpcional<IMovimientosPorDocumento> movimientos, IIntegracionOpcional<IExistencias> existencias, IIntegracionOpcional<IAlmacenes> almacenesDeInv, RegistroDeCambios registro, IReloj reloj)
{
    /// <summary>Tipo del catálogo de motivos que vale para devolver a un proveedor (SPEC-COM-001).</summary>
    public const string TipoDeMotivo = "devolucionProveedor";

    private sealed record Existente(Guid Id, Guid RecepcionId, string Huella);

    private sealed record Pedida(Guid DevolucionLineaId, LineaOriginal Linea, bool Danada, decimal Cantidad, Guid AlmacenId);

    private static string Huella(PeticionDeDevolucion d) =>
        Utiles.Huella(
            "devolucion|" + d.DevolucionId + "|" + d.RecepcionId + "|" + d.MotivoId + "|" + (d.Observaciones?.Trim() ?? string.Empty) + "|"
            + string.Join(';', (d.Lineas ?? []).OrderBy(l => l.DevolucionLineaId).Select(l => $"{l.DevolucionLineaId}:{l.RecepcionLineaId}:{(l.Cantidad is { } c ? Utiles.Texto(c) : "-")}:{l.AlmacenId}:{l.Origen}")));

    public Task<Resultado<DevolucionDto>> DevolverAsync(SesionActual sesion, PeticionDeDevolucion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(operacion, ct => DevolverDentroAsync(sesion, datos, ct), cancelacion);
    }

    private async Task<Resultado<DevolucionDto>> DevolverDentroAsync(SesionActual sesion, PeticionDeDevolucion datos, CancellationToken ct)
    {
        if (!await permisos.TieneAsync(PermisosDeCompras.DevolucionRegistrar, ct))
        {
            return Resultado.Fallo<DevolucionDto>(ErroresCompras.PermisoDenegado());
        }

        var inv = await movimientos.ObtenerAsync(ct);
        var inventario = await existencias.ObtenerAsync(ct);
        var almacenes = await almacenesDeInv.ObtenerAsync(ct);
        if (inv is null || inventario is null || almacenes is null)
        {
            return Resultado.Fallo<DevolucionDto>(ErroresCompras.InventariosNoDisponible());
        }

        var errores = new List<DetalleError>();
        var devolucionId = Validacion.Identificador("devolucionId", datos.DevolucionId, errores);
        var recepcionId = Validacion.Identificador("recepcionId", datos.RecepcionId, errores);
        if (recepcionId == Guid.Empty)
        {
            return Resultado.Fallo<DevolucionDto>(ErroresCompras.DatosInvalidos(errores));
        }

        // La compra de una recepción no cambia nunca: se lee sin bloqueo solo para saber cuál bloquear primero; todo lo demás se decide con ella bloqueada.
        var recepcion = (await sql.ListarAsync(
            "SELECT compra_id, tipo, folio FROM com_recepcion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", l => (CompraId: l.GetGuid(0), Tipo: l.GetString(1), Folio: l.GetString(2)), ct,
            ("@id", recepcionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).SingleOrDefault();
        if (recepcion == default)
        {
            return Resultado.Fallo<DevolucionDto>(ErroresCompras.NoExiste());
        }

        var compra = await ConsultasDeCompra.BloquearAsync(sql, sesion, recepcion.CompraId, ct);
        if (compra is null)
        {
            return Resultado.Fallo<DevolucionDto>(ErroresCompras.NoExiste());
        }

        if (devolucionId != Guid.Empty)
        {
            var existente = (await sql.ListarAsync(
                "SELECT id, recepcion_id, huella FROM com_devolucion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new Existente(l.GetGuid(0), l.GetGuid(1), l.GetString(2)), ct,
                ("@id", devolucionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).SingleOrDefault();
            if (existente is not null)
            {
                return existente.RecepcionId == recepcionId && existente.Huella == Huella(datos)
                    ? await ObtenerPorIdAsync(sesion, devolucionId, ct)
                    : Resultado.Fallo<DevolucionDto>(ErroresCompras.DevolucionYaRegistrada(devolucionId));
            }
        }

        if (recepcion.Tipo != "recepcion")
        {
            return Resultado.Fallo<DevolucionDto>(ErroresCompras.DevolucionRecepcionNoValida());
        }

        if (datos.Lineas is not { Count: > 0 })
        {
            return errores.Count > 0 ? Resultado.Fallo<DevolucionDto>(ErroresCompras.DatosInvalidos(errores)) : Resultado.Fallo<DevolucionDto>(ErroresCompras.DevolucionSinLineas());
        }

        var motivoId = Validacion.Identificador("motivoId", datos.MotivoId, errores);
        if (motivoId != Guid.Empty && !await motivos.ExisteActivoDeTipoAsync(sesion.EmpresaId, motivoId, TipoDeMotivo, ct))
        {
            errores.Add(new DetalleError("motivoId", "No es un motivo activo del tipo devolucionProveedor del catálogo."));
        }

        var observaciones = Validacion.Observaciones("observaciones", datos.Observaciones, 1000, errores);
        var originales = await LineasDeRecepcionBase.OriginalesAsync(sql, sesion, recepcionId, ct);
        var acumulados = await LineasDeRecepcionBase.AcumuladosAsync(sql, sesion, [.. originales.Select(o => o.Id)], ct);
        var pedidas = new List<Pedida>();
        for (var i = 0; i < datos.Lineas.Count; i++)
        {
            var l = datos.Lineas[i];
            var lineaId = Validacion.Identificador($"lineas[{i}].devolucionLineaId", l.DevolucionLineaId, errores);
            var recLineaId = Validacion.Identificador($"lineas[{i}].recepcionLineaId", l.RecepcionLineaId, errores);
            var cantidad = Validacion.CantidadPositiva($"lineas[{i}].cantidad", l.Cantidad, errores);
            if (l.Origen is not ("vendible" or "danada"))
            {
                errores.Add(new DetalleError($"lineas[{i}].origen", "Debe ser vendible o danada."));
            }

            var linea = originales.FirstOrDefault(o => o.Id == recLineaId);
            if (recLineaId != Guid.Empty && linea is null)
            {
                errores.Add(new DetalleError($"lineas[{i}].recepcionLineaId", "No es una línea de esa recepción."));
            }

            if (errores.Count == 0 && linea is not null)
            {
                var danada = l.Origen == "danada";
                var almacen = l.AlmacenId ?? (danada ? linea.AlmacenDanados : linea.AlmacenId);
                pedidas.Add(new Pedida(lineaId, linea, danada, cantidad, almacen ?? Guid.Empty));
            }
        }

        if (errores.Count == 0 && (pedidas.Select(p => p.DevolucionLineaId).Distinct().Count() != pedidas.Count))
        {
            errores.Add(new DetalleError("lineas", "Una línea de la devolución viene repetida."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<DevolucionDto>(ErroresCompras.DatosInvalidos(errores));
        }

        // BR-COM-003: por línea y origen, lo pedido no pasa de lo recibido (o dañado) menos lo corregido y lo devuelto. Se mide con la compra bloqueada.
        var topes = new List<(Guid, decimal, decimal, decimal)>();
        foreach (var grupo in pedidas.GroupBy(p => (p.Linea.Id, p.Danada)))
        {
            var linea = grupo.First().Linea;
            var a = acumulados[linea.Id];
            var danada = grupo.Key.Danada;
            var recibida = danada ? linea.Danada + a.CorregidaDanada : linea.Recibida + a.CorregidaRecibida;
            var devuelta = danada ? a.DevueltaDanada : a.DevueltaVendible;

            // Lo dañado que no entró a un almacén (com.danados_destino = soloDiferencia) no tiene existencia que devolver.
            var devolvible = danada && linea.MovimientoDanados is null ? 0m : Math.Max(0m, recibida - devuelta);
            if (grupo.Sum(p => p.Cantidad) > devolvible)
            {
                topes.Add((linea.Id, recibida, devuelta, devolvible));
            }
        }

        if (topes.Count > 0)
        {
            return Resultado.Fallo<DevolucionDto>(ErroresCompras.TopeDeDevolucion(topes));
        }

        foreach (var almacen in pedidas.Select(p => p.AlmacenId).Distinct())
        {
            if (await almacenes.ObtenerAsync(almacen, ct) is not { Activo: true })
            {
                return Resultado.Fallo<DevolucionDto>(ErroresCompras.AlmacenNoValido("almacenId", "No es un almacén activo de esta sucursal."));
            }
        }

        // INV: una sola llamada. Toda salida va al costo promedio vigente; sin existencia no sale y COM no ofrece autorización de negativo.
        var salidas = pedidas
            .Select(p => new SalidaDeInventario(new OrigenDocumento(OrigenesDeCompras.LineaDeDevolucion, devolucionId, p.DevolucionLineaId), TiposDeMovimientoCompra.SalidaDevolucionProveedor, p.Linea.ConceptoId, p.AlmacenId, p.Cantidad, PermiteNegativo: false))
            .ToList();
        var salida = await inv.RegistrarSalidasAsync(salidas, ct);
        if (!salida.EsCorrecto)
        {
            return Resultado.Fallo<DevolucionDto>(await TraducirAsync(salida.Error!, pedidas, inventario, ct));
        }

        var folio = await folios.SiguienteAsync(sesion.SucursalId, FoliosDeCompras.Devolucion, ct);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<DevolucionDto>(folio.Error!);
        }

        var actor = Actor.De(sesion);
        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            "INSERT INTO com_devolucion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, recepcion_id, motivo_id, observaciones, huella, " + Utiles.ColumnasDeCreacion + ") "
            + "VALUES (@id, @e, @s, @fs, @fn, @folio, @r, @mot, @obs, @h, " + Utiles.ValoresDeCreacion + ")",
            ct,
            Utiles.Origen(actor, ahora).Con(
                ("@id", devolucionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@fs", folio.Valor.Prefijo), ("@fn", folio.Valor.Numero), ("@folio", folio.Valor.Texto), ("@r", recepcionId),
                ("@mot", motivoId), ("@obs", observaciones), ("@h", Huella(datos))));
        var lineasDelEvento = new List<object>();
        var importeTotal = 0m;
        for (var i = 0; i < pedidas.Count; i++)
        {
            var p = pedidas[i];
            var m = salida.Valor[i];
            var importe = ReglasDeCompra.ImporteDeLinea(p.Cantidad, p.Linea.Costo);
            importeTotal += importe;
            try
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO com_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, recepcion_linea_id, origen, cantidad, almacen_id, movimiento_id, costo_unitario, costo_recepcion, creado_en) "
                    + "VALUES (@id, @e, @s, @d, @rl, @o, @c, @a, @m, @k, @kr, @ahora)",
                    ct,
                    ("@id", p.DevolucionLineaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@d", devolucionId), ("@rl", p.Linea.Id), ("@o", p.Danada ? "danada" : "vendible"), ("@c", p.Cantidad),
                    ("@a", p.AlmacenId), ("@m", m.MovimientoId), ("@k", m.CostoUnitario), ("@kr", p.Linea.Costo), ("@ahora", ahora));
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                return Resultado.Fallo<DevolucionDto>(ErroresCompras.LineaYaUsada($"lineas[{i}].devolucionLineaId"));
            }
            lineasDelEvento.Add(new
            {
                devolucionLineaId = p.DevolucionLineaId,
                recepcionLineaId = p.Linea.Id,
                conceptoId = p.Linea.ConceptoId,
                origen = p.Danada ? "danada" : "vendible",
                cantidad = p.Cantidad,
                almacenId = p.AlmacenId,
                movimientoId = m.MovimientoId,
                costoUnitario = m.CostoUnitario,
                costoRecepcion = p.Linea.Costo,
                importeAFavor = importe,
            });
        }

        await registro.BitacoraAsync(
            "com_devolucion", devolucionId, "registrar", null,
            new Dictionary<string, object?>
            {
                ["folio"] = folio.Valor.Texto,
                ["recepcionId"] = recepcionId,
                ["compraId"] = compra.Id,
                ["motivoId"] = motivoId,
                ["lineas"] = pedidas.Count,
                ["piezas"] = pedidas.Sum(p => p.Cantidad),
            },
            ct);
        await registro.EventoAsync(
            actor, EventosDeCompras.DevolucionRegistrada,
            new
            {
                devolucionId,
                folio = folio.Valor.Texto,
                folioSerie = folio.Valor.Prefijo,
                folioNumero = folio.Valor.Numero,
                recepcionId,
                compraId = compra.Id,
                proveedorId = compra.ProveedorId,
                motivoId,
                importeAFavor = importeTotal,
                creadoEn = ahora,
                lineas = lineasDelEvento,
            },
            ct);
        return await ObtenerPorIdAsync(sesion, devolucionId, ct);
    }

    /// <summary>BR-INV-006 es «no hay existencia»: se dice con la línea y el disponible, y sin ofrecer la autorización de negativo.</summary>
    private static async Task<ErrorRegla> TraducirAsync(ErrorRegla error, IReadOnlyList<Pedida> pedidas, IExistencias inventario, CancellationToken ct)
    {
        if (error.Codigo != "BR-INV-006")
        {
            return error;
        }

        foreach (var p in pedidas)
        {
            var e = await inventario.ConsultarAsync(p.Linea.ConceptoId, p.AlmacenId, ct);
            if (e.EsCorrecto && e.Valor.Disponible < pedidas.Where(x => x.Linea.ConceptoId == p.Linea.ConceptoId && x.AlmacenId == p.AlmacenId).Sum(x => x.Cantidad))
            {
                return ErroresCompras.SinExistenciaParaDevolver(e.Valor.Disponible, p.Linea.Id);
            }
        }

        return ErroresCompras.SinExistenciaParaDevolver(error.Datos is { } d && d.TryGetValue("disponible", out var v) && v is decimal disp ? disp : 0m, null);
    }

    // ---- lecturas ----

    private sealed record Fila(Guid Id, string Folio, Guid RecepcionId, string RecepcionFolio, Guid CompraId, Guid ProveedorId, Guid CreadoPor, DateTimeOffset CreadoEn);

    private const string Seleccion =
        "SELECT d.id, d.folio, d.recepcion_id, r.folio, r.compra_id, c.proveedor_id, d.creado_por, d.creado_en FROM com_devolucion d JOIN com_recepcion r ON r.id = d.recepcion_id "
        + "JOIN com_compra c ON c.id = r.compra_id ";

    private static Fila Mapa(DbDataReader l) => new(l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetString(3), l.GetGuid(4), l.GetGuid(5), l.GetGuid(6), ComandosSql.Fecha(l, 7));

    private async Task<IReadOnlyList<DevolucionDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<Fila> filas, CancellationToken ct)
    {
        if (filas.Count == 0)
        {
            return [];
        }

        var ids = filas.Select(f => f.Id).ToList();
        var lineas = await sql.ListarAsync(
            "SELECT devolucion_id, id, recepcion_linea_id, cantidad, movimiento_id, costo_unitario, costo_recepcion FROM com_devolucion_linea WHERE empresa_id = @e AND sucursal_id = @s AND devolucion_id IN ("
            + Utiles.Parametros("@d", ids.Count) + ") ORDER BY creado_en, id",
            l => (Devolucion: l.GetGuid(0), Id: l.GetGuid(1), Recepcion: l.GetGuid(2), Cantidad: l.GetDecimal(3), Movimiento: l.GetGuid(4), Costo: l.GetDecimal(5), CostoRecepcion: l.GetDecimal(6)), ct,
            [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((id, i) => ("@d" + i, (object?)id))]);
        var personas = await usuarios.ObtenerAsync(filas.Select(f => f.CreadoPor).Distinct(), ct);
        var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
        var proveedores = new Dictionary<Guid, PersonaDto>();
        foreach (var id in filas.Select(f => f.ProveedorId).Distinct())
        {
            proveedores[id] = new PersonaDto(id, (await terceros.ObtenerAsync(sesion.EmpresaId, id, ct))?.Nombre ?? string.Empty);
        }

        return
        [
            .. filas.Select(f =>
            {
                var propias = lineas.Where(l => l.Devolucion == f.Id).ToList();
                return new DevolucionDto(
                    f.Id, f.Folio, f.RecepcionId, f.RecepcionFolio, f.CompraId, proveedores[f.ProveedorId],
                    [.. propias.Select(l => new LineaDeDevolucionDto(l.Id, l.Recepcion, l.Cantidad, l.Movimiento, verCosto ? l.Costo : null, verCosto ? ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.CostoRecepcion) : null))],
                    verCosto ? propias.Sum(l => ReglasDeCompra.ImporteDeLinea(l.Cantidad, l.CostoRecepcion)) : null, Utiles.Persona(personas, f.CreadoPor), f.CreadoEn);
            }),
        ];
    }

    internal async Task<Resultado<DevolucionDto>> ObtenerPorIdAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(Seleccion + "WHERE d.id = @id AND d.empresa_id = @e AND d.sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<DevolucionDto>(ErroresCompras.NoExiste()) : Resultado.Correcto((await ComoDtosAsync(sesion, [f], ct)).Single());
    }

    public async Task<Resultado<DevolucionDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return await permisos.TieneAsync(PermisosDeCompras.DevolucionRegistrar, ct) ? await ObtenerPorIdAsync(sesion, id, ct) : Resultado.Fallo<DevolucionDto>(ErroresCompras.PermisoDenegado());
    }

    public async Task<Resultado<PaginaDeDatos<DevolucionDto>>> ListarAsync(SesionActual sesion, FiltroDeDevoluciones filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await permisos.TieneAsync(PermisosDeCompras.DevolucionRegistrar, ct))
        {
            return Resultado.Fallo<PaginaDeDatos<DevolucionDto>>(ErroresCompras.PermisoDenegado());
        }

        const string Filtro = "WHERE d.empresa_id = @e AND d.sucursal_id = @s AND (@p IS NULL OR c.proveedor_id = @p) AND (@desde IS NULL OR d.creado_en >= @desde) AND (@hasta IS NULL OR d.creado_en <= @hasta) ";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@p", filtro.ProveedorId), ("@desde", filtro.Desde is { } a ? Utiles.Truncar(a) : null), ("@hasta", filtro.Hasta is { } b ? Utiles.Truncar(b) : null)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM com_devolucion d JOIN com_recepcion r ON r.id = d.recepcion_id JOIN com_compra c ON c.id = r.compra_id " + Filtro, ct, p);
        var filas = await sql.ListarAsync(Seleccion + Filtro + "ORDER BY d.creado_en DESC, d.id DESC LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<DevolucionDto>(await ComoDtosAsync(sesion, filas, ct), pagina.Pagina, pagina.Tamano, total));
    }
}
