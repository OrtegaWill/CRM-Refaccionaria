using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-040 criterios 4 (última pieza y ventas cruzadas), 5 (crédito a la vez) y 7 (si algo falla en cualquier paso no queda nada), sobre <c>POST /ven/documentos</c>.
/// FIN todavía no existe: el crédito se prueba con <see cref="CreditoDePrueba"/>, que bloquea su línea dentro de la transacción de la venta. Datos ficticios.
/// </summary>
public sealed class ConcurrenciaYAtomicidadDeVentaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task Criterio_4_treinta_ventas_a_la_vez_por_la_ultima_pieza_pasa_una_y_las_demas_reciben_BR_VEN_003_solo_de_esa_linea()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var ultima = await e.ProductoAsync(t, "ULT-1", 100m, existencia: 1m);
        var abundante = await e.ProductoAsync(t, "ABU-1", 10m, existencia: 500m);

        // Cada venta lleva la última pieza y otro producto que sí alcanza: la que pierde no debe guardar ninguna de sus líneas.
        var ventas = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ =>
        {
            LineaDePrueba[] lineas = [new(abundante, 2m), new(ultima, 1m)];
            return e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), lineas, 120m).ContinueWith(r => (Respuesta: r.Result, Lineas: lineas), TaskScheduler.Default);
        }));

        Assert.Equal(1, ventas.Count(v => v.Respuesta.Estado == HttpStatusCode.Created));
        Assert.All(ventas.Where(v => v.Respuesta.Estado != HttpStatusCode.Created), v =>
        {
            Assert.True(v.Respuesta.Estado == HttpStatusCode.UnprocessableEntity, v.Respuesta.Texto);
            Assert.Equal("BR-VEN-003", v.Respuesta.Codigo);
            var faltante = Assert.Single(v.Respuesta.Cuerpo.GetProperty("lineas").EnumerateArray());
            Assert.Equal((v.Lineas[1].Id, ultima, 1m, 0m, t.Almacen), (
                faltante.GetProperty("lineaId").GetString(), faltante.GetProperty("conceptoId").GetString(), faltante.GetProperty("solicitada").GetDecimal(), faltante.GetProperty("disponible").GetDecimal(),
                faltante.GetProperty("almacenId").GetString()));
        });
        Assert.Equal(0m, await e.ExistenciaAsync(ultima, t.Almacen));
        Assert.Equal(498m, await e.ExistenciaAsync(abundante, t.Almacen));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
        Assert.Equal(2, await e.ContarAsync("ven_documento_linea"));
        Assert.Equal(2, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.confirmado'"));
        Assert.Equal(2L, await e.FolioSiguienteAsync());
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_4_ventas_con_productos_en_orden_cruzado_no_se_bloquean()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var uno = await e.ProductoAsync(t, "CRU-1", 10m, existencia: 500m);
        var dos = await e.ProductoAsync(t, "CRU-2", 20m, existencia: 500m);

        var ventas = await Task.WhenAll(Enumerable.Range(0, 30).Select(i => i % 2 == 0
            ? e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(uno, 1m), new(dos, 1m)], 30m)
            : e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(dos, 1m), new(uno, 1m)], 30m)));

        // Ninguna se revierte por un interbloqueo (que saldría como 409 reintentable o como 500): todas se confirman, con folios consecutivos.
        Assert.All(ventas, v => Assert.True(v.Estado == HttpStatusCode.Created, v.Texto));
        Assert.Equal(30, ventas.Select(v => v.Propiedad("folio")).Distinct().Count());
        Assert.Equal(31L, await e.FolioSiguienteAsync());
        Assert.Equal(470m, await e.ExistenciaAsync(uno, t.Almacen));
        Assert.Equal(470m, await e.ExistenciaAsync(dos, t.Almacen));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT MIN(folio_numero) FROM ven_documento"));
        Assert.Equal(30, await e.ConsultarEscalarAsync<long>("SELECT MAX(folio_numero) FROM ven_documento"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    /// <summary>
    /// Pendiente de IT-036 (DEC-139 punto 1). Hoy INV publica su evento dentro de la salida y retiene el contador de la bandeja hasta el final; una venta de solo servicios toma
    /// primero el folio y después ese contador: los dos órdenes se cruzan y MySQL revierte una. IT-036 escribe los eventos al final de la operación; al integrarla, esta prueba
    /// se activa quitando <c>Skip</c>. VEN no reintenta por su cuenta ni cambia su orden (el folio va casi al final, SPEC-VEN-001 §6.1).
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task Criterio_4_ventas_de_piezas_contra_ventas_de_solo_servicios_no_se_bloquean()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var uno = await e.ProductoAsync(t, "CRU-1", 10m, existencia: 500m);
        var dos = await e.ProductoAsync(t, "CRU-2", 20m, existencia: 500m);
        var servicio = await e.ProductoAsync(t, "CRU-S", 50m, tipo: "servicio");

        var ventas = await Task.WhenAll(Enumerable.Range(0, 36).Select(i => (i % 3) switch
        {
            0 => e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(uno, 1m), new(dos, 1m)], 30m),
            1 => e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(dos, 1m), new(uno, 1m)], 30m),
            _ => e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(servicio, 1m)], 50m),
        }));

        Assert.All(ventas, v => Assert.True(v.Estado == HttpStatusCode.Created, v.Texto));
        Assert.Equal(36, ventas.Select(v => v.Propiedad("folio")).Distinct().Count());
        Assert.Equal(37L, await e.FolioSiguienteAsync());
        Assert.Equal(36, await e.ContarAsync("ven_documento"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_5_dos_ventas_a_credito_a_la_vez_sobre_el_mismo_limite_no_lo_rebasan()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, conFinanzas: true);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "CRE-1", 600m, existencia: 50m);
        var cliente = await e.ClienteAsync(t, "Flotilla Ficticia del Valle");
        await e.EjecutarAsync(CreditoDePrueba.Tablas);
        await e.EjecutarAsync($"INSERT INTO prueba_fin_linea (tercero_id, limite, saldo) VALUES (UUID_TO_BIN('{cliente}'), 1000, 0)");
        var documentos = Enumerable.Range(0, 6).Select(_ => (Id: EscenarioVentas.NuevoId(), Lineas: new LineaDePrueba[] { new(producto, 1m) })).ToList();

        var ventas = await Task.WhenAll(documentos.Select(d => e.VenderAsync(t.Admin, d.Id, d.Lineas, 600m, cliente, aCredito: true)));

        // Límite 1000 y ventas de 600: cabe una. Las demás piden la autorización de crédito y no guardan nada.
        var confirmada = Assert.Single(ventas, v => v.Estado == HttpStatusCode.Created);
        Assert.All(ventas.Where(v => v != confirmada), v =>
        {
            Assert.True(v.Estado == HttpStatusCode.PreconditionRequired, v.Texto);
            Assert.Equal(("fin.credito.autorizar_excedente", 600m, 400m, "importe"), (v.Propiedad("accion"), v.Cuerpo.GetProperty("valorSolicitado").GetDecimal(), v.Cuerpo.GetProperty("limiteUsuario").GetDecimal(), v.Propiedad("unidad")));
        });
        Assert.Equal(600m, await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM prueba_fin_linea"));
        Assert.Equal(1, await e.ContarAsync("prueba_fin_documento", "folio = 'S1V-000001'"));
        Assert.Equal(49m, await e.ExistenciaAsync(producto, t.Almacen));
        Assert.Equal(2L, await e.FolioSiguienteAsync());
        Assert.Equal((true, 600m, 0m), (confirmada.Cuerpo.GetProperty("aCredito").GetBoolean(), confirmada.Cuerpo.GetProperty("importeACredito").GetDecimal(), confirmada.Cuerpo.GetProperty("saldoPorPagar").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("ven_documento", "a_credito = 1 AND importe_a_credito = 600 AND saldo_por_pagar = 0 AND importe_pagado = 0"));

        // Nació sin saldo: «pagado» va inmediatamente después de «confirmado», con su misma versión, sin causa y cubierto con crédito.
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ven.documento.%'"));
        var pagado = JsonElement.Parse(await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'ven.documento.pagado'"));
        Assert.Equal((true, JsonValueKind.Null, 1, 0m, 600m), (
            pagado.GetProperty("cubiertoConCredito").GetBoolean(), pagado.GetProperty("causa").ValueKind, pagado.GetProperty("version").GetInt32(), pagado.GetProperty("saldoPorPagar").GetDecimal(),
            pagado.GetProperty("importeACredito").GetDecimal()));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>(
            "SELECT (SELECT secuencia FROM syn_bandeja_salida WHERE tipo = 'ven.documento.pagado') - (SELECT secuencia FROM syn_bandeja_salida WHERE tipo = 'ven.documento.confirmado')"));

        // Con la autorización aprobada, la venta que pasaba del límite se confirma.
        var pendiente = ventas.First(v => v != confirmada);
        var documento = documentos[Array.IndexOf(ventas, pendiente)];
        await e.AprobarAsync(t, pendiente.Propiedad("solicitudId")!);
        var autorizada = await e.VenderAsync(t.Admin, documento.Id, documento.Lineas, 600m, cliente, aCredito: true, autorizacionCreditoId: pendiente.Propiedad("solicitudId"));
        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        Assert.Equal(1200m, await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM prueba_fin_linea"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"autorizacion_credito_id = UUID_TO_BIN('{pendiente.Propiedad("solicitudId")}')"));

        // Al público en general no se le da crédito.
        var publico = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)], 600m, aCredito: true);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.credito.cliente_no_identificado"), (publico.Estado, publico.Codigo));
        Assert.Equal(2, await e.ContarAsync("ven_documento"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_04_Criterio_7_si_algo_falla_en_cualquier_paso_no_queda_movimiento_ni_folio_ni_autorizacion_usada_ni_evento()
    {
        var fallas = new Fallas();
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas, conFinanzas: true);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "ATO-1", 100m, existencia: 10m);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio a Crédito");
        await e.EjecutarAsync(CreditoDePrueba.Tablas);
        await e.EjecutarAsync($"INSERT INTO prueba_fin_linea (tercero_id, limite, saldo) VALUES (UUID_TO_BIN('{cliente}'), 5000, 0)");

        // Una venta que pasa por todo: descuento a mano con autorización, salida de inventario, crédito, folio, documento, bitácora y eventos.
        LineaDePrueba[] lineas = [new(producto, 2m, DescuentoManual: 10m)];
        var documentoId = EscenarioVentas.NuevoId();
        var requiere = await e.VenderAsync(t.Admin, documentoId, lineas, 180m, cliente, aCredito: true);
        Assert.True(requiere.Estado == HttpStatusCode.PreconditionRequired, requiere.Texto);
        var autorizacion = requiere.Propiedad("solicitudId")!;
        await e.AprobarAsync(t, autorizacion);
        var eventosAntes = await e.ContarAsync("syn_bandeja_salida");
        var movimientosAntes = await e.ContarAsync("inv_movimiento");
        var bitacoraAntes = await e.ContarAsync("core_bitacora");

        async Task NoQuedaNadaAsync(string paso)
        {
            Assert.True(await e.ContarAsync("ven_documento") == 0, paso);
            Assert.True(await e.ContarAsync("ven_documento_linea") == 0, paso);
            Assert.True(await e.ContarAsync("ven_documento_linea_impuesto") == 0, paso);
            Assert.True(await e.ContarAsync("ven_documento_linea_autorizacion") == 0, paso);
            Assert.True(await e.ContarAsync("inv_movimiento") == movimientosAntes, paso);
            Assert.True(await e.ExistenciaAsync(producto, t.Almacen) == 10m, paso);
            Assert.True(await e.FolioSiguienteAsync() == 1L, paso);
            Assert.True(await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'aprobada' AND usada_en IS NULL") == 1, paso);
            Assert.True(await e.ContarAsync("syn_bandeja_salida") == eventosAntes, paso);
            Assert.True(await e.ContarAsync("core_bitacora") == bitacoraAntes, paso);
            Assert.True(await e.ContarAsync("prueba_fin_documento") == 0, paso);
            Assert.True(await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM prueba_fin_linea") == 0m, paso);
            Assert.True(await e.ContarAsync("core_idempotencia", "estado_http BETWEEN 200 AND 299 AND ruta LIKE '%/ven/documentos'") == 0, paso);
        }

        foreach (var paso in new[] { "inv", "fin", "folio", "folio-rechazado", "bitacora", "evento" })
        {
            fallas.Paso = paso;
            fallas.Limpiar();

            var fallida = await e.VenderAsync(t.Admin, documentoId, lineas, 180m, cliente, aCredito: true, autorizacionId: autorizacion, clave: "atomica-" + paso);

            Assert.True(fallida.Estado == (paso == "folio-rechazado" ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.InternalServerError), paso + ": " + fallida.Texto);
            Assert.Contains(paso == "folio-rechazado" ? "folio" : paso == "evento" ? "evento:ven.documento.confirmado" : paso, fallas.Llamadas);
            await NoQuedaNadaAsync(paso);
        }

        // Sin falla, la misma venta se confirma con la misma autorización, que ahora sí queda usada.
        fallas.Paso = null;
        fallas.Limpiar();
        var confirmada = await e.VenderAsync(t.Admin, documentoId, lineas, 180m, cliente, aCredito: true, autorizacionId: autorizacion, clave: "atomica-final");
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);
        Assert.Equal("S1V-000001", confirmada.Propiedad("folio"));
        Assert.Equal(1, await e.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'usada'"));
        Assert.Equal(8m, await e.ExistenciaAsync(producto, t.Almacen));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea_autorizacion", $"autorizacion_id = UUID_TO_BIN('{autorizacion}') AND excepcion = 'descuento'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'ven_documento' AND accion = 'excepcion_autorizada' AND autorizacion_id = UUID_TO_BIN('{autorizacion}')"));

        // El orden de los efectos es el orden de bloqueo común: INV, FIN, folio, y al final bitácora y eventos.
        var orden = fallas.Llamadas.ToList();
        Assert.Equal(["inv", "fin", "folio"], orden.Take(3));
        Assert.Equal(["evento:ven.documento.confirmado", "evento:ven.documento.pagado"], orden.Where(x => x.StartsWith("evento:", StringComparison.Ordinal)));
        Assert.True(orden.IndexOf("bitacora") > orden.IndexOf("folio"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_006_una_venta_que_no_pasa_sus_validaciones_nunca_toca_el_folio_ni_el_inventario()
    {
        var fallas = new Fallas();
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas, conFinanzas: true);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "FOL-1", 100m, existencia: 2m);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio sin Línea");
        await e.EjecutarAsync(CreditoDePrueba.Tablas);
        fallas.Limpiar();

        var desactualizada = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)], 99.99m);
        var sinExistencia = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 3m)], 300m);
        var conAutorizacion = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m, DescuentoManual: 50m)], 50m);
        var sinLineas = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [], 0m);
        var negativa = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 3m, Faltante: "autorizarNegativo")], 300m);

        Assert.Equal("ven.calculo.desactualizado", desactualizada.Codigo);
        Assert.Equal("BR-VEN-003", sinExistencia.Codigo);
        Assert.Equal(HttpStatusCode.PreconditionRequired, conAutorizacion.Estado);
        Assert.Equal("ven.documento.sin_lineas", sinLineas.Codigo);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-INV-006"), (negativa.Estado, negativa.Codigo)); // el parámetro está apagado: no se ofrece autorización
        Assert.DoesNotContain("folio", fallas.Llamadas);
        Assert.DoesNotContain("inv", fallas.Llamadas);

        // El crédito se valida después de la salida y antes del folio: un cliente sin línea no consume folio, y la salida se revierte con todo lo demás.
        var sinLinea = await e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)], 100m, cliente, aCredito: true);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fin.credito.sin_linea"), (sinLinea.Estado, sinLinea.Codigo));
        Assert.Equal(["inv", "fin"], fallas.Llamadas);
        Assert.Equal(1L, await e.FolioSiguienteAsync());
        Assert.Equal(2m, await e.ExistenciaAsync(producto, t.Almacen));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_1_dos_peticiones_a_la_vez_con_el_mismo_documentoId_y_contenido_devuelven_la_misma_venta_y_con_otro_contenido_una_pasa_y_la_otra_409()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "REP-1", 100m, existencia: 500m);

        // Varios documentos a la vez, cada uno repetido: el choque en la llave del documento ocurre en alguno aunque otro se adelante.
        var iguales = Enumerable.Range(0, 8).Select(_ => (Id: EscenarioVentas.NuevoId(), Lineas: new LineaDePrueba[] { new(producto, 1m) })).ToList();
        var respuestas = await Task.WhenAll(iguales.SelectMany(d => new[] { d, d }).Select(d => e.VenderAsync(t.Admin, d.Id, d.Lineas, 100m)));
        Assert.All(respuestas, r => Assert.True(r.Estado == HttpStatusCode.Created, r.Texto));
        for (var i = 0; i < iguales.Count; i++)
        {
            Assert.Equal(respuestas[2 * i].Propiedad("folio"), respuestas[(2 * i) + 1].Propiedad("folio"));
        }

        Assert.Equal(8, await e.ContarAsync("ven_documento"));
        Assert.Equal(8, await e.ContarAsync("ven_documento_linea"));
        Assert.Equal(8, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT MIN(folio_numero) FROM ven_documento"));
        Assert.Equal(8, await e.ConsultarEscalarAsync<long>("SELECT MAX(folio_numero) FROM ven_documento"));
        Assert.Equal(9L, await e.FolioSiguienteAsync());
        Assert.Equal(492m, await e.ExistenciaAsync(producto, t.Almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // Mismo documentoId con otro contenido: una confirma y la otra recibe 409, sin segundo folio ni segunda salida.
        var distintos = Enumerable.Range(0, 8).Select(_ => EscenarioVentas.NuevoId()).ToList();
        var cruzadas = await Task.WhenAll(distintos.SelectMany(id => new[] { (Id: id, Cantidad: 1m), (Id: id, Cantidad: 2m) }).Select(d => e.VenderAsync(t.Admin, d.Id, [new(producto, d.Cantidad)], d.Cantidad * 100m)));
        Assert.Equal(8, cruzadas.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.All(cruzadas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal((HttpStatusCode.Conflict, "ven.documento.ya_confirmado"), (r.Estado, r.Codigo)));
        Assert.Equal(16, await e.ContarAsync("ven_documento"));
        Assert.Equal(16, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(17L, await e.FolioSiguienteAsync());
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
