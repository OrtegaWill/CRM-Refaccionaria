using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Parámetros de las versiones completas (SPEC-SYN-002 §8.5; IT-503). Técnicos y revisables. La clave de firma y su pública los pone el instalador de
/// cada lado; ninguna va en el repositorio (D-503-1: de dónde sale la pública de confianza está pendiente de decisión del coordinador).
/// </summary>
public sealed class OpcionesDeVersiones
{
    public const string Seccion = "Plataforma:Sincronizacion:Versiones";

    /// <summary>Central: archivo PEM (PKCS#8) de la clave privada ECDSA P-256 con que firma cada versión. Vacío o inexistente: no se publica nada.</summary>
    public string ArchivoDeClaveDeFirma { get; set; } = string.Empty;

    /// <summary>Sucursal: la clave pública del central (SubjectPublicKeyInfo en base64). Vacía: toda versión se rechaza por firma (falla cerrada).</summary>
    public string ClavePublicaDeFirma { get; set; } = string.Empty;

    /// <summary>Sucursal: si la tarea del envío baja y activa sola las versiones que anuncia el latido.</summary>
    public bool DescargaAutomatica { get; set; } = true;
}

/// <summary>Los dos ámbitos de versión (§8.5): <c>empresa</c> (configuración, usuarios, roles, catálogo, precios y descuentos) y <c>automotriz</c>.</summary>
public static class AmbitosDeVersion
{
    public const string Empresa = "empresa";
    public const string Automotriz = "automotriz";

    public static bool Es(string? ambito) => ambito is Empresa or Automotriz;
}

/// <summary>Una parte del índice firmado: su número, el ámbito de la sección que la produjo, el SHA-256 hexadecimal del contenido y su tamaño en bytes.</summary>
public sealed record ParteDelIndice(int Numero, string Ambito, string Resumen, long Bytes);

/// <summary>
/// El índice de una versión: lo que se firma. Se serializa una sola vez al publicar y viaja como texto; la sucursal verifica la firma sobre esos bytes
/// exactos y solo después lo lee, así que el orden de las claves no importa.
/// </summary>
public sealed record IndiceDeVersion(int Formato, Guid OrganizacionId, Guid EmpresaId, string Ambito, long Numero, string VersionMinima, IReadOnlyList<ParteDelIndice> Partes)
{
    public const int FormatoActual = 1;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Serializar() => JsonSerializer.Serialize(this, Json);

