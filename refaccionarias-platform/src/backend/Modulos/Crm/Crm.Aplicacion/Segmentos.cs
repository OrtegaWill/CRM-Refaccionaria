using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeSegmento(string? Nombre, JsonElement? Criterios);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeCambioDeSegmento(string? Nombre, JsonElement? Criterios, int? Version, [property: JsonIgnore] IReadOnlySet<string>? Presentes = null);

public sealed record SegmentoDto(Guid Id, string Nombre, JsonElement Criterios, DateTimeOffset CreadoEn, int Version);

/// <summary>La fila de <c>crm_segmento</c> tal como está guardada (criterios en su forma canónica). Es la foto completa del evento (DEC-139).</summary>
public sealed record FilaDeSegmento(
    Guid Id, Guid EmpresaId, string Nombre, string Criterios, DateTimeOffset CreadoEn, Guid CreadoPor, Guid? DispositivoId, DateTimeOffset? ActualizadoEn, Guid? ActualizadoPor, int Version)
{
    public JsonElement CriteriosJson() => JsonDocument.Parse(Criterios).RootElement.Clone();

    public SegmentoDto Dto() => new(Id, Nombre, CriteriosJson(), CreadoEn, Version);

    /// <summary>La foto del evento lleva los criterios como objeto, no como texto.</summary>
    public object Foto() => new { Id, EmpresaId, Nombre, Criterios = CriteriosJson(), CreadoEn, CreadoPor, DispositivoId, ActualizadoEn, ActualizadoPor, Version };
}

public sealed record TerceroDeSegmentoDto(Guid TerceroId, string Nombre, UltimaCompraDto? UltimaCompra);

internal static class LectorDeSegmentos
{
    public const string Columnas = "id, empresa_id, nombre, criterios, creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version";

    public static FilaDeSegmento Leer(DbDataReader l) => new(
        l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetString(3), Utiles.Fecha(l, 4), l.GetGuid(5), Utiles.GuidONulo(l, 6), Utiles.FechaONula(l, 7), Utiles.GuidONulo(l, 8), l.GetInt32(9));

    /// <summary>Siempre con empresa: un segmento de otra empresa no existe para quien pregunta (BR-CORE-001).</summary>
    public static async Task<FilaDeSegmento?> CargarAsync(ComandosSql sql, Guid empresaId, Guid id, bool bloquear, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_segmento WHERE id = @i AND empresa_id = @e" + (bloquear ? " FOR UPDATE" : string.Empty), Leer, cancelacion, ("@i", id), ("@e", empresaId)));
}

/// <summary>
/// Segmentos (SPEC-CRM-002 §5, §6 punto 6 y §9; US-CRM-012). Guardan criterios, no resultados. Son de la empresa de la sesión; escribir y leer exigen <c>crm.oportunidad.administrar</c>.
/// Alta y cambio: bitácora con el valor anterior y el nuevo, evento <c>crm.segmento.guardado</c> con la foto completa, ambos en la transacción; cambiar bloquea la fila y compara la versión.
/// </summary>
public sealed class AdministrarSegmentos(IConexionOperacion operacion, ComandosSql sql, RegistroDeCrm registro, IReloj reloj, IGeneradorIdentificador identificadores, IPermisos permisos)
{
    private Task<bool> PuedeAsync(CancellationToken cancelacion) => permisos.TieneAsync(PermisosDeCrm.OportunidadAdministrar, cancelacion);

