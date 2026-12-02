using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Plataforma.Compartido.Datos;

/// <summary>
/// Cómo se registra en la bitácora una entidad (SPEC-CORE-002 §11). <paramref name="Entidad"/> es el nombre con que aparece;
/// <paramref name="Excluidos"/> son los campos que nunca se escriben (contraseñas y secretos); <paramref name="Accion"/> decide el nombre de
/// la acción a partir de lo que cambió (por omisión «alta», «cambio» y «baja»); <paramref name="EntidadId"/> permite registrar bajo otra
/// entidad (los permisos de un rol, bajo el rol). <paramref name="Secretos"/> son campos (con el nombre con que se anotan) cuyo valor nunca se escribe pero cuyo cambio sí
/// se anota (<c>[modificado]</c>), para que un restablecimiento de contraseña deje huella sin dejar la contraseña.
/// </summary>
public sealed record ReglaDeBitacora(
    string Entidad,
    IReadOnlySet<string> Excluidos,
    Func<TipoDeCambio, IReadOnlyDictionary<string, object?>, IReadOnlyDictionary<string, object?>, string>? Accion = null,
    Func<EntityEntry, Guid>? EntidadId = null,
    IReadOnlyDictionary<string, string>? Secretos = null);

public enum TipoDeCambio
{
    Alta,
    Cambio,
    Baja,
}

/// <summary>
/// Bitácora automática en la capa de datos (BR-CORE-003, BR-CORE-012): por cada alta, cambio o baja de una entidad con regla, escribe
/// en <c>core_bitacora</c> los campos que cambiaron, con su valor anterior y su valor nuevo, dentro de la misma transacción que el
/// cambio. Solo inserta: no hay forma de modificar ni borrar un registro. Quien actúa sale del contexto de auditoría de la operación
/// o, si falta, de quién creó o cambió la entidad.
/// </summary>
public sealed class InterceptorDeBitacora(IReadOnlyDictionary<Type, ReglaDeBitacora> reglas) : SaveChangesInterceptor
{
    private static readonly HashSet<string> Ruido = new(StringComparer.Ordinal) { "Version", "ActualizadoEn", "ActualizadoPor" };

    private readonly ConditionalWeakTable<DbContext, List<Pendiente>> _pendientes = [];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Reunir(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Reunir(eventData.Context);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await EscribirAsync(eventData.Context, cancellationToken);
        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        EscribirAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context is { } contexto)
        {
            _pendientes.Remove(contexto);
        }
    }

    private void Reunir(DbContext? contexto)
    {
        if (contexto is null)
        {
            return;
        }

        var lista = new List<Pendiente>();
        foreach (var entrada in contexto.ChangeTracker.Entries())
        {
            if (entrada.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)
                || !reglas.TryGetValue(entrada.Entity.GetType(), out var regla))
            {
                continue;
            }

            var tipo = entrada.State switch { EntityState.Added => TipoDeCambio.Alta, EntityState.Deleted => TipoDeCambio.Baja, _ => TipoDeCambio.Cambio };
            var anteriores = new Dictionary<string, object?>();
            var nuevos = new Dictionary<string, object?>();
            foreach (var propiedad in entrada.Properties)
            {
                var nombre = propiedad.Metadata.Name;
                if (regla.Secretos is not null && regla.Secretos.TryGetValue(nombre, out var anotado))
                {
                    if (tipo == TipoDeCambio.Cambio && propiedad.IsModified && !Equals(propiedad.OriginalValue, propiedad.CurrentValue))
                    {
                        nuevos[anotado] = "[modificado]";
                    }

                    continue;
                }

                if (regla.Excluidos.Contains(nombre) || (tipo == TipoDeCambio.Cambio && Ruido.Contains(nombre)))
                {
                    continue;
                }

                switch (tipo)
                {
                    case TipoDeCambio.Alta:
                        nuevos[Camel(nombre)] = Valor(propiedad.CurrentValue);
                        break;
                    case TipoDeCambio.Baja:
                        anteriores[Camel(nombre)] = Valor(propiedad.OriginalValue);
                        break;
                    default:
                        if (propiedad.IsModified && !Equals(propiedad.OriginalValue, propiedad.CurrentValue))
                        {
                            anteriores[Camel(nombre)] = Valor(propiedad.OriginalValue);
                            nuevos[Camel(nombre)] = Valor(propiedad.CurrentValue);
                        }

                        break;
                }
            }

            if (tipo == TipoDeCambio.Cambio && nuevos.Count == 0)
            {
                continue;
            }

            var id = regla.EntidadId?.Invoke(entrada) ?? (Guid)entrada.Property("Id").CurrentValue!;
            var actor = tipo switch { TipoDeCambio.Alta => Propiedad(entrada, "CreadoPor"), TipoDeCambio.Cambio => Propiedad(entrada, "ActualizadoPor"), _ => null };
            lista.Add(new Pendiente(
                regla.Entidad, id, regla.Accion?.Invoke(tipo, anteriores, nuevos) ?? NombreDeAccion(tipo), anteriores, nuevos, actor, Propiedad(entrada, "DispositivoId"),
                Propiedad(entrada, "EmpresaId"), Propiedad(entrada, "SucursalId")));
        }

        if (lista.Count > 0)
        {
            _pendientes.AddOrUpdate(contexto, lista);
        }
    }

    private async Task EscribirAsync(DbContext? contexto, CancellationToken cancelacion)
    {
        if (contexto is null || !_pendientes.TryGetValue(contexto, out var lista))
        {
            return;
        }

        _pendientes.Remove(contexto);
        var operacion = ConexionOperacion.De(contexto.Database.GetDbConnection())
            ?? throw new InvalidOperationException("La bitácora automática exige una conexión de operación (ADR-014 D2).");
        foreach (var p in lista)
        {
            await EscritorDeBitacora.EscribirAsync(
                operacion, p.Entidad, p.EntidadId, p.Accion, EscritorDeBitacora.Serializar(p.Anteriores), EscritorDeBitacora.Serializar(p.Nuevos),
                p.Actor, p.Dispositivo, null, cancelacion, p.Empresa, p.Sucursal);
        }
    }

    private static Guid? Propiedad(EntityEntry entrada, string nombre) =>
        entrada.Metadata.FindProperty(nombre) is not null ? entrada.Property(nombre).CurrentValue as Guid? : null;

    private static string NombreDeAccion(TipoDeCambio tipo) => tipo switch { TipoDeCambio.Alta => "alta", TipoDeCambio.Baja => "baja", _ => "cambio" };

    private static string Camel(string nombre) => JsonNamingPolicy.CamelCase.ConvertName(nombre);

    private static object? Valor(object? valor) => valor switch
    {
        null => null,
        DateTimeOffset f => f.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("O", CultureInfo.InvariantCulture),
        Enum e => JsonNamingPolicy.CamelCase.ConvertName(e.ToString()),
        Guid g => g.ToString(),
        _ => valor,
    };

    private sealed record Pendiente(
        string Entidad,
        Guid EntidadId,
        string Accion,
        Dictionary<string, object?> Anteriores,
        Dictionary<string, object?> Nuevos,
        Guid? Actor,
        Guid? Dispositivo,
        Guid? Empresa,
        Guid? Sucursal);
}
