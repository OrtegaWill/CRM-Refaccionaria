using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Fiscal.Aplicacion;

/// <summary>Lo que se lee de un par certificado y llave, listo para guardar. La llave va en claro solo en memoria: quien la recibe la limpia.</summary>
public sealed record CertificadoAnalizado(string Numero, string Rfc, string Nombre, DateTimeOffset VigenteDesde, DateTimeOffset VigenteHasta, byte[] CertificadoDer, byte[] LlavePkcs8);

/// <summary>
/// Lee el certificado (<c>.cer</c>, DER) y la llave (<c>.key</c>, PKCS#8 cifrado) y aplica las validaciones del punto 14. Número: el número de serie del certificado son 20 dígitos
/// escritos como caracteres ASCII (20 caracteres, <c>fis_certificado.numero</c>). RFC: se toma del atributo <c>x500UniqueIdentifier</c> (2.5.4.45) del titular, antes de la primera «/».
/// <b>Pendiente de confirmar con un certificado del SAT (T10):</b> la ubicación del RFC y cómo se distingue un certificado de sello de una e.firma; mientras no se confirme con una fuente,
/// el servidor exige la declaración expresa de que es de sello (<c>esDeSello</c>).
/// </summary>
public static class AnalizadorDeCertificado
{
    private const string OidIdentificadorUnico = "2.5.4.45";
    private const string OidOrganizacion = "2.5.4.10";
    private const string OidNombreComun = "2.5.4.3";

    public static Resultado<CertificadoAnalizado> Analizar(byte[] cer, byte[] llave, string contrasena, bool esDeSello, string rfcDelEmisor, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(cer);
        ArgumentNullException.ThrowIfNull(llave);
        ArgumentNullException.ThrowIfNull(contrasena);
        X509Certificate2 certificado;
        try
        {
            certificado = X509CertificateLoader.LoadCertificate(cer);
        }
        catch (CryptographicException)
        {
            return Resultado.Fallo<CertificadoAnalizado>(ErroresFiscales.DatoInvalido("cer", "El archivo no es un certificado válido (DER)."));
        }

        using (certificado)
        {
            using var rsa = RSA.Create();
            try
            {
                rsa.ImportEncryptedPkcs8PrivateKey(contrasena, llave, out _);
            }
            catch (CryptographicException)
            {
                return Resultado.Fallo<CertificadoAnalizado>(ErroresFiscales.ContrasenaIncorrecta());
            }

            using var publica = certificado.GetRSAPublicKey();
            if (publica is null || !CorrespondenAsync(rsa, publica))
            {
                return Resultado.Fallo<CertificadoAnalizado>(ErroresFiscales.CertificadoNoCorresponde());
            }

            var numero = NumeroDeSerie(certificado.SerialNumber);
            if (numero is null)
            {
                return Resultado.Fallo<CertificadoAnalizado>(ErroresFiscales.CertificadoNoEsDeSello());
            }

            var rfc = RfcDelTitular(certificado);
            if (!string.Equals(rfc, rfcDelEmisor, StringComparison.Ordinal))
            {
                return Resultado.Fallo<CertificadoAnalizado>(ErroresFiscales.CertificadoDeOtroRfc());
            }

            if (new DateTimeOffset(certificado.NotBefore.ToUniversalTime()) > ahora || new DateTimeOffset(certificado.NotAfter.ToUniversalTime()) < ahora)
            {
                return Resultado.Fallo<CertificadoAnalizado>(ErroresFiscales.CertificadoVencido());
            }

            if (!esDeSello)
            {
                return Resultado.Fallo<CertificadoAnalizado>(ErroresFiscales.CertificadoNoEsDeSello());
            }

            return Resultado.Correcto(new CertificadoAnalizado(
                numero, rfc!, NombreDelTitular(certificado), new DateTimeOffset(certificado.NotBefore.ToUniversalTime()), new DateTimeOffset(certificado.NotAfter.ToUniversalTime()),
                certificado.RawData, rsa.ExportPkcs8PrivateKey()));
        }
    }

    private static bool CorrespondenAsync(RSA privada, RSA publica)
    {
        var a = privada.ExportParameters(false);
        var b = publica.ExportParameters(false);
        return a.Modulus!.AsSpan().SequenceEqual(b.Modulus) && a.Exponent!.AsSpan().SequenceEqual(b.Exponent);
    }

