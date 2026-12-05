using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Dónde se guardan los archivos y cuándo avisa y rechaza el disco (SPEC-CORE-002 §8; valores de prueba hasta que el negocio los fije).</summary>
public sealed class OpcionesDeArchivos
{
    public const string Seccion = "Plataforma:Archivos";

    /// <summary>Carpeta del servidor donde viven los archivos. Por omisión, <c>archivos</c> junto al ejecutable.</summary>
    public string Ruta { get; set; } = Path.Combine(AppContext.BaseDirectory, "archivos");

    /// <summary>Porcentaje de uso del disco desde el cual se avisa (85 %).</summary>
    public double UmbralDeAviso { get; set; } = 85;

    /// <summary>Porcentaje de uso del disco desde el cual se rechazan archivos nuevos, no la operación (95 %).</summary>
    public double UmbralDeRechazo { get; set; } = 95;
}

/// <summary>Mide el uso del disco donde viven los archivos. Se sustituye en las pruebas.</summary>
public interface IMedidorDeDisco
{
    /// <returns>Porcentaje de uso, de 0 a 100.</returns>
    double PorcentajeDeUso(string ruta);
}

public sealed class MedidorDeDisco : IMedidorDeDisco
{
    public double PorcentajeDeUso(string ruta)
    {
        var raiz = Path.GetPathRoot(Path.GetFullPath(ruta));
        if (string.IsNullOrEmpty(raiz))
        {
            return 0;
        }

        var unidad = new DriveInfo(raiz);
        return unidad.TotalSize <= 0 ? 0 : Math.Round(100.0 * (unidad.TotalSize - unidad.AvailableFreeSpace) / unidad.TotalSize, 1);
    }
}

public sealed record ArchivoDto(Guid Id, string Nombre, string Tipo, long Tamano, DateTimeOffset CreadoEn);

/// <summary>Un archivo listo para leer: el nombre, el tipo y dónde está.</summary>
public sealed record ArchivoParaLeer(string Nombre, string Tipo, string RutaFisica);

