using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

public sealed record ArchivoParaDescargar(Stream Contenido, string Nombre, string TipoDeContenido);

public sealed record ExportacionEncolada(Guid Id, string Estado);

/// <summary>La respuesta de una exportación: el archivo si cabe en línea, o la exportación encolada (202).</summary>
public sealed record ResultadoDeSolicitud(ArchivoParaDescargar? Archivo, ExportacionEncolada? Encolada);

/// <summary>
/// <c>GET /rep/{reporte}?formato=xlsx|pdf</c> (SPEC-REP-001 §6.1 punto 4). Mismo permiso, alcance, filtros, orden, columnas y totales que la pantalla. Va en línea si el periodo no pasa de
/// <c>rep.periodo_maximo_dias</c> y las filas de <c>rep.filas_en_linea</c>; si no, se encola. Nunca se entrega un archivo cortado: más de <c>rep.filas_maximas_hoja</c> o <c>_pdf</c> es 422.
/// Repetir la misma petición (misma persona, reporte, filtros, alcance y formato) devuelve la que ya está en curso.
/// </summary>
public sealed class ExportarReportes(
    ConsultarReportes consulta, EjecucionDeReportes ejecucion, GeneradorDeArchivoDeReporte generador, IParametros parametros, IConexionOperacion operacion, ComandosSql sql,
    RepositorioDeExportaciones repositorio, RegistroDeExportaciones registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private static readonly TimeSpan LimiteEnLinea = TimeSpan.FromSeconds(30);

    public static bool EsFormato(string? formato) => formato is not null and not "json" && ConsultarReportes.Formatos.Contains(formato);

    public async Task<Resultado<ResultadoDeSolicitud>> SolicitarAsync(SesionActual sesion, string reporte, IReadOnlyDictionary<string, string> peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(peticion);
        var formato = peticion.GetValueOrDefault("formato");
        if (!EsFormato(formato))
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresReportes.DatosInvalidos("formato", "Use xlsx o pdf."));
        }

        var preparada = await consulta.PrepararAsync(sesion, reporte, peticion, true, cancelacion);
        if (!preparada.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(preparada.Error!);
        }

        var p = preparada.Valor;
        var maxEnLinea = await ParametroAsync(ParametrosDeReportes.PeriodoMaximoDias, 93, cancelacion);
        var filasEnLinea = await ParametroAsync(ParametrosDeReportes.FilasEnLinea, 5000, cancelacion);
        var maximo = await ParametroAsync(formato == "pdf" ? ParametrosDeReportes.FilasMaximasPdf : ParametrosDeReportes.FilasMaximasHoja, formato == "pdf" ? 5000 : 200000, cancelacion);

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
        limite.CancelAfter(LimiteEnLinea);
        Resultado<ResultadoDeEjecucion> conteo;
        try
        {
            conteo = await ejecucion.EjecutarEnLineaAsync(p.Ejecutor, p.Contexto with { Pagina = p.Contexto.Pagina with { Saltar = 0, Tomar = 1 } }, p.AlcanceDeEmpresa, p.Sucursales, p.OrdenPedido, limite.Token);
        }
        catch (OperationCanceledException) when (!cancelacion.IsCancellationRequested)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresReportes.ConsultaDemasiadoAmplia());
        }

        if (!conteo.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(conteo.Error!);
        }

        var filas = conteo.Valor.Total;
        if (filas > maximo)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresReportes.DemasiadasFilas(filas, maximo));
        }

        var filtros = peticion.Where(x => x.Key is not ("formato" or "empresaId" or "sucursalId" or "pagina" or "tamano")).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        var json = RepositorioDeExportaciones.Json(filtros);
        if (p.DiasDelPeriodo <= maxEnLinea && filas <= filasEnLinea)
        {
            return await EnLineaAsync(sesion, p, formato!, maximo, json, cancelacion);
        }

        return await EncolarAsync(sesion, p, reporte, formato!, json, filtros, cancelacion);
    }

    private async Task<Resultado<ResultadoDeSolicitud>> EnLineaAsync(SesionActual sesion, ConsultaPreparada p, string formato, int maximo, string filtros, CancellationToken cancelacion)
    {
        var memoria = new MemoryStream();
        var generado = await generador.GenerarAsync(p, formato, maximo, sesion.UsuarioId, memoria, cancelacion);
        if (!generado.EsCorrecto)
        {
            await memoria.DisposeAsync();
            return Resultado.Fallo<ResultadoDeSolicitud>(generado.Error!);
        }

        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                await registro.BitacoraAsync(identificadores.Nuevo(), "exportar", p.Ejecutor.Definicion.Clave, filtros, formato, generado.Valor.Filas, ct);
                return Resultado.Correcto();
            },
            cancelacion);
        memoria.Position = 0;
        return Resultado.Correcto(new ResultadoDeSolicitud(new ArchivoParaDescargar(memoria, generado.Valor.Nombre, generado.Valor.TipoDeContenido), null));
    }

    private async Task<Resultado<ResultadoDeSolicitud>> EncolarAsync(
        SesionActual sesion, ConsultaPreparada p, string reporte, string formato, string filtros, IReadOnlyDictionary<string, string> parametrosDeFiltro, CancellationToken cancelacion)
    {
        var huella = Huella(sesion, reporte, formato, p.AlcanceDeEmpresa, parametrosDeFiltro);
        var horas = await ParametroAsync(ParametrosDeReportes.ExportacionHoras, 72, cancelacion);
        var permisos = System.Text.Json.JsonSerializer.Serialize((p.Contexto.Permisos ?? new HashSet<string>()).OrderBy(x => x, StringComparer.Ordinal));
        Resultado<ExportacionEncolada> resultado;
        try
        {
            _ = await operacion.EjecutarAsync(async ct => Resultado.Correcto(await repositorio.CrearCupoAsync(sesion.EmpresaId, sesion.UsuarioId, Truncar(reloj.Ahora), ct)), cancelacion);
            resultado = await ReintentoDeOperacion.EjecutarAsync(
                operacion, "rep.exportacion", (_, ct) => InsertarAsync(sesion, p, reporte, formato, filtros, huella, horas, permisos, ct), null, cancelacion);
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex) && !cancelacion.IsCancellationRequested)
        {
            // Dos peticiones iguales a la vez: gana una y la otra recibe la que quedó en curso.
            var existente = await repositorio.EnCursoAsync(sesion.EmpresaId, sesion.UsuarioId, huella, cancelacion);
            resultado = existente is null ? Resultado.Fallo<ExportacionEncolada>(ErroresReportes.DemasiadasEnCurso(Exportacion.EnCursoMaximas)) : Resultado.Correcto(new ExportacionEncolada(existente.Id, existente.Estado));
        }

        return resultado.EsCorrecto ? Resultado.Correcto(new ResultadoDeSolicitud(null, resultado.Valor)) : Resultado.Fallo<ResultadoDeSolicitud>(resultado.Error!);
    }

    private Task<Resultado<ExportacionEncolada>> InsertarAsync(
        SesionActual sesion, ConsultaPreparada p, string reporte, string formato, string filtros, byte[] huella, int horas, string permisos, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                await repositorio.BloquearCupoAsync(sesion.UsuarioId, ct);
                if (await repositorio.EnCursoAsync(sesion.EmpresaId, sesion.UsuarioId, huella, ct) is { } existente)
                {
                    return Resultado.Correcto(new ExportacionEncolada(existente.Id, existente.Estado));
                }

                if (await repositorio.ContarEnCursoAsync(sesion.EmpresaId, sesion.UsuarioId, ct) >= Exportacion.EnCursoMaximas)
                {
                    return Resultado.Fallo<ExportacionEncolada>(ErroresReportes.DemasiadasEnCurso(Exportacion.EnCursoMaximas));
                }

                var id = identificadores.Nuevo();
                var ahora = Truncar(reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "INSERT INTO rep_exportacion (id, empresa_id, sucursal_id, reporte, filtros, formato, alcance, huella, estado, solicito_id, solicitado_en, con_costo, solo_usuario_id, permisos, horas_de_vida, intentos, creado_en, creado_por, version) "
                    + "VALUES (@id, @e, @s, @r, @f, @fm, @al, @h, 'pendiente', @u, @ahora, @cc, @so, @pe, @hv, 0, @ahora, @u, 1)",
                    ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@r", reporte), ("@f", filtros), ("@fm", formato), ("@al", p.AlcanceDeEmpresa ? "empresa" : "sucursal"), ("@h", huella),
                    ("@u", sesion.UsuarioId), ("@ahora", ahora), ("@cc", p.ConCosto), ("@so", p.SoloUsuarioId), ("@pe", permisos), ("@hv", horas));
                await registro.BitacoraAsync(id, "solicitar", reporte, filtros, formato, null, ct);
                await registro.EventoAsync(sesion.EmpresaId, sesion.SucursalId, "rep.exportacion.solicitada", new { exportacionId = id, reporte, formato }, ct);
                return Resultado.Correcto(new ExportacionEncolada(id, Exportacion.Pendiente));
            },
            cancelacion);

    /// <summary>La misma persona, sucursal, reporte, filtros, alcance y formato dan la misma huella.</summary>
    public static byte[] Huella(SesionActual sesion, string reporte, string formato, bool empresa, IReadOnlyDictionary<string, string> filtros)
    {
        var texto = new StringBuilder().Append(sesion.SucursalId).Append('|').Append(reporte).Append('|').Append(formato).Append('|').Append(empresa ? "empresa" : "sucursal");
        foreach (var (k, v) in filtros.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            _ = texto.Append('|').Append(k).Append('=').Append(v);
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(texto.ToString()));
    }

    private static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    private async Task<int> ParametroAsync(string codigo, int omision, CancellationToken cancelacion)
    {
        var r = await parametros.ObtenerAsync(codigo, cancelacion);
        return r.EsCorrecto ? r.Valor.Entero : omision;
    }
}
