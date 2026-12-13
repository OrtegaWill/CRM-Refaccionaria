using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// AUT: un paquete ZIP ficticio de la versión del catálogo vehicular (SPEC-DEMO-001 §4): 5 marcas inventadas, 15 modelos, 30 configuraciones,
/// 60 partes con su vínculo a un producto y más de 200 aplicaciones. Nada es compatibilidad real (BR-AUT-001; DEC-251.1).
/// </summary>
public static class MaestrosDeAutomotriz
{
    private const int Partes = 60;
    private static readonly int[] Anios = [2018, 2022];

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        // El cuerpo multiparte lleva una frontera al azar: no sirve de clave de idempotencia. Si la versión ya está, se consulta y no se repite.
        var existentes = await Ayudas.ListarTodoAsync(c, "aut.version.listar", "/aut/versiones");
        if (existentes.Any(v => v.TryGetProperty("numero", out var n) && n.TryGetInt32(out var numero) && numero == 1 && v.Cadena("estado") is "activa" or "validada"))
        {
            return;
        }

        var paquete = Construir(c);
        var carga = await c.Api.PostArchivoAsync("aut.version.cargar", "/aut/versiones", c.Admin, "catalogo-vehicular.zip", paquete, new Dictionary<string, string> { ["numero"] = "1" });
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

    private static byte[] Construir(ContextoDeGeneracion c)
    {
        // IT-588 (DEC-270): marcas, modelos, motores y tipos de parte inventados de Datos/textos.json; las partes describen el producto ligado.
        var aut = DatosDeLaDemo.Actual.Textos.GetProperty("automotriz");
        var fuente = aut.GetProperty("fuente").GetString()!;
        var prefijo = aut.GetProperty("prefijoParte").GetString()!;
        var motores = aut.GetProperty("motores").EnumerateArray().Select(m => m.GetString()!).ToArray();
        var tipos = aut.GetProperty("tiposParte").EnumerateArray().Select(t => (Clave: t.GetProperty("clave").GetString()!, Nombre: t.GetProperty("nombre").GetString()!)).ToArray();
        var marcas = aut.GetProperty("marcas").EnumerateArray().Select(m => (Clave: m.GetProperty("clave").GetString()!, Nombre: m.GetProperty("nombre").GetString()!, Modelos: m.GetProperty("modelos").EnumerateArray().Select(x => x.GetString()!).ToArray())).ToList();
        var modelos = marcas.SelectMany(m => m.Modelos.Select((nombre, n) => (Marca: m.Clave, Clave: $"{m.Clave}-{n + 1}", Nombre: nombre))).ToList();
        var configs = modelos.SelectMany((m, i) => Anios.Select(a => (m.Marca, Modelo: m.Clave, Anio: a, Motor: motores[i % motores.Length]))).ToList();
        var ligados = c.Productos.Where(p => !p.Inactivo).Take(Partes).ToList();
        string Numero(int n) => $"{prefijo}-{40000 + (n * 37):D5}";
        static string SinComas(string texto) => texto.Replace(", ", " ", StringComparison.Ordinal).Replace(",", string.Empty, StringComparison.Ordinal);
        var csv = new Dictionary<string, List<string[]>>
        {
            ["marcas"] = [["clave", "nombre"], .. marcas.Select(m => new[] { m.Clave, m.Nombre })],
            ["modelos"] = [["marca", "clave", "nombre"], .. modelos.Select(m => new[] { m.Marca, m.Clave, m.Nombre })],
            ["configuraciones"] = [["marca", "modelo", "anio", "motor"], .. configs.Select(k => new[] { k.Marca, k.Modelo, k.Anio.ToString(CultureInfo.InvariantCulture), k.Motor })],
            ["tiposParte"] = [["clave", "nombre", "nivel", "dependeDeMotor"], .. tipos.Select(t => new[] { t.Clave, t.Nombre, "tipo", "false" })],
            ["partes"] = [["numero", "tipoParte", "descripcion"], .. Enumerable.Range(1, Partes).Select(n => new[]
            {
                Numero(n), tipos[n % tipos.Length].Clave,
                SinComas(n <= ligados.Count && c.NombresDeProductos.TryGetValue(ligados[n - 1].Id, out var nombre) ? nombre : tipos[n % tipos.Length].Nombre + " " + Numero(n)),
            })],
            ["aplicaciones"] =
            [
                ["numeroParte", "marca", "modelo", "anio", "posicion", "lado", "fuente", "motor"],
                .. Enumerable.Range(1, Partes).SelectMany(n => Enumerable.Range(0, 4).Select(k =>
                {
                    var cfg = configs[(n * 3 + k * 7) % configs.Count];
                    return new[] { Numero(n), cfg.Marca, cfg.Modelo, cfg.Anio.ToString(CultureInfo.InvariantCulture), "delantera", "ambos", fuente, cfg.Motor };
                })),
            ],
            ["referenciasCruzadas"] = [["numeroOrigen", "numeroDestino", "tipo", "fuente"], .. Enumerable.Range(1, 10).Select(n => new[] { Numero(n), Numero(n + 10), "equivalente", fuente })],
            ["vinculos"] = [["codigoConcepto", "numeroParte", "tipoOpcion"], .. ligados.Select((p, n) => new[] { p.Codigo, Numero(n + 1), "original" })],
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
