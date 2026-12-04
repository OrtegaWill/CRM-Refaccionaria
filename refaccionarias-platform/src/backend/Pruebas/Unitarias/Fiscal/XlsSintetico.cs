using System.Text;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// Un <c>.xls</c> inventado, escrito aquí registro por registro (flujo BIFF8 sin contenedor), con el diseño de las hojas del SAT: título, tabla de versión, encabezado con el nombre del
/// catálogo en la primera columna y, en algunas, un segundo renglón. Ningún dato es del catálogo oficial.
/// </summary>
public sealed class XlsSintetico
{
    /// <summary>Número con formato de ceros (<c>00</c>, <c>000</c>), como vienen muchas claves.</summary>
    public sealed record Ceros(double Valor, int Digitos);

    private readonly List<(string Nombre, List<object?[]> Renglones)> _hojas = [];

    public List<object?[]> Hoja(string nombre) => _hojas.Single(h => h.Nombre == nombre).Renglones;

    public XlsSintetico Quitar(string nombre)
    {
        _ = _hojas.RemoveAll(h => h.Nombre == nombre);
        return this;
    }

    private void Agregar(string nombre, object?[] encabezado, object?[]? segundo, params object?[][] datos)
    {
        var renglones = new List<object?[]> { new object?[] { "Catálogo inventado." }, new object?[] { "Versión CFDI", "Versión catálogo" }, new object?[] { 4.0, 1.0 }, Array.Empty<object?>(), encabezado };
        if (segundo is not null)
        {
            renglones.Add(segundo);
        }

        renglones.AddRange(datos);
        _hojas.Add((nombre, renglones));
    }

    public static XlsSintetico Completo()
    {
        var x = new XlsSintetico();
        var desde = new DateTime(2022, 1, 1);
        object?[] Encabezado(string catalogo) => [catalogo, "Descripción", "Fecha inicio de vigencia", "Fecha fin de vigencia"];
        void Simple(string catalogo, object clave, string descripcion) => x.Agregar(catalogo, Encabezado(catalogo), null, [clave, descripcion, desde]);

        Simple("c_FormaPago", new Ceros(7, 2), "Forma inventada");
        Simple("c_MetodoPago", "XYZ", "Método inventado");
        Simple("c_TipoDeComprobante", "Q", "Tipo inventado");
        x.Hoja("c_TipoDeComprobante").Add([null, null, desde]);
        Simple("c_Exportacion", "77", "Exportación inventada");
        x.Agregar("c_RegimenFiscal", ["c_RegimenFiscal", "Descripción", "Física", "Moral", "Fecha de inicio de vigencia", "Fecha de fin de vigencia"], null,
            [901.0, "Régimen inventado moral", "No", "Sí", desde], [902.0, "Régimen inventado, \"físico\"", "Sí", "No", desde, new DateTime(2026, 11, 29)]);
        x.Agregar("c_UsoCFDI", ["c_UsoCFDI", "Descripción", "Aplica para tipo persona", null, "Fecha inicio de vigencia", "Fecha fin de vigencia", "Régimen Fiscal Receptor"],
            [null, null, "Física", "Moral"], ["U01", "Uso inventado", "Sí", "No", desde, null, "901, 902"], ["U02", "Uso de un solo régimen", "Si", "Sí", desde, null, 901.0]);
        x.Agregar("c_ClaveProdServ", ["c_ClaveProdServ", "Descripción", "Incluir IVA trasladado", "FechaInicioVigencia", "FechaFinVigencia"], null,
            ["00000007", "Producto inventado", "Opcional", desde], [99999998.0, "Otro producto inventado", "Opcional", desde]);
        x.Agregar("c_ClaveUnidad", ["c_ClaveUnidad", "Nombre", "Descripción", "Nota", "Fecha de inicio de vigencia", "Fecha de fin de vigencia"], null, ["Q9", "Unidad inventada", "Larga", null, desde]);
        Simple("c_ObjetoImp", "88", "Objeto inventado");
        x.Agregar("c_Impuesto", ["c_Impuesto", "Descripción", "Retención", "Fecha inicio de vigencia", "Fecha fin de vigencia"], null, [new Ceros(9, 3), "Impuesto inventado", "Si", desde]);
        x.Agregar("c_TipoFactor", ["c_TipoFactor", "Fecha inicio de vigencia", "Fecha fin de vigencia"], null, ["Inventado", desde]);
        x.Agregar("c_TasaOCuota", ["Rango o Fijo", "c_TasaOCuota", null, "Impuesto", "Factor", "Traslado", "Retención", "Fecha inicio de vigencia", "Fecha fin de vigencia"],
            [null, "Valor mínimo", "Valor máximo"], ["Fijo", null, 0.123456, "XXX", "Tasa", "Sí", "No", desde], ["Rango", 0.0, 7.5, "YYY", "Cuota", "No", "Sí", desde]);
        Simple("c_TipoRelacion", new Ceros(4, 2), "Relación inventada");
        Simple("c_Periodicidad", "66", "Periodicidad inventada");
        Simple("c_Meses", "55", "Mes inventado");
        Simple("c_Moneda", "ZZQ", "Moneda inventada");
        object?[] codigo = ["c_CodigoPostal", "c_Estado", "Fecha inicio de vigencia ", "Fecha fin de vigencia"];
        x.Agregar("c_CodigoPostal_Parte_1", codigo, [null, "Descripción del Huso Horario"], ["00007", "XXX", desde], ["Continúa en c_CodigoPostal_2"]);
        x.Agregar("c_CodigoPostal_Parte_2", codigo, [null, "Descripción del Huso Horario"], ["99998", "YYY", desde]);
        x.Agregar("c_Pais", ["c_Pais", "Descripción"], null, ["QQQ", "Hoja que no se usa"]);
        return x;
    }

