using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Valores de DEC-094 y SPEC-SYN-001 §7 para la activación y la última actividad.</summary>
public static class ReglasDeActivacion
{
    /// <summary>Intentos fallidos por origen que producen la espera.</summary>
    public const int IntentosMaximos = 5;

    /// <summary>Ventana en la que se cuentan los intentos, y espera tras el quinto fallo.</summary>
    public static readonly TimeSpan Ventana = TimeSpan.FromMinutes(15);

    /// <summary>La última actividad de una PC se registra a lo más cada cinco minutos.</summary>
    public static readonly TimeSpan IntervaloDeActividad = TimeSpan.FromMinutes(5);

    /// <summary>Desafíos sin consumir ni vencer que se conservan por PC; los más viejos se descartan.</summary>
    public const int DesafiosVivosPorPc = 20;

    /// <summary>
    /// Cuánto se conservan los intentos fallidos de activar. La ventana sola no alcanza: mientras dura la espera (15 minutos desde el
    /// último fallo) se cuentan los fallos de los 15 minutos anteriores a él, así que importan los de los últimos 30 (DEC-212, N-07).
    /// </summary>
    public static readonly TimeSpan ConservacionDeIntentos = Ventana + Ventana;
}

/// <summary>
/// La regla de espera de DEC-094, la misma para activar y para pedir desafíos (DEC-212, N-06 y N-07): hay espera si el último fallo
/// ocurrió hace menos de 15 minutos y en los 15 minutos que lo preceden hubo cinco o más.
/// </summary>
internal static class EsperaPorIntentos
{
    public static async Task<bool> VigenteAsync(
        DateTimeOffset ahora, Func<Task<DateTimeOffset?>> ultimo, Func<DateTimeOffset, DateTimeOffset, Task<int>> contar)
    {
        if (await ultimo() is not { } momento || ahora - momento >= ReglasDeActivacion.Ventana)
        {
            return false;
        }

        return await contar(momento - ReglasDeActivacion.Ventana, momento) >= ReglasDeActivacion.IntentosMaximos;
    }
}

/// <summary>Lo que la PC envía al activarse: el código, su clave pública en JWK y la descripción (SPEC-SYN-001 §5).</summary>
public sealed record ComandoDeActivacion(string? Codigo, string? Kty, string? Crv, string? X, string? Y, DescripcionDePc Descripcion, string Origen);

