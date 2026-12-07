namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress.Falso;

/// <summary>Un documento en el falso. Los identificadores son ficticios: el formato real del id del proveedor es pendiente de dato.</summary>
public sealed class FacturaDelFalso
{
    public required string Id { get; init; }

    public required string Serie { get; init; }

    public required string Folio { get; init; }

    public required string RfcReceptor { get; init; }

    public required decimal Total { get; init; }

    public required bool EnModoReal { get; init; }

    public required DateTimeOffset CreadaEn { get; init; }

    /// <summary>stamping, stamped, stamp_failed, cancel_pending o cancelled (R4).</summary>
    public string Estado { get; internal set; } = "stamping";

    public bool NecesitaReconciliacion { get; internal set; }

    public string? Uuid { get; internal set; }

    public string? Xml { get; internal set; }

    public string? Certificador { get; internal set; }

    public string? CodigoDeFalla { get; internal set; }

    public string? DetalleDeFalla { get; internal set; }

    public bool TieneAcuse { get; internal set; }

    public string? MotivoDeCancelacion { get; internal set; }
}