    public static IndiceDeVersion? Leer(string texto)
    {
        try
        {
            return JsonSerializer.Deserialize<IndiceDeVersion>(texto, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Firma del central sobre el índice (ECDSA P-256 con SHA-256, como ADR-016 y SPEC-SYN-004 §6). Nulo si no hay clave configurada.</summary>
public interface IFirmanteDeVersiones
{
    string? Firmar(byte[] datos);
}

/// <summary>Verificación en la sucursal con la pública del central. Sin pública configurada, ninguna firma es válida.</summary>
public interface IVerificadorDeVersiones
{
    bool Verificar(byte[] datos, string? firma);
}

/// <summary>Firma con la clave PEM del archivo <see cref="OpcionesDeVersiones.ArchivoDeClaveDeFirma"/>; se lee en cada publicación (es poco frecuente).</summary>
public sealed class FirmanteDeArchivo(IOptions<OpcionesDeVersiones> opciones) : IFirmanteDeVersiones
{
    public string? Firmar(byte[] datos)
    {
        var archivo = opciones.Value.ArchivoDeClaveDeFirma;
        if (string.IsNullOrWhiteSpace(archivo) || !File.Exists(archivo))
        {
            return null;
        }

        using var clave = ECDsa.Create();
        clave.ImportFromPem(File.ReadAllText(archivo));
        return clave.KeySize == 256 ? Base64Url.EncodeToString(clave.SignData(datos, HashAlgorithmName.SHA256)) : null;
    }
}

/// <summary>Verifica con <see cref="OpcionesDeVersiones.ClavePublicaDeFirma"/>. Una pública ilegible o de otra curva cuenta como ausente: se rechaza todo.</summary>
public sealed class VerificadorDeConfiguracion(IOptions<OpcionesDeVersiones> opciones) : IVerificadorDeVersiones
{
    public bool Verificar(byte[] datos, string? firma)
    {
        var publica = opciones.Value.ClavePublicaDeFirma;
        if (string.IsNullOrWhiteSpace(publica) || string.IsNullOrWhiteSpace(firma))
        {
            return false;
        }

        try
        {
            using var clave = ECDsa.Create();
            clave.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publica.Trim()), out _);
            return clave.KeySize == 256 && clave.VerifyData(datos, Base64Url.DecodeFromChars(firma.Trim()), HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}

/// <summary>Una versión publicada, como la ve el portal.</summary>
public sealed record VersionPublicadaDto(Guid Id, string Ambito, long Numero, int Partes, long Tamano, string Resumen, long? RestauradaDe, DateTimeOffset CreadoEn);

/// <summary>Lo que responde publicar o restaurar desde el portal: la versión (con la forma de un elemento de la lista) y si se creó (201) o ya estaba (200).</summary>
public sealed record PublicacionDelPortal(VersionDelPortalDto Version, bool Creada);

/// <summary>
/// Publica una versión numerada e inmutable de un ámbito de la empresa de la sesión (SPEC-SYN-002 §8.5; §8.6 paso 6 publica la versión 1 tras la
/// línea base). Cada <see cref="ISeccionDeVersion"/> del ámbito exporta su bloque (en el orden en que se registraron los módulos: CORE antes que
/// CAT, para que un precio nunca llegue antes que su producto); el número sale del contador bloqueado y nunca baja; el índice se firma y todo
/// se guarda en UNA transacción con su bitácora. Restaurar (deshacer) publica un número nuevo con el contenido de uno anterior. Desde el portal
/// (enmienda de la política de precios E5, DEC-282 y DEC-284; IT-701) se publica con la huella del borrador que se revisó: se bloquea primero el contador,
/// la repetición (huella igual a la de la ÚLTIMA publicada) devuelve esa versión sin número, y la huella se calcula sobre la misma exportación que se
/// guarda; si difiere, 409 sin consumir número. Cada versión guarda su <c>huella_borrador</c>.
/// </summary>
public sealed class PublicarVersion(
    IConexionOperacion operacion, IEnumerable<ISeccionDeVersion> secciones, IFirmanteDeVersiones firmante, IReloj reloj, IGeneradorIdentificador identificadores,
    IOptions<OpcionesDelEnlace> opcionesDelEnlace)
{
    public const string EntidadDeBitacora = "version";

    /// <summary>El borrador cambió entre el GET de diferencias y el POST: la ruta lo responde 409 de forma explícita (E5).</summary>
    public const string CodigoBorradorCambio = "syn.version.borrador_cambio";

    public static ErrorRegla BorradorCambio() =>
        new(CodigoBorradorCambio, "El borrador cambió mientras se revisaba; vuelva a ver las diferencias antes de publicar (enmienda de la política de precios E5).");

    /// <summary>Publica sin comparar huella (línea base y procesos internos). Cada llamada crea un número.</summary>
    public Task<Resultado<VersionPublicadaDto>> EjecutarAsync(SesionDelPortal sesion, string? ambito, string? nota, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (Invalida(ambito, nota) is { } error)
        {
            return Task.FromResult(Resultado.Fallo<VersionPublicadaDto>(error));
        }

        var delAmbito = secciones.Where(s => s.Ambito == ambito).ToList();
        if (delAmbito.Count == 0)
        {
            return Task.FromResult(Resultado.Fallo<VersionPublicadaDto>(SinSecciones()));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                await BloquearContadorAsync(sql, sesion.EmpresaId, ambito!, ct);
                var exportado = await ExportacionDelBorrador.ExportarAsync(delAmbito, sesion.EmpresaId, ct);
                return exportado.Faltantes.Count > 0
                    ? Resultado.Fallo<VersionPublicadaDto>(ErroresSincronizacion.VersionNoPublicable(exportado.Faltantes))
                    : await GuardarAsync(sesion, ambito!, nota!.Trim(), exportado.Bloques, null, Huella(ambito!, exportado.Bloques), ct);
            },
            cancelacion);
    }

    /// <summary>
    /// Publicar desde el portal (E5) con la huella del borrador revisado. En UNA transacción: bloquea el contador; si la huella es la de la última publicada
    /// del ámbito, la devuelve (200) sin número; exporta y calcula la huella sobre esa exportación; con faltantes, 422; distinta, 409 sin subir el contador.
    /// </summary>
    public Task<Resultado<PublicacionDelPortal>> EjecutarAsync(
        SesionDelPortal sesion, string? ambito, string? nota, string? huellaDelBorrador, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var detalle = Detalle(ambito, nota);
        var pedida = LeerHuella(huellaDelBorrador);
        if (pedida is null)
        {
            detalle.Add(new DetalleError("huellaDelBorrador", "Obligatoria: la huella de 64 caracteres hexadecimales que dio el GET de diferencias."));
        }

        if (detalle.Count > 0)
        {
            return Task.FromResult(Resultado.Fallo<PublicacionDelPortal>(ErroresSincronizacion.DatosInvalidos(detalle)));
        }

        var delAmbito = secciones.Where(s => s.Ambito == ambito).ToList();
        if (delAmbito.Count == 0)
        {
            return Task.FromResult(Resultado.Fallo<PublicacionDelPortal>(SinSecciones()));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);

                // Primero el contador: dos POST con la misma huella se ordenan aquí y el segundo ya ve la versión del primero (una sola).
                await BloquearContadorAsync(sql, sesion.EmpresaId, ambito!, ct);
                if (await UltimaAsync(sql, sesion.EmpresaId, ambito!, ct) is { } ultima && ultima.Huella is { } h && h.AsSpan().SequenceEqual(pedida))
                {
                    return Resultado.Correcto(new PublicacionDelPortal(ultima.Version, false));
                }

                var exportado = await ExportacionDelBorrador.ExportarAsync(delAmbito, sesion.EmpresaId, ct);
                if (exportado.Faltantes.Count > 0)
                {
                    return Resultado.Fallo<PublicacionDelPortal>(ErroresSincronizacion.VersionNoPublicable(exportado.Faltantes));
                }

                // La huella de ESTA exportación, que es la que se guarda; si no es la que se revisó, nada se escribe ni se numera.
                var calculada = Huella(ambito!, exportado.Bloques);
                if (!calculada.AsSpan().SequenceEqual(pedida))
                {
                    return Resultado.Fallo<PublicacionDelPortal>(BorradorCambio());
                }

                return DelPortal(await GuardarAsync(sesion, ambito!, nota!.Trim(), exportado.Bloques, null, calculada, ct), nota!.Trim(), sesion.UsuarioId);
            },
            cancelacion);
    }

    /// <summary>Deshacer (§8.5): publica un número nuevo con el contenido exacto de <paramref name="numero"/>. El número nunca baja.</summary>
    public Task<Resultado<VersionPublicadaDto>> RestaurarAsync(SesionDelPortal sesion, string? ambito, long numero, string? nota, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (Invalida(ambito, nota) is { } error)
        {
            return Task.FromResult(Resultado.Fallo<VersionPublicadaDto>(error));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                await BloquearContadorAsync(sql, sesion.EmpresaId, ambito!, ct);
                var bloques = await BloquesDeAsync(sql, sesion.EmpresaId, ambito!, numero, ct);
                return bloques.Count == 0
                    ? Resultado.Fallo<VersionPublicadaDto>(ErroresSincronizacion.VersionNoExiste())
                    : await GuardarAsync(sesion, ambito!, nota!.Trim(), bloques, numero, Huella(ambito!, bloques), ct);
            },
            cancelacion);
    }

    /// <summary>
    /// Restaurar desde el portal (E5): no cambia el borrador y guarda como huella la de los bloques restaurados (D2). Si la última publicada ya tiene ese
    /// contenido, la devuelve (200) sin número (D3).
    /// </summary>
    public Task<Resultado<PublicacionDelPortal>> RestaurarDesdeElPortalAsync(SesionDelPortal sesion, string? ambito, long numero, string? nota, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (Invalida(ambito, nota) is { } error)
        {
            return Task.FromResult(Resultado.Fallo<PublicacionDelPortal>(error));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                await BloquearContadorAsync(sql, sesion.EmpresaId, ambito!, ct);
                var bloques = await BloquesDeAsync(sql, sesion.EmpresaId, ambito!, numero, ct);
                if (bloques.Count == 0)
                {
                    return Resultado.Fallo<PublicacionDelPortal>(ErroresSincronizacion.VersionNoExiste());
                }

                var huella = Huella(ambito!, bloques);
                if (await UltimaAsync(sql, sesion.EmpresaId, ambito!, ct) is { } ultima && ultima.Huella is { } h && h.AsSpan().SequenceEqual(huella))
                {
                    return Resultado.Correcto(new PublicacionDelPortal(ultima.Version, false));
                }

                return DelPortal(await GuardarAsync(sesion, ambito!, nota!.Trim(), bloques, numero, huella, ct), nota!.Trim(), sesion.UsuarioId);
            },
            cancelacion);
    }

