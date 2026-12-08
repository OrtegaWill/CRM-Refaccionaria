using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Crm.Dominio;

namespace Plataforma.Crm.Aplicacion;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeEtapa(string? Nombre, int? Orden, int? ProbabilidadBase, string? Tipo);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeCambioDeEtapa(string? Nombre, int? Orden, int? ProbabilidadBase, bool? Activa, int? Version, [property: JsonIgnore] IReadOnlySet<string>? Presentes = null);

public sealed record FiltroDeEtapas(bool? Activa, string? Tipo);

public sealed record EtapaDto(Guid Id, string Nombre, int Orden, int ProbabilidadBase, string Tipo, bool Activa, int Version);

/// <summary>La fila de <c>crm_etapa</c> tal como está guardada.</summary>
public sealed record FilaDeEtapa(Guid Id, Guid EmpresaId, string Nombre, int Orden, int ProbabilidadBase, string Tipo, bool Activa, int Version)
{
    public EtapaDto Dto() => new(Id, Nombre, Orden, ProbabilidadBase, Tipo, Activa, Version);
}

/// <summary>Cómo se toma la fila de una etapa: sin bloqueo, compartido (quien se apoya en ella: crear o avanzar una oportunidad) o exclusivo (quien la cambia).</summary>
internal enum BloqueoDeEtapa
{
    Ninguno,
    Compartido,
    Exclusivo,
}

/// <summary>Lectura de etapas con empresa en todo SELECT. Las etapas son de la empresa (no de sucursal).</summary>
internal static class LectorDeEtapas
{
    public const string Columnas = "id, empresa_id, nombre, orden, probabilidad_base, tipo, activa, version";

    public static FilaDeEtapa Leer(DbDataReader l) => new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetInt32(3), l.GetInt32(4), l.GetString(5), l.GetBoolean(6), l.GetInt32(7));

    private static string Sufijo(BloqueoDeEtapa bloqueo) => bloqueo switch
    {
        BloqueoDeEtapa.Compartido => " FOR SHARE",
        BloqueoDeEtapa.Exclusivo => " FOR UPDATE",
        _ => string.Empty,
    };

    public static async Task<FilaDeEtapa?> CargarAsync(ComandosSql sql, Guid empresaId, Guid id, BloqueoDeEtapa bloqueo, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_etapa WHERE id = @i AND empresa_id = @e" + Sufijo(bloqueo), Leer, cancelacion, ("@i", id), ("@e", empresaId)));

    /// <summary>La primera etapa activa de ese tipo por <c>orden</c> y <c>id</c>: donde nace una oportunidad (abierta) o a donde va al ganar o perder.</summary>
    public static async Task<FilaDeEtapa?> PrimeraActivaAsync(ComandosSql sql, Guid empresaId, string tipo, BloqueoDeEtapa bloqueo, CancellationToken cancelacion) =>
        Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_etapa WHERE empresa_id = @e AND tipo = @t AND activa = 1 ORDER BY orden, id LIMIT 1" + Sufijo(bloqueo), Leer, cancelacion, ("@e", empresaId), ("@t", tipo)));

    public static async Task<IReadOnlyDictionary<Guid, FilaDeEtapa>> PorIdsAsync(ComandosSql sql, Guid empresaId, IEnumerable<Guid> ids, CancellationToken cancelacion)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0)
        {
            return new Dictionary<Guid, FilaDeEtapa>();
        }

        var filas = await sql.ListarAsync(
            $"SELECT {Columnas} FROM crm_etapa WHERE empresa_id = @e AND id IN ({Utiles.ListaDeParametros("@id", lista.Count)})", Leer, cancelacion,
            Utiles.Parametros("@id", lista).Con(("@e", empresaId)));
        return filas.ToDictionary(f => f.Id);
    }
}

/// <summary>
/// Etapas del embudo (SPEC-CRM-002 §4 y §9; SC-035, T-07). Son de la empresa: la empresa sale de la sesión, nunca del cuerpo. Escribir exige <c>crm.etapa.administrar</c> (la ruta); leer,
/// ese permiso, <c>crm.oportunidad.administrar</c> o <c>crm.actividad.consultar_todas</c>. Cambiar bloquea la fila y compara la versión; desactivar con oportunidades abiertas es 422 y
/// una etapa desactivada no borra las oportunidades que la usaron (§8). Los datos del negocio (nombres, probabilidades) los captura el cliente: nada se siembra.
/// </summary>
public sealed class AdministrarEtapas(IConexionOperacion operacion, ComandosSql sql, RegistroDeCrm registro, IReloj reloj, IGeneradorIdentificador identificadores, IPermisos permisos)
{
    internal static async Task<bool> PuedeLeerAsync(IPermisos permisos, CancellationToken cancelacion) =>
        await permisos.TieneAsync(PermisosDeCrm.OportunidadAdministrar, cancelacion)
        || await permisos.TieneAsync(PermisosDeCrm.ActividadConsultarTodas, cancelacion)
        || await permisos.TieneAsync(PermisosDeCrm.EtapaAdministrar, cancelacion);

