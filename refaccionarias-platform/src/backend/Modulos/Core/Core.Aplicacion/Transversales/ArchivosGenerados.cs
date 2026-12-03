using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>
/// Implementa <see cref="IArchivosGenerados"/> sobre <c>core_archivo</c> y la carpeta de archivos. Sin fila en <c>core_archivo_vinculo</c>, el archivo no sale por <c>GET /core/archivos/{id}</c>.
/// Cada guardado es un archivo nuevo (<c>CreateNew</c>): nunca se sobrescribe otro.
/// </summary>
public sealed class ArchivosGenerados(ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, IMedidorDeDisco disco, IOptions<OpcionesDeArchivos> opciones) : IArchivosGenerados
{
    public async Task<Guid> GuardarAsync(Guid empresaId, Guid sucursalId, Guid usuarioId, Stream contenido, string nombre, string tipo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        ArgumentException.ThrowIfNullOrWhiteSpace(nombre);
        ArgumentException.ThrowIfNullOrWhiteSpace(tipo);
        var configuracion = opciones.Value;
        if (disco.PorcentajeDeUso(configuracion.Ruta) >= configuracion.UmbralDeRechazo)
        {
            throw new IOException("El disco de archivos está lleno: no se guardan archivos nuevos.");
        }

        var id = identificadores.Nuevo();
        var ruta = RutaDe(empresaId, id);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        long tamano = 0;
        byte[] resumen;
        try
        {
            await using (var destino = new FileStream(ruta, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                int leidos;
                while ((leidos = await contenido.ReadAsync(buffer, cancelacion)) > 0)
                {
                    tamano += leidos;
                    hash.AppendData(buffer, 0, leidos);
                    await destino.WriteAsync(buffer.AsMemory(0, leidos), cancelacion);
                }

                resumen = hash.GetHashAndReset();
            }

            _ = await sql.EjecutarAsync(
                "INSERT INTO core_archivo (id, empresa_id, sucursal_id, nombre, tipo, tamano, resumen, creado_en, creado_por, version) VALUES (@id, @e, @s, @n, @t, @tam, @r, @ahora, @u, 1)",
                cancelacion, ("@id", id), ("@e", empresaId), ("@s", sucursalId), ("@n", Path.GetFileName(nombre.Trim())), ("@t", tipo), ("@tam", tamano), ("@r", resumen), ("@ahora", reloj.Ahora), ("@u", usuarioId));
            return id;
        }
        catch
        {
            File.Delete(ruta);
            throw;
        }
    }

    public async Task<Stream?> AbrirAsync(Guid empresaId, Guid archivoId, CancellationToken cancelacion)
    {
        var existe = await sql.ContarAsync("SELECT COUNT(*) FROM core_archivo WHERE id = @id AND empresa_id = @e", cancelacion, ("@id", archivoId), ("@e", empresaId)) > 0;
        var ruta = RutaDe(empresaId, archivoId);
        return existe && File.Exists(ruta) ? new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
    }

    public async Task BorrarContenidoAsync(Guid empresaId, Guid archivoId, CancellationToken cancelacion)
    {
        if (await sql.ContarAsync("SELECT COUNT(*) FROM core_archivo WHERE id = @id AND empresa_id = @e", cancelacion, ("@id", archivoId), ("@e", empresaId)) > 0)
        {
            File.Delete(RutaDe(empresaId, archivoId));
        }
    }

    private string RutaDe(Guid empresaId, Guid archivoId) => Path.Combine(opciones.Value.Ruta, empresaId.ToString("N"), archivoId.ToString("N"));
}