    /// <summary>Del número de serie en hexadecimal a los 20 caracteres que representa; nulo si no son 20 dígitos.</summary>
    internal static string? NumeroDeSerie(string serieHex)
    {
        if (serieHex.Length != 40)
        {
            return null;
        }

        var texto = Encoding.ASCII.GetString(Convert.FromHexString(serieHex));
        return texto.All(char.IsAsciiDigit) ? texto : null;
    }

    private static string? RfcDelTitular(X509Certificate2 certificado)
    {
        var valor = ValorDelTitular(certificado, OidIdentificadorUnico);
        return valor?.Split('/')[0].Trim().ToUpperInvariant();
    }

    private static string NombreDelTitular(X509Certificate2 certificado) =>
        (ValorDelTitular(certificado, OidOrganizacion) ?? ValorDelTitular(certificado, OidNombreComun) ?? string.Empty).Trim();

    private static string? ValorDelTitular(X509Certificate2 certificado, string oid)
    {
        foreach (var rdn in certificado.SubjectName.EnumerateRelativeDistinguishedNames())
        {
            if (rdn.GetSingleElementType().Value == oid)
            {
                return rdn.GetSingleElementValue();
            }
        }

        return null;
    }
}

public sealed record CertificadoDto(Guid Id, string Numero, string Rfc, string Nombre, DateTimeOffset VigenteDesde, DateTimeOffset VigenteHasta, string Estado, int Version);

