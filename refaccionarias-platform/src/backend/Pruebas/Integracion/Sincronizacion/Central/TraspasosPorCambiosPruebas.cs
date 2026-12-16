using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion.Sincronizacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-686 (SPEC-SYN-002 §8.8; SPEC-INV-003 §5.2, §5.3 y §6): traspasos y solicitudes entre sucursales por el flujo de cambios. A es S1 (origen) y B es S2 (destino); comparten
/// la base, como en <c>SincronizacionPruebas</c>. Cada evento pasa por el aplicador del central en una transacción que se revierte (así la copia de la otra sucursal no queda
/// escrita por el central) y se lee el cambio que registró; ese cambio se aplica después en la sucursal con <see cref="AplicadorDeCambiosDeInventarios"/>. Una tercera sucursal
/// enlazada nunca recibe nada. Literales propios (L4): tipos y campos escritos a mano. Datos ficticios.
/// </summary>
public sealed class TraspasosPorCambiosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid A = EscenarioDeSesion.SucursalId;
    private static readonly Guid B = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid Tercera = Guid.Parse("00000000-0000-7000-8000-0000006860c3");

    private sealed record Registrado(Guid Sucursal, string Tipo, int Version, string Cuerpo);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static async Task<RespuestaHttp> OkAsync(Task<RespuestaHttp> peticion)
    {
        var r = await peticion;
        Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, r.Texto);
        return r;
    }

    /// <summary>A, B y una tercera sucursal de la empresa con enlace en el central (no revocado).</summary>
    private static async Task EnlacesAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand(
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(Tercera)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'S9', 'Sucursal Nueve', UTC_TIMESTAMP(3)); "
            + "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, creado_en, actualizado_en) VALUES "
            + string.Join(", ", new[] { A, B, Tercera }.Select(s =>
                $"(UUID_TO_BIN(UUID()), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(s)}, 'porEnlazar', 'adoptar', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))")),
            conexion).ExecuteNonQueryAsync();
    }

    private static async Task SqlAsync(EscenarioDeSesion e, string consulta)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand(consulta, conexion).ExecuteNonQueryAsync();
    }

    /// <summary>El último sobre del tipo que publicó la sucursal, tal como lo recibe el central.</summary>
    private static async Task<SobreDeEvento> UltimoAsync(EscenarioDeSesion e, string tipo)
    {
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        var comando = new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = @t ORDER BY secuencia DESC LIMIT 1",
            conexion);
        _ = comando.Parameters.AddWithValue("@t", tipo);
        await using var lector = await comando.ExecuteReaderAsync();
        Assert.True(await lector.ReadAsync(), $"Sin evento {tipo}.");
        return new SobreDeEvento(
            lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), EscenarioDeSesion.OrganizacionId, lector.GetGuid(3), lector.GetGuid(4), null,
            await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), Guid.NewGuid(), 1, lector.GetInt64(6),
            new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(7), DateTimeKind.Utc)), lector.GetString(8));
    }

    /// <summary>
    /// Como SYN en el central: el aplicador de INV en una transacción; devuelve su resultado y los cambios que quedaron registrados en ella. Sin <paramref name="confirmar"/>
    /// se revierte siempre; con él se confirma aunque el resultado no sea <c>Aplicado</c> (para ver que entonces no se registró nada).
    /// </summary>
    private static async Task<(ResultadoDeAplicacion Resultado, IReadOnlyList<Registrado> Cambios)> EnElCentralAsync(EscenarioDeSesion e, SobreDeEvento sobre, bool confirmar = false)
    {
        ResultadoDeAplicacion? resultado = null;
        IReadOnlyList<Registrado> cambios = [];
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                resultado = await s.GetServices<IAplicadorDeEvento>().OfType<AplicadorDeEventosDeInventarios>().Single().AplicarAsync(sobre, ct);
                cambios = await s.GetRequiredService<ComandosSql>().ListarAsync(
                    "SELECT sucursal_id, tipo, version_tipo, CAST(cuerpo AS CHAR) FROM syn_cambio ORDER BY sucursal_id, cursor_cambio",
                    l => new Registrado(l.GetGuid(0), l.GetString(1), l.GetInt32(2), l.GetString(3)), ct);
                return confirmar ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.revertir", "Se revierte a propósito"));
            },
            CancellationToken.None));
        return (resultado!, cambios);
    }

    /// <summary>Como SYN en la sucursal: el cambio en una transacción que solo se confirma si quedó aplicado.</summary>
    private static async Task<ResultadoDeAplicacion> EnLaSucursalAsync(EscenarioDeSesion e, Registrado r)
    {
        var cambio = new SobreDeCambio(Guid.NewGuid(), r.Tipo, r.Version, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, r.Sucursal, 1, e.Reloj.Ahora, r.Cuerpo);
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var aplicador = s.GetServices<IAplicadorDeCambio>().OfType<AplicadorDeCambiosDeInventarios>().Single();
                Assert.Contains(r.Tipo, aplicador.Tipos);
                resultado = await aplicador.AplicarAsync(cambio, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    /// <summary>Lo que los cambios escriben en las dos sucursales (para ver que repetirlos no cambia nada).</summary>
    private static Task<string> FotoAsync(EscenarioDeSesion e) => e.ConsultarEscalarAsync<string>(
        "SELECT CONCAT_WS('#', "
        + "(SELECT GROUP_CONCAT(CONCAT_WS('|', HEX(id), HEX(sucursal_id), estado, version) ORDER BY id) FROM inv_solicitud_red_recibida), "
        + "(SELECT COUNT(*) FROM inv_solicitud_red_recibida_linea), "
        + "(SELECT GROUP_CONCAT(CONCAT_WS('|', HEX(id), estado, version) ORDER BY id) FROM inv_traspaso), "
        + "(SELECT GROUP_CONCAT(CONCAT_WS('|', cantidad_recibida, cantidad_danada) ORDER BY id) FROM inv_traspaso_linea), "
        + "(SELECT GROUP_CONCAT(CONCAT_WS('|', HEX(id), HEX(sucursal_id), estado, version) ORDER BY id) FROM inv_traspaso_entrante), "
        + "(SELECT COUNT(*) FROM inv_traspaso_entrante_linea), 'fin')");

    /// <summary>El evento pasa por el central y registra un solo cambio, para <paramref name="para"/>, con el mismo tipo, versión 1 y la sucursal emisora en el cuerpo.</summary>
    private static async Task<Registrado> UnCambioAsync(EscenarioDeSesion e, string tipo, Guid emisora, Guid para)
    {
        var sobre = await UltimoAsync(e, tipo);
        Assert.Equal(emisora, sobre.SucursalId);
        var (resultado, cambios) = await EnElCentralAsync(e, sobre);
        Assert.True(resultado.Tipo == TipoDeAplicacion.Aplicado, $"{tipo}: {resultado.Tipo} {resultado.Detalle}");
        var cambio = Assert.Single(cambios); // ni para la emisora ni para la tercera
        Assert.Equal((para, tipo, 1), (cambio.Sucursal, cambio.Tipo, cambio.Version));
        Assert.Equal(emisora.ToString(), JsonElement.Parse(cambio.Cuerpo).GetProperty("sucursalEmisoraId").GetString());
        return cambio;
    }

    /// <summary>Se aplica dos veces: la segunda deja lo mismo.</summary>
    private static async Task DosVecesAsync(EscenarioDeSesion e, Registrado cambio)
    {
        Assert.Equal(TipoDeAplicacion.Aplicado, (await EnLaSucursalAsync(e, cambio)).Tipo);
        var foto = await FotoAsync(e);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await EnLaSucursalAsync(e, cambio)).Tipo);
        Assert.Equal(foto, await FotoAsync(e));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT686_1_SPEC_SYN_002_8_8_solicitud_envio_recepcion_y_cierre_bajan_a_la_otra_sucursal_una_sola_vez()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var adminA = await e.AdminAsync();
        var adminB = await e.UsuarioDeS2Async("admin2", true, [.. EscenarioInventarios.Todos]);
        await e.SerieAsync(adminA, "inv.traspaso");
        await e.SerieAsync(adminA, "inv.ajuste");
        var almacenA = await e.AlmacenAsync(adminA, "BODEGA");
        var almacenB = (await OkAsync(e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/inv/almacenes", adminB, new { clave = "MOSTRADOR", nombre = "Mostrador de S2", tipo = "vendible" }))).Propiedad("id")!;
        var producto = await e.ProductoAsync(adminA, await e.UnidadAsync(adminA), "CAM-686");
        Assert.True((await e.EntradaAsync(adminA, producto, almacenA, 10m, 12.5m)).EsCorrecto);
        await EnlacesAsync(e);

        // B solicita y A la ve. D2: con el enlace de A revocado no hay cambio y el evento sí se aplica.
        var solicitud = (await OkAsync(e.DesdeLaSegundaAsync(
            HttpMethod.Post, "/api/v1/inv/solicitudes-red", adminB, new { sucursalOrigenId = A, almacenDestinoId = almacenB, motivo = "Cliente espera", lineas = new[] { new { conceptoId = producto, cantidad = 5m } } }))).Propiedad("id")!;
        await SqlAsync(e, $"UPDATE syn_sucursal_enlace SET estado = 'revocado' WHERE sucursal_id = {Bin(A)}");
        var sinEnlace = await EnElCentralAsync(e, await UltimoAsync(e, "inv.solicitud_red.registrada"));
        Assert.Equal((TipoDeAplicacion.Aplicado, 0), (sinEnlace.Resultado.Tipo, sinEnlace.Cambios.Count));
        await SqlAsync(e, $"UPDATE syn_sucursal_enlace SET estado = 'porEnlazar' WHERE sucursal_id = {Bin(A)}");
        var registrada = await UnCambioAsync(e, "inv.solicitud_red.registrada", B, A);
        Assert.Equal(0L, await e.ContarAsync("inv_solicitud_red_recibida"));
        await DosVecesAsync(e, registrada);
        Assert.Equal(1L, await e.ContarAsync("inv_solicitud_red_recibida", $"id = {Bin(Guid.Parse(solicitud))} AND sucursal_id = {Bin(A)} AND estado = 'solicitada'"));

        // A atiende y envía; B lo ve por recibir, con su tránsito.
        var id = (await OkAsync(e.PublicarAsync("/api/v1/inv/traspasos", adminA, new { almacenOrigenId = almacenA, solicitudId = solicitud }))).Propiedad("id")!;
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", adminA, new { version = 1 }));
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", adminA, new { version = 2 }));
        var enviado = await UnCambioAsync(e, "inv.traspaso.enviado", A, B);
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Get, $"/api/v1/inv/traspasos-entrantes/{id}", adminB)).Estado);
        await DosVecesAsync(e, enviado);
        var entrante = await OkAsync(e.DesdeLaSegundaAsync(HttpMethod.Get, $"/api/v1/inv/traspasos-entrantes/{id}", adminB));
        Assert.Equal("enviado", entrante.Propiedad("estado"));
        Assert.Equal(5m, entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());
        Assert.Equal(1L, await e.ContarAsync("inv_traspaso_entrante", $"id = {Bin(Guid.Parse(id))} AND sucursal_id = {Bin(B)} AND sucursal_origen_id = {Bin(A)}"));

        // B recibe en parte y A lo refleja.
        var linea = entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        _ = await OkAsync(e.DesdeLaSegundaAsync(
            HttpMethod.Post, $"/api/v1/inv/traspasos-entrantes/{id}/recibir", adminB, new { lineas = new[] { new { lineaId = linea, cantidadRecibida = 3m, cantidadDanada = 1m } }, version = 1 }));
        var recibido = await UnCambioAsync(e, "inv.traspaso.recibido", B, A);
        Assert.Equal("enviado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM inv_traspaso WHERE id = {Bin(Guid.Parse(id))}"));
        await DosVecesAsync(e, recibido);
        Assert.Equal("recibido_parcial", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM inv_traspaso WHERE id = {Bin(Guid.Parse(id))}"));
        Assert.Equal(3m, await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad_recibida FROM inv_traspaso_linea WHERE traspaso_id = {Bin(Guid.Parse(id))}"));

        // A cierra y B lo ve cerrado, sin tránsito.
        var version = (await OkAsync(e.ObtenerAsync($"/api/v1/inv/traspasos/{id}", adminA))).Cuerpo.GetProperty("version").GetInt32();
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/cerrar", adminA, new { motivo = "Faltó y llegó dañado", version }));
        var cerrado = await UnCambioAsync(e, "inv.traspaso.cerrado", A, B);
        await DosVecesAsync(e, cerrado);
        var final = await OkAsync(e.DesdeLaSegundaAsync(HttpMethod.Get, $"/api/v1/inv/traspasos-entrantes/{id}", adminB));
        Assert.Equal("cerrado", final.Propiedad("estado"));
        Assert.Equal(0m, final.Cuerpo.GetProperty("lineas")[0].GetProperty("enTransito").GetDecimal());

        // La tercera sucursal no tiene nada.
        Assert.Equal(0L, await e.ContarAsync("inv_solicitud_red_recibida", $"sucursal_id = {Bin(Tercera)}"));
        Assert.Equal(0L, await e.ContarAsync("inv_traspaso_entrante", $"sucursal_id = {Bin(Tercera)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT686_2_un_traspaso_entre_almacenes_nunca_baja()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        await e.SerieAsync(admin, "inv.traspaso");
        var origen = await e.AlmacenAsync(admin, "BODEGA");
        var destino = await e.AlmacenAsync(admin, "MOSTRADOR");
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "ALM-686");
        Assert.True((await e.EntradaAsync(admin, producto, origen, 10m, 11m)).EsCorrecto);
        await EnlacesAsync(e);

        var id = (await OkAsync(e.PublicarAsync(
            "/api/v1/inv/traspasos", admin, new { almacenOrigenId = origen, almacenDestinoId = destino, lineas = new[] { new { conceptoId = producto, cantidad = 4 } } }))).Propiedad("id")!;
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", admin, new { version = 1 }));
        var envio = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", admin, new { version = 2 }));
        var lineaId = envio.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        _ = await OkAsync(e.PublicarAsync($"/api/v1/inv/traspasos/{id}/recibir", admin, new { lineas = new[] { new { lineaId, cantidadRecibida = 4, cantidadDanada = 0 } }, version = 3 }));

        foreach (var tipo in new[] { "inv.traspaso.enviado", "inv.traspaso.recibido" })
        {
            var sobre = await UltimoAsync(e, tipo);
            Assert.Contains("\"almacenOrigenId\"", sobre.Datos, StringComparison.Ordinal);
            var (resultado, cambios) = await EnElCentralAsync(e, sobre);
            Assert.True(resultado.Tipo == TipoDeAplicacion.Aplicado, $"{tipo}: {resultado.Tipo} {resultado.Detalle}");
            Assert.Empty(cambios);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT686_3_D1_sin_copia_aplicada_no_hay_cambio_y_una_referencia_que_falta_detiene_el_flujo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        await EnlacesAsync(e);
        var ahora = e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var (traspaso, concepto) = (Guid.NewGuid(), Guid.NewGuid());
        SobreDeEvento Sobre(string tipo, Guid sucursal, string datos) =>
            new(Guid.NewGuid(), tipo, 1, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, sucursal, null, null, Guid.NewGuid(), 1, 1, e.Reloj.Ahora, datos);

        // Central, Falta: B publica una recepción de un traspaso que A aún no tiene. Aunque la transacción se confirme, no queda cambio.
        var recepcion = "{\"traspasoId\":\"" + traspaso + "\",\"recepcionId\":\"" + Guid.NewGuid() + "\",\"sucursalOrigenId\":\"" + A + "\",\"estado\":\"recibido\",\"recibidoEn\":\"" + ahora
            + "\",\"lineas\":[{\"lineaId\":\"" + Guid.NewGuid() + "\",\"conceptoId\":\"" + concepto + "\",\"cantidadRecibida\":1,\"cantidadDanada\":0,\"acumuladaRecibida\":1,\"acumuladaDanada\":0}]}";
        var falta = await EnElCentralAsync(e, Sobre("inv.traspaso.recibido", B, recepcion), confirmar: true);
        Assert.Equal((TipoDeAplicacion.Falta, 0), (falta.Resultado.Tipo, falta.Cambios.Count));

        // Central, Error: una solicitud registrada que no publica su destino.
        var solicitud = "{\"solicitudId\":\"" + Guid.NewGuid() + "\",\"folio\":\"SR-9\",\"sucursalOrigenId\":\"" + A + "\",\"sucursalDestinoId\":\"" + B + "\",\"almacenDestinoId\":\"" + Guid.NewGuid()
            + "\",\"estado\":\"solicitada\",\"motivo\":null,\"lineas\":[{\"conceptoId\":\"" + concepto + "\",\"cantidad\":2}],\"actorId\":null,\"ocurrio\":\"" + ahora + "\"}";
        var error = await EnElCentralAsync(e, Sobre("inv.solicitud_red.registrada", A, solicitud), confirmar: true);
        Assert.Equal((TipoDeAplicacion.Error, 0), (error.Resultado.Tipo, error.Cambios.Count));
        Assert.Equal(0L, await e.ContarAsync("syn_cambio"));

        // Sucursal, D1: un envío con un concepto que B no conoce es Falta (el flujo se detiene, nunca se salta) y no escribe nada.
        var envio = "{\"traspasoId\":\"" + traspaso + "\",\"folio\":\"TR-99\",\"sucursalDestinoId\":\"" + B + "\",\"solicitudId\":null,\"estado\":\"enviado\",\"motivo\":null,\"enviadoEn\":\"" + ahora
            + "\",\"lineas\":[{\"lineaId\":\"" + Guid.NewGuid() + "\",\"conceptoId\":\"" + concepto + "\",\"cantidadSolicitada\":2,\"cantidadEnviada\":2,\"costoEnvio\":0}]";
        var sinConcepto = await EnLaSucursalAsync(e, new Registrado(B, "inv.traspaso.enviado", 1, envio + ",\"sucursalEmisoraId\":\"" + A + "\"}"));
        Assert.Equal((TipoDeAplicacion.Falta, "cat.concepto", concepto), (sinConcepto.Tipo, sinConcepto.Referencia!.Tipo, sinConcepto.Referencia.Id));
        Assert.Equal(0L, await e.ContarAsync("inv_traspaso_entrante"));

        // Sin la sucursal emisora, o si dice ser la propia, el cuerpo no es válido.
        Assert.Equal(TipoDeAplicacion.Error, (await EnLaSucursalAsync(e, new Registrado(B, "inv.traspaso.enviado", 1, envio + "}"))).Tipo);
        Assert.Equal(TipoDeAplicacion.Error, (await EnLaSucursalAsync(e, new Registrado(B, "inv.traspaso.enviado", 1, envio + ",\"sucursalEmisoraId\":\"" + B + "\"}"))).Tipo);
    }
}
