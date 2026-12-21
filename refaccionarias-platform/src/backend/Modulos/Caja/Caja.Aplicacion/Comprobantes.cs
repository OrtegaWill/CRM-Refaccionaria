using System.Text.Json.Serialization;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary><c>deEstaOperacion</c> solo va en <c>reembolsos</c> y solo cuando se pidió <c>reembolso</c>.</summary>
public sealed record PagoDeComprobanteDto(
    string FormaPagoId, string Descripcion, decimal Importe, decimal Cambio, string? Referencia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? DeEstaOperacion = null);

public sealed record LineaDeComprobanteDto(string Codigo, string Descripcion, decimal Cantidad, decimal PrecioAplicado, decimal Importe);

public sealed record ClienteDeComprobanteDto(string Nombre);

/// <summary>La unidad del cliente tal como quedó guardada en el documento (BR-VEN-007; IT-754): una copia, nunca la unidad viva de TER.</summary>
public sealed record UnidadDeComprobanteDto(string Identificador, string Descripcion);

/// <summary><c>unidad</c> se omite (no va <c>null</c>) si el documento no tiene unidad.</summary>
public sealed record DocumentoDeComprobanteDto(
    string Folio, DateTimeOffset CreadoEn, ClienteDeComprobanteDto Cliente, string Moneda, bool PreciosConImpuesto, IReadOnlyList<LineaDeComprobanteDto> Lineas, decimal Subtotal, decimal Impuestos, decimal Total,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] UnidadDeComprobanteDto? Unidad = null);

public sealed record CajaDeComprobanteDto(string Clave, string Nombre);

/// <summary>Los datos de la empresa para el encabezado. <c>direccion</c> se omite si no está configurada.</summary>
public sealed record EmpresaDeComprobanteDto(string Nombre, string IdentificadorFiscal, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Direccion);

public sealed record SucursalDeComprobanteDto(string Codigo, string Nombre, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Direccion);

/// <summary>
/// Los datos para imprimir, no un archivo. <c>empresa</c> y <c>sucursal</c> salen del contrato de CORE con lo que esté configurado (la dirección, mientras no exista, se omite);
/// <c>leyendas</c> del negocio es valor pendiente (SPEC-POS-001 duda N10): solo viaja la marca de documento de prueba (H-06, provisional por DEC-224). Nada se inventa.
/// </summary>
public sealed record ComprobanteDto(
    bool EsCopia, string Formato, EmpresaDeComprobanteDto? Empresa, SucursalDeComprobanteDto? Sucursal, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DocumentoDeComprobanteDto? Documento,
    IReadOnlyList<PagoDeComprobanteDto> Pagos, decimal SaldoPorPagar, PersonaDto? Cajero, CajaDeComprobanteDto? Caja, IReadOnlyList<string> Leyendas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AbonoDeComprobanteDto? Abono = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PagoDeComprobanteDto>? Reembolsos = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AnticipoDeComprobanteDto? Anticipo = null);

