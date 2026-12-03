using System.Text.Json.Serialization;
using Plataforma.Automotriz.Contratos;
using Plataforma.Automotriz.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

public sealed record AdvertenciaDto(string Codigo);

public sealed record VehiculoDeUnidadDto(
    Guid UnidadId,
    Guid? ConfiguracionId,
    DescripcionDeConfiguracionDto? Configuracion,
    string? NumeroSerie,
    string? Placa,
    int Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AdvertenciaDto>? Advertencias = null);

/// <summary>Cuerpo del cambio. Un campo ausente no cambia y <c>null</c> lo borra. Sin <c>version</c> (o con 0) crea los datos de vehículo de la unidad.</summary>
public sealed record DatosDeVehiculoDeUnidad(Guid? ConfiguracionId, string? NumeroSerie, string? Placa, int? Version, [property: JsonIgnore] IReadOnlySet<string>? Presentes = null);

public sealed record ResultadoDeVehiculo(VehiculoDeUnidadDto Vehiculo, bool Creado);

/// <summary>
/// Datos de vehículo de una unidad de TER, con la misma llave (SPEC-AUT-001 §5.1; FR-AUT-011; DEC-054). La unidad se pide a TER por su contrato. La serie y la placa no
/// son obligatorias (DEC-127), se guardan en mayúsculas y sin espacios, y la serie no se decodifica: si no tiene el formato de 17 caracteres solo se avisa (DEC-123).
/// </summary>
public sealed class AdministrarVehiculoDeUnidad(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IUnidades unidades)
{
    private const int LongitudSerie = 50;
    private const int LongitudPlaca = 20;

    private sealed record Actual(Guid? ConfiguracionId, string? NumeroSerie, string? Placa, int Version);

    public async Task<Resultado<VehiculoDeUnidadDto>> ObtenerAsync(SesionActual sesion, Guid unidadId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await unidades.ObtenerAsync(sesion.EmpresaId, unidadId, cancelacion) is null)
        {
            return Resultado.Fallo<VehiculoDeUnidadDto>(ErroresAutomotriz.NoExiste("Unidad"));
        }

