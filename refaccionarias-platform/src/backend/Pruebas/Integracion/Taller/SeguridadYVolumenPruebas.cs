using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-398 (OC-07), criterios 11, 12, 14 y 15 (SPEC-TAL-001 §6.1; NFR-PRO-04; BR-CORE-001, 002 y 008): aislamiento por sucursal de la orden, su bitácora, su recepción y sus fotografías, permisos,
/// procesos abiertos y consultas por página con volumen. Datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class SeguridadYVolumenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string EntidadIngreso = "tal_orden_ingreso";
    private readonly string _carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it398s-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: _carpeta);

    [Fact(Timeout = 180_000)]
    public async Task NFR_PRO_04_una_orden_de_otra_sucursal_su_bitacora_su_recepcion_y_sus_fotografias_responden_404()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var id = (await m.AbiertaAsync()).Propiedad("id")!;
        var foto = await EscenarioTaller.ArchivoAsync(e, _carpeta, EntidadIngreso, id);
        var ruta = $"{EscenarioTaller.Ruta}/{id}";
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/core/archivos/{foto}", m.Lector)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/core/archivos?entidad={EntidadIngreso}&entidadId={id}", m.Lector)).Estado);

        // La orden pasa a otra sucursal de la misma empresa: para la sesión ya no existe, ni ella ni lo que cuelga de ella.
        var otra = EscenarioDeSesion.OtraSucursalId;
        foreach (var tabla in new[] { "tal_orden", "tal_recepcion", "tal_orden_evento" })
        {
            await e.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{otra}')");
        }

        await e.EjecutarAsync($"UPDATE core_archivo SET sucursal_id = UUID_TO_BIN('{otra}')");
        var respuestas = new[]
        {
            await e.ObtenerAsync(ruta, m.Lector), await e.ObtenerAsync(ruta + "/bitacora", m.Lector), await e.ObtenerAsync(ruta + "/recepcion", m.Lector), await e.ObtenerAsync(ruta + "/recepcion/pdf", m.Lector),
            await e.ReemplazarAsync(ruta, m.Asesor, new { motivoIngreso = "x", version = 1 }), await e.ReemplazarAsync(ruta + "/recepcion", m.Asesor, new { version = 1 }),
            await e.PublicarAsync(ruta + "/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "x", version = 1 }),
            await e.ObtenerAsync($"/api/v1/core/archivos/{foto}", m.Lector), await e.ObtenerAsync($"/api/v1/core/archivos?entidad={EntidadIngreso}&entidadId={id}", m.Lector),
        };

        Assert.All(respuestas, r => Assert.True(r.Estado == HttpStatusCode.NotFound, r.Estado + " " + r.Texto));
        Assert.All(respuestas.Take(7), r => Assert.Equal("core.no_existe", r.Codigo));
        var lista = await e.ObtenerAsync(EscenarioTaller.Ruta, m.Lector);
        Assert.Equal(0, lista.Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task Sin_tal_orden_abrir_responde_403_en_abrir_editar_y_aceptar_y_con_consultar_se_lee()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var id = (await m.AbiertaAsync()).Propiedad("id")!;
        var (_, sinNada) = await e.UsuarioSinPermisosConSesionAsync();
        var ruta = $"{EscenarioTaller.Ruta}/{id}";

        var denegadas = new[]
        {
            await m.AbrirAsync(token: m.Lector), await e.ReemplazarAsync(ruta, m.Lector, new { motivoIngreso = "x", version = 1 }), await e.ReemplazarAsync(ruta + "/recepcion", m.Lector, new { version = 1 }),
            await e.PublicarAsync(ruta + "/recepcion/aceptacion", m.Lector, new { sinAceptacionMotivo = "x", version = 1 }), await e.ObtenerAsync(EscenarioTaller.Ruta, sinNada), await e.ObtenerAsync(ruta, sinNada),
            await e.ObtenerAsync(ruta + "/bitacora", sinNada), await e.ObtenerAsync(ruta + "/recepcion/pdf", sinNada),
        };

        Assert.All(denegadas, r => Assert.True(r.Estado == HttpStatusCode.Forbidden, r.Estado + " " + r.Texto));
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, m.Lector)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(EscenarioTaller.Ruta + "?q=" + (await e.ObtenerAsync(ruta, m.Lector)).Propiedad("folio"), m.Lector)).Estado);
        var bitacora = await e.ObtenerAsync(ruta + "/bitacora", m.Lector);
        Assert.Equal("abrir", bitacora.Cuerpo.GetProperty("datos")[0].GetProperty("accion").GetString());
        Assert.Equal("Persona asesor", bitacora.Cuerpo.GetProperty("datos")[0].GetProperty("usuario").GetString());
        var lector = await e.ObtenerAsync(ruta, m.Lector);
        Assert.Empty(lector.Cuerpo.GetProperty("acciones").EnumerateArray());
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_008_con_una_orden_abierta_tal_no_se_deshabilita_ni_su_sucursal_se_suspende_y_sin_ordenes_abiertas_no_hay_impedimento()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        Task<(List<string> Procesos, List<string> Suspension, List<string> OtraSucursal)> LeerAsync() => e.EnOperacionAsync<(List<string>, List<string>, List<string>)>(async s =>
        (
            [.. await s.GetServices<IProcesosAbiertos>().Single(p => p.Modulo == "tal").DescribirAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None)],
            (await Task.WhenAll(s.GetServices<IImpedimentoSuspension>().Select(i => i.MotivosAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, CancellationToken.None)))).SelectMany(x => x).ToList(),
            (await Task.WhenAll(s.GetServices<IImpedimentoSuspension>().Select(i => i.MotivosAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, CancellationToken.None)))).SelectMany(x => x).ToList()));

        var (vacioP, vacioS, _) = await LeerAsync();
        _ = await m.AbiertaAsync();
        var (procesos, suspension, otra) = await LeerAsync();
        await e.EjecutarAsync("UPDATE tal_orden SET estado = 'entregada', entregada_en = UTC_TIMESTAMP(3)");
        var (cerradaP, cerradaS, _) = await LeerAsync();
        await e.EjecutarAsync("UPDATE tal_orden SET estado = 'cancelada', entregada_en = NULL, cancelada_en = UTC_TIMESTAMP(3)");
        var (canceladaP, _, _) = await LeerAsync();

        Assert.Empty(vacioP);
        Assert.Empty(vacioS);
        Assert.Equal(["Hay 1 órdenes de servicio abiertas."], procesos);
        Assert.Equal(["Hay 1 órdenes de servicio abiertas."], suspension);
        Assert.Empty(otra);
        Assert.Empty(cerradaP);
        Assert.Empty(cerradaS);
        Assert.Empty(canceladaP);
    }

    private static async Task<long> ConsultasAsync(string cadena)
    {
        await using var c = new MySqlConnection(cadena);
        await c.OpenAsync();
        await using var cmd = new MySqlCommand("SHOW GLOBAL STATUS LIKE 'Com_select'", c);
        await using var l = await cmd.ExecuteReaderAsync();
        _ = await l.ReadAsync();
        return Convert.ToInt64(l.GetString(1), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact(Timeout = 280_000)]
    public async Task Con_20000_ordenes_la_lista_hace_un_numero_fijo_de_consultas_por_pagina()
    {
        using var e = await EscenarioAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        _ = await m.AbiertaAsync();
        var digitos = "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, unidad_descripcion, motivo_ingreso, asesor_id, creado_en) "
            + $"SELECT UNHEX(REPLACE(UUID(), '-', '')), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'S', 1000 + n, CONCAT('S', 1000 + n), 'recibida', UTC_TIMESTAMP(3), "
            + "UNHEX(REPLACE(UUID(), '-', '')), CONCAT('Cliente de volumen ', n), UNHEX(REPLACE(UUID(), '-', '')), UNHEX(REPLACE(UUID(), '-', '')), CONCAT('VOL-', n), 'Unidad de volumen', 'Motivo ficticio', (SELECT id FROM core_usuario LIMIT 1), "
            + $"UTC_TIMESTAMP(3) - INTERVAL n MINUTE FROM (SELECT a.d + 10 * b.d + 100 * c.d + 1000 * d.d + 10000 * f.d AS n FROM {digitos} a, {digitos} b, {digitos} c, {digitos} d, (SELECT 0 AS d UNION ALL SELECT 1) f) numeros");
        Assert.Equal(20_001, await e.ContarAsync("tal_orden"));

        // El mínimo de varias medidas descarta el ruido de otras bases del mismo servidor, que solo suma.
        async Task<long> MenorAsync(string consulta)
        {
            var menor = long.MaxValue;
            for (var i = 0; i < 3; i++)
            {
                var antes = await ConsultasAsync(e.Cadena);
                var r = await e.ObtenerAsync(consulta, m.Lector);
                Assert.Equal(HttpStatusCode.OK, r.Estado);
                var despues = await ConsultasAsync(e.Cadena);
                menor = Math.Min(menor, despues - antes - 1);
            }

            return menor;
        }

        var grande = await e.ObtenerAsync(EscenarioTaller.Ruta + "?q=volumen&pagina=1&tamano=50", m.Lector);
        Assert.Equal(50, grande.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(20_000, grande.Cuerpo.GetProperty("total").GetInt32());
        var con50 = await MenorAsync(EscenarioTaller.Ruta + "?q=volumen&pagina=1&tamano=50");
        var con5 = await MenorAsync(EscenarioTaller.Ruta + "?q=volumen&pagina=1&tamano=5");
        Assert.True(con50 <= con5 + 1, $"Con 50 renglones hizo {con50} consultas y con 5, {con5}.");
        Assert.True(con50 < 30, $"Hizo {con50} consultas por página.");
    }
}
