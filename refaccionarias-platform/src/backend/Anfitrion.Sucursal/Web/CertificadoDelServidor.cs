using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Plataforma.Compartido;

namespace Plataforma.Anfitrion.Sucursal.Web;

/// <summary>
/// El certificado con el que Kestrel sirve HTTPS y su vigilancia (ADR-018, decisión 9, que sustituye a DEC-212 N-04; DEC-314, decisión 4;
/// enmienda de SPEC-SYN-001 §8). Kestrel lo pide en cada conexión nueva por <see cref="Actual"/>: cuando el archivo PFX configurado se
/// renueva, la conexión siguiente ya recibe el nuevo, sin reiniciar. Se vigila con un <see cref="FileSystemWatcher"/> y, porque el
/// vigilante pierde eventos, se revisa además la fecha y el tamaño del archivo cada cinco minutos. Un archivo nuevo solo se adopta si abre
/// con la misma contraseña, trae llave privada y vence después del vigente; si no, se conserva el anterior y se avisa en el registro,
/// sin la contraseña. Sin archivo (certificado del almacén de la máquina) no hay recarga.
/// </summary>
public sealed class CertificadoDelServidor : BackgroundService, IVigenciaDelCertificado
{
    /// <summary>Cada cuánto se compara el archivo, por si el vigilante perdió un evento.</summary>
    public static readonly TimeSpan RevisionPorOmision = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan EsperaTrasUnEvento = TimeSpan.FromMilliseconds(300);

    private readonly string? _ruta;
    private readonly string? _contrasena;
    private readonly ILogger<CertificadoDelServidor> _registro;
    private readonly TimeSpan _revision;
    private readonly Lock _candado = new();
    private readonly SemaphoreSlim _aviso = new(0);
    private X509Certificate2 _actual;
    private SslStreamCertificateContext? _contexto;
    private (DateTime Modificado, long Tamano)? _visto;
    private bool _ultimoIntentoFallo;

    /// <param name="inicial">El certificado ya abierto al arrancar.</param>
    /// <param name="ruta">El PFX que se vigila; nulo si el certificado viene del almacén y no hay recarga.</param>
    /// <param name="contrasena">La contraseña con la que se abre cada archivo nuevo; nunca se registra.</param>
    /// <param name="registro">El registro donde se anotan las renovaciones y los rechazos.</param>
    /// <param name="revision">Cada cuánto se compara el archivo; por omisión, <see cref="RevisionPorOmision"/>.</param>
    public CertificadoDelServidor(X509Certificate2 inicial, string? ruta, string? contrasena, ILogger<CertificadoDelServidor> registro, TimeSpan? revision = null)
    {
        ArgumentNullException.ThrowIfNull(inicial);
        ArgumentNullException.ThrowIfNull(registro);
        _actual = inicial;
        _contexto = ruta is null ? null : ContextoDelArchivo(Path.GetFullPath(ruta), contrasena, inicial);
        _ruta = string.IsNullOrWhiteSpace(ruta) ? null : Path.GetFullPath(ruta);
        _contrasena = string.IsNullOrEmpty(contrasena) ? null : contrasena;
        _registro = registro;
        _revision = revision ?? RevisionPorOmision;
        _visto = _ruta is null ? null : Firma(_ruta);
    }

    /// <summary>El certificado en uso. Kestrel lo lee en cada conexión nueva.</summary>
    public X509Certificate2 Actual => Volatile.Read(ref _actual);

    /// <summary>
    /// El certificado en uso con los intermedios que trae el PFX, listo para entregarlo completo en el saludo TLS (IT-1268, CA-34): una PC que solo
    /// tiene la raíz arma la cadena con lo que el servidor le manda. Se crea sin descargas (<c>offline</c>: nunca sale a buscar el intermedio) y se
    /// cambia junto con <see cref="Actual"/>. Nulo si el certificado viene del almacén o el PFX no trae más certificados que la hoja.
    /// </summary>
    public SslStreamCertificateContext? Contexto => Volatile.Read(ref _contexto);

    /// <summary>La fecha de vencimiento del certificado en uso (no la del arranque), en hora universal.</summary>
    public DateTimeOffset? VenceEn => new DateTimeOffset(Actual.NotAfter).ToUniversalTime();

