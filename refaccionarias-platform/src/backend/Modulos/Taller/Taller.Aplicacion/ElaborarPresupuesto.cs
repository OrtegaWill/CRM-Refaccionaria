using System.Text.Json;
using Plataforma.Automotriz.Contratos;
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
/// Borrador del presupuesto y sus líneas (SPEC-TAL-002 §6.1 puntos 3 y 4; IT-498, OC-09). TAL no suma, no redondea ni aplica impuestos o descuentos: cada cambio recalcula todo el borrador con
/// <see cref="ICalculoPorOrigen"/> de VEN para el cliente de la orden (el propietario, SPEC-TAL-001 N6) y guarda lo que responde. Los errores de VEN suben tal cual y revierten el cambio.
/// Orden de bloqueo (modelo común E): la orden (<c>FOR UPDATE</c>, versión), el borrador y sus líneas por número. La existencia es informativa y no reserva (BR-INV-010). Los borradores no publican
/// evento (T5); cada escritura deja renglón y bitácora y sube la versión de la orden.
/// </summary>
public sealed class ElaborarPresupuesto(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, ICalculoPorOrigen calculo, IConceptos conceptos,
    IParametros parametros, IPermisos permisos, IIntegracionOpcional<IAlmacenes> almacenes, IIntegracionOpcional<ICompatibilidad> compatibilidad)
{
    public const string ParametroManoObraLibre = "tal.concepto_mano_obra_libre";
    public const string ParametroAlmacenSurtido = "tal.almacen_surtido";
    public const string ParametroAlmacenVenta = "ven.almacen_venta";

    private sealed record FilaPresupuesto(Guid Id, int VersionNumero, bool EsComplementario, string Estado, string Moneda, bool ConImpuesto, string? Observaciones);

    private sealed record FilaLinea(
        Guid Id, int Numero, string Tipo, bool Libre, Guid ConceptoId, string Codigo, string Descripcion, string UnidadClave, string UnidadNombre, Guid? AlmacenId, Guid? TecnicoId, int? Tiempo,
        Guid? HallazgoId, string? Compatibilidad, decimal? PrecioConvenido, decimal? DescuentoManual, decimal Cantidad, string Estado, Guid PresupuestoId);

    private const string ColumnasDePresupuesto = "id, version_numero, es_complementario, estado, moneda, precios_con_impuesto, observaciones";

    private const string ColumnasDeLinea =
        "id, numero, tipo, libre, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, almacen_id, tecnico_id, tiempo_estimado_min, hallazgo_id, compatibilidad, precio_convenido, "
        + "descuento_manual, cantidad_presupuestada, estado, presupuesto_id";

    private static FilaPresupuesto LeerPresupuesto(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetInt32(1), l.GetBoolean(2), l.GetString(3), l.GetString(4), l.GetBoolean(5), Utiles.TextoONulo(l, 6));

    private static FilaLinea LeerLinea(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetInt32(1), l.GetString(2), l.GetBoolean(3), l.GetGuid(4), l.GetString(5), l.GetString(6), l.GetString(7), l.GetString(8), Utiles.GuidONulo(l, 9), Utiles.GuidONulo(l, 10),
            l.IsDBNull(11) ? null : l.GetInt32(11), Utiles.GuidONulo(l, 12), Utiles.TextoONulo(l, 13), Utiles.DecimalONulo(l, 14), Utiles.DecimalONulo(l, 15), l.GetDecimal(16), l.GetString(17), l.GetGuid(18));

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    private async Task<FilaPresupuesto?> PresupuestoAsync(Guid? id, Guid ordenId, bool soloBorrador, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var filtro = id is null ? "orden_id = @o AND estado = 'borrador'" : "id = @i";
        var fila = await sql.PrimeroAsync(
            $"SELECT {ColumnasDePresupuesto} FROM tal_presupuesto WHERE {filtro} AND empresa_id = @e AND sucursal_id = @s{(soloBorrador ? " FOR UPDATE" : string.Empty)}", LeerPresupuesto, ct,
            ("@i", id), ("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return fila;
    }

    // ---------- Crear versión ----------

    public async Task<Resultado<PresupuestoDetalle>> CrearAsync(Guid ordenId, CrearPresupuestoPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        if (p.PresupuestoId is null || p.PresupuestoId == Guid.Empty)
        {
            errores.Add(new DetalleError("presupuestoId", "Es obligatorio (identificador de la terminal)."));
        }

        if (p.EsComplementario is null)
        {
            errores.Add(new DetalleError("esComplementario", "Es obligatorio."));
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

        var presupuestoId = p.PresupuestoId!.Value;
        if (await PresupuestoAsync(presupuestoId, ordenId, soloBorrador: false, ct) is { } repetido)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.PresupuestoRepetido(new { id = repetido.Id, version = repetido.VersionNumero }));
        }

        if (!Presupuestos.AdmiteCrear(orden.Estado, p.EsComplementario!.Value))
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.PresupuestoEnEstadoNoValido(orden.Estado));
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.VersionObsoleta("La orden"));
        }

        var abierto = await sql.ListarAsync(
            "SELECT version_numero FROM tal_presupuesto WHERE orden_id = @o AND abierto_clave = 1 AND empresa_id = @e AND sucursal_id = @s", l => l.GetInt32(0), ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (abierto.Count > 0)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.BorradorAbierto(abierto[0]));
        }

        // Moneda y forma de precios de la empresa: las da VEN con el cálculo vacío para el cliente de la orden.
        var vacio = await calculo.CalcularAsync(new CalcularPorOrigenPeticion(orden.ClienteId, [], false), ct);
        if (!vacio.EsCorrecto)
        {
            return Resultado.Fallo<PresupuestoDetalle>(vacio.Error!);
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var numero = (int)await sql.ContarAsync("SELECT COALESCE(MAX(version_numero), 0) + 1 FROM tal_presupuesto WHERE orden_id = @o", ct, ("@o", ordenId));
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, es_complementario, estado, moneda, precios_con_impuesto, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @n, 0, 'borrador', @m, @ci, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", presupuestoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", numero), ("@m", vacio.Valor.Moneda), ("@ci", vacio.Valor.PreciosConImpuesto)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición creó una versión del presupuesto.", ex);
        }

        await CerrarAsync(actor, orden, "presupuesto_creado", new { presupuestoId, version = numero }, ahora, ct);
        await registro.BitacoraAsync("tal_presupuesto", presupuestoId, "alta", null, new Dictionary<string, object?> { ["ordenId"] = ordenId, ["version"] = numero, ["estado"] = Presupuestos.Borrador }, ct);
        var borrador = (await PresupuestoAsync(presupuestoId, ordenId, soloBorrador: false, ct))!;
        return Resultado.Correcto(await DetalleAsync(borrador, [], vacio.Valor, orden.Version + 1, ct));
    }

    // ---------- Líneas ----------

    public Task<Resultado<PresupuestoDetalle>> AgregarLineaAsync(Guid ordenId, LineaPeticion p, CancellationToken ct) => GuardarLineaAsync(ordenId, null, p, ct);

    public Task<Resultado<PresupuestoDetalle>> EditarLineaAsync(Guid ordenId, Guid lineaId, LineaPeticion p, CancellationToken ct) => GuardarLineaAsync(ordenId, lineaId, p, ct);

    private async Task<Resultado<PresupuestoDetalle>> GuardarLineaAsync(Guid ordenId, Guid? existente, LineaPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        if (LineasDeOrden.ValidarForma(p.Tipo, p.ConceptoId, p.Descripcion, p.Cantidad, p.PrecioConvenido, p.DescuentoManual, p.TiempoEstimadoMin) is { } forma)
        {
            return Resultado.Fallo<PresupuestoDetalle>(forma);
        }

        var faltan = new List<DetalleError>();
        if (existente is null && (p.LineaId is null || p.LineaId == Guid.Empty))
        {
            faltan.Add(new DetalleError("lineaId", "Es obligatorio (identificador de la terminal)."));
        }

        if (p.Version is null)
        {
            faltan.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (faltan.Count > 0)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.DatosInvalidos(faltan));
        }

        var lineaId = existente ?? p.LineaId!.Value;
        var (orden, borrador, error) = await CargarBorradorAsync(ordenId, p.Version!.Value, ct);
        if (error is not null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(error);
        }

        var lineas = await LineasAsync(ordenId, ct);
        var actual = lineas.FirstOrDefault(l => l.Id == lineaId);
        if (existente is null && (actual is not null || await sql.ContarAsync("SELECT COUNT(*) FROM tal_orden_linea WHERE id = @l AND empresa_id = @e", ct, ("@l", lineaId), ("@e", actor.EmpresaId)) > 0))
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.LineaRepetida());
        }

        if (existente is not null)
        {
            if (actual is null)
            {
                return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.NoExiste("La línea"));
            }

            if (actual.Estado != LineasDeOrden.Propuesta || actual.PresupuestoId != borrador!.Id)
            {
                return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.LineaFueraDelBorrador());
            }
        }

        var datos = await ResolverAsync(orden!, p, ct);
        if (!datos.EsCorrecto)
        {
            return Resultado.Fallo<PresupuestoDetalle>(datos.Error!);
        }

        var d = datos.Valor;
        var ahora = Utiles.Truncar(reloj.Ahora);
        (string, object?)[] valores =
        [
            ("@t", d.Tipo), ("@c", d.Concepto.Id), ("@lib", d.Libre), ("@cod", d.Concepto.Codigo), ("@des", d.Descripcion), ("@uc", d.Concepto.UnidadClave ?? string.Empty),
            ("@un", d.Concepto.UnidadNombre ?? string.Empty), ("@me", d.Concepto.ManejaExistencias), ("@alm", d.AlmacenId), ("@tec", p.TecnicoId), ("@tie", p.TiempoEstimadoMin), ("@h", p.HallazgoId),
            ("@cmp", d.Compatibilidad), ("@pc", p.PrecioConvenido), ("@dm", p.DescuentoManual), ("@can", p.Cantidad), ("@l", lineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId),
        ];
        if (existente is null)
        {
            var numero = lineas.Count == 0 ? 1 : lineas.Max(l => l.Numero) + 1;
            try
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO tal_orden_linea (id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, libre, codigo, descripcion, unidad_clave, unidad_nombre, "
                    + "maneja_existencias, almacen_id, tecnico_id, tiempo_estimado_min, hallazgo_id, compatibilidad, precio_convenido, descuento_manual, cantidad_presupuestada, estado, "
                    + $"{Utiles.ColumnasDeCreacion}) VALUES (@l, @e, @s, @o, @n, @p, @t, @c, @lib, @cod, @des, @uc, @un, @me, @alm, @tec, @tie, @h, @cmp, @pc, @dm, @can, 'propuesta', {Utiles.ValoresDeCreacion})",
                    ct, Utiles.Origen(actor, ahora).Con([.. valores, ("@o", ordenId), ("@n", numero), ("@p", borrador!.Id)]));
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                throw new OperacionGanadaPorOtraException("Otra petición registró esta línea.", ex);
            }
        }
        else
        {
            _ = await sql.EjecutarAsync(
                "UPDATE tal_orden_linea SET tipo = @t, concepto_id = @c, libre = @lib, codigo = @cod, descripcion = @des, unidad_clave = @uc, unidad_nombre = @un, maneja_existencias = @me, "
                + "almacen_id = @alm, tecnico_id = @tec, tiempo_estimado_min = @tie, hallazgo_id = @h, compatibilidad = @cmp, precio_convenido = @pc, descuento_manual = @dm, "
                + $"cantidad_presupuestada = @can, {Utiles.AsignacionDeCambio} WHERE id = @l AND empresa_id = @e AND sucursal_id = @s", ct, Utiles.Origen(actor, ahora).Con(valores));
        }

        var nuevos = new Dictionary<string, object?>
        {
            ["tipo"] = d.Tipo,
            ["conceptoId"] = d.Concepto.Id,
            ["descripcion"] = d.Descripcion,
            ["cantidad"] = p.Cantidad,
            ["precioConvenido"] = p.PrecioConvenido,
            ["descuentoManual"] = p.DescuentoManual,
            ["almacenId"] = d.AlmacenId,
            ["hallazgoId"] = p.HallazgoId,
            ["tecnicoId"] = p.TecnicoId,
        };
        var anteriores = actual is null ? null : new Dictionary<string, object?>
        {
            ["tipo"] = actual.Tipo,
            ["conceptoId"] = actual.ConceptoId,
            ["descripcion"] = actual.Descripcion,
            ["cantidad"] = actual.Cantidad,
            ["precioConvenido"] = actual.PrecioConvenido,
            ["descuentoManual"] = actual.DescuentoManual,
            ["almacenId"] = actual.AlmacenId,
            ["hallazgoId"] = actual.HallazgoId,
            ["tecnicoId"] = actual.TecnicoId,
        };
        return await RecalcularYCerrarAsync(actor, orden!, borrador!, existente is null ? "linea_agregada" : "linea_editada", lineaId, anteriores, nuevos, ahora, ct);
    }

    public async Task<Resultado<PresupuestoDetalle>> RetirarLineaAsync(Guid ordenId, Guid lineaId, int? version, CancellationToken ct)
    {
        RequerirTransaccion();
        var actor = Actor.De(contexto.SesionRequerida);
        if (version is null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.DatoInvalido("version", "Es obligatoria: la de la orden que se consultó."));
        }

        var (orden, borrador, error) = await CargarBorradorAsync(ordenId, version.Value, ct);
        if (error is not null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(error);
        }

        var actual = (await LineasAsync(ordenId, ct)).FirstOrDefault(l => l.Id == lineaId);
        if (actual is null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.NoExiste("La línea"));
        }

        if (actual.Estado != LineasDeOrden.Propuesta || actual.PresupuestoId != borrador!.Id)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.LineaFueraDelBorrador());
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_orden_linea SET estado = 'cancelada', motivo_cancelacion = @m, {Utiles.AsignacionDeCambio} WHERE id = @l AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@m", LineasDeOrden.MotivoRetiro), ("@l", lineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        return await RecalcularYCerrarAsync(
            actor, orden!, borrador, "linea_retirada", lineaId, new Dictionary<string, object?> { ["estado"] = LineasDeOrden.Propuesta },
            new Dictionary<string, object?> { ["estado"] = LineasDeOrden.Cancelada, ["motivo"] = LineasDeOrden.MotivoRetiro }, ahora, ct);
    }

    /// <summary>La orden bloqueada y visible, con la versión que se consultó, y su borrador bloqueado (409 <c>tal.presupuesto.sin_borrador</c> si no hay).</summary>
    private async Task<(FilaDeOrden? Orden, FilaPresupuesto? Borrador, ErrorRegla? Error)> CargarBorradorAsync(Guid ordenId, int version, CancellationToken ct)
    {
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return (null, null, ErroresTaller.NoExiste("La orden"));
        }

        if (version != orden.Version)
        {
            return (null, null, ErroresTaller.VersionObsoleta("La orden"));
        }

        var borrador = await PresupuestoAsync(null, ordenId, soloBorrador: true, ct);
        return borrador is null ? (null, null, ErroresTaller.SinBorrador()) : (orden, borrador, null);
    }

    /// <summary>Las líneas de la orden, bloqueadas en orden de número (modelo común E).</summary>
    private async Task<IReadOnlyList<FilaLinea>> LineasAsync(Guid ordenId, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        return await sql.ListarAsync(
            $"SELECT {ColumnasDeLinea} FROM tal_orden_linea WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY numero FOR UPDATE", LeerLinea, ct,
            ("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    private sealed record LineaResuelta(string Tipo, bool Libre, ConceptoResumen Concepto, string Descripcion, Guid? AlmacenId, string? Compatibilidad);

    /// <summary>Concepto del tipo que corresponde (el genérico del parámetro en la mano de obra libre), almacén, técnico, hallazgo y compatibilidad. Las referencias ajenas o inválidas son 422.</summary>
    private async Task<Resultado<LineaResuelta>> ResolverAsync(FilaDeOrden orden, LineaPeticion p, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        var tipo = LineasDeOrden.TipoGuardado(p.Tipo)!;
        var libre = tipo == LineasDeOrden.ManoObra && p.ConceptoId is null;
        Guid conceptoId;
        if (libre)
        {
            if (await ParametroGuidAsync(ParametroManoObraLibre, ct) is not { } generico)
            {
                return Resultado.Fallo<LineaResuelta>(ErroresTaller.ManoObraLibreNoConfigurada());
            }

            conceptoId = generico;
        }
        else
        {
            conceptoId = p.ConceptoId!.Value;
        }

        var concepto = await conceptos.ObtenerAsync(sesion.EmpresaId, conceptoId, ct);
        if (concepto is null || (!libre && concepto.Tipo != LineasDeOrden.TipoDeConcepto(tipo)))
        {
            return Resultado.Fallo<LineaResuelta>(libre
                ? ErroresTaller.ManoObraLibreNoConfigurada()
                : ErroresTaller.DatoInvalido("conceptoId", $"Debe ser un concepto de tipo {LineasDeOrden.TipoDeConcepto(tipo)} de la empresa."));
        }

        var errores = new List<DetalleError>();
        if (p.TecnicoId is { } tecnicoId && await sql.ContarAsync(
                "SELECT COUNT(*) FROM tal_tecnico WHERE id = @t AND empresa_id = @e AND sucursal_id = @s AND activo = 1", ct, ("@t", tecnicoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
        {
            errores.Add(new DetalleError("tecnicoId", "Debe ser un técnico activo de la sucursal."));
        }

        if (p.HallazgoId is { } hallazgoId && await sql.ContarAsync(
                "SELECT COUNT(*) FROM tal_hallazgo WHERE id = @h AND orden_id = @o AND estado <> 'descartado' AND empresa_id = @e AND sucursal_id = @s", ct,
                ("@h", hallazgoId), ("@o", orden.Id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
        {
            errores.Add(new DetalleError("hallazgoId", "Debe ser un hallazgo vigente de esta orden."));
        }

        // Almacén: solo para lo que maneja existencias y con INV habilitado; sin INV no hay reserva ni existencia (IntegracionesOpcionalesDeTaller).
        Guid? almacenId = null;
        if (concepto.ManejaExistencias && await almacenes.ObtenerAsync(ct) is { } inv)
        {
            if (p.AlmacenId is { } elegido)
            {
                if (await inv.ObtenerAsync(elegido, ct) is not { Activo: true })
                {
                    errores.Add(new DetalleError("almacenId", "Debe ser un almacén activo de la sucursal."));
                }

                almacenId = elegido;
            }
            else
            {
                almacenId = await ParametroGuidAsync(ParametroAlmacenSurtido, ct) ?? await ParametroGuidAsync(ParametroAlmacenVenta, ct) ?? await inv.UnicoVendibleAsync(ct);
                if (almacenId is null && errores.Count == 0)
                {
                    return Resultado.Fallo<LineaResuelta>(ErroresTaller.SinAlmacen());
                }
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<LineaResuelta>(ErroresTaller.DatosInvalidos(errores));
        }

        // Compatibilidad: solo refacciones, con AUT y con vehículo en la unidad. Informa; no impide nada.
        string? compatible = null;
        if (tipo == LineasDeOrden.Refaccion && await compatibilidad.ObtenerAsync(ct) is { } aut && await aut.ConfiguracionDeUnidadAsync(orden.UnidadId, ct) is { } configuracion)
        {
            var evaluada = await aut.EvaluarVariosAsync([concepto.Id], configuracion.ConfiguracionId, ct);
            compatible = evaluada.TryGetValue(concepto.Id, out var c)
                ? c.Estado switch { EstadoDeCompatibilidad.Aplica => "aplica", EstadoDeCompatibilidad.Verificar => "verificar", _ => "sin_aplicacion" }
                : "sin_aplicacion";
        }

        var descripcion = Utiles.Limpio(p.Descripcion) ?? concepto.Nombre;
        return Resultado.Correcto(new LineaResuelta(tipo, libre, concepto, descripcion.Length > LineasDeOrden.DescripcionMaxima ? descripcion[..LineasDeOrden.DescripcionMaxima] : descripcion, almacenId, compatible));
    }

    /// <summary>Un parámetro que guarda un identificador; vacío, ausente o mal formado es «sin definir».</summary>
    private async Task<Guid?> ParametroGuidAsync(string codigo, CancellationToken ct)
    {
        var parametro = await parametros.ObtenerAsync(codigo, ct);
        return parametro.EsCorrecto && Guid.TryParse(parametro.Valor.Valor, out var id) ? id : null;
    }

    /// <summary>
    /// Recalcula todas las líneas propuestas del borrador con VEN, guarda las copias de precio en cada línea y los totales en el presupuesto, y cierra la operación sobre la orden.
    /// Si VEN responde un error, sube tal cual y la transacción revierte el cambio de la línea.
    /// </summary>
    private async Task<Resultado<PresupuestoDetalle>> RecalcularYCerrarAsync(
        Actor actor, FilaDeOrden orden, FilaPresupuesto borrador, string accion, Guid lineaId, IReadOnlyDictionary<string, object?>? anteriores, IReadOnlyDictionary<string, object?> nuevos,
        DateTimeOffset ahora, CancellationToken ct)
    {
        var vivas = (await LineasAsync(orden.Id, ct)).Where(l => l.PresupuestoId == borrador.Id && l.Estado == LineasDeOrden.Propuesta).ToList();
        var resultado = await calculo.CalcularAsync(
            new CalcularPorOrigenPeticion(orden.ClienteId, [.. vivas.Select(l => new LineaPorCalcularDeOrigen(l.Id, l.ConceptoId, l.Cantidad, l.AlmacenId, l.DescuentoManual, l.PrecioConvenido, null))], true), ct);
        if (!resultado.EsCorrecto)
        {
            return Resultado.Fallo<PresupuestoDetalle>(resultado.Error!);
        }

        var calculado = resultado.Valor;
        foreach (var c in calculado.Lineas)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE tal_orden_linea SET codigo = @cod, unidad_clave = @uc, unidad_nombre = @un, lista_precio_id = @lp, precio_lista = @pl, descuento_tipo = @dt, descuento_porcentaje = @dp, "
                + $"descuento_monto = @dmo, precio_aplicado = @pa, base = @b, impuestos = @imp, importe = @i, {Utiles.AsignacionDeCambio} WHERE id = @l AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@cod", c.Codigo), ("@uc", c.Unidad.Clave), ("@un", c.Unidad.Nombre), ("@lp", c.ListaPrecioId == Guid.Empty ? null : c.ListaPrecioId), ("@pl", c.PrecioLista), ("@dt", c.Descuento.Tipo),
                    ("@dp", c.Descuento.Porcentaje), ("@dmo", c.Descuento.Monto), ("@pa", c.PrecioAplicado), ("@b", c.Base), ("@imp", c.Impuestos.Sum(x => x.Monto)), ("@i", c.Importe),
                    ("@l", c.LineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }

        var t = calculado.Totales;
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_presupuesto SET moneda = @m, precios_con_impuesto = @ci, subtotal = @st, descuento_total = @dt, impuestos = @imp, total = @tot, {Utiles.AsignacionDeCambio} "
            + "WHERE id = @p AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(
                ("@m", calculado.Moneda), ("@ci", calculado.PreciosConImpuesto), ("@st", t.Subtotal), ("@dt", t.DescuentoTotal), ("@imp", t.Impuestos), ("@tot", t.Total), ("@p", borrador.Id),
                ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));

        await CerrarAsync(actor, orden, accion, new { presupuestoId = borrador.Id, lineaId }, ahora, ct);
        await registro.BitacoraAsync("tal_orden_linea", lineaId, accion, anteriores, nuevos, ct);
        var lineas = (await LineasAsync(orden.Id, ct)).Where(l => l.PresupuestoId == borrador.Id && l.Estado == LineasDeOrden.Propuesta).ToList();
        return Resultado.Correcto(await DetalleAsync(borrador with { Moneda = calculado.Moneda, ConImpuesto = calculado.PreciosConImpuesto }, lineas, calculado, orden.Version + 1, ct));
    }

    /// <summary>Sube la versión de la orden y deja su renglón (toda operación sobre la orden o sus partes, modelo común E).</summary>
    private async Task CerrarAsync(Actor actor, FilaDeOrden orden, string accion, object detalle, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_orden SET {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@i", orden.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var ultimo = (int)await sql.ContarAsync("SELECT COALESCE(MAX(numero), 0) FROM tal_orden_evento WHERE orden_id = @o", ct, ("@o", orden.Id));
        var dominio = Orden.Rehidratar(orden.Estado, orden.EstadoDesde.UtcDateTime, ultimo);
        dominio.Registrar(accion, new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, JsonSerializer.Serialize(detalle)));
        await registro.RenglonesAsync(actor, orden.Id, dominio, ct);
    }

    /// <summary>El presupuesto con sus líneas y lo que VEN acaba de calcular. Sin <c>tal.importe.consultar</c> no viaja ningún precio ni total.</summary>
    private async Task<PresupuestoDetalle> DetalleAsync(FilaPresupuesto b, IReadOnlyList<FilaLinea> lineas, CalculoDePrecios calculado, int ordenVersion, CancellationToken ct)
    {
        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var porLinea = calculado.Lineas.ToDictionary(l => l.LineaId);
        var dtos = lineas.Select(l =>
        {
            var c = porLinea.GetValueOrDefault(l.Id);
            return new LineaOrdenDto(
                l.Id, l.Numero, l.Tipo == LineasDeOrden.ManoObra ? "manoObra" : l.Tipo, l.Libre, l.ConceptoId, l.Codigo, l.Descripcion, new UnidadDeLinea(l.UnidadClave, l.UnidadNombre),
                new CantidadesDeLinea(l.Cantidad, 0m, 0m, 0m, 0m, 0m, 0m), l.Estado, l.AlmacenId,
                c?.Existencia is { } x ? new ExistenciaDto(x.Disponible) : null,
                importes ? c?.PrecioLista : null, importes ? l.PrecioConvenido : null, importes ? c?.PrecioAplicado : null,
                importes && c is not null ? new DescuentoDto(c.Descuento.Tipo, c.Descuento.Porcentaje, c.Descuento.Monto) : null,
                importes && c is not null ? [.. c.Impuestos.Select(i => new ImpuestoDto(i.Clave, i.Nombre, i.Tasa, i.Monto))] : null,
                importes ? c?.Importe : null, l.TecnicoId, l.Tiempo, l.HallazgoId, l.Compatibilidad, []);
        }).ToList();
        var advertencias = calculado.Lineas.SelectMany(l => l.Advertencias).DistinctBy(a => a.Codigo).Select(a => new AdvertenciaDto(a.Codigo, a.Mensaje)).ToList();
        var t = calculado.Totales;
        return new PresupuestoDetalle(
            b.Id, b.VersionNumero, b.EsComplementario, b.Estado, false, null, b.Moneda, b.ConImpuesto,
            importes ? t.Subtotal : null, importes ? t.DescuentoTotal : null, importes ? t.Impuestos : null, importes ? t.Total : null,
            b.Observaciones, dtos, advertencias, null, null, null, ordenVersion);
    }
}
