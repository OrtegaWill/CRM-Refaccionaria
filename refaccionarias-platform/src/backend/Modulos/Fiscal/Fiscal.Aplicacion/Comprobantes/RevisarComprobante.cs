using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Contratos;
using Plataforma.Fiscal.Dominio.Armado;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

/// <summary>Cuerpo de <c>POST /comprobantes/revisar</c> (SPEC-FIS-001 §6.1 punto 6).</summary>
public sealed record PeticionDeRevision(Guid? DocumentoId, Guid? ReceptorTerceroId, string? UsoCfdi, string? FormaPago);

/// <summary>Algo que impide facturar, con el código que daría <c>POST /comprobantes</c>.</summary>
public sealed record ImpedimentoDto(string Codigo, string Mensaje)
{
    public string? Campo { get; init; }

    public object? Lineas { get; init; }

    public object? Opciones { get; init; }

    public Guid? ComprobanteId { get; init; }
}

public sealed record ReceptorRevisadoDto(Guid TerceroId, string Rfc, string Nombre, string RegimenFiscal, string CodigoPostal, string? UsoHabitual, int Version);

public sealed record ImpuestoRevisadoDto(string Impuesto, string TipoFactor, decimal? TasaOCuota, decimal Base, decimal? Importe);

public sealed record ConceptoRevisadoDto(
    int Numero, string ClaveProdServ, string? NoIdentificacion, decimal Cantidad, string ClaveUnidad, string? Unidad, string Descripcion, decimal ValorUnitario, decimal Importe, decimal Descuento,
    string ObjetoImp, IReadOnlyList<ImpuestoRevisadoDto> Impuestos);

public sealed record RevisionDto(
    bool PuedeFacturar, IReadOnlyList<ImpedimentoDto> Impedimentos, ReceptorRevisadoDto? Receptor, string? UsoCfdi, string? FormaPago, string? MetodoPago, IReadOnlyList<ConceptoRevisadoDto> Conceptos,
    decimal? Subtotal, decimal? Descuento, decimal? Impuestos, decimal? Total, decimal TotalDocumento, decimal? Ajuste, int Version);

public sealed partial class SolicitarComprobante
{
    /// <summary>Folio de relleno: la revisión arma para calcular, no pide folio ni guarda nada.</summary>
    private const string SinFolio = "0";

    /// <summary>Las mismas reglas de facturar, reuniendo todos los impedimentos. Solo lee.</summary>
    public async Task<Resultado<RevisionDto>> RevisarAsync(SesionActual sesion, PeticionDeRevision p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        if (p.DocumentoId is not { } documentoId || documentoId == Guid.Empty)
        {
            return Resultado.Fallo<RevisionDto>(ErroresFiscales.DatosInvalidos([new DetalleError("documentoId", "Es obligatorio.")]));
        }

        var integrado = await documentos.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, documentoId, ct);
        if (integrado is null)
        {
            return Resultado.Fallo<RevisionDto>(ErroresFiscales.NoExiste("Documento"));
        }

        var doc = integrado.Documento;
        var impedimentos = new List<ImpedimentoDto>();
        void Impide(ErrorRegla e) => impedimentos.Add(Impedimento(e));

        if (await lectura.QuienAmparaAsync(sesion.EmpresaId, sesion.SucursalId, documentoId, ct) is { } ampara)
        {
            impedimentos.Add(Impedimento(ErroresFiscales.YaAmparado(null)) with { ComprobanteId = ampara });
        }

