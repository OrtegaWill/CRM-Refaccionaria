using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Aplicacion;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Api;

/// <summary>Una línea de <c>ConfirmarVentaPeticion</c>. <c>faltante</c> viaja como texto: solo <c>autorizarNegativo</c> es válido (DEC-137 punto 2); otro valor es 422.</summary>
public sealed record LineaDePeticion(
    Guid LineaId, Guid ConceptoId, decimal Cantidad, Guid? AlmacenId, decimal? PrecioManual, decimal? DescuentoManual, string? Faltante, Guid? CotizacionLineaId);

/// <summary>
/// Cuerpo de <c>POST /ven/documentos</c> (SPEC-VEN-001 §6.1). No acepta empresa, sucursal, vendedor, turno ni usuario: salen de la sesión. La terminal manda el total que vio
/// (<c>totalEsperado</c>), nunca precios ni descuentos calculados.
/// </summary>
public sealed record ConfirmarVentaPeticion(
    Guid DocumentoId, Guid? ClienteId, Guid? CotizacionId, IReadOnlyList<LineaDePeticion>? Lineas, decimal? TotalEsperado, bool? ACredito, Guid? AutorizacionId, Guid? AutorizacionCreditoId,
    string? Observaciones);

/// <summary>
/// Rutas de VEN de la venta de mostrador (SPEC-VEN-001 §6 y §6.1): calcular, confirmar sin cobro inmediato y consultar. Leen, llaman al caso de uso y responden; sin reglas.
/// La venta con cobro es de POS (<c>POST /pos/ventas</c>), que llama a <c>IConfirmacionVentas</c> dentro de su transacción.
/// </summary>
internal static class RutasDeVentas
{
    /// <summary>De REP, que aún no existe como módulo: quien lo tenga ve los documentos de todos.</summary>
    private const string ConsultarVentas = "rep.ventas.consultar";