/// <summary>
/// Activa una PC con su código y su clave pública (ADR-016, punto 1). Código inexistente, vencido, usado, de una PC que ya no está
/// pendiente, o un origen o un código con demasiados intentos fallidos: la misma respuesta en todos los casos (DEC-094). Cinco intentos
/// fallidos del mismo origen, o del mismo código desde cualquier origen (DEC-112 punto 5, DEC-212 N-07), en 15 minutos producen 15
/// minutos de espera, y durante la espera ni el código correcto sirve. Un rechazo no es un fallo de la operación: el intento se guarda.
/// </summary>
public sealed class ActivarDispositivo(
    IConexionOperacion operacion,
    IRepositorioDispositivos dispositivos,
    IRepositorioCodigos codigos,
    IRepositorioIntentosDeActivacion intentos,
    ICandadoPorClave candado,
    ISucursales sucursales,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IEventos eventos)
{
    public Task<Resultado<ResultadoDeActivacion>> EjecutarAsync(ComandoDeActivacion comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var clave = ClavePublica.Crear(comando.Kty, comando.Crv, comando.X, comando.Y);
        if (clave is null)
        {
            // Una clave mal formada es un error del cliente, y no revela nada del código: no cuenta como intento.
            return Task.FromResult(Resultado.Fallo<ResultadoDeActivacion>(ErroresSincronizacion.PeticionMalFormada()));
        }

        var resumen = CodigoActivacion.TieneForma(comando.Codigo) ? CodigoActivacion.Resumir(comando.Codigo!) : null;
        var rechazada = Resultado.Correcto(ResultadoDeActivacion.Rechazada);
        Task<Resultado<ResultadoDeActivacion>> OperarAsync(CancellationToken ct) => operacion.EjecutarAsync(t => ActivarAsync(comando, clave, resumen, t), ct);

        // El conteo y el alta del intento van serializados por origen y por código (SPEC-SYN-001 §7): sin esto, las peticiones
        // simultáneas no se ven entre sí. El orden es siempre origen y después código, así que no se cruzan.
        return candado.EnExclusivaAsync(
            AmbitosDeCandado.ActivacionPorOrigen,
            comando.Origen,
            async exclusivo =>
            {
                await intentos.PurgarAsync(reloj.Ahora - ReglasDeActivacion.ConservacionDeIntentos, exclusivo);
                return resumen is null
                    ? await OperarAsync(exclusivo)
                    : await candado.EnExclusivaAsync(AmbitosDeCandado.ActivacionPorCodigo, Convert.ToHexString(resumen), OperarAsync, rechazada, exclusivo);
            },
            rechazada,
            cancelacion);
    }

    private async Task<Resultado<ResultadoDeActivacion>> ActivarAsync(ComandoDeActivacion comando, ClavePublica clave, byte[]? resumen, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        if (await EsperaPorIntentos.VigenteAsync(
                ahora, () => intentos.UltimoAsync(comando.Origen, ct), (desde, hasta) => intentos.ContarAsync(comando.Origen, desde, hasta, ct))
            || (resumen is not null
                && await EsperaPorIntentos.VigenteAsync(
                    ahora, () => intentos.UltimoDeCodigoAsync(resumen, ct), (desde, hasta) => intentos.ContarDeCodigoAsync(resumen, desde, hasta, ct))))
        {
            return Resultado.Correcto(ResultadoDeActivacion.Rechazada);
        }

        var activacion = await IntentarAsync(comando, clave, resumen, ahora, ct);
        if (activacion is not null)
        {
            return Resultado.Correcto(new ResultadoDeActivacion(activacion));
        }

        await intentos.AgregarAsync(IntentoDeActivacion.Crear(identificadores.Nuevo(), comando.Origen, resumen, ahora), ct);
        return Resultado.Correcto(ResultadoDeActivacion.Rechazada);
    }

    private async Task<ActivacionDto?> IntentarAsync(
        ComandoDeActivacion comando, ClavePublica clave, byte[]? resumen, DateTimeOffset ahora, CancellationToken ct)
    {
        if (resumen is null)
        {
            return null;
        }

        var codigo = await codigos.BuscarPorResumenParaModificarAsync(resumen, ct);
        if (codigo is null || !codigo.Vigente(ahora))
        {
            return null;
        }

        var pc = await dispositivos.BuscarPorIdParaModificarAsync(codigo.PcId, ct);
        if (pc is not { Estado: EstadoDePc.Pendiente })
        {
            return null;
        }

        var sucursal = await sucursales.ConsultarAsync(pc.EmpresaId, pc.SucursalId, ct);
        if (sucursal is not { AceptaOperaciones: true })
        {
            return null;
        }

        var origen = new OrigenDelCambio(null, pc.Id);
        var activada = pc.Activar(clave, comando.Descripcion, ahora, origen);
        if (!activada.EsCorrecto)
        {
            return null;
        }

        codigo.Usar(ahora, origen);
        try
        {
            await dispositivos.GuardarAsync(ct);
            await codigos.GuardarAsync(ct);
        }
        catch (ConflictoDeVersionException)
        {
            return null;
        }

        // IT-609: la clave pública llega al central (syn.pc.actualizada, en la misma transacción que la activación).
        await PcsEnElCentral.PublicarAsync(eventos, pc, ahora, ct);
        return new ActivacionDto(pc.Id, new SucursalActivadaDto(sucursal.Id, sucursal.Codigo, sucursal.Nombre), pc.Tipo);
    }
}

