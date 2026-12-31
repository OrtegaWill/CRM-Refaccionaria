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

/// <summary>
/// Una PC en listas, consulta y edición (SPEC-SYN-001 §5, enmienda de DEC-314): los campos de <see cref="DispositivoDto"/> más <c>proteccion</c>
/// (<c>tpm</c>, <c>software</c>, <c>archivo</c> o nulo), <c>metodo</c> (<c>equipo</c> si tiene huella, <c>navegador</c> si no) y <c>codigoVenceEn</c> (el del código
/// vigente o nulo). Nunca viajan la huella, el código ni su resumen.
/// </summary>
public sealed record DispositivoConAutorizacionDto(
    Guid Id,
    string Nombre,
    string Tipo,
    string Estado,
    Guid SucursalId,
    DescripcionDto Descripcion,
    DateTimeOffset? ActivadaEn,
    DateTimeOffset? UltimaActividadEn,
    int Version,
    string? Proteccion,
    string Metodo,
    DateTimeOffset? CodigoVenceEn)
{
    public const string MetodoEquipo = "equipo";
    public const string MetodoNavegador = "navegador";

    public static DispositivoConAutorizacionDto De(Dispositivo d, DateTimeOffset? codigoVenceEn)
    {
        ArgumentNullException.ThrowIfNull(d);
        var basico = DispositivoDto.De(d);
        return new DispositivoConAutorizacionDto(
            basico.Id, basico.Nombre, basico.Tipo, basico.Estado, basico.SucursalId, basico.Descripcion, basico.ActivadaEn, basico.UltimaActividadEn, basico.Version,
            d.Proteccion is { } proteccion ? ProteccionDeLlaves.Nombre(proteccion) : null,
            d.UsaHuella ? MetodoEquipo : MetodoNavegador,
            codigoVenceEn);
    }
}

/// <summary>Consultas de PCs de la sucursal de la sesión. Una PC de otra sucursal o empresa se trata como inexistente (404).</summary>
public sealed class ConsultasDeDispositivos(IRepositorioDispositivos dispositivos, IRepositorioCodigos codigos, IReloj reloj)
{
    public async Task<Resultado<PaginaDeDatos<DispositivoConAutorizacionDto>>> ListarAsync(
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
                return Resultado.Fallo<PaginaDeDatos<DispositivoConAutorizacionDto>>(
                    ErroresSincronizacion.DatosInvalidos([new DetalleError("estado", "No es un estado de PC.")]));
            }
        }

        var lista = await dispositivos.ListarAsync(sesion.EmpresaId, sesion.SucursalId, filtro, string.IsNullOrEmpty(tipo) ? null : tipo, pagina, cancelacion);
        var vencimientos = await codigos.VencimientosVigentesAsync([.. lista.Datos.Select(d => d.Id)], reloj.Ahora, cancelacion);
        return Resultado.Correcto(lista.Convertir(d => DispositivoConAutorizacionDto.De(d, vencimientos.TryGetValue(d.Id, out var vence) ? vence : null)));
    }

    public async Task<Resultado<DispositivoConAutorizacionDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await dispositivos.BuscarAsync(sesion.EmpresaId, sesion.SucursalId, id, cancelacion) is not { } pc)
        {
            return Resultado.Fallo<DispositivoConAutorizacionDto>(ErroresSincronizacion.NoExiste("PC"));
        }

        var vencimientos = await codigos.VencimientosVigentesAsync([pc.Id], reloj.Ahora, cancelacion);
        return Resultado.Correcto(DispositivoConAutorizacionDto.De(pc, vencimientos.TryGetValue(pc.Id, out var vence) ? vence : null));
    }
}

