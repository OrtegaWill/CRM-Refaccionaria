using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Portal;

namespace Plataforma.Core.Aplicacion.Portal;

// SPEC-SYN-003 §8.1 a §8.4 y §8.6 (IT-586). SQL directo sobre la operación, como los servicios transversales de CORE. Solo en el central: las tablas
// existen en toda base (D3), pero solo el anfitrión central registra estos casos y sus rutas.

public sealed record InvitacionEmitida(Guid Id, string Codigo, DateTimeOffset VenceEn);

public sealed record InvitacionAceptada(Guid UsuarioId, string Correo, string Secreto, string Enlace);

/// <summary>Resultado de entrar o de pasar el segundo factor. Un rechazo es un resultado (el intento queda guardado), no un fallo de la operación.</summary>
public sealed record EntradaAlPortal(bool Aceptada, TimeSpan? Espera, string? Token, string? Marca, DateTimeOffset? VenceEn)
{
    public static EntradaAlPortal Rechazada { get; } = new(false, null, null, null, null);

    public static EntradaAlPortal EnEspera(TimeSpan espera) => new(false, espera, null, null, null);
}

/// <summary>Una sesión del portal leída de su cookie: puede estar todavía sin segundo factor.</summary>
public sealed record SesionDePortalLeida(
    Guid SesionId, Guid UsuarioId, Guid OrganizacionId, string Correo, bool EsOperador, byte[] ResumenMarca, DateTimeOffset? SegundoFactorEn, DateTimeOffset? RepetidoEn,
    bool AdministraOrganizacion = false, DateTimeOffset VenceEn = default);

/// <summary>
/// Marca contra peticiones de otros sitios (SPEC-SYN-003 §8.2; IT-645): HMAC-SHA256 del identificador de la sesión con una llave derivada de la clave adicional
/// (HKDF, uso propio). Se deriva, no se sortea: el servidor la puede volver a entregar al recargar sin rotar la sesión (D1), y cambia cuando cambia el
/// identificador (al entrar y al pasar el segundo factor). En la base sigue solo su resumen.
/// </summary>
public static class MarcaDelPortal
{
    private static readonly byte[] Uso = System.Text.Encoding.UTF8.GetBytes("plataforma.portal.marca.v1");

    public static string Derivar(OpcionesDelPortal opciones, string token)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(token);
        var llave = System.Security.Cryptography.HKDF.DeriveKey(System.Security.Cryptography.HashAlgorithmName.SHA256, opciones.Clave(), 32, info: Uso);
        var bytes = System.Security.Cryptography.HMACSHA256.HashData(llave, System.Text.Encoding.UTF8.GetBytes(token));
        return System.Buffers.Text.Base64Url.EncodeToString(bytes);
    }
}

public sealed record SesionAbiertaDto(Guid Id, DateTimeOffset CreadoEn, DateTimeOffset UltimoUsoEn, DateTimeOffset VenceEn, string? Direccion, string? Navegador, bool Actual);

/// <summary>Resultados que se guardan en <c>core_intento_de_acceso</c>. Solo los de fallo cuentan para los límites.</summary>
public static class ResultadosDeIntento
{
    public const string Rechazado = "rechazado";
    public const string EnEspera = "en_espera";
    public const string ContrasenaCorrecta = "contrasena_correcta";
    public const string FactorRechazado = "segundo_factor_rechazado";
    public const string FactorCorrecto = "segundo_factor_correcto";
    public const string RecuperacionCorrecta = "recuperacion_correcta";
    public const string Salida = "salida";

    internal const string Fallos = "'" + Rechazado + "', '" + FactorRechazado + "'";
    internal const string Exitos = "'" + FactorCorrecto + "', '" + RecuperacionCorrecta + "'";
}