/// <summary>
/// Emite un desafío de la prueba de posesión: 32 bytes aleatorios en base64url, de un solo uso, 60 segundos (SPEC-SYN-001 §5).
/// PC desconocida, suspendida, revocada o aún sin activar: no se emite. El motivo viaja solo si la PC está registrada.
/// Cada origen tiene el límite de la activación (DEC-212, N-06): cuenta como intento fallido el desafío que no se contestó con una
/// firma válida; con cinco en 15 minutos no se emite otro durante 15 minutos. Una PC que firma lo que pide nunca llega al límite.
/// </summary>
public sealed class EmitirDesafio(
    IConexionOperacion operacion,
    IRepositorioDispositivos dispositivos,
    IRepositorioDesafios desafios,
    ICandadoPorClave candado,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<ResultadoDeDesafio>> EjecutarAsync(Guid dispositivoId, string origen, CancellationToken cancelacion) =>
        candado.EnExclusivaAsync(
            AmbitosDeCandado.DesafioPorOrigen,
            origen,
            exclusivo => operacion.EjecutarAsync(ct => EmitirAsync(dispositivoId, origen, ct), exclusivo),
            Resultado.Correcto(ResultadoDeDesafio.PorLimite),
            cancelacion);

    private async Task<Resultado<ResultadoDeDesafio>> EmitirAsync(Guid dispositivoId, string origen, CancellationToken ct)
    {
        var pc = await dispositivos.BuscarPorIdAsync(dispositivoId, ct);
        if (pc is null)
        {
            return Resultado.Correcto(new ResultadoDeDesafio(null, null));
        }

        if (pc.Estado != EstadoDePc.Activa)
        {
            var motivo = MotivoDe(pc.Estado);

            // IT-695: el rechazo de una PC suspendida o revocada se suma a su hora en la misma transacción; no cuenta como intento (SPEC-SYN-001 §7).
            if (pc.Estado is EstadoDePc.Suspendida or EstadoDePc.Revocada)
            {
                await RechazosDePc.SumarAsync(operacion, identificadores.Nuevo(), pc.EmpresaId, pc.SucursalId, pc.Id, motivo, reloj.Ahora, ct);
            }

            return Resultado.Correcto(new ResultadoDeDesafio(null, motivo));
        }

        // Una PC con huella no prueba posesión con la clave del navegador Q-008: el estado se revisa antes; (segunda revisión Opus de IT-841): no se le emite desafío.
        if (pc.UsaHuella)
        {
            return Resultado.Correcto(new ResultadoDeDesafio(null, MotivosDeDispositivo.NoReconocida));
        }

        var ahora = reloj.Ahora;
        if (await EsperaPorIntentos.VigenteAsync(
                ahora, () => desafios.UltimoSinContestarAsync(origen, ct), (desde, hasta) => desafios.ContarSinContestarAsync(origen, desde, hasta, ct)))
        {
            return Resultado.Correcto(ResultadoDeDesafio.PorLimite);
        }

        var texto = Desafio.GenerarTexto();
        var desafio = Desafio.Crear(identificadores.Nuevo(), pc.Id, texto, origen, ahora);
        await desafios.AgregarAsync(desafio, ReglasDeActivacion.DesafiosVivosPorPc, ct);
        return Resultado.Correcto(new ResultadoDeDesafio(new DesafioDto(texto, desafio.VenceEn), null));
    }

    internal static string MotivoDe(EstadoDePc estado) => estado switch
    {
        EstadoDePc.Suspendida => MotivosDeDispositivo.Suspendida,
        EstadoDePc.Revocada => MotivosDeDispositivo.Revocada,
        _ => MotivosDeDispositivo.NoReconocida,
    };
}

