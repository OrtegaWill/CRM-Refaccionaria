using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

/// <summary>
/// La tarea programada <c>crm.tareas.revisar</c> (SPEC-CRM-001 §6.1 punto 7), sin sesión. Paso 1: publica <c>crm.tarea.vencida</c> una vez por tarea y fecha compromiso. Recorre las
/// sucursales activas con CRM habilitado, cada una con su fecha local, en lotes de 200 y cada tarea en su transacción: bloquea la fila, vuelve a comprobar, guarda la fecha avisada
/// y publica. Paso 2: las tareas automáticas por vencer (solo con <c>crm.tarea_automatica_por_vencer</c>). Paso 3: cierra las automáticas cuyo documento quedó convertido (o autorizado) o perdido (o rechazado), aunque el interruptor
/// ya esté apagado. Paso 4: los avisos en la bandeja de lo que está por vencer y de las oportunidades vencidas (SPEC-CRM-002 §6 punto 7); el de la tarea vencida va en la transacción del paso 1. No sube la versión: no debe causar un 409 a quien la está editando. Un fallo en una sucursal o una tarea no detiene a las demás; repetir la vuelta no cambia nada.
/// </summary>
public sealed partial class RevisarTareasDeCrm(
    ISucursales sucursales, IModulosDeEmpresa modulos, IZonaDeLaSucursal zona, IConexionOperacion operacion, ComandosSql sql, IEventos eventos, IReloj reloj, IEnumerable<IDocumentosPorSeguir> fuentes,
    IParametros parametros, ITerceros terceros, IUsuariosConPermiso responsables, IGeneradorIdentificador identificadores, IAvisos avisos)
{
    public const string Tarea = "crm.tareas.revisar";

    private const int Lote = 200;

    public async Task<string> EjecutarAsync(CancellationToken cancelacion)
    {
        var avisadas = 0;
        var creadas = 0;
        var sinResponsable = 0;
        var cerradas = 0;
        var revisadas = 0;
        var fallos = 0;
        foreach (var s in await sucursales.ListarTodasAsync(cancelacion))
        {
            if (!s.AceptaOperaciones)
            {
                continue;
            }

#pragma warning disable CA1031 // Un fallo de una sucursal no detiene a las demás: se cuenta en el detalle y se reintenta en la siguiente vuelta.
            try
            {
                if (!await modulos.EstaHabilitadoAsync(s.EmpresaId, DeclaracionCrm.Codigo, cancelacion))
                {
                    continue;
                }

                var hoy = await zona.FechaLocalDeSucursalAsync(s.EmpresaId, s.Id, reloj.Ahora, cancelacion);
                var (avisos, fallosAlAvisar) = await AvisarVencidasAsync(s.EmpresaId, s.Id, hoy, cancelacion);
                avisadas += avisos;
                fallos += fallosAlAvisar;
                var (nuevas, sin, fallosDeFuente) = await CrearAutomaticasAsync(s.EmpresaId, s.Id, hoy, cancelacion);
                creadas += nuevas;
                sinResponsable += sin;
                fallos += fallosDeFuente;
                var (cierres, fallosAlCerrar) = await CerrarAutomaticasAsync(s.EmpresaId, s.Id, cancelacion);
                cerradas += cierres;
                fallos += fallosAlCerrar;
                fallos += await AvisarRecordatoriosAsync(s.EmpresaId, s.Id, hoy, cancelacion);
                revisadas++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fallos++;
            }
#pragma warning restore CA1031
        }

        return $"{avisadas} tareas vencidas avisadas, {creadas} automáticas creadas ({sinResponsable} sin quien las atienda) y {cerradas} cerradas en {revisadas} sucursales" + (fallos > 0 ? $"; {fallos} con fallo" : string.Empty);
    }

    private async Task<(int Avisadas, int Fallos)> AvisarVencidasAsync(Guid empresaId, Guid sucursalId, DateOnly hoy, CancellationToken cancelacion)
    {
        var total = 0;
        var fallos = 0;
        var omitidas = new HashSet<Guid>();
        while (true)
        {
            var lote = (await operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await sql.ListarAsync(
                    "SELECT id FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' AND fecha_compromiso < @hoy "
                    + "AND (vencida_avisada_para IS NULL OR vencida_avisada_para <> fecha_compromiso) ORDER BY fecha_compromiso, id LIMIT " + (Lote + omitidas.Count),
                    l => l.GetGuid(0), ct, ("@e", empresaId), ("@s", sucursalId), ("@hoy", Utiles.Dia(hoy)))),
                cancelacion)).Valor.Where(id => !omitidas.Contains(id)).Take(Lote).ToList();
            if (lote.Count == 0)
            {
                return (total, fallos);
            }

            // Cada vuelta avisa u omite todo su lote: un lote entero con fallo no tapa a las tareas siguientes.
            foreach (var id in lote)
            {
#pragma warning disable CA1031 // Un fallo de una tarea no detiene a las demás: se omite en esta vuelta.
                try
                {
                    var r = await operacion.EjecutarAsync(async ct => Resultado.Correcto(await AvisarUnaAsync(id, empresaId, sucursalId, hoy, ct)), cancelacion);
                    if (r.Valor)
                    {
                        total++;
                    }
                    else
                    {
                        _ = omitidas.Add(id);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _ = omitidas.Add(id);
                    fallos++;
                }
#pragma warning restore CA1031
            }
        }
    }

    private async Task<bool> AvisarUnaAsync(Guid id, Guid empresaId, Guid sucursalId, DateOnly hoy, CancellationToken cancelacion)
    {
        var fila = Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Utiles.ColumnasDeTarea} FROM crm_tarea WHERE id = @i AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", Utiles.LeerTarea, cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId)));
        if (fila is null || fila.Estado != "abierta" || fila.FechaCompromiso >= hoy || fila.VencidaAvisadaPara == fila.FechaCompromiso)
        {
            return false;
        }

        _ = await sql.EjecutarAsync(
            "UPDATE crm_tarea SET vencida_avisada_para = fecha_compromiso WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId));
        var avisada = fila with { VencidaAvisadaPara = fila.FechaCompromiso };
        _ = await eventos.PublicarAsync(
            new EventoNuevo(empresaId, sucursalId, EventosDeCrm.TareaVencida, RegistroDeCrm.VersionDeEvento, RegistroDeCrm.Cuerpo(avisada, null), reloj.Ahora), cancelacion);
        await PublicarAvisoAsync(Recordatorio.TareaVencida, id, fila.ResponsableId, fila.FechaCompromiso, empresaId, sucursalId, cancelacion);
        return true;
    }

    // ---------- paso 2: automáticas por crear ----------

    private async Task<T> LeerAsync<T>(Func<CancellationToken, Task<T>> lectura, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await lectura(ct)), cancelacion)).Valor;

    private async Task<(int Creadas, int SinResponsable, int Fallos)> CrearAutomaticasAsync(Guid empresaId, Guid sucursalId, DateOnly hoy, CancellationToken cancelacion)
    {
        var activa = await parametros.ObtenerAsync(ParametrosDeCrm.TareaAutomaticaPorVencer, sucursalId, cancelacion);
        if (!activa.EsCorrecto || !activa.Valor.EsVerdadero)
        {
            return (0, 0, 0);
        }

        var dias = await parametros.ObtenerAsync(ParametrosDeCrm.RecordatorioDias, sucursalId, cancelacion);
        var diasVencidos = await parametros.ObtenerAsync(ParametrosDeCrm.SeguimientoVencidasDias, sucursalId, cancelacion);
        var filtro = new FiltroDeSeguimiento(VistaDeSeguimiento.PorVencer, hoy, dias.EsCorrecto ? dias.Valor.Entero : 1, diasVencidos.EsCorrecto ? diasVencidos.Valor.Entero : 30, null, null);
        var alcance = new AlcanceDeSeguimiento(empresaId, sucursalId, null);
        var creadas = 0;
        var sin = 0;
        var fallos = 0;
        foreach (var fuente in fuentes.Where(f => f.CreaTareaPorVencer).OrderBy(f => f.Tipo, StringComparer.Ordinal))
        {
#pragma warning disable CA1031 // Un fallo en una fuente no detiene a las demás.
            try
            {
                if (!await modulos.EstaHabilitadoAsync(empresaId, fuente.Modulo, cancelacion))
                {
                    continue;
                }

                for (var saltar = 0; ; saltar += Lote)
                {
                    var saltarAhora = saltar;
                    var pagina = await LeerAsync(ct => fuente.ListarAsync(alcance, filtro, saltarAhora, Lote, ct), cancelacion);
                    foreach (var documento in pagina.Elementos)
                    {
                        switch (await CrearUnaAsync(fuente, documento, empresaId, sucursalId, cancelacion))
                        {
                            case ResultadoAutomatica.Creada:
                                creadas++;
                                break;
                            case ResultadoAutomatica.SinQuienAtienda:
                                sin++;
                                break;
                            default:
                                break;
                        }
                    }

                    if (pagina.Elementos.Count < Lote)
                    {
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fallos++;
            }
#pragma warning restore CA1031
        }

        return (creadas, sin, fallos);
    }

    private enum ResultadoAutomatica
    {
        Omitida,
        Creada,
        SinQuienAtienda,
    }

    private async Task<ResultadoAutomatica> CrearUnaAsync(IDocumentosPorSeguir fuente, DocumentoPorSeguir documento, Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        if (documento.VigenteHasta is not { } vigente)
        {
            return ResultadoAutomatica.Omitida;
        }

        var tercero = await LeerAsync(ct => terceros.ObtenerAsync(empresaId, documento.TerceroId, ct), cancelacion);
        if (tercero is null || tercero.EsPublicoGeneral)
        {
            return ResultadoAutomatica.Omitida;
        }

        if (documento.ResponsableId is not { } responsable
            || !(await LeerAsync(ct => responsables.FiltrarAsync(empresaId, sucursalId, PermisosDeCrm.ActividadRegistrar, [responsable], ct), cancelacion)).Contains(responsable))
        {
            return ResultadoAutomatica.SinQuienAtienda;
        }

        var clave = $"{fuente.Tipo}.por_vencer:{documento.Id}:{vigente.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}";
#pragma warning disable CA1031 // Si dos vueltas chocan en la llave única de origen_clave, gana una: la otra se da por hecha.
        try
        {
            var r = await operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await InsertarAutomaticaAsync(fuente, documento, tercero.Id, responsable, vigente, clave, empresaId, sucursalId, ct)), cancelacion);
            return r.Valor ? ResultadoAutomatica.Creada : ResultadoAutomatica.Omitida;
        }
        catch (Exception ex) when (ex is not OperationCanceledException && RespuestasApi.EsLlaveRepetida(ex))
        {
            return ResultadoAutomatica.Omitida;
        }
#pragma warning restore CA1031
    }

    private async Task<bool> InsertarAutomaticaAsync(
        IDocumentosPorSeguir fuente, DocumentoPorSeguir documento, Guid terceroId, Guid responsable, DateOnly vigente, string clave, Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var p = new (string, object?)[] { ("@e", empresaId), ("@s", sucursalId), ("@tipo", fuente.Tipo), ("@doc", documento.Id), ("@clave", clave) };
        var yaTiene = await sql.ContarAsync(
            "SELECT (SELECT COUNT(*) FROM crm_interaccion WHERE empresa_id = @e AND relacionado_tipo = @tipo AND relacionado_id = @doc) "
            + "+ (SELECT COUNT(*) FROM crm_tarea WHERE empresa_id = @e AND relacionado_tipo = @tipo AND relacionado_id = @doc AND estado = 'abierta') "
            + "+ (SELECT COUNT(*) FROM crm_tarea WHERE empresa_id = @e AND origen_clave = @clave)",
            cancelacion, p);
        if (yaTiene > 0)
        {
            return false;
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var id = identificadores.Nuevo();
        var asunto = $"Dar seguimiento a {documento.Folio}: vence el {vigente.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)}";
        _ = await sql.EjecutarAsync(
            "INSERT INTO crm_tarea (id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, estado, origen, origen_clave, relacionado_tipo, relacionado_id, relacionado_folio, "
            + "creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @s, @t, @asunto, @r, @f, 'abierta', 'automatica', @clave, @tipo, @doc, @folio, @ahora, NULL, NULL, 1)",
            cancelacion, ("@id", id), ("@e", empresaId), ("@s", sucursalId), ("@t", terceroId), ("@asunto", asunto), ("@r", responsable), ("@f", Utiles.Dia(vigente)), ("@clave", clave), ("@tipo", fuente.Tipo),
            ("@doc", documento.Id), ("@folio", documento.Folio), ("@ahora", ahora));
        var fila = Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Utiles.ColumnasDeTarea} FROM crm_tarea WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", Utiles.LeerTarea, cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId)))
            ?? throw new InvalidOperationException("La tarea recién insertada no se encuentra.");
        await EscritorDeBitacora.EscribirAsync(
            operacion, "crm_tarea", id, "alta", null,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["terceroId"] = terceroId, ["responsableId"] = responsable, ["fechaCompromiso"] = vigente.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), ["estado"] = "abierta", ["origen"] = "automatica" }),
            null, null, null, cancelacion, empresaId, sucursalId, ahora);
        _ = await eventos.PublicarAsync(new EventoNuevo(empresaId, sucursalId, EventosDeCrm.TareaCreada, RegistroDeCrm.VersionDeEvento, RegistroDeCrm.Cuerpo(fila, null), reloj.Ahora), cancelacion);
        return true;
    }

    // ---------- paso 3: automáticas por cerrar ----------

    private async Task<(int Cerradas, int Fallos)> CerrarAutomaticasAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var alcance = new AlcanceDeSeguimiento(empresaId, sucursalId, null);
        var cerradas = 0;
        var fallos = 0;
        foreach (var fuente in fuentes.OrderBy(f => f.Tipo, StringComparer.Ordinal))
        {
#pragma warning disable CA1031 // Un fallo en una fuente no detiene a las demás.
            try
            {
                if (!await modulos.EstaHabilitadoAsync(empresaId, fuente.Modulo, cancelacion))
                {
                    continue;
                }

                var abiertas = await LeerAsync(
                    ct => sql.ListarAsync(
                        "SELECT id, relacionado_id FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' AND origen = 'automatica' AND relacionado_tipo = @t ORDER BY id",
                        l => (Id: l.GetGuid(0), Documento: l.GetGuid(1)), ct, ("@e", empresaId), ("@s", sucursalId), ("@t", fuente.Tipo)),
                    cancelacion);
                foreach (var grupo in abiertas.Chunk(Lote))
                {
                    var documentos = await LeerAsync(ct => fuente.ObtenerAsync(alcance, [.. grupo.Select(g => g.Documento).Distinct()], ct), cancelacion);
                    foreach (var (id, documentoId) in grupo)
                    {
                        if (documentos.TryGetValue(documentoId, out var d) && d.Estado is "convertida" or "autorizada" or "perdida" or "rechazada"
                            && (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await CerrarUnaAsync(id, d, empresaId, sucursalId, ct)), cancelacion)).Valor)
                        {
                            cerradas++;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fallos++;
            }
#pragma warning restore CA1031
        }

        return (cerradas, fallos);
    }

    private async Task<bool> CerrarUnaAsync(Guid id, DocumentoPorSeguir documento, Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        var fila = Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Utiles.ColumnasDeTarea} FROM crm_tarea WHERE id = @i AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", Utiles.LeerTarea, cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId)));
        if (fila is null || fila.Estado != ReglasDeSeguimiento.Abierta || fila.Origen != "automatica")
        {
            return false;
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            "UPDATE crm_tarea SET estado = 'cerrada', resultado = @r, cerrada_en = @ahora, cerrada_por = NULL, actualizado_en = @ahora, actualizado_por = NULL, version = version + 1 "
            + "WHERE id = @i AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, ("@r", $"{documento.Folio} quedó {documento.Estado}."), ("@ahora", ahora), ("@i", id), ("@e", empresaId), ("@s", sucursalId));
        var cerrada = Utiles.Primero(await sql.ListarAsync(
            $"SELECT {Utiles.ColumnasDeTarea} FROM crm_tarea WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", Utiles.LeerTarea, cancelacion, ("@i", id), ("@e", empresaId), ("@s", sucursalId)))!;
        await EscritorDeBitacora.EscribirAsync(
            operacion, "crm_tarea", id, "cierre", EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = "abierta", ["version"] = fila.Version }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = "cerrada", ["version"] = cerrada.Version }), null, null, null, cancelacion, empresaId, sucursalId, ahora);
        _ = await eventos.PublicarAsync(
            new EventoNuevo(empresaId, sucursalId, EventosDeCrm.TareaCerrada, RegistroDeCrm.VersionDeEvento, RegistroDeCrm.Cuerpo(cerrada, fila.Version), reloj.Ahora), cancelacion);
        return true;
    }
}
