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

namespace Plataforma.Compras.Aplicacion;

public sealed record LineaDeRecepcionNueva(Guid? RecepcionLineaId, Guid? CompraLineaId, decimal? CantidadRecibida, decimal? CantidadDanada, Guid? AlmacenDanadosId);

/// <summary><see cref="AutorizacionId"/> viaja en la raíz: una autorización por recepción, ligada a la huella de las líneas excedidas (DEC-145 punto 1).</summary>
public sealed record PeticionDeRecepcion(Guid? RecepcionId, Guid? AlmacenId, string? Observaciones, IReadOnlyList<LineaDeRecepcionNueva>? Lineas, Guid? AutorizacionId = null);

public sealed record ReferenciaDeDocumento(Guid Id, string Folio);

public sealed record LineaDeRecepcionDto(
    Guid RecepcionLineaId, Guid CompraLineaId, Guid ConceptoId, string Codigo, string Nombre, decimal CantidadRecibida, decimal CantidadDanada, decimal RecibidaAcumulada, decimal Pendiente, decimal Exceso,
    Guid? MovimientoId, Guid? MovimientoDanadosId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? RecepcionLineaOrigenId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoPromedioResultante,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoUnitario);

public sealed record RecepcionDto(
    Guid Id, string Folio, Guid CompraId, string CompraFolio, string EstadoCompra, string Tipo, Guid AlmacenId, string? Observaciones, IReadOnlyList<LineaDeRecepcionDto> Lineas,
    IReadOnlyList<ReferenciaDeDocumento> Correcciones,
    IReadOnlyList<ReferenciaDeDocumento> Devoluciones,
    PersonaDto CreadoPor, DateTimeOffset CreadoEn, int Version);

