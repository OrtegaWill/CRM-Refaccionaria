using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion;

public sealed record ErrorDeFila(int Fila, string? Columna, string Codigo, string Mensaje);

public sealed record ImportacionDto(
    Guid Id,
    string Estado,
    string NombreArchivo,
    bool Simular,
    int TotalFilas,
    int FilasCorrectas,
    int FilasConError,
    int ConceptosCreados,
    int ConceptosActualizados,
    int PreciosCreados,
    IReadOnlyList<ErrorDeFila>? Errores,
    PersonaDto CreadoPor,
    DateTimeOffset CreadoEn,
    DateTimeOffset? AplicadaEn,
    int Avance,
    int ImpuestosAsignados,
    int ImpuestosPorOmision,
    int ConceptosNuevosSinImpuesto,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? TotalErrores = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Huella = null);

/// <summary>Lector de la plantilla CSV (RFC 4180): comillas, comillas dobles escapadas y separador coma o punto y coma según el encabezado.</summary>
public static class LectorDePlantilla
{
    public static IReadOnlyList<string> Columnas { get; } =
        ["codigo", "nombre", "tipo", "unidad", "categoria", "marca", "descripcion", "costo_referencia", "codigo_barras", "lista", "precio", "impuesto"];

    /// <summary>La plantilla vacía: solo los encabezados, en UTF-8 con marca BOM para que Excel respete los acentos (DEC-125 punto 5).</summary>
    public static byte[] Plantilla() => [.. new UTF8Encoding(true).GetPreamble(), .. new UTF8Encoding(false).GetBytes(string.Join(',', Columnas) + "\r\n")];

    /// <summary>
    /// UTF-8, con o sin marca BOM; si los bytes no son UTF-8 válido, Windows-1252, que es lo que guarda Excel en español como «CSV»
    /// (DEC-125 punto 5). Un archivo UTF-8 válido nunca se lee como Windows-1252.
    /// </summary>
    public static string Decodificar(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        try
        {
            return new UTF8Encoding(false, true).GetString(contenido);
        }
        catch (ArgumentException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(contenido);
        }
    }

    public static IReadOnlyList<IReadOnlyList<string>> Leer(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        if (texto.Length > 0 && texto[0] == '﻿')
        {
            texto = texto[1..];
        }

        var primeraLinea = texto.Split('\n', 2)[0];
        var separador = primeraLinea.Count(c => c == ';') > primeraLinea.Count(c => c == ',') ? ';' : ',';
        var filas = new List<IReadOnlyList<string>>();
        var fila = new List<string>();
        var celda = new StringBuilder();
        var entreComillas = false;
        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (entreComillas)
            {
                if (c == '"' && i + 1 < texto.Length && texto[i + 1] == '"')
                {
                    _ = celda.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    entreComillas = false;
                }
                else
                {
                    _ = celda.Append(c);
                }

                continue;
            }

            if (c == '"')
            {
                entreComillas = true;
            }
            else if (c == separador)
            {
                fila.Add(celda.ToString());
                _ = celda.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n')
                {
                    i++;
                }

                fila.Add(celda.ToString());
                _ = celda.Clear();
                if (fila.Count > 1 || fila[0].Length > 0)
                {
                    filas.Add(fila);
                }

                fila = [];
            }
            else
            {
                _ = celda.Append(c);
            }
        }

        if (celda.Length > 0 || fila.Count > 0)
        {
            fila.Add(celda.ToString());
            filas.Add(fila);
        }

        return filas;
    }
}