    private sealed record Ultima(VersionDelPortalDto Version, byte[]? Huella);

    private static ErrorRegla SinSecciones() => ErroresSincronizacion.VersionNoPublicable([new DetalleError("ambito", "Ningún módulo publica este ámbito.")]);

    private static byte[] Huella(string ambito, IReadOnlyList<BloqueDeVersion> bloques) => Convert.FromHexString(HuellaDelBorrador.Calcular(ambito, bloques));

    /// <summary>La huella pedida: 64 caracteres hexadecimales (32 bytes); cualquier otra cosa, nula.</summary>
    private static byte[]? LeerHuella(string? huella)
    {
        var texto = huella?.Trim();
        if (texto is not { Length: 64 })
        {
            return null;
        }

        try
        {
            return Convert.FromHexString(texto);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static Resultado<PublicacionDelPortal> DelPortal(Resultado<VersionPublicadaDto> guardada, string nota, Guid usuario) =>
        guardada.EsCorrecto
            ? Resultado.Correcto(new PublicacionDelPortal(
                new VersionDelPortalDto(guardada.Valor.Numero, nota, guardada.Valor.Tamano, guardada.Valor.RestauradaDe, guardada.Valor.CreadoEn, usuario), true))
            : Resultado.Fallo<PublicacionDelPortal>(guardada.Error!);

    /// <summary>
    /// Bloquea la fila del contador de (empresa, ámbito) hasta confirmar; si no existe, la crea en 0 (el CHECK lo admite) sin consumir número. El
    /// <c>ON DUPLICATE KEY UPDATE</c> toma el bloqueo exclusivo de una vez (un <c>INSERT IGNORE</c> tomaría uno compartido y dos a la vez se bloquearían
    /// mutuamente al pedir el exclusivo).
    /// </summary>
    private static async Task BloquearContadorAsync(ComandosSql sql, Guid empresaId, string ambito, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_version_contador (empresa_id, ambito, ultimo) VALUES (@e, @a, 0) ON DUPLICATE KEY UPDATE ultimo = ultimo", ct, ("@e", empresaId), ("@a", ambito));
        _ = await sql.ContarAsync("SELECT ultimo FROM syn_version_contador WHERE empresa_id = @e AND ambito = @a FOR UPDATE", ct, ("@e", empresaId), ("@a", ambito));
    }

    /// <summary>La ÚLTIMA publicada del ámbito (la de mayor número, también si es un restaurar), siempre de la empresa, con su huella.</summary>
    private static Task<Ultima?> UltimaAsync(ComandosSql sql, Guid empresaId, string ambito, CancellationToken ct) =>
        sql.PrimeroAsync(
            "SELECT numero, nota, tamano, restaurada_de, creado_en, creado_por, huella_borrador FROM syn_version_publicada WHERE empresa_id = @e AND ambito = @a "
            + "ORDER BY numero DESC LIMIT 1",
            l => new Ultima(
                new VersionDelPortalDto(l.GetInt64(0), l.GetString(1), l.GetInt64(2), l.IsDBNull(3) ? null : l.GetInt64(3), ComandosSql.Fecha(l, 4), l.GetGuid(5)),
                l.IsDBNull(6) ? null : (byte[])l.GetValue(6)),
            ct, ("@e", empresaId), ("@a", ambito));

    private static Task<IReadOnlyList<BloqueDeVersion>> BloquesDeAsync(ComandosSql sql, Guid empresaId, string ambito, long numero, CancellationToken ct) =>
        sql.ListarAsync(
            "SELECT p.ambito, p.contenido FROM syn_version_publicada_parte p JOIN syn_version_publicada v ON v.id = p.version_id "
            + "WHERE v.empresa_id = @e AND v.ambito = @a AND v.numero = @n ORDER BY p.numero",
            l => new BloqueDeVersion(l.GetString(0), l.GetString(1)), ct, ("@e", empresaId), ("@a", ambito), ("@n", numero));

    private static ErrorRegla? Invalida(string? ambito, string? nota)
    {
        var detalle = Detalle(ambito, nota);
        return detalle.Count > 0 ? ErroresSincronizacion.DatosInvalidos(detalle) : null;
    }

    private static List<DetalleError> Detalle(string? ambito, string? nota)
    {
        var detalle = new List<DetalleError>();
        if (!AmbitosDeVersion.Es(ambito))
        {
            detalle.Add(new DetalleError("ambito", "Debe ser empresa o automotriz."));
        }

        if (string.IsNullOrWhiteSpace(nota) || nota.Trim().Length > 500)
        {
            detalle.Add(new DetalleError("nota", "Obligatoria, de 500 caracteres como máximo."));
        }

        return detalle;
    }

    /// <summary>Numera (el contador ya está bloqueado por quien llama), firma y guarda la versión, sus partes, su huella y su bitácora.</summary>
    private async Task<Resultado<VersionPublicadaDto>> GuardarAsync(
        SesionDelPortal sesion, string ambito, string nota, IReadOnlyList<BloqueDeVersion> bloques, long? restauradaDe, byte[] huella, CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);
        var ahora = reloj.Ahora;

        _ = await sql.EjecutarAsync("UPDATE syn_version_contador SET ultimo = ultimo + 1 WHERE empresa_id = @e AND ambito = @a", ct, ("@e", sesion.EmpresaId), ("@a", ambito));
        var numero = await sql.ContarAsync("SELECT ultimo FROM syn_version_contador WHERE empresa_id = @e AND ambito = @a FOR UPDATE", ct, ("@e", sesion.EmpresaId), ("@a", ambito));

        var partes = bloques.Select((b, i) => new ParteDelIndice(i + 1, b.Ambito, TomarLineaBase.Hex(TomarLineaBase.ResumenDe(b.Contenido)), Encoding.UTF8.GetByteCount(b.Contenido))).ToList();
        var indice = new IndiceDeVersion(
            IndiceDeVersion.FormatoActual, sesion.OrganizacionId, sesion.EmpresaId, ambito, numero, opcionesDelEnlace.Value.VersionMinima ?? string.Empty, partes).Serializar();
        var bytes = Encoding.UTF8.GetBytes(indice);
        if (firmante.Firmar(bytes) is not { } firma)
        {
            return Resultado.Fallo<VersionPublicadaDto>(ErroresSincronizacion.VersionSinClaveDeFirma());
        }

        var id = identificadores.Nuevo();
        var tamano = partes.Sum(p => p.Bytes);
        var resumen = SHA256.HashData(bytes);
        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_version_publicada (id, organizacion_id, empresa_id, ambito, numero, nota, version_minima, tamano, resumen, indice, firma, restaurada_de, creado_en, creado_por, huella_borrador) "
            + "VALUES (@id, @o, @e, @a, @n, @nota, @min, @t, @r, @i, @f, @rd, @ahora, @u, @h)",
            ct, ("@id", id), ("@o", sesion.OrganizacionId), ("@e", sesion.EmpresaId), ("@a", ambito), ("@n", numero), ("@nota", nota),
            ("@min", opcionesDelEnlace.Value.VersionMinima ?? string.Empty), ("@t", tamano), ("@r", resumen), ("@i", indice), ("@f", firma), ("@rd", restauradaDe),
            ("@ahora", ahora), ("@u", sesion.UsuarioId), ("@h", huella));
        for (var i = 0; i < bloques.Count; i++)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO syn_version_publicada_parte (version_id, numero, ambito, resumen, tamano, contenido) VALUES (@id, @n, @a, @r, @t, @c)",
                ct, ("@id", id), ("@n", i + 1), ("@a", bloques[i].Ambito), ("@r", TomarLineaBase.ResumenDe(bloques[i].Contenido)), ("@t", partes[i].Bytes), ("@c", bloques[i].Contenido));
        }

        await EscritorDeBitacora.EscribirAsync(
            operacion, EntidadDeBitacora, id, restauradaDe is null ? "publicar" : "restaurar", null,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?>
            {
                ["ambito"] = ambito,
                ["numero"] = numero,
                ["nota"] = nota,
                ["partes"] = partes.Count,
                ["restauradaDe"] = restauradaDe,
                ["huellaDelBorrador"] = TomarLineaBase.Hex(huella),
            }),
            sesion.UsuarioId, null, null, ct, sesion.EmpresaId, null, ahora);
        return Resultado.Correcto(new VersionPublicadaDto(id, ambito, numero, partes.Count, tamano, TomarLineaBase.Hex(resumen), restauradaDe, ahora));
    }
}