/// <summary>
/// Prueba de posesión (ADR-016, punto 2): la PC activa firmó un desafío vigente y de un solo uso con la clave privada que corresponde
/// a la clave pública registrada. El desafío se consume antes de mirar la firma, así que un desafío no admite dos intentos.
/// Corre dentro de la transacción de quien abre o renueva la sesión.
/// </summary>
public sealed class VerificadorDePosesion(IRepositorioDispositivos dispositivos, IRepositorioDesafios desafios, IReloj reloj) : IVerificadorDePosesion
{
    public async Task<ResultadoDePosesion> VerificarAsync(PruebaDePosesion prueba, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(prueba);
        if (!Guid.TryParse(prueba.Id, out var id) || await dispositivos.BuscarPorIdAsync(id, cancelacion) is not { } pc)
        {
            return ResultadoDePosesion.Rechazado(null, MotivosDeRechazoDePosesion.Desconocido);
        }

        if (pc.Estado != EstadoDePc.Activa)
        {
            // La PC existe y no está activa: el rechazo queda atribuido a ella y a su sucursal en el historial (IT-690, D1).
            return ResultadoDePosesion.Rechazado(EmitirDesafio.MotivoDe(pc.Estado), MotivosDeRechazoDePosesion.NoActivo, new PcConocida(pc.Id, pc.SucursalId));
        }

        // Q-008: el estado se revisa antes. Una PC con huella solo entra por su certificado (ADR-018, decisión 5; CA-314-05): la clave pública que conserva (P3) se ignora,
        // aunque la firma sea válida. Así una PC revocada que se autoriza de nuevo no revive la llave del navegador.
        if (pc.UsaHuella)
        {
            return ResultadoDePosesion.Rechazado(MotivosDeDispositivo.NoReconocida, MotivosDeRechazoDePosesion.PosesionNoValida);
        }

        var clave = ClavePublica.Leer(pc.ClavePublica);
        if (clave is null
            || !Desafio.TieneForma(prueba.Desafio)
            || !await desafios.ConsumirAsync(pc.Id, Desafio.Resumir(prueba.Desafio!), reloj.Ahora, cancelacion)
            || !clave.VerificarFirma(prueba.Desafio!, prueba.Firma))
        {
            return ResultadoDePosesion.Rechazado(MotivosDeDispositivo.NoReconocida, MotivosDeRechazoDePosesion.PosesionNoValida);
        }

        // Contestado con una firma válida: deja de contar para el límite del origen que lo pidió (DEC-212, N-06).
        await desafios.DarPorContestadoAsync(pc.Id, Desafio.Resumir(prueba.Desafio!), cancelacion);
        return ResultadoDePosesion.Correcto(new DispositivoVerificado(pc.Id, pc.SucursalId, EstadoDeDispositivo.Activo));
    }
}

/// <summary>Identifica la PC de una petición por el valor de <c>X-Dispositivo</c>: su identificador, que no es secreto (ADR-016).</summary>
public sealed class IdentificarDispositivo(IRepositorioDispositivos dispositivos)
{
    public async Task<DispositivoVerificado?> EjecutarAsync(string? valor, CancellationToken cancelacion)
    {
        if (!Guid.TryParse(valor, out var id) || await dispositivos.BuscarPorIdAsync(id, cancelacion) is not { } pc)
        {
            return null;
        }

        var estado = pc.Estado switch
        {
            EstadoDePc.Activa => EstadoDeDispositivo.Activo,
            EstadoDePc.Suspendida => EstadoDeDispositivo.Suspendido,
            EstadoDePc.Revocada => EstadoDeDispositivo.Revocado,
            _ => EstadoDeDispositivo.Pendiente,
        };

        // Q-008: el estado se mira antes. Una PC activa con huella no se identifica por su id (ADR-018, decisión 5; CA-314-05): no autorizada, y el canal responde no-reconocida.
        if (pc.UsaHuella && estado == EstadoDeDispositivo.Activo)
        {
            estado = EstadoDeDispositivo.Pendiente;
        }

        return new DispositivoVerificado(pc.Id, pc.SucursalId, estado);
    }
}

/// <summary>Registra la última actividad de una PC a lo más cada cinco minutos (DEC-094).</summary>
public sealed class ActividadDeDispositivos(IRepositorioDispositivos dispositivos, IReloj reloj) : IActividadDeDispositivos
{
    public async Task RegistrarAsync(Guid dispositivoId, CancellationToken cancelacion) =>
        _ = await dispositivos.RegistrarActividadAsync(dispositivoId, reloj.Ahora, ReglasDeActivacion.IntervaloDeActividad, cancelacion);
}

