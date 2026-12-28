using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Editar el encabezado y la recepción de una orden y registrar su aceptación (SPEC-TAL-001 §6.1 punto 4; CP-TAL-51). Toda operación toma la orden con <c>FOR UPDATE</c>, compara la versión,
/// escribe, deja su renglón en la bitácora de la orden y publica <c>tal.orden.actualizada</c> en la misma transacción.
/// </summary>
public sealed class EditarOrden(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, IUnidades unidades, IArchivosVinculados archivos, ReglasDeRecepcion reglas, AbrirOrden abrir, ConsultarOrdenes consulta,
    RegistroDeTaller registro, IReloj reloj)
{
    public const string EntidadDeFirma = ArchivosDeFirmaDeIngreso.NombreDeEntidad;
    public const int NombreMaximo = 200;
    public const int MotivoDeAceptacionMaximo = 300;

    private void RequerirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("La operación se ejecuta dentro de la transacción de la operación.");
        }
    }

    private async Task<Resultado<(FilaDeOrden Orden, Actor Actor)>> BloquearAsync(Guid id, int? version)
    {
        var actor = Actor.De(contexto.SesionRequerida);
        var orden = await consulta.CargarAsync(id, bloquear: true, CancellationToken.None);
        if (orden is null)
        {
            return Resultado.Fallo<(FilaDeOrden, Actor)>(ErroresTaller.NoExiste("La orden"));
        }

        if (version is not { } v)
        {
            return Resultado.Fallo<(FilaDeOrden, Actor)>(ErroresTaller.DatoInvalido("version", "Es obligatoria: la que se consultó."));
        }

        if (EstadosDeOrden.EsFinal(orden.Estado))
        {
            return Resultado.Fallo<(FilaDeOrden, Actor)>(ErroresTaller.Cerrada(orden.Estado));
        }

        return v != orden.Version ? Resultado.Fallo<(FilaDeOrden, Actor)>(ErroresTaller.VersionObsoleta("La orden")) : Resultado.Correcto((orden, actor));
    }

    private async Task<Orden> DominioAsync(FilaDeOrden o)
    {
        var ultimo = await UltimoNumeroDeEventoAsync(o.Id, CancellationToken.None);
        return Orden.Rehidratar(o.Estado, o.EstadoDesde.UtcDateTime, ultimo);
    }

    /// <summary>El último número de la bitácora de la orden, solo dentro de la empresa y la sucursal de la sesión (BR-CORE-001 y 002); 0 si la orden no es de ahí.</summary>
    public async Task<int> UltimoNumeroDeEventoAsync(Guid ordenId, CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        return (int)await sql.ContarAsync(
            "SELECT COALESCE(MAX(numero), 0) FROM tal_orden_evento WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
            ("@o", ordenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    private async Task<OrdenDetalle> TerminarAsync(Actor actor, FilaDeOrden antes, Orden dominio, string accion, CancellationToken ct)
    {
        await registro.RenglonesAsync(actor, antes.Id, dominio, ct);
        var despues = (await consulta.ObtenerAsync(antes.Id, ct, conAlcance: false))!;
        await registro.BitacoraAsync(
            "tal_orden", antes.Id, accion, new Dictionary<string, object?> { ["version"] = antes.Version, ["sinAceptacion"] = antes.SinAceptacion },
            new Dictionary<string, object?> { ["version"] = despues.Version, ["sinAceptacion"] = despues.SinAceptacion }, ct);
        await registro.EventoAsync(actor, EventosDeTaller.OrdenActualizada, AbrirOrden.CuerpoDeEvento(despues), ct);
        return despues;
    }

    // ---------- Encabezado ----------

    public async Task<Resultado<OrdenDetalle>> EditarEncabezadoAsync(Guid id, EditarOrdenPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var bloqueada = await BloquearAsync(id, p.Version);
        if (!bloqueada.EsCorrecto)
        {
            return Resultado.Fallo<OrdenDetalle>(bloqueada.Error!);
        }

        var (actual, actor) = bloqueada.Valor;
        bool Presente(string campo) => p.Presentes?.Contains(campo) == true;
        var errores = new List<DetalleError>();
        var motivo = Presente("motivoIngreso") ? Utiles.Limpio(p.MotivoIngreso) : actual.MotivoIngreso;
        if (motivo is null || motivo.Length > AbrirOrden.MotivoMaximo)
        {
            errores.Add(new DetalleError("motivoIngreso", $"Es obligatorio y admite hasta {AbrirOrden.MotivoMaximo} caracteres."));
        }

        var sintomas = Presente("sintomas") ? Utiles.Limpio(p.Sintomas) : actual.Sintomas;
        if (sintomas is { Length: > AbrirOrden.MotivoMaximo })
        {
            errores.Add(new DetalleError("sintomas", $"Admite hasta {AbrirOrden.MotivoMaximo} caracteres."));
        }

        var promesa = Presente("fechaPrometida") ? p.FechaPrometida : actual.FechaPrometida;
        if (errores.Count > 0)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.DatosInvalidos(errores));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_orden SET motivo_ingreso = @m, sintomas = @sint, fecha_prometida = @prom, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(("@m", motivo), ("@sint", sintomas), ("@prom", promesa is { } f ? Utiles.Truncar(f) : null), ("@i", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var dominio = await DominioAsync(actual);
        var cambiaPromesa = promesa != actual.FechaPrometida;
        dominio.Registrar(
            "editar", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, System.Text.Json.JsonSerializer.Serialize(new { fechaPrometidaAnterior = cambiaPromesa ? actual.FechaPrometida : null, cambiaPromesa })));
        return Resultado.Correcto(await TerminarAsync(actor, actual, dominio, "editar", ct));
    }

    // ---------- Recepción ----------

    public async Task<Resultado<OrdenDetalle>> EditarRecepcionAsync(Guid id, EditarRecepcionPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var bloqueada = await BloquearAsync(id, p.Version);
        if (!bloqueada.EsCorrecto)
        {
            return Resultado.Fallo<OrdenDetalle>(bloqueada.Error!);
        }

        var (actual, actor) = bloqueada.Valor;
        var recepcion = await consulta.CargarRecepcionAsync(id, ct);
        if (recepcion is null)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.NoExiste("La recepción"));
        }

        if (recepcion.AceptacionArchivoId is not null)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.YaAceptada());
        }

        if (actual.Estado is not (EstadosDeOrden.Recibida or EstadosDeOrden.EnDiagnostico))
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.TransicionInvalida(actual.Estado, EstadosDeOrden.Recibida));
        }

        var r = p.Recepcion;
        var forma = ReglasDeRecepcion.ValidarForma(r);
        if (forma.Count > 0)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.DatosInvalidos(forma));
        }

        var validada = await reglas.ValidarAsync(actor.EmpresaId, actual.UnidadTipoId, actual.Sintomas, actual.FechaPrometida, r, recepcion.ListaId, ct);
        if (!validada.EsCorrecto)
        {
            return Resultado.Fallo<OrdenDetalle>(validada.Error!);
        }

        var lectura = r.LecturaUso;
        var nota = Utiles.Limpio(r.LecturaMenorNota);
        if (lectura is { } l && lectura != recepcion.LecturaUso)
        {
            var unidad = await unidades.ObtenerAsync(actor.EmpresaId, actual.UnidadId, ct);
            var esMenor = unidad?.LecturaUso is { } ultima && l < ultima;
            if (esMenor && nota is null)
            {
                return Resultado.Fallo<OrdenDetalle>(ErroresTaller.LecturaMenorQueLaUltima(unidad!.LecturaUso!.Value));
            }

            var guardada = await unidades.RegistrarLecturaAsync(actor.EmpresaId, actual.UnidadId, l, esMenor, ct);
            if (!guardada.EsCorrecto)
            {
                return Resultado.Fallo<OrdenDetalle>(guardada.Error!);
            }
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var origen = Utiles.Origen(actor, ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_recepcion SET lectura_uso = @lec, lectura_menor_nota = @nota, nivel_combustible = @comb, condiciones = @cond, observaciones = @obs, lista_id = @lista, {Utiles.AsignacionDeCambio} "
            + "WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s",
            ct, origen.Con(("@lec", lectura), ("@nota", nota), ("@comb", r.NivelCombustible), ("@cond", Utiles.Limpio(r.Condiciones)), ("@obs", Utiles.Limpio(r.Observaciones)), ("@lista", validada.Valor?.Id ?? recepcion.ListaId),
                ("@o", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        if (r.Respuestas is not null)
        {
            var lista = validada.Valor ?? (recepcion.ListaId is { } guardada ? await reglas.CargarListaAsync(actor.EmpresaId, guardada, ct) : null);
            await abrir.GuardarRespuestasAsync(actor, id, lista, r.Respuestas, await consulta.CargarRespuestasAsync(id, ct), origen, ct);
        }

        if (r.Pertenencias is not null)
        {
            await abrir.GuardarPertenenciasAsync(actor, id, r.Pertenencias, await consulta.CargarPertenenciasAsync(id, ct), origen, ct);
        }

        _ = await sql.EjecutarAsync(
            $"UPDATE tal_orden SET {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct, origen.Con(("@i", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        var dominio = await DominioAsync(actual);
        dominio.Registrar("editar_recepcion", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, nota));
        return Resultado.Correcto(await TerminarAsync(actor, actual, dominio, "editar_recepcion", ct));
    }

    // ---------- Aceptación ----------

    public async Task<Resultado<OrdenDetalle>> AceptarAsync(Guid id, AceptarPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        RequerirTransaccion();
        var bloqueada = await BloquearAsync(id, p.Version);
        if (!bloqueada.EsCorrecto)
        {
            return Resultado.Fallo<OrdenDetalle>(bloqueada.Error!);
        }

        var (actual, actor) = bloqueada.Valor;
        var conFirma = p.Nombre is not null || p.ArchivoId is not null || p.Huella is not null;
        var conMotivo = p.SinAceptacionMotivo is not null;
        if (conFirma == conMotivo)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.DatoInvalido("aceptacion", "Mande la firma (nombre, archivoId y huella) o el motivo de no tenerla, pero no las dos ni ninguna."));
        }

        var errores = new List<DetalleError>();
        if (conFirma)
        {
            if (string.IsNullOrWhiteSpace(p.Nombre) || p.Nombre.Trim().Length > NombreMaximo)
            {
                errores.Add(new DetalleError("nombre", $"Es obligatorio y admite hasta {NombreMaximo} caracteres."));
            }

            if (p.ArchivoId is null || p.ArchivoId == Guid.Empty)
            {
                errores.Add(new DetalleError("archivoId", "Es obligatorio."));
            }

            if (string.IsNullOrWhiteSpace(p.Huella))
            {
                errores.Add(new DetalleError("huella", "Es obligatoria: la que devolvió la recepción."));
            }
        }
        else if (string.IsNullOrWhiteSpace(p.SinAceptacionMotivo) || p.SinAceptacionMotivo.Trim().Length > MotivoDeAceptacionMaximo)
        {
            errores.Add(new DetalleError("sinAceptacionMotivo", $"Es obligatorio y admite hasta {MotivoDeAceptacionMaximo} caracteres."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.DatosInvalidos(errores));
        }

        var recepcion = await consulta.CargarRecepcionAsync(id, ct);
        if (recepcion is null)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.NoExiste("La recepción"));
        }

        if (recepcion.AceptacionArchivoId is not null)
        {
            return Resultado.Fallo<OrdenDetalle>(ErroresTaller.YaAceptada());
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var origen = Utiles.Origen(actor, ahora);
        var dominio = await DominioAsync(actual);
        if (conFirma)
        {
            var respuestas = await consulta.CargarRespuestasAsync(id, ct);
            var pertenencias = await consulta.CargarPertenenciasAsync(id, ct);
            var huellaActual = HuellaDeRecepcion.Calcular(ConsultarOrdenes.Contenido(actual, recepcion, respuestas, pertenencias));
            if (!string.Equals(huellaActual, p.Huella!.Trim(), StringComparison.Ordinal))
            {
                return Resultado.Fallo<OrdenDetalle>(ErroresTaller.CambioDeRecepcion());
            }

            var vinculados = await archivos.ObtenerAsync(EntidadDeFirma, id, [p.ArchivoId!.Value], ct);
            if (vinculados.Count != 1 || vinculados[0].Id != p.ArchivoId || !(vinculados[0].Tipo.StartsWith("image/", StringComparison.Ordinal) || vinculados[0].Tipo == "application/pdf"))
            {
                return Resultado.Fallo<OrdenDetalle>(ErroresTaller.ArchivoInvalido("archivoId"));
            }

            _ = await sql.EjecutarAsync(
                $"UPDATE tal_recepcion SET aceptacion_archivo_id = @a, aceptacion_nombre = @n, aceptacion_momento = @ahora, aceptacion_huella = @h, sin_aceptacion_motivo = NULL, {Utiles.AsignacionDeCambio} "
                + "WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
                origen.Con(("@a", p.ArchivoId), ("@n", p.Nombre!.Trim()), ("@h", huellaActual), ("@o", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_orden SET sin_aceptacion = 0, {Utiles.AsignacionDeCambio} WHERE id = @o AND empresa_id = @e AND sucursal_id = @s", ct, origen.Con(("@o", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
            dominio.Registrar("aceptar", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, null, System.Text.Json.JsonSerializer.Serialize(new { archivoId = p.ArchivoId, huella = huellaActual })));
        }
        else
        {
            var motivo = p.SinAceptacionMotivo!.Trim();
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_recepcion SET sin_aceptacion_motivo = @m, {Utiles.AsignacionDeCambio} WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s", ct,
                origen.Con(("@m", motivo), ("@o", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
            _ = await sql.EjecutarAsync(
                $"UPDATE tal_orden SET {Utiles.AsignacionDeCambio} WHERE id = @o AND empresa_id = @e AND sucursal_id = @s", ct, origen.Con(("@o", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
            dominio.Registrar("sin_aceptacion", new ContextoDeCambio(actor.UsuarioId, actor.DispositivoId, ahora.UtcDateTime, motivo));
        }

        return Resultado.Correcto(await TerminarAsync(actor, actual, dominio, conFirma ? "aceptar" : "sin_aceptacion", ct));
    }
}
