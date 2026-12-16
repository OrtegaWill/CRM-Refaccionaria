using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Registra una PC en la sucursal de la sesión, en estado <c>pendiente</c> (SPEC-SYN-001 §5). El tipo debe existir en la tabla de
/// configuración (DEC-095) y el nombre es único por sucursal. La empresa y la sucursal salen de la sesión, nunca del cliente. Antes de guardar
/// pregunta a la licencia si cabe una PC más en la sucursal (SPEC-SYN-004 §8, IT-685): sin licencia no se limita.
/// </summary>
public sealed class RegistrarDispositivo(
    IConexionOperacion operacion, IRepositorioDispositivos dispositivos, IReloj reloj, IGeneradorIdentificador identificadores, ILicencias licencias, ComandosSql sql,
    IEventos eventos)
{
    public Task<Resultado<DispositivoDto>> EjecutarAsync(SesionActual sesion, string? nombre, string? tipo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var registrada = Dispositivo.Registrar(
                    identificadores.Nuevo(), sesion.EmpresaId, sesion.SucursalId, nombre, tipo, reloj.Ahora, new OrigenDelCambio(sesion.UsuarioId, sesion.DispositivoId));
                if (!registrada.EsCorrecto)
                {
                    return Resultado.Fallo<DispositivoDto>(registrada.Error!);
                }

                var pc = registrada.Valor;
                if (!await dispositivos.ExisteTipoAsync(pc.Tipo, ct))
                {
                    return Resultado.Fallo<DispositivoDto>(ErroresSincronizacion.TipoNoValido());
                }

                if (await dispositivos.ExisteNombreAsync(pc.SucursalId, pc.Nombre, ct))
                {
                    return Resultado.Fallo<DispositivoDto>(ErroresSincronizacion.NombreRepetido());
                }

                // IT-685: el tope de PCs se consulta antes de insertar (la nueva no se cuenta a sí misma), en esta misma transacción. Repone si en la
                // sucursal hay una PC revocada (D1, provisional: sin historial de reposiciones, basta una); con el derecho vencido es lo único permitido.
                var repone = await sql.ContarAsync(
                    "SELECT COUNT(*) FROM syn_dispositivo WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'revocada'", ct,
                    ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 0;
                var cabe = await licencias.PuedeAgregarAsync(
                    CodigosDeTope.Pcs, new LugarDelAlta(sesion.OrganizacionId, sesion.EmpresaId, sesion.SucursalId), repone, ct);
                if (!cabe.EsCorrecto)
                {
                    return Resultado.Fallo<DispositivoDto>(cabe.Error!);
                }

                try
                {
                    await dispositivos.AgregarAsync(pc, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<DispositivoDto>(ErroresSincronizacion.NombreRepetido());
                }

                // IT-692: una PC pendiente también llega al central (syn.pc.actualizada, en la misma transacción).
                await PcsEnElCentral.PublicarAsync(eventos, pc, reloj.Ahora, ct);
                return Resultado.Correcto(DispositivoDto.De(pc));
            },
            cancelacion);
    }
}

/// <summary>Consultas de PCs de la sucursal de la sesión. Una PC de otra sucursal o empresa se trata como inexistente (404).</summary>
public sealed class ConsultasDeDispositivos(IRepositorioDispositivos dispositivos)
{
    public async Task<Resultado<PaginaDeDatos<DispositivoDto>>> ListarAsync(
        SesionActual sesion, string? estado, string? tipo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        EstadoDePc? filtro = null;
        if (!string.IsNullOrEmpty(estado))
        {
            try
            {
                filtro = Dispositivo.EstadoDeNombre(estado);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Resultado.Fallo<PaginaDeDatos<DispositivoDto>>(ErroresSincronizacion.DatosInvalidos([new DetalleError("estado", "No es un estado de PC.")]));
            }
        }

        var lista = await dispositivos.ListarAsync(sesion.EmpresaId, sesion.SucursalId, filtro, string.IsNullOrEmpty(tipo) ? null : tipo, pagina, cancelacion);
        return Resultado.Correcto(lista.Convertir(DispositivoDto.De));
    }