/// <summary>
/// Alta, consulta y retiro del certificado de sello (SPEC-FIS-001 §6.1 punto 14). Se procesa en memoria: ni el certificado ni la llave tocan el disco. La contraseña se descarta. La llave
/// se guarda cifrada con el dato autenticado de la empresa. <b>Ninguna respuesta, bitácora ni mensaje lleva la llave, la contraseña, el nonce ni la etiqueta.</b>
/// </summary>
public sealed class AdministrarCertificados(
    IConexionOperacion operacion, ComandosSql sql, RegistroFiscal registro, IReloj reloj, IGeneradorIdentificador identificadores, ProtectorDeSecretos protector)
{
    public const int MaximoDeArchivo = 64 * 1024;

    private const string Columnas = "id, numero, rfc, nombre, vigente_desde, vigente_hasta, estado, version";

    public async Task<IReadOnlyList<CertificadoDto>> ListarAsync(Guid empresaId, CancellationToken cancelacion) =>
        await sql.ListarAsync($"SELECT {Columnas} FROM fis_certificado WHERE empresa_id = @e ORDER BY creado_en DESC, id", Leer, cancelacion, ("@e", empresaId));

    public Task<Resultado<CertificadoDto>> RegistrarAsync(SesionActual sesion, byte[] cer, byte[] llave, string contrasena, bool esDeSello, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(cer);
        ArgumentNullException.ThrowIfNull(llave);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (cer.Length == 0 || cer.Length > MaximoDeArchivo)
                {
                    errores.Add(new DetalleError("cer", "Es obligatorio y mide 64 KB como máximo."));
                }

                if (llave.Length == 0 || llave.Length > MaximoDeArchivo)
                {
                    errores.Add(new DetalleError("key", "Es obligatorio y mide 64 KB como máximo."));
                }

                if (string.IsNullOrEmpty(contrasena))
                {
                    errores.Add(new DetalleError("contrasena", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<CertificadoDto>(ErroresFiscales.DatosInvalidos(errores));
                }

                // Serializa los cambios de certificado de la empresa: el emisor es una sola fila.
                var rfc = await sql.EscalarAsync("SELECT rfc FROM fis_emisor WHERE empresa_id = @e FOR UPDATE", ct, ("@e", sesion.EmpresaId)) as string;
                if (rfc is null)
                {
                    return Resultado.Fallo<CertificadoDto>(ErroresFiscales.EmisorIncompleto());
                }

                if (!protector.Disponible)
                {
                    return Resultado.Fallo<CertificadoDto>(ErroresFiscales.CertificadoNoDisponible());
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var analizado = AnalizadorDeCertificado.Analizar(cer, llave, contrasena, esDeSello, rfc, ahora);
                if (!analizado.EsCorrecto)
                {
                    return Resultado.Fallo<CertificadoDto>(analizado.Error!);
                }

                var datos = analizado.Valor;
                try
                {
                    var cifrada = protector.Cifrar(datos.LlavePkcs8, sesion.EmpresaId, datos.Numero, TiposDeSecreto.LlaveDeSello);
                    if (cifrada is null)
                    {
                        return Resultado.Fallo<CertificadoDto>(ErroresFiscales.CertificadoNoDisponible());
                    }

                    var existente = Utiles.Primero(await sql.ListarAsync(
                        "SELECT id, estado FROM fis_certificado WHERE empresa_id = @e AND numero = @n FOR UPDATE", l => Tuple.Create(l.GetGuid(0), l.GetString(1)), ct, ("@e", sesion.EmpresaId), ("@n", datos.Numero)));
                    if (existente is { Item2: "activo" })
                    {
                        return Resultado.Fallo<CertificadoDto>(ErroresFiscales.CertificadoYaRegistrado());
                    }

                    var retirados = await RetirarActivosAsync(sesion, ahora, ct);
                    var id = existente?.Item1 ?? identificadores.Nuevo();
                    if (existente is null)
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO fis_certificado (id, empresa_id, numero, rfc, nombre, vigente_desde, vigente_hasta, certificado, llave_cifrada, nonce, etiqueta, version_llave, estado, creado_en, creado_por, dispositivo_id, version) "
                            + "VALUES (@id, @e, @n, @rfc, @nombre, @desde, @hasta, @cer, @llave, @nonce, @etiqueta, @vl, 'activo', @ahora, @u, @dsp, 1)",
                            ct,
                            [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@n", datos.Numero), ("@rfc", datos.Rfc), ("@nombre", datos.Nombre), ("@desde", datos.VigenteDesde),
                                ("@hasta", datos.VigenteHasta), ("@cer", datos.CertificadoDer), ("@llave", cifrada.Contenido), ("@nonce", cifrada.Nonce), ("@etiqueta", cifrada.Etiqueta), ("@vl", cifrada.VersionLlave)]);
                    }
                    else
                    {
                        _ = await sql.EjecutarAsync(
                            "UPDATE fis_certificado SET estado = 'activo', llave_cifrada = @llave, nonce = @nonce, etiqueta = @etiqueta, version_llave = @vl, certificado = @cer, vigente_desde = @desde, vigente_hasta = @hasta, "
                            + "nombre = @nombre, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e",
                            ct,
                            [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@nombre", datos.Nombre), ("@desde", datos.VigenteDesde), ("@hasta", datos.VigenteHasta),
                                ("@cer", datos.CertificadoDer), ("@llave", cifrada.Contenido), ("@nonce", cifrada.Nonce), ("@etiqueta", cifrada.Etiqueta), ("@vl", cifrada.VersionLlave)]);
                    }

                    var dto = (await CargarAsync(sesion.EmpresaId, id, ct))!;
                    await registro.BitacoraAsync(
                        "fis_certificado", id, existente is null ? "alta" : "reactivacion", null,
                        new Dictionary<string, object?> { ["numero"] = dto.Numero, ["rfc"] = dto.Rfc, ["vigenteDesde"] = dto.VigenteDesde, ["vigenteHasta"] = dto.VigenteHasta, ["estado"] = "activo", ["retirados"] = retirados }, ct);
                    return Resultado.Correcto(dto);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(datos.LlavePkcs8);
                }
            },
            cancelacion);
    }

    public Task<Resultado<CertificadoDto>> RetirarAsync(SesionActual sesion, Guid id, int? version, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var fila = Utiles.Primero(await sql.ListarAsync(
                    "SELECT estado, version FROM fis_certificado WHERE id = @i AND empresa_id = @e FOR UPDATE", l => Tuple.Create(l.GetString(0), l.GetInt32(1)), ct, ("@i", id), ("@e", sesion.EmpresaId)));
                if (fila is null)
                {
                    return Resultado.Fallo<CertificadoDto>(ErroresFiscales.NoExiste("Certificado"));
                }

                if (version is null)
                {
                    return Resultado.Fallo<CertificadoDto>(ErroresFiscales.DatoInvalido("version", "Es obligatoria."));
                }

                if (fila.Item2 != version)
                {
                    return Resultado.Fallo<CertificadoDto>(ErroresFiscales.VersionObsoleta("Certificado"));
                }

                if (fila.Item1 != "activo")
                {
                    return Resultado.Fallo<CertificadoDto>(ErroresFiscales.CertificadoTransicionInvalida());
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE fis_certificado SET estado = 'retirado', llave_cifrada = NULL, nonce = NULL, etiqueta = NULL, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @i AND empresa_id = @e",
                    ct, [.. Utiles.Origen(sesion, ahora), ("@i", id), ("@e", sesion.EmpresaId)]);
                var dto = (await CargarAsync(sesion.EmpresaId, id, ct))!;
                await registro.BitacoraAsync(
                    "fis_certificado", id, "retiro", new Dictionary<string, object?> { ["estado"] = "activo" },
                    new Dictionary<string, object?> { ["numero"] = dto.Numero, ["vigenteHasta"] = dto.VigenteHasta, ["estado"] = "retirado" }, ct);
                return Resultado.Correcto(dto);
            },
            cancelacion);
    }

    /// <summary>
    /// La llave del certificado activo en claro, para sellar (quien la recibe la limpia con <see cref="CryptographicOperations.ZeroMemory"/>). Falla con <c>fis.certificado.no_disponible</c> si no hay
    /// certificado activo vigente, si falta la llave maestra o si la fila no abre para esa empresa.
    /// </summary>
    public async Task<Resultado<byte[]>> LlaveActivaAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var fila = Utiles.Primero(await sql.ListarAsync(
            "SELECT numero, llave_cifrada, nonce, etiqueta, version_llave, vigente_hasta FROM fis_certificado WHERE empresa_id = @e AND estado = 'activo'",
            l => (Numero: l.GetString(0), Secreto: new SecretoCifrado(Utiles.Bytes(l, 1), Utiles.Bytes(l, 2), Utiles.Bytes(l, 3), l.GetInt32(4)), Hasta: Utiles.Fecha(l, 5)).ToTuple(), cancelacion, ("@e", empresaId)));
        if (fila is null || fila.Item3 < reloj.Ahora)
        {
            return Resultado.Fallo<byte[]>(ErroresFiscales.CertificadoNoDisponible());
        }

        var plano = protector.Descifrar(fila.Item2, empresaId, fila.Item1, TiposDeSecreto.LlaveDeSello);
        return plano is null ? Resultado.Fallo<byte[]>(ErroresFiscales.CertificadoNoDisponible()) : Resultado.Correcto(plano);
    }

    private async Task<int> RetirarActivosAsync(SesionActual sesion, DateTimeOffset ahora, CancellationToken cancelacion) =>
        await sql.EjecutarAsync(
            "UPDATE fis_certificado SET estado = 'retirado', llave_cifrada = NULL, nonce = NULL, etiqueta = NULL, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE empresa_id = @e AND estado = 'activo'",
            cancelacion, [.. Utiles.Origen(sesion, ahora), ("@e", sesion.EmpresaId)]);

    private async Task<CertificadoDto?> CargarAsync(Guid empresaId, Guid id, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync($"SELECT {Columnas} FROM fis_certificado WHERE id = @i AND empresa_id = @e", Leer, cancelacion, ("@i", id), ("@e", empresaId)));

    private static CertificadoDto Leer(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), Utiles.Fecha(l, 4), Utiles.Fecha(l, 5), l.GetString(6), l.GetInt32(7));
}

