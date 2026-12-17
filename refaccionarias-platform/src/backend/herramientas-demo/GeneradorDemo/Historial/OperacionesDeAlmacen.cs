namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// Compras, recepciones (parciales cada tercera compra), documentos y pagos de proveedor; ajustes, mermas, traspasos y un conteo (SPEC-DEMO-001 §4).
/// El comprador compra, el almacenista recibe y opera INV, el gerente autoriza y el administrador documenta y paga (COM solo se lo da a él).
/// </summary>
public static class OperacionesDeAlmacen
{
    private const decimal CantidadComprada = 6m;

    public static async Task DelDiaAsync(Jornada j)
    {
        var e = j.E;
        var dias = j.C.Opciones.Dias;
        foreach (var compra in e.ComprasPendientes.Where(x => x.DiaDeLaSegunda == j.Dia).ToList())
        {
            await RecibirAsync(j, compra, segunda: true);
        }

        if (j.Dia % 2 == 0 && e.Proveedores.Count > 0)
        {
            await ComprarAsync(j);
        }

        await OperacionesDeCompraPorOrden.DelDiaAsync(j);

        if (j.Dia % 7 == 3)
        {
            await AjustarAsync(j, "ajuste", e.Bodega, 1, 2m);
        }

        if (j.Dia % 7 == 5)
        {
            await AjustarAsync(j, "merma", e.Piso, -1, 1m);
        }

        if (dias >= 4 && (j.Dia == dias / 4 || j.Dia == dias / 2 || j.Dia == 3 * dias / 4))
        {
            await TraspasarAsync(j);
        }

        // IT-719: un conteo cíclico cada diez días (el del día 4 y los que siguen), además del de la mitad del historial.
        if (j.Dia == (dias / 2) + 1 || (j.Dia >= 4 && j.Dia % 10 == 4))
        {
            await ContarAsync(j);
        }
    }

    /// <summary>Al final del día: el administrador registra la factura de cada compra que quedó recibida completa y, cada siete días, paga a los proveedores.</summary>
    public static async Task AdministracionAsync(Jornada j)
    {
        var e = j.E;
        var admin = e.Personal[Generador.AdminNombreAcceso];
        var conSaldoDeProveedor = false;
        foreach (var compra in e.ComprasPendientes.Where(x => x.Recepciones.Count > 0 && (x.DiaDeLaSegunda is null || x.DiaDeLaSegunda == j.Dia)).ToList())
        {
            e.ComprasPendientes.Remove(compra);
            var subtotal = compra.Lineas.Sum(l => l.Cantidad * l.Costo);
            var impuestos = Math.Round(subtotal * 0.16m, 2, MidpointRounding.AwayFromZero);
            e.DeudaConProveedor[compra.ProveedorId] = e.DeudaConProveedor.GetValueOrDefault(compra.ProveedorId) + subtotal + impuestos;
            j.C.Contar("historial.documentos_proveedor");
            Respuesta? factura = null;
            if (j.Actuar)
            {
                var paso = $"his.{j.Dia:D3}.factura.{compra.Numero:D3}";
                factura = await Personal.PostAsync(j.C, admin, paso, "/com/documentos-proveedor", new
                {
                    documentoId = j.Id(paso),
                    tipo = "factura",
                    proveedorId = compra.ProveedorId,
                    folioProveedor = $"FP-{4100 + compra.Numero:D5}",
                    fechaDocumento = Historia.F(j.Fecha),
                    vence = Historia.F(j.Fecha.AddDays(30)),
                    subtotal,
                    impuestos,
                    origenes = compra.Recepciones.Select(r => new { tipo = "com.recepcion", id = r }).ToList(),
                });
            }

            // IT-719: el saldo a favor de proveedor (devolución, nota de crédito y su aplicación a esta factura), una vez al día en los primeros días y cada nueve.
            if (!conSaldoDeProveedor && compra.DiaDeLaSegunda is null && compra.Recepciones.Count == 1 && (j.Dia is >= 1 and <= 6 || (j.Dia >= 4 && j.Dia % 9 == 4)))
            {
                conSaldoDeProveedor = true;
                await OperacionesDeCredito.SaldoFavorDeProveedorAsync(j, compra, factura?.Cuerpo);
            }
        }

        if (j.Dia % 7 != 6)
        {
            return;
        }

        foreach (var (proveedor, deuda) in e.DeudaConProveedor.Where(kv => kv.Value > 0).ToList())
        {
            e.DeudaConProveedor[proveedor] = 0m;
            j.C.Contar("historial.pagos_proveedor");
            if (j.Actuar)
            {
                var paso = $"his.{j.Dia:D3}.pago-proveedor.{proveedor.ToString("N")[^6..]}";
                await Personal.PostAsync(j.C, admin, paso, "/fin/pagos-proveedor", new
                {
                    pagoId = j.Id(paso),
                    proveedorId = proveedor,
                    formaPagoId = e.MotivoPorTipo["formaPagoProveedor"],
                    importe = deuda,
                    fechaPago = Historia.F(j.Fecha),
                    referencia = "TRANSF-BANCARIA",
                });
            }
        }
    }

