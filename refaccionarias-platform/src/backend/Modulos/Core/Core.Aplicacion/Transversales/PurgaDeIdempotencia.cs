using Plataforma.Compartido;
using Plataforma.Compartido.Datos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Opciones de la purga de <c>core_idempotencia</c> (sección <c>Plataforma:Idempotencia</c>).</summary>
public sealed class OpcionesDePurgaDeIdempotencia
{
    public const string Seccion = "Plataforma:Idempotencia";

    /// <summary>Minutos que espera el servidor tras arrancar antes de la primera purga.</summary>
    public int MinutosAntesDeLaPrimeraPurga { get; set; } = 5;

    /// <summary>Horas entre una purga y la siguiente.</summary>
    public int HorasEntrePurgas { get; set; } = 24;
}

/// <summary>
/// Borra las claves de idempotencia vencidas (24 horas de vigencia, SPEC-CORE-002 §6.3). Una clave vencida ya no protege nada: el filtro la
/// retira al verla, pero las que nadie vuelve a usar se quedan; esta purga las limpia. Borra por lotes, cada uno en su transacción.
/// </summary>
public sealed class PurgarIdempotencia(IConexionOperacion operacion, ComandosSql sql, IReloj reloj)
{
    private const int Lote = 5000;

    public async Task<int> EjecutarAsync(CancellationToken cancelacion)
    {
        var ahora = reloj.Ahora;
        var total = 0;
        while (true)
        {
            var borradas = (await operacion.EjecutarAsync(
                async ct => Resultado.Correcto(await sql.EjecutarAsync("DELETE FROM core_idempotencia WHERE vence_en <= @ahora LIMIT " + Lote, ct, ("@ahora", ahora))),
                cancelacion)).Valor;
            total += borradas;
            if (borradas < Lote)
            {
                return total;
            }
        }
    }
}