        var emisor = Utiles.Primero(await sql.ListarAsync(
            "SELECT rfc, nombre, regimen_fiscal, ambiente, proveedor FROM fis_emisor WHERE empresa_id = @e",
            l => new EmisorLeido(l.GetString(0), l.GetString(1), l.GetString(2), l.GetString(3), Utiles.TextoONulo(l, 4)), ct, ("@e", sesion.EmpresaId)));
        var sucursal = Utiles.Primero(await sql.ListarAsync(
            "SELECT codigo_postal, zona_horaria FROM fis_sucursal WHERE empresa_id = @e AND sucursal_id = @s",
            l => Tuple.Create(l.GetString(0), l.GetString(1)), ct, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        var zona = sucursal is null ? null : ZonasHorarias.Buscar(sucursal.Item2);
        if (emisor is null || zona is null)
        {
            Impide(ErroresFiscales.EmisorIncompleto());
        }

        if (emisor is not null && (emisor.Proveedor is null || !proveedores.Any(x => string.Equals(x.Clave, emisor.Proveedor, StringComparison.Ordinal))))
        {
            Impide(ErroresFiscales.ProveedorNoConfigurado());
        }

        if (ValidarDocumento(doc) is { } errorDeDocumento)
        {
            Impide(errorDeDocumento);
        }

        var facturarCredito = (await parametros.ObtenerAsync(ParametrosDeFiscal.FacturarCredito, ct)) is { EsCorrecto: true } fc && fc.Valor.EsVerdadero;
        if (doc.ACredito && !facturarCredito)
        {
            Impide(ErroresFiscales.CreditoNoHabilitado());
        }

        var receptorTerceroId = doc.Cliente.Id;
        var elegido = await ReceptorDelDocumentoAsync(sesion.EmpresaId, doc.Cliente.Id, p.ReceptorTerceroId, ct);
        if (elegido.EsCorrecto)
        {
            receptorTerceroId = elegido.Valor;
        }
        else if (elegido.Error!.Codigo == ErroresFiscales.CodigoReceptorNoEsElCliente)
        {
            Impide(elegido.Error);
        }
        else
        {
            return Resultado.Fallo<RevisionDto>(elegido.Error);
        }

        var receptor = await EsPublicoEnGeneralAsync(sesion.EmpresaId, receptorTerceroId, ct)
            ? null
            : Utiles.Primero(await sql.ListarAsync(
                "SELECT rfc, nombre, regimen_fiscal, codigo_postal, uso_habitual, version FROM fis_receptor WHERE empresa_id = @e AND tercero_id = @t",
                l => new ReceptorRevisadoDto(receptorTerceroId, l.GetString(0), l.GetString(1), l.GetString(2), l.GetString(3), Utiles.TextoONulo(l, 4), l.GetInt32(5)), ct, ("@e", sesion.EmpresaId), ("@t", receptorTerceroId)));
        if (receptor is null)
        {
            Impide(ErroresFiscales.ReceptorSinDatos());
        }

        var local = TimeZoneInfo.ConvertTime(Utiles.Truncar(reloj.Ahora), zona ?? TimeZoneInfo.Utc).DateTime;
        var fecha = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, local.Second, DateTimeKind.Unspecified);
        var dia = DateOnly.FromDateTime(fecha);
        var uso = string.IsNullOrWhiteSpace(p.UsoCfdi) ? receptor?.UsoHabitual : p.UsoCfdi;

        IReadOnlyList<LineaParaFactura>? lineas = null;
        var version = await catalogos.VigenteAsync(ct);
        if (version is null)
        {
            Impide(ErroresFiscales.CatalogoNoCargado());
        }
        else
        {
            var preparadas = await PrepararLineasAsync(sesion.EmpresaId, doc, version.Id, dia, ct);
            if (preparadas.EsCorrecto)
            {
                lineas = preparadas.Valor;
            }
            else
            {
                Impide(preparadas.Error!);
            }

            if (string.IsNullOrWhiteSpace(uso))
            {
                Impide(ErroresFiscales.DatoInvalido("usoCfdi", "Es obligatorio."));
            }
            else if ((await catalogos.EvaluarUnaAsync(version.Id, CatalogosDelSat.UsoCfdi, uso, dia, ct)).Estado != EstadoDeClave.Vigente)
            {
                Impide(ErroresFiscales.DatoInvalido("usoCfdi", "No existe o no está vigente en el catálogo cargado."));
            }
        }

        // La forma solo tiene sentido en un documento que se pueda facturar: sin cobrar no hay pagos que medir.
        FormaElegida? forma = null;
        if (ValidarDocumento(doc) is null)
        {
            var elegida = await FormaDePagoAsync(sesion, integrado, p.FormaPago, ct);
            if (elegida.EsCorrecto)
            {
                forma = elegida.Valor;
            }
            else
            {
                Impide(elegida.Error!);
            }
        }

        // Con un proveedor que sella él no hace falta la llave del emisor (SPEC-FIS-002 §6.1).
        var sellaElProveedor = emisor?.Proveedor is { } clave && proveedores.FirstOrDefault(x => string.Equals(x.Clave, clave, StringComparison.Ordinal)) is { Capacidades.SellaElEmisor: false };
        var llave = sellaElProveedor ? Resultado.Correcto(Array.Empty<byte>()) : await certificados.LlaveActivaAsync(sesion.EmpresaId, ct);
        if (llave.EsCorrecto)
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(llave.Valor);
        }
        else
        {
            Impide(llave.Error!);
        }

