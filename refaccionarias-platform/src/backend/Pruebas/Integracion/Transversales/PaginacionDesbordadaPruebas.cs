using System.Text.Json;
using Plataforma.Pruebas.Integracion.Automotriz;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-1170 (PS-46): las listas que no recorre <see cref="PaginacionExtremaPruebas"/> (con parámetros de ruta, anidadas o con su propio cálculo de página) no
/// responden 5xx ni devuelven filas con una página enorme. Cada lista tiene al menos una fila sembrada: «vacío» significa algo. Datos ficticios.
/// </summary>
public sealed class PaginacionDesbordadaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ahora = "'2026-11-30 12:00:00.000'";
    private const string Nuevo = "UUID_TO_BIN(UUID())";

    // La primera desborda int; la segunda da la vuelta a cero (sin tope volvería la primera página).
    private static readonly (long Pagina, int Tamano)[] Extremas = [(2147483647, 200), (33554433, 128)];

    [Fact(Timeout = 500_000)]
    public async Task IT1170_las_listas_de_la_sucursal_quedan_vacias_con_una_pagina_enorme()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var (token, usuario) = await PaginacionExtremaPruebas.AdministradorTotalAsync(e);
        var (tercero, concepto) = await SembrarAsync(e, usuario);
        var fallas = new List<string>();

        async Task<(int Estado, string Texto)> PedirAsync(string ruta)
        {
            var r = await e.EnviarAsync(HttpMethod.Get, "/api/v1" + ruta, token);
            return ((int)r.Estado, r.Texto);
        }

        // lista, consulta, nombres de los parámetros de página y tamaño, y dónde está la lista dentro de la respuesta.
        async Task ComprobarAsync(string ruta, string consulta, Func<JsonElement, JsonElement>? lista = null, string pagina = "pagina", string tamano = "tamano")
        {
            string Con(long p, int t) => $"{ruta}?{(consulta.Length == 0 ? string.Empty : consulta + "&")}{pagina}={p}&{tamano}={t}";
            var (estado, texto) = await PedirAsync(Con(1, 200));
            if (estado != 200)
            {
                fallas.Add($"{Con(1, 200)}: {estado} {Corto(texto)}");
                return;
            }

            var primera = (lista ?? (x => x))(JsonElement.Parse(texto));
            var total = primera.GetProperty("total").GetInt32();
            if (total < 1 || primera.GetProperty("datos").GetArrayLength() < 1)
            {
                fallas.Add($"{Con(1, 200)}: sin filas sembradas, la comprobación no vale: {Corto(texto)}");
                return;
            }

            foreach (var (p, t) in Extremas)
            {
                var (e2, t2) = await PedirAsync(Con(p, t));
                if (e2 != 200 || (lista ?? (x => x))(JsonElement.Parse(t2)) is var z && (z.GetProperty("datos").GetArrayLength() != 0 || z.GetProperty("total").GetInt32() != total
                    || z.GetProperty("pagina").GetInt64() != p))
                {
                    fallas.Add($"{Con(p, t)}: {e2} {Corto(t2)}");
                }
            }
        }

        // Historial del tercero: cada sección trae sus propios «elementos» y «total».
        var historial = $"/ter/terceros/{tercero}/historial";
        var (estadoUno, textoUno) = await PedirAsync(historial + "?tamano=200");
        Assert.True(estadoUno == 200, textoUno);
        var secciones = Secciones(textoUno);
        Assert.All(secciones, s => Assert.True(s.Total >= 1 && s.Elementos >= 1, $"La sección «{s.Titulo}» no tiene filas sembradas: {textoUno}"));
        Assert.True(secciones.Count >= 7, textoUno);
        foreach (var (p, t) in Extremas)
        {
            var (estado, texto) = await PedirAsync($"{historial}?pagina={p}&tamano={t}");
            if (estado != 200 || !Secciones(texto).SequenceEqual(secciones.Select(s => s with { Elementos = 0 })))
            {
                fallas.Add($"{historial}?pagina={p}&tamano={t}: {estado} {texto}");
            }
        }

        await ComprobarAsync($"/aut/partes/{concepto}/ficha", string.Empty, c => c.GetProperty("aplicaciones"), "aplicacionesPagina", "aplicacionesTamano");
        await ComprobarAsync("/fis/catalogos/c_RegimenFiscal", string.Empty);
        const string periodo = "desde=2026-11-01&hasta=2026-11-30";
        await ComprobarAsync("/rep/ventas", periodo);
        await ComprobarAsync("/rep/ventas/opciones/clienteId", periodo);
        await ComprobarAsync("/rep/exportaciones", string.Empty);
        await ComprobarAsync("/rep/administracion/exportaciones", string.Empty);
        await ComprobarAsync("/ven/anticipos", string.Empty);
        await ComprobarAsync("/tal/garantias", string.Empty);
        await ComprobarAsync("/cat/conceptos", "q=Ficticia");
        await ComprobarAsync("/crm/seguimiento", "vista=todos");

        // Con un tamaño de 1 la página devuelta sigue siendo la pedida (no la recalculada desde el desplazamiento topado).
        var (estadoDeReporte, textoDeReporte) = await PedirAsync($"/rep/ventas?{periodo}&pagina=2147483647&tamano=1");
        Assert.True(estadoDeReporte == 200, textoDeReporte);
        Assert.Equal(2147483647L, JsonElement.Parse(textoDeReporte).GetProperty("pagina").GetInt64());

        Assert.True(fallas.Count == 0, $"{fallas.Count} fallas:\n" + string.Join("\n", fallas));
    }

    [Fact(Timeout = 500_000)]
    public async Task IT1170_las_diferencias_del_borrador_quedan_vacias_con_una_pagina_enorme()
    {
        await using var c = await EscenarioCentral.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var navegador = await PaginacionExtremaPruebas.AdministradorDelPortalAsync(c);
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var unidad = $"UUID_TO_BIN('{Guid.CreateVersion7()}')";
        _ = await c.EjecutarSqlAsync($"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({unidad}, {empresa}, 'PZA', 'Pieza ficticia', 1, {Ahora})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) VALUES ({Nuevo}, {empresa}, 'producto', 'F-1', 'Pieza Ficticia', {unidad}, 1, 'activo', {Ahora})");
        var ruta = $"/versiones/borrador/diferencias?ambito=empresa&empresaId={EscenarioDeSesion.EmpresaId}";

        async Task<(int Filas, int Total)> PedirAsync(string paginado)
        {
            var r = await navegador.EnviarAsync("GET", ruta + paginado);
            Assert.True((int)r.Estado == 200, $"{paginado}: {r.Estado} {r.Cuerpo}");
            var cat = r.Cuerpo.GetProperty("cat");
            var pagina = cat.GetProperty("pagina");
            return (cat.GetProperty("conceptosNuevos").GetArrayLength() + cat.GetProperty("conceptosDesactivados").GetArrayLength() + cat.GetProperty("precios").GetArrayLength(),
                pagina.GetProperty("totalConceptosNuevos").GetInt32() + pagina.GetProperty("totalConceptosDesactivados").GetInt32() + pagina.GetProperty("totalPrecios").GetInt32());
        }

        var primera = await PedirAsync("&pagina=1&tamano=200");
        Assert.True(primera.Filas >= 1, "Sin filas sembradas, la comprobación no vale.");
        foreach (var (p, t) in Extremas)
        {
            Assert.Equal((0, primera.Total), await PedirAsync($"&pagina={p}&tamano={t}"));
        }
    }

    private sealed record Seccion(string Titulo, int Total, int Elementos);

    private static List<Seccion> Secciones(string texto) =>
        [.. JsonElement.Parse(texto).GetProperty("secciones").EnumerateArray()
            .Select(s => new Seccion(s.GetProperty("titulo").GetString()!, s.GetProperty("total").GetInt32(), s.GetProperty("elementos").GetArrayLength()))];

    private static string Corto(string texto) => texto[..Math.Min(texto.Length, 300)];

    private static async Task<(Guid Tercero, Guid Concepto)> SembrarAsync(EscenarioDeSesion e, Guid usuario)
    {
        var empresa = $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')";
        var sucursal = $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";
        var quien = $"UUID_TO_BIN('{usuario}')";
        var tercero = Guid.CreateVersion7();
        var concepto = Guid.CreateVersion7();
        var unidadDeMedida = Guid.CreateVersion7();
        var orden = Guid.CreateVersion7();
        var presupuesto = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var unidad = Guid.CreateVersion7();
        var version = Guid.CreateVersion7();
        string Bin(Guid g) => $"UUID_TO_BIN('{g}')";
        Task Insertar(string tabla, string columnas, string valores) => e.EjecutarAsync($"INSERT INTO {tabla} ({columnas}) VALUES ({valores})");

        await Insertar("ter_tercero", "id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en", $"{Bin(tercero)}, {empresa}, 'fisica', 'Cliente Ficticio', 'cliente ficticio', {Ahora}");
        await Insertar("cat_unidad_medida", "id, empresa_id, clave, nombre, creado_en", $"{Bin(unidadDeMedida)}, {empresa}, 'PZA', 'Pieza', {Ahora}");
        await Insertar(
            "cat_concepto", "id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, creado_en",
            $"{Bin(concepto)}, {empresa}, 'producto', 'F-1', 'Pieza Ficticia', {Bin(unidadDeMedida)}, 1, {Ahora}");

        // Ficha: una aplicación efectiva de una parte vinculada al concepto.
        var marca = await e.MarcaAsync("FIC", "Marca ficticia", EscenarioDeSesion.EmpresaId);
        var modelo = await e.ModeloAsync(marca, "FIC", "Modelo ficticio", EscenarioDeSesion.EmpresaId);
        var configuracion = await e.ConfiguracionAsync(modelo, 2020, "2.0", EscenarioDeSesion.EmpresaId);
        var tipo = await e.TipoParteAsync("FIC", "tipo", false, empresa: EscenarioDeSesion.EmpresaId);
        var parte = await e.ParteAsync("PRB-0001", "PRB0001", tipo, EscenarioDeSesion.EmpresaId);
        _ = await e.AplicacionDirectaAsync(parte, configuracion, tipo, EscenarioDeSesion.EmpresaId);
        await Insertar("aut_vinculo_concepto", "id, empresa_id, concepto_id, parte_referencia_id, tipo_opcion, creado_en", $"{Nuevo}, {empresa}, {Bin(concepto)}, {Bin(parte)}, 'original', {Ahora}");

        await Insertar(
            "fis_catalogo_version", "id, nombre_archivo, sha256, publicado_en, estado, creado_en", $"{Bin(version)}, 'ficticio.zip', UNHEX(SHA2('ficticio', 256)), '2026-11-01', 'vigente', {Ahora}");
        await Insertar("fis_catalogo_valor", "id, version_id, catalogo, clave, descripcion, creado_en", $"{Nuevo}, {Bin(version)}, 'c_RegimenFiscal', 'X1', 'Valor ficticio', {Ahora}");

        // Las siete secciones del historial, y con ellas anticipos, cotizaciones, ventas y seguimiento.
        await Insertar(
            "ven_documento",
            "id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, saldo_por_pagar, fecha_local, huella, creado_en",
            $"{Nuevo}, {empresa}, {sucursal}, 'V', 1, 'V-1', {Bin(tercero)}, 'Cliente Ficticio', {quien}, 'USD', 1, 10, 0, 0, 10, 0, '2026-11-30', REPEAT('0', 64), {Ahora}");
        await Insertar(
            "ven_cotizacion",
            "id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, huella, creado_por, creado_en",
            $"{Nuevo}, {empresa}, {sucursal}, 'C', 1, 'C-1', {Bin(tercero)}, 'Cliente Ficticio', '2026-12-31', 'USD', 1, 10, 0, 0, 10, REPEAT('0', 64), {quien}, {Ahora}");
        await Insertar(
            "ven_anticipo", "id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, importe, moneda, creado_en",
            $"{Nuevo}, {empresa}, {sucursal}, 'AN', 1, 'AN-1', {Bin(tercero)}, 'Cliente Ficticio', 10, 'USD', {Ahora}");
        await Insertar(
            "fin_abono", "id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, tercero_id, importe, creado_en", $"{Nuevo}, {empresa}, {sucursal}, 'AB', 1, 'AB-1', {Bin(tercero)}, 1, {Ahora}");
        await Insertar(
            "fis_comprobante",
            "id, empresa_id, sucursal_id, tipo, estado, ambiente, proveedor, serie, folio, fecha, zona_horaria, emisor_rfc, emisor_nombre, emisor_regimen, lugar_expedicion, receptor_tercero_id, receptor_rfc, receptor_nombre, receptor_regimen, receptor_codigo_postal, uso_cfdi, moneda, subtotal, descuento, impuestos, total, catalogo_version_id, creado_en",
            $"{Nuevo}, {empresa}, {sucursal}, 'ingreso', 'pendiente', 'simulado', 'ficticio', 'F', '1', {Ahora}, 'UTC', 'XAXX010101000', 'Emisor Ficticio', '601', '00000', {Bin(tercero)}, 'XAXX010101000', 'Receptor Ficticio', '616', '00000', 'S01', 'USD', 10, 0, 0, 10, {Bin(version)}, {Ahora}");
        await Insertar(
            "crm_interaccion", "id, empresa_id, sucursal_id, tercero_id, tipo, momento, resumen, creado_en, creado_por",
            $"{Nuevo}, {empresa}, {sucursal}, {Bin(tercero)}, 'nota', {Ahora}, 'Nota ficticia', {Ahora}, {quien}");

        // Taller: una orden con presupuesto enviado (seguimiento) y una garantía.
        await Insertar(
            "tal_orden",
            "id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, unidad_descripcion, motivo_ingreso, asesor_id, creado_en",
            $"{Bin(orden)}, {empresa}, {sucursal}, 'OS', 1, 'OS-1', 'presupuestada', {Ahora}, {Bin(tercero)}, 'Cliente Ficticio', {Bin(unidad)}, {Nuevo}, 'FIC-001', 'Unidad ficticia', 'Revisión ficticia', {quien}, {Ahora}");
        await Insertar(
            "tal_presupuesto",
            "id, empresa_id, sucursal_id, orden_id, version_numero, estado, moneda, precios_con_impuesto, huella, enviado_en, vigente_hasta, creado_en",
            $"{Bin(presupuesto)}, {empresa}, {sucursal}, {Bin(orden)}, 1, 'enviado', 'USD', 1, REPEAT('0', 64), {Ahora}, '2026-12-31', {Ahora}");
        await Insertar(
            "tal_orden_linea",
            "id, empresa_id, sucursal_id, orden_id, numero, presupuesto_id, tipo, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, maneja_existencias, cantidad_presupuestada, creado_en",
            $"{Bin(linea)}, {empresa}, {sucursal}, {Bin(orden)}, 1, {Bin(presupuesto)}, 'mano_obra', {Bin(concepto)}, 'F-1', 'Mano de obra ficticia', 'PZA', 'Pieza', 0, 1, {Ahora}");
        await Insertar(
            "tal_garantia", "id, empresa_id, sucursal_id, orden_id, orden_linea_id, unidad_id, tipo, desde, vigente_hasta_fecha, creado_en",
            $"{Nuevo}, {empresa}, {sucursal}, {Bin(orden)}, {Bin(linea)}, {Bin(unidad)}, 'mano_obra', '2026-11-30', '2027-11-30', {Ahora}");

        await Insertar(
            "rep_exportacion",
            "id, empresa_id, sucursal_id, reporte, filtros, formato, alcance, huella, estado, solicito_id, solicitado_en, con_costo, permisos, horas_de_vida, creado_en",
            $"{Nuevo}, {empresa}, {sucursal}, 'ventas', JSON_OBJECT(), 'xlsx', 'sucursal', UNHEX(SHA2('1', 256)), 'fallida', {quien}, {Ahora}, 0, JSON_ARRAY(), 1, {Ahora}");
        return (tercero, concepto);
    }
}
