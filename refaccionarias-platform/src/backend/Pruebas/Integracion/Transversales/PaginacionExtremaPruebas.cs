using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-1099 (PS-46, NFR-SEG-08; catalogo-api §1): recorre todos los <c>GET</c> sin parámetros de ruta de la sucursal y del central y comprueba la paginación con
/// tamaños extremos: máximo 200, 400 con valores no válidos y página fuera de rango vacía con el mismo total. Las rutas salen del enrutador y se cruzan con
/// una tabla literal: una ruta sin clasificar (o que ya no existe) hace fallar la prueba con su nombre. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class PaginacionExtremaPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private const int Filas = 201;
    private const string CodigoMalFormada = "core.peticion_mal_formada";
    private const string CodigoDeSincronizacion = "syn.peticion_mal_formada"; // catalogo-api §1: SYN responde con su propio código.
    private const string Inexistente = "01a22c53-8200-7000-8000-000000000001";
    private const string Descarga = "descarga de plantilla (la ficha excluye exportaciones y descargas)";
    private const string DelEnlace = "canal del enlace con credencial propia y cursor; no usa pagina ni tamano";
    private const string Rango = "desde=2026-11-01&hasta=2026-11-30";

    private static readonly string[] Invalidos = ["tamano=0", "tamano=-1", "tamano=abc", "pagina=0"];

    // IT-1170: el desplazamiento de la primera desborda int y el de la segunda da la vuelta a cero (volvería la primera página).
    private static readonly string[] Extremas = ["pagina=2147483647&tamano=200", "pagina=33554433&tamano=128"];

    private enum Clase
    {
        Paginada,
        PaginadaConParametro,
        Corta,
        CortaConParametro,
        Excluida,
    }

    /// <summary>Dónde van el tamaño y las filas en la respuesta: en la raíz o anidados.</summary>
    private enum Forma
    {
        Raiz,
        ClientesSinCompra,
        DiferenciasDelBorrador,
    }

    /// <summary>
    /// <paramref name="Consulta"/>: parámetros mínimos (con marcas <c>{…}</c>). <paramref name="Estado"/>: respuesta de una lista corta con ellos.
    /// </summary>
    private sealed record Ruta(Clase Clase, string Consulta = "", int Estado = 200, Forma Forma = Forma.Raiz, string? Motivo = null, string Codigo = CodigoMalFormada);

    private static Ruta P() => new(Clase.Paginada);

    private static Ruta PP(string consulta, Forma forma = Forma.Raiz) => new(Clase.PaginadaConParametro, consulta, Forma: forma);

    private static Ruta C(int estado = 200) => new(Clase.Corta, Estado: estado);

    private static Ruta CP(string consulta, int estado = 200) => new(Clase.CortaConParametro, consulta, estado);

    private static Ruta X(string motivo) => new(Clase.Excluida, Motivo: motivo);

    private static readonly Dictionary<string, Ruta> DeSucursal = new(StringComparer.Ordinal)
    {
        ["/core/salud"] = C(),
        ["/core/sesiones/permisos"] = C(),
        ["/core/sesiones/contexto"] = C(),
        ["/core/organizacion"] = C(),
        ["/core/empresas"] = P(),
        ["/core/sucursales"] = P(),
        ["/core/usuarios"] = P(),
        ["/core/roles"] = P(),
        ["/core/permisos"] = C(),
        ["/core/autorizaciones"] = P(),
        ["/core/bitacora"] = PP("desde=2026-11-01T00:00:00Z&hasta=2026-12-01T00:00:00Z"),
        ["/core/parametros"] = P(),
        ["/core/tipos-de-motivo"] = C(),
        ["/core/series"] = P(),
        ["/core/modulos"] = C(),
        ["/core/archivos"] = CP("entidad=cat_concepto&entidadId={concepto}"),
        ["/core/respaldos/estado"] = C(),
        ["/core/avisos"] = P(),
        ["/core/avisos/resumen"] = C(),
        ["/core/instalacion"] = C(),
        ["/core/licencia"] = C(),
        ["/syn/dispositivos"] = new(Clase.Paginada, Codigo: CodigoDeSincronizacion),
        ["/syn/equipo"] = C(),
        ["/syn/estado"] = C(),
        ["/syn/saltos-de-folios"] = C(),
        ["/syn/versiones/en-espera"] = C(),
        ["/cat/conceptos"] = P(),
        ["/cat/margenes-minimos"] = P(),
        ["/cat/categorias"] = P(),
        ["/cat/marcas"] = P(),
        ["/cat/unidades"] = P(),
        ["/cat/impuestos"] = P(),
        ["/cat/listas-precio"] = P(),
        ["/cat/precios"] = PP("conceptoId={concepto}"),
        ["/cat/politicas-precio-sucursal"] = P(),
        ["/cat/precios-sucursal"] = PP("conceptoId={concepto}"),
        ["/cat/precios-sucursal/fuera-de-politica"] = P(),
        ["/cat/importaciones/plantilla"] = X(Descarga),
        ["/cat/importaciones"] = P(),
        ["/ter/terceros"] = P(),
        ["/ter/clasificaciones"] = P(),
        ["/ter/unidades"] = P(),
        ["/ter/tipos-unidad"] = P(),
        ["/ter/importaciones/plantilla"] = X(Descarga),
        ["/ter/importaciones"] = P(),
        ["/inv/almacenes"] = P(),
        ["/inv/ubicaciones"] = P(),
        ["/inv/saldos"] = P(),
        ["/inv/movimientos"] = PP("conceptoId={concepto}&almacenId={almacen}"),
        ["/inv/reservas"] = P(),
        ["/inv/negativos"] = P(),
        ["/inv/valuacion"] = PP("fecha=2026-11-30"),
        ["/inv/aperturas/plantilla"] = X(Descarga),
        ["/inv/conteos"] = P(),
        ["/inv/ajustes"] = P(),
        ["/inv/traspasos"] = P(),
        ["/inv/productos-almacen"] = P(),
        ["/inv/resurtido"] = P(),
        ["/inv/sin-movimiento"] = PP("dias=1"),
        ["/inv/verificaciones/ultima"] = C(),
        ["/inv/existencia-red"] = PP("q=abc"),
        ["/inv/solicitudes-red"] = P(),
        ["/inv/traspasos-entrantes"] = P(),
        ["/inv/sucursales-red"] = C(),
        ["/aut/vehiculos/marcas"] = P(),
        ["/aut/vehiculos/modelos"] = PP("marcaId={marca}"),
        ["/aut/vehiculos/configuraciones"] = PP("modeloId={modelo}"),
        ["/aut/tipos-parte"] = P(),
        ["/aut/partes-referencia"] = P(),
        ["/aut/aplicaciones"] = PP("conceptoId={concepto}"),
        ["/aut/referencias-cruzadas"] = P(),
        ["/aut/vinculos"] = P(),
        ["/aut/numeros-alternos"] = P(),
        ["/aut/versiones"] = P(),
        ["/aut/busqueda"] = PP("q=abc"),
        ["/ven/documentos"] = P(),
        ["/ven/reglas-descuento"] = P(),
        ["/ven/cotizaciones"] = P(),
        ["/ven/devoluciones"] = P(),
        ["/ven/anticipos"] = P(),
        ["/ven/consumos-por-unidad"] = PP("clienteId={tercero}&" + Rango),
        ["/pos/cajas"] = P(),
        ["/pos/turnos/actual"] = C(404),
        ["/pos/turnos"] = P(),
        ["/pos/ventas-espera"] = P(),
        ["/pos/pendientes-cobro"] = P(),
        ["/pos/reembolsos/pagos-reembolsables"] = CP("documentoTipo=ven.documento&documentoId=" + Inexistente, 404),
        ["/fin/por-cobrar"] = P(),
        ["/fin/abonos"] = P(),
        ["/fin/saldos-favor"] = PP("terceroId={tercero}"),
        ["/fin/saldos-iniciales/plantilla"] = X(Descarga),
        ["/fin/saldos-iniciales"] = P(),
        ["/fin/por-pagar"] = P(),
        ["/fin/pagos-proveedor"] = P(),
        ["/fin/saldos-favor-proveedor"] = P(),
        ["/com/productos-proveedor"] = P(),
        ["/com/compras"] = P(),
        ["/com/devoluciones"] = P(),
        ["/com/sugerencia-compra"] = P(),
        ["/com/costos-historial"] = P(),
        ["/com/requisiciones"] = P(),
        ["/com/cotizaciones-proveedor"] = P(),
        ["/com/cotizaciones-proveedor/comparacion"] = CP("conceptoId={concepto}"),
        ["/com/ordenes"] = P(),
        ["/com/documentos-proveedor"] = P(),
        ["/com/recepciones"] = PP("sinDocumento=true"),
        ["/rep/"] = C(),
        ["/rep/taller"] = C(),
        ["/rep/exportaciones"] = P(),
        ["/rep/administracion/exportaciones"] = P(),
        ["/crm/interacciones"] = PP("terceroId={tercero}"),
        ["/crm/tareas"] = P(),
        ["/crm/responsables"] = P(),
        ["/crm/pendientes"] = C(),
        ["/crm/seguimiento"] = P(),
        ["/crm/indicadores"] = PP("diasSinCompra=30&" + Rango, Forma.ClientesSinCompra),
        ["/crm/embudo"] = C(),
        ["/crm/etapas"] = P(),
        ["/crm/oportunidades"] = P(),
        ["/crm/prospectos"] = P(),
        ["/crm/segmentos"] = P(),
        ["/fis/comprobantes"] = P(),
        ["/fis/globales/propuesta"] = CP(Rango, 422),
        ["/fis/globales"] = P(),
        ["/fis/documentos-sin-comprobante"] = CP(Rango),
        ["/fis/cola"] = P(),
        ["/fis/emisor"] = C(404),
        ["/fis/sucursal"] = C(404),
        ["/fis/emisor/certificados"] = C(),
        ["/fis/preparacion"] = C(),
        ["/fis/catalogos"] = C(422),
        ["/fis/claves-concepto"] = C(),
        ["/fis/claves-concepto/faltantes"] = C(422),
        ["/fis/unidades"] = C(),
        ["/fis/impuestos"] = C(),
        ["/fis/formas-pago"] = C(),
        ["/tal/ordenes"] = P(),
        ["/tal/listas-verificacion"] = P(),
        ["/tal/recepciones-borrador"] = C(),
        ["/tal/tecnicos"] = P(),
        ["/tal/tecnicos/usuarios-asignables"] = P(),
        ["/tal/bahias"] = P(),
        ["/tal/surtido-pendiente"] = P(),
        ["/tal/mis-actividades"] = P(),
        ["/tal/garantias"] = P(),
        ["/tal/tablero"] = C(),
    };

    private static readonly Dictionary<string, Ruta> DelCentral = new(StringComparer.Ordinal)
    {
        ["/salud"] = X("salud del central, sin sesión ni lista"),
        ["/syn/enlace/cambios"] = X(DelEnlace),
        ["/syn/enlace/recuperacion"] = X(DelEnlace),
        ["/portal/sesiones/actual"] = C(),
        ["/portal/yo/sesiones"] = C(),
        ["/portal/invitaciones"] = P(),
        ["/portal/empresas"] = C(),
        ["/portal/sucursales"] = C(),
        ["/portal/auditoria"] = PP("desde=2026-11-29T00:00:00Z&hasta=2026-12-01T00:00:00Z&empresaId={empresa}"),
        ["/portal/sucursales/estado"] = C(),
        ["/portal/revisiones"] = C(),
        ["/portal/ordenes"] = C(),
        ["/portal/emergencias"] = C(),
        ["/portal/versiones"] = PP("ambito=empresa&empresaId={empresa}"),
        ["/portal/versiones/borrador/diferencias"] = PP("ambito=empresa&empresaId={empresa}", Forma.DiferenciasDelBorrador),
        ["/portal/cat/altas-urgentes"] = P(),
        ["/portal/cat/precios-sucursal"] = PP("sucursalId={sucursal}"),
        ["/portal/cat/listas-precio"] = CP("empresaId={empresa}"),
        ["/portal/cat/categorias"] = CP("empresaId={empresa}"),
        ["/portal/existencias"] = PP("q=abc&empresaId={empresa}"),
        ["/portal/cat/politicas-precio-sucursal"] = PP("empresaId={empresa}"),
    };

    /// <summary>La lista de más uso de cada módulo y la tabla donde se siembran sus 201 filas.</summary>
    private static readonly (string Lista, string Tabla)[] ListasSembradas =
    [
        ("/core/bitacora", "core_bitacora"),
        ("/syn/dispositivos", "syn_dispositivo"),
        ("/ter/terceros", "ter_tercero"),
        ("/cat/conceptos", "cat_concepto"),
        ("/aut/vehiculos/marcas", "aut_marca_vehiculo"),
        ("/inv/almacenes", "inv_almacen"),
        ("/com/ordenes", "com_orden"),
        ("/ven/documentos", "ven_documento"),
        ("/pos/cajas", "pos_caja"),
        ("/fin/abonos", "fin_abono"),
        ("/crm/tareas", "crm_tarea"),
        ("/tal/bahias", "tal_bahia"),
        ("/rep/exportaciones", "rep_exportacion"),
    ];

    private sealed record Respuesta(int Estado, JsonElement Cuerpo, string Texto);

    [Fact(Timeout = 500_000)]
    public async Task PS_46_toda_lista_de_la_sucursal_respeta_el_maximo_y_rechaza_los_valores_no_validos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (token, usuario) = await AdministradorTotalAsync(e);
        var marcas = await SembrarAsync(e, usuario);
        ExigirTabla(DeSucursal, Gets(e.Servicios));

        async Task<Respuesta> PedirAsync(string ruta)
        {
            var r = await e.EnviarAsync(HttpMethod.Get, "/api/v1" + ruta, token);
            return Leer((int)r.Estado, r.Texto);
        }

        // Los accesos anotados en la bitácora, sin las filas sembradas por esta prueba.
        async Task<List<string>> AccesosAsync() =>
            [.. (await e.ConsultarEscalarAsync<string>(
                "SELECT COALESCE(GROUP_CONCAT(accion, ':', entidad ORDER BY accion, entidad SEPARATOR ' '), '') FROM core_bitacora WHERE accion <> 'prueba.cosa.creada'"))
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)];

        var antes = await AccesosAsync();
        var fallas = new List<string>();
        await RecorrerAsync(DeSucursal, marcas, PedirAsync, fallas);

        // Una lista por módulo con 201 filas: 200 exactas, el total completo y la página fuera de rango vacía (la comprueba el recorrido).
        foreach (var (lista, tabla) in ListasSembradas)
        {
            var consulta = Rellenar(DeSucursal[lista].Consulta, marcas);
            var r = await PedirAsync(lista + "?" + (consulta.Length > 0 ? consulta + "&" : string.Empty) + "tamano=100000");
            if (r.Estado != 200 || !r.Cuerpo.TryGetProperty("datos", out var datos) || datos.GetArrayLength() != 200 || r.Cuerpo.GetProperty("total").GetInt32() < Filas)
            {
                fallas.Add($"{lista} ({tabla}): con {Filas} filas sembradas no trae 200 exactas: {r.Estado} {Corto(r.Texto)}");
            }
        }

        var nuevas = await AccesosAsync();
        foreach (var previa in antes)
        {
            _ = nuevas.Remove(previa);
        }

        var topada = await PedirAsync("/core/empresas?tamano=100000");
        var segunda = await PedirAsync("/core/empresas?pagina=2");
        var primera = await PedirAsync("/core/empresas");
        if (topada.Cuerpo.GetProperty("tamano").GetInt32() != 200 || primera.Cuerpo.GetProperty("datos").GetArrayLength() != 1
            || segunda.Cuerpo.GetProperty("datos").GetArrayLength() != 0 || segunda.Cuerpo.GetProperty("total").GetInt32() != 1
            || segunda.Cuerpo.GetProperty("pagina").GetInt32() != 2)
        {
            fallas.Add($"/core/empresas no pagina: {Corto(primera.Texto)} | {Corto(segunda.Texto)}");
        }

        salida.WriteLine("core_bitacora, registros nuevos por las lecturas: " + string.Join(' ', nuevas));
        Assert.True(fallas.Count == 0, $"{fallas.Count} fallas de paginación:\n" + string.Join("\n", fallas));

        // Ninguna escritura salvo las que el producto ya hace al leer: la primera lectura de terceros crea «Público en general», y la consulta de las
        // exportaciones de la administración se registra (una por cada una de sus cinco lecturas válidas, dos de ellas las extremas de IT-1170).
        Assert.Equal(["alta:ter_tercero", .. Enumerable.Repeat("consultadas:rep_exportacion", 5)], nuevas);
        Informar("sucursal", DeSucursal);
    }

    [Fact(Timeout = 500_000)]
    public async Task PS_46_toda_lista_del_central_respeta_el_maximo_y_rechaza_los_valores_no_validos()
    {
        await using var c = await EscenarioCentral.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var navegador = await AdministradorDelPortalAsync(c);
        ExigirTabla(DelCentral, Gets(c.Servicios));
        var marcas = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["empresa"] = EscenarioDeSesion.EmpresaId.ToString(),
            ["sucursal"] = EscenarioDeSesion.SucursalId.ToString(),
        };

        async Task<Respuesta> PedirAsync(string ruta)
        {
            var r = await navegador.EnviarAsync("GET", ruta["/portal".Length..]);
            return new Respuesta((int)r.Estado, r.Cuerpo, r.Cuerpo.ValueKind == JsonValueKind.Undefined ? string.Empty : r.Cuerpo.GetRawText());
        }

        async Task<long> BitacoraAsync() => Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora"), CultureInfo.InvariantCulture);

        var antes = await BitacoraAsync();
        var fallas = new List<string>();
        await RecorrerAsync(DelCentral, marcas, PedirAsync, fallas);
        var despues = await BitacoraAsync();
        salida.WriteLine($"core_bitacora del central: {antes} antes, {despues} después");
        Assert.True(fallas.Count == 0, $"{fallas.Count} fallas de paginación:\n" + string.Join("\n", fallas));
        Assert.Equal(antes, despues);
        Informar("central", DelCentral);
    }

    // ---- el recorrido ----

    private static async Task RecorrerAsync(
        IReadOnlyDictionary<string, Ruta> tabla, IReadOnlyDictionary<string, string> marcas, Func<string, Task<Respuesta>> pedir, List<string> fallas)
    {
        foreach (var (lista, ruta) in tabla.Where(t => t.Value.Clase != Clase.Excluida))
        {
            var consulta = Rellenar(ruta.Consulta, marcas);
            string Con(string extra)
            {
                var partes = string.Join('&', new[] { consulta, extra }.Where(x => x.Length > 0));
                return partes.Length == 0 ? lista : lista + "?" + partes;
            }

            if (ruta.Clase is Clase.PaginadaConParametro or Clase.CortaConParametro)
            {
                var sin = await pedir(lista);
                if (sin.Estado is not (400 or 422))
                {
                    fallas.Add($"{lista} sin parámetros: se esperaba 400 o 422 y respondió {sin.Estado} {Corto(sin.Texto)}");
                }
            }

            if (ruta.Clase is Clase.Corta or Clase.CortaConParametro)
            {
                // Lista corta: ni anuncia tamaño ni lee la paginación (un valor no válido no cambia la respuesta).
                var normal = await pedir(Con(string.Empty));
                var extremo = await pedir(Con("tamano=abc"));
                if (normal.Estado != ruta.Estado || extremo.Estado != ruta.Estado || (normal.Cuerpo.ValueKind == JsonValueKind.Object && normal.Cuerpo.TryGetProperty("tamano", out _)))
                {
                    fallas.Add($"{lista} clasificada como corta: {normal.Estado}/{extremo.Estado} (se esperaba {ruta.Estado}) {Corto(normal.Texto)}");
                }

                continue;
            }

            var primera = await pedir(Con("tamano=100000"));
            if (primera.Estado != 200 || Pagina(primera.Cuerpo, ruta.Forma) is not { } p1 || p1.Tamano != 200 || p1.Elementos > 200)
            {
                fallas.Add($"{lista}?tamano=100000: {primera.Estado} {Corto(primera.Texto)}");
                continue;
            }

            foreach (var invalido in Invalidos)
            {
                var r = await pedir(Con(invalido));
                if (r.Estado != 400 || r.Cuerpo.ValueKind != JsonValueKind.Object || r.Cuerpo.GetProperty("codigo").GetString() != ruta.Codigo)
                {
                    fallas.Add($"{lista}?{invalido}: {r.Estado} {Corto(r.Texto)}");
                }
            }

            var inicio = await pedir(Con("pagina=1"));
            var lejos = await pedir(Con("pagina=999999"));
            if (inicio.Estado != 200 || lejos.Estado != 200 || Pagina(inicio.Cuerpo, ruta.Forma) is not { } a || Pagina(lejos.Cuerpo, ruta.Forma) is not { } z
                || z.Elementos != 0 || z.Total != a.Total)
            {
                fallas.Add($"{lista}?pagina=999999: {lejos.Estado} {Corto(lejos.Texto)}");
                continue;
            }

            foreach (var extrema in Extremas)
            {
                var r = await pedir(Con(extrema));
                if (r.Estado != 200 || Pagina(r.Cuerpo, ruta.Forma) is not { } x || x.Elementos != 0 || x.Total != a.Total)
                {
                    fallas.Add($"{lista}?{extrema}: {r.Estado} {Corto(r.Texto)}");
                }
            }
        }
    }

    /// <summary>Tamaño anunciado, filas devueltas y total, según dónde pagine la respuesta.</summary>
    private static (int Tamano, int Elementos, int Total)? Pagina(JsonElement cuerpo, Forma forma)
    {
        if (cuerpo.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        switch (forma)
        {
            case Forma.ClientesSinCompra:
                var sinCompra = cuerpo.GetProperty("clientesSinCompra");
                return (sinCompra.GetProperty("tamano").GetInt32(), sinCompra.GetProperty("elementos").GetArrayLength(), sinCompra.GetProperty("total").GetInt32());
            case Forma.DiferenciasDelBorrador:
                var cat = cuerpo.GetProperty("cat");
                var pagina = cat.GetProperty("pagina");
                string[] listas = ["conceptosNuevos", "conceptosDesactivados", "precios"];
                string[] totales = ["totalConceptosNuevos", "totalConceptosDesactivados", "totalPrecios"];
                return (pagina.GetProperty("tamano").GetInt32(), listas.Sum(l => cat.GetProperty(l).GetArrayLength()), totales.Sum(t => pagina.GetProperty(t).GetInt32()));
            default:
                return cuerpo.TryGetProperty("tamano", out var tamano) && cuerpo.TryGetProperty("datos", out var datos) && cuerpo.TryGetProperty("total", out var total)
                    ? (tamano.GetInt32(), datos.GetArrayLength(), total.GetInt32())
                    : null;
        }
    }

    private static Respuesta Leer(int estado, string texto)
    {
        var json = texto.Length > 0 && texto[0] is '{' or '[' ? JsonElement.Parse(texto) : default;
        return new Respuesta(estado, json, texto);
    }

    private static string Corto(string texto) => texto[..Math.Min(texto.Length, 200)];

    private static string Rellenar(string consulta, IReadOnlyDictionary<string, string> marcas) =>
        marcas.Aggregate(consulta, (actual, marca) => actual.Replace("{" + marca.Key + "}", marca.Value, StringComparison.Ordinal));

    /// <summary>Los <c>GET</c> sin parámetros de ruta que declara el enrutador, sin el prefijo <c>/api/v1</c>.</summary>
    private static List<string> Gets(IServiceProvider servicios) =>
        [.. servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("GET") == true && !r.RoutePattern.RawText!.Contains('{', StringComparison.Ordinal))
            .Select(r => r.RoutePattern.RawText!["/api/v1".Length..])];

    private static void ExigirTabla(IReadOnlyDictionary<string, Ruta> tabla, List<string> delEnrutador)
    {
        var sinClasificar = delEnrutador.Where(r => !tabla.ContainsKey(r)).ToList();
        var sobrantes = tabla.Keys.Where(r => !delEnrutador.Contains(r)).ToList();
        Assert.True(sinClasificar.Count == 0, "Rutas sin clasificar en la tabla de paginación: " + string.Join("; ", sinClasificar));
        Assert.True(sobrantes.Count == 0, "La tabla nombra rutas que ya no existen: " + string.Join("; ", sobrantes));
    }

    private void Informar(string anfitrion, IReadOnlyDictionary<string, Ruta> tabla) =>
        salida.WriteLine(
            $"{anfitrion}: {tabla.Count} rutas; " + string.Join(", ", tabla.Values.GroupBy(r => r.Clase).Select(g => $"{g.Key}={g.Count()}"))
            + "; excluidas: " + string.Join("; ", tabla.Where(t => t.Value.Clase == Clase.Excluida).Select(t => $"{t.Key} ({t.Value.Motivo})")));

    // ---- usuarios ----

    /// <summary>Un usuario con un rol que tiene todos los permisos del catálogo, asignado en toda la empresa.</summary>
    internal static async Task<(string Token, Guid Usuario)> AdministradorTotalAsync(EscenarioDeSesion e)
    {
        var usuario = await e.CrearUsuarioAsync("total", alcance: null);
        var rol = Guid.CreateVersion7();
        await e.EjecutarAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'Rol total', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync($"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), id, UTC_TIMESTAMP(3) FROM core_permiso");
        await e.EjecutarAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario.Id}'), UUID_TO_BIN('{rol}'), 'empresa', UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UTC_TIMESTAMP(3))");
        await e.LiberarDelCambioDeContrasenaAsync(usuario.Id);
        return (await e.TokenDeAsync("total"), usuario.Id);
    }

    internal static async Task<NavegadorDePortal> AdministradorDelPortalAsync(EscenarioCentral c)
    {
        const string correo = "duena@ficticia.invalid";
        const string contrasena = "una frase de prueba bien larga";
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var navegador = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await navegador.EnviarAsync("POST", "/sesiones", new { correo, contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await navegador.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return navegador;
    }

    // ---- siembra ----

    private static async Task<Dictionary<string, string>> SembrarAsync(EscenarioDeSesion e, Guid usuario)
    {
        const string ahora = "'2026-11-30 12:00:00.000'";
        const string nuevo = "UUID_TO_BIN(UUID())";
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        var quien = $"UUID_TO_BIN('{usuario}')";
        var marcas = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var nombre in new[] { "tercero", "unidad", "concepto", "almacen", "marca", "modelo" })
        {
            marcas[nombre] = Guid.CreateVersion7().ToString();
        }

        string Id(string marca) => $"UUID_TO_BIN('{marcas[marca]}')";

        Task SembrarTablaAsync(string tabla, string columnas, string valores) => e.EjecutarAsync(
            $"INSERT INTO {tabla} ({columnas}) WITH RECURSIVE s (n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM s WHERE n < {Filas}) SELECT {valores} FROM s");

        await e.EjecutarAsync(
            $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) VALUES ({Id("tercero")}, {empresa}, 'fisica', 'Cliente Ficticio', 'cliente ficticio', {ahora})");
        await e.EjecutarAsync($"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES ({Id("unidad")}, {empresa}, 'PZA', 'Pieza', {ahora})");
        await e.EjecutarAsync(
            $"INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, creado_en) VALUES ({Id("concepto")}, {empresa}, 'producto', 'BASE', 'Pieza base', {Id("unidad")}, 1, {ahora})");
        await e.EjecutarAsync($"INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, creado_en) VALUES ({Id("almacen")}, {empresa}, {sucursal}, 'BASE', 'Almacén base', {ahora})");
        await e.EjecutarAsync($"INSERT INTO aut_marca_vehiculo (id, clave, nombre, creado_en) VALUES ({Id("marca")}, 'BASE', 'Marca base', {ahora})");
        await e.EjecutarAsync($"INSERT INTO aut_modelo_vehiculo (id, marca_id, clave, nombre, creado_en) VALUES ({Id("modelo")}, {Id("marca")}, 'BASE', 'Modelo base', {ahora})");

        await SembrarTablaAsync(
            "core_bitacora", "id, empresa_id, sucursal_id, entidad, entidad_id, accion, correlacion, creado_en",
            $"{nuevo}, {empresa}, {sucursal}, 'prueba.cosa', {nuevo}, 'prueba.cosa.creada', CONCAT('it1099-', n), {ahora}");
        await SembrarTablaAsync(
            "syn_dispositivo", "id, empresa_id, sucursal_id, nombre, tipo, creado_en", $"{nuevo}, {empresa}, {sucursal}, CONCAT('PC ', n), 'caja', {ahora}");
        await SembrarTablaAsync(
            "ter_tercero", "id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en", $"{nuevo}, {empresa}, 'fisica', CONCAT('Tercero ', n), CONCAT('tercero ', n), {ahora}");
        await SembrarTablaAsync(
            "cat_concepto", "id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, creado_en",
            $"{nuevo}, {empresa}, 'producto', CONCAT('C-', n), CONCAT('Pieza ', n), {Id("unidad")}, 1, {ahora}");
        await SembrarTablaAsync("aut_marca_vehiculo", "id, clave, nombre, creado_en", $"{nuevo}, CONCAT('M-', n), CONCAT('Marca ', n), {ahora}");
        await SembrarTablaAsync("inv_almacen", "id, empresa_id, sucursal_id, clave, nombre, creado_en", $"{nuevo}, {empresa}, {sucursal}, CONCAT('A-', n), CONCAT('Almacén ', n), {ahora}");
        await SembrarTablaAsync(
            "com_orden", "id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, importe_total, huella, creado_por, creado_en",
            $"{nuevo}, {empresa}, {sucursal}, 'OC', n, CONCAT('OC-', n), {Id("tercero")}, 0, REPEAT('0', 64), {quien}, {ahora}");
        await SembrarTablaAsync(
            "ven_documento",
            "id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, saldo_por_pagar, fecha_local, huella, creado_en",
            $"{nuevo}, {empresa}, {sucursal}, 'V', n, CONCAT('V-', n), {Id("tercero")}, 'Cliente Ficticio', {quien}, 'USD', 1, 0, 0, 0, 0, 0, '2026-11-30', REPEAT('0', 64), {ahora}");
        await SembrarTablaAsync("pos_caja", "id, empresa_id, sucursal_id, clave, nombre, creado_en", $"{nuevo}, {empresa}, {sucursal}, CONCAT('C-', n), CONCAT('Caja ', n), {ahora}");
        await SembrarTablaAsync(
            "fin_abono", "id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, tercero_id, importe, creado_en",
            $"{nuevo}, {empresa}, {sucursal}, 'AB', n, CONCAT('AB-', n), {Id("tercero")}, 1, {ahora}");
        await SembrarTablaAsync(
            "crm_tarea", "id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, creado_en",
            $"{nuevo}, {empresa}, {sucursal}, {Id("tercero")}, CONCAT('Tarea ', n), {quien}, '2026-11-30', {ahora}");
        await SembrarTablaAsync("tal_bahia", "id, empresa_id, sucursal_id, codigo, nombre, creado_en", $"{nuevo}, {empresa}, {sucursal}, CONCAT('B-', n), CONCAT('Bahía ', n), {ahora}");
        await SembrarTablaAsync(
            "rep_exportacion",
            "id, empresa_id, sucursal_id, reporte, filtros, formato, alcance, huella, estado, solicito_id, solicitado_en, con_costo, permisos, horas_de_vida, creado_en",
            $"{nuevo}, {empresa}, {sucursal}, 'ventas', JSON_OBJECT(), 'xlsx', 'sucursal', UNHEX(SHA2(n, 256)), 'fallida', {quien}, {ahora}, 0, JSON_ARRAY(), 1, {ahora}");
        return marcas;
    }
}