/// <summary>
/// Genera el código de activación de una PC <c>pendiente</c>, <c>activa</c> o <c>revocada</c> (ADR-018, decisión 2; DEC-314, decisión 2): 8 dígitos, un solo uso,
/// 15 minutos. Los códigos anteriores sin usar de la misma PC se anulan. El código en claro se devuelve una vez; en la base queda su resumen. Una
/// <c>suspendida</c> da 409 <c>transicion_invalida</c>. Una <c>revocada</c> comprueba que su nombre no lo haya tomado otra PC no revocada (422
/// <c>nombre_repetido</c>) y pide lugar en la licencia como <see cref="ReactivarDispositivo"/> (DEC-315, P4); una activa ya cuenta y no la pide.
/// Sobre la PC propia sí se permite: el código se usa en ella misma.
/// </summary>
public sealed class GenerarCodigo(
    IConexionOperacion operacion,
    IRepositorioDispositivos dispositivos,
    IRepositorioCodigos codigos,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    ILicencias licencias)
{
    public Task<Resultado<CodigoGeneradoDto>> EjecutarAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var pc = await GeneradorDeCodigos.BloquearPcAsync(dispositivos, codigos, sesion.EmpresaId, sesion.SucursalId, id, reloj.Ahora, ct);
                if (pc is null)
                {
                    return Resultado.Fallo<CodigoGeneradoDto>(ErroresSincronizacion.NoExiste("PC"));
                }

                if (pc.Estado == EstadoDePc.Revocada)
                {
                    if (await dispositivos.ExisteNombreAsync(pc.SucursalId, pc.Nombre, ct))
                    {
                        return Resultado.Fallo<CodigoGeneradoDto>(ErroresSincronizacion.NombreRepetido());
                    }

                    var cabe = await licencias.PuedeAgregarAsync(
                        CodigosDeTope.Pcs, new LugarDelAlta(sesion.OrganizacionId, sesion.EmpresaId, pc.SucursalId), repone: false, ct);
                    if (!cabe.EsCorrecto)
                    {
                        return Resultado.Fallo<CodigoGeneradoDto>(cabe.Error!);
                    }
                }

                return await GeneradorDeCodigos.GenerarAsync(
                    pc, codigos, reloj.Ahora, identificadores, new OrigenDelCambio(sesion.UsuarioId, sesion.DispositivoId), ct);
            },
            cancelacion);
    }
}

/// <summary>
/// <c>DELETE /syn/dispositivos/{id}/codigo</c> (IT-845): anula el código vigente de la PC; sin código vigente no hace nada y responde igual. Deja bitácora
/// (<c>pc</c>/<c>anular_codigo</c>, sin el código ni su resumen) solo si anuló alguno. Una PC de otra sucursal o empresa responde 404.
/// </summary>
public sealed class AnularCodigoDeDispositivo(IConexionOperacion operacion, IRepositorioDispositivos dispositivos, IRepositorioCodigos codigos, IReloj reloj)
{
    public Task<Resultado> EjecutarAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var pc = await dispositivos.BuscarAsync(sesion.EmpresaId, sesion.SucursalId, id, ct);
                if (pc is null)
                {
                    return Resultado.Fallo(ErroresSincronizacion.NoExiste("PC"));
                }

                var ahora = reloj.Ahora;
                var anuladas = await codigos.AnularVigentesAsync(pc.Id, ahora, new OrigenDelCambio(sesion.UsuarioId, sesion.DispositivoId), ct);
                if (anuladas > 0)
                {
                    await EscritorDeBitacora.EscribirAsync(
                        operacion, "pc", pc.Id, "anular_codigo", null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["codigosAnulados"] = anuladas }),
                        sesion.UsuarioId, sesion.DispositivoId, null, ct, sesion.EmpresaId, sesion.SucursalId, ahora);
                }

                return Resultado.Correcto();
            },
            cancelacion);
    }
}

/// <summary>
/// <c>PATCH /syn/dispositivos/{id}</c> (IT-845; SPEC-SYN-001 §5, «Editar»): cambia nombre y tipo de una PC pendiente, activa o suspendida. La <c>version</c>
/// que el cliente leyó es obligatoria y debe ser la actual (409 de concurrencia). Nombre repetido entre las no revocadas: 422 <c>nombre_repetido</c>; tipo
/// que no existe: 422 <c>tipo_no_valido</c>; revocada: 409 <c>transicion_invalida</c>. No toca la autorización. Publica <c>syn.pc.actualizada</c> en la misma
/// transacción si algo cambió.
/// </summary>
public sealed class EditarDispositivo(
    IConexionOperacion operacion, IRepositorioDispositivos dispositivos, IRepositorioCodigos codigos, IReloj reloj, IEventos eventos)
{
    public Task<Resultado<DispositivoConAutorizacionDto>> EjecutarAsync(
        SesionActual sesion, Guid id, string? nombre, string? tipo, int? versionEsperada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (versionEsperada is null)
                {
                    return Resultado.Fallo<DispositivoConAutorizacionDto>(
                        ErroresSincronizacion.DatosInvalidos([new DetalleError("version", "Es obligatoria.")]));
                }

                // Primero la fila de la PC con FOR UPDATE y después la comparación de versión y la búsqueda del nombre: dos ediciones a la vez se turnan en
                // esa fila, así que la perdedora lee la versión nueva y recibe la versión obsoleta, sin interbloqueo con el bloqueo del nombre.
                var pc = await dispositivos.BuscarPorIdParaModificarAsync(id, ct);
                if (pc is null || pc.EmpresaId != sesion.EmpresaId || pc.SucursalId != sesion.SucursalId)
                {
                    return Resultado.Fallo<DispositivoConAutorizacionDto>(ErroresSincronizacion.NoExiste("PC"));
                }

                if (!pc.EsVersion(versionEsperada.Value))
                {
                    return Resultado.Fallo<DispositivoConAutorizacionDto>(ErroresSincronizacion.VersionObsoleta());
                }

                var antes = pc.Version;
                var editada = pc.Editar(nombre, tipo, reloj.Ahora, new OrigenDelCambio(sesion.UsuarioId, sesion.DispositivoId));
                if (!editada.EsCorrecto)
                {
                    return Resultado.Fallo<DispositivoConAutorizacionDto>(editada.Error!);
                }

                if (pc.Version != antes)
                {
                    if (!await dispositivos.ExisteTipoAsync(pc.Tipo, ct))
                    {
                        return Resultado.Fallo<DispositivoConAutorizacionDto>(ErroresSincronizacion.TipoNoValido());
                    }

                    if (await dispositivos.BuscarNoRevocadaPorNombreParaModificarAsync(pc.SucursalId, pc.Nombre, ct) is { } otra && otra.Id != pc.Id)
                    {
                        return Resultado.Fallo<DispositivoConAutorizacionDto>(ErroresSincronizacion.NombreRepetido());
                    }

                    try
                    {
                        await dispositivos.GuardarAsync(ct);
                    }
                    catch (ConflictoDeVersionException)
                    {
                        return Resultado.Fallo<DispositivoConAutorizacionDto>(ErroresSincronizacion.VersionObsoleta());
                    }
                    catch (ConflictoDeUnicidadException)
                    {
                        return Resultado.Fallo<DispositivoConAutorizacionDto>(ErroresSincronizacion.NombreRepetido());
                    }

                    await PcsEnElCentral.PublicarAsync(eventos, pc, reloj.Ahora, ct);
                }

                var vencimientos = await codigos.VencimientosVigentesAsync([pc.Id], reloj.Ahora, ct);
                return Resultado.Correcto(DispositivoConAutorizacionDto.De(pc, vencimientos.TryGetValue(pc.Id, out var vence) ? vence : null));
            },
            cancelacion);
    }
}

