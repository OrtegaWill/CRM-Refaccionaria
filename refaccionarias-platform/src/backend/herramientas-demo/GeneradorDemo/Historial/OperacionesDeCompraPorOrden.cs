namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// IT-595 (DEC-270, SPEC-COM-002 §5.1 a §5.3): el ciclo de compra por orden. Cada cuarto día (días 0, 4, 8…) el administrador registra una
/// requisición (solo él tiene <c>com.requisicion.registrar</c>), el comprador captura dos cotizaciones de proveedor (la segunda más cara, para la
/// comparación), arma la orden con la más barata y la confirma: sin <c>com.compra.autorizar</c> pide autorización (428) y la da el administrador.
/// Al enviarla, el servidor crea la compra; la recepción es la de E1 (<see cref="OperacionesDeAlmacen.RecibirAsync"/>): en las órdenes nones la
/// mitad y el resto dos días después. Los días 3, 11, 19… el comprador rechaza una requisición. Nada mueve inventario salvo la recepción.
/// </summary>
public static class OperacionesDeCompraPorOrden
{
    /// <summary>Las compras de órdenes se numeran desde aquí en el plan (pasos y folio del proveedor), aparte de las compras directas.</summary>
    public const int PrimerNumero = 500;
    private const decimal CantidadOrdenada = 4m;

    public static async Task DelDiaAsync(Jornada j)
    {
        var e = j.E;
        if (e.Proveedores.Count == 0 || e.Activos.Count < 2)
        {
            return;
        }

        if (j.Dia % 4 == 0)
        {
            await OrdenarAsync(j);
        }

        if (j.Dia % 8 == 3)
        {
            await RechazarRequisicionAsync(j);
        }
    }

    /// <summary>La compra que creó el envío de la orden: su identificador y los de sus líneas (mismo orden que las de la orden). Solo lectura.</summary>
    internal static async Task ResolverCompraAsync(Jornada j, CompraDelPlan compra, Guid ordenId, string paso)
    {
        var comprador = j.E.Personal["demo.comprador"];
        var orden = await Personal.GetAsync(j.C, comprador, paso + ".orden", $"/com/ordenes/{ordenId}");
        var compraId = orden.Cuerpo!.Value.IdDe("compraId");
        var leida = await Personal.GetAsync(j.C, comprador, paso + ".compra", $"/com/compras/{compraId}");
        var lineas = Historia.Filas(leida.Cuerpo, "lineas");
        if (compraId == Guid.Empty || lineas.Count != compra.Lineas.Count)
        {
            throw new InvalidOperationException($"La orden {ordenId} no tiene la compra esperada.");
        }

        compra.Id = compraId;
        compra.Lineas = [.. compra.Lineas.Select((l, i) => (lineas[i].IdDe(), l.ConceptoId, l.Cantidad, l.Costo))];
    }

