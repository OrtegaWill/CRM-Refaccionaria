using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Valores de la bandeja de salida. La purga solo alcanza a lo ya enviado al central (DEC-139, que sustituye a DEC-096).</summary>
public sealed class OpcionesDeBandeja
{
    public const string Seccion = "Plataforma:Sincronizacion";

    /// <summary>Días que se conserva un evento ya enviado, contados desde que se envió, antes de purgarse. Lo no enviado no se purga nunca (DEC-139).</summary>
    public int DiasDeConservacion { get; set; } = 90;

    /// <summary>Horas entre una purga y la siguiente.</summary>
    public int HorasEntrePurgas { get; set; } = 24;

    /// <summary>Minutos que espera el servidor tras arrancar antes de la primera purga.</summary>
    public int MinutosAntesDeLaPrimeraPurga { get; set; } = 1;
}

/// <summary>
/// La bandeja de salida (SPEC-SYN-001 §13, ADR-009; SPEC-SYN-002 §13.1 y DEC-139): implementa <see cref="IEventos"/>.
/// <list type="bullet">
/// <item><b>Publicar</b> valida el evento y lo acumula en memoria; no toca la base. Así ningún módulo retiene el contador de la sucursal mientras la operación sigue
/// tomando otros bloqueos (existencias, crédito, folio).</item>
/// <item><b>Al final,</b> cuando la operación terminó bien y justo antes de confirmar, se escriben todos juntos, en el orden en que se publicaron, con el
/// <c>operacion_id</c> de la operación. El contador de la sucursal es el último bloqueo que se toma.</item>
/// <item>La secuencia es consecutiva por sucursal y sin huecos: sale de incrementar la fila del contador dentro de la transacción, que espera a otra operación de la
/// misma sucursal y se revierte con la suya. Una operación revertida no deja eventos ni consume números.</item>
/// <item>No se publica fuera de una operación ni después de que la bandeja se escribió: en ambos casos falla.</item>
/// </list>
/// </summary>
public sealed partial class BandejaDeSalida(IConexionOperacion operacion, ComandosSql sql, IGeneradorIdentificador identificadores, FabricaDeOperaciones fabrica, SenalDeEnvio senal, AplicacionEnCurso aplicacion)
    : IEventos, IParticipanteDeOperacion
{
    private const int EventosPorInsercion = 50;

    private readonly List<EventoNuevo> _acumulados = [];
    private bool _inscrita;
    private bool _escrita;

    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$")]
    private static partial Regex FormatoDeTipo();

    /// <returns>
    /// Siempre cero: la secuencia se asigna al final de la operación y ya no se conoce al publicar (SPEC-SYN-002 §13.1). El contrato de CORE dejará de devolverla.
    /// </returns>
    public Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Un evento se publica dentro de la transacción de la operación (ADR-009, ADR-014 D2).");
        }

        if (_escrita)
        {
            throw new InvalidOperationException("La bandeja de salida de esta operación ya se escribió: no se publica después (SPEC-SYN-002 §13.1).");
        }

        if (!FormatoDeTipo().IsMatch(evento.Tipo) || evento.Tipo.Length > 80)
        {
            throw new ArgumentException("El tipo del evento debe ser de la forma modulo.entidad.hecho en minúsculas.", nameof(evento));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(evento.VersionTipo, 1);
        using (JsonDocument.Parse(evento.Cuerpo))
        {
            // Solo valida que el cuerpo sea JSON.
        }

        // En el central, lo que se aplica de una sucursal no vuelve a salir: no hay eco (SPEC-SYN-002 §7.2; IT-419).
        if (aplicacion.Activa)
        {
            return Task.FromResult(0L);
        }

        if (!_inscrita)
        {
            operacion.Inscribir(this);
            _inscrita = true;
        }

        _acumulados.Add(evento);
        return Task.FromResult(0L);
    }

    public async Task AntesDeConfirmarAsync(Guid operacionId, CancellationToken cancelacion)
    {
        _escrita = true;

        // Por sucursal, siempre en el mismo orden de sucursales, para que dos operaciones que publican para varias no se crucen. Dentro de cada una se conserva el
        // orden en que se publicó.
        foreach (var grupo in _acumulados.GroupBy(e => e.SucursalId).OrderBy(g => g.Key))
        {
            var eventos = grupo.ToList();
            var (ultima, epoca) = await ReservarSecuenciasAsync(grupo.Key, eventos.Count, cancelacion);
            var secuencia = ultima - eventos.Count;
            foreach (var lote in eventos.Chunk(EventosPorInsercion))
            {
                secuencia = await InsertarAsync(lote, secuencia, epoca, operacionId, cancelacion);
            }
        }
    }

    public void AlTerminar(bool confirmada)
    {
        // Eventos nuevos confirmados: despierta el envío al central antes del intervalo (SPEC-SYN-002 §8.1 punto 1).
        if (confirmada && _escrita && _acumulados.Count > 0)
        {
            senal.Avisar();
        }

        _acumulados.Clear();
        _inscrita = false;
        _escrita = false;
    }

    /// <returns>
    /// La última secuencia reservada (las <paramref name="cuantas"/> anteriores, hasta ella, son de esta operación) y la época del contador: el evento nace
    /// en ella (SPEC-SYN-002 §8.9; IT-618), y tras restaurar un respaldo es la que dejó el comando <c>nueva-epoca</c>.
    /// </returns>
    private async Task<(long Ultima, int Epoca)> ReservarSecuenciasAsync(Guid sucursalId, int cuantas, CancellationToken cancelacion)
    {
        // La fila del contador se crea la primera vez, en una transacción propia que se confirma de inmediato: crearla dentro de la
        // transacción de la operación hace que dos primeras publicaciones simultáneas se interbloqueen. Con la fila ya creada, la
        // reserva es un UPDATE que espera el bloqueo de la fila y se revierte con la operación (sin huecos).
        if (await sql.ContarAsync("SELECT COUNT(*) FROM syn_bandeja_contador WHERE sucursal_id = @s", cancelacion, ("@s", sucursalId)) == 0)
        {
            await using var propia = fabrica.Nueva();
            var propiaSql = new ComandosSql(propia);
            _ = await propia.EjecutarAsync(
                async ct =>
                {
                    _ = await propiaSql.EjecutarAsync("INSERT IGNORE INTO syn_bandeja_contador (sucursal_id, ultima_secuencia) VALUES (@s, 0)", ct, ("@s", sucursalId));
                    return Resultado.Correcto();
                },
                cancelacion);
        }

        _ = await sql.EjecutarAsync(
            "UPDATE syn_bandeja_contador SET ultima_secuencia = ultima_secuencia + @n WHERE sucursal_id = @s", cancelacion, ("@n", cuantas), ("@s", sucursalId));
        return (await sql.ListarAsync(
            "SELECT ultima_secuencia, epoca FROM syn_bandeja_contador WHERE sucursal_id = @s", l => (l.GetInt64(0), l.GetInt32(1)), cancelacion, ("@s", sucursalId)))[0];
    }

    /// <returns>La secuencia del último evento insertado.</returns>
    private async Task<long> InsertarAsync(EventoNuevo[] lote, long secuenciaAnterior, int epoca, Guid operacionId, CancellationToken cancelacion)
    {
        var auditoria = operacion.Auditoria;
        var texto = new StringBuilder(
            "INSERT INTO syn_bandeja_salida (id, empresa_id, sucursal_id, epoca, secuencia, operacion_id, tipo, version_tipo, cuerpo, ocurrio_en, estado, intentos, creado_por, dispositivo_id) VALUES ");
        var parametros = new List<(string, object?)> { ("@operacion", operacionId), ("@usuario", auditoria.UsuarioId), ("@dispositivo", auditoria.DispositivoId), ("@epoca", epoca) };
        var secuencia = secuenciaAnterior;
        for (var i = 0; i < lote.Length; i++)
        {
            var evento = lote[i];
            secuencia++;
            var n = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _ = texto.Append(i == 0 ? string.Empty : ", ")
                .Append("(@id").Append(n).Append(", @empresa").Append(n).Append(", @sucursal").Append(n).Append(", @epoca, @secuencia").Append(n).Append(", @operacion, @tipo").Append(n)
                .Append(", @version").Append(n).Append(", @cuerpo").Append(n).Append(", @ocurrio").Append(n).Append(", 'pendiente', 0, @usuario, @dispositivo)");
            parametros.Add(("@id" + n, identificadores.Nuevo()));
            parametros.Add(("@empresa" + n, evento.EmpresaId));
            parametros.Add(("@sucursal" + n, evento.SucursalId));
            parametros.Add(("@secuencia" + n, secuencia));
            parametros.Add(("@tipo" + n, evento.Tipo));
            parametros.Add(("@version" + n, evento.VersionTipo));
            parametros.Add(("@cuerpo" + n, evento.Cuerpo));
            parametros.Add(("@ocurrio" + n, evento.OcurrioEn));
        }

        _ = await sql.EjecutarAsync(texto.ToString(), cancelacion, [.. parametros]);
        return secuencia;
    }
}