/// <summary>
/// Recepción de una compra (SPEC-COM-001 §5.1, BR-COM-002, BR-COM-005; AC-COM-01, AC-INV-09). Orden de bloqueo: la fila de la compra (quien llama), después INV (costo y saldo por identificador, dentro de
/// <c>RegistrarEntradas</c>), el folio y las inserciones. Nada se decide con datos leídos antes de bloquear la compra: lo recibido acumulado, el exceso y el estado se calculan con ella bloqueada. Una recepción
/// no se edita ni se borra. Repetir el identificador con el mismo contenido devuelve lo guardado; con otro, 409.
/// </summary>
public sealed class RecibirCompras(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, IUsuarios usuarios, IPermisos permisos, IParametros parametros, IAutorizaciones autorizaciones, FoliosDeCompras folios,
    IIntegracionOpcional<IMovimientosPorDocumento> movimientos, IIntegracionOpcional<IExistencias> existencias, IIntegracionOpcional<IAlmacenes> almacenesDeInv, RegistroDeCambios registro, IGeneradorIdentificador identificadores, IReloj reloj)
{
    private sealed record Existente(Guid Id, Guid CompraId, string Huella);

    private sealed record Linea(Guid RecepcionLineaId, Guid CompraLineaId, LineaDeCompraFila DeCompra, decimal Recibida, decimal Danada, Guid? AlmacenDanados);

    private static string Huella(PeticionDeRecepcion d) =>
        Utiles.Huella(
            "recepcion|" + d.RecepcionId + "|" + d.AlmacenId + "|" + (d.Observaciones?.Trim() ?? string.Empty) + "|"
            + string.Join(';', (d.Lineas ?? []).Select(l => $"{l.RecepcionLineaId}:{l.CompraLineaId}:{(l.CantidadRecibida is { } r ? Utiles.Texto(r) : "-")}:{(l.CantidadDanada is { } x ? Utiles.Texto(x) : "-")}:{l.AlmacenDanadosId}")));

    /// <summary>Con la compra ya bloqueada por quien llama: valida, autoriza, mueve el inventario y guarda la recepción.</summary>
    internal async Task<Resultado<RecepcionDto>> AplicarAsync(
        SesionActual sesion, CompraFila compra, IReadOnlyList<LineaDeCompraFila> lineasDeCompra, PeticionDeRecepcion datos, Guid? autorizacionDeLaRaiz, CancellationToken ct)
    {
        var inv = await movimientos.ObtenerAsync(ct);
        var inventario = await existencias.ObtenerAsync(ct);
        var almacenesInv = await almacenesDeInv.ObtenerAsync(ct);
        if (inv is null || inventario is null || almacenesInv is null)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.InventariosNoDisponible());
        }

        var errores = new List<DetalleError>();
        var recepcionId = Validacion.Identificador("recepcionId", datos.RecepcionId, errores);
        if (recepcionId != Guid.Empty)
        {
            var huella = Huella(datos);
            var existente = (await sql.ListarAsync(
                "SELECT id, compra_id, huella FROM com_recepcion WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", l => new Existente(l.GetGuid(0), l.GetGuid(1), l.GetString(2)), ct,
                ("@id", recepcionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))).SingleOrDefault();
            if (existente is not null)
            {
                return existente.CompraId == compra.Id && existente.Huella == huella
                    ? await ObtenerPorIdAsync(sesion, recepcionId, ct)
                    : Resultado.Fallo<RecepcionDto>(ErroresCompras.RecepcionYaRegistrada(recepcionId));
            }
        }

        if (compra.Estado is not (ReglasDeCompra.Registrada or ReglasDeCompra.Parcial))
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.CompraNoAdmiteRecepcion(compra.Estado));
        }

        if (datos.Lineas is not { Count: > 0 })
        {
            return errores.Count > 0 ? Resultado.Fallo<RecepcionDto>(ErroresCompras.DatosInvalidos(errores)) : Resultado.Fallo<RecepcionDto>(ErroresCompras.RecepcionSinLineas());
        }

        var observaciones = Validacion.Observaciones("observaciones", datos.Observaciones, 1000, errores);
        var lineas = new List<Linea>();
        var ajena = false;
        for (var i = 0; i < datos.Lineas.Count; i++)
        {
            var l = datos.Lineas[i];
            var lineaId = Validacion.Identificador($"lineas[{i}].recepcionLineaId", l.RecepcionLineaId, errores);
            var compraLineaId = Validacion.Identificador($"lineas[{i}].compraLineaId", l.CompraLineaId, errores);
            var recibida = Validacion.CantidadNoNegativa($"lineas[{i}].cantidadRecibida", l.CantidadRecibida ?? 0m, errores);
            var danada = Validacion.CantidadNoNegativa($"lineas[{i}].cantidadDanada", l.CantidadDanada ?? 0m, errores);
            if (recibida == 0m && danada == 0m && errores.Count == 0)
            {
                errores.Add(new DetalleError($"lineas[{i}].cantidadRecibida", "La línea necesita una cantidad recibida o dañada mayor que cero."));
            }

            var deCompra = lineasDeCompra.FirstOrDefault(c => c.Id == compraLineaId);
            if (compraLineaId != Guid.Empty && deCompra is null)
            {
                ajena = true;
            }

            if (deCompra is not null && lineaId != Guid.Empty)
            {
                lineas.Add(new Linea(lineaId, compraLineaId, deCompra, recibida, danada, l.AlmacenDanadosId));
            }
        }

        if (lineas.Select(l => l.CompraLineaId).Distinct().Count() != lineas.Count || lineas.Select(l => l.RecepcionLineaId).Distinct().Count() != lineas.Count)
        {
            errores.Add(new DetalleError("lineas", "Una línea de la compra o de la recepción viene repetida."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.DatosInvalidos(errores));
        }

        if (ajena)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.LineaAjena("lineas"));
        }

        // Destino de lo vendible: el de la recepción, el de la compra y, si nadie lo indica, el único almacén vendible de la sucursal.
        var almacenId = datos.AlmacenId ?? compra.AlmacenId ?? await almacenesInv.UnicoVendibleAsync(ct);
        if (almacenId is null)
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.AlmacenNoDefinido("La recepción no indica el almacén, la compra tampoco y no hay un solo almacén vendible."));
        }

        var danados = await parametros.ObtenerAsync(ParametrosDeCompras.DanadosDestino, ct);
        var danadosANoVendible = danados.EsCorrecto && danados.Valor.Valor == "noVendible";
        Guid? almacenDeDanadosPorOmision = null;
        if (danadosANoVendible && await parametros.ObtenerAsync(ParametrosDeCompras.AlmacenDanados, ct) is { EsCorrecto: true } pa && Guid.TryParse(pa.Valor.Valor, out var porOmision))
        {
            almacenDeDanadosPorOmision = porOmision;
        }

        // §5.1, efectos 4: sin destino en la línea ni en el parámetro, el único almacén no vendible activo.
        if (danadosANoVendible && almacenDeDanadosPorOmision is null && lineas.Any(l => l.Danada > 0m && l.AlmacenDanados is null))
        {
            almacenDeDanadosPorOmision = await almacenesInv.UnicoNoVendibleAsync(ct);
        }

        var destinoDeDanados = new Dictionary<Guid, Guid>();
        foreach (var l in lineas.Where(l => l.Danada > 0m && danadosANoVendible))
        {
            if ((l.AlmacenDanados ?? almacenDeDanadosPorOmision) is not { } d)
            {
                return Resultado.Fallo<RecepcionDto>(ErroresCompras.AlmacenNoDefinido("Lo dañado va a un almacén no vendible, no se indicó cuál y no hay un solo almacén no vendible."));
            }

            destinoDeDanados[l.RecepcionLineaId] = d;
        }

        // Los almacenes deben ser de la sucursal y estar activos; el de lo dañado, además, no vendible (com.danados_destino = noVendible).
        var almacenDeDestino = await almacenesInv.ObtenerAsync(almacenId.Value, ct);
        if (almacenDeDestino is not { Activo: true })
        {
            return Resultado.Fallo<RecepcionDto>(ErroresCompras.AlmacenNoValido("almacenId", "No es un almacén activo de esta sucursal."));
        }

        foreach (var d in destinoDeDanados.Values.Distinct())
        {
            var almacenDeDanados = await almacenesInv.ObtenerAsync(d, ct);
            if (almacenDeDanados is not { Activo: true, Vendible: false })
            {
                return Resultado.Fallo<RecepcionDto>(ErroresCompras.AlmacenNoValido("almacenDanadosId", "Lo dañado va a un almacén activo de esta sucursal que no sea vendible."));
            }
        }

        // Lo recibido acumulado se lee con la compra ya bloqueada: dos recepciones a la vez se serializan aquí y la segunda ve lo de la primera.
        var (acumuladas, danadasAcumuladas) = await AcumuladasAsync(sesion, [.. lineasDeCompra.Select(l => l.Id)], ct);
        var porcentaje = await parametros.ObtenerAsync(ParametrosDeCompras.ToleranciaRecepcion, ct) is { EsCorrecto: true } pt ? pt.Valor.Numero : 0m;
        var calculo = lineas.Select(l =>
        {
            var previa = acumuladas.GetValueOrDefault(l.CompraLineaId);
            var danadaPrevia = danadasAcumuladas.GetValueOrDefault(l.CompraLineaId);
            // C-02: lo dañado solo tiene tope cuando entra a inventario; como diferencia anotada no mueve existencia ni costo.
            var exceso = danadosANoVendible
                ? ReglasDeCompra.ExcesoConDanadosEnInventario(l.DeCompra.Cantidad, previa, danadaPrevia, l.Recibida, l.Danada)
                : ReglasDeCompra.Exceso(l.DeCompra.Cantidad, previa, l.Recibida);
            var tolerancia = ReglasDeCompra.ToleranciaEnPiezas(l.DeCompra.Cantidad, porcentaje);
            return (Linea: l, Previa: previa, DanadaPrevia: danadaPrevia, Exceso: exceso, Tolerancia: tolerancia, Excedida: exceso > tolerancia);
        }).ToList();

        Guid? autorizacionId = null;
        var excedidas = calculo.Where(c => c.Excedida).ToList();
        if (excedidas.Count > 0)
        {
            // El almacén ya resuelto (DEC-217): omitirlo o mandarlo explícito da la misma huella; cambiar de almacén pide otra autorización.
            var huellaDeExcedidas = $"{almacenId.Value}|" + string.Join(';', excedidas.OrderBy(c => c.Linea.CompraLineaId).Select(c =>
                $"{c.Linea.CompraLineaId}:{Utiles.Texto(c.Linea.Recibida)}:{Utiles.Texto(c.Exceso)}:{Utiles.Texto(c.Previa)}"
                + (danadosANoVendible ? $":{Utiles.Texto(c.Linea.Danada)}:{Utiles.Texto(c.DanadaPrevia)}:{(destinoDeDanados.TryGetValue(c.Linea.RecepcionLineaId, out var a) ? a : null)}" : string.Empty)));
            var documento = Utiles.IdentificadorDe("com.recepcion|" + recepcionId + "|" + huellaDeExcedidas);
            var detalles = await DetallesDeExcedente.ArmarAsync(conceptos, sesion.EmpresaId, compra.Folio, excedidas.Select(c => (c.Linea.DeCompra.ConceptoId, c.Exceso)), ct);
            // El título dice de dónde sale el exceso: si las buenas solas no pasan de lo pendiente, es por lo dañado (C-02).
            var titulo = excedidas.All(c => ReglasDeCompra.Exceso(c.Linea.DeCompra.Cantidad, c.Previa, c.Linea.Recibida) == 0m)
                ? "Recibir de más por mercancía dañada"
                : "Recibir más de lo comprado";
            var autorizada = await autorizaciones.ExigirAsync(
                new PeticionDeAutorizacion(
                    PermisosDeCompras.RecepcionAutorizar, "com.recepcion", documento, excedidas.Sum(c => c.Exceso), UnidadDeValor.Cantidad, excedidas.Sum(c => c.Tolerancia), true,
                    autorizacionDeLaRaiz ?? datos.AutorizacionId, null, titulo, detalles),
                ct);
            if (!autorizada.EsCorrecto)
            {
                return Resultado.Fallo<RecepcionDto>(autorizada.Error!);
            }

            autorizacionId = autorizada.Valor;
        }

        // INV: una sola llamada para toda la recepción; bloquea inv_costo y luego inv_saldo, por identificador. El costo es el de la línea de la compra.
        var entradas = new List<EntradaDeInventario>();
        foreach (var l in lineas)
        {
            if (l.Recibida > 0m)
            {
                entradas.Add(new EntradaDeInventario(new OrigenDocumento(OrigenesDeCompras.LineaDeRecepcion, recepcionId, l.RecepcionLineaId), TiposDeMovimientoCompra.EntradaCompra, l.DeCompra.ConceptoId, almacenId.Value, l.Recibida, l.DeCompra.Costo));
            }

            if (l.Danada > 0m && destinoDeDanados.TryGetValue(l.RecepcionLineaId, out var destino))
            {
                entradas.Add(new EntradaDeInventario(new OrigenDocumento(OrigenesDeCompras.LineaDeRecepcionDanada, recepcionId, l.RecepcionLineaId), TiposDeMovimientoCompra.EntradaCompra, l.DeCompra.ConceptoId, destino, l.Danada, l.DeCompra.Costo));
            }
        }

        var movimientosPorLinea = new Dictionary<(Guid Linea, bool Danada), Guid>();
        var promedios = new Dictionary<Guid, decimal?>();
        if (entradas.Count > 0)
        {
            var registradas = await inv.RegistrarEntradasAsync(entradas, ct);
            if (!registradas.EsCorrecto)
            {
                return Resultado.Fallo<RecepcionDto>(registradas.Error!);
            }

            for (var i = 0; i < entradas.Count; i++)
            {
                movimientosPorLinea[(entradas[i].Origen.LineaId, entradas[i].Origen.Tipo == OrigenesDeCompras.LineaDeRecepcionDanada)] = registradas.Valor[i].MovimientoId;
                if (entradas[i].Origen.Tipo == OrigenesDeCompras.LineaDeRecepcion)
                {
                    // El promedio que dejó esa entrada (INV ya lo calculó bajo bloqueo), no el final de la recepción.
                    promedios[entradas[i].Origen.LineaId] = registradas.Valor[i].CostoPromedioResultante;
                }
            }
        }

        var folio = await folios.SiguienteAsync(sesion.SucursalId, FoliosDeCompras.Recepcion, ct);
        if (!folio.EsCorrecto)
        {
            return Resultado.Fallo<RecepcionDto>(folio.Error!);
        }

        var actor = Actor.De(sesion);
        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            "INSERT INTO com_recepcion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, compra_id, tipo, almacen_id, observaciones, autorizacion_id, huella, " + Utiles.ColumnasDeCreacion + ") "
            + "VALUES (@id, @e, @s, @fs, @fn, @folio, @c, 'recepcion', @a, @obs, @aut, @h, " + Utiles.ValoresDeCreacion + ")",
            ct,
            Utiles.Origen(actor, ahora).Con(
                ("@id", recepcionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@fs", folio.Valor.Prefijo), ("@fn", folio.Valor.Numero), ("@folio", folio.Valor.Texto), ("@c", compra.Id), ("@a", almacenId),
                ("@obs", observaciones), ("@aut", autorizacionId), ("@h", Huella(datos))));
        var historial = new Dictionary<Guid, Guid>();
        foreach (var c in calculo)
        {
            var l = c.Linea;
            var acumulada = c.Previa + l.Recibida;
            try
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO com_recepcion_linea (id, empresa_id, sucursal_id, recepcion_id, compra_linea_id, cantidad_recibida, cantidad_danada, costo_unitario, movimiento_id, movimiento_danados_id, almacen_danados_id, exceso, "
                    + "acumulada_resultante, costo_promedio_resultante, autorizacion_id, creado_en) VALUES (@id, @e, @s, @r, @cl, @rec, @dan, @k, @m, @md, @ad, @x, @acu, @prom, @aut, @ahora)",
                    ct,
                    ("@id", l.RecepcionLineaId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@r", recepcionId), ("@cl", l.CompraLineaId), ("@rec", l.Recibida), ("@dan", l.Danada), ("@k", l.DeCompra.Costo),
                    ("@m", movimientosPorLinea.TryGetValue((l.RecepcionLineaId, false), out var m) ? m : null), ("@md", movimientosPorLinea.TryGetValue((l.RecepcionLineaId, true), out var md) ? md : null),
                    ("@ad", destinoDeDanados.TryGetValue(l.RecepcionLineaId, out var ad) ? ad : null), ("@x", c.Exceso), ("@acu", acumulada), ("@prom", promedios.GetValueOrDefault(l.RecepcionLineaId)),
                    ("@aut", c.Excedida ? autorizacionId : null), ("@ahora", ahora));
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                return Resultado.Fallo<RecepcionDto>(ErroresCompras.LineaYaUsada($"lineas[{lineas.IndexOf(l)}].recepcionLineaId"));
            }
            if (l.Recibida > 0m)
            {
                var historialId = identificadores.Nuevo();
                historial[l.RecepcionLineaId] = historialId;
                _ = await sql.EjecutarAsync(
                    "INSERT INTO com_costo_historial (id, empresa_id, sucursal_id, proveedor_id, concepto_id, costo_unitario, recepcion_linea_id, corregido, creado_en) VALUES (@id, @e, @s, @p, @c, @k, @rl, 0, @ahora)", ct,
                    ("@id", historialId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@p", compra.ProveedorId), ("@c", l.DeCompra.ConceptoId), ("@k", l.DeCompra.Costo), ("@rl", l.RecepcionLineaId), ("@ahora", ahora));
            }
        }

        var nuevas = new Dictionary<Guid, decimal>(acumuladas);
        foreach (var c in calculo)
        {
            nuevas[c.Linea.CompraLineaId] = c.Previa + c.Linea.Recibida;
        }

        var pendientes = lineasDeCompra.Select(c => ReglasDeCompra.Pendiente(c.Cantidad, nuevas.GetValueOrDefault(c.Id))).ToList();
        var estado = ReglasDeCompra.EstadoDerivado(true, pendientes);
        _ = await sql.EjecutarAsync(
            "UPDATE com_compra SET estado = @est, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@est", estado), ("@id", compra.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        var versionDeCompra = compra.Version + 1;

        await registro.BitacoraAsync(
            "com_recepcion", recepcionId, "registrar", null,
            new Dictionary<string, object?>
            {
                ["folio"] = folio.Valor.Texto,
                ["compraId"] = compra.Id,
                ["almacenId"] = almacenId,
                ["lineas"] = lineas.Count,
                ["piezasRecibidas"] = lineas.Sum(l => l.Recibida),
                ["piezasDanadas"] = lineas.Sum(l => l.Danada),
                ["excesoAutorizado"] = excedidas.Sum(c => c.Exceso),
                ["estadoCompra"] = estado,
            },
            ct, autorizacionId);
        await registro.BitacoraAsync("com_compra", compra.Id, "recibir", new Dictionary<string, object?> { ["estado"] = compra.Estado }, new Dictionary<string, object?> { ["estado"] = estado, ["recepcion"] = folio.Valor.Texto }, ct);
        await registro.EventoAsync(
            actor, EventosDeCompras.RecepcionRegistrada,
            new
            {
                recepcionId,
                folio = folio.Valor.Texto,
                folioSerie = folio.Valor.Prefijo,
                folioNumero = folio.Valor.Numero,
                tipo = "recepcion",
                compraId = compra.Id,
                proveedorId = compra.ProveedorId,
                documentoProveedor = compra.DocumentoProveedor,
                almacenId,
                observaciones,
                importeRecibido = lineas.Sum(l => ReglasDeCompra.ImporteDeLinea(l.Recibida, l.DeCompra.Costo)),
                creadoEn = ahora,
                lineas = calculo.Select(c => new
                {
                    recepcionLineaId = c.Linea.RecepcionLineaId,
                    compraLineaId = c.Linea.CompraLineaId,
                    conceptoId = c.Linea.DeCompra.ConceptoId,
                    cantidadRecibida = c.Linea.Recibida,
                    cantidadDanada = c.Linea.Danada,
                    costoUnitario = c.Linea.DeCompra.Costo,
                    movimientoId = movimientosPorLinea.TryGetValue((c.Linea.RecepcionLineaId, false), out var m1) ? m1 : (Guid?)null,
                    movimientoDanadosId = movimientosPorLinea.TryGetValue((c.Linea.RecepcionLineaId, true), out var m2) ? m2 : (Guid?)null,
                    exceso = c.Exceso,
                    autorizacionId = c.Excedida ? autorizacionId : null,
                    costoHistorialId = historial.TryGetValue(c.Linea.RecepcionLineaId, out var h) ? h : (Guid?)null,
                }),
                compra = new { estado, version = versionDeCompra },
            },
            ct);
        return await ObtenerPorIdAsync(sesion, recepcionId, ct);
    }

    /// <summary>Lo recibido en buen estado por línea de la compra, con las correcciones restadas. Con la compra bloqueada por quien llama.</summary>
    internal async Task<Dictionary<Guid, decimal>> AcumuladasDeCompraAsync(SesionActual sesion, Guid compraId, CancellationToken ct) =>
        (await AcumuladasAsync(sesion, [.. (await ConsultasDeCompra.LineasAsync(sql, sesion, compraId, ct)).Select(l => l.Id)], ct)).Recibidas;

    /// <summary>Lo recibido en buen estado y lo dañado por línea de compra, sumando recepciones y correcciones (estas guardan la diferencia en negativo).</summary>
    private async Task<(Dictionary<Guid, decimal> Recibidas, Dictionary<Guid, decimal> Danadas)> AcumuladasAsync(SesionActual sesion, IReadOnlyList<Guid> lineaIds, CancellationToken ct)
    {
        if (lineaIds.Count == 0)
        {
            return ([], []);
        }

        var filas = await sql.ListarAsync(
            "SELECT compra_linea_id, COALESCE(SUM(cantidad_recibida), 0), COALESCE(SUM(cantidad_danada), 0) FROM com_recepcion_linea WHERE empresa_id = @e AND sucursal_id = @s AND compra_linea_id IN (" + Utiles.Parametros("@l", lineaIds.Count) + ") GROUP BY compra_linea_id",
            l => (Linea: l.GetGuid(0), Recibida: l.GetDecimal(1), Danada: l.GetDecimal(2)), ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. lineaIds.Select((id, i) => ("@l" + i, (object?)id))]);
        return (filas.ToDictionary(f => f.Linea, f => f.Recibida), filas.ToDictionary(f => f.Linea, f => f.Danada));
    }

    // ---- lecturas ----

    private sealed record FilaDeRecepcion(Guid Id, string Folio, Guid CompraId, string CompraFolio, string EstadoCompra, string Tipo, Guid AlmacenId, string? Observaciones, Guid CreadoPor, DateTimeOffset CreadoEn, int VersionDeCompra);

    private sealed record FilaDeLinea(Guid Id, Guid RecepcionId, Guid CompraLineaId, Guid ConceptoId, decimal CantidadCompra, decimal Recibida, decimal Danada, decimal Costo, Guid? Movimiento, Guid? MovimientoDanados, decimal Exceso, decimal Acumulada, decimal? Promedio, Guid? Origen);

    private const string SeleccionDeRecepcion =
        "SELECT r.id, r.folio, r.compra_id, c.folio, c.estado, r.tipo, r.almacen_id, r.observaciones, r.creado_por, r.creado_en, c.version FROM com_recepcion r JOIN com_compra c ON c.id = r.compra_id AND c.empresa_id = r.empresa_id AND c.sucursal_id = r.sucursal_id ";

    private static FilaDeRecepcion MapaDeRecepcion(DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetString(5), l.GetGuid(6), Lectura.TextoONulo(l, 7), l.GetGuid(8), ComandosSql.Fecha(l, 9), l.GetInt32(10));

    private async Task<IReadOnlyList<RecepcionDto>> ComoDtosAsync(SesionActual sesion, IReadOnlyList<FilaDeRecepcion> filas, CancellationToken ct)
    {
        if (filas.Count == 0)
        {
            return [];
        }

        var ids = filas.Select(f => f.Id).ToList();
        var lineas = await sql.ListarAsync(
            "SELECT rl.id, rl.recepcion_id, rl.compra_linea_id, cl.concepto_id, cl.cantidad, rl.cantidad_recibida, rl.cantidad_danada, rl.costo_unitario, rl.movimiento_id, rl.movimiento_danados_id, rl.exceso, rl.acumulada_resultante, rl.costo_promedio_resultante, rl.recepcion_linea_origen_id "
            + "FROM com_recepcion_linea rl JOIN com_compra_linea cl ON cl.id = rl.compra_linea_id AND cl.empresa_id = rl.empresa_id AND cl.sucursal_id = rl.sucursal_id "
            + "WHERE rl.empresa_id = @e AND rl.sucursal_id = @s AND rl.recepcion_id IN (" + Utiles.Parametros("@r", ids.Count) + ") ORDER BY rl.creado_en, rl.id",
            l => new FilaDeLinea(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDecimal(7), Lectura.GuidONulo(l, 8), Lectura.GuidONulo(l, 9), l.GetDecimal(10), l.GetDecimal(11), Lectura.DecimalONulo(l, 12), Lectura.GuidONulo(l, 13)),
            ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((id, i) => ("@r" + i, (object?)id))]);
        var nombres = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.ConceptoId).Distinct()], ct);
        var personas = await usuarios.ObtenerAsync(filas.Select(f => f.CreadoPor).Distinct(), ct);
        var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
        Dictionary<Guid, List<ReferenciaDeDocumento>> correcciones = [];
        Dictionary<Guid, List<ReferenciaDeDocumento>> devoluciones = [];
        foreach (var (origen, id, folio) in await sql.ListarAsync(
            "SELECT corrige_a_id, id, folio FROM com_recepcion WHERE empresa_id = @e AND sucursal_id = @s AND corrige_a_id IN (" + Utiles.Parametros("@r", ids.Count) + ") ORDER BY creado_en, id",
            l => (l.GetGuid(0), l.GetGuid(1), l.GetString(2)), ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((x, i) => ("@r" + i, (object?)x))]))
        {
            (correcciones.TryGetValue(origen, out var lc) ? lc : correcciones[origen] = []).Add(new ReferenciaDeDocumento(id, folio));
        }

        foreach (var (origen, id, folio) in await sql.ListarAsync(
            "SELECT recepcion_id, id, folio FROM com_devolucion WHERE empresa_id = @e AND sucursal_id = @s AND recepcion_id IN (" + Utiles.Parametros("@r", ids.Count) + ") ORDER BY creado_en, id",
            l => (l.GetGuid(0), l.GetGuid(1), l.GetString(2)), ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. ids.Select((x, i) => ("@r" + i, (object?)x))]))
        {
            (devoluciones.TryGetValue(origen, out var ld) ? ld : devoluciones[origen] = []).Add(new ReferenciaDeDocumento(id, folio));
        }

        return
        [
            .. filas.Select(f => new RecepcionDto(
                f.Id, f.Folio, f.CompraId, f.CompraFolio, f.EstadoCompra, f.Tipo, f.AlmacenId, f.Observaciones,
                [.. lineas.Where(l => l.RecepcionId == f.Id && nombres.ContainsKey(l.ConceptoId)).Select(l => new LineaDeRecepcionDto(
                    l.Id, l.CompraLineaId, l.ConceptoId, nombres[l.ConceptoId].Codigo, nombres[l.ConceptoId].Nombre, l.Recibida, l.Danada, l.Acumulada, ReglasDeCompra.Pendiente(l.CantidadCompra, l.Acumulada), l.Exceso,
                    l.Movimiento, l.MovimientoDanados, l.Origen, verCosto ? l.Promedio : null, verCosto ? l.Costo : null))],
                correcciones.GetValueOrDefault(f.Id) ?? [], devoluciones.GetValueOrDefault(f.Id) ?? [],
                Utiles.Persona(personas, f.CreadoPor), f.CreadoEn, f.VersionDeCompra)),
        ];
    }

    internal async Task<Resultado<RecepcionDto>> ObtenerPorIdAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        var f = await sql.PrimeroAsync(SeleccionDeRecepcion + "WHERE r.id = @id AND r.empresa_id = @e AND r.sucursal_id = @s", MapaDeRecepcion, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return f is null ? Resultado.Fallo<RecepcionDto>(ErroresCompras.NoExiste()) : Resultado.Correcto((await ComoDtosAsync(sesion, [f], ct)).Single());
    }

    public async Task<Resultado<RecepcionDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return await permisos.TieneAsync(PermisosDeCompras.RecepcionRegistrar, ct) ? await ObtenerPorIdAsync(sesion, id, ct) : Resultado.Fallo<RecepcionDto>(ErroresCompras.PermisoDenegado());
    }

    public async Task<Resultado<PaginaDeDatos<RecepcionDto>>> ListarDeCompraAsync(SesionActual sesion, Guid compraId, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await permisos.TieneAsync(PermisosDeCompras.RecepcionRegistrar, ct))
        {
            return Resultado.Fallo<PaginaDeDatos<RecepcionDto>>(ErroresCompras.PermisoDenegado());
        }

        if (await sql.ContarAsync("SELECT COUNT(*) FROM com_compra WHERE id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", compraId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
        {
            return Resultado.Fallo<PaginaDeDatos<RecepcionDto>>(ErroresCompras.NoExiste());
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM com_recepcion WHERE compra_id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", compraId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var filas = await sql.ListarAsync(
            SeleccionDeRecepcion + "WHERE r.compra_id = @c AND r.empresa_id = @e AND r.sucursal_id = @s ORDER BY r.creado_en, r.id LIMIT @n OFFSET @o", MapaDeRecepcion, ct,
            ("@c", compraId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@n", pagina.Tamano), ("@o", pagina.Saltar));
        return Resultado.Correcto(new PaginaDeDatos<RecepcionDto>(await ComoDtosAsync(sesion, filas, ct), pagina.Pagina, pagina.Tamano, total));
    }

    /// <summary>Recibir contra una compra existente: bloquea la compra, y con ella bloqueada decide todo lo demás.</summary>
    public Task<Resultado<RecepcionDto>> RecibirAsync(SesionActual sesion, Guid compraId, PeticionDeRecepcion datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                if (!await permisos.TieneAsync(PermisosDeCompras.RecepcionRegistrar, ct))
                {
                    return Resultado.Fallo<RecepcionDto>(ErroresCompras.PermisoDenegado());
                }

                var compra = await ConsultasDeCompra.BloquearAsync(sql, sesion, compraId, ct);
                if (compra is null)
                {
                    return Resultado.Fallo<RecepcionDto>(ErroresCompras.NoExiste());
                }

                var lineas = await ConsultasDeCompra.LineasAsync(sql, sesion, compraId, ct);
                return await AplicarAsync(sesion, compra, lineas, datos, datos.AutorizacionId, ct);
            },
            cancelacion);
    }
}

