using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Condiciones de cierre y cierre técnico principal (SPEC-TAL-004 §6.1 puntos 1, 2 filas 14 a 16, 3, 5, 6 y 11; SPEC-TAL-001 OC-18; IT-538). El cierre crea el documento comercial y nadie más;
/// no mueve inventario (BR-TAL-010): cada refacción viaja a VEN surtida por origen (BR-VEN-011). Orden de bloqueo: orden, líneas, autorización (CORE), anticipos y folio (VEN), y al final
/// renglones, bitácora y evento. Si VEN falla, nada cambia: se devuelve el fallo y la transacción se revierte entera. IT-539 (OC-18b): nuevo cierre con el documento principal cancelado
/// (fila 17) y cobro complementario (DEC-266).
/// </summary>
public sealed partial class CierreTecnico(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, ConsultarOrdenes consulta, RegistroDeTaller registro, IReloj reloj, IPermisos permisos,
    IAutorizaciones autorizaciones, IAnticipos anticipos, IDocumentosPorOrigen documentos, IConsultaDeDocumentos lecturaDeDocumentos, ICalculoPorOrigen calculo, ITerceros terceros,
    IIntegracionOpcional<IReservas> reservas, IGeneradorIdentificador identificadores)
{
    public const string MotivoDeAsignacion = "Cierre técnico de la orden";
    public const string AnticipoPorDevolver = "tal.cierre.anticipo_por_devolver";

    private const string DocumentoCancelado = "cancelado";

    private static readonly string[] CodigosNoVendibles = ["ven.concepto.inactivo", "ven.cliente.no_valido", "ven.cliente.bloqueado"];

    /// <summary>Lo que deciden las condiciones y el documento, calculado una sola vez para el GET y para el cierre.</summary>
    /// <summary>Un cierre vigente de la orden (principal o complementario) y su documento en VEN.</summary>
    private sealed record CierreVigente(Guid Id, string Clase, Guid? DocumentoId, string? Folio);

    private sealed record Verificacion(
        IReadOnlyList<CondicionDeCierre> Condiciones, IReadOnlyList<LineaParaCierre> Lineas, IReadOnlyDictionary<Guid, decimal> ACobrar, IReadOnlyList<LineaPorCalcularDeOrigen> Cobrar,
        IReadOnlyDictionary<Guid, (CopiaFirme Firme, decimal PrecioAplicado, decimal Descuento)> Firmes, CalculoDePrecios? Calculo);

    // ---------- GET …/condiciones-cierre ----------

    /// <summary>Calcula con la misma función que el cierre; no guarda nada. Nulo si la orden no existe para la sesión.</summary>
    public async Task<Resultado<CondicionesDeCierreRespuesta>?> CondicionesAsync(Guid ordenId, CancellationToken ct)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        var orden = await consulta.CargarAsync(ordenId, bloquear: false, ct);
        if (orden is null)
        {
            return null;
        }

        var filas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: false, ct);
        var v = await VerificarCondicionesCierreAsync(actor, orden, filas, [], Cierre.YaCerrada(orden.Estado), ct);
        if (!v.EsCorrecto)
        {
            return Resultado.Fallo<CondicionesDeCierreRespuesta>(v.Error!);
        }

        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var calculadas = v.Valor.Calculo?.Lineas.ToDictionary(l => l.LineaId) ?? [];
        var lineas = v.Valor.Lineas
            .Where(l => l.Estado is AutorizacionesDelCliente.Autorizada or Refacciones.Realizada)
            .Select(l => new LineaDeCierreDto(
                l.Id, ArmadoDePresupuesto.TipoApi(l.Tipo), l.Estado, l.Autorizada, l.Consumida, v.Valor.ACobrar.GetValueOrDefault(l.Id), l.NoCobrada,
                importes ? calculadas.GetValueOrDefault(l.Id)?.Importe ?? 0m : null))
            .ToList();
        TotalesDeCierreDto? documento = null;
        List<AnticipoDeCierreDto>? deLaOrden = null;
        decimal? porPagar = null;
        if (importes)
        {
            var t = v.Valor.Calculo?.Totales;
            documento = new TotalesDeCierreDto(t?.Subtotal ?? 0m, t?.Impuestos ?? 0m, t?.Total ?? 0m);
            var reparto = Repartir(await AnticiposConSaldoAsync(orden, ct), documento.Total);
            deLaOrden = [.. reparto.Select(a => new AnticipoDeCierreDto(a.Anticipo.Id, a.Anticipo.Folio, a.Anticipo.Saldo, a.AAplicar))];
            porPagar = documento.Total - reparto.Sum(a => a.AAplicar);
        }

        return Resultado.Correcto(new CondicionesDeCierreRespuesta(
            v.Valor.Condiciones.All(c => c.Cumple), [.. v.Valor.Condiciones.Select(CondicionDeCierreDto.De)], lineas, documento, deLaOrden, porPagar, orden.Version));
    }

    // ---------- POST …/cerrar ----------

    public async Task<Resultado<CierreRespuesta>> CerrarAsync(Guid ordenId, CerrarOrdenPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("El cierre se ejecuta dentro de la transacción de la operación.");
        }

        var actor = Actor.De(contexto.SesionRequerida);
        var nuevos = p.ConsumosNoCobrados ?? [];
        List<DetalleError> errores = nuevos.Count == 0 ? [] : Cancelacion.ValidarConsumos(nuevos).Select(d => d with { Campo = d.Campo.Replace("consumos", "consumosNoCobrados", StringComparison.Ordinal) }).ToList();
        if (p.CierreId is null || p.CierreId == Guid.Empty)
        {
            errores.Add(new DetalleError("cierreId", "Es obligatorio: lo genera la terminal."));
        }

        if (p.TotalEsperado is not { } esperado || esperado < 0m)
        {
            errores.Add(new DetalleError("totalEsperado", "Es obligatorio: el total que se mostró (0 si no hay nada que cobrar)."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatoria: la de la orden que se consultó."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<CierreRespuesta>(ErroresTaller.DatosInvalidos(errores));
        }

        // 1. La orden bloqueada. Un cierreId que ya existe, o la orden ya cerrada con su cierre vigente: 200 con lo que existe, sin comparar versión ni cuerpo (AC-TAL-12).
        var orden = await consulta.CargarAsync(ordenId, bloquear: true, ct);
        if (orden is null)
        {
            return Resultado.Fallo<CierreRespuesta>(ErroresTaller.NoExiste("La orden"));
        }

        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        // El identificador es único en toda la base: el de otra orden, o de otra sucursal, es 409 sin decir de quién es; solo el de esta orden y esta sucursal se repite.
        var existente = (await sql.ListarAsync(
            "SELECT orden_id = @o AND sucursal_id = @s AND clase = 'principal' FROM tal_cierre WHERE id = @c AND empresa_id = @e", l => Convert.ToInt64(l.GetValue(0), CultureInfo.InvariantCulture) == 1, ct,
            ("@c", p.CierreId), ("@o", ordenId), ("@s", actor.SucursalId), ("@e", actor.EmpresaId))).ToList();
        if (existente.Count > 0)
        {
            return existente[0]
                ? Resultado.Correcto(await RespuestaGuardadaAsync(actor, orden, p.CierreId!.Value, importes, ct))
                : Resultado.Fallo<CierreRespuesta>(ErroresTaller.CierreDeOtraOrden(p.CierreId!.Value));
        }

        // Con la orden ya cerrada, el principal vigente responde la repetición, salvo antes de la entrega con su documento cancelado en VEN: ahí es un nuevo cierre (fila 17).
        // VEN no avisa de la cancelación; se le pregunta aquí, con la orden bloqueada (una cancelación sin confirmar no se ve y esto queda como repetición).
        var vigentes = Cierre.YaCerrada(orden.Estado) ? await VigentesAsync(actor, ordenId, ct) : [];
        CierreVigente? reemplaza = null;
        if (vigentes.FirstOrDefault(c => c.Clase == Cierre.Principal) is { } principal)
        {
            if (!Cierre.AdmiteNuevoCierre(orden.Estado, await CanceladoAsync(principal.DocumentoId, ct)))
            {
                return Resultado.Correcto(await RespuestaGuardadaAsync(actor, orden, principal.Id, importes, ct));
            }

            reemplaza = principal;
        }

        if (p.Version != orden.Version)
        {
            return Resultado.Fallo<CierreRespuesta>(ErroresTaller.VersionObsoleta("La orden"));
        }

        if (!Cierre.AdmiteCerrar(orden.Estado) && reemplaza is null)
        {
            return Resultado.Fallo<CierreRespuesta>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        // El complementario vigente se reemplaza con el principal solo si su documento también está cancelado (VEN no cancela el principal antes, DEC-266 (3)).
        var complementario = vigentes.FirstOrDefault(c => c.Clase == Cierre.Complementario);
        if (reemplaza is not null && complementario is not null && !await CanceladoAsync(complementario.DocumentoId, ct))
        {
            return Resultado.Fallo<CierreRespuesta>(ErroresTaller.ComplementarioVigente(complementario.Id, complementario.Folio));
        }

        // 2. Líneas bloqueadas; las condiciones (todas juntas) y que cada no cobrada esté entre cero y lo consumido sin clasificar.
        var filas = await EscrituraDePresupuesto.LineasAsync(sql, actor, ordenId, bloquear: true, ct);
        var nuevoCierre = reemplaza is not null;
        var previa = await VerificarCondicionesCierreAsync(actor, orden, filas, [], nuevoCierre, ct);
        if (!previa.EsCorrecto)
        {
            return Resultado.Fallo<CierreRespuesta>(previa.Error!);
        }

        if (previa.Valor.Condiciones.Where(c => !c.Cumple).Select(c => (object)CondicionDeCierreDto.De(c)).ToList() is { Count: > 0 } fallan)
        {
            return Resultado.Fallo<CierreRespuesta>(ErroresTaller.CierrePendiente(fallan));
        }

        var (ajenas, exceden) = Cierre.ValidarNoCobrados(orden.Estado, previa.Valor.Lineas.ToDictionary(l => l.Id), nuevos);
        if (ajenas.Count > 0)
        {
            return Resultado.Fallo<CierreRespuesta>(ErroresTaller.DatosInvalidos(ajenas));
        }

        if (exceden.Count > 0)
        {
            return Resultado.Fallo<CierreRespuesta>(ErroresTaller.ExcedeLoConsumido(exceden));
        }

        // El documento con lo nuevo no cobrado: se calcula otra vez y se compara con lo que se mostró (nunca se ajusta solo).
        var v = previa.Valor;
        if (nuevos.Count > 0)
        {
            var conNuevos = await VerificarCondicionesCierreAsync(actor, orden, filas, nuevos, nuevoCierre, ct);
            if (!conNuevos.EsCorrecto)
            {
                return Resultado.Fallo<CierreRespuesta>(conNuevos.Error!);
            }

            v = conNuevos.Valor;
        }

        var total = v.Calculo?.Totales.Total ?? 0m;
        if (p.TotalEsperado != total)
        {
            return Resultado.Fallo<CierreRespuesta>(ErroresTaller.TotalCambio(importes ? v.Calculo : null));
        }

        // 3. Con algo no cobrado, un solo 428 por cierre: valor Σ precio × cantidad, límite 0; las tres clasificaciones lo piden (N4).
        var porId = filas.ToDictionary(l => l.Id);
        Guid? autorizacionId = null;
        if (nuevos.Count > 0)
        {
            var valor = decimal.Round(nuevos.Sum(c => (porId[c.LineaId!.Value].PrecioAplicado ?? 0m) * c.Cantidad!.Value), 4, MidpointRounding.AwayFromZero);
            var detalles = new List<DetalleDeAutorizacion> { new("Folio", orden.Folio) };
            detalles.AddRange(nuevos.Take(11).Select(c =>
            {
                var l = porId[c.LineaId!.Value];
                return new DetalleDeAutorizacion(Recortar($"{l.Codigo} {l.Descripcion}", 120), $"{Cantidad(c.Cantidad!.Value)} · {c.Clasificacion}");
            }));
            var autorizada = await autorizaciones.ExigirAsync(
                new PeticionDeAutorizacion(
                    PermisosDeTaller.ConsumoNoCobradoAutorizar, Cancelacion.DocumentoDeAutorizacion, ordenId, valor, UnidadDeValor.Importe, 0m, MotivoRequerido: true, AutorizacionId: p.AutorizacionId,
                    Descripcion: "Refacciones consumidas que no se cobran al cerrar", Detalles: detalles, ReservadoParaQuienAutoriza: !importes), ct);
            if (!autorizada.EsCorrecto)
            {
                return Resultado.Fallo<CierreRespuesta>(autorizada.Error!);
            }

            autorizacionId = autorizada.Valor;
        }

        var numero = (int)await sql.ContarAsync(
            "SELECT COALESCE(MAX(numero), 0) + 1 FROM tal_cierre WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var cierreId = p.CierreId!.Value;
        var advertencias = new List<string>();
        DocumentoPorOrigenCreado? documento = null;
        var lineasDeDocumento = new Dictionary<Guid, Guid>();

        // 4 y 5. Anticipos del más antiguo al más reciente hasta cubrir el total, y el documento por origen con la copia firme, surtido por origen en las refacciones.
        var conSaldo = await AnticiposConSaldoAsync(orden, ct);
        var reparto = Repartir(conSaldo, total);
        if (v.Cobrar.Count > 0)
        {
            var lineas = LineasDelDocumento(v.Cobrar, porId, v.Firmes, await CostosAsync(actor, ordenId, ct), lineasDeDocumento);
            var creado = await documentos.CrearAsync(
                new CrearDocumentoPorOrigenComando(
                    identificadores.Nuevo(), orden.ClienteId, new OrigenDeDocumento(Cierre.OrigenDeDocumento, ordenId), ClaseDeDocumento.Principal, lineas,
                    [.. reparto.Where(a => a.AAplicar > 0m).Select(a => new AnticipoAAplicar(a.Anticipo.Id, a.AAplicar))], p.TotalEsperado!.Value,
                    $"{Cierre.OrigenDeDocumento}:{ordenId}:{Cierre.Principal}:{numero}", UnidadParaElDocumento(orden)), ct);
            if (!creado.EsCorrecto)
            {
                return Resultado.Fallo<CierreRespuesta>(creado.Error!);
            }

            if (creado.Valor.YaExistia)
            {
                // VEN ya tenía el principal vigente de la orden: otra petición cerró primero; se repite la operación y responde ese cierre.
                throw new OperacionGanadaPorOtraException("Otra petición cerró la orden.");
            }

            documento = creado.Valor;
        }

        if (reparto.Any(a => a.Anticipo.Saldo > a.AAplicar))
        {
            advertencias.Add(AnticipoPorDevolver);
        }

        // 6. Cierre, sus líneas y lo no cobrado; cantidades cobradas; la orden pasa por terminada a lista_entrega; se sueltan técnico y bahía.
        var ahora = Utiles.Truncar(reloj.Ahora);
        if (reemplaza is not null)
        {
            // Fila 17: el cierre anterior (y su complementario con documento cancelado) pasa a reemplazado antes de que nazca el vigente; la llave (vigente_clave, clase) lo exige.
            var anteriores = new List<Guid> { reemplaza.Id };
            if (complementario is not null)
            {
                anteriores.Add(complementario.Id);
            }

            await ReemplazarAsync(actor, anteriores, ahora, ct);
        }

        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_cierre (id, empresa_id, sucursal_id, orden_id, numero, clase, estado, documento_id, documento_folio, total, autorizacion_id, cerro_id, momento, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @n, 'principal', 'vigente', @d, @f, @t, @a, @u, @ahora, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", cierreId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@n", numero), ("@d", documento?.DocumentoId), ("@f", documento?.Folio),
                    ("@t", documento?.Total ?? 0m), ("@a", autorizacionId)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            throw new OperacionGanadaPorOtraException("Otra petición cerró la orden.", ex);
        }

        foreach (var (lineaId, documentoLinea) in lineasDeDocumento)
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_cierre_linea (id, empresa_id, sucursal_id, cierre_id, orden_linea_id, documento_linea_id, cantidad, {Utiles.ColumnasDeCreacion}) "
                + $"VALUES (@id, @e, @s, @c, @l, @dl, @q, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", identificadores.Nuevo()), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@c", cierreId), ("@l", lineaId), ("@dl", documentoLinea), ("@q", v.ACobrar[lineaId])));
        }

        var noCobrados = new List<ConsumoNoCobradoDto>();
        foreach (var c in nuevos)
        {
            var id = identificadores.Nuevo();
            var clasificacion = Cancelacion.Clasificaciones[c.Clasificacion!];
            var motivo = c.Motivo!.Trim();
            _ = await sql.EjecutarAsync(
                "INSERT INTO tal_consumo_no_cobrado (id, empresa_id, sucursal_id, orden_id, orden_linea_id, cierre_id, cantidad, clasificacion, motivo, autorizacion_id, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @s, @o, @l, @c, @q, @cl, @m, @a, {Utiles.ValoresDeCreacion})", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@o", ordenId), ("@l", c.LineaId), ("@c", cierreId), ("@q", c.Cantidad), ("@cl", clasificacion), ("@m", motivo),
                    ("@a", autorizacionId)));
            noCobrados.Add(new ConsumoNoCobradoDto(id, ordenId, c.LineaId!.Value, c.Cantidad!.Value, Cancelacion.ClasificacionApi(clasificacion), motivo, autorizacionId, ahora));
        }

        foreach (var l in v.Lineas.Where(l => Cierre.EntraAlDocumento(orden.Estado, l)))
        {
            var cargo = Cierre.EsCargoPorDiagnostico(orden.Estado, l.Tipo, l.Estado);
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_orden_linea SET cantidad_cobrada = @q{(cargo ? ", estado = 'realizada', cantidad_consumida = cantidad_autorizada" : string.Empty)}, {Utiles.AsignacionDeCambio} "
                + "WHERE id = @l AND orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(("@q", v.ACobrar.GetValueOrDefault(l.Id)), ("@l", l.Id), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }

        var dominio = await EscrituraDePresupuesto.DominioAsync(registro, actor, orden, ct);
        var contextoDeCambio = new ContextoDeCambio(
            actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null,
            JsonSerializer.Serialize(new { cierreId, documentoId = documento?.DocumentoId, folio = documento?.Folio, reemplazaA = reemplaza?.Id }), autorizacionId);
        foreach (var (destino, accion) in new[] { (EstadosDeOrden.Terminada, "cerrar"), (EstadosDeOrden.ListaEntrega, "lista_entrega") })
        {
            var cambio = dominio.CambiarEstado(destino, accion, contextoDeCambio);
            if (!cambio.EsCorrecto)
            {
                return Resultado.Fallo<CierreRespuesta>(cambio.Error!);
            }
        }

        _ = await sql.EjecutarAsync(
            "UPDATE tal_orden SET estado = @st, estado_desde = @ahora, documento_venta_id = @d, documento_venta_folio = @f, terminada_en = @ahora, lista_entrega_en = @ahora, "
            + $"{Utiles.AsignacionDeCambio} WHERE id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@st", dominio.Estado), ("@d", documento?.DocumentoId), ("@f", documento?.Folio), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        await registro.RenglonesAsync(actor, ordenId, dominio, ct);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_asignacion SET hasta = @ahora, motivo_cambio = @m, {Utiles.AsignacionDeCambio} WHERE orden_id = @o AND hasta IS NULL AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@m", MotivoDeAsignacion), ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));

        var version = orden.Version + 1;
        var aplicados = documento?.AnticiposAplicados ?? [];
        await registro.BitacoraAsync(
            "tal_orden", ordenId, "cerrar", new Dictionary<string, object?> { ["estado"] = orden.Estado },
            new Dictionary<string, object?>
            {
                ["estado"] = EstadosDeOrden.ListaEntrega,
                ["cierreId"] = cierreId,
                ["reemplazaA"] = reemplaza?.Id,
                ["documentoId"] = documento?.DocumentoId,
                ["folio"] = documento?.Folio,
                ["autorizacionId"] = autorizacionId,
                ["consumosNoCobrados"] = noCobrados.Select(n => new { n.Id, n.LineaId, n.Cantidad, n.Clasificacion }).ToList(),
            }, ct);
        var lineasDelEvento = filas.Select(l =>
        {
            var entra = v.Lineas.First(x => x.Id == l.Id);
            var estado = Cierre.EsCargoPorDiagnostico(orden.Estado, l.Tipo, l.Estado) ? Refacciones.Realizada : l.Estado;
            var consumida = estado == Refacciones.Realizada && l.Tipo != LineasDeOrden.Refaccion ? l.Autorizada : l.Consumida;
            return new
            {
                lineaId = l.Id,
                tipo = ArmadoDePresupuesto.TipoApi(l.Tipo),
                presupuestada = l.Cantidad,
                autorizada = l.Autorizada,
                consumida,
                cobrada = Cierre.EntraAlDocumento(orden.Estado, entra) ? v.ACobrar.GetValueOrDefault(l.Id) : l.Cobrada,
                estado,
            };
        }).ToList();
        await registro.EventoAsync(
            actor, EventosDeTaller.OrdenTerminada,
            new
            {
                ordenId,
                folio = orden.Folio,
                clienteId = orden.ClienteId,
                unidadId = orden.UnidadId,
                estado = EstadosDeOrden.ACamelCase(EstadosDeOrden.ListaEntrega),
                cierre = new { id = cierreId, numero, clase = Cierre.Principal, estado = Cierre.Vigente, autorizacionId },
                lineas = lineasDelEvento,
                consumosNoCobrados = noCobrados,
                documento = documento is null ? null : new { id = documento.DocumentoId, folio = documento.Folio, total = documento.Total },
                reemplazaA = reemplaza?.Id,
                version,
                terminadaEn = ahora,
            }, ct);
        return Resultado.Correcto(new CierreRespuesta(
            cierreId, EstadosDeOrden.ACamelCase(EstadosDeOrden.ListaEntrega),
            documento is null ? null : new DocumentoDeCierreDto(documento.DocumentoId, documento.Folio, importes ? documento.Total : null, importes ? documento.SaldoPorPagar : null),
            [.. aplicados.Select(a => new AnticipoAplicadoDto(a.AnticipoId, importes ? a.Importe : null))], advertencias, version));
    }

    // ---------- VerificarCondicionesCierre ----------

    /// <summary>
    /// La única función de las condiciones (SPEC-TAL-004 §6.1 punto 5). Lo ya clasificado para cancelar (<c>cierre_id</c> nulo) cuenta como no cobrado; <paramref name="nuevos"/> son los no cobrados
    /// del cuerpo del cierre (solo cambian lo que se cobra). El total es el de VEN en su forma firme, con las cantidades a cobrar (K8).
    /// </summary>
    private async Task<Resultado<Verificacion>> VerificarCondicionesCierreAsync(
        Actor actor, FilaDeOrden orden, IReadOnlyList<FilaLinea> filas, IReadOnlyList<ConsumoPorClasificar> nuevos, bool nuevoCierre, CancellationToken ct)
    {
        // Todo lo clasificado de la orden: para cancelar (cierre_id nulo) y lo de cierres anteriores, que un nuevo cierre conserva sin volver a autorizar (DEC-266 (1)).
        var clasificadas = (await sql.ListarAsync(
            "SELECT orden_linea_id, SUM(cantidad) FROM tal_consumo_no_cobrado WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s GROUP BY orden_linea_id",
            l => (Linea: l.GetGuid(0), Cantidad: l.GetDecimal(1)), ct, ("@o", orden.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToDictionary(x => x.Linea, x => x.Cantidad);
        var lineas = filas.Select(l => new LineaParaCierre(l.Id, l.Tipo, l.Estado, l.Autorizada, l.Consumida, clasificadas.GetValueOrDefault(l.Id))).ToList();
        var pedidas = nuevos.GroupBy(n => n.LineaId!.Value).ToDictionary(g => g.Key, g => g.Sum(n => n.Cantidad!.Value));
        var aCobrar = lineas.Where(l => Cierre.EntraAlDocumento(orden.Estado, l))
            .ToDictionary(l => l.Id, l => Cierre.ACobrar(l.Tipo, l.Autorizada, l.Consumida, l.NoCobrada + pedidas.GetValueOrDefault(l.Id)));

        var abiertas = await sql.ListarAsync(
            "SELECT id FROM tal_actividad WHERE orden_id = @o AND estado IN ('pendiente', 'en_curso', 'pausada') AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id",
            l => l.GetGuid(0), ct, ("@o", orden.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var conReserva = await reservas.ObtenerAsync(ct) is { } inv
            ? [.. (await inv.ConsultarDeDocumentosAsync(EsperaDeRefacciones.OrigenDeReserva, [orden.Id], ct)).Where(r => r.Value.Estado == EsperaDeRefacciones.EstadoActiva).Select(r => r.Key)]
            : new List<Guid>();
        var ronda = (await sql.ListarAsync(
            "SELECT ronda, resultado FROM tal_control_calidad WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY ronda DESC LIMIT 1",
            l => (Ronda: (int?)l.GetInt32(0), Resultado: (string?)l.GetString(1)), ct, ("@o", orden.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).Primero();

        // Lo que VEN rechazaría: el cliente (bloqueado lo dice TER: el cálculo por origen no lo revisa, D3) o una línea al calcular.
        var porId = filas.ToDictionary(l => l.Id);
        var firmes = await CopiasFirmes.DeLaOrdenAsync(sql, actor, orden.Id, filas, ct);
        var cobrar = PorCalcular(aCobrar, porId, firmes);
        string? noVendible = null;
        CalculoDePrecios? calculado = null;
        if (cobrar.Count > 0)
        {
            var cliente = await terceros.ObtenerAsync(actor.EmpresaId, orden.ClienteId, ct);
            if (cliente is { BloqueadoVentas: true })
            {
                noVendible = CodigosNoVendibles[2];
            }

            var r = await calculo.CalcularAsync(new CalcularPorOrigenPeticion(orden.ClienteId, cobrar, false), ct);
            if (r.EsCorrecto)
            {
                calculado = r.Valor;
            }
            else if (CodigosNoVendibles.Contains(r.Error!.Codigo))
            {
                noVendible ??= r.Error.Codigo;
            }
            else
            {
                return Resultado.Fallo<Verificacion>(r.Error);
            }
        }

        var condiciones = Cierre.Verificar(new EntradaDeCondiciones(
            orden.Estado, lineas, abiertas, conReserva, ronda.Ronda, ronda.Resultado, orden.ComplementarioPendiente, noVendible, [], nuevoCierre));
        return Resultado.Correcto(new Verificacion(condiciones, lineas, aCobrar, cobrar, firmes, calculado));
    }

    // ---------- Comunes ----------

    /// <summary>Los anticipos de la orden con saldo, del más antiguo al más reciente.</summary>
    private async Task<IReadOnlyList<Anticipo>> AnticiposConSaldoAsync(FilaDeOrden orden, CancellationToken ct) =>
        [.. (await anticipos.ConsultarAsync(orden.ClienteId, new OrigenDeDocumento(Cierre.OrigenDeDocumento, orden.Id), ct)).Where(a => a.Saldo > 0m).OrderBy(a => a.CreadoEn).ThenBy(a => a.Id)];

    /// <summary>Aplica los anticipos en orden hasta cubrir el total; lo que sobra queda como saldo del anticipo (se devuelve por caja, SPEC-VEN-003).</summary>
    private static List<(Anticipo Anticipo, decimal AAplicar)> Repartir(IReadOnlyList<Anticipo> conSaldo, decimal total)
    {
        var resto = total;
        var reparto = new List<(Anticipo, decimal)>();
        foreach (var a in conSaldo)
        {
            var aplicar = Math.Min(a.Saldo, Math.Max(0m, resto));
            resto -= aplicar;
            reparto.Add((a, aplicar));
        }

        return reparto;
    }

    /// <summary>T2: el costo de cada refacción, promedio ponderado de sus entregas netas (entregas menos devoluciones, al costo de salida). Nulo sin costo o sin neto.</summary>
    private async Task<Dictionary<Guid, decimal?>> CostosAsync(Actor actor, Guid ordenId, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT orden_linea_id, SUM(IF(sentido = 'entrega', 1, -1) * cantidad * costo_unitario), SUM(IF(sentido = 'entrega', 1, -1) * cantidad) FROM tal_entrega_refaccion "
            + "WHERE orden_id = @o AND costo_unitario IS NOT NULL AND empresa_id = @e AND sucursal_id = @s GROUP BY orden_linea_id",
            l => (Linea: l.GetGuid(0), Importe: l.GetDecimal(1), Cantidad: l.GetDecimal(2)), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)))
        .ToDictionary(x => x.Linea, x => x.Cantidad > 0m ? decimal.Round(x.Importe / x.Cantidad, 4, MidpointRounding.AwayFromZero) : (decimal?)null);

    /// <summary>Los cierres vigentes de la orden: el principal y, como máximo, un complementario.</summary>
    private async Task<IReadOnlyList<CierreVigente>> VigentesAsync(Actor actor, Guid ordenId, CancellationToken ct) => await sql.ListarAsync(
        "SELECT id, clase, documento_id, documento_folio FROM tal_cierre WHERE orden_id = @o AND estado = 'vigente' AND empresa_id = @e AND sucursal_id = @s ORDER BY numero",
        l => new CierreVigente(l.GetGuid(0), l.GetString(1), Utiles.GuidONulo(l, 2), Utiles.TextoONulo(l, 3)), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    /// <summary>Si el documento está cancelado en VEN (sin documento, no: no hay qué reemplazar).</summary>
    private async Task<bool> CanceladoAsync(Guid? documentoId, CancellationToken ct) =>
        documentoId is { } id && (await lecturaDeDocumentos.ObtenerAsync(id, ct))?.Estado == DocumentoCancelado;

    /// <summary>Los cierres que dejan de ser vigentes (solo cambia el estado: <c>tal_cierre</c> admite Actualizar solo para eso).</summary>
    private async Task ReemplazarAsync(Actor actor, IReadOnlyList<Guid> cierres, DateTimeOffset ahora, CancellationToken ct)
    {
        foreach (var id in cierres)
        {
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_cierre SET estado = 'reemplazado', {Utiles.AsignacionDeCambio} WHERE id = @c AND estado = 'vigente' AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(("@c", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }
    }

    /// <summary>Lo que VEN calcula, en el orden de las líneas: con la copia firme o, sin ella (el cargo por diagnóstico, D1), con su precio guardado como convenido.</summary>
    private static List<LineaPorCalcularDeOrigen> PorCalcular(
        IReadOnlyDictionary<Guid, decimal> cantidades, Dictionary<Guid, FilaLinea> porId, IReadOnlyDictionary<Guid, (CopiaFirme Firme, decimal PrecioAplicado, decimal Descuento)> firmes) =>
        [.. cantidades.Where(a => a.Value > 0m).OrderBy(a => porId[a.Key].Numero).Select(a =>
        {
            var l = porId[a.Key];
            return firmes.TryGetValue(l.Id, out var f)
                ? new LineaPorCalcularDeOrigen(l.Id, l.ConceptoId, a.Value, l.AlmacenId, null, null, f.Firme)
                : new LineaPorCalcularDeOrigen(l.Id, l.ConceptoId, a.Value, null, null, l.PrecioAplicado ?? 0m, null);
        })];

    /// <summary>Las líneas del documento por origen; anota en <paramref name="lineasDeDocumento"/> la línea de VEN de cada línea de la orden. Las refacciones, surtidas por origen y con su costo (T2).</summary>
    private List<LineaPorOrigen> LineasDelDocumento(
        IReadOnlyList<LineaPorCalcularDeOrigen> cobrar, Dictionary<Guid, FilaLinea> porId, IReadOnlyDictionary<Guid, (CopiaFirme Firme, decimal PrecioAplicado, decimal Descuento)> firmes,
        IReadOnlyDictionary<Guid, decimal?> costos, Dictionary<Guid, Guid> lineasDeDocumento) =>
        [.. cobrar.Select(c =>
        {
            var l = porId[c.LineaId];
            var documentoLinea = identificadores.Nuevo();
            lineasDeDocumento[l.Id] = documentoLinea;
            var refaccion = l.Tipo == LineasDeOrden.Refaccion;
            var (precio, descuento) = firmes.TryGetValue(l.Id, out var f) ? (f.PrecioAplicado, (decimal?)f.Descuento) : (l.PrecioAplicado ?? 0m, null);
            return new LineaPorOrigen(
                documentoLinea, l.ConceptoId, l.Descripcion, c.Cantidad, precio, descuento, SurtidaPorOrigen: refaccion, l.Id, c.Firme, refaccion ? costos.GetValueOrDefault(l.Id) : null);
        })];

    /// <summary>La respuesta de un cierre que ya existe (repetición, AC-TAL-12): sale de lo guardado; el saldo, de VEN.</summary>
    private async Task<CierreRespuesta> RespuestaGuardadaAsync(Actor actor, FilaDeOrden orden, Guid cierreId, bool importes, CancellationToken ct)
    {
        var c = (await sql.ListarAsync(
            "SELECT documento_id, documento_folio, total, estado FROM tal_cierre WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
            l => (Documento: Utiles.GuidONulo(l, 0), Folio: Utiles.TextoONulo(l, 1), Total: l.GetDecimal(2), Vigente: l.GetString(3) == Cierre.Vigente), ct, ("@c", cierreId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)))[0];
        DocumentoDeCierreDto? documento = null;
        if (c.Documento is { } id)
        {
            var saldo = importes ? (await lecturaDeDocumentos.ObtenerAsync(id, ct))?.SaldoPorPagar : null;
            documento = new DocumentoDeCierreDto(id, c.Folio!, importes ? c.Total : null, saldo);
        }

        // Sin contrato de VEN que dé las aplicaciones de un documento: lo aplicado de cada anticipo de la orden y el aviso si aún tiene saldo. Es exacto porque los anticipos solo se aplican a
        // documentos de la orden, el complementario no los aplica (D5) y al cancelar un principal regresan a su saldo: lo aplicado vivo es del principal vigente. Un cierre reemplazado ya no
        // tiene nada aplicado (D7).
        var deLaOrden = await anticipos.ConsultarAsync(orden.ClienteId, new OrigenDeDocumento(Cierre.OrigenDeDocumento, orden.Id), ct);
        List<AnticipoAplicadoDto> aplicados = c.Documento is null || !c.Vigente ? [] : deLaOrden.Where(a => a.Aplicado > 0m).OrderBy(a => a.CreadoEn).ThenBy(a => a.Id).Select(a => new AnticipoAplicadoDto(a.Id, importes ? a.Aplicado : null)).ToList();
        return new CierreRespuesta(
            cierreId, EstadosDeOrden.ACamelCase(orden.Estado), documento, aplicados, deLaOrden.Any(a => a.Saldo > 0m) ? [AnticipoPorDevolver] : [], orden.Version);
    }

    private static string Recortar(string texto, int maximo) => texto.Length <= maximo ? texto : texto[..maximo];

    /// <summary>
    /// La unidad de la orden para el documento comercial (DEC-296 punto 2; BR-VEN-007): la copia de la orden y, solo aquí (el giro vive en TAL, regla dura 2), la placa y el número de serie
    /// cuando existen y no son ya el identificador. Se recorta a los 200 caracteres de VEN sin partir una palabra.
    /// </summary>
    internal static UnidadDelDocumento UnidadParaElDocumento(FilaDeOrden orden)
    {
        var identificador = Recortar(orden.UnidadIdentificador.Trim(), 50);
        var texto = orden.UnidadDescripcion.Trim();
        foreach (var (rotulo, valor) in new[] { ("Placa", orden.UnidadPlaca), ("VIN", orden.UnidadNumeroSerie) })
        {
            if (valor?.Trim() is { Length: > 0 } dato && !string.Equals(dato, orden.UnidadIdentificador.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                texto += (texto.Length > 0 ? ", " : string.Empty) + rotulo + " " + dato;
            }
        }

        if (texto.Length > 200)
        {
            var corte = texto[..200];
            if (!char.IsWhiteSpace(texto[200]) && corte.LastIndexOf(' ') is > 0 and var espacio)
            {
                corte = corte[..espacio];
            }

            texto = corte.TrimEnd(' ', ',');
        }

        return new UnidadDelDocumento(orden.UnidadId, identificador, texto);
    }

    private static string Cantidad(decimal c) => decimal.Round(c, 4).ToString("0.####", CultureInfo.InvariantCulture);
}