    public async Task<Resultado<DispositivoDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return await dispositivos.BuscarAsync(sesion.EmpresaId, sesion.SucursalId, id, cancelacion) is { } pc
            ? Resultado.Correcto(DispositivoDto.De(pc))
            : Resultado.Fallo<DispositivoDto>(ErroresSincronizacion.NoExiste("PC"));
    }
}

/// <summary>
/// Genera el código de activación de una PC pendiente: 8 dígitos, un solo uso, 15 minutos. Los códigos anteriores sin usar de la misma
/// PC se anulan. El código en claro se devuelve una vez; en la base queda su resumen.
/// </summary>
public sealed class GenerarCodigo(
    IConexionOperacion operacion,
    IRepositorioDispositivos dispositivos,
    IRepositorioCodigos codigos,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<CodigoGeneradoDto>> EjecutarAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var pc = await dispositivos.BuscarParaModificarAsync(sesion.EmpresaId, sesion.SucursalId, id, ct);
                if (pc is null)
                {
                    return Resultado.Fallo<CodigoGeneradoDto>(ErroresSincronizacion.NoExiste("PC"));
                }

                return await GeneradorDeCodigos.GenerarAsync(
                    pc, codigos, reloj.Ahora, identificadores, new OrigenDelCambio(sesion.UsuarioId, sesion.DispositivoId), ct);
            },
            cancelacion);
    }
}

internal static class GeneradorDeCodigos
{
    private const int IntentosParaUnCodigoLibre = 10;

    /// <summary>Genera el código de una PC pendiente, anula los anteriores sin usar y guarda el resumen del nuevo.</summary>
    public static async Task<Resultado<CodigoGeneradoDto>> GenerarAsync(
        Dispositivo pc, IRepositorioCodigos codigos, DateTimeOffset ahora, IGeneradorIdentificador identificadores, OrigenDelCambio origen, CancellationToken ct)
    {
        if (pc.Estado != EstadoDePc.Pendiente)
        {
            return Resultado.Fallo<CodigoGeneradoDto>(
                ErroresSincronizacion.TransicionInvalida("generar un código de activación para", Dispositivo.NombreDeEstado(pc.Estado)));
        }

        foreach (var anterior in await codigos.ListarVigentesDeParaModificarAsync(pc.Id, ahora, ct))
        {
            anterior.Anular(ahora, origen);
        }

        string texto;
        var intentos = 0;
        do
        {
            texto = CodigoActivacion.GenerarTexto();
            intentos++;
        }
        while (await codigos.ExisteResumenAsync(CodigoActivacion.Resumir(texto), ct) && intentos < IntentosParaUnCodigoLibre);

        var codigo = CodigoActivacion.Crear(identificadores.Nuevo(), pc.Id, texto, ahora, origen);
        await codigos.AgregarAsync(codigo, ct);
        return Resultado.Correcto(new CodigoGeneradoDto(texto, codigo.VenceEn));
    }
}

/// <summary>
/// Suspende, reactiva o revoca una PC de la sucursal de la sesión. Nadie suspende ni revoca la PC desde la que opera (DEC-091,
/// DEC-094). Si el cliente envía la versión que leyó, debe ser la actual; si dos cambios chocan, el segundo recibe la versión obsoleta.
/// </summary>
public abstract class CambiarEstadoDePc(IConexionOperacion operacion, IRepositorioDispositivos dispositivos, IReloj reloj, IEventos eventos)
{
    /// <summary>Verbo de la acción, para los mensajes ("suspender").</summary>
    protected abstract string Accion { get; }

    /// <summary>La acción no se puede hacer sobre la PC desde la que se opera.</summary>
    protected abstract bool ProhibidaSobreLaPropia { get; }

    protected abstract Resultado Aplicar(Dispositivo pc, DateTimeOffset ahora, OrigenDelCambio origen);

    /// <summary>Lo que se comprueba antes de aplicar el cambio, en la misma transacción. Por omisión, nada.</summary>
    protected virtual Task<Resultado> AntesDeAplicarAsync(SesionActual sesion, Dispositivo pc, CancellationToken ct) => Task.FromResult(Resultado.Correcto());