    private const string DecisionAutorizarNegativo = "autorizarNegativo";

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);

        // Calcular lo usa quien vende y quien cotiza: la ruta pide sesión y el permiso se comprueba aquí (uno de los dos).
        grupo.MapPost("/precios/calcular", CalcularAsync).ConSesion().WithMetadata(limite);
        grupo.MapPost("/documentos", ConfirmarAsync).ConPermiso(PermisosDeVentas.VentaCrear).Idempotente().WithMetadata(limite);
        grupo.MapGet("/documentos", ListarAsync).ConSesion();
        grupo.MapGet("/documentos/{id:guid}", ObtenerAsync).ConSesion();
    }

    private static IResult SinPermiso(HttpContext http, string permiso) =>
        RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, ErroresVentas.PermisoDenegado(permiso));

    private static async Task<IResult> CalcularAsync(HttpContext http, IPermisos permisos, ICalculoPrecios calculo, CancellationToken ct)
    {
        var concedidos = await permisos.DeLaSesionAsync(ct);
        if (!concedidos.Tiene(PermisosDeVentas.VentaCrear) && !concedidos.Tiene(PermisosDeVentas.CotizacionCrear))
        {
            return SinPermiso(http, PermisosDeVentas.VentaCrear);
        }

        var peticion = await RespuestasApi.LeerAsync<CalcularPreciosPeticion>(http, ct);
        if (peticion?.Lineas is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (peticion.CotizacionId is not null || peticion.Lineas.Any(l => l.CotizacionLineaId is not null))
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresVentas.DatoInvalido("cotizacionId", "Las cotizaciones llegan con SPEC-VEN-002."));
        }

        return RespuestasApi.Respuesta(http, await calculo.CalcularAsync(peticion, ct));
    }

    private static async Task<IResult> ConfirmarAsync(HttpContext http, IConexionOperacion operacion, IConfirmacionVentas confirmacion, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<ConfirmarVentaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var lineas = peticion.Lineas ?? [];
        if (peticion.CotizacionId is not null || lineas.Any(l => l.CotizacionLineaId is not null))
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresVentas.DatoInvalido("cotizacionId", "Las cotizaciones llegan con SPEC-VEN-002."));
        }

        if (peticion.TotalEsperado is not { } totalEsperado)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresVentas.DatoInvalido("totalEsperado", "Es obligatorio: el total que se vio."));
        }

        for (var i = 0; i < lineas.Count; i++)
        {
            if (lineas[i].Faltante is { } faltante && faltante != DecisionAutorizarNegativo)
            {
                return RespuestasApi.ErrorDeRegla(http, ErroresVentas.DatoInvalido($"lineas[{i}].faltante", "Solo admite autorizarNegativo: vender lo disponible o quitar la línea cambian la venta en la pantalla."));
            }
        }

        // Sin cobro inmediato: sin pagos ni turno. La transacción es de esta ruta (o del filtro de idempotencia, que la abre antes).
        var comando = new ConfirmarVentaComando(
            peticion.DocumentoId, peticion.ClienteId, null,
            [.. lineas.Select(l => new LineaDeVenta(
                l.LineaId, l.ConceptoId, l.Cantidad, l.AlmacenId, l.PrecioManual, l.DescuentoManual, l.Faltante is null ? null : DecisionDeFaltante.AutorizarNegativo, null))],
            totalEsperado, peticion.ACredito ?? false, peticion.AutorizacionId, peticion.AutorizacionCreditoId, peticion.Observaciones, 0m, 0m, null);
        // Esta ruta es la dueña de la transacción: ante un interbloqueo la repite completa con el único reintento de la plataforma (DEC-139). Con Idempotency-Key la abre el
        // filtro, y entonces esto solo participa.
        var resultado = await ReintentoDeOperacion.EjecutarAsync(
            operacion, "ven.documento.confirmar", (_, c) => operacion.EjecutarAsync(x => confirmacion.ConfirmarAsync(comando, x), c), null, ct);
        if (resultado.EsCorrecto)
        {
            return RespuestasApi.Creado($"/api/v1/ven/documentos/{resultado.Valor.Id}", resultado.Valor);
        }

        return resultado.Error!.Codigo == ErroresVentas.DocumentoYaConfirmado
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, resultado.Error)
            : RespuestasApi.ErrorDeRegla(http, resultado.Error);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion contexto, IPermisos permisos, ConsultarDocumentos consulta, CancellationToken ct)
    {
        var concedidos = await permisos.DeLaSesionAsync(ct);
        var todos = concedidos.Tiene(ConsultarVentas);
        if (!todos && !concedidos.Tiene(PermisosDeVentas.VentaCrear))
        {
            return SinPermiso(http, PermisosDeVentas.VentaCrear);
        }

        var estado = ParametrosDeConsulta.Texto(http, "estado");
        var orden = ParametrosDeConsulta.Texto(http, "orden") ?? "-creadoEn";
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "clienteId", out var cliente)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta)
            || !ParametrosDeConsulta.TryBooleano(http, "pendienteDeCobro", out var pendiente) || !ParametrosDeConsulta.TryBooleano(http, "aCredito", out var aCredito)
            || estado is not (null or "confirmado" or "cancelado") || orden is not ("creadoEn" or "-creadoEn"))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        // Quien solo vende ve lo suyo; por folio exacto, cualquiera (devoluciones por folio; duda T10).
        var filtro = new FiltroDeDocumentos(
            ParametrosDeConsulta.Texto(http, "folio"), cliente, estado, desde, hasta, pendiente, aCredito, orden == "creadoEn", todos ? null : contexto.SesionRequerida.UsuarioId);
        return RespuestasApi.Json(await consulta.ListarAsync(filtro, pagina, ct));
    }

    private static async Task<IResult> ObtenerAsync(Guid id, HttpContext http, IPermisos permisos, IConsultaDeDocumentos consulta, CancellationToken ct)
    {
        var concedidos = await permisos.DeLaSesionAsync(ct);
        if (!concedidos.Tiene(ConsultarVentas) && !concedidos.Tiene(PermisosDeVentas.VentaCrear))
        {
            return SinPermiso(http, PermisosDeVentas.VentaCrear);
        }

        var documento = await consulta.ObtenerAsync(id, ct);
        return documento is null
            ? RespuestasApi.ErrorDeRegla(http, ErroresVentas.NoExiste("El documento"))
            : RespuestasApi.Json(Detalle(documento, concedidos.Tiene(PermisosDeCatalogo.CostoConsultar)));
    }

    /// <summary>El detalle por HTTP: el costo y el margen de cada línea se <b>omiten</b> (no van en <c>null</c>) para quien no tiene <c>cat.costo.consultar</c> (§10).</summary>
    private static Dictionary<string, object?> Detalle(DocumentoVentaDetalle d, bool verCosto) => new()
    {
        ["id"] = d.Id,
        ["folio"] = d.Folio,
        ["estado"] = d.Estado,
        ["clase"] = d.Clase,
        ["origen"] = d.Origen,
        ["cliente"] = d.Cliente,
        ["vendedor"] = d.Vendedor,
        ["turnoId"] = d.TurnoId,
        ["moneda"] = d.Moneda,
        ["preciosConImpuesto"] = d.PreciosConImpuesto,
        ["subtotal"] = d.Subtotal,
        ["descuentoTotal"] = d.DescuentoTotal,
        ["impuestos"] = d.Impuestos,
        ["total"] = d.Total,
        ["aCredito"] = d.ACredito,
        ["importeACredito"] = d.ImporteACredito,
        ["saldoPorPagar"] = d.SaldoPorPagar,
        ["lineas"] = d.Lineas.Select(l => Linea(l, verCosto)).ToList(),
        ["version"] = d.Version,
        ["creadoEn"] = d.CreadoEn,
    };

    private static Dictionary<string, object?> Linea(LineaDeDocumento l, bool verCosto)
    {
        var linea = new Dictionary<string, object?>
        {
            ["id"] = l.Id,
            ["conceptoId"] = l.ConceptoId,
            ["tipo"] = l.Tipo,
            ["codigo"] = l.Codigo,
            ["descripcion"] = l.Descripcion,
            ["unidad"] = l.Unidad,
            ["cantidad"] = l.Cantidad,
            ["listaPrecioId"] = l.ListaPrecioId,
            ["precioLista"] = l.PrecioLista,
            ["descuento"] = l.Descuento,
            ["precioAplicado"] = l.PrecioAplicado,
            ["base"] = l.Base,
            ["impuestos"] = l.Impuestos,
            ["importe"] = l.Importe,
        };
        if (verCosto && l.CostoUnitario is { } costo)
        {
            linea["costoUnitario"] = costo;
            if (l.Margen is { } margen)
            {
                linea["margen"] = margen;
            }
        }

        linea["almacenId"] = l.AlmacenId;
        linea["surtidaPorOrigen"] = l.SurtidaPorOrigen;
        linea["cantidadDevuelta"] = l.CantidadDevuelta;
        linea["autorizaciones"] = l.Autorizaciones;
        return linea;
    }
}

