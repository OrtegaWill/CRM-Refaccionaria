using System.Globalization;
using System.Text;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Enviar y descartar una versión del presupuesto (SPEC-TAL-002 §6.1 punto 4; IT-508, OC-10). Una sola transacción, en el orden de bloqueo del modelo común E: la orden (<c>FOR UPDATE</c> y versión),
/// la versión y sus líneas por número, CORE (autorizaciones internas) y al final renglón, bitácora y evento. TAL no calcula: recalcula con VEN a los precios de hoy y guarda lo que responde.
/// «Enviar» no manda nada por correo ni mensajería (V1): deja la versión lista para imprimirse o enseñarse.
/// </summary>
public sealed class EnviarPresupuesto(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, ConsultarPresupuestos presupuestos, RegistroDeTaller registro, IReloj reloj,
    ICalculoPorOrigen calculo, IParametros parametros, IPermisos permisos, IServicios servicios, IAutorizaciones autorizaciones, IGeneradorIdentificador identificadores)
{
    public const string ParametroVigencia = "tal.presupuesto_vigencia_dias";

    /// <summary>Una excepción de todo el presupuesto (DEC-137): su acción, el mayor valor de sus líneas, el límite y el documento derivado de la huella de las líneas amparadas (DEC-147).</summary>
    private sealed record Excepcion(string Accion, decimal Valor, UnidadDeValor Unidad, decimal Limite, Guid HuellaId, string Descripcion, IReadOnlyList<DetalleDeAutorizacion> Detalles, IReadOnlyList<Guid> Lineas);

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    // ---------- Enviar ----------

    public async Task<Resultado<PresupuestoDetalle>> EnviarAsync(Guid ordenId, int versionNumero, EnviarPresupuestoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (p.TotalEsperado is not { } esperado || esperado < 0m || decimal.Round(esperado, 2) != esperado)
        {
            errores.Add(new DetalleError("totalEsperado", "Es obligatorio: el total que se vio, con dos decimales como máximo."));
        }

        if (p.Observaciones is { Length: > Presupuestos.ObservacionesMaximo })
        {
            errores.Add(new DetalleError("observaciones", $"Admite hasta {Presupuestos.ObservacionesMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.DatosInvalidos(errores));
        }

        // 1. La orden bloqueada, su versión, la versión del presupuesto y la transición (filas 3, 4 y 7; reenviar en «presupuestada» o un complementario no la cambian).
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.NoExiste("La orden"));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.VersionObsoleta("La orden"));
        }

        var borrador = await EscrituraDePresupuesto.VersionAsync(sql, actor, ordenId, versionNumero, bloquear: true, ct);
        if (borrador is null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.NoExiste("La versión del presupuesto"));
        }

        if (borrador.Estado != Presupuestos.Borrador)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.VersionNoEnviable(borrador.Estado));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        var cambiaEstado = !borrador.EsComplementario && orden.Estado != EstadosDeOrden.Presupuestada;
        if (cambiaEstado)
        {
            var cambio = dominio.CambiarEstado(EstadosDeOrden.Presupuestada, "presupuesto_enviado", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime));
            if (!cambio.EsCorrecto)
            {
                return Resultado.Fallo<PresupuestoDetalle>(cambio.Error!);
            }
        }

        if (!borrador.EsComplementario)
        {
            // Las condiciones de las filas 2 y 3: la aceptación de la recepción o el motivo de su falta (DEC-209, D4).
            var recepcion = await consulta.CargarRecepcionAsync(ordenId, ct);
            if (recepcion is null || (recepcion.AceptacionArchivoId is null && recepcion.SinAceptacionMotivo is null))
            {
                return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.SinAceptacion());
            }
        }

        // 2. Al menos una línea y vigencia configurada.
        var vivas = (await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct)).Where(l => l.PresupuestoId == borrador.Id && l.Estado == LineasDeOrden.Propuesta).ToList();
        if (vivas.Count == 0)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.SinLineas());
        }

        var vigencia = await parametros.ObtenerAsync(ParametroVigencia, ct);
        if ((vigencia.EsCorrecto ? Presupuestos.DiasDeVigencia(vigencia.Valor.Valor) : null) is not { } dias)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.VigenciaNoConfigurada());
        }

        // 3. Recalcula con los precios de hoy; nadie presenta un total que no vio.
        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var resultado = await calculo.CalcularAsync(new CalcularPorOrigenPeticion(orden.ClienteId, ElaborarPresupuesto.Peticion(vivas), false), ct);
        if (!resultado.EsCorrecto)
        {
            return Resultado.Fallo<PresupuestoDetalle>(resultado.Error!);
        }

        var calculado = resultado.Valor;
        if (calculado.Totales.Total != p.TotalEsperado)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.Desactualizado(ArmadoDePresupuesto.Visible(ElaborarPresupuesto.DeCalculo(borrador, vivas, calculado, orden.Version), importes)));
        }

        // 4 a 6. Excepciones: mano de obra bajo el mínimo y las de VEN, una autorización por tipo en todo el presupuesto, de una en una (DEC-137).
        var excepciones = await ExcepcionesAsync(actor, orden, borrador, vivas, calculado, ct);
        var (autorizadas, errorDeAutorizacion) = await ExigirAsync(excepciones, p.AutorizacionId, reservada: !importes, ct);
        if (errorDeAutorizacion is not null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(errorDeAutorizacion);
        }

        var resoluciones = autorizadas.Count == 0 ? new Dictionary<Guid, ResolucionDeAutorizacion>() : await autorizaciones.ResolucionesAsync([.. autorizadas.Select(a => a.AutorizacionId)], ct);

        // 7. Copia inmutable de líneas, impuestos y autorizaciones; huella; vigencia por la fecha local; estado de la orden; renglón, bitácora y evento.
        // C2 (fila 7): si la orden rechazada vuelve a presupuestarse, el cargo por diagnóstico que dejó el último rechazo se cancela por su identificador, el que quedó en el renglón
        // «cargo_diagnostico» (SPEC-TAL-002 §6.1 punto 4, «Rechazo»; IT-519), con bitácora.
        if (cambiaEstado && orden.Estado == EstadosDeOrden.Rechazada)
        {
            var cargos = await sql.ListarAsync(
                "SELECT JSON_UNQUOTE(JSON_EXTRACT(detalle, '$.lineaId')) FROM tal_orden_evento WHERE orden_id = @o AND accion = 'cargo_diagnostico' AND empresa_id = @e AND sucursal_id = @s "
                + "ORDER BY numero DESC LIMIT 1", l => l.GetString(0), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            if (cargos.Count == 1 && Guid.TryParse(cargos[0], out var cargoId)
                && await sql.EjecutarAsync(
                    $"UPDATE tal_orden_linea SET estado = 'cancelada', motivo_cancelacion = @m, {Utiles.AsignacionDeCambio} "
                    + "WHERE id = @l AND orden_id = @o AND estado = 'autorizada' AND empresa_id = @e AND sucursal_id = @s", ct,
                    Utiles.Origen(actor, ahora).Con(("@m", AutorizarPresupuesto.MotivoCargoSinEfecto), ("@l", cargoId), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))) > 0)
            {
                await registro.BitacoraAsync(
                    "tal_orden_linea", cargoId, "cancelar_cargo_diagnostico", new Dictionary<string, object?> { ["estado"] = "autorizada" },
                    new Dictionary<string, object?> { ["estado"] = LineasDeOrden.Cancelada, ["motivo"] = AutorizarPresupuesto.MotivoCargoSinEfecto, ["ordenId"] = ordenId }, ct);
            }
        }

        await EscrituraDePresupuesto.GuardarCalculoAsync(sql, actor, borrador.Id, calculado, ahora, ct);
        var hoy = await presupuestos.HoyAsync(ct);
        var vigenteHasta = Presupuestos.VigenteHasta(hoy, dias);
        var porLinea = vivas.ToDictionary(l => l.Id);
        var huella = new StringBuilder();
        _ = huella.Append(CultureInfo.InvariantCulture,
            $"{borrador.Id}|{borrador.VersionNumero}|{ordenId}|{orden.ClienteId}|{calculado.Moneda}|{calculado.PreciosConImpuesto}|{vigenteHasta:yyyy-MM-dd}|{Utiles.Num(calculado.Totales.Subtotal)}|"
            + $"{Utiles.Num(calculado.Totales.DescuentoTotal)}|{Utiles.Num(calculado.Totales.Impuestos)}|{Utiles.Num(calculado.Totales.Total)}");
        foreach (var c in calculado.Lineas)
        {
            var viva = porLinea[c.LineaId];
            var copiaId = identificadores.Nuevo();
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_presupuesto_linea (id, empresa_id, sucursal_id, presupuesto_id, orden_linea_id, numero, cantidad, tipo, concepto_id, libre, codigo, descripcion, unidad_clave, "
                + "unidad_nombre, maneja_existencias, almacen_id, lista_precio_id, precio_lista, precio_origen, precio_convenido, descuento_manual, descuento_tipo, descuento_porcentaje, descuento_monto, "
                + $"precio_aplicado, base, impuestos, importe, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @p, @l, @n, @can, @t, @c, @lib, @cod, @des, @uc, @un, @me, @alm, @lp, @pl, @po, @pc, @dm, "
                + $"@dt, @dp, @dmo, @pa, @b, @imp, @i, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", copiaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@p", borrador.Id), ("@l", viva.Id), ("@n", viva.Numero), ("@can", viva.Cantidad), ("@t", viva.Tipo),
                    ("@c", viva.ConceptoId), ("@lib", viva.Libre), ("@cod", c.Codigo), ("@des", viva.Descripcion), ("@uc", c.Unidad.Clave), ("@un", c.Unidad.Nombre), ("@me", viva.ManejaExistencias),
                    ("@alm", viva.AlmacenId), ("@lp", c.ListaPrecioId == Guid.Empty ? null : c.ListaPrecioId), ("@pl", c.PrecioLista), ("@po", c.OrigenPrecio), ("@pc", viva.PrecioConvenido),
                    ("@dm", viva.DescuentoManual), ("@dt", c.Descuento.Tipo), ("@dp", c.Descuento.Porcentaje), ("@dmo", c.Descuento.Monto), ("@pa", c.PrecioAplicado), ("@b", c.Base), ("@imp", c.Impuestos.Sum(x => x.Monto)),
                    ("@i", c.Importe)));
            _ = huella.Append(CultureInfo.InvariantCulture,
                $"\n{viva.Id}|{viva.Numero}|{viva.ConceptoId}|{Utiles.Num(viva.Cantidad)}|{Utiles.Num(c.PrecioLista)}|{Utiles.Num(viva.PrecioConvenido)}|{c.Descuento.Tipo}|"
                + $"{Utiles.Num(c.Descuento.Porcentaje)}|{Utiles.Num(c.PrecioAplicado)}|{Utiles.Num(c.Importe)}");
            foreach (var i in c.Impuestos)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO tal_presupuesto_linea_impuesto (id, empresa_id, sucursal_id, presupuesto_linea_id, clave, nombre, tasa, monto, creado_en) VALUES (@id, @e, @s, @c, @cl, @nom, @ta, @m, @ahora)",
                    ct, ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", copiaId), ("@cl", i.Clave), ("@nom", i.Nombre), ("@ta", i.Tasa), ("@m", i.Monto),
                    ("@ahora", ahora));
                _ = huella.Append(CultureInfo.InvariantCulture, $"|{i.Clave}:{Utiles.Num(i.Tasa)}:{Utiles.Num(i.Monto)}");
            }

            foreach (var a in autorizadas.Where(a => a.Excepcion.Lineas.Contains(viva.Id)))
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO tal_presupuesto_linea_autorizacion (id, empresa_id, sucursal_id, presupuesto_linea_id, accion, autorizacion_id, autorizador_id, creado_en) "
                    + "VALUES (@id, @e, @s, @c, @a, @au, @por, @ahora)", ct,
                    ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", copiaId), ("@a", a.Excepcion.Accion), ("@au", a.AutorizacionId),
                    ("@por", resoluciones.TryGetValue(a.AutorizacionId, out var r) ? r.AutorizadorId : null), ("@ahora", ahora));
                _ = huella.Append(CultureInfo.InvariantCulture, $"|{a.Excepcion.Accion}:{a.AutorizacionId}");
            }
        }

        var huellaTexto = Utiles.Sha256(huella.ToString());
        var observaciones = Utiles.Limpio(p.Observaciones);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_presupuesto SET estado = 'enviado', vigente_hasta = @v, huella = @h, enviado_en = @ahora, enviado_por = @u, observaciones = @obs, {Utiles.AsignacionDeCambio} "
            + "WHERE id = @p AND estado = 'borrador' AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@v", vigenteHasta.ToDateTime(TimeOnly.MinValue)), ("@h", huellaTexto), ("@obs", observaciones), ("@p", borrador.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));

        var reemplazaA = await sql.PrimeroAsync(
            "SELECT id, version_numero FROM tal_presupuesto WHERE orden_id = @o AND version_numero < @n AND estado = 'reemplazado' AND es_complementario = @c AND empresa_id = @e AND sucursal_id = @s "
            + "ORDER BY version_numero DESC LIMIT 1", l => new { id = l.GetGuid(0), version = l.GetInt32(1) }, ct,
            ("@o", ordenId), ("@n", borrador.VersionNumero), ("@c", borrador.EsComplementario), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var detalleDeRenglon = JsonSerializer.Serialize(new
        {
            presupuestoId = borrador.Id,
            version = borrador.VersionNumero,
            lineas = vivas.Count,
            vigenteHasta,
            autorizaciones = autorizadas.Select(a => new { accion = a.Excepcion.Accion, autorizacionId = a.AutorizacionId }),
        });
        var contextoDeCambio = new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, detalleDeRenglon, autorizadas.Count > 0 ? autorizadas[0].AutorizacionId : null);
        dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        if (cambiaEstado)
        {
            _ = dominio.CambiarEstado(EstadosDeOrden.Presupuestada, "presupuesto_enviado", contextoDeCambio);
        }
        else
        {
            dominio.Registrar("presupuesto_enviado", contextoDeCambio);
        }

        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        var enviado = (await EscrituraDePresupuesto.VersionAsync(sql, actor, ordenId, versionNumero, bloquear: false, ct))!;
        var completo = await presupuestos.ArmarAsync(orden, enviado, orden.Version + 1, ct);
        await registro.BitacoraAsync(
            "tal_presupuesto", borrador.Id, "enviar", new Dictionary<string, object?> { ["estado"] = Presupuestos.Borrador },
            new Dictionary<string, object?>
            {
                ["estado"] = Presupuestos.Enviado,
                ["vigenteHasta"] = vigenteHasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["huella"] = huellaTexto,
                ["total"] = calculado.Totales.Total,
                ["ordenEstado"] = dominio.Estado,
                ["autorizaciones"] = autorizadas.Select(a => new { accion = a.Excepcion.Accion, autorizacionId = a.AutorizacionId }).ToList(),
            }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.OrdenPresupuestada, new
        {
            ordenId,
            folio = orden.Folio,
            clienteId = orden.ClienteId,
            unidadId = orden.UnidadId,
            ordenEstado = EstadosDeOrden.ACamelCase(dominio.Estado!),
            presupuesto = new
            {
                id = completo.Id,
                version = completo.Version,
                esComplementario = completo.EsComplementario,
                vigenteHasta = completo.VigenteHasta,
                huella = completo.Huella,
                moneda = completo.Moneda,
                preciosConImpuesto = completo.PreciosConImpuesto,
                totales = new { subtotal = completo.Subtotal, descuentoTotal = completo.DescuentoTotal, impuestos = completo.Impuestos, total = completo.Total },
                lineas = completo.Lineas,
            },
            reemplazaA,
            version = orden.Version + 1,
        }, ct);
        return Resultado.Correcto(ArmadoDePresupuesto.Visible(completo, importes));
    }

    /// <summary>
    /// Las excepciones del presupuesto, en orden: mano de obra bajo el mínimo de CAT (BR-TAL-014; límite del solicitante 0, valor = mayor porcentaje por debajo) y las que VEN dejó en
    /// <c>RequiereAutorizacion</c>, una por acción. El documento de cada una sale de la huella de las líneas amparadas, el cliente y la versión: cambiar una cantidad o un precio la invalida.
    /// </summary>
    private async Task<List<Excepcion>> ExcepcionesAsync(Actor actor, FilaDeOrden orden, FilaPresupuesto borrador, IReadOnlyList<FilaLinea> vivas, CalculoDePrecios calculado, CancellationToken ct)
    {
        var porLinea = vivas.ToDictionary(l => l.Id);
        var excepciones = new List<Excepcion>();
        var manoDeObra = calculado.Lineas.Where(c => porLinea[c.LineaId].Tipo == LineasDeOrden.ManoObra).ToList();
        if (manoDeObra.Count > 0)
        {
            var minimos = await servicios.ObtenerVariosAsync(actor.EmpresaId, [.. manoDeObra.Select(c => c.ConceptoId).Distinct()], ct);
            var bajo = manoDeObra
                .Select(c => (Linea: c, Porcentaje: Presupuestos.PorcentajeBajoMinimo(c.PrecioAplicado, minimos.GetValueOrDefault(c.ConceptoId)?.PrecioMinimo)))
                .Where(x => x.Porcentaje is not null)
                .ToList();
            if (bajo.Count > 0)
            {
                excepciones.Add(Nueva(
                    PermisosDeTaller.ManoObraPrecioBajoMinimoAutorizar, bajo.Max(x => x.Porcentaje!.Value), UnidadDeValor.Porcentaje, 0m, [.. bajo.Select(x => x.Linea)],
                    n => $"Mano de obra por debajo del precio mínimo, en {Cuantas(n, "servicio")} de un presupuesto de taller.",
                    c => $"Precio aplicado {Dinero(c.PrecioAplicado)}; mínimo {Dinero(minimos[c.ConceptoId].PrecioMinimo!.Value)}"));
            }
        }

        // Las de VEN, una por acción: descuento y margen primero, en el orden de la venta; cualquier otra después, por su código.
        var deVen = calculado.Lineas.SelectMany(c => c.RequiereAutorizacion.Select(x => (Linea: c, Excepcion: x))).GroupBy(x => x.Excepcion.Accion)
            .OrderBy(g => g.Key switch { "ven.descuento.autorizar" => 0, "ven.precio.autorizar" => 1, "ven.margen.autorizar" => 2, _ => 3 }).ThenBy(g => g.Key, StringComparer.Ordinal);
        foreach (var grupo in deVen)
        {
            var primera = grupo.First().Excepcion;
            excepciones.Add(Nueva(
                grupo.Key, grupo.Max(x => x.Excepcion.ValorSolicitado), primera.Unidad, primera.LimiteUsuario, [.. grupo.Select(x => x.Linea).DistinctBy(c => c.LineaId)],
                n => grupo.Key switch
                {
                    "ven.descuento.autorizar" => $"Descuento a mano sobre el límite de quien presupuesta, en {Cuantas(n, "concepto")} de un presupuesto de taller.",
                    "ven.margen.autorizar" => $"Precio por debajo del mínimo permitido, en {Cuantas(n, "concepto")} de un presupuesto de taller.",
                    _ => $"Excepción de precio ({grupo.Key}), en {Cuantas(n, "concepto")} de un presupuesto de taller.",
                },
                c => $"Cantidad {Utiles.Num(c.Cantidad)} {c.Unidad.Clave}; precio de lista {Dinero(c.PrecioLista)}; descuento {Utiles.Num(c.Descuento.Porcentaje)} %; precio aplicado {Dinero(c.PrecioAplicado)}"));
        }

        return excepciones;

        Excepcion Nueva(string accion, decimal valor, UnidadDeValor unidad, decimal limite, List<LineaCalculada> lineas, Func<int, string> descripcion, Func<LineaCalculada, string> detalle)
        {
            var texto = new StringBuilder();
            _ = texto.Append(CultureInfo.InvariantCulture, $"{Presupuestos.DocumentoDeAutorizacion}|{accion}|{borrador.Id}|{borrador.VersionNumero}|{orden.ClienteId}");
            foreach (var c in lineas.OrderBy(c => c.LineaId))
            {
                var viva = porLinea[c.LineaId];
                _ = texto.Append(CultureInfo.InvariantCulture,
                    $"\n{c.LineaId}|{c.ConceptoId}|{Utiles.Num(c.Cantidad)}|{Utiles.Num(c.PrecioLista)}|{Utiles.Num(viva.PrecioConvenido)}|{Utiles.Num(c.PrecioAplicado)}|{Utiles.Num(c.Descuento.Porcentaje)}");
            }

            const int Tope = 12;
            var visibles = lineas.Count > Tope ? lineas.Take(Tope - 1) : lineas;
            var detalles = visibles.Select(c => new DetalleDeAutorizacion($"{c.Codigo} {porLinea[c.LineaId].Descripcion}", detalle(c))).ToList();
            if (lineas.Count > Tope)
            {
                detalles.Add(new DetalleDeAutorizacion("Además", $"{lineas.Count - (Tope - 1)} líneas más"));
            }

            return new Excepcion(accion, valor, unidad, limite, Utiles.IdentificadorDe(texto.ToString()), descripcion(lineas.Count), detalles, [.. lineas.Select(c => c.LineaId)]);
        }
    }

    private static string Cuantas(int n, string que) => n == 1 ? $"un {que}" : $"{n.ToString(CultureInfo.InvariantCulture)} {que}s";

    private static string Dinero(decimal d) => d.ToString("0.00##", CultureInfo.InvariantCulture);

    /// <summary>
    /// Pide las autorizaciones con el mismo orden de intentos que <c>ConfirmarVenta.ExigirAutorizacionesAsync</c>: la que trae la petición se prueba primero con cada excepción; si no ampara
    /// ninguna, 422 <c>core.autorizacion.no_valida</c>. Las demás van sin identificador: CORE usa la aprobada para esa misma huella o deja la solicitud y responde 428.
    /// Sin <c>tal.importe.consultar</c> la solicitud va reservada: el 428 no lleva valor, límite ni detalles, que traen precios.
    /// </summary>
    private async Task<(List<(Excepcion Excepcion, Guid AutorizacionId)> Autorizadas, ErrorRegla? Error)> ExigirAsync(List<Excepcion> excepciones, Guid? raiz, bool reservada, CancellationToken ct)
    {
        var consumidas = new Dictionary<string, Guid>(StringComparer.Ordinal);
        PeticionDeAutorizacion Peticion(Excepcion x, Guid? id) =>
            new(x.Accion, Presupuestos.DocumentoDeAutorizacion, x.HuellaId, x.Valor, x.Unidad, x.Limite, MotivoRequerido: true, AutorizacionId: id, Descripcion: x.Descripcion, Detalles: x.Detalles, ReservadoParaQuienAutoriza: reservada);

        if (raiz is { } id)
        {
            var usada = false;
            foreach (var excepcion in excepciones)
            {
                var conRaiz = await autorizaciones.ExigirAsync(Peticion(excepcion, id), ct);
                if (conRaiz.EsCorrecto)
                {
                    consumidas[excepcion.Accion] = conRaiz.Valor;
                    usada = true;
                    break;
                }
            }

            if (!usada && excepciones.Count > 0)
            {
                return ([], new ErrorRegla("core.autorizacion.no_valida", "La autorización no ampara ninguna excepción de este presupuesto."));
            }
        }

        foreach (var excepcion in excepciones.Where(x => !consumidas.ContainsKey(x.Accion)))
        {
            var sola = await autorizaciones.ExigirAsync(Peticion(excepcion, null), ct);
            if (!sola.EsCorrecto)
            {
                return ([], sola.Error);
            }

            consumidas[excepcion.Accion] = sola.Valor;
        }

        return ([.. excepciones.Select(x => (x, consumidas[x.Accion]))], null);
    }

    // ---------- Descartar ----------

    /// <summary>
    /// Descarta un borrador o un complementario enviado sin respuesta: sus líneas propuestas pasan a «cancelada» y se apaga <c>complementario_pendiente</c>. El principal enviado no se descarta
    /// (409 <c>tal.presupuesto.estado_no_valido</c>): se rechaza, se reemplaza o se cancela la orden. Sin respuesta no es rechazo: no deja recomendaciones.
    /// </summary>
    public async Task<Resultado<PresupuestoDetalle>> DescartarAsync(Guid ordenId, int versionNumero, DescartarPresupuestoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        var errores = new List<DetalleError>();
        if (motivo is null || motivo.Length > Presupuestos.MotivoMaximo)
        {
            errores.Add(new DetalleError("motivo", $"Es obligatorio y admite hasta {Presupuestos.MotivoMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.DatosInvalidos(errores));
        }

        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.NoExiste("La orden"));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.VersionObsoleta("La orden"));
        }

        var version = await EscrituraDePresupuesto.VersionAsync(sql, actor, ordenId, versionNumero, bloquear: true, ct);
        if (version is null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.NoExiste("La versión del presupuesto"));
        }

        if (!Presupuestos.AdmiteDescartar(version.Estado, version.EsComplementario))
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.VersionNoEnviable(version.Estado));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        var canceladas = await sql.EjecutarAsync(
            $"UPDATE tal_orden_linea SET estado = 'cancelada', motivo_cancelacion = @m, {Utiles.AsignacionDeCambio} WHERE presupuesto_id = @p AND estado = 'propuesta' AND empresa_id = @e AND sucursal_id = @s",
            ct, Utiles.Origen(actor, ahora).Con(("@m", "Presupuesto descartado"), ("@p", version.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_presupuesto SET estado = 'descartado', motivo_descarte = @m, {Utiles.AsignacionDeCambio} WHERE id = @p AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@p", version.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        if (version.EsComplementario)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE tal_orden SET complementario_pendiente = 0 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct, ("@i", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        }

        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        dominio.Registrar(
            "presupuesto_descartado",
            new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, motivo, JsonSerializer.Serialize(new { presupuestoId = version.Id, version = version.VersionNumero, lineasCanceladas = canceladas })));
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);
        await registro.BitacoraAsync(
            "tal_presupuesto", version.Id, "descartar", new Dictionary<string, object?> { ["estado"] = version.Estado },
            new Dictionary<string, object?> { ["estado"] = Presupuestos.Descartado, ["motivo"] = motivo, ["lineasCanceladas"] = canceladas }, ct);
        var descartado = (await EscrituraDePresupuesto.VersionAsync(sql, actor, ordenId, versionNumero, bloquear: false, ct))!;
        var completo = await presupuestos.ArmarAsync(orden, descartado, orden.Version + 1, ct);
        await registro.EventoAsync(actor, EventosDeTaller.PresupuestoDescartado, new
        {
            id = descartado.Id,
            ordenId,
            folio = orden.Folio,
            version = descartado.VersionNumero,
            esComplementario = descartado.EsComplementario,
            estado = descartado.Estado,
            estadoAnterior = version.Estado,
            motivoDescarte = descartado.MotivoDescarte,
            moneda = descartado.Moneda,
            preciosConImpuesto = descartado.ConImpuesto,
            subtotal = descartado.Subtotal,
            descuentoTotal = descartado.DescuentoTotal,
            impuestos = descartado.Impuestos,
            total = descartado.Total,
            vigenteHasta = descartado.VigenteHasta,
            huella = descartado.Huella,
            enviadoEn = descartado.EnviadoEn,
            enviadoPor = descartado.EnviadoPor,
            lineasCanceladas = completo.Lineas.Select(l => l.Id),
            ordenVersion = orden.Version + 1,
        }, ct);
        return Resultado.Correcto(ArmadoDePresupuesto.Visible(completo, await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct)));
    }
}