    public async Task<Resultado<PaginaDeDatos<SegmentoDto>>> ListarAsync(SesionActual sesion, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeAsync(cancelacion))
        {
            return Resultado.Fallo<PaginaDeDatos<SegmentoDto>>(ErroresCrm.PermisoDenegado());
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM crm_segmento WHERE empresa_id = @e", cancelacion, ("@e", sesion.EmpresaId));
        var filas = await sql.ListarAsync(
            $"SELECT {LectorDeSegmentos.Columnas} FROM crm_segmento WHERE empresa_id = @e ORDER BY nombre, id LIMIT @n OFFSET @sal", LectorDeSegmentos.Leer, cancelacion,
            ("@e", sesion.EmpresaId), ("@n", pagina.Tamano), ("@sal", pagina.Saltar));
        return Resultado.Correcto(new PaginaDeDatos<SegmentoDto>([.. filas.Select(f => f.Dto())], pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<SegmentoDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeAsync(cancelacion))
        {
            return Resultado.Fallo<SegmentoDto>(ErroresCrm.PermisoDenegado());
        }

        var fila = await LectorDeSegmentos.CargarAsync(sql, sesion.EmpresaId, id, false, cancelacion);
        return fila is null ? Resultado.Fallo<SegmentoDto>(ErroresCrm.NoExiste("Segmento")) : Resultado.Correcto(fila.Dto());
    }

    public Task<Resultado<SegmentoDto>> CrearAsync(SesionActual sesion, PeticionDeSegmento datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (!await PuedeAsync(ct))
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var nombre = ReglasDeSeguimiento.Texto("nombre", datos.Nombre, ReglasDeSegmentos.MaximoNombre, errores);
                var errCriterios = new List<DetalleError>();
                var criterios = ReglasDeSegmentos.Validar(datos.Criterios, errCriterios);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.DatosInvalidos(errores));
                }

                if (criterios is null)
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.CriterioNoValido(errCriterios));
                }

                var id = identificadores.Nuevo();
                var canonico = ReglasDeSegmentos.Canonico(criterios);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO crm_segmento (id, empresa_id, nombre, criterios, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @n, @c, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, reloj.Ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@n", nombre), ("@c", canonico)]);
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.DatoInvalido("nombre", "Ya hay un segmento con ese nombre."));
                }

                var fila = (await LectorDeSegmentos.CargarAsync(sql, sesion.EmpresaId, id, false, ct))!;
                await registro.BitacoraAsync("crm_segmento", id, "alta", null, new Dictionary<string, object?> { ["nombre"] = fila.Nombre, ["criterios"] = fila.Criterios }, ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.SegmentoGuardado, fila.Foto(), null, ct);
                return Resultado.Correcto(fila.Dto());
            },
            cancelacion);
    }

    public Task<Resultado<SegmentoDto>> CambiarAsync(SesionActual sesion, Guid id, PeticionDeCambioDeSegmento datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (!await PuedeAsync(ct))
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.PermisoDenegado());
                }

                var actual = await LectorDeSegmentos.CargarAsync(sql, sesion.EmpresaId, id, true, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.NoExiste("Segmento"));
                }

                if (datos.Version is null)
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.DatoInvalido("version", "Es obligatoria."));
                }

                if (datos.Version != actual.Version)
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.VersionObsoleta());
                }

                var presentes = datos.Presentes ?? new HashSet<string>();
                var errores = new List<DetalleError>();
                var errCriterios = new List<DetalleError>();
                var nombre = actual.Nombre;
                var canonico = actual.Criterios;
                if (presentes.Contains("nombre"))
                {
                    nombre = ReglasDeSeguimiento.Texto("nombre", datos.Nombre, ReglasDeSegmentos.MaximoNombre, errores);
                }

                if (presentes.Contains("criterios"))
                {
                    var criterios = ReglasDeSegmentos.Validar(datos.Criterios, errCriterios);
                    if (criterios is not null)
                    {
                        canonico = ReglasDeSegmentos.Canonico(criterios);
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.DatosInvalidos(errores));
                }

                if (errCriterios.Count > 0)
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.CriterioNoValido(errCriterios));
                }

                if (nombre == actual.Nombre && SonIguales(canonico, actual.Criterios))
                {
                    return Resultado.Correcto(actual.Dto());
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE crm_segmento SET nombre = @n, criterios = @c, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @i AND empresa_id = @e",
                        ct, [.. Utiles.Origen(sesion, reloj.Ahora), ("@n", nombre), ("@c", canonico), ("@i", id), ("@e", sesion.EmpresaId)]);
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<SegmentoDto>(ErroresCrm.DatoInvalido("nombre", "Ya hay un segmento con ese nombre."));
                }

                var nueva = (await LectorDeSegmentos.CargarAsync(sql, sesion.EmpresaId, id, false, ct))!;
                var anteriores = new Dictionary<string, object?>();
                var nuevos = new Dictionary<string, object?>();
                if (nueva.Nombre != actual.Nombre)
                {
                    anteriores["nombre"] = actual.Nombre;
                    nuevos["nombre"] = nueva.Nombre;
                }

                if (!SonIguales(nueva.Criterios, actual.Criterios))
                {
                    anteriores["criterios"] = actual.Criterios;
                    nuevos["criterios"] = nueva.Criterios;
                }

                await registro.BitacoraAsync("crm_segmento", id, "cambio", anteriores, nuevos, ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, EventosDeCrm.SegmentoGuardado, nueva.Foto(), actual.Version, ct);
                return Resultado.Correcto(nueva.Dto());
            },
            cancelacion);
    }

    /// <summary>MySQL reordena las claves del JSON al guardarlo: se compara la forma canónica, no el texto.</summary>
    private static bool SonIguales(string a, string b) => Normal(a) == Normal(b);

    private static string Normal(string texto)
    {
        var criterios = ReglasDeSegmentos.Validar(JsonDocument.Parse(texto).RootElement.Clone(), []);
        return criterios is null ? texto : ReglasDeSegmentos.Canonico(criterios);
    }
}