    public byte[] Escribir()
    {
        // Formatos propios: 0 general, 14 fecha (integrados), 164 y 165 de ceros.
        ushort[] formatos = [0, 14, 164, 165];
        var globales = new List<byte[]>
        {
            Registro(0x0809, w => Bof(w, 0x0005)),
            Registro(0x0042, w => w.Write((ushort)1200)),
            Registro(0x041E, w => Formato(w, 164, "00")),
            Registro(0x041E, w => Formato(w, 165, "000")),
        };
        globales.AddRange(formatos.Select(f => Registro(0x00E0, w =>
        {
            w.Write((ushort)0);
            w.Write(f);
            w.Write(new byte[5]);
            w.Write((byte)0xFC);
            w.Write(new byte[10]);
        })));
        var hojas = _hojas.Select(h => Hoja(h.Renglones)).ToList();
        var largoDeLasHojas = _hojas.Select(h => 12 + (h.Nombre.Length * 2)).Sum();
        var posicion = globales.Sum(r => r.Length) + largoDeLasHojas + 4;
        for (var i = 0; i < _hojas.Count; i++)
        {
            var (nombre, inicio) = (_hojas[i].Nombre, posicion);
            globales.Add(Registro(0x0085, w =>
            {
                w.Write(inicio);
                w.Write((ushort)0);
                w.Write((byte)nombre.Length);
                w.Write((byte)1);
                w.Write(Encoding.Unicode.GetBytes(nombre));
            }));
            posicion += hojas[i].Length;
        }

        globales.Add(Registro(0x000A, _ => { }));
        return [.. globales.SelectMany(r => r), .. hojas.SelectMany(h => h)];
    }

    private static byte[] Hoja(List<object?[]> renglones)
    {
        var registros = new List<byte[]> { Registro(0x0809, w => Bof(w, 0x0010)) };
        for (var f = 0; f < renglones.Count; f++)
        {
            for (var c = 0; c < renglones[f].Length; c++)
            {
                var (fila, columna, valor) = ((ushort)f, (ushort)c, renglones[f][c]);
                if (valor is string texto)
                {
                    registros.Add(Registro(0x0204, w =>
                    {
                        w.Write(fila);
                        w.Write(columna);
                        w.Write((ushort)0);
                        w.Write((ushort)texto.Length);
                        w.Write((byte)1);
                        w.Write(Encoding.Unicode.GetBytes(texto));
                    }));
                }
                else if (valor is not null)
                {
                    var (numero, estilo) = valor switch
                    {
                        DateTime d => (d.ToOADate(), 1),
                        Ceros z => (z.Valor, z.Digitos == 2 ? 2 : 3),
                        _ => ((double)valor, 0),
                    };
                    registros.Add(Registro(0x0203, w =>
                    {
                        w.Write(fila);
                        w.Write(columna);
                        w.Write((ushort)estilo);
                        w.Write(numero);
                    }));
                }
            }
        }

        registros.Add(Registro(0x000A, _ => { }));
        return [.. registros.SelectMany(r => r)];
    }

    private static void Bof(BinaryWriter w, ushort tipo)
    {
        w.Write((ushort)0x0600);
        w.Write(tipo);
        w.Write(new byte[12]);
    }

    private static void Formato(BinaryWriter w, ushort indice, string formato)
    {
        w.Write(indice);
        w.Write((ushort)formato.Length);
        w.Write((byte)0);
        w.Write(Encoding.Latin1.GetBytes(formato));
    }

    private static byte[] Registro(ushort tipo, Action<BinaryWriter> cuerpo)
    {
        using var memoria = new MemoryStream();
        using (var w = new BinaryWriter(memoria, Encoding.UTF8, leaveOpen: true))
        {
            cuerpo(w);
        }

        var datos = memoria.ToArray();
        return [.. BitConverter.GetBytes(tipo), .. BitConverter.GetBytes((ushort)datos.Length), .. datos];
    }
}
