using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// AUT: un paquete ZIP ficticio de la versión del catálogo vehicular (SPEC-DEMO-001 §4): 5 marcas ficticias, 15 modelos, 30 configuraciones,
/// 60 partes con su vínculo a un producto DEMO y más de 200 aplicaciones. Nada es compatibilidad real (BR-AUT-001; DEC-251.1).
/// </summary>
public static class MaestrosDeAutomotriz
{
    private const int Partes = 60;
    private static readonly int[] Anios = [2018, 2022];
    private const string Fuente = "DEMO ficticia";

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        // El cuerpo multiparte lleva una frontera al azar: no sirve de clave de idempotencia. Si la versión ya está, se consulta y no se repite.
        var existentes = await Ayudas.ListarTodoAsync(c, "aut.version.listar", "/aut/versiones");
        if (existentes.Any(v => v.TryGetProperty("numero", out var n) && n.TryGetInt32(out var numero) && numero == 1 && v.Cadena("estado") is "activa" or "validada"))
        {
            return;
        }

        var paquete = Construir(c.Productos);
        var carga = await c.Api.PostArchivoAsync("aut.version.cargar", "/aut/versiones", c.Admin, "demo-catalogo.zip", paquete, new Dictionary<string, string> { ["numero"] = "1" });
        var id = carga.Id;
        for (var intento = 0; intento < 120; intento++)
        {
            var actual = await c.Api.GetAsync("aut.version.estado", $"/aut/versiones/{id}", c.Admin);
            var estado = actual.TextoDe("estado");
            if (estado == "activa")
            {
                break;
            }

            if (estado == "validada")
            {
                await c.Api.PostAsync("aut.version.activar", $"/aut/versiones/{id}/activar", new { version = actual.Cuerpo!.Value.Version() }, c.Admin);
                break;
            }

            if (estado is "conErrores" or "incompleta")
            {
                throw new FallaDeRutaException("aut.version.estado", $"/aut/versiones/{id}", actual.Estado, "aut.version." + estado);
            }

            await Task.Delay(1000);
        }

        c.Contar("aut.version", 1);
    }

    private static byte[] Construir(List<ProductoDemo> productos)
    {
        var marcas = Enumerable.Range(1, 5).Select(m => ($"VM{m}", $"DEMO Marca Vehículo {m}")).ToList();
        var modelos = marcas.SelectMany(m => Enumerable.Range(1, 3).Select(n => (Marca: m.Item1, Clave: $"{m.Item1}-MOD{n}", Nombre: $"DEMO Modelo {n}"))).ToList();
        var configs = modelos.SelectMany(m => Anios.Select(a => (m.Marca, Modelo: m.Clave, Anio: a))).ToList();
        var csv = new Dictionary<string, List<string[]>>
        {
            ["marcas"] = [["clave", "nombre"], .. marcas.Select(m => new[] { m.Item1, m.Item2 })],
            ["modelos"] = [["marca", "clave", "nombre"], .. modelos.Select(m => new[] { m.Marca, m.Clave, m.Nombre })],
            ["configuraciones"] = [["marca", "modelo", "anio", "motor"], .. configs.Select(k => new[] { k.Marca, k.Modelo, k.Anio.ToString(CultureInfo.InvariantCulture), "DEMO-M1" })],
            ["tiposParte"] = [["clave", "nombre", "nivel", "dependeDeMotor"], ["DEMO-PARTE", "DEMO Parte ficticia", "tipo", "false"]],
            ["partes"] = [["numero", "tipoParte", "descripcion"], .. Enumerable.Range(1, Partes).Select(n => new[] { $"DEMOP-{n:D4}", "DEMO-PARTE", $"DEMO parte ficticia {n}" })],
            ["aplicaciones"] =
            [
                ["numeroParte", "marca", "modelo", "anio", "posicion", "lado", "fuente", "motor"],
                .. Enumerable.Range(1, Partes).SelectMany(n => Enumerable.Range(0, 4).Select(k =>
                {
                    var cfg = configs[(n * 3 + k * 7) % configs.Count];
                    return new[] { $"DEMOP-{n:D4}", cfg.Marca, cfg.Modelo, cfg.Anio.ToString(CultureInfo.InvariantCulture), "delantera", "ambos", Fuente, "DEMO-M1" };
                })),
            ],
            ["referenciasCruzadas"] = [["numeroOrigen", "numeroDestino", "tipo", "fuente"], .. Enumerable.Range(1, 10).Select(n => new[] { $"DEMOP-{n:D4}", $"DEMOP-{n + 10:D4}", "equivalente", Fuente })],
            ["vinculos"] = [["codigoConcepto", "numeroParte", "tipoOpcion"], .. productos.Where(p => !p.Inactivo).Take(Partes).Select((p, n) => new[] { p.Codigo, $"DEMOP-{n + 1:D4}", "original" })],
        };
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (seccion, filas) in csv)
            {
                var entrada = zip.CreateEntry(seccion + ".csv");
                using var escritor = new StreamWriter(entrada.Open(), new UTF8Encoding(false));
                foreach (var fila in filas)
                {
                    escritor.Write(string.Join(',', fila));
                    escritor.Write("\r\n");
                }
            }
        }

        return memoria.ToArray();
    }
}
