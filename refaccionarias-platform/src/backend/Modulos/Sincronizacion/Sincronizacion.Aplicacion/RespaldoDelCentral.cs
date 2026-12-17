using Plataforma.Compartido;
using Plataforma.Compartido.Datos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Una línea de la instantánea del respaldo: la sucursal (32 hexadecimales, tal como la da MySQL con <c>HEX</c>), su época y lo recibido que respalda.</summary>
public sealed record LineaDeRespaldo(string SucursalHex, int Epoca, long RecibidoHasta);

/// <summary>Cuántas sucursales avanzaron y cuántas quedaron sin cambio (no existe, otra época o el valor no sube).</summary>
public sealed record ResultadoDeRespaldo(int Avanzaron, int SinCambio);

/// <summary>
/// Comando <c>registrar-respaldo</c> del central (SPEC-INS-002 §2.1; IT-713). Un respaldo verificado del central avanza <c>purgable_hasta</c> de cada sucursal
/// hasta lo que ya tenía recibido cuando se tomó la instantánea: nunca baja (GREATEST), nunca pasa de lo recibido ahora (LEAST) y solo toca la época de la
/// instantánea. Todo en UNA transacción; la bitácora (BR-CORE-003) se escribe solo si el valor cambió. La sucursal se compara por el hexadecimal crudo
/// (<c>UNHEX</c>), nunca con <c>Guid.Parse</c>: el orden de bytes de un GUID no es el de la columna.
/// </summary>
public sealed class RegistrarRespaldoDelCentral(IConexionOperacion operacion, IReloj reloj)
{
    public const string EntidadDeBitacora = "estado_sucursal";
    public const string AccionDeBitacora = "purgable_avanzado";

    public async Task<ResultadoDeRespaldo> EjecutarAsync(IReadOnlyList<LineaDeRespaldo> instantanea, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(instantanea);
        var avanzaron = 0;
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var ahora = reloj.Ahora;
                foreach (var linea in instantanea)
                {
                    var antes = await sql.ListarAsync(
                        "SELECT sucursal_id, empresa_id, purgable_hasta FROM syn_estado_sucursal WHERE sucursal_id = UNHEX(@s) AND epoca = @e FOR UPDATE",
                        l => (Sucursal: l.GetGuid(0), Empresa: l.GetGuid(1), Purgable: l.GetInt64(2)), ct, ("@s", linea.SucursalHex), ("@e", linea.Epoca));
                    if (antes.Count == 0)
                    {
                        continue;
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE syn_estado_sucursal SET purgable_hasta = GREATEST(purgable_hasta, LEAST(@valor, recibido_hasta)), actualizado_en = @ahora "
                        + "WHERE sucursal_id = UNHEX(@s) AND epoca = @e",
                        ct, ("@valor", linea.RecibidoHasta), ("@ahora", ahora), ("@s", linea.SucursalHex), ("@e", linea.Epoca));
                    var despues = Convert.ToInt64(
                        await sql.EscalarAsync("SELECT purgable_hasta FROM syn_estado_sucursal WHERE sucursal_id = UNHEX(@s)", ct, ("@s", linea.SucursalHex)),
                        System.Globalization.CultureInfo.InvariantCulture);
                    if (despues == antes[0].Purgable)
                    {
                        continue;
                    }

                    avanzaron++;
                    await EscritorDeBitacora.EscribirAsync(
                        operacion, EntidadDeBitacora, antes[0].Sucursal, AccionDeBitacora,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["purgableHasta"] = antes[0].Purgable, ["epoca"] = linea.Epoca }),
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["purgableHasta"] = despues, ["epoca"] = linea.Epoca }),
                        null, null, null, ct, antes[0].Empresa, antes[0].Sucursal, ahora);
                }

                return Resultado.Correcto();
            },
            cancelacion);
        _ = resultado;
        return new ResultadoDeRespaldo(avanzaron, instantanea.Count - avanzaron);
    }
}