/// <summary>
/// Lo que el central sirve a la sucursal autenticada (<c>GET /versiones/{ambito}/{numero}</c> y <c>…/partes/{n}</c>, §7.1): siempre de la empresa del
/// enlace (otra empresa: 404, igual que una que no existe).
/// </summary>
public sealed class ServirVersion(IConexionOperacion operacion)
{
    private sealed record IndiceFirmado(string Indice, string Firma);

    public async Task<RespuestaDeLineaBase> IndiceAsync(IdentidadDelEnlace identidad, string ambito, long numero, CancellationToken cancelacion)
    {
        var fila = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).PrimeroAsync(
                "SELECT indice, firma FROM syn_version_publicada WHERE empresa_id = @e AND ambito = @a AND numero = @n",
                l => new IndiceFirmado(l.GetString(0), l.GetString(1)), ct, ("@e", identidad.EmpresaId), ("@a", ambito), ("@n", numero))),
            cancelacion)).Valor;
        return fila is { } f
            ? RespuestaDeLineaBase.Con(new { ambito, numero, indice = f.Indice, firma = f.Firma })
            : RespuestaDeLineaBase.Sin(404, ErroresSincronizacion.VersionNoExiste());
    }

    public async Task<RespuestaDeLineaBase> ParteAsync(IdentidadDelEnlace identidad, string ambito, long numero, int parte, CancellationToken cancelacion)
    {
        var contenido = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto((string?)await new ComandosSql(operacion).EscalarAsync(
                "SELECT p.contenido FROM syn_version_publicada_parte p JOIN syn_version_publicada v ON v.id = p.version_id "
                + "WHERE v.empresa_id = @e AND v.ambito = @a AND v.numero = @n AND p.numero = @p",
                ct, ("@e", identidad.EmpresaId), ("@a", ambito), ("@n", numero), ("@p", parte))),
            cancelacion)).Valor;
        return contenido is not null
            ? RespuestaDeLineaBase.Con(new { numero = parte, contenido })
            : RespuestaDeLineaBase.Sin(404, ErroresSincronizacion.VersionNoExiste());
    }
}

