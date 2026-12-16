using System.Globalization;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// IT-719 (DEC-270): crédito y saldos a favor de clientes, solo por rutas reales. Día 0: carga de saldos iniciales (CSV de la plantilla, simulada y
/// aplicada) y reversa de una partida. Días 1 a 4 y cada nueve días desde el 4: el cliente abona una venta a crédito y la devuelve (VEN → FIN: abonos a
/// saldo a favor. PENDIENTE: aplicar ese saldo (<c>aplicar-saldo-favor</c> exige un documento con saldo por pagar en VEN: una venta a crédito no lo tiene; sirve el
/// documento del taller al cierre técnico, tarea 5 tras IT-718).
/// </summary>
public static class OperacionesDeCredito
{
    public static bool HayFlujoDeSaldoFavor(int dia) => dia is >= 1 and <= 4 || (dia >= 4 && dia % 9 == 4);

    public static async Task DelDiaAsync(Jornada j)
    {
        ArgumentNullException.ThrowIfNull(j);
        if (j.Dia == 0 && DatosDePantallas.Actual.Numero("credito.saldosInicialesActivos") == 1)
        {
            await ClientesDeMigracionAsync(j);
            await SaldosInicialesAsync(j);
        }

        if (HayFlujoDeSaldoFavor(j.Dia))
        {
            await SaldoFavorDeClienteAsync(j);
        }
    }

    private static string Clave(int cliente) => DatosDePantallas.Actual.Texto("credito.prefijoClave") + cliente.ToString("D4", CultureInfo.InvariantCulture);

