using System.Net;
using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>Caja y ventas del historial: ventas de contado, con varios métodos y a crédito; devoluciones, cancelaciones, abonos, arqueo, retiros y corte.</summary>
public static class OperacionesDeCaja
{
    /// <summary>
    /// Una venta por <c>POST /pos/ventas</c>. Solo productos con existencia en el almacén de venta (BR-INV-006). El total lo da
    /// <c>/ven/precios/calcular</c> y viaja como <c>totalEsperado</c>. A crédito: un renglón barato, sin pagos (la CxC nace en VEN).
    /// </summary>
    public static async Task VenderAsync(Jornada j, TurnoDelDia turno, string paso, Guid? clienteACredito)
    {
        var e = j.E;
        var renglones = clienteACredito is null ? 1 + j.Azar.Next(3) : 1;
        var lineas = new List<(Guid LineaId, Guid ConceptoId, decimal Cantidad)>();
        for (var i = 0; i < renglones; i++)
        {
            // A crédito se elige entre los de hasta 3,000 con existencia: con precios de vehículo pesado (IT-588) un sorteo
            // sobre todo el catálogo dejaba días sin venta a crédito.
            var candidatos = clienteACredito is null ? e.Activos : [.. e.Activos.Where(a => a.PrecioMostrador <= 3000m && e.De(a.Id, e.Piso) >= 1m)];
            if (candidatos.Count == 0)
            {
                continue;
            }

            var p = candidatos[j.Azar.Next(candidatos.Count)];
            var cantidad = clienteACredito is null ? 1m + j.Azar.Next(2) : 1m;
            if (lineas.Any(l => l.ConceptoId == p.Id) || e.De(p.Id, e.Piso) < cantidad || (clienteACredito is not null && p.PrecioMostrador > 3000m))
            {
                continue;
            }

            e.Mover(p.Id, e.Piso, -cantidad);
            lineas.Add((j.Id($"{paso}.l{i}"), p.Id, cantidad));
        }

        var forma = j.Azar.Next(3);
        if (lineas.Count == 0)
        {
            return;
        }

        var documentoId = j.Id(paso);
        var pagoEfectivo = j.Id(paso + ".p2");
        var soloEfectivo = clienteACredito is null && forma != 0;
        j.Ventas.Add(new VentaDelDia(documentoId, turno.Caja, soloEfectivo, pagoEfectivo, lineas));
        j.C.Contar(clienteACredito is null ? "historial.ventas" : "historial.ventas_credito");
        if (clienteACredito is { } cliente)
        {
            e.ClientesConDeuda.Add(cliente);
        }

        if (!j.Actuar)
        {
            return;
        }

        var cuerpoLineas = lineas.Select(l => new { lineaId = l.LineaId, conceptoId = l.ConceptoId, cantidad = l.Cantidad }).ToList();
        var calculo = await j.C.Api.EnviarAsync(
            HttpMethod.Post, paso + ".calcular", "/ven/precios/calcular", new { clienteId = clienteACredito, lineas = cuerpoLineas, incluirExistencia = false }, await Personal.SesionAsync(j.C, turno.Persona, paso));
        var total = Historia.Numero(calculo.Cuerpo, "totales", "total") is var t && t > 0 ? t : Historia.Numero(calculo.Cuerpo, "total");
        if (clienteACredito is not null)
        {
            // Sobre el disponible o con saldo vencido, FIN pide autorización (428 fin.credito.autorizar_excedente): la da el administrador.
            await Personal.ConAutorizacionAsync(j.C, turno.Persona, e.Personal[Generador.AdminNombreAcceso], paso, "/pos/ventas", ids => new
            {
                documentoId,
                clienteId = clienteACredito,
                lineas = cuerpoLineas,
                totalEsperado = total,
                aCredito = true,
                autorizacionCreditoId = ids.Count > 0 ? ids[^1] : (Guid?)null,
            }, DatosDeLaDemo.Actual.Texto("textos.credito"));
            return;
        }

        object[] pagos;
        if (!soloEfectivo && total > 1m)
        {
            // Varios métodos de pago: parte con tarjeta (con referencia sin número de tarjeta, BR-POS-002) y el resto en efectivo exacto.
            var tarjeta = Math.Round(total / 2, 2, MidpointRounding.AwayFromZero);
            pagos =
            [
                new { pagoId = j.Id(paso + ".p1"), formaPagoId = "tarjeta", importe = tarjeta, referencia = "AUT-" + paso[^4..] },
                new { pagoId = pagoEfectivo, formaPagoId = "efectivo", importe = total - tarjeta },
            ];
            turno.Tarjeta += tarjeta;
        }
        else
        {
            // Efectivo redondeado a la siguiente decena: el servidor da el cambio.
            pagos = [new { pagoId = pagoEfectivo, formaPagoId = "efectivo", importe = Math.Ceiling(total / 10m) * 10m }];
        }

        turno.Efectivo += soloEfectivo || total <= 1m ? total : total - Math.Round(total / 2, 2, MidpointRounding.AwayFromZero);
        await Personal.PostAsync(j.C, turno.Persona, paso, "/pos/ventas", new { documentoId, lineas = cuerpoLineas, totalEsperado = total, pagos });
    }

