using System.Data;
using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Cómo terminó <c>aplicar-recuperacion</c>.</summary>
public enum FinDeAplicacionDeRecuperacion
{
    /// <summary>Sin enlace vigente: nada que aplicar.</summary>
    SinEnlace,

    /// <summary>Todo lo pendiente quedó aplicado (o no había nada): salida 0.</summary>
    Limpia,

    /// <summary>Algún sobre quedó en revisión (o detenido detrás de uno): salida 1; lo demás se aplicó.</summary>
    ConRevision,

    /// <summary>Otra aplicación de la recuperación corre en este servidor.</summary>
    Ocupada,
}

/// <summary>Un sobre que no se pudo restaurar: su tipo y el motivo (un código, nunca un mensaje de excepción ni datos del negocio).</summary>
public sealed record SobreEnRevision(Guid Id, string Tipo, int Epoca, long Secuencia, string Motivo);

/// <summary>
/// Resultado de <c>aplicar-recuperacion</c>. <see cref="Detenidos"/> son los que no se intentaron por compartir agregado con uno en revisión;
/// <see cref="FoliosSaltados"/> cuenta los folios que el salto dejó sin usar en todas las series.
/// </summary>
public sealed record ResultadoDeAplicacionDeRecuperacion(
    FinDeAplicacionDeRecuperacion Fin, int Aplicados, int Detenidos, long FoliosSaltados, IReadOnlyList<SobreEnRevision> EnRevision);

