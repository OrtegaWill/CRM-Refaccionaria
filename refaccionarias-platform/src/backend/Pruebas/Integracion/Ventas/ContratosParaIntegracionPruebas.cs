using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>SPEC-FIS-001 §6.1, contrato C1 (<c>IDocumentosParaIntegracion</c>), llamado sin sesión. Datos ficticios; los importes esperados van escritos a mano (L4).</summary>
public sealed class ContratosParaIntegracionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;
    private static readonly Guid Sucursal = EscenarioDeSesion.SucursalId;

    /// <summary>La sucursal propia con otra empresa y la empresa propia con otra sucursal: cada pareja deja de estar vacía si se quita su filtro.</summary>
    private static readonly (Guid Empresa, Guid Sucursal)[] Ajenos =
    [
        (EscenarioDeSesion.OtraEmpresaId, Sucursal),
        (Empresa, EscenarioDeSesion.OtraSucursalId),
    ];

    private Task<MundoDeCorrecciones> MundoAsync() => EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static Task<T> ContratoAsync<T>(MundoDeCorrecciones m, Func<IDocumentosParaIntegracion, Task<T>> trabajo) =>
        m.E.EnOperacionAsync(s => trabajo(s.GetRequiredService<IDocumentosParaIntegracion>()));

    private static Task FechaAsync(MundoDeCorrecciones m, string documento, string fecha) =>
        m.E.EjecutarAsync($"UPDATE ven_documento SET fecha_local = '{fecha}' WHERE id = UUID_TO_BIN('{documento}')");

    [Fact(Timeout = 240_000)]
    public async Task C1_el_documento_sale_como_en_la_consulta_con_sesion_sin_costo_y_con_fecha_local_saldo_a_favor_y_anticipos()
    {
        var m = await MundoAsync();
        using var escenario = m.E;
        var p = await m.E.ProductoAsync(m.T, "INT-1", 100m, existencia: 10m, costo: 47.31m);
        var doc = await m.VenderAsync([new(p, 1m)]);
        var cancelado = await m.VenderAsync([new(p, 2m)]);
        Assert.True((await m.CancelarAutorizadaAsync(cancelado)).Estado == System.Net.HttpStatusCode.OK);
        await FechaAsync(m, doc, "2026-01-15");
        await m.E.EjecutarAsync($"UPDATE ven_documento SET importe_saldo_favor = 12.34, importe_anticipos = 23.45 WHERE id = UUID_TO_BIN('{doc}')");
        await m.E.EjecutarAsync(
            "INSERT INTO ven_documento_linea_autorizacion (id, empresa_id, linea_id, accion, excepcion, autorizacion_id, autorizador_id, heredada) "
            + "SELECT UUID_TO_BIN(UUID()), l.empresa_id, l.id, 'ven.precio.autorizar', 'precio', UUID_TO_BIN(UUID()), d.vendedor_id, 0 FROM ven_documento_linea l JOIN ven_documento d ON d.id = l.documento_id "
            + $"WHERE l.documento_id = UUID_TO_BIN('{doc}')");

        var r = await ContratoAsync(m, c => c.ObtenerAsync(Empresa, Sucursal, Guid.Parse(doc), CancellationToken.None));

        Assert.NotNull(r);
        Assert.Equal((new DateOnly(2026, 1, 15), 12.34m, 23.45m), (r.FechaLocal, r.ImporteSaldoFavor, r.ImporteAnticipos));
        var linea = Assert.Single(r.Documento.Lineas);
        // Los seis decimales guardados, sin llevarlos a centavos (100 con 16 % incluido).
        Assert.Equal((86.206897m, 100m), (linea.Base, linea.Importe));
        Assert.Equal(13.793103m, Assert.Single(linea.Impuestos).Monto);
        Assert.Null(linea.CostoUnitario);
        Assert.Null(linea.Margen);
        Assert.Single(linea.Autorizaciones);

        foreach (var id in new[] { doc, cancelado })
        {
            var conSesion = (await m.E.ComoAsync(m.Cajero, async s => Plataforma.Compartido.Resultado.Correcto((await s.GetRequiredService<IConsultaDeDocumentos>().ObtenerAsync(Guid.Parse(id), CancellationToken.None))!))).Valor;
            var sinCosto = conSesion with { Lineas = [.. conSesion.Lineas.Select(l => l with { CostoUnitario = null, Margen = null })] };
            var sinSesion = (await ContratoAsync(m, c => c.ObtenerAsync(Empresa, Sucursal, Guid.Parse(id), CancellationToken.None)))!;
            Assert.Equal(JsonSerializer.Serialize(sinCosto), JsonSerializer.Serialize(sinSesion.Documento));
        }

        var anulado = (await ContratoAsync(m, c => c.ObtenerAsync(Empresa, Sucursal, Guid.Parse(cancelado), CancellationToken.None)))!;
        Assert.Equal("cancelado", anulado.Documento.Estado);
        Assert.Equal("Motivo CANCEL", anulado.Documento.Cancelacion!.Motivo);
    }

    [Fact(Timeout = 240_000)]
    public async Task C1_aislamiento_un_documento_y_sus_devoluciones_de_otra_empresa_o_sucursal_no_existen()
    {
        var m = await MundoAsync();
        using var escenario = m.E;
        var p = await m.E.ProductoAsync(m.T, "INT-2", 100m, existencia: 10m);
        var doc = await m.VenderAsync([new(p, 2m)]);
        var linea = (await ContratoAsync(m, c => c.ObtenerAsync(Empresa, Sucursal, Guid.Parse(doc), CancellationToken.None)))!.Documento.Lineas[0].Id.ToString();
        var devuelta = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(linea, 1m)], "reembolso");
        Assert.True(devuelta.Estado == System.Net.HttpStatusCode.Created, devuelta.Texto);
        await FechaAsync(m, doc, "2026-01-15");
        var id = Guid.Parse(doc);
        var dia = new DateOnly(2026, 1, 15);
        var antes = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.NotNull(await ContratoAsync(m, c => c.ObtenerAsync(Empresa, Sucursal, id, CancellationToken.None)));
        Assert.Single(await ContratoAsync(m, c => c.PorFechaLocalAsync(Empresa, Sucursal, dia, dia, null, 10, CancellationToken.None)));
        Assert.Single(await ContratoAsync(m, c => c.DevolucionesAsync(Empresa, Sucursal, [id], CancellationToken.None)));
        Assert.Single(await ContratoAsync(m, c => c.DevolucionesDesdeAsync(Empresa, Sucursal, antes, null, 10, CancellationToken.None)));
        foreach (var (empresa, sucursal) in Ajenos)
        {
            Assert.Null(await ContratoAsync(m, c => c.ObtenerAsync(empresa, sucursal, id, CancellationToken.None)));
            Assert.Empty(await ContratoAsync(m, c => c.PorFechaLocalAsync(empresa, sucursal, dia, dia, null, 10, CancellationToken.None)));
            Assert.Empty(await ContratoAsync(m, c => c.DevolucionesAsync(empresa, sucursal, [id], CancellationToken.None)));
            Assert.Empty(await ContratoAsync(m, c => c.DevolucionesDesdeAsync(empresa, sucursal, antes, null, 10, CancellationToken.None)));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task C1_por_fecha_local_ordena_por_fecha_e_identificador_pagina_sin_saltos_e_incluye_los_cancelados()
    {
        var m = await MundoAsync();
        using var escenario = m.E;
        var p = await m.E.ProductoAsync(m.T, "INT-3", 100m, existencia: 20m);
        var ids = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add(await m.VenderAsync([new(p, 1m)]));
        }

        // El orden del texto canónico es el de BINARY(16). El identificador menor lleva la fecha mayor: manda la fecha.
        ids.Sort(StringComparer.Ordinal);
        // Se cancela antes de mover las fechas: después, el plazo ya habría pasado.
        Assert.True((await m.CancelarAutorizadaAsync(ids[2])).Estado == System.Net.HttpStatusCode.OK);
        await FechaAsync(m, ids[0], "2026-01-11");
        await FechaAsync(m, ids[1], "2026-01-10");
        await FechaAsync(m, ids[2], "2026-01-10");
        await FechaAsync(m, ids[3], "2026-01-09");
        await FechaAsync(m, ids[4], "2026-01-12");
        var desde = new DateOnly(2026, 1, 10);
        var hasta = new DateOnly(2026, 1, 11);

        var vistos = new List<DocumentoParaIntegracion>();
        Guid? cursor = null;
        for (var vuelta = 0; vuelta < 5; vuelta++)
        {
            var despues = cursor;
            var pagina = await ContratoAsync(m, c => c.PorFechaLocalAsync(Empresa, Sucursal, desde, hasta, despues, 1, CancellationToken.None));
            if (pagina.Count == 0)
            {
                break;
            }

            vistos.Add(Assert.Single(pagina));
            cursor = pagina[0].Documento.Id;
        }

        Assert.Equal([ids[1], ids[2], ids[0]], vistos.Select(v => v.Documento.Id.ToString()));
        Assert.Equal(["confirmado", "cancelado", "confirmado"], vistos.Select(v => v.Documento.Estado));
        var juntos = await ContratoAsync(m, c => c.PorFechaLocalAsync(Empresa, Sucursal, desde, hasta, null, 10, CancellationToken.None));
        Assert.Equal([ids[1], ids[2], ids[0]], juntos.Select(v => v.Documento.Id.ToString()));
        Assert.All(juntos, v => Assert.Single(v.Documento.Lineas));
        Assert.Empty(await ContratoAsync(m, c => c.PorFechaLocalAsync(Empresa, Sucursal, desde, hasta, Guid.CreateVersion7(), 10, CancellationToken.None)));
    }

    [Fact(Timeout = 240_000)]
    public async Task C1_las_devoluciones_salen_con_sus_importes_guardados_lineas_e_impuestos_y_se_paginan_desde_un_momento()
    {
        var m = await MundoAsync();
        using var escenario = m.E;
        var p = await m.E.ProductoAsync(m.T, "INT-4", 100m, existencia: 20m);
        var doc = await m.VenderAsync([new(p, 3m)]);
        var linea = (await ContratoAsync(m, c => c.ObtenerAsync(Empresa, Sucursal, Guid.Parse(doc), CancellationToken.None)))!.Documento.Lineas[0].Id;
        var ids = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var devolucion = EscenarioVentas.NuevoId();
            var r = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(linea.ToString(), 1m)], "reembolso", devolucion);
            Assert.True(r.Estado == System.Net.HttpStatusCode.Created, r.Texto);
            ids.Add(devolucion);
        }

        // Dos comparten momento y desempata el identificador; la del identificador menor es la más reciente.
        ids.Sort(StringComparer.Ordinal);
        string Momento(string id, string momento) => $"UPDATE ven_devolucion SET creado_en = '{momento}' WHERE id = UUID_TO_BIN('{id}')";
        await m.E.EjecutarAsync(Momento(ids[0], "2026-02-02 10:00:00.000"));
        await m.E.EjecutarAsync(Momento(ids[1], "2026-02-01 10:00:00.500"));
        await m.E.EjecutarAsync(Momento(ids[2], "2026-02-01 10:00:00.500"));
        // Importes distintos entre sí para que ninguno pueda salir en el lugar de otro.
        await m.E.EjecutarAsync(
            "UPDATE ven_devolucion SET importe = 100, importe_saldo_pendiente = 40.01, importe_credito = 30.02, importe_caja = 29.97, importe_reembolsado = 11.11, importe_saldo_favor = 18.86 "
            + $"WHERE id = UUID_TO_BIN('{ids[1]}')");
        var desde = new DateTimeOffset(2026, 2, 1, 10, 0, 0, 500, TimeSpan.Zero);

        var todas = await ContratoAsync(m, c => c.DevolucionesAsync(Empresa, Sucursal, [Guid.Parse(doc)], CancellationToken.None));
        Assert.Equal([ids[1], ids[2], ids[0]], todas.Select(d => d.Id.ToString()));
        var d1 = todas[0];
        Assert.Equal((Guid.Parse(doc), 100m, 11.11m, 18.86m, 30.02m, 40.01m), (d1.DocumentoId, d1.Importe, d1.Reembolsado, d1.ASaldoFavor, d1.ACredito, d1.ASaldoPendiente));
        Assert.NotEmpty(d1.Folio);
        Assert.Equal(desde, d1.CreadoEn);
        var devuelta = Assert.Single(d1.Lineas);
        // Una pieza de 100 con 16 % incluido, a centavos.
        Assert.Equal((linea, 1m, 100m, 86.21m), (devuelta.LineaId, devuelta.Cantidad, devuelta.Importe, devuelta.Base));
        var impuesto = Assert.Single(devuelta.Impuestos);
        Assert.Equal(("IVA16", 16m, 13.79m), (impuesto.Clave, impuesto.Tasa, impuesto.Monto));

        var primera = await ContratoAsync(m, c => c.DevolucionesDesdeAsync(Empresa, Sucursal, desde, null, 1, CancellationToken.None));
        Assert.Equal(ids[1], Assert.Single(primera).Id.ToString());
        var resto = await ContratoAsync(m, c => c.DevolucionesDesdeAsync(Empresa, Sucursal, desde, Guid.Parse(ids[1]), 10, CancellationToken.None));
        Assert.Equal([ids[2], ids[0]], resto.Select(d => d.Id.ToString()));
        Assert.All(resto, d => Assert.Single(d.Lineas));
        var posteriores = await ContratoAsync(m, c => c.DevolucionesDesdeAsync(Empresa, Sucursal, desde.AddMilliseconds(1), null, 10, CancellationToken.None));
        Assert.Equal(ids[0], Assert.Single(posteriores).Id.ToString());
        Assert.Empty(await ContratoAsync(m, c => c.DevolucionesDesdeAsync(Empresa, Sucursal, desde, Guid.CreateVersion7(), 10, CancellationToken.None)));
    }
}