/// <summary>
/// Importación de conceptos desde la plantilla CSV propia (§6.2, FR-CAT-013; DEC-116 punto 10): carga, validación completa y reporte por fila.
/// Sin errores y sin simulación se aplica todo en una sola transacción; con errores no se aplica nada. La fila que ya existe se identifica por
/// el código y se actualiza (DEC-115 punto 6). Hasta 5 000 filas se procesan de inmediato; más, en segundo plano, con estado consultable (DEC-116 punto 10).
/// Aplicar un archivo con precios o de más de 5 000 filas exige la huella de su simulación (DEC-116 punto 6).
/// </summary>
public sealed class ImportarConceptos(
    IConexionOperacion operacion,
    ComandosSql sql,
    FabricaDeOperaciones fabrica,
    AdministrarConceptos conceptos,
    AdministrarPrecios precios,
    PermisosDelActor permisos,
    IUsuarios usuarios,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    ActorDeProceso actor,
    Microsoft.Extensions.Configuration.IConfiguration configuracion,
    IParametros parametros)
{
    public const int FilasMaximas = 5000;
    public const int FilasMaximasEnSegundoPlano = 50_000;
    public const string CodigoPrecioBajoCosto = "cat.precio.requiere_autorizacion";
    public const int BytesMaximos = 5 * 1024 * 1024;
    public const int ErroresEnLaRespuesta = 100;
    private const int ErroresGuardados = 10_000;
    private const decimal CostoMaximo = 9_999_999_999.9999m;
    private const decimal PrecioMaximo = 999_999_999_999.99m;

    /// <summary>Parámetro de empresa con las claves que reciben los conceptos nuevos sin impuesto en el archivo (DEC-296 punto 4, BR-CORE-013). Solo lo usa la importación.</summary>
    public const string ParametroDeImpuestosPorOmision = "cat.importacion.impuestos_por_omision";

    private const int ImpuestoMaximoDeCaracteres = 500;

    /// <summary>Punto decimal y sin separador de miles: «12,50» es un error de la fila, nunca 1250 (BR-CAT-006).</summary>
    private const NumberStyles EstiloDeImporte = NumberStyles.Number & ~NumberStyles.AllowThousands;

    /// <summary>Las cifras escritas, no el valor: «1.250» pudo querer ser mil doscientos cincuenta (BR-CAT-006, DEC-219 H-32 B). Solo para precios; el costo admite cuatro decimales.</summary>
    private static int CifrasTrasElPunto(string texto) => texto.IndexOf('.') is var punto and >= 0 ? texto.Skip(punto + 1).Count(char.IsAsciiDigit) : 0;

    private sealed record Fila(
        int Numero, string Codigo, string? Nombre, string? Tipo, string? Unidad, string? Categoria, string? Marca, string? Descripcion, string? Costo, string? CodigoBarras, string? Lista, string? Precio, string? Impuesto);

    /// <summary>Lo que el concepto existente tiene hoy: sirve para no escribir nada cuando la fila no cambia nada (reimportar es inocuo).</summary>
    private sealed record Existente(Guid Id, int Version, string Tipo, decimal? Costo, string Estado, decimal Tasas, string Nombre, string? Descripcion, Guid? CategoriaId, Guid? MarcaId, Guid UnidadId);

    /// <summary>
    /// <c>Impuestos</c>: el conjunto que se escribe (nulo: no se toca; vacío: se quitan). <c>PorOmision</c>: un concepto nuevo que recibe los del parámetro.
    /// <c>NuevoSinImpuesto</c>: un concepto nuevo que queda sin impuestos.
    /// </summary>
    private sealed record Resolucion(
        Guid? ConceptoId, int? Version, Guid? UnidadId, Guid? CategoriaId, Guid? MarcaId, Guid? ListaId, decimal? Costo, decimal? Precio,
        IReadOnlyList<Guid>? Impuestos, bool PorOmision, bool NuevoSinImpuesto, Existente? Actual);

    private sealed record Preparado(string Nombre, List<Fila> Filas, bool ConColumnaDeImpuesto);

    private sealed record ImpuestoCitado(Guid Id, bool Activo, decimal Tasa);

    /// <summary>Los tres contadores de impuestos del resumen (DEC-296 punto 4): conjuntos que se escriben, nuevos con los de omisión y nuevos sin impuestos.</summary>
    private sealed record Contadores(int Asignados, int PorOmision, int NuevosSinImpuesto)
    {
        public static Contadores Ninguno { get; } = new(0, 0, 0);

        public static Contadores De(Dictionary<int, Resolucion> resoluciones) => new(
            resoluciones.Count(r => r.Value.Impuestos is not null), resoluciones.Count(r => r.Value.PorOmision), resoluciones.Count(r => r.Value.NuevoSinImpuesto));
    }

    private abstract record ClavesDeImpuesto
    {
        public sealed record Ninguna : ClavesDeImpuesto;

        public sealed record Claves(IReadOnlyList<string> Valores) : ClavesDeImpuesto;

        public sealed record Invalida(string Motivo) : ClavesDeImpuesto;
    }

    /// <summary>
    /// La forma de la celda <c>impuesto</c> y del parámetro: claves separadas por «|», comparación exacta, sin segmentos vacíos ni repetidos, 500 caracteres como máximo.
    /// Un «-» solo en la celda es «sin impuestos»; mezclado con claves es inválido. En el parámetro, «-» no tiene sentido (ya lo vacío es «ninguno»).
    /// </summary>
    private static ClavesDeImpuesto LeerClaves(string texto, bool admiteGuion)
    {
        if (texto.Length > ImpuestoMaximoDeCaracteres)
        {
            return new ClavesDeImpuesto.Invalida($"No puede pasar de {ImpuestoMaximoDeCaracteres} caracteres.");
        }

        if (texto == "-" && admiteGuion)
        {
            return new ClavesDeImpuesto.Ninguna();
        }

        var claves = texto.Split('|').Select(c => c.Trim()).ToList();
        if (claves.Any(c => c.Length == 0))
        {
            return new ClavesDeImpuesto.Invalida("Hay una clave vacía: separe las claves con una sola «|» y sin dejar extremos vacíos.");
        }

        if (claves.Contains("-"))
        {
            return new ClavesDeImpuesto.Invalida("«-» va solo: significa que el concepto no lleva impuestos.");
        }

        return claves.Distinct(StringComparer.Ordinal).Count() != claves.Count
            ? new ClavesDeImpuesto.Invalida("Hay una clave repetida.")
            : new ClavesDeImpuesto.Claves(claves);
    }

    public const string MensajeDeExcel = "Excel directo no se lee: abra el archivo en Excel y guárdelo como «CSV (delimitado por comas)», luego súbalo.";

    private static Resultado<Preparado> Preparar(string? nombreArchivo, byte[]? contenido)
    {
        if (contenido is null || contenido.Length == 0)
        {
            return Resultado.Fallo<Preparado>(ErroresCatalogo.ImportacionArchivoNoValido("El archivo está vacío."));
        }

        if (contenido.Length > BytesMaximos)
        {
            return Resultado.Fallo<Preparado>(ErroresCatalogo.ImportacionArchivoGrande(FilasMaximasEnSegundoPlano));
        }

        var nombre = Path.GetFileName(nombreArchivo ?? string.Empty);
        nombre = string.IsNullOrWhiteSpace(nombre) ? "importacion.csv" : (nombre.Length > 255 ? nombre[..255] : nombre);
        // Un .xlsx (o cualquier archivo comprimido, que empieza con «PK») no se lee: se pide guardarlo como CSV (DEC-125 punto 5).
        if (nombre.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || nombre.EndsWith(".xls", StringComparison.OrdinalIgnoreCase)
            || (contenido.Length >= 2 && contenido[0] == (byte)'P' && contenido[1] == (byte)'K'))
        {
            return Resultado.Fallo<Preparado>(ErroresCatalogo.ImportacionArchivoNoValido(MensajeDeExcel));
        }

        if (!nombre.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Fallo<Preparado>(ErroresCatalogo.ImportacionArchivoNoValido("Solo se admite la plantilla CSV (se abre y se guarda desde Excel)."));
        }

        var celdas = LectorDePlantilla.Leer(LectorDePlantilla.Decodificar(contenido));

        if (celdas.Count == 0)
        {
            return Resultado.Fallo<Preparado>(ErroresCatalogo.ImportacionArchivoNoValido("El archivo no trae encabezado."));
        }

        var encabezado = celdas[0].Select(c => c.Trim().ToLowerInvariant()).ToList();
        var conColumnaDeImpuesto = encabezado.Contains("impuesto");
        var faltantes = encabezado.Contains("codigo") ? [] : new List<string> { "codigo" };
        var desconocidas = encabezado.Where(c => !LectorDePlantilla.Columnas.Contains(c)).ToList();
        if (faltantes.Count > 0 || desconocidas.Count > 0)
        {
            return Resultado.Fallo<Preparado>(ErroresCatalogo.ImportacionArchivoNoValido(
                faltantes.Count > 0 ? "Falta la columna «codigo»." : $"Columna desconocida: «{desconocidas[0]}». Columnas: {string.Join(", ", LectorDePlantilla.Columnas)}."));
        }

        if (celdas.Count - 1 > FilasMaximasEnSegundoPlano)
        {
            return Resultado.Fallo<Preparado>(ErroresCatalogo.ImportacionArchivoGrande(FilasMaximasEnSegundoPlano));
        }

        string? Valor(IReadOnlyList<string> f, string columna)
        {
            var i = encabezado.IndexOf(columna);
            return i >= 0 && i < f.Count && !string.IsNullOrWhiteSpace(f[i]) ? f[i].Trim() : null;
        }

        return Resultado.Correcto(new Preparado(nombre, [.. celdas.Skip(1).Select((f, i) => new Fila(
            i + 2, Valor(f, "codigo") ?? string.Empty, Valor(f, "nombre"), Valor(f, "tipo"), Valor(f, "unidad"), Valor(f, "categoria"), Valor(f, "marca"),
            Valor(f, "descripcion"), Valor(f, "costo_referencia"), Valor(f, "codigo_barras"), Valor(f, "lista"), Valor(f, "precio"), Valor(f, "impuesto")))], conColumnaDeImpuesto));
    }

    /// <summary>La huella de la simulación de un archivo: lo que se simuló es exactamente el archivo que se aplica.</summary>
    /// <summary>
    /// La huella de la simulación de un archivo: lo que se simuló es exactamente el archivo que se aplica y el valor del parámetro de impuestos por omisión que
    /// se leyó al simular (DEC-296 punto 4). Con el parámetro vacío es la huella del archivo, como siempre.
    /// </summary>
    private static string HuellaDe(byte[] contenido, string porOmision) =>
        Convert.ToHexStringLower(SHA256.HashData(porOmision.Length == 0 ? contenido : [.. contenido, 0, .. Encoding.UTF8.GetBytes("impuestos_por_omision=" + porOmision)]));

    /// <summary>El parámetro de impuestos por omisión de la empresa de la sucursal (recortado); vacío si no hay valor o no se puede leer.</summary>
    private async Task<string> ImpuestosPorOmisionAsync(Guid sucursalId, CancellationToken ct)
    {
        var parametro = await parametros.ObtenerAsync(ParametroDeImpuestosPorOmision, sucursalId, ct);
        return parametro.EsCorrecto ? parametro.Valor.Valor.Trim() : string.Empty;
    }

    public Task<Resultado<ImportacionDto>> EjecutarAsync(
        SesionActual sesion, string? nombreArchivo, byte[]? contenido, bool simular, string? huella, CancellationToken cancelacion, Guid? idSolicitado = null)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var preparado = Preparar(nombreArchivo, contenido);
                if (!preparado.EsCorrecto)
                {
                    return Resultado.Fallo<ImportacionDto>(preparado.Error!);
                }

                var nombre = preparado.Valor.Nombre;
                var filas = preparado.Valor.Filas;
                var porOmision = await ImpuestosPorOmisionAsync(sesion.SucursalId, ct);
                var huellaDelArchivo = HuellaDe(contenido!, porOmision);

                var tienePrecios = filas.Any(f => f.Precio is not null || f.Lista is not null);
                var tieneCosto = filas.Any(f => f.Costo is not null);
                if ((tienePrecios && !await permisos.TieneAsync(PermisosDeCatalogo.PrecioAdministrar, ct))
                    || (tieneCosto && !await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct)))
                {
                    return Resultado.Fallo<ImportacionDto>(ErroresCatalogo.PermisoDenegado());
                }

                // La simulación previa es obligatoria y la exige el servidor (DEC-116 punto 6; con impuestos, DEC-296 punto 4).
                ErrorRegla? ExigirHuella() =>
                    string.IsNullOrWhiteSpace(huella) ? ErroresCatalogo.ImportacionSimulacionRequerida()
                    : string.Equals(huella, huellaDelArchivo, StringComparison.Ordinal) ? null : ErroresCatalogo.ImportacionSimulacionObsoleta();

                var huellaExigida = !simular && (tienePrecios || filas.Count > FilasInmediatas || filas.Any(f => f.Impuesto is not null));
                if (huellaExigida && ExigirHuella() is { } sinHuella)
                {
                    return Resultado.Fallo<ImportacionDto>(sinHuella);
                }

                var errores = new List<ErrorDeFila>();
                var resoluciones = await ValidarAsync(sesion.EmpresaId, filas, preparado.Valor.ConColumnaDeImpuesto, porOmision, errores, ct);
                if (!simular && !huellaExigida && errores.Count == 0 && resoluciones.Values.Any(r => r.PorOmision) && ExigirHuella() is { } sinHuellaPorOmision)
                {
                    // Los impuestos por omisión llegan a conceptos nuevos sin que el archivo lo diga: se simulan antes (DEC-296 punto 4).
                    return Resultado.Fallo<ImportacionDto>(sinHuellaPorOmision);
                }

                var correctas = filas.Count - errores.Select(e => e.Fila).Distinct().Count();
                var creados = resoluciones.Count(r => r.Value.ConceptoId is null);
                var actualizados = resoluciones.Count - creados;
                var conPrecio = resoluciones.Count(r => r.Value.Precio is not null);
                var contadores = Contadores.De(resoluciones);
                // DEC-137, H7: quien aplica puede elegir el identificador para consultar el avance mientras la petición sigue abierta.
                var id = !simular && idSolicitado is { } elegido && elegido != Guid.Empty ? elegido : identificadores.Nuevo();
                var ahora = reloj.Ahora;

                if (errores.Count > 0)
                {
                    if (simular)
                    {
                        return Resultado.Correcto((await GuardarAsync(sesion, id, nombre, "simulada", true, filas.Count, correctas, errores, 0, 0, 0, Contadores.Ninguno, null, sql, ct)) with { Huella = huellaDelArchivo });
                    }

                    // La carga real con errores no aplica nada y se revierte; su registro se guarda aparte para que se pueda consultar.
                    await using var propia = fabrica.Nueva();
                    propia.Auditoria.UsuarioId = sesion.UsuarioId;
                    propia.Auditoria.EmpresaId = sesion.EmpresaId;
                    propia.Auditoria.SucursalId = sesion.SucursalId;
                    var propiaSql = new ComandosSql(propia);
                    var idRepetido = false;
                    _ = await propia.EjecutarAsync(
                        async c2 =>
                        {
                            try
                            {
                                _ = await GuardarAsync(sesion, id, nombre, "fallida", false, filas.Count, correctas, errores, 0, 0, 0, Contadores.Ninguno, null, propiaSql, c2);
                            }
                            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                            {
                                idRepetido = true;
                            }

                            return Resultado.Correcto();
                        },
                        ct);
                    if (idRepetido)
                    {
                        // El identificador que eligió quien aplica ya lo usa otra importación: 422, igual que en la ruta inmediata.
                        return Resultado.Fallo<ImportacionDto>(ErroresCatalogo.DatosInvalidos([new DetalleError("id", "Ya se usó.")]));
                    }

                    return Resultado.Fallo<ImportacionDto>(ErroresCatalogo.ImportacionConErrores(id, [.. errores.Take(ErroresEnLaRespuesta).Select(e => new DetalleError($"fila {e.Fila}", e.Mensaje))]));
                }

                if (simular)
                {
                    return Resultado.Correcto((await GuardarAsync(sesion, id, nombre, "simulada", true, filas.Count, correctas, errores, creados, actualizados, conPrecio, contadores, null, sql, ct)) with { Huella = huellaDelArchivo });
                }

                if (filas.Count > FilasInmediatas)
                {
                    // Más de 5 000 filas: se encola y un proceso en segundo plano la aplica (todo o nada), con estado consultable.
                    try
                    {
                        return Resultado.Correcto(await EncolarAsync(sesion, id, nombre, contenido!, huellaDelArchivo, filas.Count, ct));
                    }
                    catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                    {
                        return Resultado.Fallo<ImportacionDto>(ErroresCatalogo.DatosInvalidos([new DetalleError("id", "Ya se usó.")]));
                    }
                }

                // Hasta 5 000 filas se aplican en esta misma petición (DEC-116 punto 10), pero el avance se ve desde otra: el registro se confirma
                // aparte antes de empezar, como «procesando» y sin contenido (el proceso en segundo plano solo toma los que tienen archivo).
                if (!await PublicarInicioAsync(sesion, id, nombre, filas.Count, ct))
                {
                    return Resultado.Fallo<ImportacionDto>(ErroresCatalogo.DatosInvalidos([new DetalleError("id", "Ya se usó.")]));
                }

                var concluida = false;
                _ = EnCurso.TryAdd(id, 0);
                try
                {
                    var aplicado = await AplicarAsync(sesion, filas, resoluciones, ct, a => PublicarAvanceAsync(id, a, ct));
                    if (aplicado is not null)
                    {
                        return Resultado.Fallo<ImportacionDto>(aplicado);
                    }

                    var dto = await ConcluirInmediataAsync(sesion, id, nombre, filas.Count, correctas, creados, actualizados, conPrecio, contadores, ahora, ct);
                    if (dto is null)
                    {
                        // Otro proceso ya la cerró (la dio por interrumpida): lo aplicado se revierte para que nunca diga «no se aplicó nada» con datos aplicados.
                        return Resultado.Fallo<ImportacionDto>(ErroresCatalogo.DatosInvalidos([new DetalleError("id", "La importación se cerró antes de terminar y se revirtió: envíe el archivo otra vez.")]));
                    }

                    concluida = true;
                    return Resultado.Correcto(dto);
                }
                finally
                {
                    _ = EnCurso.TryRemove(id, out _);
                    if (!concluida)
                    {
                        // La operación se revierte y el registro de avance, que ya estaba confirmado, no puede quedar «procesando» para siempre.
                        await MarcarFallidaAparteAsync(sesion, id, CancellationToken.None);
                    }
                }
            },
            cancelacion);
    }

    private async Task<Dictionary<int, Resolucion>> ValidarAsync(Guid empresaId, List<Fila> filas, bool conColumnaDeImpuesto, string porOmision, List<ErrorDeFila> errores, CancellationToken ct)
    {
        var unidades = await Claves("cat_unidad_medida", empresaId, ct);
        var categorias = await Claves("cat_categoria", empresaId, ct);
        var marcas = await Claves("cat_marca", empresaId, ct);
        var listas = await ListasCitadasAsync(empresaId, filas, ct);
        var existentes = new Dictionary<string, Existente>(StringComparer.OrdinalIgnoreCase);
        foreach (var lote in filas.Select(f => f.Codigo).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Chunk(500))
        {
            foreach (var x in await sql.ListarAsync(
                $"SELECT c.codigo, c.id, c.version, c.tipo, c.costo_referencia, c.estado, {PrecioNeto.SumaDeTasas}, c.nombre, c.descripcion, c.categoria_id, c.marca_id, c.unidad_medida_id FROM cat_concepto c WHERE c.empresa_id = @e AND c.codigo IN ({Utiles.ListaDeParametros("@c", lote.Length)})",
                l => (Codigo: l.GetString(0), Actual: new Existente(
                    l.GetGuid(1), l.GetInt32(2), l.GetString(3), Lectura.DecimalONulo(l, 4), l.GetString(5), l.GetDecimal(6), l.GetString(7), ComandosSql.TextoONulo(l, 8),
                    ComandosSql.GuidONulo(l, 9), ComandosSql.GuidONulo(l, 10), l.GetGuid(11))), ct, [("@e", empresaId), .. Utiles.Parametros("@c", lote)]))
            {
                existentes[x.Codigo] = x.Actual;
            }
        }

        // Impuestos: los citados por el archivo y por el parámetro, tomados compartidos hasta confirmar (como las listas, IT-343), y los conjuntos vigentes de los existentes.
        var delParametro = porOmision.Length == 0 ? new ClavesDeImpuesto.Ninguna() : LeerClaves(porOmision, false);
        var impuestos = await ImpuestosCitadosAsync(empresaId, filas, delParametro, ct);
        var vigentes = await ImpuestosVigentesAsync(empresaId, existentes.Values, ct);
        (IReadOnlyList<Guid>? Ids, decimal Tasas, string? Error, string? Codigo) porOmisionResuelto = delParametro switch
        {
            ClavesDeImpuesto.Claves c => ResolverClaves(c.Valores, impuestos, "del impuesto por omisión (parámetro " + ParametroDeImpuestosPorOmision + ")"),
            ClavesDeImpuesto.Invalida i => (null, 0m, $"El impuesto por omisión (parámetro {ParametroDeImpuestosPorOmision}) no es válido. {i.Motivo}", ErroresCatalogo.CodigoDatosInvalidos),
            _ => ([], 0m, null, null),
        };

        // Precios abiertos que ya empiezan ahora o después: uno nuevo desde ahora se traslaparía (la misma regla con la que se define un precio).
        var programados = (await sql.ListarAsync(
            "SELECT concepto_id, lista_precio_id FROM cat_precio WHERE empresa_id = @e AND abierto = 1 AND vigente_desde >= @ahora",
            l => (Concepto: l.GetGuid(0), Lista: l.GetGuid(1)), ct, ("@e", empresaId), ("@ahora", Utiles.Truncar(reloj.Ahora))))
            .ToHashSet();
        var resultado = new Dictionary<int, Resolucion>();
        var codigosVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var barrasVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in filas)
        {
            void Error(string? columna, string codigo, string mensaje) => errores.Add(new ErrorDeFila(f.Numero, columna, codigo, mensaje));
            var antes = errores.Count;
            if (f.Codigo.Length == 0)
            {
                Error("codigo", ErroresCatalogo.CodigoDatosInvalidos, "El código es obligatorio.");
                continue;
            }

            // Las mismas reglas de forma que aplica el alta o la edición: la simulación no aprueba lo que después se rechaza.
            void Forma(string columna, string valor, int maximo)
            {
                var detalle = new List<DetalleError>();
                _ = Validacion.Texto(columna, valor, maximo, detalle);
                foreach (var d in detalle)
                {
                    Error(columna, ErroresCatalogo.CodigoDatosInvalidos, $"La columna «{columna}» no es válida. {d.Mensaje}");
                }
            }

            Forma("codigo", f.Codigo, 50);
            if (f.Nombre is not null)
            {
                Forma("nombre", f.Nombre, 200);
            }

            if (f.Descripcion is not null)
            {
                Forma("descripcion", f.Descripcion, 5000);
            }

            if (!codigosVistos.Add(f.Codigo))
            {
                Error("codigo", ErroresCatalogo.CodigoImportacionFilaRepetida, "El código ya viene en otra fila del archivo.");
                continue;
            }

            var existe = existentes.TryGetValue(f.Codigo, out var actualONulo);
            var actual = actualONulo!; // solo se lee cuando «existe»
            if (!existe)
            {
                if (f.Nombre is null)
                {
                    Error("nombre", ErroresCatalogo.CodigoDatosInvalidos, "El nombre es obligatorio en un concepto nuevo.");
                }

                if (f.Tipo is not ("producto" or "servicio"))
                {
                    Error("tipo", ErroresCatalogo.CodigoDatosInvalidos, "El tipo debe ser «producto» o «servicio».");
                }

                if (f.Unidad is null)
                {
                    Error("unidad", ErroresCatalogo.CodigoDatosInvalidos, "La unidad es obligatoria en un concepto nuevo.");
                }
            }
            else if (f.Tipo is not null && f.Tipo != actual.Tipo)
            {
                Error("tipo", ErroresCatalogo.CodigoDatosInvalidos, "El tipo de un concepto no cambia.");
            }

            Guid? unidadId = null;
            Guid? categoriaId = null;
            Guid? marcaId = null;
            if (f.Unidad is not null && !unidades.TryGetValue(f.Unidad, out var u))
            {
                Error("unidad", ErroresCatalogo.CodigoReferenciaNoValida, $"La unidad «{f.Unidad}» no existe o está inactiva.");
            }
            else if (f.Unidad is not null)
            {
                unidadId = unidades[f.Unidad];
            }

            if (f.Categoria is not null)
            {
                if (categorias.TryGetValue(f.Categoria, out var c))
                {
                    categoriaId = c;
                }
                else
                {
                    Error("categoria", ErroresCatalogo.CodigoReferenciaNoValida, $"La categoría «{f.Categoria}» no existe o está inactiva.");
                }
            }

            if (f.Marca is not null)
            {
                if (marcas.TryGetValue(f.Marca, out var m))
                {
                    marcaId = m;
                }
                else
                {
                    Error("marca", ErroresCatalogo.CodigoReferenciaNoValida, $"La marca «{f.Marca}» no existe o está inactiva.");
                }
            }

            decimal? costo = null;
            if (f.Costo is not null)
            {
                if (decimal.TryParse(f.Costo, EstiloDeImporte, CultureInfo.InvariantCulture, out var c) && c >= 0m && Math.Round(c, 4) == c && c <= CostoMaximo)
                {
                    costo = c;
                }
                else
                {
                    Error("costo_referencia", ErroresCatalogo.CodigoDatosInvalidos, "El costo no es un número válido (punto decimal, sin separador de miles, cuatro decimales como máximo, sin negativos).");
                }
            }

            if (f.CodigoBarras is not null)
            {
                Forma("codigo_barras", f.CodigoBarras, 50);
                if (string.Equals(f.CodigoBarras, f.Codigo, StringComparison.OrdinalIgnoreCase))
                {
                    Error("codigo_barras", ErroresCatalogo.CodigoCodigoRepetido, "El código de barras no puede ser igual al código del concepto.");
                }
                else if (!barrasVistos.Add(f.CodigoBarras))
                {
                    Error("codigo_barras", ErroresCatalogo.CodigoCodigoRepetido, "El código de barras ya viene en otra fila del archivo.");
                }
                else if ((await sql.ListarAsync(
                    "SELECT concepto_id FROM cat_codigo WHERE empresa_id = @e AND valor = @v", l => l.GetGuid(0), ct, ("@e", empresaId), ("@v", f.CodigoBarras))) is { Count: > 0 } dueños
                    && (!existe || dueños[0] != actual.Id))
                {
                    Error("codigo_barras", ErroresCatalogo.CodigoCodigoRepetido, "El código de barras ya es de otro concepto.");
                }
            }

            // Impuestos de la fila (DEC-296 punto 4): la celda reemplaza el conjunto; vacía, un concepto nuevo recibe los de omisión y uno existente no cambia.
            IReadOnlyList<Guid>? impuestosAEscribir = null;
            var recibeLosDeOmision = false;
            var nuevoSinImpuesto = false;
            var tasasDeLaFila = existe ? actual.Tasas : 0m;
            var vigente = existe && vigentes.TryGetValue(actual.Id, out var conjunto) ? conjunto : [];
            var celda = f.Impuesto is null ? null : LeerClaves(f.Impuesto, true);
            if (celda is ClavesDeImpuesto.Invalida invalida)
            {
                Error("impuesto", ErroresCatalogo.CodigoDatosInvalidos, $"La columna «impuesto» no es válida. {invalida.Motivo}");
            }
            else if (celda is ClavesDeImpuesto.Claves citadas)
            {
                var resuelto = ResolverClaves(citadas.Valores, impuestos, "del impuesto");
                if (resuelto.Error is not null)
                {
                    Error("impuesto", resuelto.Codigo!, resuelto.Error);
                }
                else
                {
                    tasasDeLaFila = resuelto.Tasas;
                    impuestosAEscribir = !existe || !vigente.SetEquals(resuelto.Ids!) ? resuelto.Ids : null;
                }
            }
            else if (celda is ClavesDeImpuesto.Ninguna)
            {
                tasasDeLaFila = 0m;
                if (existe)
                {
                    impuestosAEscribir = vigente.Count > 0 ? [] : null;
                }
                else
                {
                    nuevoSinImpuesto = true;
                }
            }
            else if (!existe)
            {
                if (porOmisionResuelto.Error is not null)
                {
                    Error("impuesto", porOmisionResuelto.Codigo!, porOmisionResuelto.Error);
                }
                else if (porOmisionResuelto.Ids is { Count: > 0 } deOmision)
                {
                    impuestosAEscribir = deOmision;
                    tasasDeLaFila = porOmisionResuelto.Tasas;
                    recibeLosDeOmision = true;
                }
                else if (conColumnaDeImpuesto)
                {
                    Error("impuesto", ErroresCatalogo.CodigoDatosInvalidos, "Indique los impuestos del concepto nuevo o escriba «-» si no lleva.");
                }
                else
                {
                    nuevoSinImpuesto = true;
                }
            }

            Guid? listaId = null;
            var conImpuesto = false;
            decimal? precio = null;
            if (f.Precio is not null || f.Lista is not null)
            {
                if (f.Precio is null || f.Lista is null)
                {
                    Error(f.Precio is null ? "precio" : "lista", ErroresCatalogo.CodigoDatosInvalidos, "El precio y la lista van juntos.");
                }
                else
                {
                    if (!listas.TryGetValue(f.Lista, out var lista) || !lista.Activa)
                    {
                        Error("lista", ErroresCatalogo.CodigoListaInactiva, $"La lista «{f.Lista}» no existe o está inactiva.");
                    }
                    else
                    {
                        listaId = lista.Id;
                        conImpuesto = lista.ConImpuesto;
                    }

                    if (!decimal.TryParse(f.Precio, EstiloDeImporte, CultureInfo.InvariantCulture, out var p) || CifrasTrasElPunto(f.Precio) > 2 || p > PrecioMaximo)
                    {
                        Error("precio", ErroresCatalogo.CodigoDatosInvalidos, "El precio no es un importe válido (punto decimal, sin separador de miles y no más de dos cifras después del punto, aunque sean ceros).");
                    }
                    else if (existe && actual.Estado == "inactivo")
                    {
                        Error("precio", ErroresCatalogo.CodigoPrecioConceptoNoValido, "El concepto está inactivo y no admite precio.");
                    }
                    else if (existe && listaId is { } abierta && programados.Contains((actual.Id, abierta)))
                    {
                        Error("precio", ErroresCatalogo.CodigoPrecioVigenciaTraslape, "El concepto ya tiene en esa lista un precio programado con el que este se traslaparía.");
                    }
                    else if (p < 0m)
                    {
                        Error("precio", ErroresCatalogo.CodigoPrecioNegativo, "Un precio no puede ser negativo.");
                    }
                    else if ((costo ?? (existe ? actual.Costo : null)) is { } costoVigente && PrecioNeto.De(p, conImpuesto, tasasDeLaFila) < costoVigente)
                    {
                        // Un precio bajo el costo exige autorización (DEC-116 punto 3) y una importación no la puede llevar.
                        Error("precio", CodigoPrecioBajoCosto, "El precio queda por debajo del costo: se captura aparte, con autorización.");
                    }
                    else
                    {
                        precio = p;
                    }
                }
            }

            if (errores.Count == antes)
            {
                resultado[f.Numero] = new Resolucion(
                    existe ? actual.Id : null, existe ? actual.Version : null, unidadId, categoriaId, marcaId, listaId, costo, precio, impuestosAEscribir, recibeLosDeOmision, nuevoSinImpuesto, actual);
            }
        }

        return resultado;
    }

    /// <summary>
    /// Las listas que cita el archivo, tomadas compartidas hasta confirmar, como en el alta de un precio: una que esté cambiando de forma se espera y las
    /// filas se juzgan con la que quede (IT-343). Cada una se toma por su llave primaria, para no retener las que el archivo no cita ni huecos del índice.
    /// </summary>
    private async Task<Dictionary<string, (Guid Id, bool Activa, bool ConImpuesto)>> ListasCitadasAsync(Guid empresaId, List<Fila> filas, CancellationToken ct)
    {
        var citadas = filas.Select(f => f.Lista).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var resultado = new Dictionary<string, (Guid Id, bool Activa, bool ConImpuesto)>(StringComparer.Ordinal);
        if (citadas.Count == 0)
        {
            return resultado;
        }

        var todas = await sql.ListarAsync(
            "SELECT clave, id FROM cat_lista_precio WHERE empresa_id = @e ORDER BY id", l => (Clave: l.GetString(0), Id: l.GetGuid(1)), ct, ("@e", empresaId));
        foreach (var (clave, id) in todas.Where(x => citadas.Contains(x.Clave)))
        {
            var forma = await sql.ListarAsync(
                "SELECT activa, incluye_impuesto FROM cat_lista_precio WHERE id = @i AND empresa_id = @e FOR SHARE",
                l => (Activa: l.GetBoolean(0), ConImpuesto: l.GetBoolean(1)), ct, ("@i", id), ("@e", empresaId));
            resultado[clave] = (id, forma[0].Activa, forma[0].ConImpuesto);
        }

        return resultado;
    }

    /// <summary>
    /// Los impuestos que citan el archivo y el parámetro, tomados compartidos hasta confirmar: uno que esté cambiando de tasa o de estado se espera y la fila se juzga con
    /// lo que quede. Cada uno por su llave primaria; las claves se comparan exactas y solo dentro de la empresa.
    /// </summary>
    private async Task<Dictionary<string, ImpuestoCitado>> ImpuestosCitadosAsync(Guid empresaId, List<Fila> filas, ClavesDeImpuesto delParametro, CancellationToken ct)
    {
        var citadas = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in filas.Where(f => f.Impuesto is not null))
        {
            if (LeerClaves(f.Impuesto!, true) is ClavesDeImpuesto.Claves c)
            {
                citadas.UnionWith(c.Valores);
            }
        }

        if (delParametro is ClavesDeImpuesto.Claves p)
        {
            citadas.UnionWith(p.Valores);
        }

        var resultado = new Dictionary<string, ImpuestoCitado>(StringComparer.Ordinal);
        if (citadas.Count == 0)
        {
            return resultado;
        }

        var todos = await sql.ListarAsync(
            "SELECT clave, id FROM cat_impuesto WHERE empresa_id = @e ORDER BY id", l => (Clave: l.GetString(0), Id: l.GetGuid(1)), ct, ("@e", empresaId));
        foreach (var (clave, id) in todos.Where(x => citadas.Contains(x.Clave)))
        {
            var forma = await sql.ListarAsync(
                "SELECT activo, tasa FROM cat_impuesto WHERE id = @i AND empresa_id = @e FOR SHARE", l => (Activo: l.GetBoolean(0), Tasa: l.GetDecimal(1)), ct, ("@i", id), ("@e", empresaId));
            resultado[clave] = new ImpuestoCitado(id, forma[0].Activo, forma[0].Tasa);
        }

        return resultado;
    }

    /// <summary>El conjunto de impuestos que cada concepto existente tiene hoy, por lotes (nunca por fila).</summary>
    private async Task<Dictionary<Guid, HashSet<Guid>>> ImpuestosVigentesAsync(Guid empresaId, IEnumerable<Existente> existentes, CancellationToken ct)
    {
        var resultado = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var lote in existentes.Select(x => x.Id).Chunk(500))
        {
            foreach (var (concepto, impuesto) in await sql.ListarAsync(
                $"SELECT concepto_id, impuesto_id FROM cat_concepto_impuesto WHERE empresa_id = @e AND concepto_id IN ({Utiles.ListaDeParametros("@c", lote.Length)})",
                l => (Concepto: l.GetGuid(0), Impuesto: l.GetGuid(1)), ct, [("@e", empresaId), .. Utiles.Parametros("@c", lote)]))
            {
                if (!resultado.TryGetValue(concepto, out var conjunto))
                {
                    resultado[concepto] = conjunto = [];
                }

                _ = conjunto.Add(impuesto);
            }
        }

        return resultado;
    }

    /// <summary>Las claves citadas contra los impuestos activos de la empresa: sus identificadores y la suma de sus tasas, o el primer error (siempre <c>referencia_no_valida</c>).</summary>
    private static (IReadOnlyList<Guid>? Ids, decimal Tasas, string? Error, string? Codigo) ResolverClaves(
        IReadOnlyList<string> claves, Dictionary<string, ImpuestoCitado> impuestos, string origen)
    {
        var ids = new List<Guid>(claves.Count);
        var tasas = 0m;
        foreach (var clave in claves)
        {
            if (!impuestos.TryGetValue(clave, out var impuesto) || !impuesto.Activo)
            {
                return (null, 0m, $"La clave «{clave}» {origen} no existe o está inactiva.", ErroresCatalogo.CodigoReferenciaNoValida);
            }

            ids.Add(impuesto.Id);
            tasas += impuesto.Tasa;
        }

        return (ids, tasas, null, null);
    }

    private async Task<Dictionary<string, Guid>> Claves(string tabla, Guid empresaId, CancellationToken ct) =>
        (await sql.ListarAsync($"SELECT clave, id FROM {tabla} WHERE empresa_id = @e AND activo = 1", l => (Clave: l.GetString(0), Id: l.GetGuid(1)), ct, ("@e", empresaId)))
            .ToDictionary(x => x.Clave, x => x.Id, StringComparer.Ordinal);

    private async Task<ErrorRegla?> AplicarAsync(SesionActual sesion, List<Fila> filas, Dictionary<int, Resolucion> resoluciones, CancellationToken ct, Func<int, Task>? avance = null)
    {
        var hechas = 0;
        var paso = Math.Max(filas.Count / 100, 1);
        foreach (var f in filas)
        {
            if (avance is not null && hechas > 0 && hechas % paso == 0)
            {
                await avance(Math.Min(hechas * 100 / filas.Count, 99));
            }

            hechas++;
            var r = resoluciones[f.Numero];
            Guid conceptoId;
            if (r.ConceptoId is null)
            {
                var creado = await conceptos.CrearAsync(
                    sesion,
                    new PeticionDeConcepto(
                        f.Tipo, f.Codigo, f.Nombre, f.Descripcion, r.CategoriaId, r.MarcaId, r.UnidadId, null, r.Costo,
                        f.CodigoBarras is null ? null : [new CodigoNuevo(f.CodigoBarras, "barras")], null, r.Impuestos, null, null, null),
                    ct);
                if (!creado.EsCorrecto)
                {
                    return creado.Error;
                }

                conceptoId = creado.Valor.Id;
            }
            else
            {
                conceptoId = r.ConceptoId.Value;
                var codigos = f.CodigoBarras is null ? null : await CodigosConElDeBarrasAsync(sesion.EmpresaId, conceptoId, f.CodigoBarras, ct);

                // Una fila que no cambia nada no escribe nada: ni versión, ni bitácora, ni evento (reimportar es inocuo; DEC-296 punto 4, regla 10).
                if (codigos is not null || r.Impuestos is not null || CambiaElConcepto(f, r))
                {
                    var cambio = await conceptos.EditarAsync(
                        sesion, conceptoId,
                        new PeticionDeConcepto(
                            null, null, f.Nombre, f.Descripcion, r.CategoriaId, r.MarcaId, r.UnidadId, null, r.Costo,
                            codigos, null, r.Impuestos, null, null, r.Version),
                        ct);
                    if (!cambio.EsCorrecto)
                    {
                        return cambio.Error;
                    }
                }
            }

            if (r is { Precio: { } importe, ListaId: { } listaId })
            {
                var definido = await precios.DefinirAsync(sesion, new PeticionDePrecio(conceptoId, listaId, importe, null, "Importación", null), ct);
                if (!definido.EsCorrecto && definido.Error!.Codigo != ErroresCatalogo.CodigoPrecioSinCambio)
                {
                    return definido.Error;
                }
            }
        }

        return null;
    }

    /// <summary>Si alguno de los datos de la fila es distinto de lo que el concepto existente tiene hoy (los vacíos no cambian nada).</summary>
    private static bool CambiaElConcepto(Fila f, Resolucion r) =>
        r.Actual is not { } a
        || (f.Nombre is not null && f.Nombre != a.Nombre)
        || (f.Descripcion is not null && f.Descripcion != a.Descripcion)
        || (r.CategoriaId is not null && r.CategoriaId != a.CategoriaId)
        || (r.MarcaId is not null && r.MarcaId != a.MarcaId)
        || (r.UnidadId is not null && r.UnidadId != a.UnidadId)
        || (r.Costo is not null && r.Costo != a.Costo);

    /// <summary>
    /// La edición reemplaza el conjunto de códigos: la fila importada agrega el suyo a los que el concepto ya tiene (FR-CAT-003). Nulo si ya lo tiene,
    /// y entonces no se tocan.
    /// </summary>
    private async Task<IReadOnlyList<CodigoNuevo>?> CodigosConElDeBarrasAsync(Guid empresaId, Guid conceptoId, string barras, CancellationToken ct)
    {
        var actuales = await sql.ListarAsync(
            "SELECT valor, tipo, valor = @v FROM cat_codigo WHERE empresa_id = @e AND concepto_id = @c ORDER BY valor",
            l => (Codigo: new CodigoNuevo(l.GetString(0), l.GetString(1)), EsElMismo: l.GetBoolean(2)), ct, ("@e", empresaId), ("@c", conceptoId), ("@v", barras));
        return actuales.Any(a => a.EsElMismo) ? null : [.. actuales.Select(a => a.Codigo), new CodigoNuevo(barras, "barras")];
    }

    private async Task<ImportacionDto> EncolarAsync(SesionActual sesion, Guid id, string nombre, byte[] contenido, string huella, int filas, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        _ = await sql.EjecutarAsync(
            "INSERT INTO cat_importacion (id, empresa_id, sucursal_id, nombre_archivo, estado, simular, total_filas, filas_correctas, filas_con_error, errores, contenido, huella, "
            + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @n, 'procesando', 0, @t, @t, 0, '[]', @c, @h, " + Utiles.ValoresDeCreacion + ")",
            ct, Utiles.Origen(sesion, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@n", nombre), ("@t", filas), ("@c", contenido), ("@h", huella)));
        var nombres = await usuarios.ObtenerAsync([sesion.UsuarioId], ct);
        return new ImportacionDto(
            id, "procesando", nombre, false, filas, filas, 0, 0, 0, 0, [], nombres.TryGetValue(sesion.UsuarioId, out var u) ? new PersonaDto(u.Id, u.Nombre) : new PersonaDto(sesion.UsuarioId, string.Empty),
            Utiles.Truncar(ahora), null, 0, 0, 0, 0);
    }

    public const int IntentosMaximos = 3;

    /// <summary>Minutos tras los que una importación inmediata «procesando» se da por interrumpida (<c>Plataforma:Catalogo:MinutosMaximosInmediata</c>, 30).</summary>
    private int MinutosMaximosInmediata => int.TryParse(configuracion["Plataforma:Catalogo:MinutosMaximosInmediata"], out var m) && m > 0 ? m : 30;

    /// <summary>
    /// Una importación inmediata (sin archivo guardado) que sigue «procesando» y es anterior al arranque de este proceso, o lleva más del tope, quedó a medias por una
    /// caída: su transacción no se confirmó, así que no se aplicó nada. Pasa a «fallida» con ese mensaje, para que nadie la espere para siempre.
    /// </summary>
    public async Task<int> CerrarInterrumpidasAsync(DateTimeOffset arranque, CancellationToken cancelacion)
    {
        var limite = Utiles.Truncar(reloj.Ahora).AddMinutes(-MinutosMaximosInmediata);
        var cerradas = 0;
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                var candidatas = await sql.ListarAsync(
                    "SELECT id FROM cat_importacion WHERE estado = 'procesando' AND contenido IS NULL AND (creado_en < @arranque OR creado_en < @limite)",
                    l => l.GetGuid(0), ct, ("@arranque", Utiles.Truncar(arranque)), ("@limite", limite));
                foreach (var candidata in candidatas.Where(c => !EnCurso.ContainsKey(c)))
                {
                    // Una que este proceso sigue aplicando está viva: no se da por interrumpida, por mucho que tarde.
                    cerradas += await sql.EjecutarAsync(
                        "UPDATE cat_importacion SET estado = 'fallida', detalle = @d WHERE id = @i AND estado = 'procesando' AND contenido IS NULL",
                        ct, ("@d", "Se interrumpió antes de terminar (el servidor se detuvo o tardó demasiado): no se aplicó nada. Envíe el archivo otra vez."), ("@i", candidata));
                }

                return Resultado.Correcto();
            },
            cancelacion);
        return cerradas;
    }

    /// <summary>Filas hasta las que se aplica de inmediato (5 000, DEC-116 punto 10); <c>Plataforma:Catalogo:FilasInmediatas</c> la cambia (las pruebas la bajan).</summary>
    private int FilasInmediatas => int.TryParse(configuracion["Plataforma:Catalogo:FilasInmediatas"], out var filas) ? filas : FilasMaximas;

    private sealed record Pendiente(Guid Id, Guid EmpresaId, Guid? SucursalId, Guid? UsuarioId, Guid? DispositivoId, int Intentos, string Nombre, string? Huella);

    /// <summary>
    /// Toma la importación más antigua en cola (o que quedó «procesando» porque el servidor se detuvo) y la aplica en una sola transacción: todo o nada.
    /// Repetirla no duplica nada (la fila se identifica por el código y un precio igual no se vuelve a escribir). Tras <see cref="IntentosMaximos"/>
    /// fallos queda «fallida». Devuelve falso si no había ninguna.
    /// </summary>
    public async Task<bool> ProcesarSiguienteAsync(CancellationToken cancelacion)
    {
        var pendiente = await sql.PrimeroAsync(
            "SELECT id, empresa_id, sucursal_id, creado_por, dispositivo_id, intentos, nombre_archivo, huella FROM cat_importacion WHERE estado IN ('procesando') AND contenido IS NOT NULL ORDER BY creado_en, id LIMIT 1",
            l => new Pendiente(l.GetGuid(0), l.GetGuid(1), Lectura.GuidONulo(l, 2), Lectura.GuidONulo(l, 3), Lectura.GuidONulo(l, 4), l.GetInt32(5), l.GetString(6), ComandosSql.TextoONulo(l, 7)), cancelacion);
        if (pendiente is null)
        {
            return false;
        }

        actor.EnSegundoPlano = true;
        var auditoria = operacion.Auditoria;
        auditoria.UsuarioId = pendiente.UsuarioId;
        auditoria.DispositivoId = pendiente.DispositivoId;
        auditoria.EmpresaId = pendiente.EmpresaId;
        auditoria.SucursalId = pendiente.SucursalId;
        var sesion = new SesionActual(Guid.Empty, pendiente.UsuarioId ?? Guid.Empty, Guid.Empty, pendiente.EmpresaId, pendiente.SucursalId ?? Guid.Empty, pendiente.DispositivoId ?? Guid.Empty, false);
        _ = await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.EjecutarAsync("UPDATE cat_importacion SET estado = 'procesando', intentos = intentos + 1 WHERE id = @i", ct, ("@i", pendiente.Id))),
            cancelacion);

        List<ErrorDeFila>? conErrores = null;
        try
        {
            var resultado = await operacion.EjecutarAsync(
                async ct =>
                {
                    var contenido = (byte[]?)await sql.EscalarAsync("SELECT contenido FROM cat_importacion WHERE id = @i ", ct, ("@i", pendiente.Id));
                    var preparado = Preparar(pendiente.Nombre, contenido);
                    if (!preparado.EsCorrecto)
                    {
                        return Resultado.Fallo(preparado.Error!);
                    }

                    var filas = preparado.Valor.Filas;
                    var errores = new List<ErrorDeFila>();
                    // El parámetro de impuestos por omisión debe ser el que se simuló: la huella lo cubre (DEC-296 punto 4, regla 7).
                    var porOmision = await ImpuestosPorOmisionAsync(pendiente.SucursalId ?? Guid.Empty, ct);
                    if (pendiente.Huella is not null && !string.Equals(pendiente.Huella, HuellaDe(contenido!, porOmision), StringComparison.Ordinal))
                    {
                        return Resultado.Fallo(ErroresCatalogo.ImportacionSimulacionObsoleta());
                    }

                    var resoluciones = await ValidarAsync(pendiente.EmpresaId, filas, preparado.Valor.ConColumnaDeImpuesto, porOmision, errores, ct);
                    if (errores.Count > 0)
                    {
                        conErrores = errores;
                        return Resultado.Fallo(ErroresCatalogo.ImportacionConErrores(pendiente.Id, []));
                    }

                    var fallo = await AplicarAsync(sesion, filas, resoluciones, ct, a => PublicarAvanceAsync(pendiente.Id, a, cancelacion));
                    if (fallo is not null)
                    {
                        return Resultado.Fallo(fallo);
                    }

                    var creados = resoluciones.Count(r => r.Value.ConceptoId is null);
                    var contadores = Contadores.De(resoluciones);
                    _ = await sql.EjecutarAsync(
                        "UPDATE cat_importacion SET estado = 'aplicada', avance = 100, conceptos_creados = @c, conceptos_actualizados = @a, precios_creados = @p, aplicada_en = @ahora, contenido = NULL, detalle = NULL, "
                        + "impuestos_asignados = @ia, impuestos_por_omision = @io, conceptos_nuevos_sin_impuesto = @ns WHERE id = @i",
                        ct, ("@c", creados), ("@a", resoluciones.Count - creados), ("@p", resoluciones.Count(r => r.Value.Precio is not null)), ("@ahora", Utiles.Truncar(reloj.Ahora)), ("@i", pendiente.Id),
                        ("@ia", contadores.Asignados), ("@io", contadores.PorOmision), ("@ns", contadores.NuevosSinImpuesto));
                    return Resultado.Correcto();
                },
                cancelacion);
            if (resultado.EsCorrecto)
            {
                return true;
            }

            await MarcarAsync(pendiente.Id, "fallida", resultado.Error!.Codigo + ": " + resultado.Error.Mensaje, conErrores, cancelacion);
        }