    public async Task<Resultado<PaginaDeDatos<EtapaDto>>> ListarAsync(SesionActual sesion, FiltroDeEtapas filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (!await PuedeLeerAsync(permisos, cancelacion))
        {
            return Resultado.Fallo<PaginaDeDatos<EtapaDto>>(ErroresCrm.PermisoDenegado());
        }

        if (filtro.Tipo is not null && !ReglasDeOportunidades.TiposDeEtapa.Contains(filtro.Tipo))
        {
            return Resultado.Fallo<PaginaDeDatos<EtapaDto>>(ErroresCrm.DatoInvalido("tipo", "Es abierta, ganada o perdida."));
        }

        var donde = "empresa_id = @e";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId) };
        if (filtro.Activa is { } activa)
        {
            donde += " AND activa = @a";
            p.Add(("@a", activa ? 1 : 0));
        }

        if (filtro.Tipo is not null)
        {
            donde += " AND tipo = @t";
            p.Add(("@t", filtro.Tipo));
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM crm_etapa WHERE " + donde, cancelacion, [.. p]);
        var filas = await sql.ListarAsync(
            $"SELECT {LectorDeEtapas.Columnas} FROM crm_etapa WHERE {donde} ORDER BY orden, id LIMIT @n OFFSET @sal", LectorDeEtapas.Leer, cancelacion, [.. p, ("@n", pagina.Tamano), ("@sal", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<EtapaDto>([.. filas.Select(f => f.Dto())], pagina.Pagina, pagina.Tamano, total));
    }

    public Task<Resultado<EtapaDto>> CrearAsync(SesionActual sesion, PeticionDeEtapa datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var nombre = ReglasDeSeguimiento.Texto("nombre", datos.Nombre, ReglasDeOportunidades.MaximoNombreDeEtapa, errores);
                Validar(datos.Orden, datos.ProbabilidadBase, errores, obligatorios: true);
                if (datos.Tipo is null || !ReglasDeOportunidades.TiposDeEtapa.Contains(datos.Tipo))
                {
                    errores.Add(new DetalleError("tipo", "Es abierta, ganada o perdida."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<EtapaDto>(ErroresCrm.DatosInvalidos(errores));
                }

                var id = identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO crm_etapa (id, empresa_id, nombre, orden, probabilidad_base, tipo, activa, creado_en, creado_por, dispositivo_id, version) "
                        + "VALUES (@id, @e, @n, @o, @p, @t, 1, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@n", nombre), ("@o", datos.Orden), ("@p", datos.ProbabilidadBase), ("@t", datos.Tipo)]);
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<EtapaDto>(ErroresCrm.DatoInvalido("nombre", "Ya hay una etapa con ese nombre."));
                }

                var fila = (await LectorDeEtapas.CargarAsync(sql, sesion.EmpresaId, id, BloqueoDeEtapa.Ninguno, ct))!;
                await registro.BitacoraAsync(
                    "crm_etapa", id, "alta", null,
                    new Dictionary<string, object?> { ["nombre"] = fila.Nombre, ["orden"] = fila.Orden, ["probabilidadBase"] = fila.ProbabilidadBase, ["tipo"] = fila.Tipo, ["activa"] = true }, ct);
                return Resultado.Correcto(fila.Dto());
            },
            cancelacion);
    }

    private static void Validar(int? orden, int? probabilidadBase, List<DetalleError> errores, bool obligatorios)
    {
        if (orden is null && obligatorios)
        {
            errores.Add(new DetalleError("orden", "Es obligatorio."));
        }
        else if (orden < 0)
        {
            errores.Add(new DetalleError("orden", "No puede ser negativo."));
        }

        if (probabilidadBase is null && obligatorios)
        {
            errores.Add(new DetalleError("probabilidadBase", "Es obligatoria."));
        }
        else
        {
            ReglasDeOportunidades.Probabilidad("probabilidadBase", probabilidadBase, errores);
        }
    }

    private static bool Presente(PeticionDeCambioDeEtapa datos, string campo) => datos.Presentes is not null && datos.Presentes.Contains(campo);

    public Task<Resultado<EtapaDto>> CambiarAsync(SesionActual sesion, Guid id, PeticionDeCambioDeEtapa datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var actual = await LectorDeEtapas.CargarAsync(sql, sesion.EmpresaId, id, BloqueoDeEtapa.Exclusivo, ct);
                if (actual is null)
                {
                    return Resultado.Fallo<EtapaDto>(ErroresCrm.NoExiste("Etapa"));
                }

                if (datos.Version is null)
                {
                    return Resultado.Fallo<EtapaDto>(ErroresCrm.DatoInvalido("version", "Es obligatoria."));
                }

                if (datos.Version != actual.Version)
                {
                    return Resultado.Fallo<EtapaDto>(ErroresCrm.VersionObsoleta());
                }

                var errores = new List<DetalleError>();
                var nombre = actual.Nombre;
                var orden = actual.Orden;
                var probabilidad = actual.ProbabilidadBase;
                var activa = actual.Activa;
                if (Presente(datos, "nombre"))
                {
                    nombre = ReglasDeSeguimiento.Texto("nombre", datos.Nombre, ReglasDeOportunidades.MaximoNombreDeEtapa, errores);
                }

                if (Presente(datos, "orden"))
                {
                    if (datos.Orden is null)
                    {
                        errores.Add(new DetalleError("orden", "Es obligatorio."));
                    }
                    else
                    {
                        Validar(datos.Orden, null, errores, obligatorios: false);
                        orden = datos.Orden.Value;
                    }
                }

                if (Presente(datos, "probabilidadBase"))
                {
                    if (datos.ProbabilidadBase is null)
                    {
                        errores.Add(new DetalleError("probabilidadBase", "Es obligatoria."));
                    }
                    else
                    {
                        ReglasDeOportunidades.Probabilidad("probabilidadBase", datos.ProbabilidadBase, errores);
                        probabilidad = datos.ProbabilidadBase.Value;
                    }
                }

                if (Presente(datos, "activa"))
                {
                    if (datos.Activa is null)
                    {
                        errores.Add(new DetalleError("activa", "Es obligatoria."));
                    }
                    else
                    {
                        activa = datos.Activa.Value;
                    }
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<EtapaDto>(ErroresCrm.DatosInvalidos(errores));
                }

                if (nombre == actual.Nombre && orden == actual.Orden && probabilidad == actual.ProbabilidadBase && activa == actual.Activa)
                {
                    return Resultado.Correcto(actual.Dto());
                }

                // Quien crea o avanza una oportunidad toma esta fila en modo compartido: con ella ya bloqueada, la cuenta de abiertas es la definitiva (§7, §8).
                if (actual.Activa && !activa && await sql.ContarAsync(
                    "SELECT COUNT(*) FROM crm_oportunidad WHERE empresa_id = @e AND etapa_id = @i AND estado = 'abierta'", ct, ("@e", sesion.EmpresaId), ("@i", id)) > 0)
                {
                    return Resultado.Fallo<EtapaDto>(ErroresCrm.EtapaEnUso());
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE crm_etapa SET nombre = @n, orden = @o, probabilidad_base = @p, activa = @a, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 "
                        + "WHERE id = @i AND empresa_id = @e",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@n", nombre), ("@o", orden), ("@p", probabilidad), ("@a", activa ? 1 : 0), ("@i", id), ("@e", sesion.EmpresaId)]);
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<EtapaDto>(ErroresCrm.DatoInvalido("nombre", "Ya hay una etapa con ese nombre."));
                }

                var nueva = (await LectorDeEtapas.CargarAsync(sql, sesion.EmpresaId, id, BloqueoDeEtapa.Ninguno, ct))!;
                var anteriores = new Dictionary<string, object?>();
                var nuevos = new Dictionary<string, object?>();
                void Cambio(string campo, object? antes, object? despues)
                {
                    if (!Equals(antes, despues))
                    {
                        anteriores[campo] = antes;
                        nuevos[campo] = despues;
                    }
                }

                Cambio("nombre", actual.Nombre, nueva.Nombre);
                Cambio("orden", actual.Orden, nueva.Orden);
                Cambio("probabilidadBase", actual.ProbabilidadBase, nueva.ProbabilidadBase);
                Cambio("activa", actual.Activa, nueva.Activa);
                await registro.BitacoraAsync("crm_etapa", id, "cambio", anteriores, nuevos, ct);
                return Resultado.Correcto(nueva.Dto());
            },
            cancelacion);
    }
}
