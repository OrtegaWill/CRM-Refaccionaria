using System.Data.Common;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Anfitrion.Sucursal.Comandos;

/// <summary>
/// El comando <c>verificar-datos</c> (lista de liberación 4.2, 4.5 y 5.3; PI-PLA-06 y 07): pide a cada módulo que revise sus datos por
/// <see cref="IVerificacionDeDatos"/> y dice si pasan. Solo lee. Nombra los módulos de la instalación que todavía no ofrecen verificación, para que un
/// «pasa» no se lea como si lo hubiera revisado todo.
/// </summary>
internal static class VerificarDatos
{
    public static async Task<int> EjecutarAsync(IServiceProvider servicios, TextWriter salida, CancellationToken cancelacion)
    {
        var verificaciones = servicios.GetServices<IVerificacionDeDatos>().OrderBy(v => v.Modulo, StringComparer.Ordinal).ToList();
        var pasa = verificaciones.Count > 0;
        foreach (var verificacion in verificaciones)
        {
            try
            {
                foreach (var c in await verificacion.ComprobarAsync(cancelacion))
                {
                    pasa &= c.Pasa;
                    await salida.WriteLineAsync($"{(c.Pasa ? "pasa " : "FALLA")} {c.Codigo}: revisados={c.Revisados} fallas={c.Fallas}");
                    foreach (var muestra in c.Muestras)
                    {
                        await salida.WriteLineAsync("        " + muestra);
                    }
                }
            }
            catch (DbException ex)
            {
                // Una tabla o columna que falta tras restaurar es una falla de la verificación, y los demás módulos se revisan igual.
                pasa = false;
                await salida.WriteLineAsync($"FALLA {verificacion.Modulo}: no se pudo comprobar: {ex.Message}");
            }
        }

        var sinVerificacion = servicios.GetServices<IModulo>().Select(m => m.Declaracion.Codigo)
            .Except(verificaciones.Select(v => v.Modulo), StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (sinVerificacion.Count > 0)
        {
            await salida.WriteLineAsync("Módulos sin verificación de datos (no se revisaron): " + string.Join(", ", sinVerificacion) + ".");
        }

        await salida.WriteLineAsync(pasa ? "Resultado: PASA." : "Resultado: FALLA. No se corrigió ningún dato.");
        return pasa ? ComandosDelServidor.Correcto : ComandosDelServidor.Rechazado;
    }
}
