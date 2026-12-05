using System.Net;
using Plataforma.Caja.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// Abono de crédito por caja (<c>fin.abono</c> en <c>POST /pos/cobros</c>) y venta a crédito, con FIN real y de punta a punta (SPEC-POS-001 §5.1, SPEC-FIN-001 §5.1; IT-045 parte 2).
/// Datos ficticios; los literales son propios (L4).
/// </summary>
public sealed class AbonoPorCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] PermisosDeAbonador = [.. EscenarioCaja.PermisosDeSupervisor, PermisosDeCaja.CobroRegistrar, PermisosDeFinanzas.AbonoRegistrar];

    private sealed record Contexto(MarcoDeCobro M, string Fin, string Abonador, string Abonador2, string Cliente, string Turno, string Turno2);

    /// <summary>Tienda con FIN real: un cliente con línea de 1,000, una venta a crédito de 500 hecha por caja y dos abonadores con turno (fondo 100).</summary>
    private async Task<Contexto> PrepararAsync(Fallas? fallas = null)
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);
        var e = m.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        await e.SerieDeAbonosAsync(fin);
        var abonador = await e.ConPermisosAsync("abonador", PermisosDeAbonador);
        var abonador2 = await e.ConPermisosAsync("abonador2", PermisosDeAbonador);
        var cliente = await e.ClienteAsync(fin, "Flotilla Ficticia del Norte");
        await e.LineaOkAsync(fin, cliente, 1000m, 30);
        var turno = await m.TurnoAbiertoAsync(abonador, m.Caja1, 100m);
        var turno2 = await m.TurnoAbiertoAsync(abonador2, m.Caja2, 100m);
        var c = new Contexto(m, fin, abonador, abonador2, cliente, turno, turno2);
        var venta = await VenderACreditoAsync(c, 500m);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        return c;
    }

    private static Task<RespuestaHttp> VenderACreditoAsync(Contexto c, decimal total, string? documento = null) =>
        c.M.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/ventas", c.Abonador,
            new { documentoId = documento ?? EscenarioVentas.NuevoId(), clienteId = c.Cliente, lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = c.M.Producto, cantidad = total / 100m } }, totalEsperado = total, aCredito = true },
            "cred-" + Guid.NewGuid());

    private static Task<RespuestaHttp> AbonarAsync(
        Contexto c, string token, IEnumerable<object> pagos, Guid? abonoId = null, string? clave = null, object[]? aplicaciones = null, string? excedente = null, string? tercero = null) =>
        c.M.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/cobros", token,
            new { documentoTipo = "fin.abono", documentoId = abonoId ?? Guid.CreateVersion7(), pagos = pagos.ToList(), abono = new { terceroId = tercero ?? c.Cliente, aplicaciones, excedente } },
            clave ?? "ab-" + Guid.NewGuid());

    private static async Task<decimal> SaldoDelClienteAsync(Contexto c) =>
        (await c.M.E.ObtenerAsync($"/api/v1/fin/creditos/{c.Cliente}", c.Fin)).Cuerpo.GetProperty("saldo").GetDecimal();

    private static async Task<string> DocumentoPorCobrarAsync(Contexto c) =>
        (await c.M.E.ObtenerAsync($"/api/v1/fin/por-cobrar?terceroId={c.Cliente}", c.Fin)).Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString()!;

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_abono_la_venta_a_credito_y_el_abono_por_caja_bajan_el_saldo_y_suben_el_efectivo_esperado_del_turno_y_el_comprobante_sale_de_la_copia()
    {
        var c = await PrepararAsync();
        using var m = c.M;
        var e = m.E;

        // La venta a crédito dejó 500 de saldo y ningún pago.
        Assert.Equal(500m, await SaldoDelClienteAsync(c));
        Assert.Equal(0, await e.ContarAsync("pos_pago"));

        var abonoId = Guid.CreateVersion7();
        var abono = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 200m)], abonoId);
        Assert.True(abono.Estado == HttpStatusCode.Created, abono.Texto);
        Assert.Equal("fin.abono", abono.Propiedad("documentoTipo"));
        Assert.Equal(200m, abono.Cuerpo.GetProperty("abono").GetProperty("importe").GetDecimal());
        Assert.Equal(300m, abono.Cuerpo.GetProperty("abono").GetProperty("saldoRestanteDelCliente").GetDecimal());
        Assert.Equal(300m, await SaldoDelClienteAsync(c));
        Assert.Equal(1, await e.ContarAsync("pos_pago", "pagado_tipo = 'fin.abono' AND importe = 200"));
        Assert.Equal(1, await e.ContarAsync("pos_abono_cobrado"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'pos_abono_cobrado'"));

        // El efectivo esperado del turno es el fondo más el abono: lo dice el corte, con un cálculo aparte.
        var corte = await e.CorteAsync(c.Abonador, c.Turno, 1, 300m);
        Assert.Equal(HttpStatusCode.Created, corte.Estado);
        Assert.Equal(300m, corte.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));

        // El comprobante sale de la copia del abono, con su folio, sus aplicaciones y los pagos; nada de costo.
        var comprobante = await e.ObtenerAsync($"/api/v1/pos/comprobantes/{abonoId}", c.Abonador);
        Assert.Equal(HttpStatusCode.OK, comprobante.Estado);
        Assert.Equal(abono.Propiedad("folio"), comprobante.Cuerpo.GetProperty("abono").GetProperty("folio").GetString());
        Assert.Equal("Flotilla Ficticia del Norte", comprobante.Cuerpo.GetProperty("abono").GetProperty("terceroNombre").GetString());
        Assert.Equal(300m, comprobante.Cuerpo.GetProperty("abono").GetProperty("saldoRestanteDelCliente").GetDecimal());
        Assert.Equal(1, comprobante.Cuerpo.GetProperty("abono").GetProperty("aplicaciones").GetArrayLength());
        Assert.Equal(200m, comprobante.Cuerpo.GetProperty("pagos")[0].GetProperty("importe").GetDecimal());
        Assert.False(comprobante.Cuerpo.TryGetProperty("documento", out _));
        // CP-POS-58 (H-06 provisional, DEC-224).
        Assert.Equal(["DOCUMENTO DE PRUEBA"], comprobante.Cuerpo.GetProperty("leyendas").EnumerateArray().Select(x => x.GetString()));

        // La moneda sale de la misma fuente que la de un documento de venta y se copia al abonar, en el cobro y en el comprobante.
        var monedaDeLaVenta = await e.ConsultarEscalarAsync<string>("SELECT moneda FROM ven_documento LIMIT 1");
        Assert.False(string.IsNullOrEmpty(monedaDeLaVenta));
        Assert.Equal(monedaDeLaVenta, abono.Cuerpo.GetProperty("abono").GetProperty("moneda").GetString());
        Assert.Equal(monedaDeLaVenta, comprobante.Cuerpo.GetProperty("abono").GetProperty("moneda").GetString());
        Assert.Equal(monedaDeLaVenta, await e.ConsultarEscalarAsync<string>("SELECT moneda FROM pos_abono_cobrado"));
        Assert.DoesNotContain("costo", comprobante.Texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 300_000)]
    public async Task NFR_INT_02_el_abono_repetido_con_la_misma_clave_no_suma_dos_veces_y_con_otra_clave_es_409()
    {
        var c = await PrepararAsync();
        using var m = c.M;
        var e = m.E;
        var abonoId = Guid.CreateVersion7();
        var pagoId = Guid.CreateVersion7();
        var primero = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 100m, null, pagoId)], abonoId, "ab-igual");
        Assert.True(primero.Estado == HttpStatusCode.Created, primero.Texto);
        var repetido = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 100m, null, pagoId)], abonoId, "ab-igual");
        Assert.Equal(HttpStatusCode.Created, repetido.Estado);
        Assert.Equal(primero.Propiedad("folio"), repetido.Propiedad("folio"));

        // Otra clave con el mismo pago: el dinero ya está registrado. Otra clave con otro pago y el mismo abono: FIN lo tiene.
        var mismoPago = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 100m, null, pagoId)], abonoId, "ab-otra");
        Assert.Equal((HttpStatusCode.Conflict, "pos.pago.ya_registrado"), (mismoPago.Estado, mismoPago.Codigo));
        var mismoAbono = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 100m)], abonoId, "ab-otra-2");
        Assert.Equal((HttpStatusCode.Conflict, "fin.abono.ya_registrado"), (mismoAbono.Estado, mismoAbono.Codigo));

        Assert.Equal(400m, await SaldoDelClienteAsync(c));
        Assert.Equal(1, await e.ContarAsync("pos_pago", "pagado_tipo = 'fin.abono'"));
        Assert.Equal(1, await e.ContarAsync("fin_abono"));
        Assert.Equal(1, await e.ContarAsync("pos_abono_cobrado"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_FIN_abono_que_excede_el_saldo_se_rechaza_sin_dejar_nada_y_el_excedente_se_acepta_como_cambio_o_saldo_a_favor()
    {
        var c = await PrepararAsync();
        using var m = c.M;
        var e = m.E;

        // Sin excedente indicado, más de lo que debe es 422 y no queda pago, abono ni copia.
        var mayor = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 600m)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fin.abono.excede_adeudo"), (mayor.Estado, mayor.Codigo));
        // Con aplicación explícita por más del saldo del documento.
        var documento = await DocumentoPorCobrarAsync(c);
        var explicito = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 600m)], aplicaciones: [new { documentoPorCobrarId = documento, importe = 600m }]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fin.abono.excede_saldo"), (explicito.Estado, explicito.Codigo));
        Assert.Equal(0, await e.ContarAsync("pos_pago"));
        Assert.Equal(0, await e.ContarAsync("fin_abono"));
        Assert.Equal(0, await e.ContarAsync("pos_abono_cobrado"));
        Assert.Equal(500m, await SaldoDelClienteAsync(c));

        // Con cambio: se entregan 800, se aplican 500 y salen 300 de cambio del efectivo; el efectivo esperado sube solo 500.
        var cambio = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 800m)], excedente: "cambio");
        Assert.True(cambio.Estado == HttpStatusCode.Created, cambio.Texto);
        Assert.Equal(300m, cambio.Cuerpo.GetProperty("cambio").GetDecimal());
        Assert.Equal(0m, await SaldoDelClienteAsync(c));
        Assert.Equal(500m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe - cambio) FROM pos_pago WHERE pagado_tipo = 'fin.abono'"));
        var corte = await e.CorteAsync(c.Abonador, c.Turno, 1, 600m);
        Assert.Equal(600m, corte.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));

        // Sin adeudo no hay a qué abonar, salvo que el excedente vaya a saldo a favor.
        var sinAdeudo = await AbonarAsync(c, c.Abonador2, [MarcoDeCobro.Pago("efectivo", 50m)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fin.abono.sin_adeudo"), (sinAdeudo.Estado, sinAdeudo.Codigo));
        var favor = await AbonarAsync(c, c.Abonador2, [MarcoDeCobro.Pago("efectivo", 50m)], excedente: "saldoFavor");
        Assert.True(favor.Estado == HttpStatusCode.Created, favor.Texto);
        Assert.Equal(50m, favor.Cuerpo.GetProperty("abono").GetProperty("saldoFavor").GetProperty("importe").GetDecimal());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_FIN_dos_abonos_simultaneos_al_mismo_documento_nunca_dejan_saldo_negativo()
    {
        var c = await PrepararAsync();
        using var m = c.M;
        var e = m.E;
        var documento = await DocumentoPorCobrarAsync(c);
        object[] Aplicar(decimal importe) => [new { documentoPorCobrarId = documento, importe }];

        // Cada caja abona 300 al mismo documento de 500: cabe uno solo; el otro ve el saldo que quedó.
        var a = AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 300m)], aplicaciones: Aplicar(300m));
        var b = AbonarAsync(c, c.Abonador2, [MarcoDeCobro.Pago("efectivo", 300m)], aplicaciones: Aplicar(300m));
        var resultados = await Task.WhenAll(a, b);
        Assert.Equal(2, resultados.Length);
        var buenos = resultados.Count(r => r.Estado == HttpStatusCode.Created);
        Assert.True(buenos is 1 or 2, string.Join(" | ", resultados.Select(r => r.Texto)));
        Assert.All(resultados.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal("fin.abono.excede_saldo", r.Codigo));
        // 500 − 300 = 200 deja lugar para uno solo de 300; dos habrían dejado −100.
        Assert.Equal(1, buenos);
        Assert.Equal(200m, await SaldoDelClienteAsync(c));
        Assert.Equal(1, await e.ContarAsync("pos_pago", "pagado_tipo = 'fin.abono'"));
        Assert.Equal(0, await e.ContarAsync("fin_documento_cobrar", "saldo < 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_abono_aislamiento_otro_cliente_otra_empresa_otra_sucursal_y_sin_permiso()
    {
        var c = await PrepararAsync();
        using var m = c.M;
        var e = m.E;

        // Un cliente que no existe para esta empresa no es válido; no queda nada.
        var ajeno = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 10m)], tercero: Guid.CreateVersion7().ToString());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fin.abono.cliente_no_valido"), (ajeno.Estado, ajeno.Codigo));
        Assert.Equal(0, await e.ContarAsync("pos_pago"));

        // Sin permiso de abonar (aunque cobre) es 403, y sin turno propio, BR-POS-001.
        var soloCobra = await e.ConPermisosAsync("solocobra", MarcoDeCobro.PermisosDeCobrador);
        Assert.Equal(HttpStatusCode.Forbidden, (await AbonarAsync(c, soloCobra, [MarcoDeCobro.Pago("efectivo", 10m)])).Estado);
        var sinTurno = await e.ConPermisosAsync("sinturno", [.. MarcoDeCobro.PermisosDeCobrador, PermisosDeFinanzas.AbonoRegistrar]);
        Assert.Equal("BR-POS-001", (await AbonarAsync(c, sinTurno, [MarcoDeCobro.Pago("efectivo", 10m)])).Codigo);

        // Un comprobante de abono de otra sucursal o de otra empresa no existe para esta sesión.
        var abonoId = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 10m)], abonoId)).Estado);
        foreach (var (empresa, sucursal) in new[] { (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId), (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId) })
        {
            var ajenoId = Guid.CreateVersion7();
            await e.EjecutarAsync(
                "INSERT INTO pos_abono_cobrado (id, empresa_id, sucursal_id, turno_id, folio, tercero_id, tercero_nombre, moneda, importe, cambio, saldo_restante, aplicaciones, creado_en) "
                + $"SELECT UUID_TO_BIN('{ajenoId}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), turno_id, 'XX-1', tercero_id, 'Ajeno', 'MXN', 10, 0, 0, '[]', UTC_TIMESTAMP(3) FROM pos_abono_cobrado WHERE id = UUID_TO_BIN('{abonoId}')");
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/comprobantes/{ajenoId}", c.Abonador)).Estado);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_008_un_fallo_en_FIN_o_en_POS_no_deja_abono_pago_copia_ni_folio()
    {
        var fallas = new Fallas();
        var c = await PrepararAsync(fallas);
        using var m = c.M;
        var e = m.E;
        var folio = await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'fin.abono'");

        // Tres lugares: dentro de FIN (la aplicación al documento), el evento del pago que publica POS después de FIN y la copia del abono, lo último que escribe POS.
        // Falle donde falle, se deshace todo.
        foreach (var paso in new[] { "fin_abono_aplicacion", "pos.pago", "pos_abono_cobrado" })
        {
            var conDisparador = paso.StartsWith("fin_", StringComparison.Ordinal) || paso.StartsWith("pos_", StringComparison.Ordinal);
            if (conDisparador)
            {
                await e.EjecutarAsync($"CREATE TRIGGER prueba_falla BEFORE INSERT ON {paso} FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla inyectada'");
            }
            else
            {
                fallas.Paso = paso;
            }

            var falla = await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 100m)]);
            if (conDisparador)
            {
                await e.EjecutarAsync("DROP TRIGGER prueba_falla");
            }

            fallas.Paso = null;
            Assert.True(falla.Estado == HttpStatusCode.InternalServerError, paso + ": " + falla.Texto);
            Assert.Equal(0, await e.ContarAsync("pos_pago"));
            Assert.Equal(0, await e.ContarAsync("fin_abono"));
            Assert.Equal(0, await e.ContarAsync("fin_abono_aplicacion", "tipo = 'abono'"));
            Assert.Equal(0, await e.ContarAsync("pos_abono_cobrado"));
            Assert.Equal(500m, await SaldoDelClienteAsync(c));
        }

        fallas.Paso = null;
        Assert.Equal(folio, await e.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'fin.abono'"));
        Assert.Equal(HttpStatusCode.Created, (await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 100m)])).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_comprobante_criterio_6_lleva_los_datos_configurados_omite_lo_que_no_hay_y_no_trae_costo_ni_datos_de_otro_cliente()
    {
        var c = await PrepararAsync();
        using var m = c.M;
        var e = m.E;
        var abonoId = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await AbonarAsync(c, c.Abonador, [MarcoDeCobro.Pago("efectivo", 100m)], abonoId)).Estado);
        var venta = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await m.VenderAsync(c.Abonador, venta, 100m, [MarcoDeCobro.Pago("efectivo", 100m)])).Estado);
        var razon = await e.ConsultarEscalarAsync<string>($"SELECT razon_social FROM core_empresa WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        var fiscal = await e.ConsultarEscalarAsync<string>($"SELECT identificador_fiscal FROM core_empresa WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        var sucursal = await e.ConsultarEscalarAsync<string>($"SELECT nombre FROM core_sucursal WHERE id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");
        var ajena = await e.ConsultarEscalarAsync<string>($"SELECT razon_social FROM core_empresa WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')");
        Assert.NotEqual(razon, ajena);

        foreach (var documento in new[] { abonoId.ToString(), venta })
        {
            var r = await e.ObtenerAsync($"/api/v1/pos/comprobantes/{documento}", c.Abonador);
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            Assert.Equal(razon, r.Cuerpo.GetProperty("empresa").GetProperty("nombre").GetString());
            Assert.Equal(fiscal, r.Cuerpo.GetProperty("empresa").GetProperty("identificadorFiscal").GetString());
            Assert.Equal(sucursal, r.Cuerpo.GetProperty("sucursal").GetProperty("nombre").GetString());
            // La dirección no está configurada: se omite, no se inventa.
            Assert.False(r.Cuerpo.GetProperty("empresa").TryGetProperty("direccion", out _));
            Assert.False(r.Cuerpo.GetProperty("sucursal").TryGetProperty("direccion", out _));
            Assert.DoesNotContain(ajena, r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("costo", r.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("margen", r.Texto, StringComparison.OrdinalIgnoreCase);
        }
    }
}
