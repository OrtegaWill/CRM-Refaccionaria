using System.Net;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-798 (SPEC-INV-002 §7; BR-INV-001, BR-INV-006, BR-CORE-004 y BR-CORE-011): acciones sobre el mismo ajuste, o sobre ajustes de la misma existencia, que llegan a la vez. Las peticiones salen
/// juntas desde una barrera y cada caso se repite <see cref="Vueltas"/> veces con un ajuste nuevo. Se afirma el conjunto de resultados (quién gana no importa) y los invariantes por SQL: estado
/// del ajuste, movimientos y existencia. Códigos y rutas con literales propios (L4); datos ficticios.
/// </summary>
public sealed class AjustesConcurrentesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Vueltas = 3;

    /// <summary>
    /// IT-813: víctima de un bloqueo mutuo de MySQL tras agotar los reintentos; no deja efecto alguno y el estado final es el mismo que si la otra hubiera ganado sola. Sin clave de
    /// idempotencia, INV es dueño de la transacción y traduce el agotamiento a <c>inv.operacion.reintentable</c>; dentro del filtro de idempotencia responde el del anfitrión.
    /// </summary>
    private static bool EsReintentable(RespuestaHttp q) => q.Estado == HttpStatusCode.Conflict && q.Codigo is "inv.operacion.reintentable" or "core.operacion.reintentable";

    private static bool Pierde(RespuestaHttp q, HttpStatusCode estado, string codigo) => (q.Estado, q.Codigo) == (estado, codigo) || EsReintentable(q);

    private sealed record Marco(EscenarioDeSesion E, string Admin, string Solicita, string C, string D, string Almacen, string Unidad, string P, string Motivo);

    private async Task<Marco> PrepararAsync(decimal existencia = 40m)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();

        // «Solicita» pide ajustes y, para IT798_6, también tiene el permiso de autorizar (sin tope); C y D autorizan sin tope y no piden.
        var solicita = await e.UsuarioConLimiteAsync(
            "pide", [PermisosDeInventarios.AjusteSolicitar, PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        var c = await e.UsuarioConLimiteAsync("jefe-c", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        var d = await e.UsuarioConLimiteAsync("jefe-d", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        await e.SerieAsync(admin, "inv.ajuste");
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var p = await e.ProductoAsync(admin, unidad, "AJC-P");
        Assert.True((await e.EntradaAsync(admin, p, almacen, existencia, 6m)).EsCorrecto);
        return new Marco(e, admin, solicita, c, d, almacen, unidad, p, await e.MotivoAsync(admin));
    }

    private static async Task<string> AjusteAsync(Marco m, string? concepto = null, decimal cantidad = 5m)
    {
        var r = await m.E.PublicarAsync(
            "/api/v1/inv/ajustes", m.Solicita,
            new { clase = "merma", almacenId = m.Almacen, motivoId = m.Motivo, lineas = new[] { new { conceptoId = concepto ?? m.P, sentido = -1, cantidad } } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static Task<RespuestaHttp> AutorizarAsync(Marco m, string ajuste, string token, int version) =>
        m.E.PublicarAsync($"/api/v1/inv/ajustes/{ajuste}/autorizar", token, new { version });

    private static Task<RespuestaHttp> RechazarAsync(Marco m, string ajuste, string token, int version) =>
        m.E.PublicarAsync($"/api/v1/inv/ajustes/{ajuste}/rechazar", token, new { version, motivo = "No procede" });

    private static async Task<int> VersionAsync(Marco m, string ajuste)
    {
        var r = await m.E.ObtenerAsync($"/api/v1/inv/ajustes/{ajuste}", m.Admin);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static Task<string> EstadoAsync(Marco m, string ajuste) =>
        m.E.ConsultarEscalarAsync<string>($"SELECT estado FROM inv_ajuste WHERE id = UUID_TO_BIN('{ajuste}')");

    /// <summary>Suelta las operaciones juntas desde una barrera y espera a todas, con tope: un interbloqueo falla en vez de colgar.</summary>
    private static async Task<T[]> JuntasAsync<T>(params Func<Task<T>>[] operaciones)
    {
        var barrera = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = operaciones.Select(o => Task.Run(async () =>
        {
            await barrera.Task;
            return await o();
        })).ToArray();
        barrera.SetResult();
        return await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(60));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT798_1_dos_autorizaciones_del_mismo_ajuste_con_la_misma_version_aplican_una_sola_vez()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var movimientos = await e.ContarAsync("inv_movimiento");
        for (var v = 0; v < Vueltas; v++)
        {
            var ajuste = await AjusteAsync(m);
            var r = await JuntasAsync(() => AutorizarAsync(m, ajuste, m.C, 1), () => AutorizarAsync(m, ajuste, m.D, 1));
            Assert.Equal(1, r.Count(q => q.Estado == HttpStatusCode.OK));
            var perdedora = r.Single(q => q.Estado != HttpStatusCode.OK);
            Assert.True(Pierde(perdedora, HttpStatusCode.Conflict, "core.version_obsoleta"), perdedora.Texto);

            movimientos++;
            Assert.Equal("autorizado", await EstadoAsync(m, ajuste));
            Assert.Equal(40m - 5m * (v + 1), await e.ExistenciaAsync(m.P, m.Almacen)); // una sola vez por ajuste
            Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
            Assert.Equal(v + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.ajuste.autorizado'"));
            Assert.Equal(v + 1, await e.ContarAsync("core_bitacora", "entidad = 'inv_ajuste' AND accion = 'autorizar'"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT798_2_autorizar_y_rechazar_a_la_vez_dejan_un_solo_final_y_el_saldo_que_le_corresponde()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var movimientos = await e.ContarAsync("inv_movimiento");
        var saldo = 40m;
        for (var v = 0; v < Vueltas; v++)
        {
            var ajuste = await AjusteAsync(m);
            var r = await JuntasAsync(() => AutorizarAsync(m, ajuste, m.C, 1), () => RechazarAsync(m, ajuste, m.D, 1));
            var (autorizar, rechazar) = (r[0], r[1]);
            Assert.Equal(1, r.Count(q => q.Estado == HttpStatusCode.OK));
            var perdedora = r.Single(q => q.Estado != HttpStatusCode.OK);
            Assert.True(Pierde(perdedora, HttpStatusCode.Conflict, "core.version_obsoleta"), perdedora.Texto);

            if (autorizar.Estado == HttpStatusCode.OK)
            {
                saldo -= 5m;
                movimientos++;
                Assert.Equal("autorizado", await EstadoAsync(m, ajuste));
            }
            else
            {
                Assert.Equal(HttpStatusCode.OK, rechazar.Estado);
                Assert.Equal("rechazado", await EstadoAsync(m, ajuste));
            }

            Assert.Equal(saldo, await e.ExistenciaAsync(m.P, m.Almacen));
            Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));

            // Con la versión vigente, el ajuste ya resuelto no admite la otra acción: no se autoriza lo rechazado ni se rechaza lo autorizado.
            var vigente = await VersionAsync(m, ajuste);
            var otraVez = await JuntasAsync(() => AutorizarAsync(m, ajuste, m.C, vigente), () => RechazarAsync(m, ajuste, m.D, vigente));
            Assert.All(otraVez, q => Assert.True(q.Codigo == "inv.ajuste.transicion_invalida" || EsReintentable(q), q.Texto));
            Assert.Equal(saldo, await e.ExistenciaAsync(m.P, m.Almacen));
            Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        }

        // Nunca ambos finales en el mismo ajuste.
        Assert.Equal(Vueltas, await e.ContarAsync("inv_ajuste", "estado IN ('autorizado', 'rechazado')"));
        Assert.Equal(Vueltas, await e.ContarAsync("syn_bandeja_salida", "tipo IN ('inv.ajuste.autorizado', 'inv.ajuste.rechazado')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT798_3_dos_rechazos_a_la_vez_dejan_un_solo_rechazo_y_una_bitacora()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var movimientos = await e.ContarAsync("inv_movimiento");
        for (var v = 0; v < Vueltas; v++)
        {
            var ajuste = await AjusteAsync(m);
            var r = await JuntasAsync(() => RechazarAsync(m, ajuste, m.C, 1), () => RechazarAsync(m, ajuste, m.D, 1));
            Assert.Equal(1, r.Count(q => q.Estado == HttpStatusCode.OK));
            var perdedora = r.Single(q => q.Estado != HttpStatusCode.OK);
            Assert.True(Pierde(perdedora, HttpStatusCode.Conflict, "core.version_obsoleta"), perdedora.Texto);
            Assert.Equal("rechazado", await EstadoAsync(m, ajuste));
            Assert.Equal(v + 1, await e.ContarAsync("core_bitacora", "entidad = 'inv_ajuste' AND accion = 'rechazar'"));
            Assert.Equal(v + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.ajuste.rechazado'"));

            // Rechazado, con la versión vigente ya no se autoriza ni se rechaza otra vez.
            var vigente = await VersionAsync(m, ajuste);
            Assert.Equal("inv.ajuste.transicion_invalida", (await AutorizarAsync(m, ajuste, m.C, vigente)).Codigo);
            Assert.Equal("inv.ajuste.transicion_invalida", (await RechazarAsync(m, ajuste, m.D, vigente)).Codigo);
        }

        Assert.Equal(40m, await e.ExistenciaAsync(m.P, m.Almacen));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(Vueltas, await e.ContarAsync("core_bitacora", "entidad = 'inv_ajuste' AND accion = 'rechazar'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT798_4_dos_ajustes_a_la_vez_por_la_misma_existencia_nunca_dejan_el_saldo_negativo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        for (var v = 0; v < Vueltas; v++)
        {
            var pieza = await e.ProductoAsync(m.Admin, m.Unidad, $"AJC-N{v}");
            Assert.True((await e.EntradaAsync(m.Admin, pieza, m.Almacen, 5m, 6m)).EsCorrecto);
            var (uno, otro) = (await AjusteAsync(m, pieza), await AjusteAsync(m, pieza));
            var movimientos = await e.ContarAsync("inv_movimiento");

            // Cada ajuste pide sacar las cinco piezas; solo una salida cabe y la otra se rechaza por falta de existencia, sin tocar nada.
            var r = await JuntasAsync(() => AutorizarAsync(m, uno, m.C, 1), () => AutorizarAsync(m, otro, m.D, 1));
            Assert.Equal(1, r.Count(q => q.Estado == HttpStatusCode.OK));
            var perdedora = r.Single(q => q.Estado != HttpStatusCode.OK);
            Assert.True(Pierde(perdedora, HttpStatusCode.UnprocessableEntity, "BR-INV-006"), perdedora.Texto);
            Assert.Equal(0m, await e.ExistenciaAsync(pieza, m.Almacen));
            Assert.Equal(movimientos + 1, await e.ContarAsync("inv_movimiento"));
            Assert.Equal(1, await e.ContarAsync("inv_ajuste", $"estado = 'autorizado' AND id IN (UUID_TO_BIN('{uno}'), UUID_TO_BIN('{otro}'))"));
            Assert.Equal(1, await e.ContarAsync("inv_ajuste", $"estado = 'solicitado' AND id IN (UUID_TO_BIN('{uno}'), UUID_TO_BIN('{otro}'))"));
        }

        Assert.Equal(0, await e.ContarAsync("inv_saldo", "existencia < 0"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT798_5_la_misma_clave_de_idempotencia_en_dos_solicitudes_simultaneas_crea_un_solo_ajuste()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        for (var v = 0; v < Vueltas; v++)
        {
            var (ajusteId, clave) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
            var cuerpo = new { ajusteId, clase = "merma", almacenId = m.Almacen, motivoId = m.Motivo, lineas = new[] { new { conceptoId = m.P, sentido = -1, cantidad = 5 } } };
            Task<RespuestaHttp> Pedir() => e.ConClaveAsync(HttpMethod.Post, "/api/v1/inv/ajustes", m.Solicita, cuerpo, clave);
            var r = await JuntasAsync(Pedir, Pedir);

            // Cada petición recibe el ajuste (201) o, si la otra va en curso, un 409 de «ya registrado»; nunca un segundo ajuste ni un error de servidor.
            Assert.All(r, q => Assert.True(q.Estado is HttpStatusCode.Created or HttpStatusCode.Conflict, q.Texto));
            Assert.All(r.Where(q => q.Estado == HttpStatusCode.Conflict), q => Assert.True(q.Codigo == "inv.ajuste.ya_registrado" || EsReintentable(q), q.Texto));
            var creadas = r.Where(q => q.Estado == HttpStatusCode.Created).ToArray();
            Assert.NotEmpty(creadas);
            Assert.All(creadas, q => Assert.Equal(ajusteId, q.Propiedad("id")));

            // Repetida después, la misma clave devuelve el mismo ajuste sin crear otro.
            var repetida = await Pedir();
            Assert.Equal(HttpStatusCode.Created, repetida.Estado);
            Assert.Equal(ajusteId, repetida.Propiedad("id"));
            Assert.Equal(1, await e.ContarAsync("inv_ajuste", $"id = UUID_TO_BIN('{ajusteId}')"));
            Assert.Equal(1, await e.ContarAsync("inv_ajuste_linea", $"ajuste_id = UUID_TO_BIN('{ajusteId}')"));
            Assert.Equal(v + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.ajuste.solicitado'"));
        }

        Assert.Equal(Vueltas, await e.ContarAsync("inv_ajuste"));
        Assert.Equal(40m, await e.ExistenciaAsync(m.P, m.Almacen)); // pedir no mueve existencia
    }

    [Fact(Timeout = 240_000)]
    public async Task IT798_6_el_solicitante_no_puede_autorizar_a_la_vez_que_otro_autoriza_y_el_saldo_cambia_una_sola_vez()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var movimientos = await e.ContarAsync("inv_movimiento");
        var autorizados = 0;
        for (var v = 0; v < Vueltas; v++)
        {
            var ajuste = await AjusteAsync(m);
            var r = await JuntasAsync(() => AutorizarAsync(m, ajuste, m.Solicita, 1), () => AutorizarAsync(m, ajuste, m.C, 1));
            var (propia, ajena) = (r[0], r[1]);

            // El tercero autoriza (la autoautorización fallida del solicitante se revierte entera) salvo que sea la víctima de un bloqueo mutuo (IT-813, 409 reintentable): entonces
            // no se aplica nada y el ajuste sigue solicitado. El solicitante nunca autoriza.
            var autorizo = ajena.Estado == HttpStatusCode.OK;
            Assert.True(autorizo || EsReintentable(ajena), ajena.Texto);
            Assert.NotEqual(HttpStatusCode.OK, propia.Estado);
            Assert.True(propia.Codigo is "inv.ajuste.autoautorizacion_no_permitida" or "core.version_obsoleta" || EsReintentable(propia), propia.Texto);
            if (autorizo)
            {
                autorizados++;
                movimientos++;
            }

            Assert.Equal(autorizo ? "autorizado" : "solicitado", await EstadoAsync(m, ajuste));
            Assert.Equal(0, await e.ContarAsync("inv_ajuste", $"id = UUID_TO_BIN('{ajuste}') AND autoautorizada = 1"));
            Assert.Equal(40m - 5m * autorizados, await e.ExistenciaAsync(m.P, m.Almacen));
            Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        }
    }
}
