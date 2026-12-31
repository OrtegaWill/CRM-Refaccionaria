using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Sustituir una refacción requerida (SPEC-TAL-003 §6.1 puntos 4 y 6; IT-528, OC-14). Con la orden bloqueada: precio de lista con VEN; si el nuevo es equivalente registrado (K6), cuesta igual o
/// menos y VEN no pide autorización, la línea nueva hereda la autorización y se aplica la sustitución (<see cref="AplicarAsync"/>); si no, queda propuesta en el complementario en borrador y la
/// original no cambia hasta que el cliente la autorice (entonces la aplica <see cref="AutorizarPresupuesto"/>). Las reservas se mueven en orden de concepto y almacén y al final <c>RevisarEspera</c>.
/// </summary>
public sealed class SustituirLinea(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, ICalculoPorOrigen calculo,
    IConceptos conceptos, IEquivalencias equivalencias, IPermisos permisos, IIntegracionOpcional<IReservas> reservas, EsperaDeRefacciones espera, IGeneradorIdentificador identificadores)
{
    private const string ColumnasDeSustitucion = "id, orden_id, linea_original_id, linea_nueva_id, cantidad, motivo, hereda, creado_en";

    private static SustitucionDto Leer(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetDecimal(4), l.GetString(5), l.GetBoolean(6), ComandosSql.Fecha(l, 7));

    public async Task<Resultado<SustitucionRespuesta>> SustituirAsync(Guid ordenId, Guid lineaId, SustituirLineaPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }

        var actor = Actor.De(contexto.SesionRequerida);
        var motivo = Utiles.Limpio(p.Motivo);
        var errores = new List<DetalleError>();
        if (p.SustitucionId is null || p.SustitucionId == Guid.Empty)
        {
            errores.Add(new DetalleError("sustitucionId", "Es obligatorio: el identificador de esta sustitución, generado por la terminal."));
        }

        if (p.LineaNuevaId is null || p.LineaNuevaId == Guid.Empty)
        {
            errores.Add(new DetalleError("lineaNuevaId", "Es obligatorio: el identificador de la línea nueva, generado por la terminal."));
        }

        if (p.ConceptoId is null || p.ConceptoId == Guid.Empty)
        {
            errores.Add(new DetalleError("conceptoId", "Es obligatorio: el concepto que sustituye."));
        }

        if (!Refacciones.CantidadValida(p.Cantidad))
        {
            errores.Add(new DetalleError("cantidad", "Debe ser mayor que cero, con cuatro decimales como máximo."));
        }

        if (motivo is null || motivo.Length > Sustituciones.MotivoMaximo)
        {
            errores.Add(new DetalleError("motivo", $"Es obligatorio, de 1 a {Sustituciones.MotivoMaximo} caracteres."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        // El mismo sustitucionId con otra clave: 409 con lo guardado (§6.1 punto 1). Antes de la versión, porque la primera ya la subió.
        var sustitucionId = p.SustitucionId!.Value;
        if (await sql.PrimeroAsync(
                $"SELECT {ColumnasDeSustitucion} FROM tal_sustitucion WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", Leer, ct,
                ("@i", sustitucionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)) is { } guardada)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.SustitucionRepetida(guardada));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Refacciones.AdmiteSurtir(orden.Estado))
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        if (lineas.FirstOrDefault(l => l.Id == lineaId) is not { } original)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.NoExiste("La línea"));
        }

        if (!Sustituciones.OriginalSustituible(original.Tipo, original.Estado))
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.NoSurtible());
        }

        var lineaNuevaId = p.LineaNuevaId!.Value;
        if (await sql.ContarAsync("SELECT COUNT(*) FROM tal_orden_linea WHERE id = @l AND empresa_id = @e", ct, ("@l", lineaNuevaId), ("@e", actor.EmpresaId)) > 0)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.LineaRepetida());
        }

        var conceptoId = p.ConceptoId!.Value;
        if (conceptoId == original.ConceptoId)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.MismoConcepto());
        }

        var concepto = await conceptos.ObtenerAsync(actor.EmpresaId, conceptoId, ct);
        if (concepto is null)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.DatoInvalido("conceptoId", "Debe ser un producto activo de la empresa."));
        }

        if (concepto.Tipo != Sustituciones.Producto)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.SustitutoNoProducto());
        }

        var cantidad = p.Cantidad!.Value;
        var pendienteOriginal = SurtidoDeOrden.Pendiente(original.Autorizada, original.Consumida, original.NoRequerida);
        if (cantidad > pendienteOriginal)
        {
            return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.ExcedePendiente(original.Id, pendienteOriginal));
        }

        // 1. Precio para el cliente en la forma «de lista» (SPEC-TAL-002 §6.1 punto 3). El almacén es el de la original (cambiarlo no se puede con la misma reserva: T6).
        var almacenId = concepto.ManejaExistencias ? original.AlmacenId : null;
        var calculado = await calculo.CalcularAsync(
            new CalcularPorOrigenPeticion(orden.ClienteId, [new LineaPorCalcularDeOrigen(lineaNuevaId, conceptoId, cantidad, almacenId, null, null, null)], false), ct);
        if (!calculado.EsCorrecto)
        {
            return Resultado.Fallo<SustitucionRespuesta>(calculado.Error!);
        }

        var c = calculado.Valor.Lineas.Single();

        // 2. Hereda si es equivalente registrado, cuesta igual o menos (N6) y VEN no pide autorización de margen o descuento.
        var equivalente = await equivalencias.SonEquivalentesAsync(actor.EmpresaId, original.ConceptoId, conceptoId, ct);
        var hereda = Sustituciones.Hereda(equivalente, c.PrecioAplicado, original.PrecioAplicado ?? 0m, c.RequiereAutorizacion.Count > 0);
        var ahora = Utiles.Truncar(reloj.Ahora);
        var descripcion = concepto.Nombre.Length > LineasDeOrden.DescripcionMaxima ? concepto.Nombre[..LineasDeOrden.DescripcionMaxima] : concepto.Nombre;
        var numero = lineas.Max(l => l.Numero) + 1;
        Guid presupuestoId;
        FilaPresupuesto? creado = null;
        if (hereda)
        {
            presupuestoId = original.PresupuestoId;
        }
        else
        {
            // 3. Propuesta en el complementario en borrador: se crea si no hay; con uno enviado sin respuesta, primero se crea su versión siguiente (409).
            var abiertos = await sql.ListarAsync(
                $"SELECT {PresupuestoSql.ColumnasDePresupuesto} FROM tal_presupuesto WHERE orden_id = @o AND abierto_clave = 1 AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                PresupuestoSql.LeerPresupuesto, ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
            if (abiertos is [var abierto, ..])
            {
                if (abierto.Estado != Presupuestos.Borrador || !abierto.EsComplementario)
                {
                    return Resultado.Fallo<SustitucionRespuesta>(ErroresTaller.VersionAbierta(abierto.VersionNumero));
                }

                presupuestoId = abierto.Id;
            }
            else
            {
                presupuestoId = identificadores.Nuevo();
                creado = await CrearComplementarioAsync(actor, ordenId, presupuestoId, calculado.Valor, ahora, ct);
            }
        }

        // El origen del precio (IT-619 D2) es el de este cálculo: la heredada lo conserva en su copia firme (nunca se recalcula) y la propuesta lo renueva al recalcular su borrador.
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, libre, codigo, descripcion, unidad_clave, unidad_nombre, "
                + "maneja_existencias, almacen_id, hallazgo_id, sustituye_a_id, lista_precio_id, precio_lista, precio_origen, descuento_tipo, descuento_porcentaje, descuento_monto, precio_aplicado, "
                + $"base, impuestos, importe, cantidad_presupuestada, cantidad_autorizada, estado, {Utiles.ColumnasDeCreacion}) VALUES (@l, @e, @s, @o, @n, @p, 'refaccion', @c, 0, @cod, @des, @uc, @un, @me, "
                + $"@alm, @h, @orig, @lp, @pl, @po, @dt, @dp, @dmo, @pa, @b, @imp, @i, @can, @aut, @estado, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@l", lineaNuevaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", numero), ("@p", presupuestoId), ("@c", conceptoId), ("@cod", c.Codigo),
                    ("@des", descripcion), ("@uc", c.Unidad.Clave), ("@un", c.Unidad.Nombre), ("@me", concepto.ManejaExistencias), ("@alm", almacenId), ("@h", original.HallazgoId), ("@orig", original.Id),
                    ("@lp", c.ListaPrecioId == Guid.Empty ? null : c.ListaPrecioId), ("@pl", c.PrecioLista), ("@po", c.OrigenPrecio), ("@dt", c.Descuento.Tipo), ("@dp", c.Descuento.Porcentaje),
                    ("@dmo", c.Descuento.Monto),
                    ("@pa", c.PrecioAplicado), ("@b", c.Base), ("@imp", c.Impuestos.Sum(x => x.Monto)), ("@i", c.Importe), ("@can", cantidad), ("@aut", hereda ? cantidad : 0m),
                    ("@estado", hereda ? AutorizacionesDelCliente.Autorizada : LineasDeOrden.Propuesta)));
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_sustitucion (id, empresa_id, sucursal_id, orden_id, linea_original_id, linea_nueva_id, cantidad, motivo, hereda, precios_con_impuesto, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @orig, @l, @can, @m, @h, @ci, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", sustitucionId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@orig", original.Id), ("@l", lineaNuevaId), ("@can", cantidad), ("@m", motivo),
                    ("@h", hereda), ("@ci", calculado.Valor.PreciosConImpuesto)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición registró esta sustitución.", ex);
        }

        var cambiadas = new List<Guid> { lineaNuevaId };
        if (hereda)
        {
            // La copia firme de la línea que nunca estuvo en una versión enviada: sus impuestos (§6.1 punto 3). Luego Sustitucion.Aplicar sobre la original.
            foreach (var impuesto in c.Impuestos)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO tal_sustitucion_impuesto (id, empresa_id, sucursal_id, sustitucion_id, clave, nombre, tasa, monto, creado_en) VALUES (@id, @e, @s, @su, @c, @n, @t, @m, @ahora)", ct,
                    ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@su", sustitucionId), ("@c", impuesto.Clave), ("@n", impuesto.Nombre),
                    ("@t", impuesto.Tasa), ("@m", impuesto.Monto), ("@ahora", ahora));
            }

            if (await AplicarAsync(actor, original, cantidad, ahora, ct) is { } error)
            {
                return Resultado.Fallo<SustitucionRespuesta>(error);
            }

            cambiadas.Add(original.Id);
            if (await MoverReservasAsync(actor, ordenId, cambiadas, Sustituciones.MotivoSustituida, ct) is { } errorDeReserva)
            {
                return Resultado.Fallo<SustitucionRespuesta>(errorDeReserva);
            }
        }
        else
        {
            // El borrador se recalcula completo con VEN, como cualquier línea agregada (OC-09).
            var borrador = creado ?? (await sql.PrimeroAsync(
                $"SELECT {PresupuestoSql.ColumnasDePresupuesto} FROM tal_presupuesto WHERE id = @p AND empresa_id = @e AND sucursal_id = @s", PresupuestoSql.LeerPresupuesto, ct,
                ("@p", presupuestoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)))!;
            var vivas = (await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct)).Where(l => l.PresupuestoId == borrador.Id && l.Estado == LineasDeOrden.Propuesta).ToList();
            var todo = await calculo.CalcularAsync(new CalcularPorOrigenPeticion(orden.ClienteId, ElaborarPresupuesto.Peticion(vivas), false), ct);
            if (!todo.EsCorrecto)
            {
                return Resultado.Fallo<SustitucionRespuesta>(todo.Error!);
            }

            await EscrituraDePresupuesto.GuardarCalculoAsync(sql, actor, borrador.Id, todo.Valor, ahora, ct);
        }

        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        if (creado is not null)
        {
            dominio.Registrar("presupuesto_creado", new ContextoDeCambio(
                actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, JsonSerializer.Serialize(new { presupuestoId, version = creado.VersionNumero, esComplementario = true, porSustitucion = sustitucionId })));
        }

        dominio.Registrar("linea_sustituida", new ContextoDeCambio(
            actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, motivo,
            JsonSerializer.Serialize(new { sustitucionId, lineaOriginalId = original.Id, lineaNuevaId, conceptoId, cantidad, hereda, presupuestoId })));
        var surtido = await espera.RevisarAsync(actor, ordenId, dominio, ahora, ct);
        await EscrituraDePresupuesto.CerrarAsync(sql, registro, actor, orden, dominio, ahora, ct);

        var finales = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct);
        var originalFinal = finales.Single(l => l.Id == original.Id);
        var nueva = finales.Single(l => l.Id == lineaNuevaId);
        var sOriginal = surtido.GetValueOrDefault(original.Id);
        var sNueva = surtido.GetValueOrDefault(lineaNuevaId);
        if (creado is not null)
        {
            await registro.BitacoraAsync(
                "tal_presupuesto", presupuestoId, "alta", null,
                new Dictionary<string, object?> { ["ordenId"] = ordenId, ["version"] = creado.VersionNumero, ["esComplementario"] = true, ["estado"] = Presupuestos.Borrador, ["porSustitucion"] = sustitucionId }, ct);
        }

        await registro.BitacoraAsync(
            "tal_sustitucion", sustitucionId, "linea_sustituida", null,
            new Dictionary<string, object?>
            {
                ["ordenId"] = ordenId,
                ["lineaOriginalId"] = original.Id,
                ["lineaNuevaId"] = lineaNuevaId,
                ["conceptoOriginalId"] = original.ConceptoId,
                ["conceptoId"] = conceptoId,
                ["cantidad"] = cantidad,
                ["motivo"] = motivo,
                ["hereda"] = hereda,
                ["presupuestoId"] = presupuestoId,
                ["dispositivoId"] = actor.DispositivoId,
            }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.LineaSustituida, new
        {
            ordenId,
            folio = orden.Folio,
            sustitucion = new { id = sustitucionId, lineaOriginalId = original.Id, lineaNuevaId, cantidad, motivo, hereda, creadoEn = ahora },
            lineaOriginal = CuerpoDeLinea(originalFinal),
            lineaNueva = CuerpoDeLinea(nueva),
            version = orden.Version + 1,
        }, ct);
        if (dominio.Estado != orden.Estado)
        {
            await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento((await consulta.ObtenerAsync(ordenId, ct, conAlcance: false))!), ct);
        }

        var lineaOriginal = new SurtidoLineaDto(
            originalFinal.Id, originalFinal.Estado, originalFinal.Autorizada, originalFinal.Consumida, originalFinal.NoRequerida,
            SurtidoDeOrden.Pendiente(originalFinal.Autorizada, originalFinal.Consumida, originalFinal.NoRequerida), sOriginal?.Reservada ?? 0m, sOriginal?.PorSurtir ?? 0m, null, null, null);
        var lineaNueva = new LineaSustitutaDto(
            nueva.Id, nueva.Numero, nueva.Estado, nueva.ConceptoId, nueva.Codigo, nueva.Descripcion, nueva.Cantidad, nueva.Autorizada, nueva.PresupuestoId, original.Id, nueva.AlmacenId,
            importes ? nueva.PrecioAplicado : null, importes ? nueva.Importe : null);
        return Resultado.Correcto(new SustitucionRespuesta(
            sustitucionId, lineaOriginal, lineaNueva, hereda, sNueva?.Reservada ?? 0m, sNueva?.PorSurtir ?? 0m, EstadosDeOrden.ACamelCase(dominio.Estado!), orden.Version + 1));
    }

    /// <summary>El evento lleva la línea sin importes ni costo, como los demás de TAL (IT-523): los importes solo viajan en la respuesta, con <c>tal.importe.consultar</c>.</summary>
    private static object CuerpoDeLinea(FilaLinea l) => new
    {
        id = l.Id,
        numero = l.Numero,
        tipo = l.Tipo,
        conceptoId = l.ConceptoId,
        codigo = l.Codigo,
        descripcion = l.Descripcion,
        almacenId = l.AlmacenId,
        estado = l.Estado,
        presupuestoId = l.PresupuestoId,
        sustituyeAId = l.SustituyeAId,
        presupuestada = l.Cantidad,
        autorizada = l.Autorizada,
        consumida = l.Consumida,
        noRequerida = l.NoRequerida,
    };

    /// <summary>Crea el complementario en borrador que recibe la sustituta (SPEC-TAL-002 §6.1 punto 4): enciende <c>complementario_pendiente</c> y no cambia el estado de la orden.</summary>
    private async Task<FilaPresupuesto> CrearComplementarioAsync(Actor actor, Guid ordenId, Guid presupuestoId, CalculoDePrecios forma, DateTimeOffset ahora, CancellationToken ct)
    {
        var numero = (int)await sql.ContarAsync(
            "SELECT COALESCE(MAX(version_numero), 0) + 1 FROM tal_presupuesto WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        _ = await sql.EjecutarAsync(
            "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, es_complementario, estado, moneda, precios_con_impuesto, "
            + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @n, 1, 'borrador', @m, @ci, {Utiles.ValoresDeCreacion})", ct,
            Utiles.Origen(actor, ahora).Con(("@id", presupuestoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", numero), ("@m", forma.Moneda), ("@ci", forma.PreciosConImpuesto)));
        _ = await sql.EjecutarAsync(
            "UPDATE tal_orden SET complementario_pendiente = 1 WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct, ("@i", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        return (await sql.PrimeroAsync(
            $"SELECT {PresupuestoSql.ColumnasDePresupuesto} FROM tal_presupuesto WHERE id = @p AND empresa_id = @e AND sucursal_id = @s", PresupuestoSql.LeerPresupuesto, ct,
            ("@p", presupuestoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)))!;
    }

    /// <summary>
    /// <c>Sustitucion.Aplicar</c> sobre la original (bloqueada por quien llama): exige esa cantidad pendiente, la suma a lo no requerido con motivo «sustituida» y, si no le queda nada pendiente
    /// ni consumido, la cancela. La condición del <c>UPDATE</c> repite la regla (dos barreras, como BR-TAL-008). No mueve reservas: lo hace <see cref="MoverReservasAsync"/>.
    /// </summary>
    internal async Task<ErrorRegla?> AplicarAsync(Actor actor, FilaLinea original, decimal cantidad, DateTimeOffset ahora, CancellationToken ct)
    {
        var pendiente = SurtidoDeOrden.Pendiente(original.Autorizada, original.Consumida, original.NoRequerida);
        if (original.Estado != AutorizacionesDelCliente.Autorizada || Sustituciones.Aplicar(original.Autorizada, original.Consumida, original.NoRequerida, cantidad) is not { } aplicada)
        {
            return ErroresTaller.ExcedePendiente(original.Id, original.Estado == AutorizacionesDelCliente.Autorizada ? pendiente : 0m);
        }

        var cambiadas = await sql.EjecutarAsync(
            $"UPDATE tal_orden_linea SET cantidad_no_requerida = @nr, no_requerida_motivo = @m, estado = @estado, motivo_cancelacion = @mc, {Utiles.AsignacionDeCambio} "
            + "WHERE id = @l AND estado = 'autorizada' AND cantidad_consumida + cantidad_no_requerida + @q <= cantidad_autorizada AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(
                ("@nr", aplicada.NoRequerida), ("@m", Sustituciones.MotivoSustituida), ("@estado", aplicada.Cancela ? LineasDeOrden.Cancelada : AutorizacionesDelCliente.Autorizada),
                ("@mc", aplicada.Cancela ? Sustituciones.MotivoSustituida : null), ("@q", cantidad), ("@l", original.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        return cambiadas == 1 ? null : ErroresTaller.ExcedePendiente(original.Id, pendiente);
    }

    /// <summary>
    /// Al autorizar el cliente (registro o corrección): cada línea que pasa a autorizada y sustituye a otra aplica la sustitución sobre su original, solo la primera vez (si una autorización
    /// anterior ya la había autorizado, ya se aplicó: rechazarla después no revive a la original). Devuelve las originales tocadas, o el 422 <c>tal.sustitucion.excede_pendiente</c>.
    /// </summary>
    internal async Task<Resultado<IReadOnlyList<(Guid Original, Guid Nueva, decimal Cantidad)>>> AplicarAlAutorizarAsync(
        Actor actor, Guid ordenId, IReadOnlyCollection<Guid> autorizadas, Guid autorizacionId, DateTimeOffset ahora, CancellationToken ct)
    {
        var aplicadas = new List<(Guid, Guid, decimal)>();
        if (autorizadas.Count == 0)
        {
            return Resultado.Correcto<IReadOnlyList<(Guid, Guid, decimal)>>(aplicadas);
        }

        var porAplicar = await sql.ListarAsync(
            "SELECT s.linea_original_id, s.linea_nueva_id, s.cantidad FROM tal_sustitucion s WHERE s.orden_id = @o AND s.hereda = 0 AND s.empresa_id = @e AND s.sucursal_id = @s "
            + "AND NOT EXISTS (SELECT 1 FROM tal_autorizacion_linea al WHERE al.orden_linea_id = s.linea_nueva_id AND al.decision = 'autorizada' AND al.autorizacion_id <> @a) "
            + "ORDER BY s.linea_original_id",
            l => (Original: l.GetGuid(0), Nueva: l.GetGuid(1), Cantidad: l.GetDecimal(2)), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@a", autorizacionId));
        foreach (var s in porAplicar.Where(s => autorizadas.Contains(s.Nueva)))
        {
            var original = (await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct)).Single(l => l.Id == s.Original);
            if (await AplicarAsync(actor, original, s.Cantidad, ahora, ct) is { } error)
            {
                return Resultado.Fallo<IReadOnlyList<(Guid, Guid, decimal)>>(error);
            }

            aplicadas.Add((s.Original, s.Nueva, s.Cantidad));
        }

        return Resultado.Correcto<IReadOnlyList<(Guid, Guid, decimal)>>(aplicadas);
    }

    /// <summary>
    /// Mueve las reservas de las líneas que cambiaron, en orden de concepto, almacén y número: la que se surte y tiene pendiente reserva con el objetivo total (lo consumido de su reserva más lo
    /// pendiente, MC §B); la que quedó sin pendiente o cancelada libera la suya. Sin INV, nada.
    /// </summary>
    internal async Task<ErrorRegla?> MoverReservasAsync(Actor actor, Guid ordenId, IReadOnlyCollection<Guid> lineaIds, string motivo, CancellationToken ct)
    {
        if (await reservas.ObtenerAsync(ct) is not { } inv)
        {
            return null;
        }

        var lineas = (await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct))
            .Where(l => lineaIds.Contains(l.Id) && l.Tipo == LineasDeOrden.Refaccion && l.ManejaExistencias && l.AlmacenId is not null)
            .OrderBy(l => l.ConceptoId).ThenBy(l => l.AlmacenId).ThenBy(l => l.Numero).ToList();
        var surtido = await espera.SurtidoAsync(ordenId, lineas, ct);
        foreach (var l in lineas)
        {
            if (surtido.GetValueOrDefault(l.Id) is { Pendiente: > 0m } s)
            {
                var r = await inv.ReservarAsync(
                    new OrigenDocumento(EsperaDeRefacciones.OrigenDeReserva, ordenId, l.Id), l.ConceptoId, l.AlmacenId!.Value, SurtidoDeOrden.ObjetivoDeReserva(s.ConsumidoDeLaReserva, s.Pendiente),
                    vigenteHasta: null, admiteParcial: true, ct);
                if (!r.EsCorrecto)
                {
                    return r.Error;
                }
            }
            else
            {
                var liberada = await inv.LiberarReservaAsync(EsperaDeRefacciones.OrigenDeReserva, ordenId, l.Id, motivo, ct);
                if (!liberada.EsCorrecto)
                {
                    return liberada.Error;
                }
            }
        }

        return null;
    }
}
