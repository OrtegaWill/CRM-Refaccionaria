using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Orden <c>altaPc</c> en la sucursal (IT-693; enmienda de PCs, Alta; SPEC-SYN-002 §10): <c>{ dispositivoId, nombre, tipo, resumen, venceEn }</c>.
/// Si la PC no existe, primero la licencia (<see cref="ILicencias"/>, <c>repone</c> si hay una revocada, como <c>RegistrarDispositivo</c>), luego la
/// registra <c>pendiente</c> CON ESE ID y le crea el código desde el resumen con el <c>venceEn</c> de la orden (hora del central). Si ya está
/// <c>pendiente</c> o <c>activa</c> («otro código» / autorizar de nuevo, IT-852), anula los códigos vigentes y guarda el nuevo sin cambiar el estado ni pedir
/// licencia; una <c>revocada</c> antes comprueba su nombre y pide lugar (<c>repone: false</c>, como reactivar). <c>suspendida</c>: <c>transicion_invalida</c>. Resumen ya presente:
/// <c>syn.dispositivo.codigo_repetido</c>. Todo se comprueba antes de escribir (la orden rechazada confirma su transacción). Publica <c>syn.pc.actualizada</c>.
/// </summary>
public sealed class AltaDePcPorOrden(
    IRepositorioDispositivos dispositivos, IRepositorioCodigos codigos, ContextoDeOrdenDelCentral contexto, IReloj reloj, IEventos eventos, ILicencias licencias,
    IGeneradorIdentificador identificadores, ComandosSql sql) : IOrdenDelCentral
{
    public string Tipo => TiposDeOrden.AltaPc;

    public async Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(orden);
        if (Leer(orden.Cuerpo) is not { } alta)
        {
            return Rechazada("cuerpo_no_valido");
        }

        var ahora = reloj.Ahora;
        var origen = OrigenDelCambio.Servidor;
        var pc = await GeneradorDeCodigos.BloquearPcAsync(
            dispositivos, codigos, contexto.EmpresaId, contexto.SucursalId, alta.DispositivoId, ahora, cancelacion);
        var nueva = pc is null;
        if (pc is null)
        {
            var repone = await sql.ContarAsync(
                "SELECT COUNT(*) FROM syn_dispositivo WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'revocada'", cancelacion,
                ("@e", contexto.EmpresaId), ("@s", contexto.SucursalId)) > 0;
            var cabe = await licencias.PuedeAgregarAsync(
                CodigosDeTope.Pcs, new LugarDelAlta(contexto.OrganizacionId, contexto.EmpresaId, contexto.SucursalId), repone, cancelacion);
            if (!cabe.EsCorrecto)
            {
                return Rechazada(cabe.Error!.Codigo);
            }

            var registrada = Dispositivo.Registrar(alta.DispositivoId, contexto.EmpresaId, contexto.SucursalId, alta.Nombre, alta.Tipo, ahora, origen);
            if (!registrada.EsCorrecto)
            {
                return Rechazada(registrada.Error!.Codigo);
            }

            pc = registrada.Valor;
            if (!await dispositivos.ExisteTipoAsync(pc.Tipo, cancelacion))
            {
                return Rechazada(ErroresSincronizacion.CodigoTipoNoValido);
            }

            if (await dispositivos.ExisteNombreAsync(pc.SucursalId, pc.Nombre, cancelacion))
            {
                return Rechazada(ErroresSincronizacion.CodigoNombreRepetido);
            }
        }
        else if (pc.Estado is EstadoDePc.Suspendida)
        {
            return Rechazada(ErroresSincronizacion.CodigoTransicionInvalida);
        }
        else if (pc.Estado is EstadoDePc.Revocada)
        {
            // IT-852 (DEC-315 P3 y P4): autorizar de nuevo una revocada vuelve a ocupar lugar, como reactivar (sin reponer), y su nombre no puede haberse tomado.
            // Nombre y tipo del cuerpo se ignoran: la PC conserva los suyos. Sigue revocada hasta que se use el código.
            if (await dispositivos.ExisteNombreAsync(pc.SucursalId, pc.Nombre, cancelacion))
            {
                return Rechazada(ErroresSincronizacion.CodigoNombreRepetido);
            }

            var cabeLaRevocada = await licencias.PuedeAgregarAsync(
                CodigosDeTope.Pcs, new LugarDelAlta(contexto.OrganizacionId, contexto.EmpresaId, contexto.SucursalId), repone: false, cancelacion);
            if (!cabeLaRevocada.EsCorrecto)
            {
                return Rechazada(cabeLaRevocada.Error!.Codigo);
            }
        }

        if (await codigos.ExisteResumenAsync(alta.Resumen, cancelacion))
        {
            return Rechazada(ErroresSincronizacion.CodigoCodigoRepetido);
        }

        if (nueva)
        {
            try
            {
                await dispositivos.AgregarAsync(pc, cancelacion);
            }
            catch (ConflictoDeUnicidadException)
            {
                return Rechazada(ErroresSincronizacion.CodigoNombreRepetido);
            }
        }
        else
        {
            foreach (var anterior in await codigos.ListarVigentesDeParaModificarAsync(pc.Id, ahora, cancelacion))
            {
                anterior.Anular(ahora, origen);
            }
        }

        // El vencimiento es el de la orden (hora del central), no la hora de llegada más 15 minutos.
        await codigos.AgregarAsync(CodigoActivacion.CrearConResumen(identificadores.Nuevo(), pc.Id, alta.Resumen, alta.VenceEn, ahora, origen), cancelacion);
        await PcsEnElCentral.PublicarAsync(eventos, pc, ahora, cancelacion);
        return new ResultadoDeOrden(EstadosDeOrden.Ejecutada, null);
    }

    private static ResultadoDeOrden Rechazada(string codigo) => new(EstadosDeOrden.Rechazada, codigo);

    private sealed record Alta(Guid DispositivoId, string? Nombre, string? Tipo, byte[] Resumen, DateTimeOffset VenceEn);

    private static Alta? Leer(string cuerpo)
    {
        var leido = JsonElement.Parse(cuerpo);
        if (leido.ValueKind != JsonValueKind.Object
            || !leido.TryGetProperty("dispositivoId", out var d) || !d.TryGetGuid(out var id) || id == Guid.Empty
            || !leido.TryGetProperty("resumen", out var r) || r.ValueKind != JsonValueKind.String || r.GetString() is not { Length: 64 } hex
            || !leido.TryGetProperty("venceEn", out var v) || v.ValueKind != JsonValueKind.String || !v.TryGetDateTimeOffset(out var venceEn))
        {
            return null;
        }

        byte[] resumen;
        try
        {
            resumen = Convert.FromHexString(hex);
        }
        catch (FormatException)
        {
            return null;
        }

        return new Alta(
            id, leido.TryGetProperty("nombre", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null,
            leido.TryGetProperty("tipo", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null, resumen, venceEn);
    }
}
