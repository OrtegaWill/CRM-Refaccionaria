using Plataforma.Compartido.Datos;

namespace Plataforma.Fiscal.Aplicacion.Proveedores;

/// <summary>
/// Id del emisor en el proveedor (<c>merchantId</c> de CFDI Express; IT-592): se guarda junto a la credencial de la empresa, por proveedor y ambiente, en <c>fis_credencial.emisor_en_proveedor</c>
/// (<c>fis/0009</c>). No es secreto. Sin fila o sin valor: nulo, y el convertidor responde que falta el dato.
/// </summary>
public static class EmisorEnProveedor
{
    public const int LargoMaximo = 64;

    public static async Task<string?> LeerAsync(ComandosSql sql, Guid empresaId, string? proveedor, string? ambiente, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (proveedor is null || ambiente is null)
        {
            return null;
        }

        var filas = await sql.ListarAsync(
            "SELECT emisor_en_proveedor FROM fis_credencial WHERE empresa_id = @e AND proveedor = @p AND ambiente = @a",
            l => l.IsDBNull(0) ? null : l.GetString(0), cancelacion, ("@e", empresaId), ("@p", proveedor), ("@a", ambiente));
        return filas.Count == 1 ? filas[0] : null;
    }

    /// <summary>Por qué no vale el id; nulo si vale.</summary>
    public static string? Validar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? "falta emisorEnProveedor"
        : valor.Length > LargoMaximo || !valor.All(c => c is > ' ' and < (char)127 and not '|') ? "emisorEnProveedor tiene caracteres o largo no válidos"
        : null;
}
