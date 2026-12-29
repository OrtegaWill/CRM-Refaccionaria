using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Lo que el equipo envía al autorizarse (SPEC-SYN-001 §5, enmienda de DEC-314): el código, su descripción y dónde vive su llave. La huella
/// no es un campo del cuerpo: <see cref="Huella"/> sale solo de la conexión TLS y es nula si la conexión no trajo certificado.
/// </summary>
public sealed record ComandoDeActivacionDeEquipo(HuellaDeConexion? Huella, string? Codigo, string? Nombre, string? Sistema, string? Proteccion, string Origen);

/// <summary>
/// Autoriza un equipo por la huella de su certificado (ADR-018, decisión 2; DEC-314). Las mismas reglas de código que
/// <see cref="ActivarDispositivo"/>: 8 dígitos, un uso, 15 minutos, cinco fallos por origen y por código en 15 minutos (DEC-094, DEC-212).
/// Cuenta como intento fallido, con el mismo 422 <c>syn.activacion.no_valida</c>: sin certificado, código vencido, usado o equivocado,
/// demasiados intentos, protección distinta de <c>tpm</c> o <c>software</c>, y una huella ya vigente en otro equipo. Admite PCs
/// pendientes, activas y revocadas («autorizar de nuevo», IT-845: conserva id, nombre, tipo, caja y la clave pública del método anterior; la huella anterior
/// queda en la bitácora). La PC, el código usado, la bitácora y el evento se guardan en la
/// misma transacción.
/// </summary>
public sealed class ActivarEquipo(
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
    private const string PrefijoDeHuella = "huella:";

    public Task<Resultado<ResultadoDeActivacion>> EjecutarAsync(ComandoDeActivacionDeEquipo comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var resumen = CodigoActivacion.TieneForma(comando.Codigo) ? CodigoActivacion.Resumir(comando.Codigo!) : null;
        var rechazada = Resultado.Correcto(ResultadoDeActivacion.Rechazada);

        async Task<Resultado<ResultadoDeActivacion>> OperarAsync(CancellationToken ct)
        {
            try
            {
                return await operacion.EjecutarAsync(t => ActivarAsync(comando, resumen, t), ct);
            }
            catch (ConflictoDeUnicidadException)
            {
                // La base rechazó la huella por el índice único (dos autorizaciones a la vez que el candado de la huella no serializó): la
                // transacción se revirtió completa y el código sigue sin usar. El mismo 422; este caso residual no suma un intento.
                return rechazada;
            }
        }

        // El orden de los candados es siempre origen, código y huella, así que no se cruzan. El de la huella evita que dos códigos distintos
        // con el mismo certificado se crucen; el índice único es la última defensa.
        Task<Resultado<ResultadoDeActivacion>> ConHuellaAsync(CancellationToken ct) =>
            comando.Huella is null
                ? OperarAsync(ct)
                : candado.EnExclusivaAsync(AmbitosDeCandado.ActivacionPorCodigo, PrefijoDeHuella + Convert.ToHexString(comando.Huella.Bytes), OperarAsync, rechazada, ct);

        return candado.EnExclusivaAsync(
            AmbitosDeCandado.ActivacionPorOrigen,
            comando.Origen,
            async exclusivo =>
            {
                await intentos.PurgarAsync(reloj.Ahora - ReglasDeActivacion.ConservacionDeIntentos, exclusivo);
                return resumen is null
                    ? await ConHuellaAsync(exclusivo)
                    : await candado.EnExclusivaAsync(AmbitosDeCandado.ActivacionPorCodigo, Convert.ToHexString(resumen), ConHuellaAsync, rechazada, exclusivo);
            },
            rechazada,
            cancelacion);
    }

    private async Task<Resultado<ResultadoDeActivacion>> ActivarAsync(ComandoDeActivacionDeEquipo comando, byte[]? resumen, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        if (await HayEsperaAsync(comando.Origen, resumen, ahora, ct))
        {
            return Resultado.Correcto(ResultadoDeActivacion.Rechazada);
        }

        var activacion = await IntentarAsync(comando, resumen, ahora, ct);
        if (activacion is not null)
        {
            return Resultado.Correcto(new ResultadoDeActivacion(activacion));
        }

        await intentos.AgregarAsync(IntentoDeActivacion.Crear(identificadores.Nuevo(), comando.Origen, resumen, ahora), ct);
        return Resultado.Correcto(ResultadoDeActivacion.Rechazada);
    }

    private async Task<bool> HayEsperaAsync(string origen, byte[]? resumen, DateTimeOffset ahora, CancellationToken ct) =>
        await EsperaPorIntentos.VigenteAsync(ahora, () => intentos.UltimoAsync(origen, ct), (desde, hasta) => intentos.ContarAsync(origen, desde, hasta, ct))
        || (resumen is not null
            && await EsperaPorIntentos.VigenteAsync(
                ahora, () => intentos.UltimoDeCodigoAsync(resumen, ct), (desde, hasta) => intentos.ContarDeCodigoAsync(resumen, desde, hasta, ct)));

    private async Task<ActivacionDto?> IntentarAsync(ComandoDeActivacionDeEquipo comando, byte[]? resumen, DateTimeOffset ahora, CancellationToken ct)
    {
        // Sin certificado, sin código con forma o con una protección que no sea tpm, software o enclave: el mismo rechazo, y el código no se toca.
        if (resumen is null || comando.Huella is null || ProteccionDe(comando.Proteccion) is not { } proteccion
            || HuellaDeEquipo.Crear(comando.Huella.Bytes) is not { } huella)
        {
            return null;
        }

        var codigo = await codigos.BuscarPorResumenParaModificarAsync(resumen, ct);
        if (codigo is null || !codigo.Vigente(ahora))
        {
            return null;
        }

        var pc = await dispositivos.BuscarPorIdParaModificarAsync(codigo.PcId, ct);
        // IT-845 («autorizar de nuevo», ADR-018 decisión 2): una PC pendiente, activa o revocada. La suspendida no (primero se reactiva o se revoca);
        // la que cambió de estado después de generar el código también cae aquí, con el mismo rechazo.
        if (pc is not { Estado: EstadoDePc.Pendiente or EstadoDePc.Activa or EstadoDePc.Revocada })
        {
            return null;
        }

        // IT-1119: el código de un teléfono o tableta se canjea por la ruta de móvil (protección «archivo»). Aquí, el mismo rechazo uniforme, sin gastar el código.
        if (pc.Tipo is "movil" or "tableta")
        {
            return null;
        }

        // Huella ya vigente en otro equipo no revocado (la revocada no estorba: el índice solo mira las vigentes).
        if (await dispositivos.BuscarPorHuellaAsync(huella, ct) is { Estado: not EstadoDePc.Revocada } vigente && vigente.Id != pc.Id)
        {
            return null;
        }

        // Una revocada vuelve a ocupar su nombre: si otra PC no revocada lo tomó mientras tanto, la PC no cambia y el código sigue sin usar. El índice
        // único de nombre vigente es la última defensa (ConflictoDeUnicidadException, arriba).
        if (pc.Estado == EstadoDePc.Revocada
            && await dispositivos.BuscarNoRevocadaPorNombreParaModificarAsync(pc.SucursalId, pc.Nombre, ct) is { } conElNombre && conElNombre.Id != pc.Id)
        {
            return null;
        }

        var sucursal = await sucursales.ConsultarAsync(pc.EmpresaId, pc.SucursalId, ct);
        if (sucursal is not { AceptaOperaciones: true })
        {
            return null;
        }

        var origen = new OrigenDelCambio(null, pc.Id);
        var autorizada = pc.AutorizarConHuella(huella, proteccion, new DescripcionDePc(comando.Nombre, null, comando.Sistema), ahora, origen);
        if (!autorizada.EsCorrecto)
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

        // El evento es el mismo que publica la activación del método anterior; la huella viaja en él, opcional y en la versión 1 (IT-857).
        await PcsEnElCentral.PublicarAsync(eventos, pc, ahora, ct);
        return new ActivacionDto(pc.Id, new SucursalActivadaDto(sucursal.Id, sucursal.Codigo, sucursal.Nombre), pc.Tipo);
    }

    /// <summary>Solo <c>tpm</c>, <c>software</c> y <c>enclave</c> (Mac, IT-861): <c>archivo</c> es de teléfonos (fase 2) y cualquier otro texto no vale, tampoco <c>llavero</c> (DEC-276).</summary>
    private static ProteccionDeLlave? ProteccionDe(string? texto) => texto switch
    {
        "tpm" => ProteccionDeLlave.Tpm,
        "software" => ProteccionDeLlave.Software,
        "enclave" => ProteccionDeLlave.Enclave,
        _ => null,
    };
}

