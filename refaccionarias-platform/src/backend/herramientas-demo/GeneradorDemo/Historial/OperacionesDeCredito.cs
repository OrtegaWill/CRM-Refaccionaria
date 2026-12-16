using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// IT-719 (DEC-270): crédito y saldos a favor de clientes, solo por rutas reales. Día 0: carga de saldos iniciales (CSV de la plantilla, simulada y
/// aplicada) y reversa de una partida. Días 1 a 5 y cada nueve días desde el 4: el cliente abona una venta a crédito y la devuelve (VEN → FIN: abonos a
/// saldo a favor), y ese saldo se aplica a una venta nueva a crédito del mismo cliente (el importe nunca pasa del saldo, BR-FIN, AC-DEMO-03).
/// </summary>
public static class OperacionesDeCredito
{
    public static bool HayFlujoDeSaldoFavor(int dia) => dia is >= 1 and <= 5 || (dia >= 4 && dia % 9 == 4);

    public static async Task DelDiaAsync(Jornada j)
    {
        ArgumentNullException.ThrowIfNull(j);
        // PENDIENTE (relevo IT-719): FIN reconoce al cliente por su clave externa y solo la escribe la importación de terceros (POST /ter/importaciones); ver la ficha.
        if (j.Dia == 0 && DatosDePantallas.Actual.Numero("credito.saldosInicialesActivos") == 1)
        {
            await SaldosInicialesAsync(j);
        }

        if (HayFlujoDeSaldoFavor(j.Dia))
        {
            await SaldoFavorDeClienteAsync(j);
        }
    }

    private static string Clave(int cliente) => DatosDePantallas.Actual.Texto("credito.prefijoClave") + cliente.ToString("D4", CultureInfo.InvariantCulture);

    /// <summary>Una carga de saldos iniciales con cargos y un saldo a favor, y la reversa de una de sus partidas (con autorización).</summary>
    private static async Task SaldosInicialesAsync(Jornada j)
    {
        var e = j.E;
        j.C.Contar("historial.saldos_iniciales");
        if (!j.Actuar || e.ClientesConCredito.Count < DatosDePantallas.Actual.Lista("credito.cargas").Max(x => x.GetProperty("cliente").GetInt32()))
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
            j.C, admin, e.Personal["demo.gerente"], "his.000.saldos.revertir", $"/fin/saldos-iniciales/partidas/{partidaId}/revertir",
            ids => new { operacionId = j.Id("his.000.saldos.revertir"), motivoId = e.MotivoPorTipo["reversaSaldoInicial"], version, autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null },
            DatosDePantallas.Actual.Texto("credito.motivos.reversaSaldoInicial"));
    }

    /// <summary>El cliente de la venta a crédito del día la abona completa por caja, la devuelve a saldo a favor y aplica ese saldo a una venta nueva a crédito.</summary>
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
        var s2Paso = $"his.{j.Dia:D3}.v090";
        await OperacionesDeCaja.VenderAsync(j, c1, s2Paso, cliente);
        var s2 = j.Ventas.FirstOrDefault(v => v.DocumentoId == j.Id(s2Paso));
        j.C.Contar("historial.saldos_favor_aplicados");
        if (!j.Actuar)
        {
            return;
        }

        var cuentas = await Personal.GetAsync(j.C, admin, paso + ".por-cobrar", $"/fin/por-cobrar?terceroId={cliente}&tamano=200");
        var cuenta = Historia.Filas(cuentas.Cuerpo).FirstOrDefault(d => d.IdDe("documentoVentaId") == s1.DocumentoId);
        var importe = Historia.Numero(cuenta, "importe");
        var saldo = Historia.Numero(cuenta, "saldo");
        if (cuenta.ValueKind == System.Text.Json.JsonValueKind.Undefined || importe <= 0m || saldo != importe)
        {
            throw new FallaDeRutaException(paso, "/fin/por-cobrar", System.Net.HttpStatusCode.PreconditionFailed, "sin el documento por cobrar de la venta a crédito");
        }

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

        if (s2 is null)
        {
            return;
        }

        var documento = await Personal.GetAsync(j.C, admin, paso + ".s2", $"/ven/documentos/{s2.DocumentoId}");
        var pendiente = Historia.Numero(documento.Cuerpo, "saldoPorPagar") is var p && p > 0m ? p : Historia.Numero(documento.Cuerpo, "total");
        var aplicar = Math.Min(importe, pendiente);
        await Personal.PostAsync(j.C, admin, paso + ".aplicar", $"/ven/documentos/{s2.DocumentoId}/aplicar-saldo-favor", new { aplicacionId = j.Id(paso + ".aplicar"), importe = aplicar, version = documento.Cuerpo!.Value.Version() });
    }
}
