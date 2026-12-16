using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion.Sincronizacion;

/// <summary>
/// Traspasos y solicitudes entre sucursales por el flujo de cambios (SPEC-SYN-002 §8.8; SPEC-INV-003 §5.2 y §5.3; IT-686). En el central, cuando la copia de la otra sucursal
/// quedó <c>Aplicado</c>, se registra un cambio del mismo tipo y versión para esa sola sucursal, en la transacción de la aplicación: <c>inv.traspaso.enviado</c> y <c>.cerrado</c>,
/// para el destino; <c>inv.traspaso.recibido</c>, para el origen; <c>inv.solicitud_red.registrada</c> y <c>.cancelada</c>, para el origen; <c>.rechazada</c>, para el destino.
/// Solo si esa sucursal tiene enlace no revocado (D2: si no, la copia del central queda y no hay cambio). Un traspaso entre almacenes (su foto trae <c>almacenOrigenId</c>) nunca baja.
/// <para>El cuerpo es el del evento más <c>sucursalEmisoraId</c>, la sucursal que lo publicó: los cuerpos de envío, recepción y cierre no la traen y la sucursal que aplica la
/// necesita como emisor del sobre (como la sucursal de la existencia en red).</para>
/// </summary>
public static class CambiosDeTraspasosEnRed
{
    /// <summary>Propiedad que el central agrega al cuerpo: la sucursal que publicó el evento.</summary>
    public const string Emisora = "sucursalEmisoraId";

    public static IReadOnlyList<string> Tipos { get; } =
    [
        EventosDeInventarios.TraspasoEnviado, EventosDeInventarios.TraspasoRecibido, EventosDeInventarios.TraspasoCerrado,
        EventosDeInventarios.SolicitudRedRegistrada, EventosDeInventarios.SolicitudRedCancelada, EventosDeInventarios.SolicitudRedRechazada,
    ];

    public static int Version => CargasDeEventosDeRed.Version;

    /// <summary>
    /// En el central, después de escribir las copias: si <paramref name="copia"/> no es <c>Aplicado</c> se devuelve tal cual y no se registra nada; si lo es, se registra el cambio
    /// para la otra sucursal del traspaso o la solicitud, solo si tiene enlace no revocado.
    /// </summary>
    public static async Task<ResultadoDeAplicacion> RegistrarAsync(
        IRegistroDeCambios registro, SobreDeEvento sobre, JsonElement cuerpo, ResultadoDeAplicacion copia, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(registro);
        ArgumentNullException.ThrowIfNull(sobre);
        ArgumentNullException.ThrowIfNull(copia);
        if (copia.Tipo != TipoDeAplicacion.Aplicado || !Tipos.Contains(sobre.Tipo) || sobre.Version != Version || cuerpo.TryGetProperty("almacenOrigenId", out _))
        {
            return copia;
        }

        var destino = Destino(sobre.Tipo, cuerpo);
        if (destino == sobre.SucursalId || !(await registro.DestinosAsync(sobre.EmpresaId, sobre.SucursalId, cancelacion)).Contains(destino))
        {
            return copia;
        }

        var datos = JsonNode.Parse(sobre.Datos)!.AsObject();
        datos[Emisora] = sobre.SucursalId.ToString();
        _ = await registro.RegistrarAsync(sobre.EmpresaId, destino, sobre.Tipo, sobre.Version, datos.ToJsonString(), cancelacion);
        return copia;
    }

    /// <summary>La sucursal que recibe el cambio: la otra parte del traspaso o de la solicitud.</summary>
    private static Guid Destino(string tipo, JsonElement cuerpo) => tipo switch
    {
        EventosDeInventarios.TraspasoEnviado or EventosDeInventarios.TraspasoCerrado or EventosDeInventarios.SolicitudRedRechazada => cuerpo.GetProperty("sucursalDestinoId").GetGuid(),
        _ => cuerpo.GetProperty("sucursalOrigenId").GetGuid(),
    };

    /// <summary>La sucursal emisora que el central puso en el cuerpo, o nula si falta o no se puede leer.</summary>
    internal static Guid? LeerEmisora(string datos)
    {
        try
        {
            var raiz = JsonElement.Parse(datos);
            return raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty(Emisora, out var e) && e.ValueKind == JsonValueKind.String && e.TryGetGuid(out var id) && id != Guid.Empty
                ? id
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