    /// <summary>Abre el archivo y adopta el certificado si cumple; si no, conserva el vigente. Devuelve si lo cambió.</summary>
    public bool Recargar()
    {
        if (_ruta is null)
        {
            return false;
        }

        lock (_candado)
        {
            try
            {
                var firma = Firma(_ruta);
                X509Certificate2 nuevo;
                byte[] contenido;
                using (var lectura = new FileStream(_ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    using var memoria = new MemoryStream();
                    lectura.CopyTo(memoria);
                    contenido = memoria.ToArray();
                    nuevo = X509CertificateLoader.LoadPkcs12(contenido, _contrasena);
                }

                _visto = firma;
                var vigente = Actual;
                if (!nuevo.HasPrivateKey)
                {
                    nuevo.Dispose();
                    return Rechazar("el archivo no trae llave privada");
                }

                if (nuevo.NotAfter <= vigente.NotAfter)
                {
                    nuevo.Dispose();
                    return Rechazar("el certificado nuevo no vence después del vigente");
                }

                var contexto = ContextoDe(nuevo, contenido, _contrasena);
                Interlocked.Exchange(ref _actual, nuevo);
                Volatile.Write(ref _contexto, contexto);
                _ultimoIntentoFallo = false;
                _registro.LogInformation("Certificado del servidor renovado; vence el {Vence:O}.", new DateTimeOffset(nuevo.NotAfter).ToUniversalTime());
                return true;
            }
            catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
            {
                // Solo el tipo de la causa: el mensaje del sistema podría citar rutas o datos del archivo; nunca la contraseña.
                return Rechazar("no se pudo abrir el archivo (" + ex.GetType().Name + "); ¿dañado, contraseña distinta o aún escribiéndose?");
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_ruta is null)
        {
            return;
        }

        using var vigilante = Vigilar();
        using var reloj = new PeriodicTimer(_revision);
        // Cada espera se renueva solo cuando se cumple: dos esperas simultáneas sobre el mismo temporizador o semáforo se perderían avisos.
        var tic = reloj.WaitForNextTickAsync(stoppingToken).AsTask();
        var evento = _aviso.WaitAsync(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var primero = await Task.WhenAny(tic, evento);
                if (primero == evento)
                {
                    await evento;
                    await Task.Delay(EsperaTrasUnEvento, stoppingToken);
                    while (_aviso.Wait(0, stoppingToken))
                    {
                    }

                    evento = _aviso.WaitAsync(stoppingToken);
                    Recargar();
                }
                else
                {
                    var sigue = await tic;
                    tic = reloj.WaitForNextTickAsync(stoppingToken).AsTask();
                    if (sigue && (_ultimoIntentoFallo || Firma(_ruta) != _visto))
                    {
                        Recargar();
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static SslStreamCertificateContext? ContextoDelArchivo(string ruta, string? contrasena, X509Certificate2 hoja)
    {
        try
        {
            return ContextoDe(hoja, File.ReadAllBytes(ruta), contrasena);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>La hoja con los demás certificados del PFX como intermedios; sin ninguno más, nulo (no hay cadena que entregar).</summary>
    private static SslStreamCertificateContext? ContextoDe(X509Certificate2 hoja, byte[] pfx, string? contrasena)
    {
        var todos = X509CertificateLoader.LoadPkcs12Collection(pfx, contrasena);
        var intermedios = new X509Certificate2Collection();
        foreach (var certificado in todos)
        {
            // La raíz no se manda: la PC ya la tiene. El resto (los intermedios) sí.
            if (certificado.Thumbprint != hoja.Thumbprint && !certificado.HasPrivateKey && certificado.Subject != certificado.Issuer)
            {
                intermedios.Add(certificado);
            }
        }

        return intermedios.Count == 0 ? null : SslStreamCertificateContext.Create(hoja, intermedios, offline: true);
    }

    private bool Rechazar(string causa)
    {
        _ultimoIntentoFallo = true;
        _registro.LogWarning("Certificado del servidor: no se adopta el archivo nuevo, sigue el anterior: {Causa}.", causa);
        return false;
    }

    private FileSystemWatcher? Vigilar()
    {
        try
        {
            var carpeta = Path.GetDirectoryName(_ruta!)!;
            var vigilante = new FileSystemWatcher(carpeta, Path.GetFileName(_ruta!))
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
            };
            void Avisar(object? _, EventArgs __) => _aviso.Release();
            vigilante.Changed += Avisar;
            vigilante.Created += Avisar;
            vigilante.Renamed += Avisar;
            vigilante.Error += (_, _) => { };
            vigilante.EnableRaisingEvents = true;
            return vigilante;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or PlatformNotSupportedException)
        {
            _registro.LogWarning("Certificado del servidor: no se pudo vigilar la carpeta; se revisa cada {Minutos} min.", _revision.TotalMinutes);
            return null;
        }
    }

    private static (DateTime Modificado, long Tamano)? Firma(string ruta)
    {
        var archivo = new FileInfo(ruta);
        return archivo.Exists ? (archivo.LastWriteTimeUtc, archivo.Length) : null;
    }
}