    /// <summary>
    /// A media jornada: arqueo de la caja 1; una devolución (días pares; total cada diez días) o una cancelación (días nones) de una venta de
    /// contado de la caja 1 con autorización del gerente; abonos de clientes con crédito; retiro del gerente cuando opera la caja 2.
    /// </summary>
    public static async Task CorreccionesYMovimientosAsync(Jornada j)
    {
        var e = j.E;
        var c1 = j.Turnos[0];
        var gerente = e.Personal["demo.gerente"];
        var p = $"his.{j.Dia:D3}";
        if (j.Actuar)
        {
            var declarado = new List<object> { new { formaPagoId = "efectivo", importe = c1.Efectivo } };
            if (c1.Tarjeta > 0)
            {
                declarado.Add(new { formaPagoId = "tarjeta", importe = c1.Tarjeta });
            }

            await Personal.PostAsync(j.C, c1.Persona, p + ".arqueo", $"/pos/turnos/{c1.Id}/arqueo", new { arqueoId = j.Id(p + ".arqueo"), declarado });
        }

        j.C.Contar("historial.arqueos");

        // IT-719: los días del flujo de saldo a favor la devolución del día es la de la venta a crédito (OperacionesDeCredito): no se agrega otra.
        if (!OperacionesDeCredito.HayFlujoDeSaldoFavor(j.Dia) && j.Ventas.FirstOrDefault(v => v.Caja == "C1" && v.SoloEfectivo) is { } venta)
        {
            if (j.Dia % 2 == 0)
            {
                var total = j.Dia % 10 == 0;
                var lineas = total ? venta.Lineas : [(venta.Lineas[0].LineaId, venta.Lineas[0].ConceptoId, 1m)];
                await DevolverAsync(j, c1, gerente, venta, lineas, p + ".devolucion");
            }
            else
            {
                await CancelarAsync(j, c1, gerente, venta, p + ".cancelacion");
            }
        }

        if (j.Dia % 3 == 1 && e.ClientesConDeuda.Count > 0)
        {
            var cliente = e.ClientesConDeuda.ElementAt(j.Dia / 3 % e.ClientesConDeuda.Count);
            if (j.Actuar)
            {
                await Personal.PostAsync(j.C, c1.Persona, p + ".abono", "/pos/cobros", new
                {
                    documentoTipo = "fin.abono",
                    documentoId = j.Id(p + ".abono"),
                    pagos = new[] { new { pagoId = j.Id(p + ".abono.p1"), formaPagoId = "efectivo", importe = Historia.Abono } },
                    abono = new { terceroId = cliente, excedente = "saldoFavor", observaciones = DatosDeLaDemo.Actual.Texto("textos.abono") },
                });
                c1.Efectivo += Historia.Abono;
            }

            j.C.Contar("historial.abonos");
        }

        if (j.Turnos[1].Persona == gerente)
        {
            var c2 = j.Turnos[1];
            if (j.Actuar && c2.Efectivo >= Historia.Retiro + 100m)
            {
                await Personal.PostAsync(j.C, gerente, p + ".retiro", $"/pos/turnos/{c2.Id}/movimientos", new
                {
                    movimientoId = j.Id(p + ".retiro"),
                    tipo = "retiro",
                    importe = Historia.Retiro,
                    motivoId = e.MotivoPorTipo["movimientoCaja"],
                    observaciones = DatosDeLaDemo.Actual.Texto("textos.retiro"),
                });
                c2.Efectivo -= Historia.Retiro;
            }

            j.C.Contar("historial.retiros");
        }
    }

    private static async Task DevolverAsync(Jornada j, TurnoDelDia turno, Persona autoriza, VentaDelDia venta, IReadOnlyList<(Guid LineaId, Guid ConceptoId, decimal Cantidad)> lineas, string paso)
    {
        foreach (var l in lineas)
        {
            j.E.Mover(l.ConceptoId, j.E.Piso, l.Cantidad);
        }

        j.C.Contar("historial.devoluciones");
        if (!j.Actuar)
        {
            return;
        }

        var cuerpoLineas = lineas.Select(l => new { lineaId = l.LineaId, cantidad = l.Cantidad, destino = "vendible", almacenId = j.E.Piso }).ToList();
        var calculo = await j.C.Api.EnviarAsync(
            HttpMethod.Post, paso + ".calcular", "/ven/devoluciones/calcular", new { documentoId = venta.DocumentoId, lineas = cuerpoLineas, resolucion = "reembolso" }, await Personal.SesionAsync(j.C, turno.Persona, paso));
        var importe = Historia.Numero(calculo.Cuerpo, "desglose", "aPagosDeCaja");
        var version = calculo.Cuerpo!.Value.Version();
        await Personal.ConAutorizacionAsync(j.C, turno.Persona, autoriza, paso, "/pos/reembolsos", ids => new
        {
            tipo = "devolucion",
            operacionId = j.Id(paso),
            documentoId = venta.DocumentoId,
            motivoId = j.E.MotivoPorTipo["devolucionVenta"],
            lineas = cuerpoLineas,
            version,
            reembolsos = new[] { new { pagoId = j.Id(paso + ".r1"), compensaAPagoId = venta.PagoEfectivoId, formaPagoId = "efectivo", importe } },
            autorizacionIds = ids,
        }, DatosDeLaDemo.Actual.Texto("textos.devolucion"));
        turno.Efectivo -= importe;
    }