    /// <summary>
    /// FIN reconoce al cliente de un saldo inicial por su clave externa, que solo escribe la importación de terceros: los clientes que «vienen del sistema anterior» entran por
    /// <c>POST /ter/importaciones</c> (simulada y aplicada), con nombres de ficción.
    /// </summary>
    private static async Task ClientesDeMigracionAsync(Jornada j)
    {
        j.C.Contar("historial.clientes_de_migracion");
        if (!j.Actuar)
        {
            return;
        }

        var filas = new StringBuilder("clave_externa,nombre,roles\r\n");
        foreach (var f in DatosDePantallas.Actual.Lista("credito.clientesDeMigracion"))
        {
            filas.Append(CultureInfo.InvariantCulture, $"{Clave(f.GetProperty("cliente").GetInt32())},{f.GetProperty("nombre").GetString()},cliente\r\n");
        }

        var contenido = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(filas.ToString())).ToArray();
        var sesion = await Personal.SesionAsync(j.C, j.E.Personal[Generador.AdminNombreAcceso], "his.000.migracion.sesion");
        await j.C.Api.PostArchivoAsync("his.000.migracion.simular", "/ter/importaciones", sesion, "clientes-de-migracion.csv", contenido, new Dictionary<string, string> { ["simular"] = "true" });
        await j.C.Api.PostArchivoAsync(
            "his.000.migracion.aplicar", "/ter/importaciones", sesion, "clientes-de-migracion.csv", contenido,
            new Dictionary<string, string> { ["simular"] = "false", ["huella"] = Convert.ToHexStringLower(SHA256.HashData(contenido)) });
    }

    /// <summary>Una carga de saldos iniciales con cargos y un saldo a favor, y la reversa de una de sus partidas (con autorización).</summary>
    private static async Task SaldosInicialesAsync(Jornada j)
    {
        var e = j.E;
        j.C.Contar("historial.saldos_iniciales");
        if (!j.Actuar)
        {
            return;
        }

        var admin = e.Personal[Generador.AdminNombreAcceso];
        var filas = new StringBuilder("cliente,tipo,referencia,fecha_documento,vence,saldo,observaciones\r\n");
        decimal porCobrar = 0m;
        decimal aFavor = 0m;
        int cargos = 0;
        int favores = 0;
        foreach (var f in DatosDePantallas.Actual.Lista("credito.cargas"))
        {
            var tipo = f.GetProperty("tipo").GetString()!;
            var saldo = decimal.Parse(f.GetProperty("saldo").GetString()!, CultureInfo.InvariantCulture);
            var fecha = tipo == "cargo" ? Historia.F(j.Fecha.AddDays(-f.GetProperty("diasDocumento").GetInt32())) : string.Empty;
            var vence = tipo == "cargo" ? Historia.F(j.Fecha.AddDays(-f.GetProperty("diasVence").GetInt32())) : string.Empty;
            filas.Append(CultureInfo.InvariantCulture, $"{Clave(f.GetProperty("cliente").GetInt32())},{tipo},{f.GetProperty("referencia").GetString()},{fecha},{vence},{f.GetProperty("saldo").GetString()},{f.GetProperty("observaciones").GetString()}\r\n");
            if (tipo == "cargo")
            {
                porCobrar += saldo;
                cargos++;
            }
            else
            {
                aFavor += saldo;
                favores++;
            }
        }

        var contenido = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(filas.ToString())).ToArray();
        var campos = new Dictionary<string, string> { ["simular"] = "true", ["fechaCorte"] = Historia.F(j.Fecha) };
        var sesion = await Personal.SesionAsync(j.C, admin, "his.000.saldos.sesion");
        await j.C.Api.PostArchivoAsync("his.000.saldos.simular", "/fin/saldos-iniciales", sesion, "saldos-iniciales.csv", contenido, campos);
        var huella = Convert.ToHexStringLower(SHA256.HashData(contenido));
        var aplicada = await j.C.Api.PostArchivoAsync(
            "his.000.saldos.aplicar", "/fin/saldos-iniciales", sesion, "saldos-iniciales.csv", contenido,
            new Dictionary<string, string>
            {
                ["simular"] = "false",
                ["fechaCorte"] = Historia.F(j.Fecha),
                ["huella"] = huella,
                ["totalPorCobrarEsperado"] = porCobrar.ToString(CultureInfo.InvariantCulture),
                ["totalAFavorEsperado"] = aFavor.ToString(CultureInfo.InvariantCulture),
                ["partidasCargoEsperadas"] = cargos.ToString(CultureInfo.InvariantCulture),
                ["partidasFavorEsperadas"] = favores.ToString(CultureInfo.InvariantCulture),
            });
        var referencia = DatosDePantallas.Actual.Texto("credito.revertirReferencia");
        var partida = Historia.Filas(aplicada.Cuerpo, "partidas").FirstOrDefault(p => p.Cadena("referencia") == referencia);
        if (partida.ValueKind == System.Text.Json.JsonValueKind.Undefined)
        {
            throw new FallaDeRutaException("his.000.saldos.revertir", "/fin/saldos-iniciales", System.Net.HttpStatusCode.PreconditionFailed, "sin la partida a revertir");
        }

        var partidaId = partida.IdDe();
        var version = partida.Version();
        await Personal.ConAutorizacionAsync(
            j.C, admin, e.Personal[DatosDePantallas.Actual.Texto("cartera.usuario")], "his.000.saldos.revertir", $"/fin/saldos-iniciales/partidas/{partidaId}/revertir",
            ids => new { operacionId = j.Id("his.000.saldos.revertir"), motivoId = e.MotivoPorTipo["reversaSaldoInicial"], version, autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null },
            DatosDePantallas.Actual.Texto("credito.motivos.reversaSaldoInicial"));
    }

    /// <summary>El cliente de la venta a crédito del día la abona completa por caja y la devuelve: lo abonado pasa a saldo a favor.</summary>
    private static async Task SaldoFavorDeClienteAsync(Jornada j)
    {
        var e = j.E;
        if (e.ClientesConCredito.Count == 0 || j.Turnos.Count == 0)
        {
            return;
        }

        var paso = $"his.{j.Dia:D3}.cred";
        var cliente = e.ClientesConCredito[j.Dia % e.ClientesConCredito.Count];
        var s1 = j.Ventas.FirstOrDefault(v => v.DocumentoId == j.Id($"his.{j.Dia:D3}.v005"));
        if (s1 is null)
        {
            return;
        }

        var c1 = j.Turnos[0];
        var admin = e.Personal[Generador.AdminNombreAcceso];
        foreach (var l in s1.Lineas)
        {
            e.Mover(l.ConceptoId, e.Piso, l.Cantidad);
        }

        j.C.Contar("historial.abonos_devueltos");
        if (!j.Actuar)
        {
            return;
        }

        var cuentas = await Personal.GetAsync(j.C, admin, paso + ".por-cobrar", $"/fin/por-cobrar?terceroId={cliente}&tamano=200");
        var cuenta = Historia.Filas(cuentas.Cuerpo).FirstOrDefault(d => d.IdDe("documentoVentaId") == s1.DocumentoId);
        var importe = Historia.Numero(cuenta, "importe");
        var saldo = Historia.Numero(cuenta, "saldo");
        if (cuenta.ValueKind == System.Text.Json.JsonValueKind.Undefined || importe <= 0m || saldo < 0m)
        {
            throw new FallaDeRutaException(paso, "/fin/por-cobrar", System.Net.HttpStatusCode.PreconditionFailed, "sin el documento por cobrar de la venta a crédito");
        }

        // Un abono del día (FIFO) pudo pagar parte de esta venta: se abona solo lo que falta.
        if (saldo > 0m)
        {
            await Personal.PostAsync(j.C, c1.Persona, paso + ".abono", "/pos/cobros", new
            {
                documentoTipo = "fin.abono",
                documentoId = j.Id(paso + ".abono"),
                pagos = new[] { new { pagoId = j.Id(paso + ".abono.p1"), formaPagoId = "efectivo", importe = saldo } },
                abono = new
                {
                    terceroId = cliente,
                    aplicaciones = new[] { new { documentoPorCobrarId = cuenta.IdDe(), importe = saldo } },
                    excedente = "saldoFavor",
                    observaciones = DatosDePantallas.Actual.Texto("credito.motivos.abonoDevuelto"),
                },
            });
            c1.Efectivo += saldo;
        }

        var lineas = s1.Lineas.Select(l => new { lineaId = l.LineaId, cantidad = l.Cantidad, destino = "vendible", almacenId = e.Piso }).ToList();
        var calculo = await j.C.Api.EnviarAsync(
            HttpMethod.Post, paso + ".devolucion.calcular", "/ven/devoluciones/calcular", new { documentoId = s1.DocumentoId, lineas, resolucion = "saldoFavor" }, await Personal.SesionAsync(j.C, admin, paso));
        var version = calculo.Cuerpo!.Value.Version();
        await Personal.ConAutorizacionAsync(j.C, admin, e.Personal["demo.gerente"], paso + ".devolucion", "/ven/devoluciones", ids => new
        {
            devolucionId = j.Id(paso + ".devolucion"),
            documentoId = s1.DocumentoId,
            lineas,
            resolucion = "saldoFavor",
            motivoId = e.MotivoPorTipo["devolucionVenta"],
            observaciones = DatosDePantallas.Actual.Texto("credito.motivos.abonoDevuelto"),
            autorizacionIds = ids,
            version,
        }, DatosDeLaDemo.Actual.Texto("textos.devolucion"));
    }

    /// <summary>
    /// Saldo a favor de proveedor, solo por rutas reales: una pieza de la compra recién recibida se devuelve al proveedor (COM → INV, salida), el administrador registra su nota de
    /// crédito (COM → FIN: nace el saldo a favor) y lo aplica a la factura de la misma compra; la deuda con el proveedor baja lo aplicado. Un día por vez.
    /// </summary>
    public static async Task SaldoFavorDeProveedorAsync(Jornada j, CompraDelPlan compra, JsonElement? factura)
    {
        ArgumentNullException.ThrowIfNull(j);
        ArgumentNullException.ThrowIfNull(compra);
        var e = j.E;
        var linea = compra.Lineas.Select((l, i) => (Linea: l, Indice: i)).FirstOrDefault(x => e.De(x.Linea.ConceptoId, e.Piso) >= 1m);
        if (linea.Linea.LineaId == Guid.Empty && linea.Linea.ConceptoId == Guid.Empty)
        {
            return;
        }

        var cantidad = DatosDePantallas.Actual.Numero("proveedor.cantidad");
        var importe = Math.Round(cantidad * linea.Linea.Costo, 2, MidpointRounding.AwayFromZero);
        var impuestos = Math.Round(importe * 0.16m, 2, MidpointRounding.AwayFromZero);
        var total = importe + impuestos;
        e.Mover(linea.Linea.ConceptoId, e.Piso, -cantidad);
        e.DeudaConProveedor[compra.ProveedorId] = e.DeudaConProveedor.GetValueOrDefault(compra.ProveedorId) - total;
        j.C.Contar("historial.devoluciones_proveedor");
        j.C.Contar("historial.saldos_favor_proveedor");
        if (!j.Actuar)
        {
            return;
        }

        var admin = e.Personal[Generador.AdminNombreAcceso];
        var paso = $"his.{j.Dia:D3}.prov.{compra.Numero:D3}";
        var recepcionPaso = $"his.{j.Dia:D3}.recepcion.{compra.Numero:D3}.1";
        var recepcion = compra.Recepciones[0];
        var devolucion = j.Id(paso + ".dev");
        await Personal.PostAsync(j.C, admin, paso + ".dev", "/com/devoluciones", new
        {
            devolucionId = devolucion,
            recepcionId = recepcion,
            motivoId = e.MotivoPorTipo["devolucionProveedor"],
            observaciones = DatosDePantallas.Actual.Texto("proveedor.devolucion"),
            lineas = new[] { new { devolucionLineaId = j.Id(paso + ".dev.l0"), recepcionLineaId = j.Id($"{recepcionPaso}.l{linea.Indice}"), cantidad, almacenId = e.Piso, origen = "vendible" } },
        });
        var nota = await Personal.PostAsync(j.C, admin, paso + ".nota", "/com/documentos-proveedor", new
        {
            documentoId = j.Id(paso + ".nota"),
            tipo = "notaCredito",
            proveedorId = compra.ProveedorId,
            folioProveedor = DatosDePantallas.Actual.Texto("proveedor.prefijoFolioNota") + (4100 + compra.Numero).ToString("D5", CultureInfo.InvariantCulture),
            fechaDocumento = Historia.F(j.Fecha),
            subtotal = importe,
            impuestos,
            origenes = new[] { new { tipo = "com.devolucion", id = devolucion } },
            observaciones = DatosDePantallas.Actual.Texto("proveedor.notaCredito"),
        });
        var saldoFavor = nota.Cuerpo!.Value.IdDe("porPagarId");
        var porPagar = factura!.Value.IdDe("porPagarId");
        if (saldoFavor == Guid.Empty || porPagar == Guid.Empty)
        {
            throw new FallaDeRutaException(paso, "/com/documentos-proveedor", System.Net.HttpStatusCode.PreconditionFailed, "sin el saldo a favor o la factura por pagar");
        }

        await Personal.PostAsync(j.C, admin, paso + ".aplicar", "/fin/saldos-favor-proveedor/aplicar", new { operacionId = j.Id(paso + ".aplicar"), saldoFavorId = saldoFavor, documentoPorPagarId = porPagar, importe = total });
    }
}