#pragma warning disable CA1031 // Un fallo inesperado se reintenta (la transacción se revirtió) y, agotados los intentos, queda registrado.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            await MarcarAsync(pendiente.Id, pendiente.Intentos + 1 >= IntentosMaximos ? "fallida" : "procesando", ex.GetType().Name, null, cancelacion);
        }

        return true;
    }

    /// <summary>Confirma, en una operación aparte, el registro de una importación que se aplica en la misma petición. Falso si el identificador ya existe.</summary>
    private async Task<bool> PublicarInicioAsync(SesionActual sesion, Guid id, string nombre, int filas, CancellationToken cancelacion)
    {
        await using var propia = fabrica.Nueva();
        propia.Auditoria.UsuarioId = sesion.UsuarioId;
        propia.Auditoria.DispositivoId = sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId;
        propia.Auditoria.EmpresaId = sesion.EmpresaId;
        propia.Auditoria.SucursalId = sesion.SucursalId;
        var propiaSql = new ComandosSql(propia);
        var ahora = reloj.Ahora;
        var nueva = true;
        _ = await propia.EjecutarAsync(
            async ct =>
            {
                try
                {
                    _ = await propiaSql.EjecutarAsync(
                        "INSERT INTO cat_importacion (id, empresa_id, sucursal_id, nombre_archivo, estado, simular, total_filas, filas_correctas, filas_con_error, errores, avance, "
                        + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @n, 'procesando', 0, @t, @t, 0, '[]', 0, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(sesion, ahora).Con(("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@n", nombre), ("@t", filas)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    nueva = false;
                }

                return Resultado.Correcto();
            },
            cancelacion);
        return nueva;
    }

    private async Task MarcarFallidaAparteAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        await using var propia = fabrica.Nueva();
        propia.Auditoria.UsuarioId = sesion.UsuarioId;
        propia.Auditoria.EmpresaId = sesion.EmpresaId;
        propia.Auditoria.SucursalId = sesion.SucursalId;
        var propiaSql = new ComandosSql(propia);
        _ = await propia.EjecutarAsync(
            async ct =>
            {
                _ = await propiaSql.EjecutarAsync(
                    "UPDATE cat_importacion SET estado = 'fallida', detalle = 'No se aplicó: la operación se revirtió.' WHERE id = @i AND empresa_id = @e AND estado = 'procesando'",
                    ct, ("@i", id), ("@e", sesion.EmpresaId));
                return Resultado.Correcto();
            },
            cancelacion);
    }

    /// <summary>Importaciones inmediatas que este proceso está aplicando ahora: <see cref="CerrarInterrumpidasAsync"/> no las da por interrumpidas aunque lleven mucho.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> EnCurso = new();

    private async Task<ImportacionDto?> ConcluirInmediataAsync(
        SesionActual sesion, Guid id, string nombre, int total, int correctas, int creados, int actualizados, int conPrecio, Contadores contadores, DateTimeOffset ahora, CancellationToken ct)
    {
        // Solo desde «procesando»: si otro la cerró como fallida, no se pisa.
        var cambiadas = await sql.EjecutarAsync(
            "UPDATE cat_importacion SET estado = 'aplicada', avance = 100, filas_correctas = @c, filas_con_error = @fe, conceptos_creados = @cr, conceptos_actualizados = @ac, precios_creados = @pc, aplicada_en = @ap, "
            + "impuestos_asignados = @ia, impuestos_por_omision = @io, conceptos_nuevos_sin_impuesto = @ns WHERE id = @id AND empresa_id = @e AND estado = 'procesando'",
            ct, ("@c", correctas), ("@fe", total - correctas), ("@cr", creados), ("@ac", actualizados), ("@pc", conPrecio), ("@ap", Utiles.Truncar(ahora)), ("@id", id), ("@e", sesion.EmpresaId),
            ("@ia", contadores.Asignados), ("@io", contadores.PorOmision), ("@ns", contadores.NuevosSinImpuesto));
        if (cambiadas == 0)
        {
            return null;
        }

        var nombres = await usuarios.ObtenerAsync([sesion.UsuarioId], ct);
        return new ImportacionDto(
            id, "aplicada", nombre, false, total, correctas, total - correctas, creados, actualizados, conPrecio, [],
            nombres.TryGetValue(sesion.UsuarioId, out var u) ? new PersonaDto(u.Id, u.Nombre) : new PersonaDto(sesion.UsuarioId, string.Empty), Utiles.Truncar(ahora), Utiles.Truncar(ahora), 100,
            contadores.Asignados, contadores.PorOmision, contadores.NuevosSinImpuesto);
    }

    /// <summary>El avance se escribe en una operación aparte para que se vea mientras la importación corre (la suya sigue sin confirmar).</summary>
    private async Task PublicarAvanceAsync(Guid id, int avance, CancellationToken cancelacion)
    {
        await using var propia = fabrica.Nueva();
        var propiaSql = new ComandosSql(propia);
        _ = await propia.EjecutarAsync(
            async ct =>
            {
                _ = await propiaSql.EjecutarAsync("UPDATE cat_importacion SET avance = @a WHERE id = @i AND avance < @a", ct, ("@a", avance), ("@i", id));
                return Resultado.Correcto();
            },
            cancelacion);
    }

    private async Task MarcarAsync(Guid id, string estado, string detalle, List<ErrorDeFila>? errores, CancellationToken cancelacion) =>
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE cat_importacion SET estado = @s, detalle = @d, filas_con_error = @fe, errores = @e WHERE id = @i",
                    ct, ("@s", estado), ("@d", detalle.Length > 500 ? detalle[..500] : detalle), ("@fe", errores?.Select(x => x.Fila).Distinct().Count() ?? 0),
                    ("@e", JsonSerializer.Serialize((errores ?? []).Take(ErroresGuardados), RespuestasApi.OpcionesJson)), ("@i", id));
                return Resultado.Correcto();
            },
            cancelacion);

    private async Task<ImportacionDto> GuardarAsync(
        SesionActual sesion, Guid id, string nombre, string estado, bool simular, int total, int correctas, List<ErrorDeFila> errores, int creados, int actualizados, int conPrecio,
        Contadores contadores, DateTimeOffset? aplicadaEn, ComandosSql destino, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        _ = await destino.EjecutarAsync(
            $"INSERT INTO cat_importacion (id, empresa_id, nombre_archivo, estado, simular, total_filas, filas_correctas, filas_con_error, conceptos_creados, conceptos_actualizados, precios_creados, errores, aplicada_en, impuestos_asignados, impuestos_por_omision, conceptos_nuevos_sin_impuesto, {Utiles.ColumnasDeCreacion}) "
            + $"VALUES (@id, @e, @n, @est, @sim, @t, @c, @fe, @cr, @ac, @pc, @err, @ap, @ia, @io, @ns, {Utiles.ValoresDeCreacion})",
            ct,
            Utiles.Origen(sesion, ahora).Con(
                ("@id", id), ("@e", sesion.EmpresaId), ("@n", nombre), ("@est", estado), ("@sim", simular), ("@t", total), ("@c", correctas), ("@fe", total - correctas), ("@cr", creados),
                ("@ac", actualizados), ("@pc", conPrecio), ("@err", JsonSerializer.Serialize(errores.Take(ErroresGuardados), RespuestasApi.OpcionesJson)), ("@ap", aplicadaEn),
                ("@ia", contadores.Asignados), ("@io", contadores.PorOmision), ("@ns", contadores.NuevosSinImpuesto)));
        var nombres = await usuarios.ObtenerAsync([sesion.UsuarioId], ct);
        return new ImportacionDto(
            id, estado, nombre, simular, total, correctas, total - correctas, creados, actualizados, conPrecio, [.. errores.Take(ErroresEnLaRespuesta)],
            nombres.TryGetValue(sesion.UsuarioId, out var u) ? new PersonaDto(u.Id, u.Nombre) : new PersonaDto(sesion.UsuarioId, string.Empty), Utiles.Truncar(ahora),
            aplicadaEn is { } a ? Utiles.Truncar(a) : null, 100, contadores.Asignados, contadores.PorOmision, contadores.NuevosSinImpuesto);
    }
}

