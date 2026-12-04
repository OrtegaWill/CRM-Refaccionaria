using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>Cuerpo de <c>POST /inv/movimientos</c> (SPEC-INV-001 §5.1, DEC-129 punto 9). <c>AutorizacionId</c> lo agrega el reenvío tras un 428.</summary>
public sealed record PeticionDeMovimiento(
    string? Tipo, Guid? ConceptoId, Guid? AlmacenId, decimal? Cantidad, decimal? CostoUnitario, Guid? MotivoId, string? Observaciones, Guid? AutorizacionId);

/// <summary>
/// Movimiento manual: <c>entrada_ajuste</c>, <c>salida_ajuste</c> o <c>salida_merma</c> (DEC-129 punto 9). <b>No es un atajo del ajuste:</b> quien no tiene
/// <c>inv.ajuste.autorizar</c> con límite suficiente recibe 428 con esa acción; la autorización se liga a tipo, producto, almacén, cantidad, motivo y, en entradas, al costo
/// (BR-CORE-004, BR-INV-005), y se usa una sola vez. Además, una salida sin disponible pide la excepción de existencia
/// negativa (BR-INV-006), ligada a tipo, producto, almacén, cantidad y motivo.
/// </summary>
public sealed class RegistrarMovimientoManual(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, LibroDeMovimientos libro, IPermisos permisos, IAutorizaciones autorizaciones, IMotivos motivos, RegistroDeCambios registro,
    IGeneradorIdentificador identificadores, ConsultarExistencias consultas)
{
    public const string AccionDeAjuste = PermisosDeInventarios.AjusteAutorizar;

    public const string DocumentoTipo = "inv.movimiento_manual";

    /// <summary>Lo que respalda una autorización de movimiento manual: la misma operación da el mismo identificador al reenviarla. Lleva el motivo porque es parte de lo que
    /// el autorizador aprueba (BR-CORE-004). Una autorización dada con la fórmula anterior, sin motivo, ya no coincide: se rechaza y hay que pedirla de nuevo.</summary>
    internal static Guid DocumentoDe(string tipo, Guid conceptoId, Guid almacenId, Guid motivoId, decimal? costo) =>
        Utiles.IdentificadorDe($"{DocumentoTipo}|{tipo}|{conceptoId}|{almacenId}|{motivoId}|{(costo is { } c ? Utiles.Texto(c) : "-")}");

    /// <summary>Lo que respalda la excepción de existencia negativa (BR-INV-006): el origen de un movimiento manual es nuevo en cada intento, así que se liga a lo que no
    /// cambia al reenviar: tipo, producto, almacén, cantidad y motivo.</summary>
    private static Guid DocumentoDeNegativo(string tipo, Guid conceptoId, Guid almacenId, decimal cantidad, Guid motivoId) =>
        Utiles.IdentificadorDe($"{DocumentoTipo}|negativo|{tipo}|{conceptoId}|{almacenId}|{Utiles.Texto(cantidad)}|{motivoId}");

    public Task<Resultado<MovimientoDto>> EjecutarAsync(SesionActual sesion, PeticionDeMovimiento datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var actor = Actor.De(sesion);
                var errores = new List<DetalleError>();
                var tipo = datos.Tipo ?? string.Empty;
                if (!TiposDeMovimiento.Manuales.Contains(tipo))
                {
                    errores.Add(new DetalleError("tipo", "Debe ser entrada_ajuste, salida_ajuste o salida_merma."));
                }

                if (datos.ConceptoId is null)
                {
                    errores.Add(new DetalleError("conceptoId", "Es obligatorio."));
                }

                if (datos.AlmacenId is null)
                {
                    errores.Add(new DetalleError("almacenId", "Es obligatorio."));
                }

                var cantidad = Validacion.CantidadPositiva("cantidad", datos.Cantidad, errores);
                var observaciones = Validacion.TextoOpcional("observaciones", datos.Observaciones, 500, errores);
                var entrada = TiposDeMovimiento.SentidoDe(tipo) == 1;
                var costo = entrada ? Validacion.Costo("costoUnitario", datos.CostoUnitario, errores) : 0m;
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<MovimientoDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                if (entrada)
                {
                    // Escribir un costo exige el mismo permiso que verlo (SPEC-INV-001 §5.1).
                    if (datos.CostoUnitario is null)
                    {
                        return Resultado.Fallo<MovimientoDto>(ErroresInventarios.CostoRequerido());
                    }

                    if (!await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct))
                    {
                        return Resultado.Fallo<MovimientoDto>(ErroresInventarios.PermisoDenegado());
                    }
                }

                if (datos.MotivoId is not { } motivoId || !await motivos.ExisteActivoAsync(sesion.EmpresaId, motivoId, ct))
                {
                    return Resultado.Fallo<MovimientoDto>(ErroresInventarios.MotivoNoValido());
                }

                var conceptoId = datos.ConceptoId!.Value;
                var almacenId = datos.AlmacenId!.Value;
                var unidad = libro.Nueva(actor);
                var bloqueo = await unidad.BloquearAsync([(conceptoId, almacenId)], true, ct);
                if (!bloqueo.EsCorrecto)
                {
                    return Resultado.Fallo<MovimientoDto>(bloqueo.Error!);
                }

                // Autorización del ajuste: solo si quien opera no la tiene con límite suficiente. Antes de mover nada.
                Guid? autorizacionDelAjuste = null;
                var negativoPedido = datos.AutorizacionId;
                var concedido = (await permisos.DeLaSesionAsync(ct)).De(AccionDeAjuste);
                if (concedido is null || (concedido.Limite is { } limite && limite < cantidad))
                {
                    var detalles = await DetallesDeAutorizacion.ArmarAsync(
                        conceptos, sesion.EmpresaId,
                        [
                            new DetalleDeAutorizacion("Almacén", await DetallesDeAutorizacion.NombreDeAlmacenAsync(sql, sesion.EmpresaId, sesion.SucursalId, almacenId, ct)),
                            new DetalleDeAutorizacion("Motivo", await motivos.DescripcionAsync(sesion.EmpresaId, motivoId, ct) ?? string.Empty),
                        ],
                        [(conceptoId, entrada ? cantidad : -cantidad)], true, ct);
                    var peticion = new PeticionDeAutorizacion(
                        AccionDeAjuste, DocumentoTipo, DocumentoDe(tipo, conceptoId, almacenId, motivoId, entrada ? costo : null), cantidad, UnidadDeValor.Cantidad, concedido?.Limite ?? 0m, true, datos.AutorizacionId, null,
                        tipo == "salida_merma" ? "Merma de inventario" : entrada ? "Entrada manual de inventario" : "Salida manual de inventario", detalles);
                    var saldo = unidad.Saldo(conceptoId, almacenId);
                    var faltaDisponible = !entrada && Saldos.Faltante(cantidad, saldo.Disponible) > 0;
                    var autorizada = await autorizaciones.ExigirAsync(peticion, ct);

                    // Un movimiento que necesita las dos autorizaciones (ajuste y existencia negativa) trae en el reenvío la última que se pidió: si no es del ajuste,
                    // se busca la del ajuste ya aprobada y sin usar (misma persona, misma acción, mismo documento y mismo valor).
                    if (!autorizada.EsCorrecto && faltaDisponible && datos.AutorizacionId is not null)
                    {
                        autorizada = await autorizaciones.ExigirAsync(peticion with { AutorizacionId = null }, ct);
                    }

                    if (!autorizada.EsCorrecto)
                    {
                        return Resultado.Fallo<MovimientoDto>(autorizada.Error!);
                    }

                    autorizacionDelAjuste = autorizada.Valor;
                    if (autorizada.Valor == datos.AutorizacionId)
                    {
                        negativoPedido = null;
                    }
                }

                var id = identificadores.Nuevo();
                var aplicado = await unidad.AplicarAsync(
                    new SolicitudDeMovimiento
                    {
                        Origen = new OrigenDocumento(OrigenesDeInventario.Manual, id, identificadores.Nuevo()),
                        Tipo = tipo,
                        Sentido = entrada ? 1 : -1,
                        ConceptoId = conceptoId,
                        AlmacenId = almacenId,
                        Cantidad = cantidad,
                        CostoUnitario = entrada ? costo : null,
                        AutorizacionId = negativoPedido,
                        DocumentoDeNegativo = DocumentoDeNegativo(tipo, conceptoId, almacenId, cantidad, motivoId),
                        AutorizacionConsumidaId = autorizacionDelAjuste,
                        MotivoId = motivoId,
                        Observaciones = observaciones,
                    },
                    ct);
                if (!aplicado.EsCorrecto)
                {
                    return Resultado.Fallo<MovimientoDto>(aplicado.Error!);
                }

                await unidad.GuardarAsync(ct);
                var movimiento = aplicado.Valor.Resultado;

                // La bitácora no lleva costos: quien la lee no necesariamente puede verlos.
                await registro.BitacoraAsync(
                    "inv_movimiento", movimiento.MovimientoId, "registrar_manual", null,
                    new Dictionary<string, object?>
                    {
                        ["tipo"] = tipo,
                        ["conceptoId"] = conceptoId,
                        ["almacenId"] = almacenId,
                        ["cantidad"] = cantidad,
                        ["motivoId"] = motivoId,
                        ["existenciaResultante"] = movimiento.ExistenciaResultante,
                    },
                    ct, autorizacionDelAjuste);
                return await consultas.ObtenerMovimientoAsync(sesion, movimiento.MovimientoId, ct);
            },
            cancelacion);
    }
}

/// <summary>El módulo INV sabe si un producto ya tiene movimientos: CAT lo pregunta para no cambiar su unidad de medida (DEC-116 punto 7).</summary>
public sealed class OperacionesDeInventarios(ComandosSql sql) : IOperacionesDeConcepto
{
    public async Task<bool> TieneOperacionesAsync(Guid empresaId, Guid conceptoId, CancellationToken cancelacion) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM (SELECT 1 FROM inv_movimiento WHERE empresa_id = @e AND concepto_id = @c LIMIT 1) x", cancelacion, ("@e", empresaId), ("@c", conceptoId)) > 0;
}
