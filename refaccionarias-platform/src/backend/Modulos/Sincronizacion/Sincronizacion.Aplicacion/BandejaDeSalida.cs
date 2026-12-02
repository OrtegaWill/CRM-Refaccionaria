using System.Text.Json;
using System.Text.RegularExpressions;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Valores de la bandeja de salida. La conservación de 90 días es la adoptada por omisión mientras no exista el central (DEC-096, revisable).</summary>
public sealed class OpcionesDeBandeja
{
    public const string Seccion = "Plataforma:Sincronizacion";

    /// <summary>Días que se conserva un evento antes de purgarse (DEC-096).</summary>
    public int DiasDeConservacion { get; set; } = 90;

    /// <summary>Horas entre una purga y la siguiente.</summary>
    public int HorasEntrePurgas { get; set; } = 24;

    /// <summary>Minutos que espera el servidor tras arrancar antes de la primera purga.</summary>
    public int MinutosAntesDeLaPrimeraPurga { get; set; } = 1;
}

/// <summary>
/// La bandeja de salida (SPEC-SYN-001 §13, SYN-001b, ADR-009): implementa <see cref="IEventos"/>. Escribe el evento con el SQL de la
/// operación en curso, de modo que existe solo si la operación se confirma. La secuencia es consecutiva por sucursal y sin huecos aunque
/// haya concurrencia: se toma incrementando la fila del contador de la sucursal, que queda bloqueada hasta que la transacción termina
/// (otra transacción de la misma sucursal espera) y se revierte con ella.
/// </summary>
public sealed partial class BandejaDeSalida(IConexionOperacion operacion, ComandosSql sql, IGeneradorIdentificador identificadores, FabricaDeOperaciones fabrica) : IEventos
{
    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$")]
    private static partial Regex FormatoDeTipo();

    public async Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Un evento se publica dentro de la transacción de la operación (ADR-009, ADR-014 D2).");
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

        // La fila del contador se crea la primera vez, en una transacción propia que se confirma de inmediato: crearla dentro de la
        // transacción de la operación hace que dos primeras publicaciones simultáneas se interbloqueen. Con la fila ya creada, la
        // reserva es un UPDATE que espera el bloqueo de la fila y se revierte con la operación (sin huecos).
        if (await sql.ContarAsync("SELECT COUNT(*) FROM syn_bandeja_contador WHERE sucursal_id = @s", cancelacion, ("@s", evento.SucursalId)) == 0)
        {
            await using var propia = fabrica.Nueva();
            var propiaSql = new ComandosSql(propia);
            _ = await propia.EjecutarAsync(
                async ct =>
                {
                    _ = await propiaSql.EjecutarAsync("INSERT IGNORE INTO syn_bandeja_contador (sucursal_id, ultima_secuencia) VALUES (@s, 0)", ct, ("@s", evento.SucursalId));
                    return Resultado.Correcto();
                },
                cancelacion);
        }

        _ = await sql.EjecutarAsync("UPDATE syn_bandeja_contador SET ultima_secuencia = ultima_secuencia + 1 WHERE sucursal_id = @s", cancelacion, ("@s", evento.SucursalId));
        var secuencia = Convert.ToInt64(
            await sql.EscalarAsync("SELECT ultima_secuencia FROM syn_bandeja_contador WHERE sucursal_id = @s", cancelacion, ("@s", evento.SucursalId)),
            System.Globalization.CultureInfo.InvariantCulture);

        var auditoria = operacion.Auditoria;
        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_bandeja_salida (id, empresa_id, sucursal_id, secuencia, tipo, version_tipo, cuerpo, ocurrio_en, estado, intentos, creado_por, dispositivo_id) "
            + "VALUES (@id, @empresa, @sucursal, @secuencia, @tipo, @version, @cuerpo, @ocurrio, 'pendiente', 0, @usuario, @dispositivo)",
            cancelacion,
            ("@id", identificadores.Nuevo()),
            ("@empresa", evento.EmpresaId),
            ("@sucursal", evento.SucursalId),
            ("@secuencia", secuencia),
            ("@tipo", evento.Tipo),
            ("@version", evento.VersionTipo),
            ("@cuerpo", evento.Cuerpo),
            ("@ocurrio", evento.OcurrioEn),
            ("@usuario", auditoria.UsuarioId),
            ("@dispositivo", auditoria.DispositivoId));
        return secuencia;
    }
}

/// <summary>
/// Purga de la bandeja de salida por antigüedad (DEC-096; modelo-fisico §6, «en instalaciones sin central, purga por antigüedad»). No toca el
/// contador: la secuencia no se reinicia.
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
                async ct => Resultado.Correcto(await sql.EjecutarAsync("DELETE FROM syn_bandeja_salida WHERE ocurrio_en < @corte LIMIT " + Lote, ct, ("@corte", corte))),
                cancelacion)).Valor;
            total += borrados;
            if (borrados < Lote)
            {
                return total;
            }
        }
    }
}
