using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;
using Recuperacion = Plataforma.Pruebas.Integracion.Sincronizacion.Central.AplicacionDeLaRecuperacionPruebas;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-1324 (DEC-346 y DEC-348; SPEC-SYN-002 §8.9; BR-CORE-004 y BR-CORE-011): el salto de folios de una restauración se firma antes de hacerse. La recuperación es la
/// de <see cref="AplicacionDeLaRecuperacionPruebas"/>; aquí la firma es la real, por HTTP, con los roles semilla. El sobre usa el folio 40 de una serie en 1: se
/// saltan del 41 al 140.
/// </summary>
public sealed class SaltosDeFoliosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/syn/saltos-de-folios";
    private const string Motivo = "se dañó el disco ficticio";

    private sealed record Marco(Recuperacion.Escenario E, string Supervisor, string Gerente, Guid SupervisorId) : IAsyncDisposable
    {
        public EscenarioDeSesion S => E.Sucursal;

        public ValueTask DisposeAsync() => E.DisposeAsync();

        public Task<(int Salida, string Texto, string Errores)> SinOpcionAsync() => Recuperacion.CorrerAsync(E, true, "aplicar-recuperacion");

        public Task<(int Salida, string Texto, string Errores)> ConOpcionAsync() => Recuperacion.CorrerAsync(E, true, Recuperacion.ConConfirmacion);

        public Task<string> PropuestaAsync(string estado = "pendiente") =>
            S.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM syn_salto_folios WHERE estado = '{estado}'");

        public Task<long> PropuestasAsync(string condicion = "1 = 1") => S.ContarAsync("syn_salto_folios", condicion);

        public Task<long> FirmasAsync() => S.ContarAsync("core_bitacora", "entidad = 'enlace' AND accion = 'salto_folios_firmado'");

        /// <summary>Los eventos del salto en la bandeja de salida, sin el prefijo <c>syn.salto_folios.</c> y en el orden en que salieron.</summary>
        public Task<string> EventosAsync() => S.ConsultarEscalarAsync<string>(
            "SELECT CAST(COALESCE(GROUP_CONCAT(SUBSTRING(tipo, 18) ORDER BY secuencia SEPARATOR ','), '') AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'syn.salto_folios.%'");

        public async Task<JsonElement> CuerpoDeAsync(string hecho) => JsonElement.Parse(
            await S.ConsultarEscalarAsync<string>($"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'syn.salto_folios.{hecho}' AND version_tipo = 1"));

        public Task<RespuestaHttp> FirmarAsync(string token, string id, string? autorizacionId = null, string? motivo = Motivo) =>
            S.PublicarAsync($"{Ruta}/{id}/firma", token, new { motivo, autorizacionId });

        public Task<RespuestaHttp> AprobarConCredencialesAsync(string token, string solicitud, string nombre) =>
            S.PublicarAsync(
                $"/api/v1/core/autorizaciones/{solicitud}/aprobar", token, new { motivo = "revisado", credenciales = new { nombreAcceso = nombre, contrasena = EscenarioDeSesion.Contrasena } });

        /// <summary>El supervisor pide, el gerente firma con su contraseña en la misma terminal y la operación se reenvía.</summary>
        public async Task<string> PedirYFirmarAsync(string id)
        {
            var pide = await FirmarAsync(Supervisor, id);
            Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
            var solicitud = pide.Propiedad("solicitudId")!;
            var aprobada = await AprobarConCredencialesAsync(Supervisor, solicitud, "gerente-1324");
            Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
            var firmada = await FirmarAsync(Supervisor, id, solicitud);
            Assert.True(firmada.Estado == HttpStatusCode.OK, firmada.Texto);
            return solicitud;
        }

        public async Task NadaAplicadoAsync()
        {
            Assert.Equal(0, await E.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
            Assert.Equal(1, await E.SiguienteAsync());
            Assert.Equal(0, await E.AsientosAsync());
            Assert.Equal(0, await E.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE estado <> 'recibido'"));
        }
    }

    private static async Task<(Guid Id, string Token)> ConRolAsync(EscenarioDeSesion e, string usuario, string rol)
    {
        // Un rol semilla no se asigna: se copia a la empresa (DEC-080) y la copia se asigna con alcance de la sucursal.
        var copia = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) SELECT UUID_TO_BIN('{copia}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{rol} de {usuario}', 0, UTC_TIMESTAMP(3) FROM core_rol WHERE es_semilla = 1 AND nombre = '{rol}'");
        await e.EjecutarAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{copia}'), rp.permiso_id, rp.limite, UTC_TIMESTAMP(3) FROM core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id WHERE r.es_semilla = 1 AND r.nombre = '{rol}'");
        var alta = await e.CrearUsuarioAsync(usuario);
        await e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{alta.Id}'), UUID_TO_BIN('{copia}'), 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UTC_TIMESTAMP(3))");
        await e.LiberarDelCambioDeContrasenaAsync(alta.Id);
        return (alta.Id, await e.TokenDeAsync(usuario));
    }

    /// <summary>La recuperación con un sobre que obliga a saltar del 41 al 140, un supervisor y un gerente. Con <paramref name="proponer"/> ya corrió el comando.</summary>
    private async Task<Marco> PrepararAsync(bool proponer = true)
    {
        var e = await Recuperacion.CrearAsync(MySql);
        var supervisor = await ConRolAsync(e.Sucursal, "supervisor-1324", "Supervisor");
        var gerente = await ConRolAsync(e.Sucursal, "gerente-1324", "Gerente de sucursal");
        await Recuperacion.SembrarAsync(e, 1, 1, 1, Recuperacion.Cuerpo(Recuperacion.AgregadoA, 1, 10, Recuperacion.Con("folios", Recuperacion.Folios(40))));
        var m = new Marco(e, supervisor.Token, gerente.Token, supervisor.Id);
        if (proponer)
        {
            var r = await m.SinOpcionAsync();
            Assert.True(r.Salida == ComandosDelServidor.NecesitaConfirmacion, r.Salida + " " + r.Errores + r.Texto);
        }

        return m;
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_AC1_AC2_AC6_AC18_sin_firma_no_se_salta_y_queda_una_sola_propuesta_con_los_rangos_del_mensaje()
    {
        await using var m = await PrepararAsync(proponer: false);

        var sin = await m.SinOpcionAsync();

        Assert.True(sin.Salida == ComandosDelServidor.NecesitaConfirmacion, sin.Salida + " " + sin.Errores + sin.Texto);
        Assert.Contains($"{Recuperacion.Serie} del 41 al 140", sin.Errores, StringComparison.Ordinal);
        Assert.Contains("Falta la firma del salto de folios: Administración → Saltos de folios", sin.Errores, StringComparison.Ordinal);
        Assert.Contains("La venta no se detiene: hasta aplicarlo, los folios nuevos pueden repetir los ya impresos.", sin.Errores, StringComparison.Ordinal);
        await m.NadaAplicadoAsync();
        var propuesta = await m.PropuestaAsync();
        Assert.Equal(1, await m.PropuestasAsync("total_folios = 100 AND autorizacion_id IS NULL AND epoca = 2"));

        // Con la opción, operador y motivo, pero sin firma: lo mismo, y no nace otra propuesta.
        var con = await m.ConOpcionAsync();

        Assert.True(con.Salida == ComandosDelServidor.NecesitaConfirmacion, con.Salida + " " + con.Errores + con.Texto);
        await m.NadaAplicadoAsync();
        Assert.Equal(propuesta, await m.PropuestaAsync());
        Assert.Equal(1, await m.PropuestasAsync());

        // Ya firmada, repetir sin la opción no le quita la firma y dice que solo falta aplicarla.
        _ = await m.PedirYFirmarAsync(propuesta);
        var firmado = await m.SinOpcionAsync();

        Assert.True(firmado.Salida == ComandosDelServidor.NecesitaConfirmacion, firmado.Salida + " " + firmado.Errores + firmado.Texto);
        Assert.Contains("El salto ya está firmado y falta aplicarlo.", firmado.Errores, StringComparison.Ordinal);
        Assert.Equal(propuesta, await m.PropuestaAsync("firmado"));
        Assert.Equal(1, await m.PropuestasAsync());
        await m.NadaAplicadoAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_AC3_AC4_el_supervisor_pide_el_gerente_firma_y_el_comando_salta_exactamente_lo_firmado()
    {
        await using var m = await PrepararAsync();
        var propuesta = await m.PropuestaAsync();

        var pide = await m.FirmarAsync(m.Supervisor, propuesta);

        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal(1, await m.PropuestasAsync("estado = 'pendiente' AND autorizacion_id IS NULL"));
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await m.AprobarConCredencialesAsync(m.Supervisor, solicitud, "gerente-1324")).Estado);
        var firmada = await m.FirmarAsync(m.Supervisor, propuesta, solicitud);

        Assert.True(firmada.Estado == HttpStatusCode.OK, firmada.Texto);
        Assert.Equal("firmado", firmada.Propiedad("estado"));
        Assert.Equal("Persona supervisor-1324", firmada.Propiedad("solicitadoPor"));
        Assert.Equal("Persona gerente-1324", firmada.Propiedad("firmadoPor"));
        Assert.Equal(1, await m.S.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{solicitud}') AND estado = 'usada' AND documento_id = UUID_TO_BIN('{propuesta}')"));
        Assert.Equal(1, await m.S.ContarAsync("core_bitacora", $"entidad = 'enlace' AND accion = 'salto_folios_firmado' AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
        await m.NadaAplicadoAsync(); // Firmar no salta ningún folio.

        var aplicada = await m.ConOpcionAsync();

        Assert.True(aplicada.Salida == 0, aplicada.Errores + aplicada.Texto);
        Assert.Equal(141, await m.E.SiguienteAsync());
        Assert.Equal("41-140", await m.E.SaltadosAsync());
        Assert.Equal(1, await m.S.ContarAsync(
            "core_bitacora",
            $"accion = 'folios_saltados_restauracion' AND autorizacion_id = UUID_TO_BIN('{solicitud}') AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.operador')) = 'Operador Ficticio 912'"));
        Assert.Equal(1, await m.PropuestasAsync("estado = 'usado' AND usado_en IS NOT NULL AND operador = 'Operador Ficticio 912' AND motivo_operador IS NOT NULL"));

        var lista = await m.S.ObtenerAsync(Ruta, m.Supervisor);

        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var elemento = Assert.Single(lista.Cuerpo.GetProperty("elementos").EnumerateArray());
        Assert.Equal("usado", elemento.GetProperty("estado").GetString());
        Assert.Equal(100, elemento.GetProperty("totalFolios").GetInt64());
        var serie = Assert.Single(elemento.GetProperty("series").EnumerateArray());
        Assert.Equal((Recuperacion.Serie, 41L, 140L), (serie.GetProperty("tipoDocumento").GetString(), serie.GetProperty("desde").GetInt64(), serie.GetProperty("hasta").GetInt64()));
        Assert.Equal("Operador Ficticio 912", elemento.GetProperty("operador").GetString());
    }

    [Theory(Timeout = 240_000)]
    [InlineData("otro_folio")]
    [InlineData("venta")]
    public async Task IT1324_AC5_si_el_salto_cambia_despues_de_firmar_no_se_aplica_nada_y_hace_falta_otra_firma(string cambio)
    {
        await using var m = await PrepararAsync();
        var firmada = await m.PropuestaAsync();
        _ = await m.PedirYFirmarAsync(firmada);

        if (cambio == "otro_folio")
        {
            // El máximo recuperado pasa de 40 a 45: se saltaría del 46 al 145, los mismos 100 folios.
            await Recuperacion.CambiarCuerpoAsync(m.E, 1, Recuperacion.Cuerpo(Recuperacion.AgregadoA, 1, 10, Recuperacion.Con("folios", Recuperacion.Folios(45))));
        }
        else
        {
            // Se vendió hasta el 79, más allá del máximo recuperado: se saltaría del 80 al 140.
            await m.S.EjecutarAsync($"UPDATE core_serie_folio SET siguiente = 80 WHERE tipo_documento = '{Recuperacion.Serie}'");
        }

        var r = await m.ConOpcionAsync();

        Assert.True(r.Salida == ComandosDelServidor.NecesitaConfirmacion, r.Salida + " " + r.Errores + r.Texto);
        Assert.Contains(cambio == "venta" ? "del 80 al 140" : "del 46 al 145", r.Errores, StringComparison.Ordinal);
        Assert.Equal(0, await m.E.NumeroAsync("SELECT COUNT(*) FROM prueba_restaurada"));
        Assert.Equal(cambio == "venta" ? 80 : 1, await m.E.SiguienteAsync());
        Assert.Equal(0, await m.E.AsientosAsync());
        Assert.Equal(1, await m.PropuestasAsync($"id = UUID_TO_BIN('{firmada}') AND estado = 'sustituido'"));
        Assert.Equal(1, await m.PropuestasAsync("estado = 'pendiente' AND autorizacion_id IS NULL"));
        Assert.Equal(2, await m.PropuestasAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_AC7_quien_solicita_no_firma_ni_con_la_autoautorizacion_permitida()
    {
        await using var m = await PrepararAsync();
        // La sucursal enlazada no edita parámetros de empresa (SPEC-SYN-002 §5): se siembra como si hubiera llegado del central.
        await m.S.EjecutarAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) SELECT UUID_TO_BIN(UUID()), id, 'empresa', "
            + $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'true', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'core.autorizacion.autoautorizacion_permitida'");

        // El gerente tiene los dos permisos: pide y trata de firmar lo suyo, desde su sesión y con sus credenciales.
        var propuesta = await m.PropuestaAsync();
        var pide = await m.FirmarAsync(m.Gerente, propuesta);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId")!;

        var deSuSesion = await m.S.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Gerente, new { motivo = "yo mismo" });
        var conCredenciales = await m.AprobarConCredencialesAsync(m.Gerente, solicitud, "gerente-1324");

        Assert.Equal("core.autorizacion.autoautorizacion_no_permitida", deSuSesion.Codigo);
        Assert.Equal("core.autorizacion.autoautorizacion_no_permitida", conCredenciales.Codigo);
        Assert.Equal("core.autorizacion.no_valida", (await m.FirmarAsync(m.Gerente, propuesta, solicitud)).Codigo);
        Assert.Equal(1, await m.PropuestasAsync("estado = 'pendiente'"));
        Assert.Equal(0, await m.FirmasAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_AC8_el_cajero_no_ve_ni_pide_y_el_supervisor_no_firma()
    {
        await using var m = await PrepararAsync();
        var cajero = (await ConRolAsync(m.S, "cajero-1324", "Cajero")).Token;
        _ = await ConRolAsync(m.S, "supervisor2-1324", "Supervisor");
        var propuesta = await m.PropuestaAsync();

        var ver = await m.S.ObtenerAsync(Ruta, cajero);
        var pedir = await m.FirmarAsync(cajero, propuesta);

        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (ver.Estado, ver.Codigo));
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (pedir.Estado, pedir.Codigo));

        var pide = await m.FirmarAsync(m.Supervisor, propuesta);
        var deOtroSupervisor = await m.AprobarConCredencialesAsync(m.Supervisor, pide.Propiedad("solicitudId")!, "supervisor2-1324");

        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (deOtroSupervisor.Estado, deOtroSupervisor.Codigo));
        Assert.Equal(1, await m.PropuestasAsync("estado = 'pendiente'"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("usada")]
    [InlineData("otra_epoca")]
    public async Task IT1324_AC9_una_firma_sirve_una_vez_y_solo_en_su_epoca(string caso)
    {
        await using var m = await PrepararAsync();
        var primera = await m.PropuestaAsync();
        _ = await m.PedirYFirmarAsync(primera);
        if (caso == "usada")
        {
            Assert.Equal(0, (await m.ConOpcionAsync()).Salida);

            // La serie vuelve atrás y llega el mismo salto en otro sobre: la firma gastada no sirve.
            await m.S.EjecutarAsync($"UPDATE core_serie_folio SET siguiente = 1 WHERE tipo_documento = '{Recuperacion.Serie}'");
            await m.S.EjecutarAsync("DELETE FROM core_bitacora WHERE accion = 'folios_saltados_restauracion'");
            await m.S.EjecutarAsync("DELETE FROM prueba_restaurada");
            await m.S.EjecutarAsync("UPDATE syn_bandeja_entrada SET estado = 'recibido', aplicado_en = NULL");
        }
        else
        {
            // La firma venía en el respaldo: el servidor ya está en otra época.
            await m.S.EjecutarAsync("UPDATE syn_enlace SET epoca = 3");
        }

        var r = await m.ConOpcionAsync();

        Assert.True(r.Salida == ComandosDelServidor.NecesitaConfirmacion, r.Salida + " " + r.Errores + r.Texto);
        await m.NadaAplicadoAsync();
        Assert.Equal(1, await m.PropuestasAsync($"id = UUID_TO_BIN('{primera}') AND estado = '{(caso == "usada" ? "usado" : "sustituido")}'"));
        Assert.Equal(1, await m.PropuestasAsync($"estado = 'pendiente' AND epoca = {(caso == "usada" ? 2 : 3)}"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_AC10_si_la_corrida_firmada_falla_a_la_mitad_no_queda_nada_y_la_firma_sigue_sirviendo()
    {
        await using var m = await PrepararAsync();
        var propuesta = await m.PropuestaAsync();
        _ = await m.PedirYFirmarAsync(propuesta);
        await Recuperacion.SembrarAsync(m.E, 1, 2, 2, Recuperacion.Cuerpo(Recuperacion.AgregadoB, 2, 20, Recuperacion.Con("bloqueos", 99)));

        var cortada = await m.ConOpcionAsync();

        Assert.True(cortada.Salida == ComandosDelServidor.Rechazado, cortada.Salida + " " + cortada.Errores + cortada.Texto);
        Assert.Contains("no quedó nada aplicado", cortada.Errores, StringComparison.Ordinal);
        await m.NadaAplicadoAsync();
        Assert.Equal(propuesta, await m.PropuestaAsync("firmado"));

        await Recuperacion.CambiarCuerpoAsync(m.E, 2, Recuperacion.Cuerpo(Recuperacion.AgregadoB, 2, 20));
        var bien = await m.ConOpcionAsync();

        Assert.True(bien.Salida == 0, bien.Errores + bien.Texto);
        Assert.Equal(141, await m.E.SiguienteAsync());
        Assert.Equal(1, await m.PropuestasAsync("estado = 'usado'"));
        Assert.Equal(1, await m.PropuestasAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_AC11_si_no_se_llega_a_guardar_la_propuesta_la_siguiente_corrida_la_crea()
    {
        await using var m = await PrepararAsync(proponer: false);

        // La base rechaza la propuesta, después de que la corrida ya se revirtió.
        await m.S.EjecutarAsync("ALTER TABLE syn_salto_folios ADD CONSTRAINT ck_prueba_1324 CHECK (total_folios < 0)");
        Assert.Equal(ComandosDelServidor.Rechazado, (await m.SinOpcionAsync()).Salida);
        Assert.Equal(0, await m.PropuestasAsync());
        await m.NadaAplicadoAsync();

        await m.S.EjecutarAsync("ALTER TABLE syn_salto_folios DROP CHECK ck_prueba_1324");

        Assert.Equal(ComandosDelServidor.NecesitaConfirmacion, (await m.SinOpcionAsync()).Salida);
        Assert.Equal(1, await m.PropuestasAsync("estado = 'pendiente'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_AC12_rechazada_la_solicitud_la_propuesta_sigue_pendiente_y_se_vuelve_a_pedir()
    {
        await using var m = await PrepararAsync();
        var propuesta = await m.PropuestaAsync();
        var solicitud = (await m.FirmarAsync(m.Supervisor, propuesta)).Propiedad("solicitudId")!;
        var rechazo = await m.S.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/rechazar", m.Gerente, new { motivo = "todavía no" });
        Assert.True(rechazo.Estado == HttpStatusCode.OK, rechazo.Texto);

        Assert.Equal("core.autorizacion.no_valida", (await m.FirmarAsync(m.Supervisor, propuesta, solicitud)).Codigo);
        var otra = await m.FirmarAsync(m.Supervisor, propuesta);

        Assert.True(otra.Estado == HttpStatusCode.PreconditionRequired, otra.Texto);
        Assert.NotEqual(solicitud, otra.Propiedad("solicitudId"));
        Assert.Equal(1, await m.PropuestasAsync("estado = 'pendiente'"));
        Assert.Equal(0, await m.FirmasAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_sin_motivo_no_se_pide_la_firma_y_una_propuesta_que_no_existe_no_se_firma()
    {
        await using var m = await PrepararAsync();
        var propuesta = await m.PropuestaAsync();

        foreach (var motivo in new[] { null, "   ", new string('m', 301) })
        {
            var r = await m.FirmarAsync(m.Supervisor, propuesta, motivo: motivo);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (r.Estado, r.Codigo));
        }

        var nada = await m.FirmarAsync(m.Supervisor, Guid.CreateVersion7().ToString());

        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (nada.Estado, nada.Codigo));
        Assert.Equal(0, await m.S.ContarAsync("core_autorizacion"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("sucursal_id", "00000000-0000-7000-8000-00000000f004")]
    [InlineData("empresa_id", "00000000-0000-7000-8000-00000000f005")]
    public async Task IT1324_AC13_una_propuesta_de_otra_empresa_o_sucursal_no_se_ve_ni_se_firma(string columna, string ajena)
    {
        await using var m = await PrepararAsync();
        var propuesta = await m.PropuestaAsync();
        await m.S.EjecutarAsync($"UPDATE syn_salto_folios SET {columna} = UUID_TO_BIN('{ajena}')");

        var lista = await m.S.ObtenerAsync(Ruta, m.Supervisor);
        var firma = await m.FirmarAsync(m.Supervisor, propuesta);

        Assert.Empty(lista.Cuerpo.GetProperty("elementos").EnumerateArray());
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (firma.Estado, firma.Codigo));
        Assert.Equal(0, await m.S.ContarAsync("core_autorizacion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_AC13_dos_envios_a_la_vez_con_la_misma_autorizacion_dejan_una_firma_y_una_bitacora()
    {
        await using var m = await PrepararAsync();
        var propuesta = await m.PropuestaAsync();
        var solicitud = (await m.FirmarAsync(m.Supervisor, propuesta)).Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await m.AprobarConCredencialesAsync(m.Supervisor, solicitud, "gerente-1324")).Estado);

        var envios = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => m.FirmarAsync(m.Supervisor, propuesta, solicitud)));

        _ = Assert.Single(envios, r => r.Estado == HttpStatusCode.OK);
        Assert.All(envios.Where(r => r.Estado != HttpStatusCode.OK), r => Assert.Equal((HttpStatusCode.Conflict, "syn.salto_folios.transicion_invalida"), (r.Estado, r.Codigo)));
        Assert.Equal(1, await m.FirmasAsync());
        Assert.Equal(1, await m.PropuestasAsync("estado = 'firmado'"));

        // Ya firmada, tampoco se pide otra autorización.
        var despues = await m.FirmarAsync(m.Supervisor, propuesta);
        Assert.Equal((HttpStatusCode.Conflict, "syn.salto_folios.transicion_invalida"), (despues.Estado, despues.Codigo));
        Assert.Equal(1, await m.S.ContarAsync("core_autorizacion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_la_misma_clave_de_idempotencia_repite_la_respuesta_sin_firmar_dos_veces()
    {
        await using var m = await PrepararAsync();
        var propuesta = await m.PropuestaAsync();
        var solicitud = (await m.FirmarAsync(m.Supervisor, propuesta)).Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await m.AprobarConCredencialesAsync(m.Supervisor, solicitud, "gerente-1324")).Estado);
        var cuerpo = new { motivo = Motivo, autorizacionId = solicitud };
        var clave = ("Idempotency-Key", Guid.CreateVersion7().ToString());

        var uno = await m.S.EnviarAsync(HttpMethod.Post, $"{Ruta}/{propuesta}/firma", m.Supervisor, cuerpo, cabeceras: clave);
        var dos = await m.S.EnviarAsync(HttpMethod.Post, $"{Ruta}/{propuesta}/firma", m.Supervisor, cuerpo, cabeceras: clave);

        Assert.Equal(HttpStatusCode.OK, uno.Estado);
        Assert.Equal(HttpStatusCode.OK, dos.Estado);
        Assert.Equal(uno.Texto, dos.Texto);
        Assert.Equal(1, await m.FirmasAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_AC14_los_permisos_y_sus_roles_quedan_dados_de_alta()
    {
        await using var m = await PrepararAsync(proponer: false);
        const string Roles =
            "SELECT GROUP_CONCAT(r.nombre ORDER BY r.nombre SEPARATOR ',') FROM core_rol r JOIN core_rol_permiso rp ON rp.rol_id = r.id JOIN core_permiso p ON p.id = rp.permiso_id "
            + "WHERE r.es_semilla = 1 AND p.codigo = ";

        Assert.Equal("Administrador de empresa,Gerente de sucursal,Supervisor", await m.S.ConsultarEscalarAsync<string>(Roles + "'syn.salto_folios.solicitar'"));
        Assert.Equal("Administrador de empresa,Gerente de sucursal", await m.S.ConsultarEscalarAsync<string>(Roles + "'syn.salto_folios.firmar'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_regla11_proponer_firmar_y_usar_publican_su_evento_y_el_central_los_acepta()
    {
        await using var m = await PrepararAsync();
        var propuesta = await m.PropuestaAsync();

        // Repetir sin cambios no publica otra vez.
        _ = await m.SinOpcionAsync();
        Assert.Equal("propuesto", await m.EventosAsync());

        var solicitud = await m.PedirYFirmarAsync(propuesta);
        Assert.Equal("propuesto,firmado", await m.EventosAsync());

        Assert.Equal(0, (await m.ConOpcionAsync()).Salida);
        Assert.Equal("propuesto,firmado,usado", await m.EventosAsync());

        var propuesto = await m.CuerpoDeAsync("propuesto");
        Assert.Equal((propuesta, "pendiente", 1), (propuesto.GetProperty("id").GetString(), propuesto.GetProperty("estado").GetString(), propuesto.GetProperty("version").GetInt32()));
        Assert.Equal(JsonValueKind.Null, propuesto.GetProperty("autorizacionId").ValueKind);
        var usado = await m.CuerpoDeAsync("usado");
        Assert.Equal((propuesta, "usado", 3), (usado.GetProperty("id").GetString(), usado.GetProperty("estado").GetString(), usado.GetProperty("version").GetInt32()));
        Assert.Equal(solicitud, usado.GetProperty("autorizacionId").GetString());
        Assert.Equal(m.SupervisorId.ToString(), usado.GetProperty("solicitanteId").GetString());
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), usado.GetProperty("sucursalId").GetString());
        Assert.Equal(("Operador Ficticio 912", 100), (usado.GetProperty("operador").GetString(), usado.GetProperty("totalFolios").GetInt64()));
        var serie = Assert.Single(usado.GetProperty("series").EnumerateArray());
        Assert.Equal((Recuperacion.Serie, 41L, 140L), (serie.GetProperty("tipoDocumento").GetString(), serie.GetProperty("desde").GetInt64(), serie.GetProperty("hasta").GetInt64()));

        // El central conoce los tipos: se aplican, no van a la cola de revisión.
        // La sucursal de prueba está en la época 2 sin que el central lo sepa; sus eventos nacieron en la 1, que es la que el central espera.
        await m.S.EjecutarAsync("UPDATE syn_enlace SET epoca = 1");
        await using (var alcance = m.S.Servicios.CreateAsyncScope())
        {
            _ = await alcance.ServiceProvider.GetRequiredService<EnviarAlCentral>().EjecutarAsync(CancellationToken.None);
        }

        _ = await m.E.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        await using var conexion = new MySqlConnector.MySqlConnection(m.E.Central.Cadena);
        await conexion.OpenAsync();
        await using var comando = conexion.CreateCommand();
        comando.CommandText = "SELECT CAST(GROUP_CONCAT(CONCAT(SUBSTRING(tipo, 18), '=', estado) ORDER BY secuencia SEPARATOR ',') AS CHAR) FROM syn_bandeja_entrada WHERE tipo LIKE 'syn.salto_folios.%'";
        Assert.Equal("propuesto=aplicado,firmado=aplicado,usado=aplicado", await comando.ExecuteScalarAsync() as string);
    }

    [Theory(Timeout = 240_000)]
    [InlineData("otro_salto", "propuesto,sustituido,propuesto")]
    [InlineData("sin_salto", "propuesto,sustituido")]
    public async Task IT1324_regla11_lo_que_se_sustituye_publica_su_evento(string caso, string esperados)
    {
        await using var m = await PrepararAsync();
        var primera = await m.PropuestaAsync();
        if (caso == "otro_salto")
        {
            await Recuperacion.CambiarCuerpoAsync(m.E, 1, Recuperacion.Cuerpo(Recuperacion.AgregadoA, 1, 10, Recuperacion.Con("folios", Recuperacion.Folios(45))));
        }
        else
        {
            // Ya se vendió más allá de lo que se saltaría: la corrida entra sin saltar nada.
            await m.S.EjecutarAsync($"UPDATE core_serie_folio SET siguiente = 200 WHERE tipo_documento = '{Recuperacion.Serie}'");
        }

        _ = await m.SinOpcionAsync();

        Assert.Equal(esperados, await m.EventosAsync());
        var sustituido = await m.CuerpoDeAsync("sustituido");
        Assert.Equal((primera, "sustituido", 2), (sustituido.GetProperty("id").GetString(), sustituido.GetProperty("estado").GetString(), sustituido.GetProperty("version").GetInt32()));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("propuesto")]
    [InlineData("firmado")]
    [InlineData("usado")]
    [InlineData("sustituido")]
    public async Task IT1324_regla11_si_el_evento_no_se_puede_escribir_el_cambio_no_queda(string hecho)
    {
        await using var m = await PrepararAsync(proponer: hecho != "propuesto");
        string? propuesta = hecho == "propuesto" ? null : await m.PropuestaAsync();
        string? solicitud = null;
        if (hecho == "firmado")
        {
            solicitud = (await m.FirmarAsync(m.Supervisor, propuesta!)).Propiedad("solicitudId")!;
            Assert.Equal(HttpStatusCode.OK, (await m.AprobarConCredencialesAsync(m.Supervisor, solicitud, "gerente-1324")).Estado);
        }
        else if (hecho == "usado")
        {
            _ = await m.PedirYFirmarAsync(propuesta!);
        }
        else if (hecho == "sustituido")
        {
            await Recuperacion.CambiarCuerpoAsync(m.E, 1, Recuperacion.Cuerpo(Recuperacion.AgregadoA, 1, 10, Recuperacion.Con("folios", Recuperacion.Folios(45))));
        }

        await m.S.EjecutarAsync($"ALTER TABLE syn_bandeja_salida ADD CONSTRAINT ck_prueba_1324 CHECK (tipo <> 'syn.salto_folios.{hecho}')");

        if (hecho == "firmado")
        {
            var r = await m.FirmarAsync(m.Supervisor, propuesta!, solicitud);
            Assert.True(r.Estado == HttpStatusCode.InternalServerError, r.Texto);
            Assert.Equal(1, await m.PropuestasAsync("estado = 'pendiente' AND autorizacion_id IS NULL"));
            Assert.Equal(1, await m.S.ContarAsync("core_autorizacion", "estado = 'aprobada'"));
            Assert.Equal(0, await m.FirmasAsync());
            return;
        }

        var corrida = hecho == "usado" ? await m.ConOpcionAsync() : await m.SinOpcionAsync();

        Assert.True(corrida.Salida == ComandosDelServidor.Rechazado, corrida.Salida + " " + corrida.Errores + corrida.Texto);
        await m.NadaAplicadoAsync();
        Assert.Equal(hecho == "propuesto" ? 0 : 1, await m.PropuestasAsync());
        if (hecho != "propuesto")
        {
            Assert.Equal(propuesta, await m.PropuestaAsync(hecho == "usado" ? "firmado" : "pendiente"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1324_los_eventos_del_salto_no_se_restauran_ni_van_a_revision()
    {
        await using var m = await PrepararAsync(proponer: false);
        var secuencia = 2;
        foreach (var hecho in new[] { "propuesto", "firmado", "usado", "sustituido" })
        {
            await Recuperacion.SembrarAsync(m.E, 1, secuencia, secuencia, new { x = 1 }, "syn.salto_folios." + hecho);
            secuencia++;
        }

        // Sin folios no hay salto: la corrida entra entera.
        await Recuperacion.CambiarCuerpoAsync(m.E, 1, Recuperacion.Cuerpo(Recuperacion.AgregadoA, 1, 10));

        var r = await m.SinOpcionAsync();

        Assert.True(r.Salida == 0, r.Salida + " " + r.Errores + r.Texto);
        Assert.Contains("1 sobres syn.salto_folios.usado (firma del salto de folios)", r.Texto, StringComparison.Ordinal);
        Assert.Equal(4, await m.E.NumeroAsync("SELECT COUNT(*) FROM syn_bandeja_entrada WHERE tipo LIKE 'syn.salto_folios.%' AND estado = 'recibido'"));
    }
}
