using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using Plataforma.Compartido;
using Plataforma.Compartido.Pdf;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>Lo que lleva el comprobante: la orden y su recepción guardadas y la fecha local de la sucursal. Nada se calcula con datos actuales.</summary>
public sealed record DatosDelComprobante(OrdenDetalle Orden, DateOnly FechaLocal);

/// <summary>
/// El comprobante de recepción en PDF (SPEC-TAL-001 §6.1; criterio 13). Lleva el folio y los datos capturados, sin textos de condiciones (N4 sin respuesta) y con la marca «DOCUMENTO DE PRUEBA»
/// mientras el negocio no entregue los datos del comprobante (D-T5, H-06, DEC-224, DEC-235). Se arma del objeto guardado, con la misma visibilidad que la consulta.
/// </summary>
public sealed class ComprobanteDeRecepcion(ConsultarOrdenes consulta, IZonaDeLaSucursal zona)
{
    public async Task<Resultado<ArchivoPdf>> GenerarAsync(Guid id, CancellationToken cancelacion)
    {
        var orden = await consulta.ObtenerAsync(id, cancelacion);
        if (orden is null)
        {
            return Resultado.Fallo<ArchivoPdf>(ErroresTaller.NoExiste("La orden"));
        }

        var datos = new DatosDelComprobante(orden, await zona.FechaLocalAsync(orden.CreadoEn, cancelacion));
        var nombre = new string([.. orden.Folio.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')]);
        return Resultado.Correcto(new ArchivoPdf($"recepcion-{nombre}.pdf", GeneradorDePdfDeRecepcion.Generar(datos)));
    }
}

/// <summary>Arma el documento y lo convierte en PDF. Sin servicios ni reloj.</summary>
public static class GeneradorDePdfDeRecepcion
{
    public const string MarcaProvisional = "DOCUMENTO DE PRUEBA";
    private static readonly CultureInfo Cultura = CultureInfo.InvariantCulture;

    /// <summary>Todo el texto que lleva el documento, en el orden en que sale; sirve para comprobar el contenido sin leer el PDF.</summary>
    public static IReadOnlyList<string> Lineas(DatosDelComprobante datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var o = datos.Orden;
        var l = new List<string> { $"Comprobante de recepción {o.Folio}", $"Fecha: {datos.FechaLocal.ToString("dd/MM/yyyy", Cultura)}", $"Cliente: {o.Cliente.Nombre}" };
        l.Add($"Unidad: {o.Unidad.Identificador} - {o.Unidad.Descripcion}");
        if (o.Unidad.Vehiculo is { Length: > 0 } vehiculo)
        {
            l.Add($"Vehículo: {vehiculo}");
        }

        if (o.Unidad.Placa is { Length: > 0 } placa)
        {
            l.Add($"Placa: {placa}");
        }

        if (o.Unidad.NumeroSerie is { Length: > 0 } serie)
        {
            l.Add($"Número de serie: {serie}");
        }

        l.Add($"Motivo de ingreso: {o.MotivoIngreso}");
        if (o.Sintomas is { Length: > 0 } sintomas)
        {
            l.Add($"Síntomas: {sintomas}");
        }

        if (o.FechaPrometida is { } prometida)
        {
            l.Add($"Fecha prometida: {prometida.ToString("dd/MM/yyyy HH:mm", Cultura)} UTC");
        }

        if (o.Recepcion is { } r)
        {
            if (r.LecturaUso is { } lectura)
            {
                l.Add($"Lectura de uso: {lectura.ToString("0.####", Cultura)} {r.MedidaUso}");
            }

            if (r.NivelCombustible is { } combustible)
            {
                l.Add($"Nivel de combustible: {combustible}");
            }

            if (r.Condiciones is { Length: > 0 } condiciones)
            {
                l.Add($"Condiciones de la unidad: {condiciones}");
            }

            if (r.Observaciones is { Length: > 0 } observaciones)
            {
                l.Add($"Observaciones: {observaciones}");
            }

            foreach (var p in r.Pertenencias.Where(p => !p.Retirada))
            {
                l.Add($"{(p.Clase == "dano" ? "Daño" : "Pertenencia")}: {p.Descripcion}");
            }

            foreach (var x in r.Respuestas.Where(x => x.Respuesta is not null))
            {
                l.Add($"{x.Texto}: {x.Respuesta}{(x.Nota is { Length: > 0 } nota ? " (" + nota + ")" : string.Empty)}");
            }

            l.Add(r.AceptacionNombre is { } aceptada ? $"Aceptación de: {aceptada}" : r.SinAceptacionMotivo is { } motivo ? $"Sin aceptación: {motivo}" : "Sin aceptación del cliente.");
        }

        l.Add(MarcaProvisional);
        return l;
    }

    public static byte[] Generar(DatosDelComprobante datos)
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
        renderizador.PdfDocument.Info.CreationDate = datos.Orden.CreadoEn.UtcDateTime;
        using var salida = new MemoryStream();
        renderizador.PdfDocument.Save(salida, false);
        return salida.ToArray();
    }
}
