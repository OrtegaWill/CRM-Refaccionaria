using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Pdf;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Consulta e impresión de las versiones del presupuesto (SPEC-TAL-002 §6.1 punto 4; IT-508, OC-10). Una versión enviada sale de su copia inmutable: precios, impuestos y autorizaciones
/// internas son los de ese momento, aunque el catálogo haya cambiado (BR-CAT-002); reimprimir da el mismo documento. El borrador se recalcula con VEN al leer (solo lectura).
/// La orden se lee con el alcance del mecánico (404 si no existe para quien pregunta).
/// </summary>
public sealed class ConsultarPresupuestos(
    IContextoOperacion contexto, ComandosSql sql, ConsultarOrdenes consulta, ICalculoPorOrigen calculo, IPermisos permisos, IZonaDeLaSucursal zona, IReloj reloj, IDatosDelComprobante comprobante,
    EsperaDeRefacciones espera)
{
    private sealed record FilaImpuesto(Guid CopiaId, string Clave, string Nombre, decimal Tasa, decimal Monto);

    private Actor Quien => Actor.De(contexto.SesionRequerida);

    public Task<DateOnly> HoyAsync(CancellationToken ct) => zona.FechaLocalAsync(Utiles.Truncar(reloj.Ahora), ct);

    /// <summary>Las versiones de la orden, de la más reciente a la más antigua; nulo si la orden no existe para quien pregunta.</summary>
    public async Task<IReadOnlyList<PresupuestoResumen>?> ListarAsync(Guid ordenId, CancellationToken ct)
    {
        if (await consulta.CargarAsync(ordenId, bloquear: false, ct) is null)
        {
            return null;
        }

        var actor = Quien;
        var filas = await sql.ListarAsync(
            $"SELECT {PresupuestoSql.ColumnasDePresupuesto} FROM tal_presupuesto WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY version_numero DESC", PresupuestoSql.LeerPresupuesto,
            ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var hoy = await HoyAsync(ct);
        var importes = await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct);
        return [.. filas.Select(p => new PresupuestoResumen(
            p.Id, p.VersionNumero, p.EsComplementario, p.Estado, Presupuestos.Vencido(p.Estado, p.VigenteHasta, hoy), p.VigenteHasta, importes ? p.Total : null, p.EnviadoEn, p.EnviadoPor,
            p.MotivoDescarte))];
    }

    public async Task<Resultado<PresupuestoDetalle>> ObtenerAsync(Guid ordenId, int version, CancellationToken ct)
    {
        var orden = await consulta.CargarAsync(ordenId, bloquear: false, ct);
        if (orden is null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.NoExiste("La orden"));
        }

        var p = await EscrituraDePresupuesto.VersionAsync(sql, Quien, ordenId, version, bloquear: false, ct);
        if (p is null)
        {
            return Resultado.Fallo<PresupuestoDetalle>(ErroresTaller.NoExiste("La versión del presupuesto"));
        }

        var detalle = await ArmarAsync(orden, p, orden.Version, ct);
        return Resultado.Correcto(ArmadoDePresupuesto.Visible(detalle, await permisos.TieneAsync(PermisosDeTaller.ImporteConsultar, ct)));
    }

    /// <summary>
    /// El presupuesto completo (con importes; quien responde aplica <see cref="ArmadoDePresupuesto.Visible"/>). Enviado, autorizado, rechazado o reemplazado: de su copia. Borrador: recalculado
    /// con VEN, o lo último guardado con la advertencia de VEN si no se puede calcular. Descartado sin copia: lo último guardado de sus líneas.
    /// </summary>
    internal async Task<PresupuestoDetalle> ArmarAsync(FilaDeOrden orden, FilaPresupuesto p, int ordenVersion, CancellationToken ct)
    {
        var actor = Quien;
        var hoy = await HoyAsync(ct);
        var vivas = await EscrituraDePresupuesto.LineasAsync(sql, actor, orden.Id, bloquear: false, ct);
        if (p.Estado == Presupuestos.Borrador)
        {
            var propuestas = vivas.Where(l => l.PresupuestoId == p.Id && l.Estado == LineasDeOrden.Propuesta).ToList();
            var r = propuestas.Count == 0 ? null : await calculo.CalcularAsync(new CalcularPorOrigenPeticion(orden.ClienteId, ElaborarPresupuesto.Peticion(propuestas), true), ct);
            if (r is { EsCorrecto: true })
            {
                return ElaborarPresupuesto.DeCalculo(p, propuestas, r.Valor, ordenVersion);
            }

            AdvertenciaDto[] advertencia = r is null ? [] : [new AdvertenciaDto(r.Error!.Codigo, r.Error.Mensaje)];
            return ArmadoDePresupuesto.Detalle(p, [.. propuestas.Select(ArmadoDePresupuesto.DeGuardada)], advertencia, ArmadoDePresupuesto.TotalesGuardados(p), false, ordenVersion);
        }

        var vencido = Presupuestos.Vencido(p.Estado, p.VigenteHasta, hoy);
        var copias = await sql.ListarAsync(
            $"SELECT {PresupuestoSql.ColumnasDeCopia} FROM tal_presupuesto_linea WHERE presupuesto_id = @p AND empresa_id = @e AND sucursal_id = @s ORDER BY numero", PresupuestoSql.LeerCopia, ct,
            ("@p", p.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (copias.Count == 0)
        {
            return ArmadoDePresupuesto.Detalle(
                p, [.. vivas.Where(l => l.PresupuestoId == p.Id).Select(ArmadoDePresupuesto.DeGuardada)], [], ArmadoDePresupuesto.TotalesGuardados(p), vencido, ordenVersion);
        }

        var impuestos = (await sql.ListarAsync(
            "SELECT i.presupuesto_linea_id, i.clave, i.nombre, i.tasa, i.monto FROM tal_presupuesto_linea_impuesto i INNER JOIN tal_presupuesto_linea c ON c.id = i.presupuesto_linea_id "
            + "WHERE c.presupuesto_id = @p AND i.empresa_id = @e AND i.sucursal_id = @s ORDER BY i.clave", l => new FilaImpuesto(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4)),
            ct, ("@p", p.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToLookup(i => i.CopiaId);
        var autorizaciones = (await sql.ListarAsync(
            "SELECT a.presupuesto_linea_id, a.accion, a.autorizacion_id, a.autorizador_id FROM tal_presupuesto_linea_autorizacion a INNER JOIN tal_presupuesto_linea c ON c.id = a.presupuesto_linea_id "
            + "WHERE c.presupuesto_id = @p AND a.empresa_id = @e AND a.sucursal_id = @s ORDER BY a.accion", l => (Copia: l.GetGuid(0), Dto: new AutorizacionInternaDto(l.GetString(1), l.GetGuid(2), Utiles.GuidONulo(l, 3))),
            ct, ("@p", p.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToLookup(a => a.Copia, a => a.Dto);
        var porId = vivas.ToDictionary(l => l.Id);
        var surtido = await espera.SurtidoAsync(orden.Id, vivas, ct);
        var lineas = copias.Select(c => ArmadoDePresupuesto.DeCopia(
            c, porId.GetValueOrDefault(c.OrdenLineaId), [.. impuestos[c.Id].Select(i => new ImpuestoDto(i.Clave, i.Nombre, i.Tasa, i.Monto))], [.. autorizaciones[c.Id]],
            surtido.GetValueOrDefault(c.OrdenLineaId))).ToList();
        return ArmadoDePresupuesto.Detalle(p, lineas, [], ArmadoDePresupuesto.TotalesGuardados(p), vencido, ordenVersion);
    }

    /// <summary>El PDF de una versión (MigraDoc, DEC-154). Sale de la copia enviada; un borrador lleva «BORRADOR» y uno reemplazado, vencido o descartado lo dice. Sin leyendas ni condiciones (N6).</summary>
    public async Task<Resultado<ArchivoPdf>> PdfAsync(Guid ordenId, int version, CancellationToken ct)
    {
        var orden = await consulta.CargarAsync(ordenId, bloquear: false, ct);
        if (orden is null)
        {
            return Resultado.Fallo<ArchivoPdf>(ErroresTaller.NoExiste("La orden"));
        }

        var p = await EscrituraDePresupuesto.VersionAsync(sql, Quien, ordenId, version, bloquear: false, ct);
        if (p is null)
        {
            return Resultado.Fallo<ArchivoPdf>(ErroresTaller.NoExiste("La versión del presupuesto"));
        }

        var detalle = await ArmarAsync(orden, p, orden.Version, ct);
        var fecha = p.EnviadoEn is { } enviado ? await zona.FechaLocalAsync(enviado, ct) : await HoyAsync(ct);
        var datos = new DatosDelPresupuestoImpreso(orden, detalle, fecha, await comprobante.ObtenerAsync(ct));
        var nombre = new string([.. orden.Folio.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')]);
        return Resultado.Correcto(new ArchivoPdf($"presupuesto-{nombre}-v{p.VersionNumero.ToString(CultureInfo.InvariantCulture)}.pdf", GeneradorDePdfDePresupuesto.Generar(datos)));
    }
}

/// <summary>Lo que lleva el presupuesto impreso: la orden, la versión completa, la fecha local del envío (hoy en un borrador) y el encabezado de CORE.</summary>
public sealed record DatosDelPresupuestoImpreso(FilaDeOrden Orden, PresupuestoDetalle Presupuesto, DateOnly Fecha, Plataforma.Core.Contratos.DatosDelComprobante Encabezado);

/// <summary>Arma el presupuesto impreso y lo convierte en PDF. Sin servicios ni reloj: solo depende de lo que recibe.</summary>
public static class GeneradorDePdfDePresupuesto
{
    private static readonly CultureInfo Cultura = CultureInfo.InvariantCulture;

    private static string Dinero(decimal? d) => (d ?? 0m).ToString("#,##0.00", Cultura);

    private static string Cantidad(decimal d) => d.ToString("0.####", Cultura);

    /// <summary>Todo el texto que lleva el documento, en el orden en que sale; sirve para comprobar el contenido sin leer el PDF.</summary>
    public static IReadOnlyList<string> Lineas(DatosDelPresupuestoImpreso datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var o = datos.Orden;
        var p = datos.Presupuesto;
        var l = new List<string> { $"Presupuesto {o.Folio} versión {p.Version.ToString(Cultura)}{(p.EsComplementario ? " (complementario)" : string.Empty)}" };
        if (datos.Encabezado.Empresa is { } empresa)
        {
            l.Add(empresa.Nombre);
        }

        if (datos.Encabezado.Sucursal is { } sucursal)
        {
            l.Add($"Sucursal: {sucursal.Nombre}");
        }

        var marca = p.Estado switch
        {
            Presupuestos.Borrador => "BORRADOR",
            Presupuestos.Reemplazado => "REEMPLAZADO: no se autoriza",
            Presupuestos.Descartado => "DESCARTADO",
            _ => p.Vencido ? "VENCIDO: no se autoriza" : null,
        };
        if (marca is not null)
        {
            l.Add(marca);
        }

        l.Add($"Fecha: {datos.Fecha.ToString("dd/MM/yyyy", Cultura)}");
        if (p.VigenteHasta is { } vigente)
        {
            l.Add($"Vigente hasta: {vigente.ToString("dd/MM/yyyy", Cultura)}");
        }

        l.Add($"Cliente: {o.ClienteNombre}");
        l.Add($"Unidad: {o.UnidadIdentificador} - {o.UnidadDescripcion}");
        if (o.UnidadVehiculo is { Length: > 0 } vehiculo)
        {
            l.Add($"Vehículo: {vehiculo}");
        }

        if (o.UnidadPlaca is { Length: > 0 } placa)
        {
            l.Add($"Placa: {placa}");
        }

        foreach (var x in p.Lineas)
        {
            var descuento = x.Descuento is { Porcentaje: > 0m } d ? $" (descuento {d.Porcentaje.ToString("0.##", Cultura)} %)" : string.Empty;
            l.Add($"{x.Numero.ToString(Cultura)}. {x.Codigo} {x.Descripcion}: {Cantidad(x.Cantidades.Presupuestada)} {x.Unidad.Clave} x {Dinero(x.PrecioAplicado)}{descuento} = {Dinero(x.Importe)}");
        }

        l.Add($"Subtotal: {Dinero(p.Subtotal)} {p.Moneda}");
        l.Add($"Descuento: {Dinero(p.DescuentoTotal)} {p.Moneda}");
        l.Add($"Impuestos: {Dinero(p.Impuestos)} {p.Moneda}");
        l.Add($"Total: {Dinero(p.Total)} {p.Moneda}{(p.PreciosConImpuesto ? " (precios con impuestos)" : string.Empty)}");
        if (p.Observaciones is { Length: > 0 } observaciones)
        {
            l.Add($"Observaciones: {observaciones}");
        }

        l.Add("Firma del cliente: ______________________________");
        return l;
    }

    public static byte[] Generar(DatosDelPresupuestoImpreso datos)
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
            var parrafo = seccion.AddParagraph(texto);
            parrafo.Format.SpaceAfter = Unit.FromPoint(4);
            if (indice == 0)
            {
                parrafo.Format.Font.Size = 16;
                parrafo.Format.Font.Bold = true;
            }
            else if (indice == lineas.Count - 1)
            {
                parrafo.Format.SpaceBefore = Unit.FromPoint(30);
            }
        }

        var renderizador = new PdfDocumentRenderer { Document = documento };
        renderizador.RenderDocument();
        renderizador.PdfDocument.Info.CreationDate = (datos.Presupuesto.EnviadoEn ?? datos.Orden.CreadoEn).UtcDateTime;
        using var salida = new MemoryStream();
        renderizador.PdfDocument.Save(salida, false);
        return salida.ToArray();
    }
}
