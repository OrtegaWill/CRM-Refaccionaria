namespace Plataforma.Fiscal.Aplicacion.Proveedores;

/// <summary>
/// Envoltura de todo adaptador (SPEC-FIS-001 §6.1 punto 8): pone el tiempo máximo de 30 segundos y convierte en <c>NoSeSabe</c> cualquier excepción, tiempo agotado, cancelación
/// o respuesta nula. Nunca produce <c>NoEnviado</c> por su cuenta: solo el adaptador puede afirmar que consta que la petición no salió. La cola llama siempre por aquí.
/// </summary>
public sealed class ProveedorProtegido(IProveedorTimbrado adaptador, TimeSpan? tiempoMaximo = null) : IProveedorTimbrado
{
    /// <summary>Tiempo máximo del adaptador (punto 8, paso 2).</summary>
    public static readonly TimeSpan TiempoMaximoPorOmision = TimeSpan.FromSeconds(30);

    private readonly TimeSpan _tiempo = tiempoMaximo ?? TiempoMaximoPorOmision;

    public string Clave => adaptador.Clave;

    public bool EsDeDesarrollo => adaptador.EsDeDesarrollo;

    public CapacidadesDeProveedor Capacidades => adaptador.Capacidades;

    public IProveedorTimbrado Adaptador => adaptador;

    public Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c) =>
        LlamarAsync(t => adaptador.TimbrarAsync(s, t), m => new ResultadoDeTimbrado.NoSeSabe(m), c);

    public Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c) =>
        LlamarAsync(t => adaptador.BuscarAsync(r, t), m => new ResultadoDeBusqueda.NoSeSabe(m), c);

    public Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c) =>
        LlamarAsync(t => adaptador.CancelarAsync(s, t), m => new ResultadoDeCancelacion.NoSeSabe(m), c);

    public Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c) =>
        LlamarAsync(t => adaptador.ConsultarEstadoAsync(d, t), m => new ResultadoDeEstado.NoSeSabe(m), c);

    public Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c) =>
        LlamarAsync(t => adaptador.DescargarAsync(uuid, tipo, t), m => new ResultadoDeDescarga.NoSeSabe(m), c);

    public Task<ResultadoDePrueba> ProbarAsync(CancellationToken c) =>
        LlamarAsync(adaptador.ProbarAsync, m => new ResultadoDePrueba.NoSeSabe(m), c);

#pragma warning disable CA1031 // Cualquier falla del adaptador es «no se sabe»: nada de lo que pase dentro puede afirmar que la petición no salió.
    private async Task<T> LlamarAsync<T>(Func<CancellationToken, Task<T>> llamada, Func<string, T> noSeSabe, CancellationToken c)
        where T : class
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(c);
        limite.CancelAfter(_tiempo);
        try
        {
            var tarea = llamada(limite.Token);
            var resultado = await tarea.WaitAsync(limite.Token).ConfigureAwait(false);
            return resultado ?? noSeSabe("El proveedor no devolvió respuesta.");
        }
        catch (OperationCanceledException)
        {
            return noSeSabe(c.IsCancellationRequested ? "Se interrumpió la llamada al proveedor." : "Se agotó el tiempo de espera del proveedor.");
        }
        catch (Exception ex)
        {
            return noSeSabe("Falla no reconocida del proveedor: " + ex.GetType().Name + ".");
        }
    }
#pragma warning restore CA1031
}