/// <summary>
/// Archivos (SPEC-CORE-002 §5.1, CP-CORE-55): tipo y tamaño permitidos, sin sobrescritura (cada carga es un archivo nuevo con su
/// identificador como nombre) y con el disco vigilado: al 95 % se rechazan las cargas nuevas. El permiso es el de la entidad vinculada, que
/// declara cada módulo; una entidad que nadie declara no admite archivos.
/// </summary>
public sealed class AdministrarArchivos(
    IConexionOperacion operacion,
    ComandosSql sql,
    IContextoOperacion contexto,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IBitacora bitacora,
    IParametros parametros,
    IPermisos permisos,
    IMedidorDeDisco disco,
    IEnumerable<IEntidadConArchivos> entidades,
    IOptions<OpcionesDeArchivos> opciones)
{
    /// <summary>Tipos permitidos (valores de prueba) y los primeros bytes que cada uno debe traer.</summary>
    private static readonly Dictionary<string, byte[]> Firmas = new(StringComparer.Ordinal)
    {
        ["image/jpeg"] = [0xFF, 0xD8, 0xFF],
        ["image/png"] = [0x89, 0x50, 0x4E, 0x47],
        ["application/pdf"] = [0x25, 0x50, 0x44, 0x46],
    };

    public async Task<Resultado<ArchivoDto>> GuardarAsync(
        string? nombre, string? tipo, Stream contenido, string? entidad, Guid? entidadId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        var errores = new List<DetalleError>();
        var limpio = Path.GetFileName(nombre?.Trim() ?? string.Empty);
        if (limpio.Length is 0 or > 255)
        {
            errores.Add(new DetalleError("archivo", "El archivo necesita un nombre de 1 a 255 caracteres."));
        }

        if (string.IsNullOrWhiteSpace(entidad))
        {
            errores.Add(new DetalleError("entidad", "Es obligatoria."));
        }

        if (entidadId is null || entidadId == Guid.Empty)
        {
            errores.Add(new DetalleError("entidadId", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ArchivoDto>(ErroresCore.DatosInvalidos(errores));
        }

        if (entidades.FirstOrDefault(e => e.Entidad == entidad) is not { } declarada)
        {
            return Resultado.Fallo<ArchivoDto>(ErroresTransversales.ArchivoEntidadNoPermitida());
        }

        if (!await permisos.TieneAsync(declarada.PermisoDeCarga, cancelacion))
        {
            return Resultado.Fallo<ArchivoDto>(ErroresDeCanal.PermisoDenegado());
        }

        if (!await declarada.ExisteAsync(contexto.SesionRequerida.EmpresaId, entidadId!.Value, cancelacion))
        {
            return Resultado.Fallo<ArchivoDto>(ErroresCore.NoExiste("Entidad"));
        }

        if (tipo is null || !Firmas.TryGetValue(tipo, out var firma))
        {
            return Resultado.Fallo<ArchivoDto>(ErroresTransversales.ArchivoTipoNoPermitido());
        }

        var configuracion = opciones.Value;
        if (disco.PorcentajeDeUso(configuracion.Ruta) >= configuracion.UmbralDeRechazo)
        {
            return Resultado.Fallo<ArchivoDto>(ErroresTransversales.ArchivoDiscoLleno());
        }

        var maximoMb = (await parametros.ObtenerAsync("core.archivo.tamano_maximo_mb", cancelacion)).Valor.Entero;
        var sesion = contexto.SesionRequerida;
        var id = identificadores.Nuevo();
        var carpeta = Path.Combine(configuracion.Ruta, sesion.EmpresaId.ToString("N"));
        _ = Directory.CreateDirectory(carpeta);
        var ruta = Path.Combine(carpeta, id.ToString("N"));

        long tamano = 0;
        byte[] resumen;
        try
        {
            // CreateNew: nunca se sobrescribe un archivo (CP-CORE-55).
            await using (var destino = new FileStream(ruta, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                int leidos;
                while ((leidos = await contenido.ReadAsync(buffer, cancelacion)) > 0)
                {
                    if (tamano == 0 && (leidos < firma.Length || !buffer.AsSpan(0, firma.Length).SequenceEqual(firma)))
                    {
                        BorrarSinFallar(ruta, destino);
                        return Resultado.Fallo<ArchivoDto>(ErroresTransversales.ArchivoTipoNoPermitido());
                    }

                    tamano += leidos;
                    if (tamano > maximoMb * 1024L * 1024L)
                    {
                        BorrarSinFallar(ruta, destino);
                        return Resultado.Fallo<ArchivoDto>(ErroresTransversales.ArchivoDemasiadoGrande(maximoMb));
                    }

                    hash.AppendData(buffer, 0, leidos);
                    await destino.WriteAsync(buffer.AsMemory(0, leidos), cancelacion);
                }

                resumen = hash.GetHashAndReset();
            }

            if (tamano == 0)
            {
                File.Delete(ruta);
                return Resultado.Fallo<ArchivoDto>(ErroresCore.DatosInvalidos([new DetalleError("archivo", "El archivo está vacío.")]));
            }

            var ahora = reloj.Ahora;
            var guardado = await operacion.EjecutarAsync(
                async ct =>
                {
                    var dispositivo = sesion.DispositivoId == Guid.Empty ? (Guid?)null : sesion.DispositivoId;
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO core_archivo (id, empresa_id, sucursal_id, nombre, tipo, tamano, resumen, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @s, @n, @t, @tam, @r, @ahora, @u, @d, 1)",
                        ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@n", limpio), ("@t", tipo), ("@tam", tamano), ("@r", resumen), ("@ahora", ahora),
                        ("@u", sesion.UsuarioId), ("@d", dispositivo));
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO core_archivo_vinculo (id, archivo_id, entidad, entidad_id, creado_en, creado_por, dispositivo_id) VALUES (@id, @a, @en, @ei, @ahora, @u, @d)",
                        ct, ("@id", identificadores.Nuevo()), ("@a", id), ("@en", entidad), ("@ei", entidadId), ("@ahora", ahora), ("@u", sesion.UsuarioId), ("@d", dispositivo));
                    await bitacora.RegistrarAsync(
                        new EntradaDeBitacora("archivo", id, "alta", null, new Dictionary<string, object?> { ["nombre"] = limpio, ["tipo"] = tipo, ["tamano"] = tamano, ["entidad"] = entidad, ["entidadId"] = entidadId }),
                        ct);
                    return Resultado.Correcto(new ArchivoDto(id, limpio, tipo, tamano, ahora));
                },
                cancelacion);
            if (!guardado.EsCorrecto)
            {
                File.Delete(ruta);
            }

            return guardado;
        }
        catch
        {
            if (File.Exists(ruta))
            {
                File.Delete(ruta);
            }

            throw;
        }
    }

    /// <summary>Cierra el destino y borra lo escrito a medias.</summary>
    private static void BorrarSinFallar(string ruta, FileStream destino)
    {
        destino.Dispose();
        File.Delete(ruta);
    }

    public async Task<Resultado<ArchivoParaLeer>> ObtenerAsync(Guid id, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            "SELECT a.nombre, a.tipo, v.entidad, v.entidad_id, a.sucursal_id FROM core_archivo a JOIN core_archivo_vinculo v ON v.archivo_id = a.id WHERE a.id = @id AND a.empresa_id = @e",
            l => (Nombre: l.GetString(0), Tipo: l.GetString(1), Entidad: l.GetString(2), EntidadId: l.GetGuid(3), SucursalId: l.GetGuid(4)),
            cancelacion,
            ("@id", id), ("@e", sesion.EmpresaId));

        // DEC-212, N-11: el vínculo a una entidad de empresa se ve desde cualquier sucursal de la empresa; el de una entidad de sucursal (o
        // de una que nadie declara), solo en la sucursal que subió el archivo. Lo que no se ve aquí responde 404, como si no existiera.
        var visibles = filas
            .Select(f => (Fila: f, Declarada: entidades.FirstOrDefault(e => e.Entidad == f.Entidad)))
            .Where(v => v.Fila.SucursalId == sesion.SucursalId || v.Declarada?.Alcance == AlcanceDeArchivos.Empresa)
            .ToList();
        if (visibles.Count == 0)
        {
            return Resultado.Fallo<ArchivoParaLeer>(ErroresCore.NoExiste("Archivo"));
        }

        var permitido = false;
        var existe = false;
        foreach (var (vinculo, declarada) in visibles)
        {
            if (declarada is { } e && await permisos.TieneAsync(e.PermisoDeLectura, cancelacion))
            {
                permitido = true;
                if (await e.ExisteAsync(sesion.EmpresaId, vinculo.EntidadId, cancelacion))
                {
                    existe = true;
                    break;
                }
            }
        }

        if (!permitido)
        {
            return Resultado.Fallo<ArchivoParaLeer>(ErroresDeCanal.PermisoDenegado());
        }

        if (!existe)
        {
            return Resultado.Fallo<ArchivoParaLeer>(ErroresCore.NoExiste("Archivo"));
        }

        var ruta = Path.Combine(opciones.Value.Ruta, sesion.EmpresaId.ToString("N"), id.ToString("N"));
        return File.Exists(ruta)
            ? Resultado.Correcto(new ArchivoParaLeer(filas[0].Nombre, filas[0].Tipo, ruta))
            : Resultado.Fallo<ArchivoParaLeer>(ErroresCore.NoExiste("Archivo"));
    }

    public async Task<Resultado<IReadOnlyList<ArchivoDto>>> ListarAsync(string? entidad, Guid? entidadId, CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(entidad) || entidadId is null)
        {
            return Resultado.Fallo<IReadOnlyList<ArchivoDto>>(ErroresCore.DatosInvalidos([new DetalleError("entidad", "«entidad» y «entidadId» son obligatorios.")]));
        }

        if (entidades.FirstOrDefault(e => e.Entidad == entidad) is not { } declarada)
        {
            return Resultado.Fallo<IReadOnlyList<ArchivoDto>>(ErroresTransversales.ArchivoEntidadNoPermitida());
        }

        if (!await permisos.TieneAsync(declarada.PermisoDeLectura, cancelacion))
        {
            return Resultado.Fallo<IReadOnlyList<ArchivoDto>>(ErroresDeCanal.PermisoDenegado());
        }

        if (!await declarada.ExisteAsync(contexto.SesionRequerida.EmpresaId, entidadId.Value, cancelacion))
        {
            return Resultado.Fallo<IReadOnlyList<ArchivoDto>>(ErroresCore.NoExiste("Entidad"));
        }

        // DEC-212, N-11: la sucursal filtra solo si la entidad es de sucursal; la empresa filtra siempre (BR-CORE-001).
        var deSucursal = declarada.Alcance == AlcanceDeArchivos.Empresa ? string.Empty : "AND a.sucursal_id = @s ";
        var filas = await sql.ListarAsync(
            "SELECT a.id, a.nombre, a.tipo, a.tamano, a.creado_en FROM core_archivo a JOIN core_archivo_vinculo v ON v.archivo_id = a.id "
            + "WHERE a.empresa_id = @e " + deSucursal + "AND v.entidad = @en AND v.entidad_id = @ei ORDER BY a.creado_en DESC, a.id DESC",
            l => new ArchivoDto(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetInt64(3), ComandosSql.Fecha(l, 4)),
            cancelacion,
            ("@e", contexto.SesionRequerida.EmpresaId), ("@s", contexto.SesionRequerida.SucursalId), ("@en", entidad), ("@ei", entidadId));
        return Resultado.Correcto<IReadOnlyList<ArchivoDto>>(filas);
    }
}