/// <summary>Lo que se sabe de una credencial guardada: nunca su contenido.</summary>
public sealed record EstadoDeCredencial(Guid Id, string Proveedor, string Ambiente, DateTimeOffset ActualizadaEn, int Version, string? EmisorEnProveedor = null);

/// <summary>
/// Credenciales del proveedor de timbrado, cifradas igual que la llave (punto 14). Su ruta es <c>PUT /emisor/proveedor</c> (<see cref="Proveedores.AdministrarProveedor"/>, SPEC-FIS-002 §5.2).
/// Nada de su contenido sale en respuestas, bitácora ni mensajes: solo se sabe que existe y desde cuándo.
/// </summary>
public sealed class AdministrarCredenciales(IConexionOperacion operacion, ComandosSql sql, RegistroFiscal registro, IReloj reloj, IGeneradorIdentificador identificadores, ProtectorDeSecretos protector)
{
    /// <summary>Guarda la credencial. Con <paramref name="versionEsperada"/>, falla con <c>core.version_obsoleta</c> si la fila ya cambió (o no existe todavía).</summary>
    public Task<Resultado<EstadoDeCredencial>> GuardarAsync(SesionActual sesion, string proveedor, string ambiente, byte[] contenido, CancellationToken cancelacion, int? versionEsperada = null, string? emisorEnProveedor = null)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(contenido);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (string.IsNullOrWhiteSpace(proveedor) || ambiente is not ("simulado" or "pruebas" or "produccion") || contenido.Length == 0)
                {
                    return Resultado.Fallo<EstadoDeCredencial>(ErroresFiscales.DatosInvalidos([new DetalleError("proveedor", "Proveedor, ambiente y contenido son obligatorios.")]));
                }