/// <summary>
/// Purga de la bandeja de salida: borra solo los eventos ya enviados al central, con más días desde su envío que los de conservación (DEC-139, que sustituye a DEC-096;
/// SPEC-SYN-002 §13.1, punto 2) <b>y</b> con secuencia menor o igual a <c>purgable_hasta</c>, lo que el central ya tiene en su último respaldo verificado
/// (SPEC-SYN-002 §8.1; 0 mientras no lo declare, SC-034 T-c). Lo no enviado no se borra nunca, tenga la edad que tenga: sin central, la bandeja no se purga. No toca el contador: la
/// secuencia no se reinicia.
/// </summary>
public sealed class PurgarBandejaDeSalida(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, Microsoft.Extensions.Options.IOptions<OpcionesDeBandeja> opciones)
{
    private const int Lote = 5000;

    public async Task<int> EjecutarAsync(CancellationToken cancelacion)
    {
        var corte = reloj.Ahora - TimeSpan.FromDays(opciones.Value.DiasDeConservacion);
        var total = 0;
        while (true)
        {
            var borrados = (await operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await sql.EjecutarAsync("DELETE FROM syn_bandeja_salida WHERE estado = 'enviado' AND enviado_en < @corte "
                    + "AND secuencia <= COALESCE((SELECT purgable_hasta FROM syn_enlace WHERE vigente = 1), 0) LIMIT " + Lote, ct, ("@corte", corte))),
                cancelacion)).Valor;
            total += borrados;
            if (borrados < Lote)
            {
                return total;
            }
        }
    }
}