internal static class GeneradorDeCodigos
{
    private const int IntentosParaUnCodigoLibre = 10;

    /// <summary>
    /// Busca la PC de la empresa y sucursal dadas para darle un código y deja su fila bloqueada: dos emisiones de la misma PC, desde la sucursal o por orden
    /// del central, van una tras otra y la segunda ve y anula el código de la primera (IT-1051; un solo código vigente por PC, SPEC-SYN-001 §7). El orden de
    /// bloqueos es el de la activación, primero el código y después la PC: al revés, generar mientras se usa el código vigente se cruzaría con ella (1213).
    /// Quien llama vuelve a listar los vigentes con la PC ya bloqueada. Nula si la PC no existe en esa empresa y sucursal; en ese caso no bloquea nada.
    /// </summary>
    public static async Task<Dispositivo?> BloquearPcAsync(
        IRepositorioDispositivos dispositivos, IRepositorioCodigos codigos, Guid empresaId, Guid sucursalId, Guid id, DateTimeOffset ahora, CancellationToken ct)
    {
        if (await dispositivos.BuscarAsync(empresaId, sucursalId, id, ct) is null)
        {
            return null;
        }

        _ = await codigos.ListarVigentesDeParaModificarAsync(id, ahora, ct);
        return await dispositivos.BuscarPorIdParaModificarAsync(id, ct);
    }

    /// <summary>Genera el código de una PC pendiente, activa o revocada, anula los anteriores sin usar y guarda el resumen del nuevo.</summary>
    public static async Task<Resultado<CodigoGeneradoDto>> GenerarAsync(
        Dispositivo pc, IRepositorioCodigos codigos, DateTimeOffset ahora, IGeneradorIdentificador identificadores, OrigenDelCambio origen, CancellationToken ct)
    {
        if (pc.Estado == EstadoDePc.Suspendida)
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

public sealed class RevocarDispositivo(IConexionOperacion operacion, IRepositorioDispositivos dispositivos, IReloj reloj, IEventos eventos, ICierreDeSesionesDePc cierre, IReloj relojDelCierre)
    : CambiarEstadoDePc(operacion, dispositivos, reloj, eventos)
{
    // IT-846 (ADR-018 d.7): revocar cierra las sesiones de la PC en la misma transacción; si el cierre falla, no se revoca.
    protected override async Task<Resultado> AntesDeAplicarAsync(SesionActual sesion, Dispositivo pc, CancellationToken ct)
    {
        _ = await cierre.CerrarAsync(pc.Id, relojDelCierre.Ahora, ct);
        return Resultado.Correcto();
    }

    protected override string Accion => "revocar";

    protected override bool ProhibidaSobreLaPropia => true;

    protected override Resultado Aplicar(Dispositivo pc, DateTimeOffset ahora, OrigenDelCambio origen) => pc.Revocar(ahora, origen);
}