/// <summary>
/// La lista de terceros de un segmento, calculada al consultar (SPEC-CRM-002 §6 punto 6; AC-CRM-07). Los terceros salen de <see cref="ICriteriosDeSegmento"/> (TER; solo de la empresa de la sesión, solo activos,
/// nunca el «público en general»); las compras, de <see cref="IComprasDeTerceros"/> con el alcance de la empresa y la sucursal de la sesión. Sin criterio de compras ni N se pagina directo en TER;
/// con alguno se recorre de 200 en 200 y se pagina lo que cumple (costo O(terceros del segmento), medido en CP-CRM-407). N (<c>diasSinCompra</c>) lo elige quien consulta y no tiene valor por omisión.
/// </summary>
public sealed class ConsultarTercerosDeSegmento(
    ComandosSql sql, IPermisos permisos, ApoyoDeSeguimiento apoyo, ICriteriosDeSegmento terceros, IEnumerable<IComprasDeTerceros> compras, IModulosHabilitados habilitados)
{
    private const int Lote = 200;

    public async Task<Resultado<PaginaDeDatos<TerceroDeSegmentoDto>>> EjecutarAsync(SesionActual sesion, Guid id, int? diasSinCompra, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await permisos.TieneAsync(PermisosDeCrm.OportunidadAdministrar, cancelacion))
        {
            return Resultado.Fallo<PaginaDeDatos<TerceroDeSegmentoDto>>(ErroresCrm.PermisoDenegado());
        }

        var hoy = await apoyo.HoyAsync(cancelacion);
        if (diasSinCompra is { } n && (n < 1 || n > hoy.DayNumber))
        {
            return Resultado.Fallo<PaginaDeDatos<TerceroDeSegmentoDto>>(ErroresCrm.DatoInvalido("diasSinCompra", "Debe ser un número de días de 1 en adelante y no remontarse antes del año 1."));
        }

        var fila = await LectorDeSegmentos.CargarAsync(sql, sesion.EmpresaId, id, false, cancelacion);
        if (fila is null)
        {
            return Resultado.Fallo<PaginaDeDatos<TerceroDeSegmentoDto>>(ErroresCrm.NoExiste("Segmento"));
        }

        var errores = new List<DetalleError>();
        var criterios = ReglasDeSegmentos.Validar(fila.CriteriosJson(), errores);
        if (criterios is null)
        {
            return Resultado.Fallo<PaginaDeDatos<TerceroDeSegmentoDto>>(ErroresCrm.CriterioNoValido(errores));
        }

        if (diasSinCompra is not null && criterios.Roles?.Contains(ReglasDeProspectos.RolCliente) != true)
        {
            return Resultado.Fallo<PaginaDeDatos<TerceroDeSegmentoDto>>(ErroresCrm.DatoInvalido("diasSinCompra", "«Sin compra» se aplica a segmentos con el rol cliente."));
        }

        var deTer = new CriteriosDeTer(criterios.Clasificaciones, criterios.Roles, criterios.ConUnidades);
        if (!criterios.UsaCompras && diasSinCompra is null)
        {
            var directa = await terceros.ListarAsync(sesion.EmpresaId, deTer, pagina.Saltar, pagina.Tamano, cancelacion);
            return directa.EsCorrecto
                ? Resultado.Correcto(new PaginaDeDatos<TerceroDeSegmentoDto>([.. directa.Valor.Elementos.Select(t => new TerceroDeSegmentoDto(t.TerceroId, t.Nombre, null))], pagina.Pagina, pagina.Tamano, directa.Valor.Total))
                : Resultado.Fallo<PaginaDeDatos<TerceroDeSegmentoDto>>(directa.Error!);
        }

        var fuente = await ElegirFuenteAsync(sesion, cancelacion);
        if (fuente is null)
        {
            return Resultado.Fallo<PaginaDeDatos<TerceroDeSegmentoDto>>(ErroresCrm.DatoInvalido("compras", "No hay un módulo de compras habilitado para evaluar este segmento."));
        }

        return await RecorrerAsync(sesion, fuente, deTer, criterios.Compras, diasSinCompra is { } d ? hoy.AddDays(-d) : null, pagina, cancelacion);
    }

    private async Task<IComprasDeTerceros?> ElegirFuenteAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        foreach (var candidata in compras.OrderBy(c => c.Modulo, StringComparer.Ordinal))
        {
            if (await habilitados.EstaHabilitadoAsync(candidata.Modulo, sesion, cancelacion))
            {
                return candidata;
            }
        }

        return null;
    }

    private async Task<Resultado<PaginaDeDatos<TerceroDeSegmentoDto>>> RecorrerAsync(
        SesionActual sesion, IComprasDeTerceros fuente, CriteriosDeTer deTer, ComprasEnPeriodo? periodo, DateOnly? limiteSinCompra, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var alcance = new AlcanceDeCompras(sesion.EmpresaId, sesion.SucursalId);
        var elementos = new List<TerceroDeSegmentoDto>();
        var total = 0;
        for (var saltar = 0; ; saltar += Lote)
        {
            var lote = await terceros.ListarAsync(sesion.EmpresaId, deTer, saltar, Lote, cancelacion);
            if (!lote.EsCorrecto)
            {
                return Resultado.Fallo<PaginaDeDatos<TerceroDeSegmentoDto>>(lote.Error!);
            }

            var ids = lote.Valor.Elementos.Select(t => t.TerceroId).ToList();
            var ultimas = limiteSinCompra is null ? null : await fuente.UltimasComprasAsync(alcance, ids, cancelacion);
            var enPeriodo = periodo is null ? null : await fuente.ComprasEnPeriodoAsync(alcance, ids, periodo.Desde, periodo.Hasta, cancelacion);
            foreach (var t in lote.Valor.Elementos)
            {
                CompraDeTercero? ultima = null;
                if (ultimas is not null && ultimas.TryGetValue(t.TerceroId, out var u))
                {
                    ultima = u;
                    if (u.Fecha > limiteSinCompra)
                    {
                        continue;
                    }
                }

                if (enPeriodo is not null && !(enPeriodo.TryGetValue(t.TerceroId, out var p) && p.Compras > 0))
                {
                    continue;
                }

                if (total >= pagina.Saltar && elementos.Count < pagina.Tamano)
                {
                    elementos.Add(new TerceroDeSegmentoDto(t.TerceroId, t.Nombre, ultima is null ? null : new UltimaCompraDto(ultima.Folio, ultima.Fecha, ultima.Total, ultima.Moneda)));
                }

                total++;
            }

            if (lote.Valor.Elementos.Count == 0 || saltar + Lote >= lote.Valor.Total)
            {
                break;
            }
        }

        return Resultado.Correcto(new PaginaDeDatos<TerceroDeSegmentoDto>(elementos, pagina.Pagina, pagina.Tamano, total));
    }
}