/// <summary>
/// Reglas de descuento (SPEC-VEN-001 §6.1): alcance de empresa, con <c>cat.precio.administrar</c>. Ese permiso es de CAT y una ruta solo puede declarar permisos de su módulo:
/// la ruta pide sesión y el permiso se comprueba aquí, en todas. Se desactivan con <c>activa: false</c>; no hay <c>DELETE</c>.
/// </summary>
internal static class RutasDeReglasDeDescuento
{
    private const string Administrar = PermisosDeCatalogo.PrecioAdministrar;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapGet("/reglas-descuento", ListarAsync).ConSesion();
        grupo.MapGet("/reglas-descuento/{id:guid}", ObtenerAsync).ConSesion();
        grupo.MapPost("/reglas-descuento", CrearAsync).ConSesion().Idempotente().WithMetadata(limite);
        grupo.MapPut("/reglas-descuento/{id:guid}", EditarAsync).ConSesion().Idempotente().WithMetadata(limite);
    }

    private static IResult SinPermiso(HttpContext http) =>
        RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, ErroresVentas.PermisoDenegado(Administrar));

    private static async Task<IResult> ObtenerAsync(Guid id, HttpContext http, IContextoOperacion contexto, IPermisos permisos, AdministrarReglasDeDescuento caso, CancellationToken ct) =>
        !await permisos.TieneAsync(Administrar, ct) ? SinPermiso(http) : RespuestasApi.Respuesta(http, await caso.ObtenerAsync(contexto.SesionRequerida, id, ct));

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion contexto, IPermisos permisos, AdministrarReglasDeDescuento caso, CancellationToken ct)
    {
        if (!await permisos.TieneAsync(Administrar, ct))
        {
            return SinPermiso(http);
        }

        var tipo = ParametrosDeConsulta.Texto(http, "tipo");
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "activa", out var activa) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto)
            || !ParametrosDeConsulta.TryGuid(http, "categoriaId", out var categoria) || !ParametrosDeConsulta.TryFecha(http, "vigenteEn", out var vigenteEn)
            || tipo is not (null or "producto" or "categoria" or "volumen" or "promocion"))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.ListarAsync(contexto.SesionRequerida, new FiltroDeReglas(tipo, activa, concepto, categoria, vigenteEn), pagina, ct));
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion contexto, IPermisos permisos, AdministrarReglasDeDescuento caso, CancellationToken ct)
    {
        if (!await permisos.TieneAsync(Administrar, ct))
        {
            return SinPermiso(http);
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeRegla>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.CrearAsync(contexto.SesionRequerida, peticion, ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/ven/reglas-descuento/{resultado.Valor.Id}", resultado.Valor) : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarAsync(Guid id, HttpContext http, IContextoOperacion contexto, IPermisos permisos, AdministrarReglasDeDescuento caso, CancellationToken ct)
    {
        if (!await permisos.TieneAsync(Administrar, ct))
        {
            return SinPermiso(http);
        }

        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeRegla>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(contexto.SesionRequerida, id, peticion with { Presentes = campos }, ct));
    }
}
