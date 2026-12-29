using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-845 (SPEC-SYN-001 §5, §7; DEC-314, decisión 2): <c>DELETE /syn/dispositivos/{id}/codigo</c>, <c>PATCH /syn/dispositivos/{id}</c> y los campos
/// <c>metodo</c>, <c>proteccion</c> y <c>codigoVenceEn</c> de las listas. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EditarYAnularCodigoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Ruta(string id) => EscenarioSincronizacion.RutaDe(id);

    private static string DePc(string id) => $"id = UUID_TO_BIN('{id}')";

    private static Task<RespuestaHttp> EditarAsync(EscenarioDeSesion e, string token, string id, object cuerpo) =>
        e.EnviarAsync(HttpMethod.Patch, Ruta(id), token, cuerpo, EscenarioDeSesion.LaDeDesarrollo);

    private static Task<RespuestaHttp> AnularAsync(EscenarioDeSesion e, string token, string id) =>
        e.EnviarAsync(HttpMethod.Delete, Ruta(id) + "/codigo", token, null, EscenarioDeSesion.LaDeDesarrollo);

    [Fact(Timeout = 240_000)]
    public async Task IT845_6_anular_deja_el_codigo_sin_uso_posible_con_bitacora_y_sin_codigo_vigente_responde_204_igual()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        var bitacora = $"entidad = 'pc' AND accion = 'anular_codigo' AND entidad_id = UUID_TO_BIN('{id}')";

        var anulado = await AnularAsync(e, admin, id);

        Assert.True(anulado.Estado == HttpStatusCode.NoContent, $"{anulado.Numero}: {anulado.Texto}");
        Assert.Equal(1L, await e.ContarAsync("core_bitacora", bitacora));
        Assert.DoesNotContain(codigo, await e.ConsultarEscalarAsync<string>($"SELECT valores_nuevos FROM core_bitacora WHERE {bitacora}"), StringComparison.Ordinal);
        var usado = await ActivacionDeEquipoPruebas.ActivarAsync(m, cert, ActivacionDeEquipoPruebas.Cuerpo(codigo));
        Assert.True(usado.Estado == HttpStatusCode.UnprocessableEntity, $"{usado.Numero}: {usado.Texto}");
        Assert.Equal("syn.activacion.no_valida", usado.Codigo);
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'pendiente' AND huella IS NULL"));

        // Sin código vigente: 204 igual, sin otra bitácora. Una PC que no existe: 404.
        Assert.Equal(HttpStatusCode.NoContent, (await AnularAsync(e, admin, id)).Estado);
        Assert.Equal(1L, await e.ContarAsync("core_bitacora", bitacora));
        Assert.Equal(HttpStatusCode.NotFound, (await AnularAsync(e, admin, Guid.NewGuid().ToString())).Estado);

        // Un código nuevo después de anular sí sirve.
        var nuevo = (await e.GenerarCodigoAsync(admin, id)).Propiedad("codigo")!;
        Assert.Equal(HttpStatusCode.Created, (await ActivacionDeEquipoPruebas.ActivarAsync(m, cert, ActivacionDeEquipoPruebas.Cuerpo(nuevo))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT845_6_sin_el_permiso_anular_y_editar_dan_403_y_no_cambian_nada()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (id, _) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 1");
        await e.CrearUsuarioConRolAsync("sin-permiso", []);
        var token = await e.TokenDeAsync("sin-permiso");

        var anular = await AnularAsync(e, token, id);
        var editar = await EditarAsync(e, token, id, new { nombre = "Otro", version = 1 });

        Assert.Equal(HttpStatusCode.Forbidden, anular.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, editar.Estado);
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NULL AND vence_en > '{e.Reloj.Ahora.UtcDateTime:yyyy-MM-dd HH:mm:ss}'"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND nombre = 'Caja 1'"));
        Assert.Equal(0L, await e.ContarAsync("core_bitacora", "accion = 'anular_codigo'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT845_7_editar_cambia_el_nombre_de_una_activa_sin_tocar_huella_estado_ni_activada_en()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 1");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        Assert.Equal(HttpStatusCode.Created, (await ActivacionDeEquipoPruebas.ActivarAsync(m, cert, ActivacionDeEquipoPruebas.Cuerpo(codigo, "tpm"))).Estado);
        var actual = await e.EnviarAsync(HttpMethod.Get, Ruta(id), admin, null, EscenarioDeSesion.LaDeDesarrollo);
        var version = actual.Cuerpo.GetProperty("version").GetInt32();
        var activadaEn = await e.ConsultarEscalarAsync<string>($"SELECT CAST(activada_en AS CHAR) FROM syn_dispositivo WHERE {DePc(id)}");

        var r = await EditarAsync(e, admin, id, new { nombre = "  Mostrador 2 ", tipo = "caja", version });

        Assert.True(r.Estado == HttpStatusCode.OK, $"{r.Numero}: {r.Texto}");
        Assert.Equal(("Mostrador 2", "caja", "activa", "equipo", "tpm"), (r.Propiedad("nombre"), r.Propiedad("tipo"), r.Propiedad("estado"), r.Propiedad("metodo"), r.Propiedad("proteccion")));
        Assert.Equal(version + 1, r.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(
            1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND estado = 'activa' AND nombre = 'Mostrador 2' AND tipo = 'caja' AND HEX(huella) = '{MontajeConCertificadoDeCliente.HuellaHexadecimal(cert)}' AND proteccion = 'tpm' AND CAST(activada_en AS CHAR) = '{activadaEn}'"));
        Assert.Equal(1L, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'syn.pc.actualizada' AND cuerpo ->> '$.nombre' = 'Mostrador 2'"));

        // Sin nada que cambiar: 200 y la versión no sube.
        var igual = await EditarAsync(e, admin, id, new { nombre = "Mostrador 2", version = version + 1 });
        Assert.Equal(HttpStatusCode.OK, igual.Estado);
        Assert.Equal(version + 1, igual.Cuerpo.GetProperty("version").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT845_7_editar_una_revocada_da_409_una_version_vieja_409_de_concurrencia_y_los_datos_malos_422()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (idRevocada, _) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Revocada");
        var (id, _) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 1");
        _ = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 2");
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Ruta(idRevocada) + "/revocar", admin)).Estado);
        var version = (await e.EnviarAsync(HttpMethod.Get, Ruta(id), admin, null, EscenarioDeSesion.LaDeDesarrollo)).Cuerpo.GetProperty("version").GetInt32();
        var versionRevocada = (await e.EnviarAsync(HttpMethod.Get, Ruta(idRevocada), admin, null, EscenarioDeSesion.LaDeDesarrollo)).Cuerpo.GetProperty("version").GetInt32();

        var revocada = await EditarAsync(e, admin, idRevocada, new { nombre = "Nuevo", version = versionRevocada });
        Assert.Equal((HttpStatusCode.Conflict, "syn.dispositivo.transicion_invalida"), (revocada.Estado, revocada.Codigo));

        var vieja = await EditarAsync(e, admin, id, new { nombre = "Nuevo", version = version - 1 });
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));

        var repetido = await EditarAsync(e, admin, id, new { nombre = "Caja 2", version });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.dispositivo.nombre_repetido"), (repetido.Estado, repetido.Codigo));
        var tipo = await EditarAsync(e, admin, id, new { tipo = "no-existe", version });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.dispositivo.tipo_no_valido"), (tipo.Estado, tipo.Codigo));
        var vacio = await EditarAsync(e, admin, id, new { nombre = "   ", version });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.datos_invalidos"), (vacio.Estado, vacio.Codigo));
        var sinVersion = await EditarAsync(e, admin, id, new { nombre = "Nuevo" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.datos_invalidos"), (sinVersion.Estado, sinVersion.Codigo));
        var ajena = await EditarAsync(e, admin, Guid.NewGuid().ToString(), new { nombre = "Nuevo", version });
        Assert.Equal(HttpStatusCode.NotFound, ajena.Estado);

        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND nombre = 'Caja 1' AND tipo = 'caja' AND version = {version}"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(idRevocada)} AND nombre = 'Revocada' AND version = {versionRevocada}"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("caja", "movil", false)]
    [InlineData("movil", "caja", false)]
    [InlineData("caja", "mostrador", false)]
    [InlineData("caja", "movil", true)]
    public async Task IT1118_D1_el_tipo_de_una_PC_ya_autorizada_no_cambia_y_no_deja_rastro(string tipo, string otro, bool suspendida)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Equipo 1", tipo);
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        // Un teléfono se autoriza por su propia ruta (IT-854), no por la de las PC.
        var activada = tipo == "movil"
            ? await m.EnviarAsync(HttpMethod.Post, "/api/v1/syn/activacion/movil", null, null, null, new { codigo, plataforma = "android" })
            : await ActivacionDeEquipoPruebas.ActivarAsync(m, cert, ActivacionDeEquipoPruebas.Cuerpo(codigo, "tpm"));
        Assert.True(activada.Estado == HttpStatusCode.Created, $"{activada.Numero}: {activada.Texto}");
        if (suspendida)
        {
            Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Ruta(id) + "/suspender", admin)).Estado);
        }

        var version = (await e.EnviarAsync(HttpMethod.Get, Ruta(id), admin, null, EscenarioDeSesion.LaDeDesarrollo)).Cuerpo.GetProperty("version").GetInt32();
        var eventos = await e.ContarAsync("syn_bandeja_salida", "tipo = 'syn.pc.actualizada'");

        var r = await EditarAsync(e, admin, id, new { nombre = "Nombre nuevo", tipo = otro, version });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.dispositivo.tipo_fijo"), (r.Estado, r.Codigo));
        Assert.Contains("El tipo de una PC ya autorizada no se puede cambiar.", r.Texto, StringComparison.Ordinal);
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND nombre = 'Equipo 1' AND tipo = '{tipo}' AND version = {version}"));
        Assert.Equal(eventos, await e.ContarAsync("syn_bandeja_salida", "tipo = 'syn.pc.actualizada'"));

        var mismoTipo = await EditarAsync(e, admin, id, new { nombre = "Nombre nuevo", tipo, version });
        Assert.True(mismoTipo.Estado == HttpStatusCode.OK, $"{mismoTipo.Numero}: {mismoTipo.Texto}");
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND nombre = 'Nombre nuevo' AND tipo = '{tipo}' AND version = {version + 1}"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1118_D1_una_pendiente_si_cambia_a_telefono()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (id, _) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 1");
        var version = (await e.EnviarAsync(HttpMethod.Get, Ruta(id), admin, null, EscenarioDeSesion.LaDeDesarrollo)).Cuerpo.GetProperty("version").GetInt32();

        var r = await EditarAsync(e, admin, id, new { tipo = "movil", version });

        Assert.True(r.Estado == HttpStatusCode.OK, $"{r.Numero}: {r.Texto}");
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND tipo = 'movil' AND version = {version + 1}"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("empresa")]
    [InlineData("sucursal")]
    public async Task IT1118_D1_editar_una_PC_autorizada_ajena_da_el_mismo_404_que_una_inexistente_y_no_cambia_nada(string ajena)
    {
        const string IdAjeno = "00000000-0000-7000-8000-000000118001";
        const string IdPropio = "00000000-0000-7000-8000-000000118002";
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (empresa, sucursal) = ajena == "empresa"
            ? (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId)
            : (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);

        // Las dos autorizadas: si la ajena se viera, el cambio de tipo daría 422 syn.dispositivo.tipo_fijo y no 404.
        await SembrarAutorizadaAsync(e, IdAjeno, empresa, sucursal, "Ajena");
        await SembrarAutorizadaAsync(e, IdPropio, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "Propia");
        var cuerpo = new { nombre = "Nombre nuevo", tipo = "movil", version = 1 };
        var antes = await HuellaDeTablasAsync(e);

        var deAjena = await EditarAsync(e, admin, IdAjeno, cuerpo);
        var inexistente = await EditarAsync(e, admin, Guid.NewGuid().ToString(), cuerpo);

        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (deAjena.Estado, deAjena.Codigo));
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (inexistente.Estado, inexistente.Codigo));
        Assert.Equal(SinCorrelacion(inexistente.Texto), SinCorrelacion(deAjena.Texto));
        Assert.Equal(antes, await HuellaDeTablasAsync(e));

        // Control: la misma petición sobre la propia sí llega a la regla del tipo.
        var propia = await EditarAsync(e, admin, IdPropio, cuerpo);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.dispositivo.tipo_fijo"), (propia.Estado, propia.Codigo));
    }

    private static Task SembrarAutorizadaAsync(EscenarioDeSesion e, string id, Guid empresa, Guid sucursal, string nombre) =>
        e.EjecutarAsync(
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, creado_en, activada_en, huella, proteccion) VALUES "
            + $"(UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), '{nombre}', 'caja', 'activa', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), UNHEX(SHA2('{id}', 256)), 'tpm')");

    /// <summary>CHECKSUM TABLE y COUNT de lo que una edición podría tocar.</summary>
    private static async Task<string> HuellaDeTablasAsync(EscenarioDeSesion e)
    {
        var texto = new System.Text.StringBuilder();
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var tabla in new[] { "syn_dispositivo", "syn_bandeja_salida", "core_bitacora" })
        {
            await using var comando = new MySqlConnector.MySqlCommand($"CHECKSUM TABLE {tabla}", conexion);
            await using (var lector = await comando.ExecuteReaderAsync())
            {
                Assert.True(await lector.ReadAsync());
                texto.Append(tabla).Append(':').Append(Convert.ToString(lector.GetValue(1), System.Globalization.CultureInfo.InvariantCulture));
            }

            texto.Append('/').Append(await e.ContarAsync(tabla)).Append(';');
        }

        return texto.ToString();
    }

    /// <summary>El cuerpo completo del error, salvo el identificador de cada petición.</summary>
    private static string SinCorrelacion(string cuerpo)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(cuerpo)!.AsObject();
        Assert.True(json.Remove("correlacion"), cuerpo);
        return json.ToJsonString();
    }

    [Fact(Timeout = 240_000)]
    public async Task IT845_7_dos_ediciones_con_la_misma_version_a_la_vez_dejan_una_ganadora_y_la_version_sube_una_sola_vez()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();

        for (var ronda = 0; ronda < 3; ronda++)
        {
            var (id, _) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, $"Caja {ronda}");
            var version = (await e.EnviarAsync(HttpMethod.Get, Ruta(id), admin, null, EscenarioDeSesion.LaDeDesarrollo)).Cuerpo.GetProperty("version").GetInt32();

            var respuestas = await Task.WhenAll(
                Task.Run(() => EditarAsync(e, admin, id, new { nombre = $"Uno {ronda}", version })),
                Task.Run(() => EditarAsync(e, admin, id, new { nombre = $"Dos {ronda}", version })));

            Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
            var perdedora = respuestas.Single(r => r.Estado != HttpStatusCode.OK);
            Assert.True(perdedora.Estado == HttpStatusCode.Conflict, $"{perdedora.Numero}: {perdedora.Texto}");
            Assert.Equal("core.version_obsoleta", perdedora.Codigo);
            var ganadora = respuestas.Single(r => r.Estado == HttpStatusCode.OK).Propiedad("nombre")!;
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{DePc(id)} AND nombre = '{ganadora}' AND version = {version + 1}"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT845_8_la_lista_trae_metodo_proteccion_y_codigoVenceEn_y_ninguna_respuesta_lleva_la_huella_ni_el_codigo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (idEquipo, codigoEquipo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Equipo");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();
        Assert.Equal(HttpStatusCode.Created, (await ActivacionDeEquipoPruebas.ActivarAsync(m, cert, ActivacionDeEquipoPruebas.Cuerpo(codigoEquipo, "tpm"))).Estado);
        using var navegador = await e.NuevaPcActivaAsync(admin, "Navegador");
        var (idPendiente, codigoPendiente) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Pendiente");
        var hex = MontajeConCertificadoDeCliente.HuellaHexadecimal(cert);
        var base64 = Convert.ToBase64String(Convert.FromHexString(hex));
        var resumen = Convert.ToHexString(Plataforma.Sincronizacion.Dominio.CodigoActivacion.Resumir(codigoPendiente));

        var lista = await e.EnviarAsync(HttpMethod.Get, "/api/v1/syn/dispositivos?tamano=50", admin, null, EscenarioDeSesion.LaDeDesarrollo);
        var uno = await e.EnviarAsync(HttpMethod.Get, Ruta(idEquipo), admin, null, EscenarioDeSesion.LaDeDesarrollo);

        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        var porNombre = lista.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(p => p.GetProperty("nombre").GetString()!);
        Assert.Equal(("equipo", "tpm"), (porNombre["Equipo"].GetProperty("metodo").GetString(), porNombre["Equipo"].GetProperty("proteccion").GetString()));
        Assert.Equal("navegador", porNombre["Navegador"].GetProperty("metodo").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, porNombre["Navegador"].GetProperty("proteccion").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, porNombre["Equipo"].GetProperty("codigoVenceEn").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, porNombre["Navegador"].GetProperty("codigoVenceEn").ValueKind);
        Assert.Equal("navegador", porNombre["Pendiente"].GetProperty("metodo").GetString());
        var vence = porNombre["Pendiente"].GetProperty("codigoVenceEn").GetDateTimeOffset();
        Assert.True(Math.Abs((vence - e.Reloj.Ahora.AddMinutes(15)).TotalSeconds) < 1, $"vence {vence}");
        Assert.Equal(("equipo", "tpm"), (uno.Propiedad("metodo"), uno.Propiedad("proteccion")));
        Assert.Equal(vence, (await e.EnviarAsync(HttpMethod.Get, Ruta(idPendiente), admin, null, EscenarioDeSesion.LaDeDesarrollo)).Cuerpo.GetProperty("codigoVenceEn").GetDateTimeOffset());

        // Con el código anulado, ya no hay fecha. Ninguna respuesta trae la huella (hex ni base64), el código ni su resumen.
        Assert.Equal(HttpStatusCode.NoContent, (await AnularAsync(e, admin, idPendiente)).Estado);
        var despues = await e.EnviarAsync(HttpMethod.Get, Ruta(idPendiente), admin, null, EscenarioDeSesion.LaDeDesarrollo);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, despues.Cuerpo.GetProperty("codigoVenceEn").ValueKind);
        var editada = await EditarAsync(e, admin, idEquipo, new { nombre = "Equipo 2", version = uno.Cuerpo.GetProperty("version").GetInt32() });
        foreach (var r in new[] { lista, uno, despues, editada })
        {
            Assert.DoesNotContain(hex, r.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(base64, r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain(codigoPendiente, r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain(resumen, r.Texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("huella", r.Texto, StringComparison.OrdinalIgnoreCase);
        }
    }
}
