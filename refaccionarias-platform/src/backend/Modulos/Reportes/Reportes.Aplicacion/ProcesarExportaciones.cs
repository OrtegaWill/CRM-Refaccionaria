using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// Genera en segundo plano las exportaciones pendientes (SPEC-REP-001 §6.1 punto 4): una a la vez por procesador, en orden de llegada. <b>Tomar una</b> es un cambio de estado con comparación de
/// <c>version</c>: si dos procesadores ven la misma, solo uno la toma. <b>Reinicio:</b> una que quedó «procesando» desde antes de <see cref="TiempoDeReclamo"/> se retoma y cuenta un intento; tras
/// <see cref="Exportacion.IntentosMaximos"/> queda «fallida» con su motivo, sin trazas. Sin sesión: los permisos del solicitante se fijaron al pedirla; aquí se comprueba que siga activo y se quitan los que perdió (<see cref="PermisosAlGenerarAsync"/>).
/// El archivo se escribe en un temporal y de ahí a <see cref="IArchivosGenerados"/>; al caducar se borra el contenido y la fila queda.
/// </summary>
public sealed class ProcesarExportaciones(
    IEnumerable<IEjecutorDeReporte> ejecutores, RepositorioDeExportaciones repositorio, GeneradorDeArchivoDeReporte generador, IArchivosGenerados archivos, IUsuarios usuarios, IModulosHabilitados modulos,
    IAlcanceDeConsulta alcances, IPeriodosDeReporte periodos, IParametros parametros, IConexionOperacion operacion, ComandosSql sql, RegistroDeExportaciones registro, IReloj reloj)
{
    public static readonly TimeSpan TiempoDeReclamo = TimeSpan.FromMinutes(10);

    /// <summary>¿Hay algo que hacer? Consulta mínima.</summary>
    public async Task<bool> HayTrabajoAsync(CancellationToken cancelacion) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM rep_exportacion WHERE estado = 'pendiente' OR (estado = 'procesando' AND iniciado_en < @l) OR (estado = 'lista' AND vence_en <= @a)", cancelacion,
            ("@l", reloj.Ahora - TiempoDeReclamo), ("@a", reloj.Ahora)) > 0;

    /// <summary>Toma y procesa la más antigua. Devuelve falso si no había ninguna que tomar.</summary>
    public async Task<bool> ProcesarSiguienteAsync(CancellationToken cancelacion)
    {
        var candidata = await repositorio.SiguientePendienteAsync(reloj.Ahora - TiempoDeReclamo, cancelacion);
        if (candidata is null)
        {
            return false;
        }

        var auditoria = operacion.Auditoria;
        auditoria.UsuarioId = candidata.SolicitoId;
        auditoria.EmpresaId = candidata.EmpresaId;
        auditoria.SucursalId = candidata.SucursalId;
        var tomada = await TomarAsync(candidata, cancelacion);
        if (tomada is null)
        {
            return true;   // otro procesador la tomó primero; se busca otra
        }

        if (tomada.Intentos > Exportacion.IntentosMaximos)
        {
            await CerrarComoFallidaAsync(tomada, ErroresReportes.CodigoIntentosAgotados, cancelacion);
            return true;
        }

        Guid? guardado = null;   // archivo guardado que todavía no está publicado: si algo falla, sobra
        var publicada = false;
        var temporal = Path.Combine(Path.GetTempPath(), $"rep-{tomada.Id:N}-{Guid.NewGuid():N}.tmp");
        try
        {
            if (!await usuarios.ExisteActivoEnEmpresaAsync(tomada.EmpresaId, tomada.SolicitoId, cancelacion))
            {
                await CerrarComoFallidaAsync(tomada, ErroresReportes.CodigoUsuarioInactivo, cancelacion);
                return true;
            }

            var moduloDelReporte = ejecutores.First(x => x.Definicion.Clave == tomada.Reporte).Definicion.Modulo;
            var sesionDeFondo = new SesionActual(Guid.Empty, tomada.SolicitoId, Guid.Empty, tomada.EmpresaId, tomada.SucursalId, Guid.Empty, false);
            if (!await modulos.EstaHabilitadoAsync(moduloDelReporte, sesionDeFondo, cancelacion))
            {
                await CerrarComoFallidaAsync(tomada, ErroresReportes.CodigoModuloDeshabilitado, cancelacion);
                return true;
            }

            var preparada = await ArmarAsync(tomada, cancelacion);
            if (preparada is null)
            {
                await CerrarComoFallidaAsync(tomada, ErroresReportes.CodigoPermisoPerdido, cancelacion);
                return true;
            }

            var formato = tomada.Formato;
            var maximo = (await parametros.ObtenerAsync(formato == "pdf" ? ParametrosDeReportes.FilasMaximasPdf : ParametrosDeReportes.FilasMaximasHoja, tomada.SucursalId, cancelacion)) is { EsCorrecto: true } r ? r.Valor.Entero : (formato == "pdf" ? 5000 : 200000);
            Resultado<ArchivoGenerado> generado;
            await using (var salida = new FileStream(temporal, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose))
            {
                generado = await generador.GenerarAsync(preparada, formato, maximo, tomada.SolicitoId, salida, cancelacion);
                if (!generado.EsCorrecto)
                {
                    await CerrarComoFallidaAsync(tomada, generado.Error!.Codigo, cancelacion);
                    return true;
                }

                // La persona pudo darse de baja mientras se generaba: el archivo no se guarda.
                if (!await usuarios.ExisteActivoEnEmpresaAsync(tomada.EmpresaId, tomada.SolicitoId, cancelacion))
                {
                    await CerrarComoFallidaAsync(tomada, ErroresReportes.CodigoUsuarioInactivo, cancelacion);
                    return true;
                }

                _ = salida.Seek(0, SeekOrigin.Begin);
                guardado = await archivos.GuardarAsync(tomada.EmpresaId, tomada.SucursalId, tomada.SolicitoId, salida, generado.Valor.Nombre, generado.Valor.TipoDeContenido, cancelacion);
            }

            if (!await TerminarAsync(tomada, guardado.Value, generado.Valor, preparada.Sucursales, preparada.ConCosto, cancelacion))
            {
                await archivos.BorrarContenidoAsync(tomada.EmpresaId, guardado.Value, CancellationToken.None);   // otro procesador la terminó antes: este archivo sobra
            }
            else
            {
                publicada = true;
                guardado = null;   // confirmada como «lista»: el archivo ya es suyo y nada posterior lo borra (RP-1)
            }
        }
#pragma warning disable CA1031 // Un fallo inesperado se reintenta (hasta tres veces) y después queda «fallida» sin trazas.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            if (guardado is { } g)
            {
                await archivos.BorrarContenidoAsync(tomada.EmpresaId, g, CancellationToken.None);
            }

            await ReintentarOFallarAsync(tomada, cancelacion);
        }
        finally
        {
            if (File.Exists(temporal))
            {
                File.Delete(temporal);
            }
        }

        // La depuración va fuera del manejo de la generación: si falla, la exportación sigue «lista», la falla sube al servicio (que la registra) y la siguiente que termine vuelve a depurar.
        if (publicada)
        {
            await CaducarExcedentesAsync(tomada, cancelacion);
        }

        return true;
    }

    /// <summary>Borra el contenido de las que pasaron de su vigencia y las marca «caducada». Repetirlo no falla.</summary>
    public async Task<int> CaducarVencidasAsync(CancellationToken cancelacion)
    {
        var vencidas = await repositorio.VencidasAsync(reloj.Ahora, cancelacion);
        foreach (var e in vencidas)
        {
            await CaducarAsync(e, cancelacion);
        }

        return vencidas.Count;
    }

    /// <summary>Como máximo <see cref="Exportacion.ListasMaximas"/> por persona: al terminar la siguiente, caduca la más vieja por el mismo camino que la vigencia.</summary>
    private async Task CaducarExcedentesAsync(Exportacion e, CancellationToken cancelacion)
    {
        foreach (var sobra in await repositorio.ListasExcedentesAsync(e.EmpresaId, e.SolicitoId, Exportacion.ListasMaximas, cancelacion))
        {
            await CaducarAsync(sobra, cancelacion);
        }
    }

    private async Task CaducarAsync(Exportacion e, CancellationToken cancelacion)
    {
        if (e.ArchivoId is { } archivo)
        {
            await archivos.BorrarContenidoAsync(e.EmpresaId, archivo, cancelacion);
        }

        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                var n = await sql.EjecutarAsync(
                    "UPDATE rep_exportacion SET estado = 'caducada', actualizado_en = @a, version = version + 1 WHERE id = @i AND empresa_id = @e AND estado = 'lista'", ct, ("@a", Truncar(reloj.Ahora)), ("@i", e.Id), ("@e", e.EmpresaId));
                if (n > 0)
                {
                    await registro.BitacoraAsync(e.Id, "caducar", e.Reporte, e.Filtros, e.Formato, e.Filas, ct);
                }

                return Resultado.Correcto();
            },
            cancelacion);
    }

    private async Task<Exportacion?> TomarAsync(Exportacion c, CancellationToken cancelacion)
    {
        var limite = reloj.Ahora - TiempoDeReclamo;
        var tomada = await operacion.EjecutarAsync(
            async ct =>
            {
                var n = await sql.EjecutarAsync(
                    "UPDATE rep_exportacion SET estado = 'procesando', iniciado_en = @a, intentos = intentos + 1, version = version + 1, actualizado_en = @a WHERE id = @i AND empresa_id = @e AND version = @v "
                    + "AND (estado = 'pendiente' OR (estado = 'procesando' AND iniciado_en < @l))",
                    ct, ("@a", Truncar(reloj.Ahora)), ("@i", c.Id), ("@e", c.EmpresaId), ("@v", c.Version), ("@l", limite));
                return Resultado.Correcto(n > 0);
            },
            cancelacion);
        return tomada.EsCorrecto && tomada.Valor ? await repositorio.PorIdAsync(c.EmpresaId, c.Id, false, cancelacion) : null;
    }

    /// <summary>
    /// Arma la consulta con las sucursales que la persona puede consultar hoy; nulo si ya no tiene ninguna, perdió el permiso de la que pidió, o perdió el costo y había pedido ordenar por una columna de costo.
    /// El costo vale si se fijó al pedir <b>y</b> hoy se tiene en todas las sucursales del archivo: nunca se agrega.
    /// </summary>
    private async Task<ConsultaPreparada?> ArmarAsync(Exportacion e, CancellationToken cancelacion)
    {
        var ejecutor = ejecutores.First(x => x.Definicion.Clave == e.Reporte);
        var d = ejecutor.Definicion;
        var p = e.Parametros;
        var empresa = e.Alcance == "empresa";
        var vigentes = await alcances.SucursalesConPermisoAsync(e.SolicitoId, e.EmpresaId, e.SoloUsuarioId is null ? d.PermisoGeneral : d.PermisoPropio!, cancelacion);
        IReadOnlyList<Guid> sucursales = empresa ? vigentes : [e.SucursalId];
        if (empresa ? vigentes.Count == 0 : !vigentes.Contains(e.SucursalId))
        {
            return null;
        }

        var agrupar = d.Agrupaciones.Count == 0 ? null : (p.TryGetValue("agrupar", out var a) && a.Length > 0 ? a : d.AgrupacionPorOmision);
        var ordenTexto = p.GetValueOrDefault("orden") is { Length: > 0 } o ? o : d.OrdenDe(agrupar);
        PeriodoDeReporte? periodo = null;
        if (d.Tiempo == TiempoDeReporte.Periodo)
        {
            periodo = await periodos.ResolverAsync(e.EmpresaId, e.SucursalId, ConsultarReportes.Fecha(p, "desde")!.Value, ConsultarReportes.Fecha(p, "hasta")!.Value, cancelacion);
        }

        var conCosto = e.ConCosto && await CostoDeReporte.EnTodasAsync(alcances, e.SolicitoId, e.EmpresaId, sucursales, cancelacion);
        if (!conCosto && p.GetValueOrDefault("orden") is { Length: > 0 } pedido && d.ClavesDeCosto.Contains(pedido.TrimStart('-')))
        {
            return null;   // el orden de las filas delataría el costo, y la pantalla tampoco lo admitiría
        }

        var permisos = await PermisosAlGenerarAsync(e, cancelacion);
        if (!conCosto)
        {
            _ = permisos.Remove(CostoDeReporte.Permiso);
        }

        var alcance = new AlcanceDeReporte(e.EmpresaId, sucursales, e.SoloUsuarioId, conCosto);
        var sesion = new SesionActual(Guid.Empty, e.SolicitoId, Guid.Empty, e.EmpresaId, e.SucursalId, Guid.Empty, false);
        var contexto = new ContextoDeEjecucion(d, sesion, alcance, periodo, agrupar, p, new PaginaDeReporte(0, int.MaxValue, ordenTexto))
        {
            Permisos = permisos,
        };
        (string, bool)? orden = p.GetValueOrDefault("orden") is { Length: > 0 } ? (ordenTexto.TrimStart('-'), ordenTexto.StartsWith('-')) : null;
        return new ConsultaPreparada(ejecutor, contexto, empresa, sucursales, orden, 0, conCosto, e.SoloUsuarioId);
    }

    /// <summary>
    /// Los permisos fijados al pedir, menos todos los que la persona ya no tiene en la sucursal desde la que pidió (la misma que evalúa la pantalla). Nunca agrega: uno ganado después de pedir no cuenta.
    /// </summary>
    private async Task<HashSet<string>> PermisosAlGenerarAsync(Exportacion e, CancellationToken cancelacion)
    {
        var permisos = JsonSerializer.Deserialize<HashSet<string>>(e.Permisos)!;
        permisos.IntersectWith(await alcances.PermisosEnSucursalAsync(e.SolicitoId, e.EmpresaId, e.SucursalId, cancelacion));
        return permisos;
    }

    /// <summary>Al terminar se guarda lo que de verdad lleva el archivo: sus sucursales y si trae costo.</summary>
    private async Task<bool> TerminarAsync(Exportacion e, Guid archivoId, ArchivoGenerado g, IReadOnlyList<Guid> sucursales, bool conCosto, CancellationToken cancelacion)
    {
        var r = await operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = Truncar(reloj.Ahora);
                var n = await sql.EjecutarAsync(
                    "UPDATE rep_exportacion SET estado = 'lista', sucursales_generadas = @s, con_costo = @cc, archivo_id = @f, terminado_en = @a, vence_en = @v, filas = @n, nombre_archivo = @nom, error_codigo = NULL, version = version + 1, actualizado_en = @a "
                    + "WHERE id = @i AND empresa_id = @e AND estado = 'procesando' AND version = @ver",
                    ct, ("@s", JsonSerializer.Serialize(sucursales)), ("@cc", conCosto), ("@f", archivoId), ("@a", ahora), ("@v", ahora.AddHours(e.HorasDeVida)), ("@n", g.Filas), ("@nom", g.Nombre), ("@i", e.Id), ("@e", e.EmpresaId), ("@ver", e.Version));
                if (n > 0)
                {
                    await registro.BitacoraAsync(e.Id, "generar", e.Reporte, e.Filtros, e.Formato, g.Filas, ct);
                    await registro.EventoAsync(e.EmpresaId, e.SucursalId, "rep.exportacion.terminada", new { exportacionId = e.Id, reporte = e.Reporte, formato = e.Formato, filas = g.Filas }, ct);
                }

                return Resultado.Correcto(n > 0);
            },
            cancelacion);
        return r.EsCorrecto && r.Valor;
    }

    private Task ReintentarOFallarAsync(Exportacion e, CancellationToken cancelacion) =>
        e.Intentos >= Exportacion.IntentosMaximos
            ? CerrarComoFallidaAsync(e, ErroresReportes.CodigoErrorInterno, cancelacion)
            : CambiarEstadoAsync(e, "pendiente", null, cancelacion);

    private Task CerrarComoFallidaAsync(Exportacion e, string codigo, CancellationToken cancelacion) => CambiarEstadoAsync(e, "fallida", codigo, cancelacion);

    private async Task CambiarEstadoAsync(Exportacion e, string estado, string? codigo, CancellationToken cancelacion) =>
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                var ahora = Truncar(reloj.Ahora);
                var n = await sql.EjecutarAsync(
                    "UPDATE rep_exportacion SET estado = @s, error_codigo = @c, terminado_en = @t, version = version + 1, actualizado_en = @a WHERE id = @i AND empresa_id = @e AND estado = 'procesando' AND version = @v",
                    ct, ("@s", estado), ("@c", codigo), ("@t", estado == "fallida" ? ahora : null), ("@a", ahora), ("@i", e.Id), ("@e", e.EmpresaId), ("@v", e.Version));
                if (n > 0 && estado == "fallida")
                {
                    await registro.BitacoraAsync(e.Id, "fallar", e.Reporte, e.Filtros, e.Formato, null, ct);
                }

                return Resultado.Correcto();
            },
            cancelacion);

    private static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
}