    private static async Task ComprarAsync(Jornada j)
    {
        var e = j.E;
        var numero = ++e.Compras;
        var paso = $"his.{j.Dia:D3}.compra.{numero:D3}";
        var proveedor = e.Proveedores[numero % e.Proveedores.Count];
        var elegidos = e.Comprables.OrderBy(p => e.De(p.Id, e.Piso)).ThenBy(p => (p.Indice + (numero * 7)) % e.Activos.Count).Take(3).ToList();
        var lineas = elegidos.Select((p, i) => (j.Id($"{paso}.l{i}"), p.Id, CantidadComprada, p.Costo)).ToList();
        var parcial = numero % 3 == 1;
        var compra = new CompraDelPlan(numero, j.Id(paso), proveedor, lineas, parcial ? j.Dia + 2 : null);
        e.ComprasPendientes.Add(compra);
        j.C.Contar("historial.compras");
        if (j.Actuar)
        {
            await Personal.PostAsync(j.C, e.Personal["demo.comprador"], paso, "/com/compras", new
            {
                compraId = compra.Id,
                proveedorId = proveedor,
                documentoProveedor = $"OC-{numero:D5}",
                fechaDocumento = Historia.F(j.Fecha),
                almacenId = e.Piso,
                lineas = lineas.Select(l => new { lineaId = l.Item1, conceptoId = l.Item2, cantidad = l.Item3, costoUnitario = l.Item4 }).ToList(),
            });
        }

        await RecibirAsync(j, compra, segunda: false);
    }

    /// <summary>Recepción: completa, o la mitad (compra <c>parcial</c>) y el resto dos días después. También la de la compra de una orden (IT-595).</summary>
    internal static async Task RecibirAsync(Jornada j, CompraDelPlan compra, bool segunda)
    {
        var e = j.E;
        var mitad = compra.DiaDeLaSegunda is not null;
        var paso = $"his.{j.Dia:D3}.recepcion.{compra.Numero:D3}.{(segunda ? 2 : 1)}";
        if (j.Actuar && compra.OrdenId is { } orden && compra.Id == Guid.Empty)
        {
            await OperacionesDeCompraPorOrden.ResolverCompraAsync(j, compra, orden, paso);
        }

        var lineas = compra.Lineas.Select((l, i) => (Id: j.Id($"{paso}.l{i}"), l.LineaId, l.ConceptoId, Cantidad: mitad ? l.Cantidad / 2 : l.Cantidad)).ToList();
        var recepcion = j.Id(paso);
        compra.Recepciones.Add(recepcion);
        foreach (var l in lineas)
        {
            e.Mover(l.ConceptoId, e.Piso, l.Cantidad);
        }

        j.C.Contar(mitad && !segunda ? "historial.recepciones_parciales" : "historial.recepciones");
        if (j.Actuar)
        {
            await Personal.PostAsync(j.C, e.Personal["demo.almacenista"], paso, $"/com/compras/{compra.Id}/recepciones", new
            {
                recepcionId = recepcion,
                almacenId = e.Piso,
                lineas = lineas.Select(l => new { recepcionLineaId = l.Id, compraLineaId = l.LineaId, cantidadRecibida = l.Cantidad }).ToList(),
            });
        }
    }

    /// <summary>Un ajuste (entrada en bodega) o una merma (salida en piso): el almacenista lo solicita y el gerente lo autoriza.</summary>
    private static async Task AjustarAsync(Jornada j, string clase, Guid almacen, int sentido, decimal cantidad)
    {
        var e = j.E;
        var producto = e.Activos.Where(p => sentido > 0 || e.De(p.Id, almacen) >= 3).Skip(j.Dia % 5).FirstOrDefault();
        if (producto is null)
        {
            return;
        }

        e.Mover(producto.Id, almacen, sentido * cantidad);
        j.C.Contar(clase == "merma" ? "historial.mermas" : "historial.ajustes");
        if (!j.Actuar)
        {
            return;
        }

        var paso = $"his.{j.Dia:D3}.{clase}";
        var solicitud = await Personal.PostAsync(j.C, e.Personal["demo.almacenista"], paso, "/inv/ajustes", new
        {
            ajusteId = j.Id(paso),
            clase,
            almacenId = almacen,
            motivoId = e.MotivoPorTipo["inventario"],
            observaciones = clase == "merma" ? DatosDeLaDemo.Actual.Texto("textos.merma") : DatosDeLaDemo.Actual.Texto("textos.ajuste"),
            lineas = new[] { new { conceptoId = producto.Id, sentido, cantidad } },
        });
        var version = solicitud.Cuerpo!.Value.Version();
        await Personal.ConAutorizacionAsync(j.C, e.Personal["demo.gerente"], e.Personal[Generador.AdminNombreAcceso], paso + ".autorizar", $"/inv/ajustes/{solicitud.Id}/autorizar",
            ids => new { version, autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null }, DatosDeLaDemo.Actual.Texto("textos.ajusteRevisado"));
    }

