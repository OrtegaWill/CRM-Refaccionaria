using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Fiscal.Aplicacion;

/// <summary>Reglas del RFC según el esquema del SAT (<c>tdCFDI.xsd</c>, <c>t_RFC</c>, <c>t_RFC_PM</c> y <c>t_RFC_PF</c>; SPEC-FIS-001 §2, S2).</summary>
public static partial class ReglasDeRfc
{
    /// <summary>Los dos RFC genéricos (regla 2.7.1.23 de la RMF, S8). No son de un receptor concreto.</summary>
    public static IReadOnlyList<string> Genericos { get; } = ["XAXX010101000", "XEXX010101000"];

    [System.Text.RegularExpressions.GeneratedRegex("^[A-Z&Ñ]{3,4}[0-9]{2}(0[1-9]|1[012])(0[1-9]|[12][0-9]|3[01])[A-Z0-9]{2}[0-9A]$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex Patron();

    public static string Normalizar(string? rfc) => (rfc ?? string.Empty).Trim().ToUpperInvariant();

    public static bool TieneFormato(string rfc) => Patron().IsMatch(rfc);

    /// <summary>12 caracteres es persona moral y 13 persona física (<c>t_RFC_PM</c> y <c>t_RFC_PF</c>).</summary>
    public static bool EsMoral(string rfc) => rfc.Length == 12;

    public static bool EsGenerico(string rfc) => Genericos.Contains(rfc, StringComparer.Ordinal);
}

public sealed record EmisorDto(string Rfc, string Nombre, string RegimenFiscal, string Ambiente, string? Proveedor, bool ColaDetenida, string? ColaMotivo, int Version)
{
    /// <summary>Por ambiente: si hay credencial del proveedor y desde cuándo (SPEC-FIS-002 §5.2). Nunca la llave.</summary>
    public IReadOnlyList<CredencialConfiguradaDto> Credenciales { get; init; } = [];
}

public sealed record CredencialConfiguradaDto(string Proveedor, string Ambiente, bool Configurada, DateTimeOffset? ActualizadaEn, string? EmisorEnProveedor = null);

public sealed record SucursalFiscalDto(string CodigoPostal, string ZonaHoraria, int Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeEmisor(string? Rfc, string? Nombre, string? RegimenFiscal, string? Ambiente, int? Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeSucursalFiscal(string? CodigoPostal, string? ZonaHoraria, int? Version);

public sealed record CondicionDeCola(bool Detenida, string? Motivo, int Pendientes, int PorConfirmar, DateTimeOffset? MasAntiguaEn);

public sealed record Preparacion(bool Lista, IReadOnlyList<Faltante> Faltantes, string? Ambiente, string? Proveedor, DateTimeOffset? CertificadoVence, CondicionDeCola Cola)
{
    /// <summary>Avisos que no impiden facturar: el plazo de la global (punto 12), la cola y el certificado (puntos 8 y 14). Cada uno con sus propios campos.</summary>
    public IReadOnlyList<object> Avisos { get; init; } = [];

    /// <summary><c>fis.certificado_alerta_dias</c> (nunca menor que 30); nulo si no hay un entero.</summary>
    public int? CertificadoAlertaDias { get; init; }
}

/// <summary>
/// Emisor (de la empresa), sucursal fiscal y preparación (SPEC-FIS-001 §6.1 puntos 5 y 6). El régimen debe estar en el catálogo vigente y el código postal en <c>c_CodigoPostal</c>; sin
/// catálogos cargados no se guarda y el error dice qué falta.
/// </summary>
public sealed class AdministrarEmisor(
    IConexionOperacion operacion, ComandosSql sql, RegistroFiscal registro, IReloj reloj, IGeneradorIdentificador identificadores, ApoyoFiscal apoyo, ConsultaDeCatalogos catalogos, ProtectorDeSecretos protector,
    IEnumerable<Proveedores.IProveedorTimbrado> proveedores)
{
    private const string ColumnasEmisor = "rfc, nombre, regimen_fiscal, ambiente, proveedor, cola_detenida, cola_motivo, version";

    public async Task<Resultado<EmisorDto>> ObtenerAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var fila = await CargarEmisorAsync(empresaId, bloquear: false, cancelacion);
        return fila is null ? Resultado.Fallo<EmisorDto>(ErroresFiscales.NoExiste("Emisor")) : Resultado.Correcto(fila);
    }

    public Task<Resultado<EmisorDto>> GuardarAsync(SesionActual sesion, PeticionDeEmisor datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var rfc = ReglasDeRfc.Normalizar(datos.Rfc);
                if (!ReglasDeRfc.TieneFormato(rfc))
                {
                    errores.Add(new DetalleError("rfc", "No tiene el formato de RFC del SAT."));
                }

                var nombre = (datos.Nombre ?? string.Empty).Trim();
                if (nombre.Length == 0 || nombre.Length > 300)
                {
                    errores.Add(new DetalleError("nombre", "Es obligatorio y mide 300 caracteres como máximo."));
                }

                if (string.IsNullOrWhiteSpace(datos.RegimenFiscal))
                {
                    errores.Add(new DetalleError("regimenFiscal", "Es obligatorio."));
                }

                // Candado 4 del simulador (punto 8): «simulado» no se elige en pantalla ni por parámetro.
                if (!Proveedores.AmbientesFiscales.EsElegible(datos.Ambiente))
                {
                    errores.Add(new DetalleError("ambiente", "Debe ser pruebas o produccion."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<EmisorDto>(ErroresFiscales.DatosInvalidos(errores));
                }

                var version = await apoyo.CatalogoVigenteAsync(ct);
                if (!version.EsCorrecto)
                {
                    return Resultado.Fallo<EmisorDto>(version.Error!);
                }

                var hoy = await apoyo.HoyAsync(ct);
                var regimen = datos.RegimenFiscal!.Trim();
                if ((await catalogos.EvaluarUnaAsync(version.Valor.Id, CatalogosDelSat.RegimenFiscal, regimen, hoy, ct)).Estado != EstadoDeClave.Vigente)
                {
                    return Resultado.Fallo<EmisorDto>(ErroresFiscales.DatoInvalido("regimenFiscal", "No está vigente en el catálogo c_RegimenFiscal."));
                }

                var anterior = await CargarEmisorAsync(sesion.EmpresaId, bloquear: true, ct);
                var ahora = Utiles.Truncar(reloj.Ahora);
                if (anterior is null)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO fis_emisor (id, empresa_id, rfc, nombre, regimen_fiscal, ambiente, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @rfc, @nombre, @regimen, @ambiente, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@rfc", rfc), ("@nombre", nombre), ("@regimen", regimen), ("@ambiente", datos.Ambiente)]);
                }
                else
                {
                    if (datos.Version is null)
                    {
                        return Resultado.Fallo<EmisorDto>(ErroresFiscales.DatoInvalido("version", "Es obligatoria al corregir el emisor."));
                    }

                    if (datos.Version != anterior.Version)
                    {
                        return Resultado.Fallo<EmisorDto>(ErroresFiscales.VersionObsoleta("Emisor"));
                    }

                    if (rfc != anterior.Rfc && await sql.ContarAsync("SELECT COUNT(*) FROM fis_certificado WHERE empresa_id = @e AND estado = 'activo'", ct, ("@e", sesion.EmpresaId)) > 0)
                    {
                        return Resultado.Fallo<EmisorDto>(ErroresFiscales.CertificadoDeOtroRfc());
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE fis_emisor SET rfc = @rfc, nombre = @nombre, regimen_fiscal = @regimen, ambiente = @ambiente, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE empresa_id = @e",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@e", sesion.EmpresaId), ("@rfc", rfc), ("@nombre", nombre), ("@regimen", regimen), ("@ambiente", datos.Ambiente)]);
                }

                var guardado = (await CargarEmisorAsync(sesion.EmpresaId, bloquear: false, ct))!;
                await registro.BitacoraAsync(
                    "fis_emisor", sesion.EmpresaId, anterior is null ? "alta" : "cambio",
                    anterior is null ? null : new Dictionary<string, object?> { ["rfc"] = anterior.Rfc, ["regimenFiscal"] = anterior.RegimenFiscal, ["ambiente"] = anterior.Ambiente },
                    new Dictionary<string, object?> { ["rfc"] = guardado.Rfc, ["regimenFiscal"] = guardado.RegimenFiscal, ["ambiente"] = guardado.Ambiente }, ct);
                return Resultado.Correcto(guardado);
            },
            cancelacion);
    }

    /// <summary>
    /// <c>POST /cola/reanudar</c> (punto 8, «Avisos»): quita la detención de la cola de la empresa después de corregir la causa. Con la versión del emisor; si la cola no está detenida no escribe y
    /// responde el emisor como está. Bitácora con el motivo que tenía. Todo se valida antes de escribir (L56).
    /// </summary>
    public Task<Resultado<EmisorDto>> ReanudarColaAsync(SesionActual sesion, int? version, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (version is null)
                {
                    return Resultado.Fallo<EmisorDto>(ErroresFiscales.DatoInvalido("version", "Es obligatoria: la del emisor."));
                }

                var anterior = await CargarEmisorAsync(sesion.EmpresaId, bloquear: true, ct);
                if (anterior is null)
                {
                    return Resultado.Fallo<EmisorDto>(ErroresFiscales.NoExiste("Emisor"));
                }

                if (anterior.Version != version)
                {
                    return Resultado.Fallo<EmisorDto>(ErroresFiscales.VersionObsoleta("Emisor"));
                }

                if (!anterior.ColaDetenida)
                {
                    return Resultado.Correcto(anterior);
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "UPDATE fis_emisor SET cola_detenida = 0, cola_motivo = NULL, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE empresa_id = @e AND cola_detenida = 1",
                    ct, [.. Utiles.Origen(sesion, ahora), ("@e", sesion.EmpresaId)]);
                var guardado = (await CargarEmisorAsync(sesion.EmpresaId, bloquear: false, ct))!;
                await registro.BitacoraAsync(
                    "fis_emisor", sesion.EmpresaId, "reanudarCola",
                    new Dictionary<string, object?> { ["colaDetenida"] = true, ["colaMotivo"] = anterior.ColaMotivo },
                    new Dictionary<string, object?> { ["colaDetenida"] = false }, ct);
                return Resultado.Correcto(guardado);
            },
            cancelacion);
    }

    public async Task<Resultado<SucursalFiscalDto>> ObtenerSucursalAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var fila = await CargarSucursalAsync(sesion, bloquear: false, cancelacion);
        return fila is null ? Resultado.Fallo<SucursalFiscalDto>(ErroresFiscales.NoExiste("Sucursal fiscal")) : Resultado.Correcto(fila);
    }

    public Task<Resultado<SucursalFiscalDto>> GuardarSucursalAsync(SesionActual sesion, PeticionDeSucursalFiscal datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var cp = (datos.CodigoPostal ?? string.Empty).Trim();
                if (cp.Length != 5 || !cp.All(char.IsAsciiDigit))
                {
                    errores.Add(new DetalleError("codigoPostal", "Son cinco dígitos."));
                }

                var zona = (datos.ZonaHoraria ?? string.Empty).Trim();
                if (ZonasHorarias.Buscar(zona) is null)
                {
                    errores.Add(new DetalleError("zonaHoraria", "No es una zona horaria conocida."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<SucursalFiscalDto>(ErroresFiscales.DatosInvalidos(errores));
                }

                var version = await apoyo.CatalogoVigenteAsync(ct);
                if (!version.EsCorrecto)
                {
                    return Resultado.Fallo<SucursalFiscalDto>(version.Error!);
                }

                if ((await catalogos.EvaluarUnaAsync(version.Valor.Id, CatalogosDelSat.CodigoPostal, cp, await apoyo.HoyAsync(ct), ct)).Estado != EstadoDeClave.Vigente)
                {
                    return Resultado.Fallo<SucursalFiscalDto>(ErroresFiscales.DatoInvalido("codigoPostal", "No está vigente en el catálogo c_CodigoPostal."));
                }

                var anterior = await CargarSucursalAsync(sesion, bloquear: true, ct);
                var ahora = Utiles.Truncar(reloj.Ahora);
                if (anterior is null)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO fis_sucursal (id, empresa_id, sucursal_id, codigo_postal, zona_horaria, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @s, @cp, @zona, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@cp", cp), ("@zona", zona)]);
                }
                else
                {
                    if (datos.Version is null)
                    {
                        return Resultado.Fallo<SucursalFiscalDto>(ErroresFiscales.DatoInvalido("version", "Es obligatoria al corregir la sucursal fiscal."));
                    }

                    if (datos.Version != anterior.Version)
                    {
                        return Resultado.Fallo<SucursalFiscalDto>(ErroresFiscales.VersionObsoleta("Sucursal fiscal"));
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE fis_sucursal SET codigo_postal = @cp, zona_horaria = @zona, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE empresa_id = @e AND sucursal_id = @s",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@cp", cp), ("@zona", zona)]);
                }

                var guardada = (await CargarSucursalAsync(sesion, bloquear: false, ct))!;
                await registro.BitacoraAsync(
                    "fis_sucursal", sesion.SucursalId, anterior is null ? "alta" : "cambio",
                    anterior is null ? null : new Dictionary<string, object?> { ["codigoPostal"] = anterior.CodigoPostal, ["zonaHoraria"] = anterior.ZonaHoraria },
                    new Dictionary<string, object?> { ["codigoPostal"] = guardada.CodigoPostal, ["zonaHoraria"] = guardada.ZonaHoraria }, ct);
                return Resultado.Correcto(guardada);
            },
            cancelacion);
    }

    /// <summary>
    /// ¿Se puede facturar? Dice qué falta, sin secretos (punto 6). La detención de la cola es de la empresa y sus cuentas, de la sucursal. <c>proveedor</c> espera al
    /// proveedor de timbrado [PAC]; <c>formasPago</c> e <c>impuestos</c>, a las correspondencias del contador.
    /// </summary>
    public async Task<Preparacion> PrepararAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var faltantes = new List<Faltante>();
        var emisor = await CargarEmisorAsync(sesion.EmpresaId, bloquear: false, cancelacion);
        if (emisor is null)
        {
            faltantes.Add(new Faltante("emisor", "Capture el emisor."));
        }

        if (await CargarSucursalAsync(sesion, bloquear: false, cancelacion) is null)
        {
            faltantes.Add(new Faltante("lugarExpedicion", "Capture el código postal y la zona horaria de la sucursal fiscal."));
        }

        var vigentes = await sql.ListarAsync(
            "SELECT vigente_hasta FROM fis_certificado WHERE empresa_id = @e AND estado = 'activo' AND vigente_hasta >= @ahora", l => (DateTimeOffset?)Utiles.Fecha(l, 0), cancelacion,
            ("@e", sesion.EmpresaId), ("@ahora", Utiles.Truncar(reloj.Ahora)));
        var vence = vigentes.Count > 0 ? vigentes[0] : null;

        // Cuando sella el proveedor, el CSD vive en él y no se pide certificado local (IT-594); la llave maestra sigue haciendo falta para la credencial del proveedor.
        var sellaElProveedor = emisor?.Proveedor is { } clave && proveedores.FirstOrDefault(x => string.Equals(x.Clave, clave, StringComparison.Ordinal)) is { Capacidades.SellaElEmisor: false };
        if ((vence is null && !sellaElProveedor) || !protector.Disponible)
        {
            faltantes.Add(new Faltante("certificado", "Cargue un certificado de sello vigente y verifique la llave maestra de la instalación."));
        }

        if (emisor?.Proveedor is null)
        {
            faltantes.Add(new Faltante("proveedor", "Falta configurar el proveedor de timbrado."));
        }

        if (await apoyo.CatalogoVigenteAsync(cancelacion) is { EsCorrecto: false })
        {
            faltantes.Add(new Faltante("catalogos", "Cargue los catálogos del SAT."));
        }

        if (await sql.ContarAsync("SELECT COUNT(*) FROM fis_forma_pago WHERE empresa_id = @e", cancelacion, ("@e", sesion.EmpresaId)) == 0)
        {
            faltantes.Add(new Faltante("formasPago", "Falta la correspondencia de las formas de pago con las del SAT."));
        }

        if (await sql.ContarAsync("SELECT COUNT(*) FROM fis_impuesto WHERE empresa_id = @e", cancelacion, ("@e", sesion.EmpresaId)) == 0)
        {
            faltantes.Add(new Faltante("impuestos", "Falta la correspondencia de los impuestos con los del SAT."));
        }

        var (pendientes, porConfirmar, masAntigua) = await Cola.AvisosDeCola.CuentasAsync(sql, sesion.EmpresaId, sesion.SucursalId, cancelacion);
        return new Preparacion(
            faltantes.Count == 0, faltantes, emisor?.Ambiente, emisor?.Proveedor, vence, new CondicionDeCola(emisor?.ColaDetenida ?? false, emisor?.ColaMotivo, pendientes, porConfirmar, masAntigua));
    }

    private async Task<EmisorDto?> CargarEmisorAsync(Guid empresaId, bool bloquear, CancellationToken cancelacion)
    {
        var emisor = Utiles.Primero(await sql.ListarAsync(
            $"SELECT {ColumnasEmisor} FROM fis_emisor WHERE empresa_id = @e" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new EmisorDto(l.GetString(0), l.GetString(1), l.GetString(2), l.GetString(3), Utiles.TextoONulo(l, 4), l.GetBoolean(5), Utiles.TextoONulo(l, 6), l.GetInt32(7)), cancelacion, ("@e", empresaId)));
        if (emisor is null)
        {
            return null;
        }

        // Solo la existencia, la fecha y el emisor en el proveedor (no secreto) de cada credencial: nunca columnas de contenido (SPEC-FIS-002 §5.2).
        var guardadas = await sql.ListarAsync(
            "SELECT ambiente, COALESCE(actualizado_en, creado_en), emisor_en_proveedor FROM fis_credencial WHERE empresa_id = @e AND proveedor = @p",
            l => Tuple.Create(l.GetString(0), Utiles.Fecha(l, 1), l.IsDBNull(2) ? null : l.GetString(2)), cancelacion, ("@e", empresaId), ("@p", Proveedores.AdministrarProveedor.ClaveCfdiExpress));
        return emisor with
        {
            Credenciales = [.. new[] { Proveedores.AmbientesFiscales.Pruebas, Proveedores.AmbientesFiscales.Produccion }.Select(a =>
            {
                var fila = guardadas.FirstOrDefault(g => g.Item1 == a);
                return new CredencialConfiguradaDto(Proveedores.AdministrarProveedor.ClaveCfdiExpress, a, fila is not null, fila?.Item2, fila?.Item3);
            })],
        };
    }

    private async Task<SucursalFiscalDto?> CargarSucursalAsync(SesionActual sesion, bool bloquear, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            "SELECT codigo_postal, zona_horaria, version FROM fis_sucursal WHERE empresa_id = @e AND sucursal_id = @s" + (bloquear ? " FOR UPDATE" : string.Empty),
            (DbDataReader l) => new SucursalFiscalDto(l.GetString(0), l.GetString(1), l.GetInt32(2)), cancelacion, ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
}