/// <summary>Implementa el contrato de SYN para otros módulos.</summary>
public sealed class ConsultaDeDispositivos(IRepositorioDispositivos dispositivos) : IDispositivos, IAdmisionDeModulosPorDispositivo, IDispositivoDeLaSucursal
{
    public async Task<bool> EsActivoDeLaSucursalAsync(Guid empresaId, Guid sucursalId, Guid dispositivoId, CancellationToken cancelacion) =>
        await dispositivos.BuscarPorIdAsync(dispositivoId, cancelacion) is { } pc
        && pc.EmpresaId == empresaId && pc.SucursalId == sucursalId && pc.Estado == EstadoDePc.Activa;

    public async Task<DispositivoConsultado?> ConsultarAsync(Guid empresaId, Guid dispositivoId, CancellationToken cancelacion) =>
        await dispositivos.BuscarPorIdAsync(dispositivoId, cancelacion) is { } pc && pc.EmpresaId == empresaId
            ? new DispositivoConsultado(pc.Id, pc.EmpresaId, pc.SucursalId, pc.Nombre, pc.Tipo, Dispositivo.NombreDeEstado(pc.Estado))
            : null;

    public Task<bool> AdmiteAsync(Guid dispositivoId, string modulo, CancellationToken cancelacion) => AdmiteModuloAsync(dispositivoId, modulo, cancelacion);

    public async Task<IReadOnlyList<string>?> ModulosAdmitidosAsync(Guid dispositivoId, CancellationToken cancelacion) =>
        await dispositivos.BuscarPorIdAsync(dispositivoId, cancelacion) is { } pc ? await dispositivos.ModulosDelTipoAsync(pc.Tipo, cancelacion) : null;

    public async Task<bool> AdmiteModuloAsync(Guid dispositivoId, string modulo, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modulo);
        if (await dispositivos.BuscarPorIdAsync(dispositivoId, cancelacion) is not { } pc)
        {
            return false;
        }

        var modulos = await dispositivos.ModulosDelTipoAsync(pc.Tipo, cancelacion);
        return modulos.Contains(TipoDeDispositivo.TodosLosModulos) || modulos.Contains(modulo);
    }
}

/// <summary>
/// Estado de la conexión (SPEC-SYN-001 §5). Hasta que exista el central, <c>central</c> vale <c>no-configurado</c>. Para
/// <c>internet</c> no se prueba ninguna dirección externa: un servidor local no debe contactar a terceros por su cuenta, así que vale
/// <c>desconocido</c> (la ficha de IT-018 lo permite).
/// </summary>
public static class ConsultarEstadoDeConexion
{
    public const string Desconocido = "desconocido";
    public const string CentralNoConfigurado = "no-configurado";

    public static EstadoDeConexionDto Ejecutar() => new(Desconocido, CentralNoConfigurado);
}