    private static async Task CancelarAsync(Jornada j, TurnoDelDia turno, Persona autoriza, VentaDelDia venta, string paso)
    {
        foreach (var l in venta.Lineas)
        {
            j.E.Mover(l.ConceptoId, j.E.Piso, l.Cantidad);
        }

        j.C.Contar("historial.cancelaciones");
        if (!j.Actuar)
        {
            return;
        }

        var documento = await Personal.GetAsync(j.C, turno.Persona, paso + ".documento", $"/ven/documentos/{venta.DocumentoId}");
        var pagos = await Personal.GetAsync(j.C, turno.Persona, paso + ".pagos", $"/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId={venta.DocumentoId}");
        var filas = Historia.Filas(pagos.Cuerpo) is { Count: > 0 } f ? f : Historia.Filas(pagos.Cuerpo, "pagos");
        var importe = filas.Where(x => x.IdDe("pagoId") == venta.PagoEfectivoId).Select(x => Historia.Numero(x, "reembolsable")).FirstOrDefault();
        await Personal.ConAutorizacionAsync(j.C, turno.Persona, autoriza, paso, "/pos/reembolsos", ids => new
        {
            tipo = "cancelacion",
            operacionId = j.Id(paso),
            documentoId = venta.DocumentoId,
            motivoId = j.E.MotivoPorTipo["cancelacionVenta"],
            version = documento.Cuerpo!.Value.Version(),
            reembolsos = new[] { new { pagoId = j.Id(paso + ".r1"), compensaAPagoId = venta.PagoEfectivoId, formaPagoId = "efectivo", importe } },
            autorizacionIds = ids,
        }, DatosDeLaDemo.Actual.Texto("textos.cancelacion"));
        turno.Efectivo -= importe;
    }

    /// <summary>
    /// El corte de cada turno con lo esperado. Cada quince días (desde el día 5) la caja 1 declara un faltante fuera de tolerancia: 428 reservado y
    /// el gerente lo autoriza con motivo (diferencia autorizada). Un turno ya cerrado (reanudación) no se repite.
    /// </summary>
    /// <summary>
    /// m2: la única diferencia de corte que se autoriza es la del plan (el faltante DEMO de la caja 1): la solicitud es de
    /// <c>pos.corte.autorizar_diferencia</c> y su valor es exactamente el faltante. Cualquier otra diferencia hace fallar la corrida.
    /// </summary>
    public static bool DiferenciaPrevista(bool faltante, JsonElement solicitud) =>
        faltante
        && solicitud.ValueKind == JsonValueKind.Object
        && solicitud.TryGetProperty("accion", out var accion) && accion.ValueKind == JsonValueKind.String && accion.GetString() == "pos.corte.autorizar_diferencia"
        && Historia.Numero(solicitud, "valorSolicitado") == Historia.Faltante;

    public static async Task CortarAsync(Jornada j, TurnoDelDia t)
    {
        j.C.Contar("historial.cortes");
        var paso = $"his.{j.Dia:D3}.corte.{t.Caja}";
        var faltante = t.Caja == "C1" && j.Dia % 15 == 5;
        if (faltante)
        {
            j.C.Contar("historial.cortes_con_diferencia");
        }

        if (!j.Actuar)
        {
            return;
        }

        var actual = await Personal.GetAsync(j.C, t.Persona, paso + ".turno", $"/pos/turnos/{t.Id}");
        if (actual.TextoDe("estado") == "cerrado")
        {
            return;
        }

        var declarado = new List<object> { new { formaPagoId = "efectivo", importe = t.Efectivo - (faltante ? Historia.Faltante : 0m) } };
        if (t.Tarjeta > 0)
        {
            declarado.Add(new { formaPagoId = "tarjeta", importe = t.Tarjeta });
        }

        var version = actual.Cuerpo!.Value.Version();
        var r = await Personal.ConAutorizacionAsync(j.C, t.Persona, j.E.Personal["demo.gerente"], paso, $"/pos/turnos/{t.Id}/corte", ids => new
        {
            corteId = j.Id(paso),
            declarado,
            version,
            observaciones = faltante ? DatosDeLaDemo.Actual.Texto("textos.faltante") : null,
            autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null,
        }, DatosDeLaDemo.Actual.Texto("textos.faltanteRevisado"), prevista: solicitud => DiferenciaPrevista(faltante, solicitud));
        if (r.Estado != HttpStatusCode.Created && r.Estado != HttpStatusCode.OK)
        {
            throw new FallaDeRutaException(paso, "corte", r.Estado, r.CodigoDeError);
        }
    }
}
