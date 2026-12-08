using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>Lo que ve y controla la prueba de los aplicadores de prueba de un central: ganchos, fallas pedidas y lo que recibieron.</summary>
public sealed class EstadoDeAplicacionDePrueba
{
    /// <summary>Documentos cuyo evento devuelve <c>Error</c>.</summary>
    public ConcurrentDictionary<Guid, bool> DocumentosQueFallan { get; } = new();

    /// <summary>Se llama antes de aplicar cada evento (falla inyectada, barreras de carrera).</summary>
    public Func<SobreDeEvento, CancellationToken, Task>? Antes { get; set; }

    /// <summary>Secuencias de los eventos que el aplicador terminó de aplicar, en orden (aunque después la transacción se revierta).</summary>
    public ConcurrentQueue<long> Orden { get; } = new();

    /// <summary>Eventos que llegaron al aplicador (identificador).</summary>
    public ConcurrentQueue<Guid> Llamados { get; } = new();

    /// <summary>Cuerpos que recibió el aplicador de la versión 3 (después de los conversores).</summary>
    public ConcurrentQueue<string> CuerposConvertidos { get; } = new();
}

/// <summary>
/// Módulo solo de pruebas (IT-419) que imita a los aplicadores que traerán VEN, POS e INV (SPEC-SYN-002 §7.2): escribe en tablas propias de la
/// base de la prueba, con los identificadores globales como llave (aplicar dos veces no cambia nada), y su <c>Claves</c> devuelve el documento o el
/// registro que toca cada evento. Datos ficticios; nada del giro.
/// </summary>
public static class ModuloDeAplicacionDePrueba
{
    public const string Documento = "pruebac.documento.creado";
    public const string Linea = "pruebac.linea.registrada";
    public const string Pago = "pruebac.pago.registrado";
    public const string RegistroCreado = "pruebac.registro.creado";
    public const string CitaDeRegistro = "pruebac.registro.citado";
    public const string ProductoCitado = "pruebac.producto.citado";
    public const string Eco = "pruebac.eco.registrado";
    public const string Aviso = "pruebac.aviso.informativo";
    public const string Convertido = "pruebac.convertido.registrado";
    public const string ClaveDocumento = "pruebac.documento";
    public const string ClaveRegistro = "pruebac.registro";
    public const string ClaveProducto = "pruebac.producto";

    public static readonly string[] Tablas =
    [
        "CREATE TABLE prueba_documento (id BINARY(16) PRIMARY KEY, empresa_id BINARY(16) NOT NULL, total DECIMAL(14,2) NOT NULL)",
        "CREATE TABLE prueba_linea (id BINARY(16) PRIMARY KEY, documento_id BINARY(16) NOT NULL, importe DECIMAL(14,2) NOT NULL)",
        "CREATE TABLE prueba_pago (id BINARY(16) PRIMARY KEY, documento_id BINARY(16) NOT NULL, importe DECIMAL(14,2) NOT NULL)",
        "CREATE TABLE prueba_registro (id BINARY(16) PRIMARY KEY, empresa_id BINARY(16) NOT NULL)",
        "CREATE TABLE prueba_producto (id BINARY(16) PRIMARY KEY, empresa_id BINARY(16) NOT NULL)",
        "CREATE TABLE prueba_cita (id BINARY(16) PRIMARY KEY, documento_id BINARY(16) NOT NULL, citado_id BINARY(16) NOT NULL)",
        "CREATE TABLE prueba_aplicacion (evento_id BINARY(16) PRIMARY KEY, secuencia BIGINT NOT NULL, veces INT NOT NULL)",
    ];

    /// <summary>Servicios del central de prueba: el estado, los dos aplicadores y los conversores 1→2 y 2→3 del tipo convertido.</summary>
    public static Action<IServiceCollection> Servicios(EstadoDeAplicacionDePrueba estado) => s =>
    {
        _ = s.AddSingleton(estado);
        _ = s.AddScoped<IAplicadorDeEvento, AplicadorDePrueba>();
        _ = s.AddScoped<IAplicadorDeEvento, AplicadorConvertidoDePrueba>();
        _ = s.AddSingleton<IConversorDeEvento>(new ConversorDePrueba(1));
        _ = s.AddSingleton<IConversorDeEvento>(new ConversorDePrueba(2));
    };