/// <summary>
/// <c>GET /pos/comprobantes/{documentoId}</c> (SPEC-POS-001 §5.1): una venta, un abono o un anticipo. Todo sale de las copias guardadas y de los pagos (BR-VEN-007), nunca del catálogo vivo, y no trae costo
/// ni margen. Cada reimpresión (<c>copia=true</c>) queda en bitácora. Con <c>reembolso</c> (los pagos de una operación) cada reembolso dice si es de ella.
/// </summary>
public sealed class ConsultarComprobantes(
    IConexionOperacion operacion, ComandosSql sql, IConsultaDeDocumentos documentos, RegistroDePagos pagos, AbonosCobrados abonosCobrados, AnticiposCobrados anticiposCobrados, IFormasDePago formas, IUsuarios usuarios, RegistroDeCambios registro,
    IDatosDelComprobante datosDelNegocio)
{
    public const string Reimpreso = "pos.comprobante.reimpreso";

    private const int MaximoDeReembolsosPedidos = 20;

    // Conducta provisional (H-06, DEC-224): mientras el negocio no entregue los datos del comprobante, todo comprobante se marca como de prueba.
    private const string MarcaDeDocumentoDePrueba = "DOCUMENTO DE PRUEBA";

    private static readonly string[] Formatos = ["58", "80"];

    public Task<Resultado<ComprobanteDto>> ObtenerAsync(SesionActual sesion, Guid documentoId, bool copia, string? formato, IReadOnlyList<Guid> pedidos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(pedidos);
        var elegido = string.IsNullOrWhiteSpace(formato) ? "80" : formato.Trim();
        if (!Formatos.Contains(elegido))
        {
            return Task.FromResult(Resultado.Fallo<ComprobanteDto>(ErroresCaja.DatoInvalido("formato", "Debe ser 58 u 80.")));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var documento = await documentos.ObtenerAsync(documentoId, ct);
                var abono = documento is null ? await abonosCobrados.ObtenerAsync(sesion, documentoId, ct) : null;
                var anticipo = documento is null && abono is null ? await anticiposCobrados.ObtenerAsync(sesion, documentoId, ct) : null;
                if (documento is null && abono is null && anticipo is null)
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresCaja.NoExiste());
                }

                var folio = documento?.Folio ?? abono?.Folio ?? anticipo!.Folio;
                var tipo = abono is not null ? CobrarAbonos.DocumentoDeAbono : anticipo is not null ? CobrarAnticipos.DocumentoDeAnticipo : RegistroDePagos.DocumentoDeVenta;
                var cobros = await pagos.DeDocumentoAsync(sesion, tipo, documentoId, ct);
                var renglones = new List<PagoDeComprobanteDto>(cobros.Count);
                foreach (var p in cobros)
                {
                    var forma = await formas.ObtenerAsync(sesion.EmpresaId, p.FormaPagoId, ct);
                    renglones.Add(new PagoDeComprobanteDto(p.FormaPagoId, forma?.Descripcion ?? p.FormaPagoId, p.Importe, p.Cambio, p.Referencia));
                }

                // Los reembolsos del documento (pagos negativos) y la persona y la caja que los hicieron: el comprobante de un reembolso.
                var devueltos = await sql.ListarAsync(
                    "SELECT forma_pago_id, importe, referencia, id, turno_id, creado_en FROM pos_pago WHERE pagado_tipo = @t AND pagado_id = @d AND importe < 0 AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id",
                    l => (Forma: l.GetString(0), Importe: l.GetDecimal(1), Referencia: Lectura.TextoONulo(l, 2), Id: l.GetGuid(3), Turno: l.GetGuid(4), CreadoEn: l.GetDateTime(5)), ct,
                    ("@t", tipo), ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                // Se valida antes de la bitácora: un 422 no deja rastro de reimpresión.
                var marcados = pedidos.ToHashSet();
                if (pedidos.Count > 0)
                {
                    if (pedidos.Count > MaximoDeReembolsosPedidos)
                    {
                        return Mal($"Se admiten hasta {MaximoDeReembolsosPedidos} reembolsos.");
                    }

                    if (marcados.Count != pedidos.Count)
                    {
                        return Mal("No repita reembolsos.");
                    }

                    var hallados = devueltos.Where(d => marcados.Contains(d.Id)).ToList();
                    if (hallados.Count != marcados.Count)
                    {
                        return Mal("Algún valor no es un reembolso de este documento.");
                    }

                    if (hallados.Select(d => (d.Turno, d.CreadoEn)).Distinct().Count() > 1)
                    {
                        return Mal("Los reembolsos pedidos no son de una misma operación.");
                    }
                }

                var reembolsos = new List<PagoDeComprobanteDto>(devueltos.Count);
                foreach (var d in devueltos)
                {
                    var forma = await formas.ObtenerAsync(sesion.EmpresaId, d.Forma, ct);
                    reembolsos.Add(new PagoDeComprobanteDto(d.Forma, forma?.Descripcion ?? d.Forma, d.Importe, 0m, d.Referencia, pedidos.Count > 0 ? marcados.Contains(d.Id) : null));
                }

                PersonaDto? cajero = null;
                CajaDeComprobanteDto? caja = null;
                if (cobros.Count > 0)
                {
                    var origenes = await sql.ListarAsync(
                        "SELECT t.usuario_id, c.clave, c.nombre FROM pos_turno t JOIN pos_caja c ON c.id = t.caja_id WHERE t.id = @t AND t.empresa_id = @e AND t.sucursal_id = @s",
                        l => (Usuario: l.GetGuid(0), Clave: l.GetString(1), Nombre: l.GetString(2)), ct, ("@t", cobros[0].TurnoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                    if (origenes.Count > 0)
                    {
                        var o = origenes[0];
                        cajero = Lectura.Persona(await usuarios.ObtenerAsync([o.Usuario], ct), o.Usuario);
                        caja = new CajaDeComprobanteDto(o.Clave, o.Nombre);
                    }
                }

                if (copia)
                {
                    await registro.BitacoraAsync(
                        "pos_comprobante", documentoId, Reimpreso, null, new Dictionary<string, object?> { ["folio"] = folio, ["formato"] = elegido }, ct);
                }

                var negocio = await datosDelNegocio.ObtenerAsync(ct);
                return Resultado.Correcto(
                    new ComprobanteDto(
                        copia, elegido,
                        negocio?.Empresa is { } em ? new EmpresaDeComprobanteDto(em.Nombre, em.IdentificadorFiscal, em.Direccion) : null,
                        negocio?.Sucursal is { } su ? new SucursalDeComprobanteDto(su.Codigo, su.Nombre, su.Direccion) : null,
                        documento is null ? null : new DocumentoDeComprobanteDto(
                            documento.Folio, documento.CreadoEn, new ClienteDeComprobanteDto(documento.Cliente.Nombre), documento.Moneda, documento.PreciosConImpuesto,
                            [.. documento.Lineas.Select(l => new LineaDeComprobanteDto(l.Codigo, l.Descripcion, l.Cantidad, l.PrecioAplicado, l.Importe))], documento.Subtotal, documento.Impuestos, documento.Total,
                            documento.Unidad is { } un ? new UnidadDeComprobanteDto(un.Identificador, un.Descripcion) : null),
                        renglones, documento?.SaldoPorPagar ?? 0m, cajero, caja, [MarcaDeDocumentoDePrueba], abono, reembolsos.Count > 0 ? reembolsos : null, anticipo));
            },
            cancelacion);

        static Resultado<ComprobanteDto> Mal(string mensaje) => Resultado.Fallo<ComprobanteDto>(ErroresCaja.DatoInvalido("reembolso", mensaje));
    }
}
