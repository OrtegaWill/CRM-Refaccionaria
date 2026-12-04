using System.Text.Json.Serialization;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Aplicacion;

public sealed record PagoDeComprobanteDto(string FormaPagoId, string Descripcion, decimal Importe, decimal Cambio, string? Referencia);

public sealed record LineaDeComprobanteDto(string Codigo, string Descripcion, decimal Cantidad, decimal PrecioAplicado, decimal Importe);

public sealed record ClienteDeComprobanteDto(string Nombre);

public sealed record DocumentoDeComprobanteDto(
    string Folio, DateTimeOffset CreadoEn, ClienteDeComprobanteDto Cliente, string Moneda, bool PreciosConImpuesto, IReadOnlyList<LineaDeComprobanteDto> Lineas, decimal Subtotal, decimal Impuestos, decimal Total);

public sealed record CajaDeComprobanteDto(string Clave, string Nombre);

/// <summary>Los datos de la empresa para el encabezado. <c>direccion</c> se omite si no está configurada.</summary>
public sealed record EmpresaDeComprobanteDto(string Nombre, string IdentificadorFiscal, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Direccion);

public sealed record SucursalDeComprobanteDto(string Codigo, string Nombre, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Direccion);

/// <summary>
/// Los datos para imprimir, no un archivo. <c>empresa</c> y <c>sucursal</c> salen del contrato de CORE con lo que esté configurado (la dirección, mientras no exista, se omite);
/// <c>leyendas</c> es valor del negocio pendiente (SPEC-POS-001 duda N10) y viaja vacío. Nada se inventa.
/// </summary>
public sealed record ComprobanteDto(
    bool EsCopia, string Formato, EmpresaDeComprobanteDto? Empresa, SucursalDeComprobanteDto? Sucursal, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DocumentoDeComprobanteDto? Documento,
    IReadOnlyList<PagoDeComprobanteDto> Pagos, decimal SaldoPorPagar, PersonaDto? Cajero, CajaDeComprobanteDto? Caja, IReadOnlyList<string> Leyendas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AbonoDeComprobanteDto? Abono = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PagoDeComprobanteDto>? Reembolsos = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AnticipoDeComprobanteDto? Anticipo = null);

/// <summary>
/// <c>GET /pos/comprobantes/{documentoId}</c> (SPEC-POS-001 §5.1): una venta, un abono o un anticipo. Todo sale de las copias guardadas y de los pagos (BR-VEN-007), nunca del catálogo vivo, y no trae costo
/// ni margen. Cada reimpresión (<c>copia=true</c>) queda en bitácora.
/// </summary>
public sealed class ConsultarComprobantes(
    IConexionOperacion operacion, ComandosSql sql, IConsultaDeDocumentos documentos, RegistroDePagos pagos, AbonosCobrados abonosCobrados, AnticiposCobrados anticiposCobrados, IFormasDePago formas, IUsuarios usuarios, RegistroDeCambios registro,
    IDatosDelComprobante datosDelNegocio)
{
    public const string Reimpreso = "pos.comprobante.reimpreso";

    private static readonly string[] Formatos = ["58", "80"];

    public Task<Resultado<ComprobanteDto>> ObtenerAsync(SesionActual sesion, Guid documentoId, bool copia, string? formato, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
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
                    "SELECT forma_pago_id, importe, referencia FROM pos_pago WHERE pagado_tipo = @t AND pagado_id = @d AND importe < 0 AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id",
                    l => (Forma: l.GetString(0), Importe: l.GetDecimal(1), Referencia: Lectura.TextoONulo(l, 2)), ct,
                    ("@t", tipo), ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                var reembolsos = new List<PagoDeComprobanteDto>(devueltos.Count);
                foreach (var d in devueltos)
                {
                    var forma = await formas.ObtenerAsync(sesion.EmpresaId, d.Forma, ct);
                    reembolsos.Add(new PagoDeComprobanteDto(d.Forma, forma?.Descripcion ?? d.Forma, d.Importe, 0m, d.Referencia));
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
                            [.. documento.Lineas.Select(l => new LineaDeComprobanteDto(l.Codigo, l.Descripcion, l.Cantidad, l.PrecioAplicado, l.Importe))], documento.Subtotal, documento.Impuestos, documento.Total),
                        renglones, documento?.SaldoPorPagar ?? 0m, cajero, caja, [], abono, reembolsos.Count > 0 ? reembolsos : null, anticipo));
            },
            cancelacion);
    }
}