                var cifrado = protector.Cifrar(contenido, sesion.EmpresaId, Identificador(proveedor, ambiente), TiposDeSecreto.CredencialDeProveedor);
                if (cifrado is null)
                {
                    return Resultado.Fallo<EstadoDeCredencial>(ErroresFiscales.CertificadoNoDisponible());
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var actual = Utiles.Primero(await sql.ListarAsync(
                    "SELECT id, version FROM fis_credencial WHERE empresa_id = @e AND proveedor = @p AND ambiente = @a FOR UPDATE", l => Tuple.Create(l.GetGuid(0), l.GetInt32(1)), ct, ("@e", sesion.EmpresaId), ("@p", proveedor), ("@a", ambiente)));
                if (versionEsperada is not null && versionEsperada != actual?.Item2)
                {
                    return Resultado.Fallo<EstadoDeCredencial>(ErroresFiscales.VersionObsoleta("Credencial"));
                }

                var id = actual?.Item1;
                if (id is null)
                {
                    id = identificadores.Nuevo();
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO fis_credencial (id, empresa_id, proveedor, ambiente, emisor_en_proveedor, contenido_cifrado, nonce, etiqueta, version_llave, creado_en, creado_por, dispositivo_id, version) "
                        + "VALUES (@id, @e, @p, @a, @mer, @c, @n, @t, @vl, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@p", proveedor), ("@a", ambiente), ("@mer", emisorEnProveedor), ("@c", cifrado.Contenido), ("@n", cifrado.Nonce), ("@t", cifrado.Etiqueta), ("@vl", cifrado.VersionLlave)]);
                }
                else
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE fis_credencial SET emisor_en_proveedor = COALESCE(@mer, emisor_en_proveedor), contenido_cifrado = @c, nonce = @n, etiqueta = @t, version_llave = @vl, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@mer", emisorEnProveedor), ("@c", cifrado.Contenido), ("@n", cifrado.Nonce), ("@t", cifrado.Etiqueta), ("@vl", cifrado.VersionLlave)]);
                }

                await registro.BitacoraAsync("fis_credencial", id.Value, "guardar", null, new Dictionary<string, object?> { ["proveedor"] = proveedor, ["ambiente"] = ambiente }, ct);
                return Resultado.Correcto((await LeerEstadoAsync(sesion.EmpresaId, proveedor, ambiente, ct))!);
            },
            cancelacion);
    }

    /// <summary>Que existe la credencial y desde cuándo; nunca su contenido.</summary>
    public Task<EstadoDeCredencial?> EstadoAsync(Guid empresaId, string proveedor, string ambiente, CancellationToken cancelacion) => LeerEstadoAsync(empresaId, proveedor, ambiente, cancelacion);

    private async Task<EstadoDeCredencial?> LeerEstadoAsync(Guid empresaId, string proveedor, string ambiente, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            "SELECT id, COALESCE(actualizado_en, creado_en), version, emisor_en_proveedor FROM fis_credencial WHERE empresa_id = @e AND proveedor = @p AND ambiente = @a",
            l => new EstadoDeCredencial(l.GetGuid(0), proveedor, ambiente, Utiles.Fecha(l, 1), l.GetInt32(2), l.IsDBNull(3) ? null : l.GetString(3)), cancelacion, ("@e", empresaId), ("@p", proveedor), ("@a", ambiente)));

    /// <summary>El contenido en claro de la credencial, o nulo si no existe, no hay llave maestra o no abre para esa empresa. Quien lo recibe lo limpia.</summary>
    public async Task<byte[]?> LeerAsync(Guid empresaId, string proveedor, string ambiente, CancellationToken cancelacion)
    {
        var fila = Utiles.Primero(await sql.ListarAsync(
            "SELECT contenido_cifrado, nonce, etiqueta, version_llave FROM fis_credencial WHERE empresa_id = @e AND proveedor = @p AND ambiente = @a",
            l => new SecretoCifrado(Utiles.Bytes(l, 0), Utiles.Bytes(l, 1), Utiles.Bytes(l, 2), l.GetInt32(3)), cancelacion, ("@e", empresaId), ("@p", proveedor), ("@a", ambiente)));
        return fila is null ? null : protector.Descifrar(fila, empresaId, Identificador(proveedor, ambiente), TiposDeSecreto.CredencialDeProveedor);
    }

    private static string Identificador(string proveedor, string ambiente) => string.Create(CultureInfo.InvariantCulture, $"{proveedor}:{ambiente}");
}