    /// <summary>Traspaso de bodega a piso: solicitar, autorizar, enviar y recibir completo.</summary>
    private static async Task TraspasarAsync(Jornada j)
    {
        var e = j.E;
        var productos = e.Activos.Where(p => e.De(p.Id, e.Bodega) >= 4).Take(2).ToList();
        if (productos.Count == 0)
        {
            return;
        }

        foreach (var p in productos)
        {
            e.Mover(p.Id, e.Bodega, -2m);
            e.Mover(p.Id, e.Piso, 2m);
        }

        j.C.Contar("historial.traspasos");
        if (!j.Actuar)
        {
            return;
        }

        var paso = $"his.{j.Dia:D3}.traspaso";
        var almacenista = e.Personal["demo.almacenista"];
        var r = await Personal.PostAsync(j.C, almacenista, paso, "/inv/traspasos", new
        {
            traspasoId = j.Id(paso),
            almacenOrigenId = e.Bodega,
            almacenDestinoId = e.Piso,
            motivo = DatosDeLaDemo.Actual.Texto("textos.resurtido"),
            lineas = productos.Select(p => new { conceptoId = p.Id, cantidad = 2m }).ToList(),
        });
        var id = r.Id;
        r = await Personal.PostAsync(j.C, e.Personal["demo.gerente"], paso + ".autorizar", $"/inv/traspasos/{id}/autorizar", new { version = r.Cuerpo!.Value.Version() });
        r = await Personal.PostAsync(j.C, almacenista, paso + ".enviar", $"/inv/traspasos/{id}/enviar", new { version = r.Cuerpo!.Value.Version() });
        var lineas = Historia.Filas(r.Cuerpo, "lineas").Select(l => new { lineaId = l.IdDe(), cantidadRecibida = 2m, cantidadDanada = 0m }).ToList();
        await Personal.PostAsync(j.C, almacenista, paso + ".recibir", $"/inv/traspasos/{id}/recibir", new { lineas, version = r.Cuerpo!.Value.Version() });
    }

    /// <summary>Un conteo cíclico en bodega: el almacenista cuenta (el primer producto con una pieza menos), cierra y el gerente lo aplica.</summary>
    private static async Task ContarAsync(Jornada j)
    {
        var e = j.E;
        var productos = e.Activos.Where(p => e.De(p.Id, e.Bodega) >= 1).Take(3).ToList();
        if (productos.Count == 0)
        {
            return;
        }

        var contados = productos.Select((p, i) => (p.Id, Cantidad: e.De(p.Id, e.Bodega) - (i == 0 ? 1m : 0m))).ToList();
        e.Mover(productos[0].Id, e.Bodega, -1m);
        j.C.Contar("historial.conteos");
        if (!j.Actuar)
        {
            return;
        }

        var paso = $"his.{j.Dia:D3}.conteo";
        var almacenista = e.Personal["demo.almacenista"];
        var r = await Personal.PostAsync(j.C, almacenista, paso, "/inv/conteos", new { almacenId = e.Bodega, tipo = "ciclico", conceptoIds = productos.Select(p => p.Id).ToList() });
        var id = r.Id;
        r = await Personal.PostAsync(j.C, almacenista, paso + ".capturar", $"/inv/conteos/{id}/capturar", new
        {
            lineas = contados.Select(x => new { conceptoId = x.Id, cantidad = x.Cantidad }).ToList(),
            version = r.Cuerpo!.Value.Version(),
        });
        r = await Personal.PostAsync(j.C, almacenista, paso + ".cerrar", $"/inv/conteos/{id}/cerrar", new { version = r.Cuerpo!.Value.Version() });
        var version = r.Cuerpo!.Value.Version();
        await Personal.ConAutorizacionAsync(j.C, e.Personal["demo.gerente"], e.Personal[Generador.AdminNombreAcceso], paso + ".autorizar", $"/inv/conteos/{id}/autorizar",
            ids => new { version, motivo = DatosDeLaDemo.Actual.Texto("textos.conteo"), autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null }, DatosDeLaDemo.Actual.Texto("textos.conteo"));
    }
}
