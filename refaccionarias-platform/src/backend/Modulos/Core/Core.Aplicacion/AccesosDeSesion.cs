using System.Text.Json;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Arma y publica <c>core.sesion.registrada</c> v1 (IT-690) para una fila de <c>core_sesion</c> que se acaba de escribir: el inicio, un rechazo o un cierre. Se llama
/// dentro de la operación que escribió la fila, después de guardarla, así que el evento sale en la misma transacción (la bandeja de salida lo escribe al confirmar
/// y se revierte con ella). No se publica nada si la fila no tiene sucursal o PC, o si la sucursal no existe en esta base. Las renovaciones no llaman aquí.
/// El cuerpo no lleva el nombre de acceso tecleado, IP, navegador ni datos de token: se arma solo con lo que dice <see cref="CuerpoDeSesionRegistrada"/>.
/// </summary>
internal sealed class AccesosDeSesion(IEventos eventos, IRepositorioSucursales sucursales)
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public async Task RegistrarAsync(Sesion sesion, DateTimeOffset ocurrio, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (sesion.SucursalId is not { } sucursalId || sesion.DispositivoId is not { } dispositivoId
            || await sucursales.BuscarUbicacionAsync(sucursalId, cancelacion) is not { } ubicacion)
        {
            return;
        }

        var resultado = sesion.Estado switch
        {
            EstadoDeSesion.Activa => EventoDeSesionRegistrada.Iniciada,
            EstadoDeSesion.Cerrada => EventoDeSesionRegistrada.Cerrada,
            _ => EventoDeSesionRegistrada.Rechazada,
        };
        var cuerpo = new CuerpoDeSesionRegistrada(sesion.Id, sucursalId, dispositivoId, sesion.UsuarioId, resultado, sesion.Motivo, ocurrio);
        _ = await eventos.PublicarAsync(
            new EventoNuevo(ubicacion.EmpresaId, sucursalId, EventoDeSesionRegistrada.Tipo, EventoDeSesionRegistrada.Version, JsonSerializer.Serialize(cuerpo, Opciones), ocurrio),
            cancelacion);
    }

    /// <summary>Agrega la fila (inicio o rechazo) y publica su evento.</summary>
    public async Task AgregarAsync(IRepositorioSesiones sesiones, Sesion sesion, DateTimeOffset ocurrio, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesiones);
        await sesiones.AgregarAsync(sesion, cancelacion);
        await RegistrarAsync(sesion, ocurrio, cancelacion);
    }

    /// <summary>
    /// Cierra la sesión, guarda y publica el cierre. Una sesión que ya no estaba activa no cambia y no publica. Un choque de versión al guardar se propaga sin
    /// publicar: quien llama lo traduce.
    /// </summary>
    public async Task CerrarAsync(
        IRepositorioSesiones sesiones, Sesion sesion, string motivo, DateTimeOffset ahora, OrigenDelCambio origen, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesiones);
        ArgumentNullException.ThrowIfNull(sesion);
        var activa = sesion.Estado == EstadoDeSesion.Activa;
        sesion.Cerrar(motivo, ahora, origen);
        await sesiones.GuardarAsync(cancelacion);
        if (activa)
        {
            await RegistrarAsync(sesion, ahora, cancelacion);
        }
    }

    /// <summary>Publica el cierre de cada sesión que estaba activa antes de cerrarla; se llama después de guardar.</summary>
    public async Task CerradasAsync(IEnumerable<Sesion> cerradas, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cerradas);
        foreach (var sesion in cerradas)
        {
            await RegistrarAsync(sesion, ahora, cancelacion);
        }
    }
}
