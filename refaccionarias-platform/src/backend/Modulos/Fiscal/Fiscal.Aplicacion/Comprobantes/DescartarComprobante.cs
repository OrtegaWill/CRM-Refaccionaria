using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

public sealed record PeticionDeDescarte(string? Motivo, int? Version);

/// <summary>
/// <c>POST /comprobantes/{id}/descartar</c> (SPEC-FIS-001 §6.1 punto 6): retira de la cola un comprobante que consta que no se ha timbrado y libera sus documentos. Solo <c>pendiente</c> con su
/// entrada también <c>pendiente</c>; <c>enviando</c>, <c>porConfirmar</c> y todo lo demás responden <c>fis.comprobante.ya_enviado</c>.
/// </summary>
public sealed class DescartarComprobante(
    IConexionOperacion operacion, ComandosSql sql, IReloj reloj, ProcesadorDeCola cola, RegistroFiscal registro, LecturaDeComprobantes lectura)
{
    public const int MaximoDeMotivo = 500;

    public async Task<Resultado<ComprobanteDto>> DescartarAsync(SesionActual sesion, Guid id, PeticionDeDescarte p, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        var errores = new List<DetalleError>();
        var motivo = p.Motivo?.Trim();
        if (string.IsNullOrEmpty(motivo) || motivo.Length > MaximoDeMotivo)
        {
            errores.Add(new DetalleError("motivo", $"Es obligatorio: por qué se descarta (hasta {MaximoDeMotivo} caracteres)."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.DatosInvalidos(errores));
        }

        return await operacion.EjecutarAsync(
            async ct =>
            {
                var o = await ComprobanteConSuEntrada.BloquearAsync(sql, sesion, id, ct);
                if (o is null)
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.NoExiste("Comprobante"));
                }

                if (o.Version != p.Version)
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.VersionObsoleta("Comprobante"));
                }

                if (o is not { Estado: "pendiente", EstadoCola: "pendiente", ColaId: { } colaId })
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.YaEnviado());
                }

                await cola.DescartarEnTransaccionAsync(colaId, sesion, id, motivo!, Utiles.Truncar(reloj.Ahora), ct);
                await registro.BitacoraAsync(
                    "fis_comprobante",
                    id,
                    "descartar",
                    new Dictionary<string, object?> { ["estado"] = o.Estado, ["version"] = o.Version },
                    new Dictionary<string, object?> { ["estado"] = "descartado", ["motivo"] = motivo },
                    ct);
                return Resultado.Correcto((await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, id, ct))!);
            },
            cancelacion);
    }
}

/// <summary>El comprobante y su entrada de timbrado, como se leen para descartar o verificar.</summary>
internal sealed record ComprobanteConSuEntrada(string Estado, int Version, string Proveedor, Guid? ColaId, string? EstadoCola)
{
    private const string DeLaEntrada = "SELECT id, estado FROM fis_cola WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND operacion = 'timbrar' ORDER BY secuencia DESC LIMIT 1";
    private const string DelComprobante = "SELECT estado, version, proveedor FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s";

    /// <summary>
    /// Bloquea primero el comprobante y después su entrada vigente: es el orden con que la cola anota la respuesta del proveedor y el de resolver; así un cruce nunca deja a la cola como víctima de un
    /// bloqueo mutuo con la respuesta ya recibida. Estado y versión se comprueban con los dos bloqueados. Nulo si no existe en la sucursal.
    /// </summary>
    public static Task<ComprobanteConSuEntrada?> BloquearAsync(ComandosSql sql, SesionActual sesion, Guid id, CancellationToken ct) => LeerAsync(sql, sesion, id, " FOR UPDATE", ct);

    public static Task<ComprobanteConSuEntrada?> SinBloquearAsync(ComandosSql sql, SesionActual sesion, Guid id, CancellationToken ct) => LeerAsync(sql, sesion, id, string.Empty, ct);

    private static async Task<ComprobanteConSuEntrada?> LeerAsync(ComandosSql sql, SesionActual sesion, Guid id, string bloqueo, CancellationToken ct)
    {
        (string, object?)[] p = [("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var c = Utiles.Primero(await sql.ListarAsync(DelComprobante + bloqueo, l => Tuple.Create(l.GetString(0), l.GetInt32(1), l.GetString(2)), ct, p));
        var entrada = Utiles.Primero(await sql.ListarAsync(DeLaEntrada + bloqueo, l => Tuple.Create(l.GetGuid(0), l.GetString(1)), ct, p));
        return c is null ? null : new ComprobanteConSuEntrada(c.Item1, c.Item2, c.Item3, entrada?.Item1, entrada?.Item2);
    }
}