/// <summary>
/// En la sucursal: aplica lo que <c>recuperar-del-central</c> guardó en <c>syn_bandeja_entrada</c> (SPEC-SYN-002 §8.9 y su enmienda DEC-304; IT-912, R6).
/// Toma los sobres <c>recibido</c> (y los que quedaron <c>enRevision</c>, que se reintentan) de épocas anteriores a la vigente, en orden (época, secuencia),
/// y a cada uno lo restaura el <see cref="IRestauradorDeEvento"/> de su tipo en UNA transacción propia: o quedan todas sus filas y su marca <c>aplicado</c>
/// o ninguna. La bandeja de salida va apagada mientras corre (<see cref="AplicacionEnCurso"/>): nada de lo restaurado sale hacia el central.
/// Sin restaurador, versión sin conversor, referencia que falta o error: el sobre se revierte, queda <c>enRevision</c> con su motivo y se sigue, pero un sobre
/// en revisión detiene a los siguientes que comparten alguna clave (agregado); los de otros agregados se aplican.
/// Folios (DEC-308): lo que el sobre había usado avanza la serie a ese número más <see cref="SaltoDeFolios"/> en la misma transacción
/// (<see cref="IFolios.AvanzarHastaAsync"/> nunca retrocede), así la serie termina en el máximo recuperado más el salto aunque la aplicación se haga en varias
/// corridas; los folios saltados quedan en la bitácora (<c>enlace</c>/<c>folios_saltados_restauracion</c>) y el total en <c>enlace</c>/<c>recuperacion_aplicada</c>.
/// El salto es constante: el mecanismo de parámetros de CORE no lo admite por empresa sin migración (decisión menor A de la ficha).
/// </summary>
public sealed class AplicacionDeLaRecuperacion(
    IConexionOperacion operacion, ICandadoPorClave candado, IReloj reloj, IFolios folios, AplicacionEnCurso aplicacion,
    IEnumerable<IRestauradorDeEvento> restauradores, IEnumerable<IConversorDeEvento> conversores)
{
    public const string Candado = "syn.aplicacion_recuperacion";

    public const string AccionDeBitacora = "recuperacion_aplicada";

    public const string AccionDeRevision = "recuperacion_en_revision";

    public const string AccionDeFoliosSaltados = "folios_saltados_restauracion";

    /// <summary>Folios que se saltan por serie tras lo recuperado (DEC-308).</summary>
    public const int SaltoDeFolios = 100;

    public const string MotivoSinRestaurador = "sinRestaurador";
    public const string MotivoVersion = "version";
    public const string MotivoFalta = "falta";
    public const string MotivoOtraEmpresa = "otraEmpresa";
    public const string MotivoError = "error";
    public const string MotivoSerie = "serie";

    private const int TopeDeConversiones = 100;

    private const string ColumnasDeEvento =
        "id, tipo, version_tipo, organizacion_id, empresa_id, sucursal_id, dispositivo_id, usuario_id, operacion_id, epoca, secuencia, ocurrio_en, CAST(cuerpo AS CHAR)";

    private sealed record Enlace(Guid Id, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, int Epoca);

    private sealed record Desenlace(string Motivo, string? Detalle);

    private sealed record Intento(bool Aplicado, bool Detenido, Desenlace? Desenlace, SobreDeEvento? Sobre, IReadOnlyList<ReferenciaDeEvento> Claves);

    public async Task<ResultadoDeAplicacionDeRecuperacion> EjecutarAsync(CancellationToken cancelacion)
    {
        var sql = new ComandosSql(operacion);
        var enlace = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.PrimeroAsync(
                "SELECT id, organizacion_id, empresa_id, sucursal_id, epoca FROM syn_enlace WHERE vigente = 1",
                l => new Enlace(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetInt32(4)), ct)),
            cancelacion)).Valor;
        if (enlace is null)
        {
            return new ResultadoDeAplicacionDeRecuperacion(FinDeAplicacionDeRecuperacion.SinEnlace, 0, 0, 0, []);
        }

        return await candado.EnExclusivaAsync(
            Candado, enlace.SucursalId.ToString(), ct => AplicarAsync(sql, enlace, ct),
            new ResultadoDeAplicacionDeRecuperacion(FinDeAplicacionDeRecuperacion.Ocupada, 0, 0, 0, []), cancelacion);
    }

    private async Task<ResultadoDeAplicacionDeRecuperacion> AplicarAsync(ComandosSql sql, Enlace enlace, CancellationToken cancelacion)
    {
        var ids = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT id FROM syn_bandeja_entrada WHERE sucursal_id = @s AND empresa_id = @e AND epoca < @vigente AND estado IN (@recibido, @revision) ORDER BY epoca, secuencia",
                l => l.GetGuid(0), ct, ("@s", enlace.SucursalId), ("@e", enlace.EmpresaId), ("@vigente", enlace.Epoca),
                ("@recibido", ReglasDeAplicacion.Recibido), ("@revision", ReglasDeAplicacion.EnRevision))),
            cancelacion)).Valor;

        var bloqueadas = new HashSet<ReferenciaDeEvento>();
        var enRevision = new List<SobreEnRevision>();
        var maximos = new Dictionary<string, long>(StringComparer.Ordinal);
        int aplicados = 0, detenidos = 0;

        // Lo restaurado no vuelve a salir (§7.2: sin eco). La marca vive en el alcance de este comando.
        aplicacion.Activa = true;
        try
        {
            foreach (var id in ids)
            {
                var intento = await IntentarAsync(sql, enlace, id, bloqueadas, maximos, cancelacion);
                if (intento.Aplicado)
                {
                    aplicados++;
                }
                else if (intento.Detenido)
                {
                    detenidos++;
                }
                else if (intento.Desenlace is { } d && intento.Sobre is { } sobre)
                {
                    bloqueadas.UnionWith(intento.Claves);
                    await MarcarEnRevisionAsync(sql, enlace, sobre, d, cancelacion);
                    enRevision.Add(new SobreEnRevision(sobre.Id, sobre.Tipo, sobre.Epoca, sobre.Secuencia, d.Motivo));
                }
            }
        }
        finally
        {
            aplicacion.Activa = false;
        }

        var saltados = ids.Count == 0 ? 0 : await RegistrarAsync(enlace, maximos, aplicados, detenidos, enRevision.Count, cancelacion);
        return new ResultadoDeAplicacionDeRecuperacion(
            enRevision.Count + detenidos > 0 ? FinDeAplicacionDeRecuperacion.ConRevision : FinDeAplicacionDeRecuperacion.Limpia, aplicados, detenidos, saltados, enRevision);
    }

    /// <summary>Un sobre, en una transacción: restaura, avanza las series y lo marca aplicado; si algo falla, se revierte completo y regresa su desenlace.</summary>
    private async Task<Intento> IntentarAsync(
        ComandosSql sql, Enlace enlace, Guid id, HashSet<ReferenciaDeEvento> bloqueadas, Dictionary<string, long> maximos, CancellationToken cancelacion)
    {
        Intento intento = new(false, false, null, null, []);
        Dictionary<string, long> propios = [];
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                intento = new Intento(false, false, null, null, []);
                propios.Clear();
                var leidos = await sql.ListarAsync(
                    $"SELECT {ColumnasDeEvento} FROM syn_bandeja_entrada WHERE id = @id AND sucursal_id = @s AND estado IN (@recibido, @revision) FOR UPDATE",
                    l => new SobreDeEvento(
                        l.GetGuid(0), l.GetString(1), l.GetInt32(2), l.GetGuid(3), l.GetGuid(4), l.GetGuid(5), l.IsDBNull(6) ? null : l.GetGuid(6),
                        l.IsDBNull(7) ? null : l.GetGuid(7), l.IsDBNull(8) ? l.GetGuid(0) : l.GetGuid(8), l.GetInt32(9), l.GetInt64(10),
                        new DateTimeOffset(DateTime.SpecifyKind(l.GetDateTime(11), DateTimeKind.Utc)), l.GetString(12)),
                    ct, ("@id", id), ("@s", enlace.SucursalId), ("@recibido", ReglasDeAplicacion.Recibido), ("@revision", ReglasDeAplicacion.EnRevision));
                var sobre = leidos.Count > 0 ? leidos[0] : null;
                if (sobre is null)
                {
                    return Resultado.Correcto();
                }

                if (sobre.OrganizacionId != enlace.OrganizacionId || sobre.EmpresaId != enlace.EmpresaId || sobre.SucursalId != enlace.SucursalId)
                {
                    intento = new Intento(false, false, new Desenlace(MotivoOtraEmpresa, null), sobre, []);
                    return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                }

                var (preparado, restaurador, motivo) = Preparar(sobre);
                if (preparado is null || restaurador is null)
                {
                    intento = new Intento(false, false, new Desenlace(motivo!, null), sobre, []);
                    return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                }

                var claves = restaurador.Claves(preparado);
                if (claves.Any(bloqueadas.Contains))
                {
                    intento = new Intento(false, true, null, sobre, claves);
                    return Resultado.Correcto();
                }

                if (TopeDeFilas.Excede(preparado.Datos) is not null)
                {
                    intento = new Intento(false, false, new Desenlace(MotivoError, TopeDeFilas.Codigo), sobre, claves);
                    return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                }

                ResultadoDeRestauracion resultado;
                try
                {
                    resultado = await restaurador.RestaurarAsync(preparado, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException && !ErroresDeBloqueo.Es(ex) && operacion.Conexion.State == ConnectionState.Open && ex is not DbException { IsTransient: true })
                {
                    // El detalle es el tipo de la excepción, no su mensaje: podría citar datos del negocio o la cadena de conexión.
                    resultado = ResultadoDeRestauracion.Error(ex.GetType().Name);
                }

                if (resultado.Tipo != TipoDeAplicacion.Aplicado)
                {
                    var m = resultado.Tipo switch { TipoDeAplicacion.Falta => MotivoFalta, TipoDeAplicacion.OtraEmpresa => MotivoOtraEmpresa, _ => MotivoError };
                    intento = new Intento(false, false, new Desenlace(m, resultado.Referencia is { } r ? r.Tipo : resultado.Detalle), sobre, claves);
                    return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                }

                foreach (var f in resultado.Folios)
                {
                    propios[f.TipoDocumento] = Math.Max(propios.GetValueOrDefault(f.TipoDocumento), f.Numero);
                }

                foreach (var (tipo, maximo) in propios)
                {
                    var avance = await folios.AvanzarHastaAsync(sobre.SucursalId, tipo, maximo + SaltoDeFolios, ct);
                    if (!avance.EsCorrecto)
                    {
                        intento = new Intento(false, false, new Desenlace(MotivoSerie, tipo), sobre, claves);
                        return Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                    }
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE syn_bandeja_entrada SET estado = @aplicado, aplicado_en = @ahora WHERE id = @id AND sucursal_id = @s",
                    ct, ("@aplicado", ReglasDeAplicacion.Aplicado), ("@ahora", reloj.Ahora), ("@id", id), ("@s", enlace.SucursalId));
                intento = new Intento(true, false, null, sobre, claves);
                return Resultado.Correcto();
            },
            cancelacion);

        if (intento.Aplicado)
        {
            foreach (var (tipo, maximo) in propios)
            {
                maximos[tipo] = Math.Max(maximos.GetValueOrDefault(tipo), maximo);
            }
        }

        return intento;
    }

    /// <summary>El sobre en una versión que su restaurador sabe restaurar, o el motivo por el que no se puede.</summary>
    private (SobreDeEvento? Sobre, IRestauradorDeEvento? Restaurador, string? Motivo) Preparar(SobreDeEvento sobre)
    {
        var restaurador = restauradores.FirstOrDefault(r => r.Tipos.Contains(sobre.Tipo, StringComparer.Ordinal));
        if (restaurador is null)
        {
            return (null, null, MotivoSinRestaurador);
        }

        var actual = sobre;
        for (var paso = 0; !restaurador.Versiones.Contains(actual.Version); paso++)
        {
            var conversor = conversores.FirstOrDefault(c => c.Tipo == actual.Tipo && c.DeVersion == actual.Version);
            if (conversor is null || paso >= TopeDeConversiones)
            {
                return (null, restaurador, MotivoVersion);
            }

            actual = actual with { Version = actual.Version + 1, Datos = conversor.Convertir(actual.Datos) };
        }

        return (actual, restaurador, null);
    }

    /// <summary>El sobre fallido queda <c>enRevision</c> (su transacción ya se revirtió) y se anota por qué, sin datos del negocio.</summary>
    private async Task MarcarEnRevisionAsync(ComandosSql sql, Enlace enlace, SobreDeEvento sobre, Desenlace desenlace, CancellationToken cancelacion) =>
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_bandeja_entrada SET estado = @revision WHERE id = @id AND sucursal_id = @s AND estado IN (@recibido, @revision)",
                    ct, ("@revision", ReglasDeAplicacion.EnRevision), ("@id", sobre.Id), ("@s", enlace.SucursalId), ("@recibido", ReglasDeAplicacion.Recibido));
                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, AccionDeRevision, null,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                    {
                        ["sobreId"] = sobre.Id,
                        ["tipo"] = sobre.Tipo,
                        ["epoca"] = sobre.Epoca,
                        ["secuencia"] = sobre.Secuencia,
                        ["motivo"] = desenlace.Motivo,
                        ["detalle"] = desenlace.Detalle,
                    }),
                    null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, reloj.Ahora);
                return Resultado.Correcto();
            },
            cancelacion);

    /// <summary>Bitácora de la corrida: un asiento por serie con los folios saltados y el total aplicado. Devuelve cuántos folios se saltaron.</summary>
    private async Task<long> RegistrarAsync(Enlace enlace, Dictionary<string, long> maximos, int aplicados, int detenidos, int enRevision, CancellationToken cancelacion)
    {
        long saltados = 0;
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                saltados = 0;
                foreach (var (tipo, maximo) in maximos.OrderBy(m => m.Key, StringComparer.Ordinal))
                {
                    // Sin avanzar nada: con destino 1 devuelve el siguiente vigente de la serie.
                    var siguiente = (await folios.AvanzarHastaAsync(enlace.SucursalId, tipo, 0, ct)).Valor;
                    var hasta = siguiente - 1;
                    if (hasta <= maximo)
                    {
                        continue;
                    }

                    saltados += hasta - maximo;
                    await EscritorDeBitacora.EscribirAsync(
                        operacion, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, AccionDeFoliosSaltados, null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                        {
                            ["tipoDocumento"] = tipo,
                            ["desde"] = maximo + 1,
                            ["hasta"] = hasta,
                            ["motivo"] = "no usados por restauración",
                        }),
                        null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, reloj.Ahora);
                }

                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, AccionDeBitacora, null,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?>
                    {
                        ["aplicados"] = aplicados,
                        ["enRevision"] = enRevision,
                        ["detenidos"] = detenidos,
                        ["foliosSaltados"] = saltados,
                    }),
                    null, null, null, ct, enlace.EmpresaId, enlace.SucursalId, reloj.Ahora);
                return Resultado.Correcto();
            },
            cancelacion);
        return saltados;
    }
}
