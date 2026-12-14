using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Proveedores;

/// <summary>
/// La credencial de la petición: una sola llave secreta de API (SPEC-FIS-002 §5.2, R7). Es de solo escritura: su <c>ToString</c> y su representación de registro nunca la llevan, para que
/// ni un registro ni un mensaje de excepción la saquen por descuido.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CredencialDeProveedor(string? LlaveApi)
{
    public override string ToString() => "CredencialDeProveedor { LlaveApi = [oculta] }";
}

/// <summary><c>EmisorEnProveedor</c> es el id del emisor en el proveedor (<c>merchantId</c>; IT-592). Nulo: se conserva el guardado.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeProveedor(string? Proveedor, string? Ambiente, CredencialDeProveedor? Credencial, int? Version, string? EmisorEnProveedor = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDePrueba(string? Ambiente);

/// <summary>Respuesta de <c>PUT /emisor/proveedor</c>: nunca lleva la llave.</summary>
public sealed record ProveedorConfiguradoDto(string Proveedor, string Ambiente, bool Configurada, DateTimeOffset ActualizadaEn, int Version, string? EmisorEnProveedor);

/// <summary>Respuesta de <c>POST /emisor/proveedor/probar</c>: <c>correcta</c>, <c>cuentaDetenida</c> o <c>noSeSabe</c>, con un texto fijo.</summary>
public sealed record ResultadoDeLaPruebaDto(string Resultado, string Mensaje);

