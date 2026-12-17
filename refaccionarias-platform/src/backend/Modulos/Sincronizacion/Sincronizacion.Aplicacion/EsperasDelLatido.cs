using Plataforma.Compartido.Datos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Versiones en espera que informa el latido, en el central (IT-705; política de precios E7; SPEC-SYN-002 §8.5 «Aplicar o diferir»; SPEC-SYN-003 §8.8).
/// La espera es un ESTADO que la sucursal repite en cada latido mientras dure, no un evento: se registra como <c>en_espera</c> en
/// <c>syn_version_sucursal</c> solo si la fila no existe o ya está en espera. Nunca pisa <c>activa</c> ni <c>rechazada</c> (un latido atrasado no
/// deshace lo confirmado o lo rechazado). La empresa es la del ENLACE (el token), nunca algo del cuerpo; el ámbito debe ser válido, el número ≥ 1 y
/// publicado por esa empresa. Lo demás se ignora sin fallar el latido. Como máximo <see cref="Tope"/> por latido.
/// </summary>
internal static class EsperasDelLatido
{
    public const int Tope = 20;

    public static async Task RegistrarAsync(
        ComandosSql sql, IdentidadDelEnlace identidad, IReadOnlyList<VersionActiva>? enEspera, DateTimeOffset ahora, CancellationToken ct)
    {
        foreach (var v in (enEspera ?? []).Take(Tope))
        {
            if (v is null || !AmbitosDeVersion.Es(v.Ambito) || v.Numero < 1)
            {
                continue;
            }

            // Solo si está publicada por la empresa del enlace; si la fila ya existe, no cambia nada (ni estado, ni motivo, ni fecha).
            _ = await sql.EjecutarAsync(
                "INSERT INTO syn_version_sucursal (sucursal_id, ambito, numero, empresa_id, estado, motivo, actualizado_en) "
                + "SELECT @s, @a, @n, @e, 'en_espera', NULL, @ahora FROM syn_version_publicada WHERE empresa_id = @e AND ambito = @a AND numero = @n "
                + "ON DUPLICATE KEY UPDATE estado = syn_version_sucursal.estado",
                ct, ("@s", identidad.SucursalId), ("@a", v.Ambito), ("@n", v.Numero), ("@e", identidad.EmpresaId), ("@ahora", ahora));
        }
    }
}
