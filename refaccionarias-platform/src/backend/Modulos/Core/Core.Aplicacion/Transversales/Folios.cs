using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>
/// Folios consecutivos por sucursal y tipo de documento (BR-CORE-006). Bloquea la fila de la serie con <c>SELECT … FOR UPDATE</c> dentro de
/// la transacción del documento: dos documentos de la misma sucursal y serie se asignan uno tras otro, y si la transacción se revierte el
/// número no se consume (no hay huecos generados por el sistema).
/// </summary>
public sealed class ServicioDeFolios(IConexionOperacion operacion, ComandosSql sql, SeriesDeSucursal seriesDeSucursal) : IFolios
{
    public async Task<Resultado<FolioAsignado>> SiguienteAsync(Guid sucursalId, string tipoDocumento, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tipoDocumento);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Un folio se asigna dentro de la transacción del documento (SPEC-CORE-002 §6.2).");
        }

        // Orden único de bloqueos: empresa y después serie. La serie que falta se crea antes de bloquear nada (CompletarAsync bloquea la empresa).
        if (SeriesDeFolio.SeCreaSola(tipoDocumento) && (await LeerAsync(sucursalId, tipoDocumento, false, cancelacion)).Count == 0)
        {
            // Los documentos internos de INV no esperan a que alguien configure la sucursal: la serie que falta se crea con la regla del prefijo (DEC-143).
            _ = await seriesDeSucursal.CompletarAsync(sucursalId, t => t == tipoDocumento, cancelacion);
        }

        var series = await LeerAsync(sucursalId, tipoDocumento, true, cancelacion);

        if (series is not [{ Activa: true } s])
        {
            return Resultado.Fallo<FolioAsignado>(ErroresTransversales.SerieNoDisponible(tipoDocumento));
        }

        _ = await sql.EjecutarAsync("UPDATE core_serie_folio SET siguiente = siguiente + 1, folios_emitidos = folios_emitidos + 1 WHERE id = @id", cancelacion, ("@id", s.Id));
        var texto = s.Prefijo + s.Siguiente.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(s.Longitud, '0');
        return Resultado.Correcto(new FolioAsignado(s.Prefijo, s.Siguiente, texto));
    }

    public async Task<Resultado<long>> AvanzarHastaAsync(Guid sucursalId, string tipoDocumento, long numeroUsado, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tipoDocumento);
        ArgumentOutOfRangeException.ThrowIfNegative(numeroUsado);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La serie de folios se avanza dentro de la transacción de la operación (SPEC-CORE-002 §6.2).");
        }

        // Mismo orden de bloqueos que SiguienteAsync: la serie que falta se crea antes de bloquear nada y después se bloquea la serie.
        if (SeriesDeFolio.SeCreaSola(tipoDocumento) && (await LeerAsync(sucursalId, tipoDocumento, false, cancelacion)).Count == 0)
        {
            _ = await seriesDeSucursal.CompletarAsync(sucursalId, t => t == tipoDocumento, cancelacion);
        }

        var series = await LeerAsync(sucursalId, tipoDocumento, true, cancelacion);
        if (series is not [{ Activa: true } s])
        {
            return Resultado.Fallo<long>(ErroresTransversales.SerieNoDisponible(tipoDocumento));
        }

        var destino = numeroUsado + 1;
        if (destino <= s.Siguiente)
        {
            return Resultado.Correcto(s.Siguiente);
        }

        _ = await sql.EjecutarAsync("UPDATE core_serie_folio SET siguiente = @n WHERE id = @id AND siguiente < @n", cancelacion, ("@n", destino), ("@id", s.Id));
        return Resultado.Correcto(destino);
    }

    private Task<IReadOnlyList<(Guid Id, string Prefijo, long Siguiente, int Longitud, bool Activa)>> LeerAsync(Guid sucursalId, string tipoDocumento, bool bloquear, CancellationToken cancelacion) =>
        sql.ListarAsync(
            "SELECT id, prefijo, siguiente, longitud, activa FROM core_serie_folio WHERE sucursal_id = @s AND tipo_documento = @t" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => (Id: l.GetGuid(0), Prefijo: l.GetString(1), Siguiente: l.GetInt64(2), Longitud: l.GetInt32(3), Activa: l.GetBoolean(4)),
            cancelacion,
            ("@s", sucursalId),
            ("@t", tipoDocumento));
}

