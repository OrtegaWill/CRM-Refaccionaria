using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Plataforma.Compartido.Datos;

namespace Plataforma.Core.Infraestructura.Datos;

/// <summary>
/// Une un contexto de datos a la transacción de la operación (ADR-014 D2). No guarda estado: busca la operación dueña de
/// la conexión del comando, así una sola instancia sirve a todos los contextos y el ORM conserva su caché de servicios.
/// <list type="bullet">
/// <item>Todo comando creado mientras hay transacción en curso se ejecuta dentro de ella.</item>
/// <item>El contexto no abre su propia transacción al guardar (la abre la operación) y no puede guardar sin ella.</item>
/// </list>
/// </summary>
public sealed class InterceptorDeOperacion : DbCommandInterceptor, ISaveChangesInterceptor
{
    public override DbCommand CommandCreated(CommandEndEventData eventData, DbCommand result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Transaction is null && ConexionOperacion.De(result.Connection)?.Transaccion is { } transaccion)
        {
            result.Transaction = transaccion;
        }

        return result;
    }

    public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Preparar(eventData);
        return result;
    }

    public ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Preparar(eventData);
        return ValueTask.FromResult(result);
    }

    private static void Preparar(DbContextEventData eventData)
    {
        var contexto = eventData.Context ?? throw new InvalidOperationException("El evento no trae contexto.");
        var operacion = ConexionOperacion.De(contexto.Database.GetDbConnection());
        if (operacion?.Transaccion is null)
        {
            throw new InvalidOperationException(
                "Toda escritura va dentro de la transacción de la operación: use IConexionOperacion.EjecutarAsync (ADR-014 D2).");
        }

        contexto.Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
    }
}