/// <summary>Consulta de importaciones: la lista sin errores y una con sus errores paginados.</summary>
public sealed class ConsultarImportaciones(ComandosSql sql, IUsuarios usuarios)
{
    private const string Seleccion =
        "SELECT id, estado, nombre_archivo, simular, total_filas, filas_correctas, filas_con_error, conceptos_creados, conceptos_actualizados, precios_creados, errores, creado_por, creado_en, aplicada_en, avance, impuestos_asignados, impuestos_por_omision, conceptos_nuevos_sin_impuesto FROM cat_importacion WHERE empresa_id = @e";

    private sealed record Cruda(ImportacionDto Dto, string Errores, Guid? CreadoPor);

    private static Cruda Mapa(System.Data.Common.DbDataReader l) => new(
        new ImportacionDto(
            l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetBoolean(3), l.GetInt32(4), l.GetInt32(5), l.GetInt32(6), l.GetInt32(7), l.GetInt32(8), l.GetInt32(9), null,
            new PersonaDto(Guid.Empty, string.Empty), ComandosSql.Fecha(l, 12), ComandosSql.FechaONula(l, 13), l.GetString(1) == "procesando" ? l.GetInt32(14) : 100, l.GetInt32(15), l.GetInt32(16), l.GetInt32(17)),
        l.GetString(10), Lectura.GuidONulo(l, 11));