public sealed record SerieDto(Guid Id, Guid SucursalId, string TipoDocumento, string Prefijo, long Siguiente, int Longitud, bool Activa, int Version, long FoliosEmitidos = 0);

public sealed record DatosDeSerieNueva(string? TipoDocumento, string? Prefijo, long? Siguiente, int? Longitud);

public sealed record CambioDeSerie(string? Prefijo, int? Longitud, bool? Activa, long? Siguiente, int? Version);

/// <summary>Altas, cambios y consultas de las series de la sucursal de la sesión (SPEC-CORE-002 §5.1). Cada cambio queda en la bitácora.</summary>
public sealed class AdministrarSeries(
    IConexionOperacion operacion, ComandosSql sql, IContextoOperacion contexto, IReloj reloj, IGeneradorIdentificador identificadores, IBitacora bitacora)
{
    private const string Columnas = "id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, activa, version, folios_emitidos";

    private static SerieDto Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetInt64(4), l.GetInt32(5), l.GetBoolean(6), l.GetInt32(7), l.GetInt64(8));

    public async Task<PaginaDeDatos<SerieDto>> ListarAsync(string? tipoDocumento, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var tipo = string.IsNullOrWhiteSpace(tipoDocumento) ? null : tipoDocumento;
        var total = (int)await sql.ContarAsync(
            "SELECT COUNT(*) FROM core_serie_folio WHERE sucursal_id = @s AND (@t IS NULL OR tipo_documento = @t)", cancelacion, ("@s", sesion.SucursalId), ("@t", tipo));
        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM core_serie_folio WHERE sucursal_id = @s AND (@t IS NULL OR tipo_documento = @t) ORDER BY tipo_documento LIMIT @n OFFSET @o",
            Mapa,
            cancelacion,
            ("@s", sesion.SucursalId),
            ("@t", tipo),
            ("@n", pagina.Tamano),
            ("@o", pagina.Saltar));
        return new PaginaDeDatos<SerieDto>(filas, pagina.Pagina, pagina.Tamano, total);
    }

    public Task<Resultado<SerieDto>> CrearAsync(DatosDeSerieNueva datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var tipo = datos.TipoDocumento?.Trim() ?? string.Empty;
                if (tipo.Length is 0 or > 60)
                {
                    errores.Add(new DetalleError("tipoDocumento", "Es obligatorio, de 1 a 60 caracteres."));
                }

                var prefijo = datos.Prefijo?.Trim() ?? string.Empty;
                if (SeriesDeFolio.MotivoDeRechazo(prefijo) is { } motivoDelPrefijo)
                {
                    errores.Add(new DetalleError("prefijo", motivoDelPrefijo));
                }

                if (datos.Siguiente is null or < 1)
                {
                    errores.Add(new DetalleError("siguiente", "Debe ser 1 o más."));
                }

                if (datos.Longitud is null or < 1 or > 18)
                {
                    errores.Add(new DetalleError("longitud", "Debe estar entre 1 y 18."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<SerieDto>(ErroresCore.DatosInvalidos(errores));
                }

                var sesion = contexto.SesionRequerida;
                await BloquearEmpresaAsync(sesion.EmpresaId, ct);
                if (await PrefijoDeOtraAsync(sesion.EmpresaId, prefijo, null, ct))
                {
                    return Resultado.Fallo<SerieDto>(ErroresTransversales.SeriePrefijoRepetido());
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, folios_emitidos, activa, creado_en, creado_por, dispositivo_id, version) "
                        + "VALUES (@id, @e, @s, @t, @p, @sig, @l, 0, 1, @ahora, @u, @d, 1)",
                        ct,
                        ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", tipo), ("@p", prefijo), ("@sig", datos.Siguiente), ("@l", datos.Longitud),
                        ("@ahora", reloj.Ahora), ("@u", sesion.UsuarioId), ("@d", sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId));
                }
                catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
                {
                    return Resultado.Fallo<SerieDto>(ErroresTransversales.SerieRepetida());
                }

                var creada = new SerieDto(id, sesion.SucursalId, tipo, prefijo, datos.Siguiente!.Value, datos.Longitud!.Value, true, 1, 0);
                await bitacora.RegistrarAsync(new EntradaDeBitacora("serie", id, "alta", null, Valores(creada)), ct);
                return Resultado.Correcto(creada);
            },
            cancelacion);
    }

    public Task<Resultado<SerieDto>> EditarAsync(Guid id, CambioDeSerie cambio, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cambio);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var sesion = contexto.SesionRequerida;
                var actual = await sql.PrimeroAsync(
                    $"SELECT {Columnas} FROM core_serie_folio WHERE id = @id AND sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@s", sesion.SucursalId));
                if (actual is null)
                {
                    return Resultado.Fallo<SerieDto>(ErroresCore.NoExiste("Serie"));
                }

                if (cambio.Version != actual.Version)
                {
                    return Resultado.Fallo<SerieDto>(ErroresCore.VersionObsoleta("Serie"));
                }

                var errores = new List<DetalleError>();
                var cambiaPrefijo = cambio.Prefijo is not null && cambio.Prefijo.Trim() != actual.Prefijo;
                var cambiaLongitud = cambio.Longitud is { } l && l != actual.Longitud;
                if (cambiaPrefijo && SeriesDeFolio.MotivoDeRechazo(cambio.Prefijo) is { } motivoDelPrefijo)
                {
                    errores.Add(new DetalleError("prefijo", motivoDelPrefijo));
                }

                if (cambio.Longitud is < 1 or > 18)
                {
                    errores.Add(new DetalleError("longitud", "Debe estar entre 1 y 18."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<SerieDto>(ErroresCore.DatosInvalidos(errores));
                }

                // DEC-143: después del primer folio el prefijo y la longitud no cambian; antes, se pueden corregir.
                if ((cambiaPrefijo || cambiaLongitud) && actual.FoliosEmitidos > 0)
                {
                    return Resultado.Fallo<SerieDto>(ErroresTransversales.SerieConFolios());
                }

                if (cambiaPrefijo)
                {
                    // Orden de bloqueos: serie y después empresa, igual que la emisión de un folio (que bloquea su serie y luego toma la empresa en las llaves
                    // foráneas del documento). La creación de series bloquea la empresa y solo inserta filas nuevas: ninguna espera a una serie.
                    await BloquearEmpresaAsync(sesion.EmpresaId, ct);
                    if (await PrefijoDeOtraAsync(sesion.EmpresaId, cambio.Prefijo!.Trim(), id, ct))
                    {
                        return Resultado.Fallo<SerieDto>(ErroresTransversales.SeriePrefijoRepetido());
                    }
                }

                if (cambio.Siguiente is { } siguiente && siguiente <= actual.Siguiente)
                {
                    return Resultado.Fallo<SerieDto>(ErroresTransversales.SerieRetrocesoNoPermitido());
                }

                var nueva = actual with
                {
                    Prefijo = cambio.Prefijo?.Trim() ?? actual.Prefijo,
                    Longitud = cambio.Longitud ?? actual.Longitud,
                    Activa = cambio.Activa ?? actual.Activa,
                    Siguiente = cambio.Siguiente ?? actual.Siguiente,
                    Version = actual.Version + 1,
                };
                _ = await sql.EjecutarAsync(
                    "UPDATE core_serie_folio SET prefijo = @p, longitud = @l, activa = @a, siguiente = @sig, version = version + 1, actualizado_en = @ahora, actualizado_por = @u WHERE id = @id",
                    ct,
                    ("@p", nueva.Prefijo), ("@l", nueva.Longitud), ("@a", nueva.Activa), ("@sig", nueva.Siguiente), ("@ahora", reloj.Ahora), ("@u", sesion.UsuarioId), ("@id", id));
                await bitacora.RegistrarAsync(new EntradaDeBitacora("serie", id, "cambio", Valores(actual), Valores(nueva)), ct);
                return Resultado.Correcto(nueva);
            },
            cancelacion);
    }

    private async Task BloquearEmpresaAsync(Guid empresaId, CancellationToken ct) =>
        _ = await sql.ListarAsync("SELECT id FROM core_empresa WHERE id = @e FOR UPDATE", l => l.GetGuid(0), ct, ("@e", empresaId));

    private async Task<bool> PrefijoDeOtraAsync(Guid empresaId, string prefijo, Guid? exceptoId, CancellationToken ct) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM core_serie_folio WHERE empresa_id = @e AND prefijo = @p AND (@x IS NULL OR id <> @x)", ct, ("@e", empresaId), ("@p", prefijo), ("@x", exceptoId)) > 0;

    private static Dictionary<string, object?> Valores(SerieDto s) => new()
    {
        ["tipoDocumento"] = s.TipoDocumento,
        ["prefijo"] = s.Prefijo,
        ["siguiente"] = s.Siguiente,
        ["longitud"] = s.Longitud,
        ["activa"] = s.Activa,
    };
}
