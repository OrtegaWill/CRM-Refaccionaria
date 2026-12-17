using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Comprobación previa de <c>POST /pcs/{id}/renombrar</c> en el central (SPEC-SYN-003 §6; IT-692). Sobre la copia: revocada, 409
/// <c>syn.dispositivo.transicion_invalida</c>; nombre en uso por otra PC no revocada o por una orden <c>altaPc</c>/<c>renombrarPc</c> pendiente, 422
/// <c>syn.dispositivo.nombre_repetido</c>. La sucursal tiene la última palabra. Sin segundo factor.
/// </summary>
public sealed class PreviaDeRenombrarPc(NombresDePc nombres, Guid empresaId)
{
    /// <summary>Valida el nombre del cuerpo (mismas reglas que el dominio) y devuelve el nombre recortado, o el error 422 con <c>detalle[campo=nombre]</c>.</summary>
    public static Resultado<string> Validar(string? nombre)
    {
        var limpio = (nombre ?? string.Empty).Trim();
        string? motivo = null;
        if (limpio.Length == 0)
        {
            motivo = "Es obligatorio.";
        }
        else if (limpio.Length > Dispositivo.LongitudNombre)
        {
            motivo = $"No puede pasar de {Dispositivo.LongitudNombre} caracteres.";
        }
        else if (limpio.Any(char.IsControl))
        {
            motivo = "No puede llevar caracteres de control.";
        }

        return motivo is null
            ? Resultado.Correcto(limpio)
            : Resultado.Fallo<string>(ErroresSincronizacion.DatosInvalidos([new DetalleError("nombre", motivo)]));
    }

    public async Task<ErrorRegla?> ComprobarAsync(PcDeLaCopia pc, string nombre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(pc);
        if (pc.Estado == Dispositivo.NombreDeEstado(EstadoDePc.Revocada))
        {
            return ErroresSincronizacion.TransicionInvalida("renombrar", pc.Estado);
        }

        return await nombres.EnUsoAsync(empresaId, pc.SucursalId, nombre, pc.Id, cancelacion) ? ErroresSincronizacion.NombreRepetido() : null;
    }
}

/// <summary>
/// Orden <c>renombrarPc</c> en la sucursal (SPEC-SYN-002 §10; IT-692): cambia el nombre de una PC pendiente, activa o suspendida. Nombre único entre las no
/// revocadas (rechazada <c>syn.dispositivo.nombre_repetido</c>); guarda y publica <c>syn.pc.actualizada</c> en la misma transacción. Con el mismo nombre,
/// ejecutada sin evento.
/// </summary>
public sealed class RenombrarPcPorOrden(IRepositorioDispositivos dispositivos, ContextoDeOrdenDelCentral contexto, IReloj reloj, IEventos eventos) : IOrdenDelCentral
{
    public string Tipo => TiposDeOrden.RenombrarPc;

    public async Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(orden);
        System.Text.Json.JsonElement cuerpo;
        try
        {
            cuerpo = System.Text.Json.JsonElement.Parse(orden.Cuerpo);
        }
        catch (System.Text.Json.JsonException)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, "cuerpo_no_valido");
        }

        if (cuerpo.ValueKind != System.Text.Json.JsonValueKind.Object || !cuerpo.TryGetProperty("dispositivoId", out var d) || !d.TryGetGuid(out var id)
            || !cuerpo.TryGetProperty("nombre", out var n) || n.ValueKind != System.Text.Json.JsonValueKind.String)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, "cuerpo_no_valido");
        }

        var pc = await dispositivos.BuscarParaModificarAsync(contexto.EmpresaId, contexto.SucursalId, id, cancelacion);
        if (pc is null)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, ErroresSincronizacion.CodigoNoExiste);
        }

        var validado = PreviaDeRenombrarPc.Validar(n.GetString());
        if (!validado.EsCorrecto)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, validado.Error!.Codigo);
        }

        var otra = await dispositivos.BuscarNoRevocadaPorNombreParaModificarAsync(contexto.SucursalId, validado.Valor, cancelacion);
        if (otra is not null && otra.Id != pc.Id)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, ErroresSincronizacion.CodigoNombreRepetido);
        }

        var antes = pc.Nombre;
        var cambiada = pc.Renombrar(validado.Valor, reloj.Ahora, OrigenDelCambio.Servidor);
        if (!cambiada.EsCorrecto)
        {
            return new ResultadoDeOrden(EstadosDeOrden.Rechazada, cambiada.Error!.Codigo);
        }

        if (string.Equals(antes, pc.Nombre, StringComparison.Ordinal))
        {
            return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, null);
        }

        await dispositivos.GuardarAsync(cancelacion);
        await PcsEnElCentral.PublicarAsync(eventos, pc, reloj.Ahora, cancelacion);
        return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, null);
    }
}