    private static async Task OrdenarAsync(Jornada j)
    {
        var e = j.E;
        var n = ++e.Ordenes;
        var p = $"his.{j.Dia:D3}.orden.{n:D3}";
        var proveedor = e.Proveedores[n % e.Proveedores.Count];
        var otro = e.Proveedores.Count > 1 ? e.Proveedores[(n + 1) % e.Proveedores.Count] : (Guid?)null;
        var elegidos = e.Comprables.OrderBy(x => e.De(x.Id, e.Piso)).ThenBy(x => (x.Indice + (n * 11)) % e.Activos.Count).Take(2).ToList();
        var lineasReq = elegidos.Select((x, i) => (Id: j.Id($"{p}.req.l{i}"), Producto: x)).ToList();
        var lineasCot = elegidos.Select((x, i) => j.Id($"{p}.cot.l{i}")).ToList();
        var lineasOrden = elegidos.Select((x, i) => (Id: j.Id($"{p}.l{i}"), x.Id, Cantidad: CantidadOrdenada, x.Costo)).ToList();
        var ordenId = j.Id(p);
        var parcial = n % 2 == 1;
        var compra = new CompraDelPlan(PrimerNumero + n, Guid.Empty, proveedor, lineasOrden, parcial ? j.Dia + 2 : null, ordenId);
        e.ComprasPendientes.Add(compra);
        j.C.Contar("historial.requisiciones");
        j.C.Contar("historial.cotizaciones_proveedor", otro is null ? 1 : 2);
        j.C.Contar("historial.ordenes");
        if (j.Actuar)
        {
            var admin = e.Personal[Generador.AdminNombreAcceso];
            var comprador = e.Personal["demo.comprador"];
            var textos = DatosDeLaDemo.Actual;
            var requisicionId = j.Id(p + ".req");
            await Personal.PostAsync(j.C, admin, p + ".req", "/com/requisiciones", new
            {
                requisicionId,
                area = textos.Texto("textos.requisicionArea"),
                observaciones = textos.Texto("textos.requisicion"),
                lineas = lineasReq.Select(l => new { lineaId = l.Id, conceptoId = l.Producto.Id, cantidad = CantidadOrdenada, fechaRequerida = Historia.F(j.Fecha.AddDays(3)), nota = textos.Texto("textos.requisicionNota") }).ToList(),
            });
            var cotizacionId = j.Id(p + ".cot");
            await CotizarAsync(j, comprador, p + ".cot", cotizacionId, proveedor, requisicionId, lineasReq, lineasCot, 1m, 3, n);
            if (otro is { } segundo)
            {
                // La del otro proveedor, 6 % más cara y con más plazo: la comparación marca a la primera como la de menor costo.
                await CotizarAsync(j, comprador, p + ".cot2", j.Id(p + ".cot2"), segundo, requisicionId, lineasReq, [.. elegidos.Select((x, i) => j.Id($"{p}.cot2.l{i}"))], 1.06m, 6, n);
            }

            await Personal.PostAsync(j.C, comprador, p, "/com/ordenes", new
            {
                ordenId,
                proveedorId = proveedor,
                cotizacionId,
                almacenId = e.Piso,
                fechaEntregaEsperada = Historia.F(j.Fecha.AddDays(parcial ? 2 : 1)),
                observaciones = textos.Texto("textos.ordenDeCompra"),
                lineas = lineasOrden.Select((l, i) => new { lineaId = l.Item1, conceptoId = l.Item2, cantidad = l.Cantidad, costoUnitario = l.Costo, requisicionLineaId = lineasReq[i].Id, cotizacionLineaId = lineasCot[i] }).ToList(),
            });
            // Al repetir un día ya confirmado, la clave de confirmar guarda el cuerpo con la autorización: si la orden ya no es borrador, no se confirma otra vez.
            var leida = await Personal.GetAsync(j.C, comprador, p + ".leer", $"/com/ordenes/{ordenId}");
            var version = leida.Cuerpo!.Value.Version();
            if (leida.TextoDe("estado") == "borrador")
            {
                var confirmada = await Personal.ConAutorizacionAsync(j.C, comprador, admin, p + ".confirmar", $"/com/ordenes/{ordenId}/confirmar",
                    ids => new { version, autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null }, textos.Texto("textos.ordenAutorizada"));
                version = confirmada.Cuerpo!.Value.Version();
            }

            if (leida.TextoDe("estado") is "borrador" or "autorizada")
            {
                await Personal.PostAsync(j.C, comprador, p + ".enviar", $"/com/ordenes/{ordenId}/enviar", new { version });
            }
        }

        await OperacionesDeAlmacen.RecibirAsync(j, compra, segunda: false);
    }

    private static async Task CotizarAsync(
        Jornada j, Persona comprador, string paso, Guid cotizacionId, Guid proveedor, Guid requisicionId, List<(Guid Id, ProductoDemo Producto)> lineasReq, List<Guid> lineasCot,
        decimal factor, int plazo, int n) =>
        await Personal.PostAsync(j.C, comprador, paso, "/com/cotizaciones-proveedor", new
        {
            cotizacionId,
            proveedorId = proveedor,
            requisicionId,
            referenciaProveedor = $"CP-{7300 + (n * 2) + (factor == 1m ? 0 : 1):D5}",
            fecha = Historia.F(j.Fecha),
            vigenteHasta = Historia.F(j.Fecha.AddDays(10)),
            plazoEntregaDias = plazo,
            lineas = lineasReq.Select((l, i) => new
            {
                lineaId = lineasCot[i],
                conceptoId = l.Producto.Id,
                cantidad = CantidadOrdenada,
                costoUnitario = Math.Round(l.Producto.Costo * factor, 2, MidpointRounding.AwayFromZero),
                requisicionLineaId = l.Id,
            }).ToList(),
        });

    /// <summary>Una requisición que el comprador rechaza porque hay existencia en bodega (motivo de tipo <c>rechazoRequisicion</c>).</summary>
    private static async Task RechazarRequisicionAsync(Jornada j)
    {
        var e = j.E;
        j.C.Contar("historial.requisiciones_rechazadas");
        if (!j.Actuar || !e.MotivoPorTipo.TryGetValue("rechazoRequisicion", out var motivo))
        {
            return;
        }

        var p = $"his.{j.Dia:D3}.requisicion-rechazada";
        var producto = e.Activos[(j.Dia * 5) % e.Activos.Count];
        var creada = await Personal.PostAsync(j.C, e.Personal[Generador.AdminNombreAcceso], p, "/com/requisiciones", new
        {
            requisicionId = j.Id(p),
            area = DatosDeLaDemo.Actual.Texto("textos.requisicionArea"),
            observaciones = DatosDeLaDemo.Actual.Texto("textos.requisicion"),
            lineas = new[] { new { lineaId = j.Id(p + ".l0"), conceptoId = producto.Id, cantidad = 2m, fechaRequerida = Historia.F(j.Fecha.AddDays(5)), nota = DatosDeLaDemo.Actual.Texto("textos.requisicionNota") } },
        });
        await Personal.PostAsync(j.C, e.Personal["demo.comprador"], p + ".rechazar", $"/com/requisiciones/{j.Id(p)}/rechazar", new { motivoId = motivo, version = creada.Cuerpo!.Value.Version() });
    }
}