    public Task<Resultado<DispositivoDto>> EjecutarAsync(SesionActual sesion, Guid id, int? versionEsperada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var pc = await dispositivos.BuscarParaModificarAsync(sesion.EmpresaId, sesion.SucursalId, id, ct);
                if (pc is null)
                {
                    return Resultado.Fallo<DispositivoDto>(ErroresSincronizacion.NoExiste("PC"));
                }

                if (ProhibidaSobreLaPropia && pc.Id == sesion.DispositivoId)
                {
                    return Resultado.Fallo<DispositivoDto>(ErroresSincronizacion.EsElDeLaSesion(Accion));
                }

                if (versionEsperada is { } version && !pc.EsVersion(version))
                {
                    return Resultado.Fallo<DispositivoDto>(ErroresSincronizacion.VersionObsoleta());
                }

                var previo = await AntesDeAplicarAsync(sesion, pc, ct);
                if (!previo.EsCorrecto)
                {
                    return Resultado.Fallo<DispositivoDto>(previo.Error!);
                }

                var cambiada = Aplicar(pc, reloj.Ahora, new OrigenDelCambio(sesion.UsuarioId, sesion.DispositivoId));
                if (!cambiada.EsCorrecto)
                {
                    return Resultado.Fallo<DispositivoDto>(cambiada.Error!);
                }

                try
                {
                    await dispositivos.GuardarAsync(ct);
                }
                catch (ConflictoDeVersionException)
                {
                    return Resultado.Fallo<DispositivoDto>(ErroresSincronizacion.VersionObsoleta());
                }

                // IT-609: el central conoce el estado nuevo de la PC (syn.pc.actualizada, en la misma transacción).
                await PcsEnElCentral.PublicarAsync(eventos, pc, reloj.Ahora, ct);
                return Resultado.Correcto(DispositivoDto.De(pc));
            },
            cancelacion);
    }
}

public sealed class SuspenderDispositivo(IConexionOperacion operacion, IRepositorioDispositivos dispositivos, IReloj reloj, IEventos eventos)
    : CambiarEstadoDePc(operacion, dispositivos, reloj, eventos)
{
    protected override string Accion => "suspender";

    protected override bool ProhibidaSobreLaPropia => true;

    protected override Resultado Aplicar(Dispositivo pc, DateTimeOffset ahora, OrigenDelCambio origen) => pc.Suspender(ahora, origen);
}

/// <summary>Reactiva una PC suspendida. Vuelve a ocupar lugar, así que cuenta como agregar (SPEC-SYN-004 §5.3; IT-685, D2).</summary>
public sealed class ReactivarDispositivo(IConexionOperacion operacion, IRepositorioDispositivos dispositivos, IReloj reloj, IEventos eventos, ILicencias licencias)
    : CambiarEstadoDePc(operacion, dispositivos, reloj, eventos)
{
    protected override string Accion => "reactivar";

    protected override bool ProhibidaSobreLaPropia => false;

    // Solo una suspendida se reactiva; en otro estado responde la transición inválida, sin preguntar a la licencia.
    protected override Task<Resultado> AntesDeAplicarAsync(SesionActual sesion, Dispositivo pc, CancellationToken ct) =>
        pc.Estado == EstadoDePc.Suspendida
            ? licencias.PuedeAgregarAsync(CodigosDeTope.Pcs, new LugarDelAlta(sesion.OrganizacionId, sesion.EmpresaId, pc.SucursalId), repone: false, ct)
            : Task.FromResult(Resultado.Correcto());

    protected override Resultado Aplicar(Dispositivo pc, DateTimeOffset ahora, OrigenDelCambio origen) => pc.Reactivar(ahora, origen);
}

public sealed class RevocarDispositivo(IConexionOperacion operacion, IRepositorioDispositivos dispositivos, IReloj reloj, IEventos eventos)
    : CambiarEstadoDePc(operacion, dispositivos, reloj, eventos)
{
    protected override string Accion => "revocar";

    protected override bool ProhibidaSobreLaPropia => true;

    protected override Resultado Aplicar(Dispositivo pc, DateTimeOffset ahora, OrigenDelCambio origen) => pc.Revocar(ahora, origen);
}