/// <summary>Una versión que la sucursal rechazó, con su motivo: viaja en el latido para que el portal lo muestre (§8.5 punto 4).</summary>
public sealed record VersionRechazada(string Ambito, long Numero, string? Motivo);

/// <summary>Lo del latido que toca a las versiones, en el central: guarda lo que la sucursal activó o rechazó y dice qué hay para bajar.</summary>
internal static class VersionesDelLatido
{
    private const int Tope = 20;

    public static async Task<IReadOnlyList<VersionActiva>> RegistrarAsync(
        ComandosSql sql, IdentidadDelEnlace identidad, LatidoDeSucursal latido, DateTimeOffset ahora, CancellationToken ct)
    {
        var informadas = (latido.Versiones ?? []).Take(Tope).Select(v => (v.Ambito, v.Numero, Estado: "activa", Motivo: (string?)null))
            .Concat((latido.Rechazadas ?? []).Take(Tope).Select(v => (v.Ambito, v.Numero, Estado: "rechazada", Motivo: v.Motivo is { Length: > 1000 } m ? m[..1000] : v.Motivo)));
        foreach (var v in informadas)
        {
            if (!AmbitosDeVersion.Es(v.Ambito) || v.Numero < 1)
            {
                continue;
            }

            _ = await sql.EjecutarAsync(
                "INSERT INTO syn_version_sucursal (sucursal_id, ambito, numero, empresa_id, estado, motivo, actualizado_en) VALUES (@s, @a, @n, @e, @estado, @m, @ahora) "
                + "ON DUPLICATE KEY UPDATE estado = @estado, motivo = @m, actualizado_en = @ahora",
                ct, ("@s", identidad.SucursalId), ("@a", v.Ambito), ("@n", v.Numero), ("@e", identidad.EmpresaId), ("@estado", v.Estado), ("@m", v.Motivo), ("@ahora", ahora));
        }

        return await sql.ListarAsync(
            "SELECT ambito, MAX(numero) FROM syn_version_publicada WHERE empresa_id = @e GROUP BY ambito ORDER BY ambito",
            l => new VersionActiva(l.GetString(0), l.GetInt64(1)), ct, ("@e", identidad.EmpresaId));
    }
}
