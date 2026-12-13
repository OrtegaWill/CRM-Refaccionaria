using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-086 (SPEC-TAL-004 T1, T2 y T4; SPEC-VEN-003 §5.1; BR-VEN-011, BR-TAL-012): <see cref="IDocumentosPorOrigen"/> e <see cref="ISaldoDeDocumentos"/>, llamados en proceso como lo hará
/// el módulo de origen. El origen es opaco («otro.modulo»): nada de taller. Códigos y literales propios (L4). Datos ficticios.
/// </summary>
public sealed class DocumentosPorOrigenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Tipo = "otro.modulo";
    private static readonly ImpuestoFirme[] Iva = [new("IVA16", "IVA 16 %", 16m)];

    private sealed record Mundo(MundoDeCorrecciones M, string Refaccion, string Servicio, string Cliente, CopiaFirme Firme);

    private static async Task<Mundo> CrearAsync(MySqlDesechable mysql, string migraciones)
    {
        var m = await EscenarioCorrecciones.CrearAsync(mysql, migraciones);
        await m.E.SerieAsync(m.T.Admin, "ven.anticipo");
        var refaccion = await m.E.ProductoAsync(m.T, "POR-R", 116m, existencia: 5m, costo: 47.31m);
        var servicio = await m.E.ProductoAsync(m.T, "POR-S", 80m, tipo: "servicio");
        var cliente = await m.E.ClienteAsync(m.T, "Cliente Ficticio por Origen");
        return new Mundo(m, refaccion, servicio, cliente, new CopiaFirme(Guid.Parse(m.T.Lista), 116m, null, "ninguno", 0m, true, Iva));
    }

    private static CrearDocumentoPorOrigenComando Comando(
        Mundo w, Guid origen, decimal total, decimal cantidadRefaccion = 1m, ClaseDeDocumento clase = ClaseDeDocumento.Principal, IReadOnlyList<AnticipoAAplicar>? anticipos = null) =>
        new(Guid.CreateVersion7(), Guid.Parse(w.Cliente), new OrigenDeDocumento(Tipo, origen), clase,
            [
                new LineaPorOrigen(Guid.CreateVersion7(), Guid.Parse(w.Refaccion), null, cantidadRefaccion, 116m, null, true, OrigenLinea(origen, 1), w.Firme, 73.17m),
                new LineaPorOrigen(Guid.CreateVersion7(), Guid.Parse(w.Servicio), "Mano de obra ficticia", 1m, 500m, null, false, OrigenLinea(origen, 2)),
            ],
            anticipos, total, $"{Tipo}:{origen}:{clase}");

    // La línea de origen es estable por origen: repetir la creación manda las mismas.
    private static Guid OrigenLinea(Guid origen, int n) => new(origen.ToByteArray()[..12].Concat(BitConverter.GetBytes(n)).ToArray());

    private static Task<Resultado<DocumentoPorOrigenCreado>> CrearDocumentoAsync(Mundo w, CrearDocumentoPorOrigenComando c) =>
        w.M.E.EnProcesoAsync(w.M.Cajero, s => s.GetRequiredService<IDocumentosPorOrigen>().CrearAsync(c, CancellationToken.None));

    [Fact(Timeout = 300_000)]
    public async Task BR_TAL_012_T1_T2_crea_sin_salida_por_lo_surtido_con_su_costo_y_repetir_responde_el_mismo()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var origen = Guid.CreateVersion7();

        // IT-130: impuestos nulos en la copia firme son datos no válidos, no una excepción.
        foreach (var impuestos in new IReadOnlyList<ImpuestoFirme>[] { null!, [null!] })
        {
            var nulos = await CrearDocumentoAsync(w, Comando(w with { Firme = w.Firme with { Impuestos = impuestos } }, origen, 616.00m));
            Assert.Equal("core.datos_invalidos", nulos.Error?.Codigo);
        }

        // El total se recalcula y se compara: nunca se ajusta solo.
        var desactualizado = await CrearDocumentoAsync(w, Comando(w, origen, 615.99m));
        Assert.Equal("ven.calculo.desactualizado", desactualizado.Error?.Codigo);

        var r = await CrearDocumentoAsync(w, Comando(w, origen, 616.00m));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.False(r.Valor.YaExistia);
        Assert.Equal(616.00m, r.Valor.Total);
        Assert.Equal(616.00m, r.Valor.SaldoPorPagar);
        Assert.Empty(r.Valor.AnticiposAplicados);
        var doc = r.Valor.DocumentoId;

        // BR-VEN-011: la refacción surtida por origen no tiene almacén ni salida, y guarda el costo que mandó el origen (T2). La descripción del origen sustituye al catálogo.
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{doc}') AND surtida_por_origen = 1 AND almacen_id IS NULL AND costo_unitario = 73.17"));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{doc}') AND descripcion = 'Mano de obra ficticia' AND origen_linea_id = UUID_TO_BIN('{OrigenLinea(origen, 2)}')"));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{doc}') AND clase = 'principal' AND origen_tipo = '{Tipo}' AND estado = 'confirmado'"));

        // Repetir con otros identificadores y el mismo contenido: el mismo documento, sin otro folio (BR-TAL-012).
        var repetido = await CrearDocumentoAsync(w, Comando(w, origen, 616.00m));
        Assert.True(repetido.EsCorrecto, repetido.Error?.Mensaje);
        Assert.True(repetido.Valor.YaExistia);
        Assert.Equal(doc, repetido.Valor.DocumentoId);
        Assert.Equal(r.Valor.Folio, repetido.Valor.Folio);
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"origen_id = UUID_TO_BIN('{origen}')"));

        // Con otro contenido: 422 propio, sin segundo documento.
        var distinto = await CrearDocumentoAsync(w, Comando(w, origen, 732.00m, cantidadRefaccion: 2m));
        Assert.Equal("ven.documento_por_origen.con_datos_distintos", distinto.Error?.Codigo);
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"origen_id = UUID_TO_BIN('{origen}')"));

        // Un complementario es otro documento del mismo origen.
        var complementario = await CrearDocumentoAsync(w, Comando(w, origen, 616.00m, clase: ClaseDeDocumento.Complementario));
        Assert.True(complementario.EsCorrecto, complementario.Error?.Mensaje);
        Assert.NotEqual(doc, complementario.Valor.DocumentoId);
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"origen_id = UUID_TO_BIN('{origen}') AND clase = 'complementario'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_267_BR_VEN_007_la_linea_de_taller_y_la_convenida_guardan_la_categoria_y_la_marca_del_concepto()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var t = w.M.T;
        var categoria = (await w.M.E.PublicarAsync("/api/v1/cat/categorias", t.Admin, new { clave = "C548", nombre = "Categoría ficticia 548" })).Propiedad("id");
        var marcaDeCat = (await w.M.E.PublicarAsync("/api/v1/cat/marcas", t.Admin, new { clave = "M548", nombre = "Marca ficticia 548" })).Propiedad("id");
        var refaccion = await w.M.E.ProductoAsync(t, "POR-548R", 116m, existencia: 5m, costo: 47.31m, categoriaId: categoria, marcaId: marcaDeCat);
        // Sin precio en ninguna lista: la línea convenida no tiene copia de lista y todo sale del concepto.
        var creado = await w.M.E.PublicarAsync(
            "/api/v1/cat/conceptos", t.Admin,
            new { tipo = "servicio", codigo = "POR-548S", nombre = "Servicio ficticio 548", unidadMedidaId = t.Unidad, impuestoIds = new[] { t.Iva }, categoriaId = categoria, marcaId = marcaDeCat });
        Assert.True(creado.Estado == HttpStatusCode.Created, creado.Texto);
        var comando = Comando(w, Guid.CreateVersion7(), 616.00m);
        comando = comando with { Lineas = [comando.Lineas[0] with { ConceptoId = Guid.Parse(refaccion) }, comando.Lineas[1] with { ConceptoId = Guid.Parse(creado.Propiedad("id")!) }] };

        var r = await CrearDocumentoAsync(w, comando);

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        const string Copia = "categoria_nombre = 'Categoría ficticia 548' AND marca_nombre = 'Marca ficticia 548'";
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{r.Valor.DocumentoId}') AND codigo = 'POR-548R' AND {Copia}"));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{r.Valor.DocumentoId}') AND codigo = 'POR-548S' AND {Copia} AND precio_lista = 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_012_anticipos_a_aplicar_en_la_creacion_y_solo_del_mismo_origen()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var origen = Guid.CreateVersion7();
        var anticipo = Guid.CreateVersion7();
        var ajeno = Guid.CreateVersion7();
        foreach (var (id, o) in new[] { (anticipo, origen), (ajeno, Guid.CreateVersion7()) })
        {
            var recibido = await w.M.E.EnProcesoAsync(
                w.M.Cajero, s => s.GetRequiredService<IAnticipos>().RecibirAsync(new RecibirAnticipoComando(id, Guid.Parse(w.Cliente), new OrigenDeDocumento(Tipo, o), null, "Prueba", 147.31m, null), CancellationToken.None));
            Assert.True(recibido.EsCorrecto, recibido.Error?.Mensaje);
        }

        var deOtroOrigen = await CrearDocumentoAsync(w, Comando(w, origen, 616.00m, anticipos: [new AnticipoAAplicar(ajeno, 147.31m)]));
        Assert.Equal("ven.anticipo.origen_distinto", deOtroOrigen.Error?.Codigo);

        var r = await CrearDocumentoAsync(w, Comando(w, origen, 616.00m, anticipos: [new AnticipoAAplicar(anticipo, 147.31m)]));
        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.Equal(468.69m, r.Valor.SaldoPorPagar);
        var aplicado = Assert.Single(r.Valor.AnticiposAplicados);
        Assert.Equal(anticipo, aplicado.AnticipoId);
        Assert.Equal(147.31m, aplicado.Importe);

        // Repetir no aplica dos veces.
        var repetido = await CrearDocumentoAsync(w, Comando(w, origen, 616.00m, anticipos: [new AnticipoAAplicar(anticipo, 147.31m)]));
        Assert.True(repetido.Valor.YaExistia);
        Assert.Equal(468.69m, repetido.Valor.SaldoPorPagar);
        Assert.Equal(1, await w.M.E.ContarAsync("ven_anticipo_aplicacion", $"anticipo_id = UUID_TO_BIN('{anticipo}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_T4_bloquear_consultar_y_pasar_todo_el_saldo_a_credito_una_vez()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        _ = await w.M.E.LineaOkAsync(w.M.AdminFin, w.Cliente, 5000m, 30);
        var creado = await CrearDocumentoAsync(w, Comando(w, Guid.CreateVersion7(), 616.00m));
        Assert.True(creado.EsCorrecto, creado.Error?.Mensaje);
        var doc = creado.Valor.DocumentoId;

        var bloqueado = await w.M.E.EnProcesoAsync(w.M.Cajero, async s => Resultado.Correcto((await s.GetRequiredService<ISaldoDeDocumentos>().BloquearAsync(doc, CancellationToken.None))!));
        Assert.Equal(616.00m, bloqueado.Valor.SaldoPorPagar);
        Assert.False(bloqueado.Valor.ACredito);

        var pasado = await w.M.E.EnProcesoAsync(w.M.Cajero, s => s.GetRequiredService<ISaldoDeDocumentos>().PasarSaldoACreditoAsync(doc, null, CancellationToken.None));
        Assert.True(pasado.EsCorrecto, pasado.Error?.Mensaje);
        Assert.Equal(616.00m, pasado.Valor.ImporteACredito);
        Assert.Equal(0m, pasado.Valor.SaldoPorPagar);
        Assert.Equal(616.00m, await w.M.SaldoFinAsync(doc.ToString()));

        var varios = await w.M.E.EnProcesoAsync(w.M.Cajero, async s => Resultado.Correcto(await s.GetRequiredService<ISaldoDeDocumentos>().ConsultarVariosAsync([doc, doc, Guid.CreateVersion7()], CancellationToken.None)));
        var uno = Assert.Single(varios.Valor);
        Assert.True(uno.ACredito);
        Assert.Equal(0m, uno.SaldoPorPagar);
        Assert.Equal(pasado.Valor.Version, uno.Version);

        // IT-130: varios a la vez, en el orden pedido, sin repetidos; el de otra sucursal no se ve.
        var segundo = await CrearDocumentoAsync(w, Comando(w, Guid.CreateVersion7(), 616.00m));
        var ajeno = await CrearDocumentoAsync(w, Comando(w, Guid.CreateVersion7(), 616.00m));
        Assert.True(segundo.EsCorrecto && ajeno.EsCorrecto, segundo.Error?.Mensaje ?? ajeno.Error?.Mensaje);
        var otro = segundo.Valor.DocumentoId;
        await w.M.E.EjecutarAsync($"UPDATE ven_documento SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{ajeno.Valor.DocumentoId}')");
        Task<Resultado<IReadOnlyList<SaldoDeDocumentoDeVenta>>> VariosAsync(params Guid[] ids) =>
            w.M.E.EnProcesoAsync(w.M.Cajero, async s => Resultado.Correcto(await s.GetRequiredService<ISaldoDeDocumentos>().ConsultarVariosAsync(ids, CancellationToken.None)));
        var lote = (await VariosAsync(otro, ajeno.Valor.DocumentoId, doc, otro)).Valor;
        Assert.Equal(
            [new SaldoDeDocumentoDeVenta(otro, segundo.Valor.Folio, "confirmado", 616.00m, false, 616.00m, lote[0].Version), uno],
            lote);
        Assert.Empty((await VariosAsync()).Valor);

        var otraVez = await w.M.E.EnProcesoAsync(w.M.Cajero, s => s.GetRequiredService<ISaldoDeDocumentos>().PasarSaldoACreditoAsync(doc, null, CancellationToken.None));
        Assert.Equal("ven.documento.sin_saldo", otraVez.Error?.Codigo);
        Assert.Equal(1, await w.M.E.ContarAsync("fin_documento_cobrar", $"documento_venta_id = UUID_TO_BIN('{doc}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_TAL_012_cancelado_el_documento_el_mismo_origen_deja_crear_otro_nuevo()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var origen = Guid.CreateVersion7();
        var primero = await CrearDocumentoAsync(w, Comando(w, origen, 616.00m));
        Assert.True(primero.EsCorrecto, primero.Error?.Mensaje);

        var cancelado = await w.M.CancelarAutorizadaAsync(primero.Valor.DocumentoId.ToString());
        Assert.True(cancelado.Estado == HttpStatusCode.OK, cancelado.Texto);

        // El cancelado libera el origen (ven/0010): no se responde el viejo.
        var segundo = await CrearDocumentoAsync(w, Comando(w, origen, 616.00m));
        Assert.True(segundo.EsCorrecto, segundo.Error?.Mensaje);
        Assert.False(segundo.Valor.YaExistia);
        Assert.NotEqual(primero.Valor.DocumentoId, segundo.Valor.DocumentoId);
        Assert.NotEqual(primero.Valor.Folio, segundo.Valor.Folio);
        Assert.Equal(616.00m, segundo.Valor.SaldoPorPagar);
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"origen_id = UUID_TO_BIN('{origen}') AND estado = 'cancelado'"));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"origen_id = UUID_TO_BIN('{origen}') AND estado = 'confirmado'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_003_un_faltante_en_una_linea_no_surtida_por_el_origen_no_crea_documento()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var origen = Guid.CreateVersion7();
        var folioAntes = await w.M.E.FolioSiguienteAsync();
        var comando = Comando(w, origen, 1196.00m, cantidadRefaccion: 6m); // hay 5 en existencia
        comando = comando with { Lineas = [comando.Lineas[0] with { SurtidaPorOrigen = false, CostoUnitario = null }, comando.Lineas[1]] };

        var r = await CrearDocumentoAsync(w, comando);

        Assert.Equal("BR-VEN-003", r.Error?.Codigo);
        Assert.Equal(0, await w.M.E.ContarAsync("ven_documento", $"origen_id = UUID_TO_BIN('{origen}')"));
        Assert.Equal(folioAntes, await w.M.E.FolioSiguienteAsync());
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_un_cliente_bloqueado_para_ventas_no_recibe_documento_por_origen()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var bloqueo = await w.M.E.PublicarAsync($"/api/v1/ter/terceros/{w.Cliente}/bloquear", w.M.T.Admin, new { bloqueadoVentas = true, bloqueadoCompras = false, motivo = "Prueba", version = 1 });
        Assert.True(bloqueo.Estado == HttpStatusCode.OK, bloqueo.Texto);
        var origen = Guid.CreateVersion7();

        var r = await CrearDocumentoAsync(w, Comando(w, origen, 616.00m));

        Assert.Equal("ven.cliente.bloqueado", r.Error?.Codigo);
        Assert.Equal(0, await w.M.E.ContarAsync("ven_documento", $"origen_id = UUID_TO_BIN('{origen}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_T4_un_documento_con_parte_a_credito_no_se_pasa_otra_vez()
    {
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        _ = await w.M.E.LineaOkAsync(w.M.AdminFin, w.Cliente, 5000m, 30);
        var creado = await CrearDocumentoAsync(w, Comando(w, Guid.CreateVersion7(), 616.00m));
        Assert.True(creado.EsCorrecto, creado.Error?.Mensaje);
        var doc = creado.Valor.DocumentoId;
        // Estado preparado a mano: una parte a crédito (200) y el resto todavía por pagar.
        await w.M.E.EjecutarAsync($"UPDATE ven_documento SET a_credito = 1, importe_a_credito = 200.00, saldo_por_pagar = 416.00 WHERE id = UUID_TO_BIN('{doc}')");

        var r = await w.M.E.EnProcesoAsync(w.M.Cajero, s => s.GetRequiredService<ISaldoDeDocumentos>().PasarSaldoACreditoAsync(doc, null, CancellationToken.None));

        Assert.Equal("core.datos_invalidos", r.Error?.Codigo);
        Assert.Equal(0, await w.M.E.ContarAsync("fin_documento_cobrar", $"documento_venta_id = UUID_TO_BIN('{doc}')"));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{doc}') AND importe_a_credito = 200.00 AND saldo_por_pagar = 416.00"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_TAL_012_cincuenta_creaciones_a_la_vez_del_mismo_origen_dejan_un_documento_un_folio_un_anticipo_aplicado_y_un_evento()
    {
        const int Veces = 50;
        var w = await CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = w.M.E;
        var origen = Guid.CreateVersion7();
        var anticipo = Guid.CreateVersion7();
        var recibido = await w.M.E.EnProcesoAsync(
            w.M.Cajero, s => s.GetRequiredService<IAnticipos>().RecibirAsync(new RecibirAnticipoComando(anticipo, Guid.Parse(w.Cliente), new OrigenDeDocumento(Tipo, origen), null, "Prueba", 147.31m, null), CancellationToken.None));
        Assert.True(recibido.EsCorrecto, recibido.Error?.Mensaje);
        var antes = await w.M.E.ConsultarEscalarAsync<long>("SELECT COALESCE(MAX(secuencia), 0) FROM syn_bandeja_salida");
        var folioAntes = await w.M.E.FolioSiguienteAsync();

        // Como el módulo de origen: dueño de su transacción, con el único reintento de la plataforma. Cada una con otros identificadores.
        Task<Resultado<DocumentoPorOrigenCreado>> ModuloDeOrigen(CrearDocumentoPorOrigenComando comando) =>
            w.M.E.EnOperacionAsync(async s =>
            {
                var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(w.M.Cajero, CancellationToken.None);
                Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
                var operacion = s.GetRequiredService<IConexionOperacion>();
                return await ReintentoDeOperacion.EjecutarAsync(
                    operacion, "prueba.origen",
                    (_, c) => operacion.EjecutarAsync(ct => s.GetRequiredService<IDocumentosPorOrigen>().CrearAsync(comando, ct), c),
                    null, CancellationToken.None);
            });

        var comandos = Enumerable.Range(0, Veces).Select(_ => Comando(w, origen, 616.00m, anticipos: [new AnticipoAAplicar(anticipo, 147.31m)])).ToList();
        var resultados = await Task.WhenAll(comandos.Select(c => Task.Run(() => ModuloDeOrigen(c))));

        Assert.All(resultados, r => Assert.True(r.EsCorrecto, r.Error?.Mensaje));
        _ = Assert.Single(resultados.Select(r => r.Valor.DocumentoId).Distinct());
        _ = Assert.Single(resultados, r => !r.Valor.YaExistia);
        Assert.All(resultados, r => Assert.Equal(468.69m, r.Valor.SaldoPorPagar));
        Assert.Equal(1, await w.M.E.ContarAsync("ven_documento", $"origen_id = UUID_TO_BIN('{origen}')"));
        Assert.Equal(folioAntes + 1, await w.M.E.FolioSiguienteAsync());
        Assert.Equal(1, await w.M.E.ContarAsync("ven_anticipo_aplicacion", $"anticipo_id = UUID_TO_BIN('{anticipo}')"));
        Assert.Equal(1, await w.M.E.ContarAsync("syn_bandeja_salida", $"secuencia > {antes} AND tipo = 'ven.documento.confirmado'"));
    }
}