internal static class Hora
{
    public static DateTimeOffset Truncar(DateTimeOffset t) => new(t.UtcTicks - (t.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
}

/// <summary>
/// Límites de intentos (§8.4): por cuenta y origen, por origen, y por cuenta desde orígenes donde nunca entró. Espera creciente con tope; nunca bloquea de
/// forma definitiva, y los fallos desde fuera no dejan fuera al dueño en su equipo habitual (CP-SYN-83). La cuenta es el resumen del correo, exista o no.
/// </summary>
public sealed class LimitesDelPortal(ComandosSql sql, IOptions<OpcionesDelPortal> opciones)
{
    public async Task<TimeSpan> EsperaAsync(byte[] cuenta, string origen, DateTimeOffset ahora, CancellationToken ct)
    {
        var o = opciones.Value;
        var desde = ahora - TimeSpan.FromMinutes(o.VentanaMinutos);
        var basica = TimeSpan.FromSeconds(o.EsperaBasicaSegundos);
        var tope = TimeSpan.FromMinutes(o.EsperaMaximaMinutos);
        var habitual = await sql.EscalarAsync(
            $"SELECT 1 FROM core_intento_de_acceso WHERE cuenta = @c AND origen = @o AND resultado IN ({ResultadosDeIntento.Exitos}) LIMIT 1", ct, ("@c", cuenta), ("@o", origen)) is not null;

        var espera = Restante(await ContarAsync("cuenta = @c AND origen = @o", cuenta, origen, desde, ct), o.UmbralPorCuentaYOrigen, basica, tope, ahora);
        espera = Max(espera, Restante(await ContarAsync("origen = @o", cuenta, origen, desde, ct), o.UmbralPorOrigen, basica, tope, ahora));
        if (!habitual)
        {
            const string nuevos = "cuenta = @c AND origen NOT IN (SELECT x.origen FROM core_intento_de_acceso x WHERE x.cuenta = @c AND x.resultado IN (" + ResultadosDeIntento.Exitos + "))";
            espera = Max(espera, Restante(await ContarAsync(nuevos, cuenta, origen, desde, ct), o.UmbralPorCuentaDesdeOrigenesNuevos, basica, tope, ahora));
        }

        return espera;
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private static TimeSpan Restante((int Fallos, DateTimeOffset? Ultimo) conteo, int umbral, TimeSpan basica, TimeSpan tope, DateTimeOffset ahora)
    {
        var espera = EsperaCreciente.Calcular(conteo.Fallos, umbral, basica, tope);
        if (espera == TimeSpan.Zero || conteo.Ultimo is not { } ultimo)
        {
            return TimeSpan.Zero;
        }

        var restante = ultimo + espera - ahora;
        return restante > TimeSpan.Zero ? restante : TimeSpan.Zero;
    }

    private async Task<(int, DateTimeOffset?)> ContarAsync(string condicion, byte[] cuenta, string origen, DateTimeOffset desde, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT COUNT(*), MAX(creado_en) FROM core_intento_de_acceso WHERE {condicion} AND resultado IN ({ResultadosDeIntento.Fallos}) AND creado_en >= @desde",
            l => (Convert.ToInt32(l.GetValue(0), System.Globalization.CultureInfo.InvariantCulture), ComandosSql.FechaONula(l, 1)),
            ct, ("@c", cuenta), ("@o", origen), ("@desde", desde));
        return filas[0];
    }
}

/// <summary>Escribe el intento de acceso (§8.6): solo inserción.</summary>
public sealed class IntentosDeAcceso(ComandosSql sql, IGeneradorIdentificador identificadores)
{
    public Task AnotarAsync(byte[] cuenta, Guid? usuarioId, string origen, string? navegador, string resultado, DateTimeOffset ahora, CancellationToken ct) =>
        sql.EjecutarAsync(
            "INSERT INTO core_intento_de_acceso (id, cuenta, usuario_id, origen, navegador, resultado, creado_en) VALUES (@id, @c, @u, @o, @n, @r, @t)",
            ct, ("@id", identificadores.Nuevo()), ("@c", cuenta), ("@u", usuarioId), ("@o", Recortar(origen, 45) ?? "desconocido"), ("@n", Recortar(navegador, 200)), ("@r", resultado), ("@t", ahora));

    internal static string? Recortar(string? texto, int largo) => texto is null ? null : texto.Length <= largo ? texto : texto[..largo];
}

/// <summary>Comando del servidor <c>crear-operador</c> (§11): emite una invitación de un solo uso para el operador de la plataforma.</summary>
public sealed class CrearOperador(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, IOptions<OpcionesDelPortal> opciones)
{
    public Task<Resultado<InvitacionEmitida>> EjecutarAsync(string? correo, Guid organizacionId, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            ct => EmisionDeInvitacion.EmitirAsync(operacion, sql, reloj, identificadores, opciones.Value, "operador", correo, organizacionId, null, ct), cancelacion);
}

/// <summary>
/// Aceptar una invitación (§11): crea la credencial del portal (o la liga a la persona que ya existe en la organización con ese nombre de acceso, T1) y el
/// secreto TOTP, que se entrega una sola vez. La cuenta queda «pendiente_factor» hasta que pase su primer código.
/// </summary>
public sealed class AceptarInvitacion(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, IOptions<OpcionesDelPortal> opciones)
{
    public Task<Resultado<InvitacionAceptada>> EjecutarAsync(string? codigo, string? nombre, string? contrasena, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(async ct =>
        {
            var o = opciones.Value;
            var llave = o.Llave();
            var clave = o.Clave();
            if (!TokenOpaco.TieneForma(codigo))
            {
                return Resultado.Fallo<InvitacionAceptada>(ErroresDelPortal.Invitacion);
            }

            var ahora = Hora.Truncar(reloj.Ahora);
            var invitacion = await sql.PrimeroAsync(
                "SELECT id, correo, organizacion_id, tipo, vence_en, usada_en FROM core_invitacion WHERE resumen_codigo = @r FOR UPDATE",
                l => new { Id = l.GetGuid(0), Correo = l.GetString(1), Organizacion = l.GetGuid(2), Tipo = l.GetString(3), Vence = ComandosSql.Fecha(l, 4), Usada = ComandosSql.FechaONula(l, 5) },
                ct, ("@r", TokenOpaco.Resumir(codigo!)));
            if (invitacion is null || invitacion.Usada is not null || invitacion.Vence <= ahora
                || await sql.EscalarAsync("SELECT 1 FROM core_acceso_portal WHERE correo = @c", ct, ("@c", invitacion.Correo)) is not null)
            {
                return Resultado.Fallo<InvitacionAceptada>(ErroresDelPortal.Invitacion);
            }

            var errores = new List<DetalleError>();
            var limpio = (nombre ?? string.Empty).Trim();
            if (limpio.Length is 0 or > Usuario.LongitudNombre)
            {
                errores.Add(new DetalleError("nombre", "Obligatorio, 200 caracteres como máximo."));
            }

            ContrasenaDelPortal.Validar("contrasena", contrasena, invitacion.Correo, o.LongitudMinimaContrasena, errores);
            if (errores.Count > 0)
            {
                return Resultado.Fallo<InvitacionAceptada>(new ErrorRegla(ErroresDelPortal.ContrasenaNoCumple, "La contraseña o los datos no cumplen la política del portal (SPEC-SYN-003 §8.1).", errores));
            }

            var usuarioId = await sql.EscalarAsync(
                "SELECT id FROM core_usuario WHERE organizacion_id = @o AND nombre_acceso = @c", ct, ("@o", invitacion.Organizacion), ("@c", invitacion.Correo)) is Guid existente
                ? existente
                : identificadores.Nuevo();
            if (await sql.EscalarAsync("SELECT 1 FROM core_usuario WHERE id = @u", ct, ("@u", usuarioId)) is null)
            {
                // La credencial de mostrador no se crea aquí: el resumen «sin-contrasena» no corresponde a ninguna contraseña (como la línea base, IT-464).
                _ = await sql.EjecutarAsync(
                    "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, intentos_fallidos, debe_cambiar_contrasena, creado_en, version) "
                    + "VALUES (@u, @o, @c, @n, 'sin-contrasena', 'activo', 0, 1, @t, 1)",
                    ct, ("@u", usuarioId), ("@o", invitacion.Organizacion), ("@c", invitacion.Correo), ("@n", limpio), ("@t", ahora));
            }

            _ = await sql.EjecutarAsync(
                "INSERT INTO core_acceso_portal (usuario_id, correo, resumen_contrasena, estado, es_operador, administra_organizacion, creado_en) "
                + "VALUES (@u, @c, @r, 'pendiente_factor', @op, @adm, @t)",
                ct, ("@u", usuarioId), ("@c", invitacion.Correo), ("@r", ContrasenaDelPortal.Derivar(contrasena!, clave, o.IteracionesContrasena)),
                ("@op", invitacion.Tipo == "operador"), ("@adm", invitacion.Tipo == InvitarAdministrador.Tipo), ("@t", ahora));
            var factorId = identificadores.Nuevo();
            var secreto = Totp.NuevoSecreto();
            _ = await sql.EjecutarAsync(
                "INSERT INTO core_segundo_factor (id, usuario_id, tipo, secreto_cifrado, nombre, creado_en) VALUES (@id, @u, 'aplicacion', @s, 'Aplicación de códigos', @t)",
                ct, ("@id", factorId), ("@u", usuarioId), ("@s", CifradoDeSecretos.Cifrar(llave, secreto, factorId.ToByteArray())), ("@t", ahora));
            _ = await sql.EjecutarAsync(
                "UPDATE core_invitacion SET usada_en = @t, usuario_id = @u, version = version + 1 WHERE id = @id AND usada_en IS NULL",
                ct, ("@t", ahora), ("@u", usuarioId), ("@id", invitacion.Id));
            await EscritorDeBitacora.EscribirAsync(
                operacion, "core_acceso_portal", usuarioId, "aceptar_invitacion", null,
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["invitacionId"] = invitacion.Id, ["factor"] = "aplicacion" }), usuarioId, null, null, ct, ahora: ahora);
            return Resultado.Correcto(new InvitacionAceptada(usuarioId, invitacion.Correo, Base32.Codificar(secreto), Totp.Enlace(o.Emisor, invitacion.Correo, secreto)));
        }, cancelacion);
}

/// <summary>
/// Entrar con correo y contraseña del portal (§8.1, §8.4). Siempre gasta una derivación y responde igual exista o no el correo. Al aceptar abre una sesión
/// sin segundo factor: ninguna ruta de datos responde con ella (CP-SYN-81).
/// </summary>
public sealed class EntrarAlPortal(
    IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, LimitesDelPortal limites, IntentosDeAcceso intentos,
    IOptions<OpcionesDelPortal> opciones)
{
    public Task<Resultado<EntradaAlPortal>> EjecutarAsync(string? correo, string? contrasena, string origen, string? navegador, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(async ct =>
        {
            var o = opciones.Value;
            var clave = o.Clave();
            var ahora = Hora.Truncar(reloj.Ahora);
            var normalizado = CuentaDelPortal.Normalizar(correo);
            var cuenta = CuentaDelPortal.Resumen(normalizado);
            var espera = await limites.EsperaAsync(cuenta, origen, ahora, ct);
            if (espera > TimeSpan.Zero)
            {
                await intentos.AnotarAsync(cuenta, null, origen, navegador, ResultadosDeIntento.EnEspera, ahora, ct);
                return Resultado.Correcto(EntradaAlPortal.EnEspera(espera));
            }

            var texto = contrasena ?? string.Empty;
            var acceso = CuentaDelPortal.TieneForma(normalizado)
                ? await sql.PrimeroAsync(
                    "SELECT a.usuario_id, a.resumen_contrasena, a.estado, u.estado FROM core_acceso_portal a JOIN core_usuario u ON u.id = a.usuario_id WHERE a.correo = @c",
                    l => new { Usuario = l.GetGuid(0), Resumen = l.GetString(1), Estado = l.GetString(2), EstadoUsuario = l.GetString(3) }, ct, ("@c", normalizado))
                : null;
            var correcta = acceso is not null
                ? ContrasenaDelPortal.Verificar(texto, clave, acceso.Resumen)
                : ContrasenaDelPortal.VerificarContraNadie(texto, clave, o.IteracionesContrasena);
            if (!correcta || acceso!.Estado == "suspendido" || acceso.EstadoUsuario != "activo")
            {
                await intentos.AnotarAsync(cuenta, acceso?.Usuario, origen, navegador, ResultadosDeIntento.Rechazado, ahora, ct);
                return Resultado.Correcto(EntradaAlPortal.Rechazada);
            }

            await intentos.AnotarAsync(cuenta, acceso.Usuario, origen, navegador, ResultadosDeIntento.ContrasenaCorrecta, ahora, ct);
            var (token, resumen) = TokenOpaco.Generar();
            var marca = MarcaDelPortal.Derivar(o, token);
            var resumenMarca = TokenOpaco.Resumir(marca);
            var vence = ahora.AddHours(o.DuracionHoras);
            _ = await sql.EjecutarAsync(
                "INSERT INTO core_sesion_portal (id, usuario_id, resumen, resumen_marca, creado_en, ultimo_uso_en, vence_en, direccion, navegador) VALUES (@id, @u, @r, @m, @t, @t, @v, @d, @n)",
                ct, ("@id", identificadores.Nuevo()), ("@u", acceso.Usuario), ("@r", resumen), ("@m", resumenMarca), ("@t", ahora), ("@v", vence),
                ("@d", IntentosDeAcceso.Recortar(origen, 45)), ("@n", IntentosDeAcceso.Recortar(navegador, 200)));
            return Resultado.Correcto(new EntradaAlPortal(true, null, token, marca, vence));
        }, cancelacion);
}

/// <summary>
/// Pasar o repetir el segundo factor (§8.3): un código TOTP (de paso posterior al último aceptado) o un código de recuperación sin usar. Cada uno sirve una
/// sola vez. Al aceptar cambia el identificador y la marca de la sesión, y la cuenta pendiente queda activa.
/// </summary>
public sealed class ConfirmarSegundoFactor(
    IConexionOperacion operacion, ComandosSql sql, IReloj reloj, LimitesDelPortal limites, IntentosDeAcceso intentos, IOptions<OpcionesDelPortal> opciones)
{
    public Task<Resultado<EntradaAlPortal>> EjecutarAsync(
        SesionDePortalLeida sesion, string? codigo, string? codigoRecuperacion, string origen, string? navegador, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            var o = opciones.Value;
            var llave = o.Llave();
            var ahora = Hora.Truncar(reloj.Ahora);
            var cuenta = CuentaDelPortal.Resumen(sesion.Correo);
            var espera = await limites.EsperaAsync(cuenta, origen, ahora, ct);
            if (espera > TimeSpan.Zero)
            {
                await intentos.AnotarAsync(cuenta, sesion.UsuarioId, origen, navegador, ResultadosDeIntento.EnEspera, ahora, ct);
                return Resultado.Correcto(EntradaAlPortal.EnEspera(espera));
            }

            var resultado = codigoRecuperacion is not null
                ? await RecuperacionAsync(sesion.UsuarioId, codigoRecuperacion, o, ahora, ct)
                : await TotpAsync(sesion.UsuarioId, codigo, llave, ahora, ct);
            if (resultado is null)
            {
                await intentos.AnotarAsync(cuenta, sesion.UsuarioId, origen, navegador, ResultadosDeIntento.FactorRechazado, ahora, ct);
                return Resultado.Correcto(EntradaAlPortal.Rechazada);
            }

            await intentos.AnotarAsync(cuenta, sesion.UsuarioId, origen, navegador, resultado, ahora, ct);
            var activadas = await sql.EjecutarAsync(
                "UPDATE core_acceso_portal SET estado = 'activo', ultimo_acceso_en = @t, actualizado_en = @t, version = version + 1 WHERE usuario_id = @u AND estado = 'pendiente_factor'",
                ct, ("@t", ahora), ("@u", sesion.UsuarioId));
            if (activadas == 0)
            {
                _ = await sql.EjecutarAsync("UPDATE core_acceso_portal SET ultimo_acceso_en = @t WHERE usuario_id = @u", ct, ("@t", ahora), ("@u", sesion.UsuarioId));
            }
            else
            {
                await EscritorDeBitacora.EscribirAsync(operacion, "core_segundo_factor", sesion.UsuarioId, "confirmar", null,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["tipo"] = "aplicacion" }), sesion.UsuarioId, null, null, ct, ahora: ahora);
            }

            if (resultado == ResultadosDeIntento.RecuperacionCorrecta)
            {
                await EscritorDeBitacora.EscribirAsync(operacion, "core_codigo_recuperacion", sesion.UsuarioId, "usar", null, null, sesion.UsuarioId, null, null, ct, ahora: ahora);
            }

            var (token, resumen) = TokenOpaco.Generar();
            var marca = MarcaDelPortal.Derivar(o, token);
            var resumenMarca = TokenOpaco.Resumir(marca);
            var vence = await sql.EscalarAsync("SELECT vence_en FROM core_sesion_portal WHERE id = @id", ct, ("@id", sesion.SesionId));
            var cambiadas = await sql.EjecutarAsync(
                "UPDATE core_sesion_portal SET resumen = @r, resumen_marca = @m, segundo_factor_en = COALESCE(segundo_factor_en, @t), repetido_en = @t, ultimo_uso_en = @t, version = version + 1 "
                + "WHERE id = @id AND usuario_id = @u AND cerrada_en IS NULL",
                ct, ("@r", resumen), ("@m", resumenMarca), ("@t", ahora), ("@id", sesion.SesionId), ("@u", sesion.UsuarioId));
            return cambiadas == 1 && vence is DateTime v
                ? Resultado.Correcto(new EntradaAlPortal(true, null, token, marca, new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc))))
                : Resultado.Fallo<EntradaAlPortal>(ErroresDelPortal.SinSesion);
        }, cancelacion);
    }

    private async Task<string?> TotpAsync(Guid usuarioId, string? codigo, byte[] llave, DateTimeOffset ahora, CancellationToken ct)
    {
        var factores = await sql.ListarAsync(
            "SELECT id, secreto_cifrado, ultimo_paso FROM core_segundo_factor WHERE usuario_id = @u AND tipo = 'aplicacion' AND secreto_cifrado IS NOT NULL "
            + "AND (confirmado_en IS NOT NULL OR EXISTS (SELECT 1 FROM core_acceso_portal a WHERE a.usuario_id = @u AND a.estado = 'pendiente_factor')) ORDER BY id FOR UPDATE",
            l => (Id: l.GetGuid(0), Cifrado: (byte[])l.GetValue(1), Ultimo: l.IsDBNull(2) ? (long?)null : l.GetInt64(2)), ct, ("@u", usuarioId));
        foreach (var factor in factores)
        {
            var secreto = CifradoDeSecretos.Descifrar(llave, factor.Cifrado, factor.Id.ToByteArray());
            if (Totp.Verificar(secreto, codigo, ahora, factor.Ultimo) is { } paso)
            {
                var usadas = await sql.EjecutarAsync(
                    "UPDATE core_segundo_factor SET ultimo_paso = @p, ultimo_uso_en = @t, confirmado_en = COALESCE(confirmado_en, @t), version = version + 1 "
                    + "WHERE id = @id AND (ultimo_paso IS NULL OR ultimo_paso < @p)",
                    ct, ("@p", paso), ("@t", ahora), ("@id", factor.Id));
                return usadas == 1 ? ResultadosDeIntento.FactorCorrecto : null;
            }
        }

        return null;
    }

    private async Task<string?> RecuperacionAsync(Guid usuarioId, string codigo, OpcionesDelPortal o, DateTimeOffset ahora, CancellationToken ct)
    {
        var usados = await sql.EjecutarAsync(
            "UPDATE core_codigo_recuperacion SET usado_en = @t WHERE usuario_id = @u AND resumen = @r AND usado_en IS NULL",
            ct, ("@t", ahora), ("@u", usuarioId), ("@r", ResumenDeRecuperacion.Calcular(o, codigo)));
        return usados == 1 ? ResultadosDeIntento.RecuperacionCorrecta : null;
    }
}

