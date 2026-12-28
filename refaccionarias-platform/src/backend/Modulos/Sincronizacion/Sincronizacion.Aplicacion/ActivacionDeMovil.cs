using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Lo que envía el teléfono o la tableta al autorizarse (SPEC-SYN-001 §5, fase 2): el código y su plataforma, <c>ios</c> o <c>android</c>.</summary>
public sealed record ComandoDeActivacionDeMovil(string? Codigo, string? Plataforma, string Origen);

/// <summary>Un archivo que se entrega una sola vez. Lleva la llave privada del equipo: no se guarda ni se registra.</summary>
public sealed class ArchivoDeEntrega(byte[] bytes, string tipoDeContenido, string nombre)
{
    public byte[] Bytes => bytes;

    public string TipoDeContenido => tipoDeContenido;

    public string Nombre => nombre;
}

/// <summary>Un móvil recién autorizado: su contraseña y la ficha de su única descarga. Es clase y no <c>record</c> para que su texto no lleve la contraseña.</summary>
public sealed class MovilActivado(Guid dispositivoId, string contrasena, string ficha)
{
    public Guid DispositivoId => dispositivoId;

    public string Contrasena => contrasena;

    public string Ficha => ficha;
}

/// <summary>Lo que responde la activación: el móvil, o nulo si se rechazó sin decir por qué.</summary>
public sealed record ResultadoDeActivacionDeMovil(MovilActivado? Movil)
{
    public static readonly ResultadoDeActivacionDeMovil Rechazada = new((MovilActivado?)null);
}

/// <summary>Guarda un archivo solo en memoria, durante <see cref="Vigencia"/> y para una sola descarga (ADR-018; SPEC-SYN-001 §9).</summary>
public interface IEntregaUnica
{
    static readonly TimeSpan Vigencia = TimeSpan.FromMinutes(5);

    /// <summary>Guarda el archivo y devuelve la ficha al azar con la que se descarga.</summary>
    string Depositar(ArchivoDeEntrega archivo);

    /// <summary>Entrega el archivo y lo olvida. Nulo si la ficha no existe, ya se usó o venció: los tres casos son iguales.</summary>
    ArchivoDeEntrega? Retirar(string ficha);
}

