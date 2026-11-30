using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>La razón social que opera (FR-CORE-002). Pertenece a una organización.</summary>
public sealed class Empresa : EntidadDeCore
{
    public const int LongitudRazonSocial = 200;

    private Empresa()
    {
    }

    public Guid OrganizacionId { get; private set; }

    public string RazonSocial { get; private set; } = string.Empty;

    /// <summary>Sin espacios y en mayúsculas; único dentro de la organización. CORE no valida su formato (IT-004, P6).</summary>
    public string IdentificadorFiscal { get; private set; } = string.Empty;

    /// <summary>Código ISO 4217.</summary>
    public string Moneda { get; private set; } = string.Empty;

    /// <summary>Identificador de zona horaria IANA.</summary>
    public string ZonaHoraria { get; private set; } = string.Empty;

    public bool PreciosConImpuesto { get; private set; }

    /// <summary>BR-CORE-005: no hay borrado físico; lo que deja de usarse se desactiva.</summary>
    public bool Activo { get; private set; } = true;

    public static Resultado<Empresa> Crear(
        Guid id,
        Guid organizacionId,
        string? razonSocial,
        string? identificadorFiscal,
        string? moneda,
        string? zonaHoraria,
        bool preciosConImpuesto,
        DateTimeOffset ahora,
        OrigenDelCambio origen)
    {
        var errores = new List<DetalleError>();
        var empresa = new Empresa
        {
            OrganizacionId = organizacionId,
            RazonSocial = Validaciones.Texto("razonSocial", razonSocial, LongitudRazonSocial, errores),
            IdentificadorFiscal = Validaciones.IdentificadorFiscal(identificadorFiscal, errores),
            Moneda = Validaciones.Moneda(moneda, errores),
            ZonaHoraria = Validaciones.ZonaHoraria(zonaHoraria, errores),
            PreciosConImpuesto = preciosConImpuesto,
        };
        if (errores.Count > 0)
        {
            return Resultado.Fallo<Empresa>(ErroresCore.DatosInvalidos(errores));
        }

        empresa.MarcarCreada(id, ahora, origen);
        return Resultado.Correcto(empresa);
    }

    /// <summary>
    /// Cambia los datos de la empresa. Exige la versión que el cliente leyó: si otro cambio se guardó antes, se rechaza.
    /// Si no cambia nada, no se toca la versión.
    /// </summary>
    public Resultado Editar(
        int versionEsperada,
        string? razonSocial,
        string? identificadorFiscal,
        string? moneda,
        string? zonaHoraria,
        bool preciosConImpuesto,
        DateTimeOffset ahora,
        OrigenDelCambio origen)
    {
        if (versionEsperada != Version)
        {
            return Resultado.Fallo(ErroresCore.VersionObsoleta("Empresa"));
        }

        var errores = new List<DetalleError>();
        var nuevaRazon = Validaciones.Texto("razonSocial", razonSocial, LongitudRazonSocial, errores);
        var nuevoFiscal = Validaciones.IdentificadorFiscal(identificadorFiscal, errores);
        var nuevaMoneda = Validaciones.Moneda(moneda, errores);
        var nuevaZona = Validaciones.ZonaHoraria(zonaHoraria, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo(ErroresCore.DatosInvalidos(errores));
        }

        if (nuevaRazon == RazonSocial && nuevoFiscal == IdentificadorFiscal && nuevaMoneda == Moneda
            && nuevaZona == ZonaHoraria && preciosConImpuesto == PreciosConImpuesto)
        {
            return Resultado.Correcto();
        }

        RazonSocial = nuevaRazon;
        IdentificadorFiscal = nuevoFiscal;
        Moneda = nuevaMoneda;
        ZonaHoraria = nuevaZona;
        PreciosConImpuesto = preciosConImpuesto;
        MarcarCambiada(ahora, origen);
        return Resultado.Correcto();
    }
}
