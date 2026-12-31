using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// PS-12 en la venta y el cobro de POS (IT-1004; BR-CORE-001, BR-CORE-002, BR-VEN-008): un identificador de otra empresa en el cuerpo (cliente, concepto, almacén, cotización, unidad o
/// documento) se rechaza igual que uno inexistente y no deja efectos. Todo dato es ficticio; los literales de estado y código son propios (L4).
/// </summary>
public sealed class VentaYCobroConIdentificadoresAjenosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string MarcaAjena = "AJENO-1004";

    /// <summary>
    /// Lo ajeno, sembrado de tres formas: de OTRA empresa con la MISMA sucursal de la sesión (prueba solo el filtro de empresa, BR-CORE-001), de la MISMA empresa con OTRA sucursal (prueba solo el
    /// de sucursal, BR-CORE-002) y de otra empresa con otra sucursal (cliente, concepto, cotización). La unidad ajena es de otra empresa pero su propietario es un cliente PROPIO: sin el filtro de empresa se vendería.
    /// </summary>
    private sealed record Ajenos(Guid Cliente, Guid Concepto, Guid AlmacenOtraEmpresa, Guid AlmacenOtraSucursal, Guid Cotizacion, Guid ClientePropio, Guid UnidadAjena, string DocumentoOtraEmpresa, string DocumentoOtraSucursal);

    private static string B(Guid g) => $"UUID_TO_BIN('{g}')";

    private static async Task<Ajenos> SembrarAsync(MarcoDeCobro m)
    {
        var e = m.E;
        Guid unidadMedida = Guid.NewGuid(), cliente = Guid.NewGuid(), concepto = Guid.NewGuid(), almacen = Guid.NewGuid(), almacenSucursal = Guid.NewGuid(), cotizacion = Guid.NewGuid(), tipo = Guid.NewGuid(), unidad = Guid.NewGuid();
        var otra = B(EscenarioDeSesion.OtraEmpresaId);
        var sucursalAjena = B(EscenarioDeSesion.SucursalDeOtraEmpresaId);
        await e.EjecutarAsync($"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES ({B(unidadMedida)}, {otra}, 'XA', 'Otra', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"VALUES ({B(concepto)}, {otra}, 'producto', '{MarcaAjena}', '{MarcaAjena}', {B(unidadMedida)}, 1, 'activo', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en, version) VALUES ({B(cliente)}, {otra}, 'moral', '{MarcaAjena}', 'ajeno-1004', UTC_TIMESTAMP(3), 1)");
        await e.EjecutarAsync($"INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) VALUES (UUID_TO_BIN(UUID()), {otra}, {B(cliente)}, 'cliente', UTC_DATE(), UTC_TIMESTAMP(3))");
        var propia = B(EscenarioDeSesion.EmpresaId);
        var sucursalPropia = B(EscenarioDeSesion.SucursalId);
        var otraSucursalPropia = B(EscenarioDeSesion.OtraSucursalId);
        await e.EjecutarAsync(
            $"SET FOREIGN_KEY_CHECKS = 0; INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, creado_en) VALUES ({B(almacen)}, {otra}, {sucursalPropia}, 'AJ1004E', '{MarcaAjena}', 'vendible', 1, UTC_TIMESTAMP(3)); SET FOREIGN_KEY_CHECKS = 1");
        await e.EjecutarAsync(
            $"SET FOREIGN_KEY_CHECKS = 0; INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, creado_en) VALUES ({B(almacenSucursal)}, {propia}, {otraSucursalPropia}, 'AJ1004S', '{MarcaAjena}', 'vendible', 1, UTC_TIMESTAMP(3)); SET FOREIGN_KEY_CHECKS = 1");
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO ven_cotizacion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, estado, vigente_hasta, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, huella, creado_en, version) "
            + $"VALUES ({B(cotizacion)}, {otra}, {sucursalPropia}, 'X-', 1, 'X-1', {B(cliente)}, '{MarcaAjena}', 'abierta', '2099-01-01', 'USD', 1, 100, 0, 0, 100, REPEAT('a', 64), UTC_TIMESTAMP(3), 1); SET FOREIGN_KEY_CHECKS = 1");
        await e.EjecutarAsync($"INSERT INTO ter_tipo_unidad (id, empresa_id, clave, nombre, medida_uso, creado_en) VALUES ({B(tipo)}, {otra}, 'T1004', 'Tipo ajeno', 'kilometros', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO ter_unidad (id, empresa_id, tipo_unidad_id, identificador, descripcion, medida_uso, lectura_uso, creado_en, version) VALUES "
            + $"({B(unidad)}, {otra}, {B(tipo)}, '{MarcaAjena}', '{MarcaAjena}', 'kilometros', 1.0000, UTC_TIMESTAMP(3), 1)");
        var clientePropio = Guid.Parse(await e.ClienteAsync(m.T, "Cliente propio 1004"));
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO ter_unidad_propietario (id, empresa_id, unidad_id, tercero_id, desde, motivo, creado_en, version) "
            + $"VALUES (UUID_TO_BIN(UUID()), {propia}, {B(unidad)}, {B(clientePropio)}, '2026-01-01', 'Alta ficticia', UTC_TIMESTAMP(3), 1); SET FOREIGN_KEY_CHECKS = 1");

        // Dos ventas pendientes de cobro que no son de la sesión (se capturan con la sesión y se reasignan en la base): una de otra empresa con la misma sucursal y otra de la misma empresa con otra sucursal.
        var deOtraEmpresa = await m.PendienteAsync(m.T.Admin);
        await e.EjecutarAsync($"SET FOREIGN_KEY_CHECKS = 0; UPDATE ven_documento SET empresa_id = {otra} WHERE id = {B(Guid.Parse(deOtraEmpresa))}; SET FOREIGN_KEY_CHECKS = 1");
        var deOtraSucursal = await m.PendienteAsync(m.T.Admin);
        await e.EjecutarAsync($"SET FOREIGN_KEY_CHECKS = 0; UPDATE ven_documento SET sucursal_id = {otraSucursalPropia} WHERE id = {B(Guid.Parse(deOtraSucursal))}; SET FOREIGN_KEY_CHECKS = 1");
        return new Ajenos(cliente, concepto, almacen, almacenSucursal, cotizacion, clientePropio, unidad, deOtraEmpresa, deOtraSucursal);
    }

    private sealed record Foto(long Documentos, long Pagos, long Movimientos, long Eventos, long Bitacora, long Folio);

    private static async Task<Foto> FotoAsync(MarcoDeCobro m) =>
        new(
            await m.E.ContarAsync("ven_documento"),
            await m.E.ContarAsync("pos_pago"),
            await m.E.ContarAsync("inv_movimiento"),
            await m.E.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.%' OR tipo LIKE 'pos.%'"),
            await m.E.ContarAsync("core_bitacora", "entidad IN ('ven_documento', 'pos_pago')"),
            await m.E.FolioSiguienteAsync());

    private static Dictionary<string, object?> Cuerpo(MarcoDeCobro m, bool conPagos, Action<Dictionary<string, object?>, Dictionary<string, object?>>? cambiar = null)
    {
        var documento = EscenarioVentas.NuevoId();
        var linea = new Dictionary<string, object?> { ["lineaId"] = documento, ["conceptoId"] = m.Producto, ["cantidad"] = 1m, ["almacenId"] = null };
        var cuerpo = new Dictionary<string, object?> { ["documentoId"] = documento, ["lineas"] = new[] { linea }, ["totalEsperado"] = 100m };
        if (conPagos)
        {
            cuerpo["pagos"] = new[] { MarcoDeCobro.Pago("efectivo", 100m) };
        }

        cambiar?.Invoke(cuerpo, linea);
        return cuerpo;
    }

    private static readonly (string Nombre, Action<Dictionary<string, object?>, Dictionary<string, object?>, Ajenos, MarcoDeCobro> Aplicar, string Codigo, HttpStatusCode Estado)[] Casos =
    [
        ("C1 cliente", (c, _, a, _) => c["clienteId"] = a.Cliente, "ven.cliente.no_valido", HttpStatusCode.UnprocessableEntity),
        ("C2 concepto", (_, l, a, _) => l["conceptoId"] = a.Concepto, "ven.concepto.no_valido", HttpStatusCode.UnprocessableEntity),
        ("C3a almacén de otra empresa, misma sucursal", (_, l, a, _) => l["almacenId"] = a.AlmacenOtraEmpresa, "core.datos_invalidos", HttpStatusCode.UnprocessableEntity),
        ("C3b almacén de la empresa, otra sucursal", (_, l, a, _) => l["almacenId"] = a.AlmacenOtraSucursal, "core.datos_invalidos", HttpStatusCode.UnprocessableEntity),
        ("C4 cotización", (c, _, a, _) => c["cotizacionId"] = a.Cotizacion, "core.no_existe", HttpStatusCode.NotFound),
        ("C5 unidad", (c, _, a, _) => { c["clienteId"] = a.ClientePropio; c["unidadId"] = a.UnidadAjena; }, "ven.unidad.no_es_del_cliente", HttpStatusCode.UnprocessableEntity),
    ];

    [Fact(Timeout = 600_000)]
    public async Task PS_12_BR_CORE_001_BR_VEN_008_un_identificador_ajeno_en_la_venta_y_en_la_venta_con_cobro_responde_como_un_inexistente_y_no_deja_efectos()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var ajenos = await SembrarAsync(m);

        foreach (var (ruta, token, conPagos) in new[] { ("/api/v1/ven/documentos", m.T.Admin, false), ("/api/v1/pos/ventas", m.Cajero, true) })
        {
            foreach (var (nombre, aplicar, codigo, estado) in Casos)
            {
                var antes = await FotoAsync(m);
                var r = await e.ConClaveAsync(HttpMethod.Post, ruta, token, Cuerpo(m, conPagos, (c, l) => aplicar(c, l, ajenos, m)), null);

                Assert.True((r.Estado, r.Codigo) == (estado, codigo), $"{ruta} {nombre}: {(int)r.Estado} {r.Codigo} {r.Texto}");
                Assert.DoesNotContain(MarcaAjena, r.Texto, StringComparison.Ordinal);
                Assert.True(antes == await FotoAsync(m), $"{ruta} {nombre}: dejó efectos");
            }

            // El mismo rechazo que un identificador que no existe en ninguna empresa: el ajeno no se distingue.
            foreach (var (nombre, aplicar, _, _) in Casos)
            {
                var fantasma = ajenos with { Cliente = Guid.NewGuid(), Concepto = Guid.NewGuid(), AlmacenOtraEmpresa = Guid.NewGuid(), AlmacenOtraSucursal = Guid.NewGuid(), Cotizacion = Guid.NewGuid(), UnidadAjena = Guid.NewGuid() };
                var ajeno = await e.ConClaveAsync(HttpMethod.Post, ruta, token, Cuerpo(m, conPagos, (c, l) => aplicar(c, l, ajenos, m)), null);
                var inexistente = await e.ConClaveAsync(HttpMethod.Post, ruta, token, Cuerpo(m, conPagos, (c, l) => aplicar(c, l, fantasma, m)), null);
                Assert.True((ajeno.Estado, ajeno.Codigo) == (inexistente.Estado, inexistente.Codigo), $"{ruta} {nombre}: distinguible");
            }

            // Control positivo: la misma petición con identificadores propios se confirma.
            var propia = await e.ConClaveAsync(HttpMethod.Post, ruta, token, Cuerpo(m, conPagos), null);
            Assert.True(propia.Estado == HttpStatusCode.Created, $"{ruta} control: {propia.Texto}");
        }
    }

    [Fact(Timeout = 600_000)]
    public async Task PS_12_BR_CORE_001_el_cobro_de_un_documento_de_otra_empresa_responde_como_un_inexistente_y_no_deja_pagos_ni_efectos()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var propio = await m.PendienteAsync(m.T.Admin);
        var ajenos = await SembrarAsync(m);
        var antes = await FotoAsync(m);

        var inexistente = await m.CobrarAsync(m.Cajero, EscenarioVentas.NuevoId(), [MarcoDeCobro.Pago("efectivo", 100m)]);
        foreach (var (nombre, documento) in new[] { ("C6a documento de otra empresa, misma sucursal", ajenos.DocumentoOtraEmpresa), ("C6b documento de la empresa, otra sucursal", ajenos.DocumentoOtraSucursal) })
        {
            var ajeno = await m.CobrarAsync(m.Cajero, documento, [MarcoDeCobro.Pago("efectivo", 100m)]);

            Assert.True((ajeno.Estado, ajeno.Codigo) == (HttpStatusCode.NotFound, "core.no_existe"), $"{nombre}: {(int)ajeno.Estado} {ajeno.Codigo} {ajeno.Texto}");
            Assert.True((ajeno.Estado, ajeno.Codigo) == (inexistente.Estado, inexistente.Codigo), $"{nombre}: distinguible de un inexistente");
            Assert.DoesNotContain(MarcaAjena, ajeno.Texto, StringComparison.Ordinal);
            Assert.True(antes == await FotoAsync(m), $"{nombre}: dejó efectos");
            Assert.Equal(0, await e.ContarAsync("pos_pago", $"pagado_id = {B(Guid.Parse(documento))}"));
        }

        // Control positivo: el documento propio sí se cobra.
        var bien = await m.CobrarAsync(m.Cajero, propio, [MarcoDeCobro.Pago("efectivo", 100m)]);
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
    }
}