/// <summary>Detalles de la solicitud de autorización de recibir de más: la compra y los artículos con lo que pasa de lo comprado. Nunca costos.</summary>
internal static class DetallesDeExcedente
{
    private const int Pares = 12;

    public static async Task<IReadOnlyList<DetalleDeAutorizacion>> ArmarAsync(
        IConceptos conceptos, Guid empresaId, string folioDeCompra, IEnumerable<(Guid ConceptoId, decimal Exceso)> lineas, CancellationToken ct, string signo = "+", string etiquetaDeDocumento = "Compra")
    {
        var resultado = new List<DetalleDeAutorizacion> { new(etiquetaDeDocumento, folioDeCompra) };
        var agrupadas = lineas.GroupBy(l => l.ConceptoId).Select(g => (ConceptoId: g.Key, Exceso: g.Sum(x => x.Exceso))).OrderByDescending(x => x.Exceso).ThenBy(x => x.ConceptoId).ToList();
        var nombres = await conceptos.ObtenerVariosAsync(empresaId, [.. agrupadas.Select(x => x.ConceptoId)], ct);
        var legibles = agrupadas.Where(x => nombres.ContainsKey(x.ConceptoId)).ToList();
        var lugar = Pares - resultado.Count;
        var caben = legibles.Count <= lugar ? legibles.Count : lugar - 1;
        foreach (var (conceptoId, exceso) in legibles.Take(caben))
        {
            var c = nombres[conceptoId];
            resultado.Add(new DetalleDeAutorizacion($"{c.Codigo} · {c.Nombre}", signo + Utiles.Texto(exceso)));
        }

        if (legibles.Count > caben)
        {
            resultado.Add(new DetalleDeAutorizacion("Otros artículos", $"y {(legibles.Count - caben).ToString(System.Globalization.CultureInfo.InvariantCulture)} más"));
        }

        return resultado;
    }
}