    private async Task<IReadOnlyList<ImportacionDto>> ConAutorAsync(IReadOnlyList<Cruda> crudas, CancellationToken ct)
    {
        var nombres = await usuarios.ObtenerAsync(crudas.Where(c => c.CreadoPor is not null).Select(c => c.CreadoPor!.Value), ct);
        return [.. crudas.Select(c => c.Dto with { CreadoPor = c.CreadoPor is { } u && nombres.TryGetValue(u, out var n) ? new PersonaDto(n.Id, n.Nombre) : new PersonaDto(Guid.Empty, "Sistema") })];
    }

    public async Task<PaginaDeDatos<ImportacionDto>> ListarAsync(SesionActual sesion, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM cat_importacion WHERE empresa_id = @e", cancelacion, ("@e", sesion.EmpresaId));
        var crudas = await sql.ListarAsync(Seleccion + " ORDER BY creado_en DESC, id DESC LIMIT @t OFFSET @s", Mapa, cancelacion, ("@e", sesion.EmpresaId), ("@t", pagina.Tamano), ("@s", pagina.Saltar));
        return new PaginaDeDatos<ImportacionDto>(await ConAutorAsync(crudas, cancelacion), pagina.Pagina, pagina.Tamano, total);
    }

    /// <summary>La importación con una página de sus errores en <c>errores</c> (<c>?pagina&amp;tamano</c>); <c>totalErrores</c> dice cuántos hay.</summary>
    public async Task<Resultado<ImportacionDto>> ObtenerAsync(SesionActual sesion, Guid id, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var cruda = await sql.PrimeroAsync(Seleccion + " AND id = @i", Mapa, cancelacion, ("@e", sesion.EmpresaId), ("@i", id));
        if (cruda is null)
        {
            return Resultado.Fallo<ImportacionDto>(ErroresCatalogo.NoExiste("Importación"));
        }

        var errores = JsonSerializer.Deserialize<List<ErrorDeFila>>(cruda.Errores, RespuestasApi.OpcionesJson) ?? [];
        return Resultado.Correcto((await ConAutorAsync([cruda], cancelacion))[0] with { Errores = [.. errores.Skip(pagina.Saltar).Take(pagina.Tamano)], TotalErrores = errores.Count });
    }
}
