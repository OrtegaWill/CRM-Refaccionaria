using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1077 (SPEC-TAL-003 §6.1): si otra transacción que no bloquea la orden cierra la asignación entre la lectura y el <c>UPDATE</c> del retiro, este cambia 0 filas y debe responder 422
/// <c>tal.asignacion.no_retirable</c> sin tocar la orden, el renglón, la bitácora ni los eventos. Los literales van escritos aquí (L4) y los datos son ficticios.
/// </summary>
public sealed class RetiroDeAsignacionCerradaPorOtroPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task SPEC_TAL_003_el_retiro_que_no_cambia_ninguna_fila_falla_sin_efecto()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var (usuario, _) = await e.CrearUsuarioConRolAsync("tecnico-a", ["tal.orden.consultar", "tal.actividad.registrar"]);
        var tecnico = (await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = usuario.Id, especialidades = "Frenos" })).Propiedad("id")!;
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var ruta = $"{EscenarioTaller.Ruta}/{orden}";
        var aceptada = await e.PublicarAsync($"{ruta}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = 1 });
        Assert.True(aceptada.Estado == HttpStatusCode.OK, aceptada.Texto);

        async Task<int> VersionAsync() => (await e.ObtenerAsync(ruta, m.Asesor)).Cuerpo.GetProperty("version").GetInt32();

        async Task<string> AsignarAsync(string papel)
        {
            var r = await e.PublicarAsync($"{ruta}/asignaciones", m.Asesor, new { asignacionId = EscenarioTaller.NuevoId(), papel, tecnicoId = tecnico, version = await VersionAsync() });
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            return r.Cuerpo.GetProperty("asignacion").GetProperty("id").GetString()!;
        }

        Task<RespuestaHttp> RetirarAsync(string asignacion) => e.PublicarAsync($"{ruta}/asignaciones/{asignacion}/retirar", m.Asesor, new { motivo = "Terminó su parte" });

        _ = await AsignarAsync("diagnostico");
        var apoyo = await AsignarAsync("apoyo");
        var version = await VersionAsync();

        RespuestaHttp respuesta;
        await using (var otra = new MySqlConnection(e.Cadena))
        {
            await otra.OpenAsync();
            await using var tx = await otra.BeginTransactionAsync();
            await using (var cerrar = new MySqlCommand(
                $"UPDATE tal_asignacion SET hasta = desde + INTERVAL 1 SECOND, motivo_cambio = 'Cerrada por otro' WHERE id = UUID_TO_BIN('{apoyo}') AND hasta IS NULL", otra, tx))
            {
                Assert.Equal(1, await cerrar.ExecuteNonQueryAsync());
            }

            var retiro = RetirarAsync(apoyo);

            // La petición ya leyó la asignación abierta y su UPDATE espera la fila: sin verlo en MySQL, la prueba pasaría por vacío.
            var limite = DateTime.UtcNow.AddSeconds(30);
            while (await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                + "WHERE t.trx_state = 'LOCK WAIT' AND p.db = DATABASE() AND t.trx_query LIKE 'UPDATE tal_asignacion%'") == 0)
            {
                Assert.False(retiro.IsCompleted, "El retiro terminó sin esperar el bloqueo de la asignación.");
                Assert.True(DateTime.UtcNow < limite, "El retiro no llegó a esperar el bloqueo de la asignación.");
                await Task.Delay(250); // innodb_trx se cachea: solo se refresca tras 100 ms sin lecturas.
            }

            await tx.CommitAsync();
            respuesta = await retiro;
        }

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.asignacion.no_retirable"), (respuesta.Estado, respuesta.Codigo));
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"id = UUID_TO_BIN('{apoyo}') AND hasta = desde + INTERVAL 1 SECOND AND motivo_cambio = 'Cerrada por otro'"));
        Assert.Equal(version, await VersionAsync());
        Assert.Equal(0, await e.ContarAsync("tal_orden_evento", $"orden_id = UUID_TO_BIN('{orden}') AND accion = 'asignacion_retirada'"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'tal_orden' AND accion = 'asignacion_retirada'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.asignacion.cerrada'"));

        // Control: sin nadie más, el retiro responde 200 y sí deja su efecto.
        var control = await AsignarAsync("apoyo");
        var retirada = await RetirarAsync(control);
        Assert.True(retirada.Estado == HttpStatusCode.OK, retirada.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", $"orden_id = UUID_TO_BIN('{orden}') AND accion = 'asignacion_retirada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'tal_orden' AND accion = 'asignacion_retirada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.asignacion.cerrada'"));
    }
}
