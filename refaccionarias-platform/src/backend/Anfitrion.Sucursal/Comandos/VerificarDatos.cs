using System.Data.Common;
using Microsoft.Extensions.Options;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Anfitrion.Sucursal.Configuracion;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Anfitrion.Sucursal.Comandos;

/// <summary>
/// El comando <c>verificar-datos</c> (lista de liberación 4.2, 4.5 y 5.3; PI-PLA-06 y 07): pide a cada módulo que revise sus datos por
/// <see cref="IVerificacionDeDatos"/> y dice si pasan. Solo lee. Nombra los módulos de la instalación que todavía no ofrecen verificación, para que un
/// «pasa» no se lea como si lo hubiera revisado todo, y mientras quede alguno el resultado dice «parcial» (D-31, DEC-194). El código de salida solo
/// distingue falla; los guiones del instalador leen ese código y el texto «Resultado: PASA».
/// </summary>
internal static class VerificarDatos
{
    /// <summary>Que todas las migraciones del producto estén aplicadas y sin cambios, sin aplicar ninguna ni registrar permisos.</summary>
    public static async Task VerificarEsquemaAsync(IServiceProvider servicios, CancellationToken cancelacion)
    {
        var opciones = servicios.GetRequiredService<IOptions<OpcionesPlataforma>>().Value;
        if (string.IsNullOrWhiteSpace(opciones.BaseDatos.CadenaConexion) || string.IsNullOrWhiteSpace(opciones.Migraciones.Ruta))
        {
            throw new ArranqueInvalidoException(["Falta Plataforma:BaseDatos:CadenaConexion o Plataforma:Migraciones:Ruta."]);
        }

        var raiz = Path.GetFullPath(opciones.Migraciones.Ruta, servicios.GetRequiredService<IHostEnvironment>().ContentRootPath);
        if (!Directory.Exists(raiz))
        {
            throw new ArranqueInvalidoException([$"La carpeta de migraciones '{raiz}' no existe."]);
        }

        var reintentos = new ReintentosDeConexion(
            opciones.Migraciones.ReintentosDeConexion, TimeSpan.FromSeconds(Math.Max(0, opciones.Migraciones.EsperaEntreReintentosSegundos)));
        var declaraciones = servicios.GetServices<ModuloDelProducto>().Select(m => m.Declaracion)
            .Concat(servicios.GetServices<IModulo>().Select(m => m.Declaracion))
            .DistinctBy(d => d.Codigo)
            .ToList();
        await servicios.GetRequiredService<IVerificadorDeEsquema>().VerificarAsync(
            new EjecutorMigraciones(opciones.BaseDatos.CadenaConexion, raiz, servicios.GetRequiredService<IReloj>(), reintentos), declaraciones, cancelacion);
    }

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

        var veredicto = !pasa ? "Resultado: FALLA. No se corrigió ningún dato."
            : sinVerificacion.Count > 0 ? "Resultado: PASA (parcial: hay módulos sin revisar)."
            : "Resultado: PASA.";
        await salida.WriteLineAsync(veredicto);
        return pasa ? ComandosDelServidor.Correcto : ComandosDelServidor.Rechazado;
    }
}