/// <summary>
/// Autoriza un teléfono o una tableta (ADR-018; DEC-314, fase 2). Mismas reglas de código que <see cref="ActivarEquipo"/>: 8 dígitos, un uso,
/// 15 minutos, cinco fallos por origen y por código en 15 minutos, y un solo 422 para todo rechazo. El servidor crea la llave y el certificado,
/// porque un teléfono no puede crearlos desde la página; guarda solo la huella y deja el archivo en <see cref="IEntregaUnica"/> después de
/// confirmar la transacción. El equipo se identifica después como cualquier otro: por la huella de su conexión TLS.
/// </summary>
public sealed class ActivarMovil(
    IConexionOperacion operacion,
    IRepositorioDispositivos dispositivos,
    IRepositorioCodigos codigos,
    IRepositorioIntentosDeActivacion intentos,
    ICandadoPorClave candado,
    ISucursales sucursales,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IEventos eventos,
    IEntregaUnica entrega)
{
    private sealed record Emitido(Guid DispositivoId, CertificadoDeMovil Certificado);

    /// <summary>El móvil autorizado dentro de la transacción; nulo si se rechazó.</summary>
    private sealed record Intento(Emitido? Emitido);

    private static readonly Intento Rechazo = new((Emitido?)null);

    public async Task<Resultado<ResultadoDeActivacionDeMovil>> EjecutarAsync(ComandoDeActivacionDeMovil comando, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var resumen = CodigoActivacion.TieneForma(comando.Codigo) ? CodigoActivacion.Resumir(comando.Codigo!) : null;
        var rechazada = Resultado.Correcto(Rechazo);

        async Task<Resultado<Intento>> OperarAsync(CancellationToken ct)
        {
            try
            {
                return await operacion.EjecutarAsync(t => ActivarAsync(comando, resumen, t), ct);
            }
            catch (ConflictoDeUnicidadException)
            {
                // El nombre de una revocada lo tomó otra PC a la vez: la transacción se revirtió completa y el código sigue sin usar.
                return rechazada;
            }
        }

        // El orden de los candados es el de las otras activaciones: origen y luego código.
        var resultado = await candado.EnExclusivaAsync(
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
        if (!resultado.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeActivacionDeMovil>(resultado.Error!);
        }

        if (resultado.Valor.Emitido is not { } emitido)
        {
            return Resultado.Correcto(ResultadoDeActivacionDeMovil.Rechazada);
        }

        // Solo con la transacción confirmada: si algo se revirtió, no queda ningún archivo por descargar.
        var ficha = entrega.Depositar(emitido.Certificado.Archivo);
        return Resultado.Correcto(new ResultadoDeActivacionDeMovil(new MovilActivado(emitido.DispositivoId, emitido.Certificado.Contrasena, ficha)));
    }

    private async Task<Resultado<Intento>> ActivarAsync(ComandoDeActivacionDeMovil comando, byte[]? resumen, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        if (await HayEsperaAsync(comando.Origen, resumen, ahora, ct))
        {
            return Resultado.Correcto(Rechazo);
        }

        if (await IntentarAsync(comando, resumen, ahora, ct) is { } emitido)
        {
            return Resultado.Correcto(new Intento(emitido));
        }

        await intentos.AgregarAsync(IntentoDeActivacion.Crear(identificadores.Nuevo(), comando.Origen, resumen, ahora), ct);
        return Resultado.Correcto(Rechazo);
    }

    private async Task<bool> HayEsperaAsync(string origen, byte[]? resumen, DateTimeOffset ahora, CancellationToken ct) =>
        await EsperaPorIntentos.VigenteAsync(ahora, () => intentos.UltimoAsync(origen, ct), (desde, hasta) => intentos.ContarAsync(origen, desde, hasta, ct))
        || (resumen is not null
            && await EsperaPorIntentos.VigenteAsync(
                ahora, () => intentos.UltimoDeCodigoAsync(resumen, ct), (desde, hasta) => intentos.ContarDeCodigoAsync(resumen, desde, hasta, ct)));

    private async Task<Emitido?> IntentarAsync(ComandoDeActivacionDeMovil comando, byte[]? resumen, DateTimeOffset ahora, CancellationToken ct)
    {
        if (resumen is null || comando.Plataforma is not (CertificadoDeMovil.Ios or CertificadoDeMovil.Android))
        {
            return null;
        }

        var codigo = await codigos.BuscarPorResumenParaModificarAsync(resumen, ct);
        if (codigo is null || !codigo.Vigente(ahora))
        {
            return null;
        }

        // Una suspendida primero se reactiva o se revoca. El código de una PC no sirve aquí: su llave nace en ella y no sale (DEC-276).
        var equipo = await dispositivos.BuscarPorIdParaModificarAsync(codigo.PcId, ct);
        if (equipo is not { Estado: EstadoDePc.Pendiente or EstadoDePc.Activa or EstadoDePc.Revocada, Tipo: "movil" or "tableta" })
        {
            return null;
        }

        // Una revocada vuelve a ocupar su nombre: si otra no revocada lo tomó mientras tanto, no cambia nada y el código sigue sin usar.
        if (equipo.Estado == EstadoDePc.Revocada
            && await dispositivos.BuscarNoRevocadaPorNombreParaModificarAsync(equipo.SucursalId, equipo.Nombre, ct) is { } conElNombre && conElNombre.Id != equipo.Id)
        {
            return null;
        }

        if (await sucursales.ConsultarAsync(equipo.EmpresaId, equipo.SucursalId, ct) is not { AceptaOperaciones: true })
        {
            return null;
        }

        // La llave RSA se genera hasta aquí, con el código ya aceptado: un código malo no cuesta procesador.
        var certificado = CertificadoDeMovil.Emitir(comando.Plataforma, equipo.Id);
        var origen = new OrigenDelCambio(null, equipo.Id);
        var sistema = comando.Plataforma == CertificadoDeMovil.Ios ? "iOS" : "Android";
        if (!equipo.AutorizarConHuella(certificado.Huella, ProteccionDeLlave.Archivo, new DescripcionDePc(null, null, sistema), ahora, origen).EsCorrecto)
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

        await PcsEnElCentral.PublicarAsync(eventos, equipo, ahora, ct);
        return new Emitido(equipo.Id, certificado);
    }
}

/// <summary>
/// La llave RSA 2048 y el certificado de un móvil, empacados en un <c>.p12</c> con 3DES (el único que iOS acepta) y, para iOS, dentro de un
/// perfil. Todo en memoria; la llave privada solo existe dentro del archivo cifrado con la contraseña.
/// </summary>
internal sealed class CertificadoDeMovil
{
    public const string Ios = "ios";
    public const string Android = "android";

    private const int LongitudDeContrasena = 16;

    /// <summary>Sin los caracteres que se confunden al copiarlos a mano (0 O 1 l I o).</summary>
    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    /// <summary>El certificado del equipo no vence (ADR-018; SPEC-SYN-001 §7).</summary>
    private static readonly DateTimeOffset NoVence = new(9999, 12, 30, 0, 0, 0, TimeSpan.Zero);

    private CertificadoDeMovil(HuellaDeEquipo huella, string contrasena, ArchivoDeEntrega archivo)
    {
        Huella = huella;
        Contrasena = contrasena;
        Archivo = archivo;
    }

    public HuellaDeEquipo Huella { get; }

    public string Contrasena { get; }

    public ArchivoDeEntrega Archivo { get; }

    public static CertificadoDeMovil Emitir(string plataforma, Guid dispositivoId)
    {
        using var llave = RSA.Create(2048);
        var nombre = $"Movil-{plataforma}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(3))}";
        var solicitud = new CertificateRequest($"CN={nombre}, O=Plataforma-Equipos", llave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        solicitud.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        solicitud.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        solicitud.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.2")], false)); // Autenticación de cliente.
        using var certificado = solicitud.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), NoVence);

        var contrasena = RandomNumberGenerator.GetString(Alfabeto, LongitudDeContrasena);
        var p12 = certificado.ExportPkcs12(Pkcs12ExportPbeParameters.Pkcs12TripleDesSha1, contrasena);
        var archivo = plataforma == Ios
            ? new ArchivoDeEntrega(PerfilDeIos(p12, nombre, dispositivoId), "application/x-apple-aspen-config", "equipo.mobileconfig")
            : new ArchivoDeEntrega(p12, "application/x-pkcs12", "equipo.p12");
        return new CertificadoDeMovil(HuellaDeEquipo.Crear(SHA256.HashData(certificado.RawData))!, contrasena, archivo);
    }

    /// <summary>
    /// Perfil de configuración con el <c>.p12</c> dentro y sin su contraseña: el iPhone la pide al instalar. El identificador es el del equipo,
    /// así que «autorizar de nuevo» reemplaza el perfil anterior en lugar de sumar otro.
    /// </summary>
    private static byte[] PerfilDeIos(byte[] p12, string nombre, Guid dispositivoId)
    {
        var identificador = $"plataforma.equipo.{dispositivoId}";
        return Encoding.UTF8.GetBytes(
            $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>PayloadType</key><string>Configuration</string>
              <key>PayloadVersion</key><integer>1</integer>
              <key>PayloadIdentifier</key><string>{identificador}</string>
              <key>PayloadUUID</key><string>{Guid.NewGuid()}</string>
              <key>PayloadDisplayName</key><string>Equipo autorizado</string>
              <key>PayloadDescription</key><string>Certificado que identifica este equipo ante el servidor de la sucursal.</string>
              <key>PayloadContent</key>
              <array>
                <dict>
                  <key>PayloadType</key><string>com.apple.security.pkcs12</string>
                  <key>PayloadVersion</key><integer>1</integer>
                  <key>PayloadIdentifier</key><string>{identificador}.certificado</string>
                  <key>PayloadUUID</key><string>{Guid.NewGuid()}</string>
                  <key>PayloadDisplayName</key><string>{SecurityElement.Escape(nombre)}</string>
                  <key>PayloadCertificateFileName</key><string>equipo.p12</string>
                  <key>PayloadContent</key><data>{Convert.ToBase64String(p12)}</data>
                </dict>
              </array>
            </dict>
            </plist>
            """);
    }
}