/// <summary>
/// Guarda y prueba la credencial del proveedor de timbrado (SPEC-FIS-002 §5.2; BR-CORE-003). La llave se cifra con <see cref="AdministrarCredenciales"/> y no se devuelve nunca; las
/// respuestas, la bitácora y los mensajes solo dicen proveedor, ambiente, fecha y resultado. Probar llama a <c>ProbarAsync</c> del adaptador: una lectura sin efecto, sin timbrar y
/// sin guardar, y fuera de toda transacción (punto 3 del §6.1 de SPEC-FIS-001).
/// </summary>
public sealed class AdministrarProveedor(
    AdministrarCredenciales credenciales, IConexionOperacion operacion, ComandosSql sql, RegistroFiscal registro, IReloj reloj, IEnumerable<IProveedorTimbrado> proveedores)
{
    public const string ClaveCfdiExpress = "cfdiexpress";
    public const string PrefijoDePruebas = "sk_test_";
    public const string PrefijoDeProduccion = "sk_live_";

    /// <summary>Tope técnico (no del proveedor: largo máximo, pendiente de dato) para no guardar un cuerpo desmedido.</summary>
    public const int LargoMaximoDeLlave = 512;

    public async Task<Resultado<ProveedorConfiguradoDto>> GuardarAsync(SesionActual sesion, PeticionDeProveedor datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        if (!string.Equals(datos.Proveedor, ClaveCfdiExpress, StringComparison.Ordinal))
        {
            return Resultado.Fallo<ProveedorConfiguradoDto>(ErroresFiscales.ProveedorNoAdmitido());
        }

        if (!AmbientesFiscales.EsElegible(datos.Ambiente))
        {
            return Resultado.Fallo<ProveedorConfiguradoDto>(ErroresFiscales.DatoInvalido("ambiente", "Debe ser pruebas o produccion."));
        }

        var problema = Validar(datos.Credencial?.LlaveApi, datos.Ambiente!);
        if (problema is not null)
        {
            return Resultado.Fallo<ProveedorConfiguradoDto>(ErroresFiscales.CredencialIncompleta(problema));
        }

        if (datos.EmisorEnProveedor is not null && Proveedores.EmisorEnProveedor.Validar(datos.EmisorEnProveedor) is { } malo)
        {
            return Resultado.Fallo<ProveedorConfiguradoDto>(ErroresFiscales.CredencialIncompleta(malo));
        }

        var bytes = Encoding.UTF8.GetBytes(datos.Credencial!.LlaveApi!);
        try
        {
            // Una transacción: la credencial y el proveedor del emisor se guardan juntos o ninguno (la de la idempotencia, si ya hay una, la confirma).
            return await operacion.EjecutarAsync(
                async ct =>
                {
                    var r = await credenciales.GuardarAsync(sesion, ClaveCfdiExpress, datos.Ambiente!, bytes, ct, datos.Version, datos.EmisorEnProveedor);
                    if (!r.EsCorrecto)
                    {
                        return Resultado.Fallo<ProveedorConfiguradoDto>(r.Error!);
                    }

                    await FijarProveedorDelEmisorAsync(sesion, ct);
                    return Resultado.Correcto(new ProveedorConfiguradoDto(r.Valor.Proveedor, r.Valor.Ambiente, true, r.Valor.ActualizadaEn, r.Valor.Version, r.Valor.EmisorEnProveedor));
                },
                cancelacion);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>
    /// IT-594: guardar la credencial de CFDI Express lo deja como proveedor de timbrado del emisor (<c>fis_emisor.proveedor</c>), con su bitácora (anterior y nuevo). Sin emisor
    /// capturado o sin el adaptador registrado en esta instalación no se fija nada: la preparación sigue pidiendo el proveedor. Si ya era él, no escribe.
    /// </summary>
    private async Task FijarProveedorDelEmisorAsync(SesionActual sesion, CancellationToken ct)
    {
        if (!proveedores.Any(x => string.Equals(x.Clave, ClaveCfdiExpress, StringComparison.Ordinal)))
        {
            return;
        }

        var filas = await sql.ListarAsync(
            "SELECT id, proveedor FROM fis_emisor WHERE empresa_id = @e FOR UPDATE", l => (Id: l.GetGuid(0), Proveedor: l.IsDBNull(1) ? null : l.GetString(1)), ct, ("@e", sesion.EmpresaId));
        if (filas.Count == 0 || string.Equals(filas[0].Proveedor, ClaveCfdiExpress, StringComparison.Ordinal))
        {
            return;
        }

        var emisor = filas[0];
        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            "UPDATE fis_emisor SET proveedor = @p, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e",
            ct, [.. Utiles.Origen(sesion, ahora), ("@p", ClaveCfdiExpress), ("@id", emisor.Id), ("@e", sesion.EmpresaId)]);
        await registro.BitacoraAsync(
            "fis_emisor", emisor.Id, "proveedor", new Dictionary<string, object?> { ["proveedor"] = emisor.Proveedor }, new Dictionary<string, object?> { ["proveedor"] = ClaveCfdiExpress }, ct);
    }

    public async Task<Resultado<ResultadoDeLaPruebaDto>> ProbarAsync(SesionActual sesion, PeticionDePrueba datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        if (!AmbientesFiscales.EsElegible(datos.Ambiente))
        {
            return Resultado.Fallo<ResultadoDeLaPruebaDto>(ErroresFiscales.DatoInvalido("ambiente", "Debe ser pruebas o produccion."));
        }

        var adaptador = proveedores.FirstOrDefault(x => string.Equals(x.Clave, ClaveCfdiExpress, StringComparison.Ordinal));
        if (adaptador is null)
        {
            return Resultado.Fallo<ResultadoDeLaPruebaDto>(ErroresFiscales.ProveedorNoConfigurado());
        }

        var guardada = await credenciales.EstadoAsync(sesion.EmpresaId, ClaveCfdiExpress, datos.Ambiente!, cancelacion);
        (string resultado, string mensaje) = ("noSeSabe", "No hay credencial guardada para ese ambiente: guárdela antes de probar.");
        if (guardada is not null)
        {
            // Se prueba la credencial de la empresa de la sesión, no la única guardada (IT-592).
            using var empresa = CfdiExpress.EmpresaDeLaLlamada.Fijar(sesion.EmpresaId);
            (resultado, mensaje) = Traducir(await new ProveedorProtegido(adaptador).ProbarAsync(cancelacion));
        }

        if (guardada is not null)
        {
            var registrada = await operacion.EjecutarAsync(
                async ct =>
                {
                    await registro.BitacoraAsync(
                        "fis_credencial", guardada.Id, "probar", null,
                        new Dictionary<string, object?> { ["proveedor"] = ClaveCfdiExpress, ["ambiente"] = datos.Ambiente, ["resultado"] = resultado }, ct);
                    return Resultado.Correcto();
                },
                cancelacion);
            if (!registrada.EsCorrecto)
            {
                return Resultado.Fallo<ResultadoDeLaPruebaDto>(registrada.Error!);
            }
        }

        return Resultado.Correcto(new ResultadoDeLaPruebaDto(resultado, mensaje));
    }

    /// <summary>Por qué no vale la llave, sin repetirla; nulo si vale. El prefijo debe corresponder al ambiente (R7).</summary>
    public static string? Validar(string? llave, string ambiente)
    {
        if (string.IsNullOrEmpty(llave))
        {
            return "falta llaveApi";
        }

        var prefijo = string.Equals(ambiente, AmbientesFiscales.Produccion, StringComparison.Ordinal) ? PrefijoDeProduccion : PrefijoDePruebas;
        if (!llave.StartsWith(prefijo, StringComparison.Ordinal) || llave.Length == prefijo.Length)
        {
            return $"la llave del ambiente {ambiente} empieza con {prefijo}";
        }

        return llave.Length > LargoMaximoDeLlave || !llave.All(c => c is > ' ' and < (char)127) ? "la llave tiene caracteres o largo no válidos" : null;
    }

    // Texto fijo: el motivo del adaptador no sale en la respuesta, así una falla de transporte no puede arrastrar nada de la petición.
    private static (string, string) Traducir(ResultadoDePrueba r) => r switch
    {
        ResultadoDePrueba.Correcta => ("correcta", "El proveedor respondió a la prueba. Esto todavía no confirma que sea la llave guardada ni su ambiente."),
        ResultadoDePrueba.CuentaDetenida => ("cuentaDetenida", "El proveedor rechazó la cuenta: revise la llave o el estado de la cuenta en su tablero."),
        _ => ("noSeSabe", "No se pudo saber: el proveedor no respondió como se esperaba. Intente de nuevo."),
    };
}