/// <summary>Lee y renueva la sesión de su cookie (§8.2): abierta, sin vencer por duración ni por inactividad, de una cuenta no suspendida y de un usuario activo.</summary>
public sealed class LeerSesionDePortal(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IOptions<OpcionesDelPortal> opciones)
{
    public async Task<SesionDePortalLeida?> EjecutarAsync(string? token, CancellationToken cancelacion)
    {
        if (!TokenOpaco.TieneForma(token))
        {
            return null;
        }

        var resultado = await operacion.EjecutarAsync(async ct =>
        {
            var ahora = Hora.Truncar(reloj.Ahora);
            var fila = await sql.PrimeroAsync(
                "SELECT s.id, s.usuario_id, u.organizacion_id, a.correo, a.es_operador, s.resumen_marca, s.segundo_factor_en, s.repetido_en, s.ultimo_uso_en, s.vence_en, a.estado, u.estado, a.administra_organizacion "
                + "FROM core_sesion_portal s JOIN core_acceso_portal a ON a.usuario_id = s.usuario_id JOIN core_usuario u ON u.id = s.usuario_id "
                + "WHERE s.resumen = @r AND s.cerrada_en IS NULL FOR UPDATE",
                l => new
                {
                    Sesion = new SesionDePortalLeida(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetBoolean(4), (byte[])l.GetValue(5),
                        ComandosSql.FechaONula(l, 6), ComandosSql.FechaONula(l, 7), l.GetBoolean(12), ComandosSql.Fecha(l, 9)),
                    UltimoUso = ComandosSql.Fecha(l, 8),
                    Vence = ComandosSql.Fecha(l, 9),
                    Activa = l.GetString(10) != "suspendido" && l.GetString(11) == "activo",
                },
                ct, ("@r", TokenOpaco.Resumir(token!)));
            if (fila is null)
            {
                return Resultado.Correcto<SesionDePortalLeida?>(null);
            }

            var inactiva = fila.UltimoUso + TimeSpan.FromMinutes(opciones.Value.InactividadMinutos) <= ahora;
            if (fila.Vence <= ahora || inactiva || !fila.Activa)
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE core_sesion_portal SET cerrada_en = @t, motivo_cierre = @m, version = version + 1 WHERE id = @id AND cerrada_en IS NULL",
                    ct, ("@t", ahora), ("@m", fila.Vence <= ahora ? "vencida" : inactiva ? "inactividad" : "cuenta_no_activa"), ("@id", fila.Sesion.SesionId));
                return Resultado.Correcto<SesionDePortalLeida?>(null);
            }

            _ = await sql.EjecutarAsync("UPDATE core_sesion_portal SET ultimo_uso_en = @t WHERE id = @id", ct, ("@t", ahora), ("@id", fila.Sesion.SesionId));
            return Resultado.Correcto<SesionDePortalLeida?>(fila.Sesion);
        }, cancelacion);
        return resultado.Valor;
    }
}