/// <summary>
/// Comando del servidor <c>codigo-primera-pc --nombre &lt;n&gt; --tipo &lt;t&gt;</c> (SPEC-SYN-001 §6.1.5, ADR-016 punto 9): registra la PC en la
/// sucursal y genera su código, sin sesión ni red. Si la sucursal ya tiene una PC activa pide confirmación (<c>--confirmar</c>): sirve
/// también para recuperarse cuando se perdieron todas. Si la base tiene más de una sucursal activa, hay que decir cuál (<c>--sucursal</c>).
/// </summary>
public sealed class GenerarCodigoDeLaPrimeraPc(
    IConexionOperacion operacion,
    ISucursales sucursales,
    IRepositorioDispositivos dispositivos,
    IRepositorioCodigos codigos,
    IReloj reloj,
    IGeneradorIdentificador identificadores)
{
    public Task<Resultado<ResultadoDePrimeraPc>> EjecutarAsync(
        string? nombre, string? tipo, string? sucursalCodigo, bool confirmar, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var activas = (await sucursales.ListarTodasAsync(ct)).Where(s => s.AceptaOperaciones).ToList();
                if (!string.IsNullOrWhiteSpace(sucursalCodigo))
                {
                    activas = [.. activas.Where(s => string.Equals(s.Codigo, sucursalCodigo.Trim(), StringComparison.OrdinalIgnoreCase))];
                }

                if (activas.Count == 0)
                {
                    return Resultado.Correcto(ResultadoDePrimeraPc.Rechazada(RechazoDePrimeraPc.SinSucursal));
                }

                if (activas.Count > 1)
                {
                    return Resultado.Correcto(ResultadoDePrimeraPc.Rechazada(RechazoDePrimeraPc.SucursalAmbigua, [.. activas.Select(s => s.Codigo)]));
                }

                var sucursal = activas[0];
                // H6 (DEC-137): el mismo nombre de una PC pendiente, de esta sucursal y del mismo tipo, emite un código nuevo e invalida el anterior.
                if (!string.IsNullOrWhiteSpace(nombre)
                    && await dispositivos.BuscarNoRevocadaPorNombreParaModificarAsync(sucursal.Id, nombre.Trim(), ct) is { } existente)
                {
                    if (existente.Estado != EstadoDePc.Pendiente)
                    {
                        return Resultado.Fallo<ResultadoDePrimeraPc>(ErroresSincronizacion.PcYaActivada(existente.Nombre, Dispositivo.NombreDeEstado(existente.Estado)));
                    }

                    // El tipo se compara como se guarda (sin espacios en los extremos) y sin distinguir mayúsculas, igual que el nombre.
                    if (!string.Equals(existente.Tipo.Trim(), tipo?.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        return Resultado.Fallo<ResultadoDePrimeraPc>(ErroresSincronizacion.NombreRepetido());
                    }

                    var nuevo = await GeneradorDeCodigos.GenerarAsync(existente, codigos, reloj.Ahora, identificadores, OrigenDelCambio.Servidor, ct);
                    return nuevo.EsCorrecto
                        ? Resultado.Correcto(ResultadoDePrimeraPc.Registrada(
                            new PrimeraPcDto(existente.Id, existente.Nombre, existente.Tipo, sucursal.Codigo, nuevo.Valor.Codigo, nuevo.Valor.VenceEn)))
                        : Resultado.Fallo<ResultadoDePrimeraPc>(nuevo.Error!);
                }

                var registrada = Dispositivo.Registrar(identificadores.Nuevo(), sucursal.EmpresaId, sucursal.Id, nombre, tipo, reloj.Ahora, OrigenDelCambio.Servidor);
                if (!registrada.EsCorrecto)
                {
                    return Resultado.Fallo<ResultadoDePrimeraPc>(registrada.Error!);
                }

                var pc = registrada.Valor;
                if (!await dispositivos.ExisteTipoAsync(pc.Tipo, ct))
                {
                    return Resultado.Fallo<ResultadoDePrimeraPc>(ErroresSincronizacion.TipoNoValido());
                }

                if (await dispositivos.ExisteNombreAsync(pc.SucursalId, pc.Nombre, ct))
                {
                    return Resultado.Fallo<ResultadoDePrimeraPc>(ErroresSincronizacion.NombreRepetido());
                }

                if (!confirmar && await dispositivos.HayActivaAsync(pc.SucursalId, ct))
                {
                    return Resultado.Correcto(ResultadoDePrimeraPc.Rechazada(RechazoDePrimeraPc.NecesitaConfirmacion));
                }

                try
                {
                    await dispositivos.AgregarAsync(pc, ct);
                }
                catch (ConflictoDeUnicidadException)
                {
                    return Resultado.Fallo<ResultadoDePrimeraPc>(ErroresSincronizacion.NombreRepetido());
                }

                var codigo = await GeneradorDeCodigos.GenerarAsync(pc, codigos, reloj.Ahora, identificadores, OrigenDelCambio.Servidor, ct);
                return codigo.EsCorrecto
                    ? Resultado.Correcto(ResultadoDePrimeraPc.Registrada(
                        new PrimeraPcDto(pc.Id, pc.Nombre, pc.Tipo, sucursal.Codigo, codigo.Valor.Codigo, codigo.Valor.VenceEn)))
                    : Resultado.Fallo<ResultadoDePrimeraPc>(codigo.Error!);
            },
            cancelacion);
}
