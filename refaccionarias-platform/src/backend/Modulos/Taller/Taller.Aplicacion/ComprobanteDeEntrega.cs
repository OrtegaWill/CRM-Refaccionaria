using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Pdf;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>Un trabajo o una pieza del comprobante: solo descripción y cantidad, sin precio ni costo.</summary>
public sealed record RenglonDelComprobante(string Codigo, string Descripcion, decimal Cantidad, string Unidad);

/// <summary>
/// Lo que lleva el comprobante de entrega, tomado de lo guardado: la orden, la entrega, la lectura de ingreso, los trabajos realizados, las piezas consumidas y las garantías otorgadas.
/// <see cref="SaldoAlEntregar"/> es nulo sin <c>tal.importe.consultar</c>.
/// </summary>
public sealed record DatosDelComprobanteDeEntrega(
    string Folio, UnidadDeOrden Unidad, string Cliente, DateOnly FechaLocal, DateTimeOffset Momento, decimal? LecturaIngreso, decimal? LecturaSalida, string? MedidaUso,
    IReadOnlyList<RenglonDelComprobante> Trabajos, IReadOnlyList<RenglonDelComprobante> Piezas, IReadOnlyList<GarantiaDto> Garantias, IReadOnlyDictionary<Guid, string> DescripcionDeLinea,
    string RecibioNombre, string? SinAceptacionMotivo, string CondicionPago, decimal? SaldoAlEntregar);

/// <summary>
/// El comprobante de entrega en PDF (<c>GET /ordenes/{id}/entrega/pdf</c>; SPEC-TAL-004 §6.1 punto 8; IT-554, OC-19b): folio, unidad, lecturas, trabajos y piezas <b>sin costo ni
/// precio</b>, garantías otorgadas y quién recibió. Sin texto de conformidad (N6) ni piezas usadas (N7): lleva la marca «DOCUMENTO DE PRUEBA» como el de recepción. La orden sin entrega: 409
/// <c>tal.orden.estado_no_admitido</c>.
/// </summary>
public sealed class ComprobanteDeEntrega(IContextoOperacion contexto, ComandosSql sql, ConsultarOrdenes consulta, IPermisos permisos, IZonaDeLaSucursal zona)
{
    private sealed record EntregaGuardada(decimal? Lectura, string Recibio, string? Motivo, string Condicion, decimal Saldo, DateTimeOffset Momento);

