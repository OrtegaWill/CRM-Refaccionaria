using System.Text;

namespace Plataforma.Herramientas.AsignacionFiscal.Pruebas;

/// <summary>Datos totalmente ficticios (DEMO). Las claves de 8 dígitos 99000001 a 99000004 no son del catálogo SAT real.</summary>
internal sealed class Carpeta : IDisposable
{
    public Carpeta() => Ruta = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "asig-fiscal-" + Guid.NewGuid().ToString("N"))).FullName;

    public string Ruta { get; }

    public string Escribir(string nombre, string contenido, bool bom = false)
    {
        var ruta = Path.Combine(Ruta, nombre);
        File.WriteAllText(ruta, contenido, new UTF8Encoding(bom));
        return ruta;
    }

    public string Leer(string nombre) => File.ReadAllText(Path.Combine(Ruta, nombre), new UTF8Encoding(false));

    public void Dispose() => Directory.Delete(Ruta, true);
}

internal static class Datos
{
    public static readonly DateOnly Hoy = new(2026, 12, 8);

    public const string CatalogoDemo =
        "codigo,nombre,familia\n" +
        "D-001,Balata delantera DEMO,\n" +
        "D-002,Balata trasera DEMO,\n" +
        "D-003,Filtro de aceite DEMO,\n" +
        "D-004,\"Foco, \"\"H4\"\" 24V DEMO\",Eléctrico\n";

    public const string SatProductos =
        "clave,descripcion,fecha_inicio,fecha_fin\n" +
        "99000001,DEMO uno,2020-01-01,\n" +
        "99000002,DEMO dos,2020-01-01,\n" +
        "99000003,DEMO vencida,2020-01-01,2022-12-31\n" +
        "99000004,DEMO futura,2030-01-01,\n";

    public const string SatUnidades =
        "clave,descripcion,fecha_inicio,fecha_fin\n" +
        "H87,DEMO pieza,2020-01-01,\n" +
        "XBX,DEMO caja,2020-01-01,\n";

    public const string Encabezado = "familia,cantidad,ejemplo1,ejemplo2,ejemplo3,clave_prod_serv_sat,clave_unidad_sat,tasa_iva,nota\n";

    public static int Correr(string[] args, out string salida, out string errores)
    {
        var o = new StringWriter();
        var e = new StringWriter();
        var codigo = Entrada.Ejecutar(args, o, e, Hoy);
        salida = o.ToString();
        errores = e.ToString();
        return codigo;
    }
}
