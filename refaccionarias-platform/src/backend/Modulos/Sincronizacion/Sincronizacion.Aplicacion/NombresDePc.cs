using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// En el central: ¿el nombre ya lo usa otra PC de la sucursal? (SPEC-SYN-003 §6, 422 <c>syn.dispositivo.nombre_repetido</c>; IT-691). Cuenta las PCs no
/// revocadas de la copia y las órdenes <c>altaPc</c> y <c>renombrarPc</c> pendientes y vigentes de la sucursal con ese nombre. Es una comprobación previa:
/// la sucursal tiene la última palabra (llave única entre las no revocadas). Corre en la transacción de quien llama. Lee solo tablas de SYN.
/// </summary>
public sealed class NombresDePc(IConexionOperacion operacion, IReloj reloj)
{
    /// <summary>Verdadero si el nombre ya está en uso. <c>exceptoPcId</c> es la PC que se renombra: su propio nombre y sus propias órdenes no cuentan.</summary>
    public async Task<bool> EnUsoAsync(Guid empresaId, Guid sucursalId, string nombre, Guid? exceptoPcId, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nombre);
        var excepto = exceptoPcId?.ToString("D", CultureInfo.InvariantCulture) ?? string.Empty;
        return await new ComandosSql(operacion).ContarAsync(
            "SELECT EXISTS (SELECT 1 FROM syn_dispositivo WHERE empresa_id = @e AND sucursal_id = @s AND estado <> 'revocada' AND nombre = @n "
            + "AND id <> COALESCE(@x, UUID_TO_BIN('00000000-0000-0000-0000-000000000000'))) "
            + "OR EXISTS (SELECT 1 FROM syn_orden WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'pendiente' AND vence_en > @ahora "
            + "AND tipo IN ('altaPc', 'renombrarPc') AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.nombre')) COLLATE utf8mb4_0900_ai_ci = @n "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) <> @xt)",
            cancelacion, ("@e", empresaId), ("@s", sucursalId), ("@n", nombre.Trim()), ("@x", exceptoPcId), ("@xt", excepto), ("@ahora", reloj.Ahora)) > 0;
    }
}