/// <summary>Lo que se sabe de un equipo por su certificado: <c>autorizado</c> y sus datos, o <c>autorizado: false</c> y el motivo (SPEC-SYN-001 §5). Nunca la huella.</summary>
public sealed record EquipoConsultado(bool Autorizado, Guid? DispositivoId, string? Nombre, string? Tipo, SucursalActivadaDto? Sucursal, string? Motivo);

/// <summary>
/// <c>GET /syn/equipo</c>: ¿este certificado es de un equipo activo? Consulta la base en cada llamada por el puerto de CORE, sin caché.
/// Sin certificado: <c>sin-certificado</c>; si no, <c>no-reconocida</c>, <c>suspendida</c> o <c>revocada</c>.
/// </summary>
public sealed class ConsultarEquipo(IVerificadorDeEquipoPorCertificado verificador, IRepositorioDispositivos dispositivos, ISucursales sucursales)
{
    public const string SinCertificado = "sin-certificado";

    public async Task<EquipoConsultado> EjecutarAsync(HuellaDeConexion? huella, CancellationToken cancelacion)
    {
        if (huella is null)
        {
            return Rechazado(SinCertificado);
        }

        var resultado = await verificador.VerificarAsync(huella, cancelacion);
        if (resultado.Dispositivo is not { } verificado)
        {
            return Rechazado(resultado.Motivo ?? MotivosDeDispositivo.NoReconocida);
        }

        if (await dispositivos.BuscarPorIdAsync(verificado.DispositivoId, cancelacion) is not { Estado: EstadoDePc.Activa } pc
            || await sucursales.ConsultarAsync(pc.EmpresaId, pc.SucursalId, cancelacion) is not { } sucursal)
        {
            return Rechazado(MotivosDeDispositivo.NoReconocida);
        }

        return new EquipoConsultado(true, pc.Id, pc.Nombre, pc.Tipo, new SucursalActivadaDto(sucursal.Id, sucursal.Codigo, sucursal.Nombre), null);
    }

    private static EquipoConsultado Rechazado(string motivo) => new(false, null, null, null, null, motivo);
}