        return Resultado.Correcto(await LeerAsync(sesion.EmpresaId, unidadId, false, cancelacion));
    }

    public Task<Resultado<ResultadoDeVehiculo>> GuardarAsync(SesionActual sesion, Guid unidadId, DatosDeVehiculoDeUnidad datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var unidad = await unidades.ObtenerAsync(sesion.EmpresaId, unidadId, ct);
                if (unidad is null)
                {
                    return Resultado.Fallo<ResultadoDeVehiculo>(ErroresAutomotriz.NoExiste("Unidad"));
                }

                if (unidad.Estado == "baja")
                {
                    return Resultado.Fallo<ResultadoDeVehiculo>(ErroresAutomotriz.UnidadDeBaja());
                }

                var actual = await sql.PrimeroAsync(
                    "SELECT configuracion_id, numero_serie, placa, version FROM aut_unidad_vehiculo WHERE id = @un AND empresa_id = @e FOR UPDATE",
                    l => new Actual(Lectura.GuidONulo(l, 0), Lectura.TextoONulo(l, 1), Lectura.TextoONulo(l, 2), l.GetInt32(3)), ct, ("@un", unidadId), ("@e", sesion.EmpresaId));
                var crea = datos.Version is null or 0;
                if ((crea && actual is not null) || (!crea && actual is null) || (!crea && actual!.Version != datos.Version))
                {
                    return Resultado.Fallo<ResultadoDeVehiculo>(ErroresAutomotriz.VersionObsoleta("Vehículo de la unidad"));
                }

                var errores = new List<DetalleError>();
                var configuracionId = Utiles.Presente(datos.Presentes, "configuracionId") ? (datos.ConfiguracionId == Guid.Empty ? null : datos.ConfiguracionId) : actual?.ConfiguracionId;
                var serie = Utiles.Presente(datos.Presentes, "numeroSerie") ? IdentificadoresDeVehiculo.Limpiar(datos.NumeroSerie) : actual?.NumeroSerie;
                var placa = Utiles.Presente(datos.Presentes, "placa") ? IdentificadoresDeVehiculo.Limpiar(datos.Placa) : actual?.Placa;
                if (serie is { Length: > LongitudSerie } || serie?.Any(char.IsControl) == true)
                {
                    errores.Add(new DetalleError("numeroSerie", $"No puede pasar de {LongitudSerie} caracteres ni llevar caracteres de control."));
                }

                if (placa is { Length: > LongitudPlaca } || placa?.Any(char.IsControl) == true)
                {
                    errores.Add(new DetalleError("placa", $"No puede pasar de {LongitudPlaca} caracteres ni llevar caracteres de control."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ResultadoDeVehiculo>(ErroresAutomotriz.DatosInvalidos(errores));
                }

                if (configuracionId is { } cfg
                    && await sql.ContarAsync($"SELECT COUNT(*) FROM aut_configuracion c WHERE c.id = @i AND {SqlDeAutomotriz.Visible("c")}", ct, ("@i", cfg), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<ResultadoDeVehiculo>(ErroresAutomotriz.UnidadSinConfiguracion());
                }

                if (serie is not null && await OtraConSerieAsync(sesion.EmpresaId, unidadId, serie, ct) is { } otra)
                {
                    return Resultado.Fallo<ResultadoDeVehiculo>(ErroresAutomotriz.UnidadSerieRepetida(otra));
                }

                try
                {
                    _ = crea
                        ? await sql.EjecutarAsync(
                            "INSERT INTO aut_unidad_vehiculo (id, empresa_id, configuracion_id, numero_serie, placa, " + Utiles.ColumnasDeCreacion + $") VALUES (@un, @e, @c, @s, @p, {Utiles.ValoresDeCreacion})",
                            ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@un", unidadId), ("@e", sesion.EmpresaId), ("@c", configuracionId), ("@s", serie), ("@p", placa)))
                        : await sql.EjecutarAsync(
                            $"UPDATE aut_unidad_vehiculo SET configuracion_id = @c, numero_serie = @s, placa = @p, {Utiles.AsignacionDeCambio} WHERE id = @un AND empresa_id = @e",
                            ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@un", unidadId), ("@e", sesion.EmpresaId), ("@c", configuracionId), ("@s", serie), ("@p", placa)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ResultadoDeVehiculo>(
                        serie is not null && await OtraConSerieAsync(sesion.EmpresaId, unidadId, serie, ct) is { } dueña
                            ? ErroresAutomotriz.UnidadSerieRepetida(dueña)
                            : ErroresAutomotriz.VersionObsoleta("Vehículo de la unidad"));
                }

                var guardado = await LeerAsync(sesion.EmpresaId, unidadId, false, ct);
                var antes = new Dictionary<string, object?> { ["configuracionId"] = actual?.ConfiguracionId, ["numeroSerie"] = actual?.NumeroSerie, ["placa"] = actual?.Placa };
                var despues = new Dictionary<string, object?> { ["configuracionId"] = guardado.ConfiguracionId, ["numeroSerie"] = guardado.NumeroSerie, ["placa"] = guardado.Placa };
                if (crea)
                {
                    await registro.BitacoraAsync("aut_unidad_vehiculo", unidadId, "alta", null, despues, ct);
                }
                else
                {
                    var (a, d) = RegistroDeCambios.Diferencia(antes, despues);
                    await registro.BitacoraAsync("aut_unidad_vehiculo", unidadId, "cambio", a, d, ct);
                }

                await registro.EventoAsync(sesion, EventosDeAutomotriz.UnidadVehiculoActualizado, new { unidadId, guardado.ConfiguracionId, guardado.NumeroSerie, guardado.Placa }, ct);
                var aviso = serie is not null && !IdentificadoresDeVehiculo.TieneFormatoEstandar(serie) ? new List<AdvertenciaDto> { new(ErroresAutomotriz.UnidadSerieNoEstandar) } : null;
                return Resultado.Correcto(new ResultadoDeVehiculo(guardado with { Advertencias = aviso }, crea));
            },
            cancelacion);
    }

    private async Task<Guid?> OtraConSerieAsync(Guid empresaId, Guid unidadId, string serie, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT v.id FROM aut_unidad_vehiculo v WHERE v.empresa_id = @e AND v.numero_serie = @s AND v.id <> @un LIMIT 1", l => (Guid?)l.GetGuid(0), ct,
            ("@e", empresaId), ("@s", serie), ("@un", unidadId))) is { Count: > 0 } r ? r[0] : null;

    private async Task<VehiculoDeUnidadDto> LeerAsync(Guid empresaId, Guid unidadId, bool bloquear, CancellationToken ct)
    {
        var fila = await sql.PrimeroAsync(
            "SELECT v.configuracion_id, v.numero_serie, v.placa, v.version, mv.nombre, mo.nombre, c.anio, c.motor, c.region FROM aut_unidad_vehiculo v "
            + "LEFT JOIN aut_configuracion c ON c.id = v.configuracion_id LEFT JOIN aut_modelo_vehiculo mo ON mo.id = c.modelo_id LEFT JOIN aut_marca_vehiculo mv ON mv.id = mo.marca_id "
            + "WHERE v.id = @un AND v.empresa_id = @e" + (bloquear ? " FOR UPDATE OF v" : string.Empty),
            l => new VehiculoDeUnidadDto(
                unidadId, Lectura.GuidONulo(l, 0),
                l.IsDBNull(4) ? null : new DescripcionDeConfiguracionDto(l.GetString(4), l.GetString(5), l.GetInt32(6), Lectura.TextoONulo(l, 7), l.GetString(8)),
                Lectura.TextoONulo(l, 1), Lectura.TextoONulo(l, 2), l.GetInt32(3)),
            ct, ("@un", unidadId), ("@e", empresaId));
        return fila ?? new VehiculoDeUnidadDto(unidadId, null, null, null, null, 0);
    }
}