/// <summary>Salir (cierra la sesión actual), ver y cerrar las propias sesiones abiertas (§8.2), y generar códigos de recuperación (§8.3).</summary>
public sealed class SesionesDelPortal(
    IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, IntentosDeAcceso intentos, IOptions<OpcionesDelPortal> opciones)
{
    public Task<Resultado> SalirAsync(SesionDePortalLeida sesion, string origen, string? navegador, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            var ahora = Hora.Truncar(reloj.Ahora);
            _ = await CerrarAsync(sesion.UsuarioId, sesion.SesionId, "salida", ahora, ct);
            await intentos.AnotarAsync(CuentaDelPortal.Resumen(sesion.Correo), sesion.UsuarioId, origen, navegador, ResultadosDeIntento.Salida, ahora, ct);
            return Resultado.Correcto();
        }, cancelacion);
    }

    public async Task<IReadOnlyList<SesionAbiertaDto>> ListarAsync(SesionDePortal sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var ahora = Hora.Truncar(reloj.Ahora);
        return await sql.ListarAsync(
            "SELECT id, creado_en, ultimo_uso_en, vence_en, direccion, navegador FROM core_sesion_portal WHERE usuario_id = @u AND cerrada_en IS NULL AND vence_en > @t "
            + "ORDER BY creado_en DESC, id",
            l => new SesionAbiertaDto(l.GetGuid(0), ComandosSql.Fecha(l, 1), ComandosSql.Fecha(l, 2), ComandosSql.Fecha(l, 3), ComandosSql.TextoONulo(l, 4),
                ComandosSql.TextoONulo(l, 5), l.GetGuid(0) == sesion.SesionId),
            cancelacion, ("@u", sesion.UsuarioId), ("@t", ahora));
    }

    /// <summary>Cierra una sesión propia. Una ajena o inexistente responde igual: 404.</summary>
    public Task<Resultado> CerrarOtraAsync(SesionDePortal sesion, Guid sesionId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            var ahora = Hora.Truncar(reloj.Ahora);
            if (await CerrarAsync(sesion.UsuarioId, sesionId, "cerrada_por_usuario", ahora, ct) == 0)
            {
                return Resultado.Fallo(new ErrorRegla(ErroresCore.CodigoNoExiste, "La sesión no existe."));
            }

            await EscritorDeBitacora.EscribirAsync(operacion, "core_sesion_portal", sesionId, "cerrar", null, null, sesion.UsuarioId, null, null, ct, ahora: ahora);
            return Resultado.Correcto();
        }, cancelacion);
    }

    /// <summary>Diez códigos nuevos que se muestran una sola vez; los anteriores dejan de servir. Se guarda su HMAC, no el código (IT-606).</summary>
    public Task<Resultado<IReadOnlyList<string>>> GenerarCodigosAsync(SesionDePortal sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            var llave = opciones.Value.LlaveDeRecuperacion();
            var ahora = Hora.Truncar(reloj.Ahora);
            _ = await sql.EjecutarAsync("DELETE FROM core_codigo_recuperacion WHERE usuario_id = @u", ct, ("@u", sesion.UsuarioId));
            var codigos = CodigosDeRecuperacion.Generar();
            foreach (var codigo in codigos)
            {
                _ = await sql.EjecutarAsync(
                    "INSERT INTO core_codigo_recuperacion (id, usuario_id, resumen, creado_en) VALUES (@id, @u, @r, @t)",
                    ct, ("@id", identificadores.Nuevo()), ("@u", sesion.UsuarioId), ("@r", ResumenDeRecuperacion.Calcular(llave, codigo)), ("@t", ahora));
            }

            await EscritorDeBitacora.EscribirAsync(operacion, "core_codigo_recuperacion", sesion.UsuarioId, "generar", null,
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["cantidad"] = codigos.Count }), sesion.UsuarioId, null, null, ct, ahora: ahora);
            return Resultado.Correcto(codigos);
        }, cancelacion);
    }

    private Task<int> CerrarAsync(Guid usuarioId, Guid sesionId, string motivo, DateTimeOffset ahora, CancellationToken ct) =>
        sql.EjecutarAsync(
            "UPDATE core_sesion_portal SET cerrada_en = @t, motivo_cierre = @m, version = version + 1 WHERE id = @id AND usuario_id = @u AND cerrada_en IS NULL",
            ct, ("@t", ahora), ("@m", motivo), ("@id", sesionId), ("@u", usuarioId));
}