    public async Task<Resultado<ArchivoPdf>> GenerarAsync(Guid ordenId, CancellationToken ct)
    {
        var datos = await DatosAsync(ordenId, ct);
        if (!datos.EsCorrecto)
        {
            return Resultado.Fallo<ArchivoPdf>(datos.Error!);
        }

        var nombre = new string([.. datos.Valor.Folio.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')]);
        return Resultado.Correcto(new ArchivoPdf($"entrega-{nombre}.pdf", GeneradorDePdfDeEntrega.Generar(datos.Valor)));
    }

    /// <summary>Lo que lleva el comprobante, con la visibilidad de la sesión (el saldo al entregar solo con <c>tal.importe.consultar</c>).</summary>
    public async Task<Resultado<DatosDelComprobanteDeEntrega>> DatosAsync(Guid ordenId, CancellationToken ct)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        var orden = await consulta.CargarAsync(ordenId, bloquear: false, ct);
        if (orden is null)
        {
            return Resultado.Fallo<DatosDelComprobanteDeEntrega>(ErroresTaller.NoExiste("La orden"));
        }

        var entrega = await sql.PrimeroAsync(
            "SELECT lectura_uso_salida, recibio_nombre, sin_aceptacion_motivo, condicion_pago, saldo_al_entregar, momento FROM tal_entrega WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s",
            l => new EntregaGuardada(l.IsDBNull(0) ? null : l.GetDecimal(0), l.GetString(1), Utiles.TextoONulo(l, 2), l.GetString(3), l.GetDecimal(4), ComandosSql.FechaONula(l, 5)!.Value),
            ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (entrega is null)
        {
            return Resultado.Fallo<DatosDelComprobanteDeEntrega>(ErroresTaller.EstadoNoAdmitido(orden.Estado));
        }

        var lineas = await sql.ListarAsync(
            "SELECT id, tipo, estado, codigo, descripcion, unidad_nombre, cantidad_autorizada, cantidad_consumida FROM tal_orden_linea WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY numero",
            l => (Id: l.GetGuid(0), Tipo: l.GetString(1), Estado: l.GetString(2), Codigo: l.GetString(3), Descripcion: l.GetString(4), Unidad: l.GetString(5), Autorizada: l.GetDecimal(6),
                Consumida: l.GetDecimal(7)),
            ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var garantias = await sql.ListarAsync(
            "SELECT id, orden_linea_id, tipo, desde, vigente_hasta_fecha, vigente_hasta_uso, condiciones FROM tal_garantia WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY desde, id",
            l => new GarantiaDto(
                l.GetGuid(0), l.GetGuid(1), ArmadoDePresupuesto.TipoApi(l.GetString(2)), DateOnly.FromDateTime(l.GetDateTime(3)), l.IsDBNull(4) ? null : DateOnly.FromDateTime(l.GetDateTime(4)),
                l.IsDBNull(5) ? null : l.GetDecimal(5), Utiles.TextoONulo(l, 6)),
            ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var recepcion = await consulta.ObtenerRecepcionAsync(orden, ct);
        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        var datos = new DatosDelComprobanteDeEntrega(
            orden.Folio, new UnidadDeOrden(orden.UnidadId, orden.UnidadTipoId, orden.UnidadIdentificador, orden.UnidadDescripcion, orden.UnidadVehiculo, orden.UnidadPlaca, orden.UnidadNumeroSerie),
            orden.ClienteNombre, await zona.FechaLocalAsync(entrega.Momento, ct), entrega.Momento, recepcion?.LecturaUso, entrega.Lectura, recepcion?.MedidaUso,
            [.. lineas.Where(l => l.Tipo != LineasDeOrden.Refaccion && l.Estado == Refacciones.Realizada).Select(l => new RenglonDelComprobante(l.Codigo, l.Descripcion, l.Autorizada, l.Unidad))],
            [.. lineas.Where(l => l.Tipo == LineasDeOrden.Refaccion && l.Consumida > 0m).Select(l => new RenglonDelComprobante(l.Codigo, l.Descripcion, l.Consumida, l.Unidad))],
            garantias, lineas.ToDictionary(l => l.Id, l => l.Descripcion), entrega.Recibio, entrega.Motivo, entrega.Condicion, importes ? entrega.Saldo : null);
        return Resultado.Correcto(datos);
    }
}

/// <summary>Arma el comprobante de entrega y lo convierte en PDF. Sin servicios ni reloj.</summary>
public static class GeneradorDePdfDeEntrega
{
    private static readonly CultureInfo Cultura = CultureInfo.InvariantCulture;

    private static readonly IReadOnlyDictionary<string, string> Condiciones = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Entrega.SinCobro] = "Sin cobro",
        [Entrega.Pagado] = "Pagada",
        [Entrega.Credito] = "A crédito",
        [Entrega.ConSaldo] = "Entregada con saldo",
    };

    /// <summary>Todo el texto que lleva el documento, en el orden en que sale; sirve para comprobar el contenido sin leer el PDF.</summary>
    public static IReadOnlyList<string> Lineas(DatosDelComprobanteDeEntrega datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var l = new List<string>
        {
            $"Comprobante de entrega {datos.Folio}",
            $"Fecha: {datos.FechaLocal.ToString("dd/MM/yyyy", Cultura)}",
            $"Cliente: {datos.Cliente}",
            $"Unidad: {datos.Unidad.Identificador} - {datos.Unidad.Descripcion}",
        };
        if (datos.Unidad.Placa is { Length: > 0 } placa)
        {
            l.Add($"Placa: {placa}");
        }

        var medida = datos.MedidaUso is { Length: > 0 } m ? " " + m : string.Empty;
        if (datos.LecturaIngreso is { } ingreso)
        {
            l.Add($"Lectura de ingreso: {ingreso.ToString("0.####", Cultura)}{medida}");
        }

        if (datos.LecturaSalida is { } salida)
        {
            l.Add($"Lectura de salida: {salida.ToString("0.####", Cultura)}{medida}");
        }

        foreach (var t in datos.Trabajos)
        {
            l.Add($"Trabajo: {t.Descripcion}");
        }

        foreach (var p in datos.Piezas)
        {
            l.Add($"Pieza: {p.Codigo} {p.Descripcion} × {p.Cantidad.ToString("0.####", Cultura)} {p.Unidad}");
        }

        foreach (var g in datos.Garantias)
        {
            var limites = new List<string>();
            if (g.VigenteHastaFecha is { } f)
            {
                limites.Add($"hasta el {f.ToString("dd/MM/yyyy", Cultura)}");
            }

            if (g.VigenteHastaUso is { } u)
            {
                limites.Add($"hasta {u.ToString("0.####", Cultura)}{medida}");
            }

            var descripcion = datos.DescripcionDeLinea.GetValueOrDefault(g.LineaId, string.Empty);
            l.Add($"Garantía: {descripcion}, {string.Join(" o ", limites)}{(g.Condiciones is { Length: > 0 } c ? " (" + c + ")" : string.Empty)}");
        }

        l.Add($"Pago: {Condiciones.GetValueOrDefault(datos.CondicionPago, datos.CondicionPago)}");
        if (datos.SaldoAlEntregar is { } saldo && saldo > 0m)
        {
            l.Add($"Saldo al entregar: {saldo.ToString("0.00", Cultura)}");
        }

        l.Add($"Recibió: {datos.RecibioNombre}");
        if (datos.SinAceptacionMotivo is { Length: > 0 } motivo)
        {
            l.Add($"Sin firma: {motivo}");
        }

        l.Add(GeneradorDePdfDeRecepcion.MarcaProvisional);
        return l;
    }

    public static byte[] Generar(DatosDelComprobanteDeEntrega datos)
    {
        var lineas = Lineas(datos);
        TipografiaDelPdf.Registrar();
        var documento = new Document();
        documento.Info.Title = lineas[0];
        var normal = documento.Styles[StyleNames.Normal]!;
        normal.Font.Name = TipografiaDelPdf.Familia;
        normal.Font.Size = 10;
        var seccion = documento.AddSection();
        seccion.PageSetup.PageFormat = PageFormat.Letter;
        seccion.PageSetup.LeftMargin = seccion.PageSetup.RightMargin = Unit.FromCentimeter(1.8);
        seccion.PageSetup.TopMargin = seccion.PageSetup.BottomMargin = Unit.FromCentimeter(1.8);
        foreach (var (texto, indice) in lineas.Select((t, i) => (t, i)))
        {
            var p = seccion.AddParagraph(texto);
            p.Format.SpaceAfter = Unit.FromPoint(4);
            if (indice == 0)
            {
                p.Format.Font.Size = 16;
                p.Format.Font.Bold = true;
            }
            else if (indice == lineas.Count - 1)
            {
                p.Format.Font.Bold = true;
                p.Format.SpaceBefore = Unit.FromPoint(14);
            }
        }

        var renderizador = new PdfDocumentRenderer { Document = documento };
        renderizador.RenderDocument();
        renderizador.PdfDocument.Info.CreationDate = datos.Momento.UtcDateTime;
        using var salida = new MemoryStream();
        renderizador.PdfDocument.Save(salida, false);
        return salida.ToArray();
    }
}