    public static Guid Id(JsonElement datos, string campo) => Guid.Parse(datos.GetProperty(campo).GetString()!);

    internal static Task ContarAsync(ComandosSql sql, SobreDeEvento sobre, CancellationToken ct) =>
        sql.EjecutarAsync(
            "INSERT INTO prueba_aplicacion (evento_id, secuencia, veces) VALUES (@id, @s, 1) ON DUPLICATE KEY UPDATE veces = veces + 1", ct, ("@id", sobre.Id), ("@s", sobre.Secuencia));
}

internal sealed class AplicadorDePrueba(IConexionOperacion operacion, IEventos eventos, EstadoDeAplicacionDePrueba estado) : IAplicadorDeEvento
{
    public IReadOnlyList<string> Tipos { get; } =
    [
        ModuloDeAplicacionDePrueba.Documento, ModuloDeAplicacionDePrueba.Linea, ModuloDeAplicacionDePrueba.Pago, ModuloDeAplicacionDePrueba.RegistroCreado,
        ModuloDeAplicacionDePrueba.CitaDeRegistro, ModuloDeAplicacionDePrueba.ProductoCitado, ModuloDeAplicacionDePrueba.Eco, ModuloDeAplicacionDePrueba.Aviso,
    ];

    public IReadOnlyList<int> Versiones { get; } = [1];

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        var datos = JsonElement.Parse(sobre.Datos);
        if (datos.TryGetProperty("documentoId", out _))
        {
            return [new ReferenciaDeEvento(ModuloDeAplicacionDePrueba.ClaveDocumento, ModuloDeAplicacionDePrueba.Id(datos, "documentoId"))];
        }

        return sobre.Tipo == ModuloDeAplicacionDePrueba.RegistroCreado
            ? [new ReferenciaDeEvento(ModuloDeAplicacionDePrueba.ClaveRegistro, ModuloDeAplicacionDePrueba.Id(datos, "registroId"))]
            : [];
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        estado.Llamados.Enqueue(sobre.Id);
        if (estado.Antes is { } antes)
        {
            await antes(sobre, cancelacion);
        }

        var datos = JsonElement.Parse(sobre.Datos);
        if (datos.TryGetProperty("documentoId", out _) && estado.DocumentosQueFallan.ContainsKey(ModuloDeAplicacionDePrueba.Id(datos, "documentoId")))
        {
            return ResultadoDeAplicacion.Error("falla pedida por la prueba");
        }