        Dominio.Armado.Comprobante? armado = null;
        if (emisor is not null && sucursal is not null && receptor is not null && lineas is not null)
        {
            // Forma y uso que falten no cambian los importes: se arma con un relleno que no sale en la respuesta.
            var descuentoPorConcepto = proveedores.FirstOrDefault(x => string.Equals(x.Clave, emisor.Proveedor, StringComparison.Ordinal))?.Capacidades.DescuentoPorConcepto ?? true;
            var encabezado = new EncabezadoDeComprobante(
                ValoresDeLaGlobal.TipoDeComprobante, SinFolio, SinFolio, fecha, forma?.Forma ?? FormaPorDefinir, forma?.Metodo ?? MetodoContado, sucursal.Item1, ValoresDeLaGlobal.Exportacion,
                new Emisor(emisor.Rfc, emisor.Nombre, emisor.Regimen), new Receptor(receptor.Rfc, receptor.Nombre, receptor.CodigoPostal, receptor.RegimenFiscal, string.IsNullOrWhiteSpace(uso) ? SinFolio : uso), null, null);
            var resultado = ArmadorDeIngreso.Armar(encabezado, lineas, doc.Total, doc.PreciosConImpuesto, await TopeDeCentavosAsync(ct), descuentoPorConcepto);
            if (resultado.Error is { } error)
            {
                Impide(error.Codigo == ErroresFiscales.CodigoNoCuadra ? ErroresFiscales.NoCuadra(error.Mensaje, doc.Total) : ErroresFiscales.DeArmado(error.Codigo, error.Mensaje));
            }
            else
            {
                armado = resultado.Comprobante;
            }
        }

        var conceptosRevisados = armado is null ? [] : armado.Conceptos.Select((c, n) => new ConceptoRevisadoDto(
            n + 1, c.ClaveProdServ, c.NoIdentificacion, c.Cantidad, c.ClaveUnidad, c.Unidad, c.Descripcion, c.ValorUnitario, c.Importe, c.Descuento ?? 0m, c.ObjetoImp,
            [.. c.Traslados.Select(t => new ImpuestoRevisadoDto(t.Impuesto, t.TipoFactor, t.Tasa, t.Base, t.Importe))])).ToList();
        return Resultado.Correcto(new RevisionDto(
            impedimentos.Count == 0, impedimentos, receptor, uso, forma?.Forma, forma?.Metodo, conceptosRevisados,
            armado?.SubTotal, armado is null ? null : armado.Descuento ?? 0m, armado is null ? null : armado.TotalImpuestosTrasladados ?? 0m, armado?.Total, doc.Total, armado?.AjusteTotal, doc.Version));
    }

    private static ImpedimentoDto Impedimento(ErrorRegla e) => new(e.Codigo, e.Detalle.Count > 0 ? e.Detalle[0].Mensaje : e.Mensaje)
    {
        Campo = e.Detalle.Count > 0 ? e.Detalle[0].Campo : null,
        Lineas = e.Datos?.GetValueOrDefault("lineas"),
        Opciones = e.Datos?.GetValueOrDefault("opciones"),
    };
}
