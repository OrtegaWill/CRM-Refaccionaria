namespace Plataforma.Anfitrion.Sucursal.Registro;

/// <summary>
/// Fábrica de registradores que oculta la ficha de descarga del móvil en lo que escribe ASP.NET Core (IT-1295, NFR-OBS-04). En Debug o Trace,
/// el enrutado (<c>DfaMatcher</c>) y Kestrel (petición mal formada) escriben la ruta en mensaje, propiedades y excepción; y el registro de inicio y fin
/// de petición vuelve si la configuración le pone una regla por proveedor. Se limpia en vez de filtrar por categoría: así vale con cualquier
/// configuración y el diagnóstico se conserva. Solo <c>Microsoft.*</c>: el registro de la plataforma ya entrega la ruta enmascarada.
/// </summary>
internal sealed class FabricaDeLineasSinFicha(ILoggerFactory interna) : ILoggerFactory
{
    public void AddProvider(ILoggerProvider provider) => interna.AddProvider(provider);

    public ILogger CreateLogger(string categoryName)
    {
        var registrador = interna.CreateLogger(categoryName);
        return categoryName.StartsWith("Microsoft.", StringComparison.Ordinal) ? new RegistradorDeLineas(registrador) : registrador;
    }

    public void Dispose() => interna.Dispose();

    private sealed class RegistradorDeLineas(ILogger interno) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => interno.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => interno.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!interno.IsEnabled(logLevel))
            {
                return;
            }

            // Se limpia el texto entero, no por renglones: una ruta con %0A deja la ficha en el renglón siguiente.
            var cambio = false;
            string Limpiar(string texto)
            {
                var limpio = RegistroDeAccesoMiddleware.EnmascararFicha(texto);
                cambio |= !string.Equals(limpio, texto, StringComparison.Ordinal);
                return limpio;
            }

            var mensaje = Limpiar(formatter(state, exception));
            var pares = new List<KeyValuePair<string, object?>>();
            foreach (var par in state as IEnumerable<KeyValuePair<string, object?>> ?? [])
            {
                var texto = par.Value?.ToString();
                var limpio = texto is null ? null : Limpiar(texto);
                pares.Add(string.Equals(limpio, texto, StringComparison.Ordinal) ? par : new(par.Key, limpio));
            }

            var excepcion = exception;
            if (exception is not null)
            {
                var motivo = Limpiar(exception.Message);
                var detalle = exception.ToString();
                if (!string.Equals(RegistroDeAccesoMiddleware.EnmascararFicha(detalle), detalle, StringComparison.Ordinal))
                {
                    cambio = true;
                    excepcion = new ExcepcionSinFicha(motivo, $"{exception.GetType().FullName}: {motivo}{Environment.NewLine}{exception.StackTrace}");
                }
            }

            if (cambio)
            {
                interno.Log(logLevel, eventId, new AmbitoSinFicha(pares, mensaje), excepcion, static (estado, _) => estado.ToString()!);
            }
            else
            {
                interno.Log(logLevel, eventId, state, exception, formatter);
            }
        }
    }

    /// <summary>Ocupa el lugar de una excepción cuyo texto lleva la ficha: su tipo, su motivo limpio y su pila, sin las internas.</summary>
    private sealed class ExcepcionSinFicha(string motivo, string texto) : Exception(motivo)
    {
        public override string ToString() => texto;
    }
}