        var sql = new ComandosSql(operacion);
        switch (sobre.Tipo)
        {
            case ModuloDeAplicacionDePrueba.Documento:
                _ = await sql.EjecutarAsync(
                    "INSERT IGNORE INTO prueba_documento (id, empresa_id, total) VALUES (@id, @e, @t)", cancelacion,
                    ("@id", ModuloDeAplicacionDePrueba.Id(datos, "documentoId")), ("@e", sobre.EmpresaId), ("@t", datos.GetProperty("total").GetDecimal()));
                break;
            case ModuloDeAplicacionDePrueba.Linea or ModuloDeAplicacionDePrueba.Eco:
                _ = await sql.EjecutarAsync(
                    "INSERT IGNORE INTO prueba_linea (id, documento_id, importe) VALUES (@id, @d, @i)", cancelacion,
                    ("@id", sobre.Id), ("@d", ModuloDeAplicacionDePrueba.Id(datos, "documentoId")), ("@i", datos.GetProperty("importe").GetDecimal()));
                if (sobre.Tipo == ModuloDeAplicacionDePrueba.Eco)
                {
                    _ = await eventos.PublicarAsync(new EventoNuevo(sobre.EmpresaId, sobre.SucursalId, "pruebac.eco.reflejado", 1, "{\"eco\":true}", sobre.Ocurrio), cancelacion);
                }

                break;
            case ModuloDeAplicacionDePrueba.Pago:
                _ = await sql.EjecutarAsync(
                    "INSERT IGNORE INTO prueba_pago (id, documento_id, importe) VALUES (@id, @d, @i)", cancelacion,
                    ("@id", sobre.Id), ("@d", ModuloDeAplicacionDePrueba.Id(datos, "documentoId")), ("@i", datos.GetProperty("importe").GetDecimal()));
                break;
            case ModuloDeAplicacionDePrueba.RegistroCreado:
                _ = await sql.EjecutarAsync(
                    "INSERT IGNORE INTO prueba_registro (id, empresa_id) VALUES (@id, @e)", cancelacion, ("@id", ModuloDeAplicacionDePrueba.Id(datos, "registroId")), ("@e", sobre.EmpresaId));
                break;
            case ModuloDeAplicacionDePrueba.CitaDeRegistro or ModuloDeAplicacionDePrueba.ProductoCitado:
                var (campo, tabla, clave) = sobre.Tipo == ModuloDeAplicacionDePrueba.CitaDeRegistro
                    ? ("registroId", "prueba_registro", ModuloDeAplicacionDePrueba.ClaveRegistro)
                    : ("productoId", "prueba_producto", ModuloDeAplicacionDePrueba.ClaveProducto);
                var citado = ModuloDeAplicacionDePrueba.Id(datos, campo);
                var empresas = await sql.ListarAsync($"SELECT empresa_id FROM {tabla} WHERE id = @id", l => l.GetGuid(0), cancelacion, ("@id", citado));
                if (empresas.Count == 0)
                {
                    return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(clave, citado));
                }

                // §8.3 punto 6: lo citado debe ser de la misma empresa, aunque exista.
                if (empresas[0] != sobre.EmpresaId)
                {
                    return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(clave, citado));
                }

                _ = await sql.EjecutarAsync(
                    "INSERT IGNORE INTO prueba_cita (id, documento_id, citado_id) VALUES (@id, @d, @c)", cancelacion,
                    ("@id", sobre.Id), ("@d", ModuloDeAplicacionDePrueba.Id(datos, "documentoId")), ("@c", citado));
                break;
            default:
                // Los avisos de prueba nunca se aplican: van a revisión para probar «descartar».
                return ResultadoDeAplicacion.Error("aviso de prueba sin aplicación");
        }

        await ModuloDeAplicacionDePrueba.ContarAsync(sql, sobre, cancelacion);
        estado.Orden.Enqueue(sobre.Secuencia);
        return ResultadoDeAplicacion.Aplicado;
    }
}

/// <summary>Aplicador de un tipo que ya va en la versión 3: lo anterior llega por los conversores de prueba.</summary>
internal sealed class AplicadorConvertidoDePrueba(IConexionOperacion operacion, EstadoDeAplicacionDePrueba estado) : IAplicadorDeEvento
{
    public IReadOnlyList<string> Tipos { get; } = [ModuloDeAplicacionDePrueba.Convertido];

    public IReadOnlyList<int> Versiones { get; } = [3];

    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre) => [];

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        estado.CuerposConvertidos.Enqueue(sobre.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + sobre.Datos);
        await ModuloDeAplicacionDePrueba.ContarAsync(new ComandosSql(operacion), sobre, cancelacion);
        return ResultadoDeAplicacion.Aplicado;
    }
}

/// <summary>Conversor de prueba: sube <c>v</c> en uno y deja la marca del paso.</summary>
internal sealed class ConversorDePrueba(int deVersion) : IConversorDeEvento
{
    public string Tipo => ModuloDeAplicacionDePrueba.Convertido;

    public int DeVersion { get; } = deVersion;

    public string Convertir(string datos)
    {
        var nodo = JsonNode.Parse(datos)!.AsObject();
        nodo["v"] = DeVersion + 1;
        nodo["paso" + DeVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)] = true;
        return nodo.ToJsonString();
    }
}
