using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-573 (SPEC-TAL-004 §6.1 puntos 8 y 12; DEC-265 D1 a D4): releer la entrega guardada y las fotografías de entrega, por HTTP. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_12_la_entrega_se_relee_y_el_saldo_la_firma_la_sucursal_y_el_alcance_se_respetan()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);
        _ = await CerradaAsync(c);
        await e.EjecutarAsync($"UPDATE tal_recepcion SET lectura_uso = 1000 WHERE orden_id = UUID_TO_BIN('{x.Orden}')");
        var ruta = $"{Orden(x)}/entrega";

        // Antes de entregar, "entrega": null.
        var antes = await e.ObtenerAsync(ruta, quien.ConGarantia);
        Assert.True(antes.Estado == HttpStatusCode.OK, antes.Texto);
        Assert.Equal(JsonValueKind.Null, antes.Cuerpo.GetProperty("entrega").ValueKind);

        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it573-").FullName;
        Guid firma;
        try
        {
            firma = await EscenarioTaller.ArchivoAsync(e, carpeta, "tal_orden_firma_entrega", x.Orden);
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }

        object[] garantias = [new { lineaId = c.ManoObra, dias = 30, condiciones = "No cubre mal uso" }];
        var pide = await EntregarAsync(c, quien.ConGarantia, 1500m, motivo: null, archivo: firma, garantias: garantias);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", quien.Gerente, new { motivo = "Cliente de confianza" })).Estado == HttpStatusCode.OK);
        var entregaId = EscenarioTaller.NuevoId();
        var entregada = await EntregarAsync(c, quien.ConGarantia, 1500m, motivo: null, archivo: firma, garantias: garantias, autorizacion: solicitud, entregaId: entregaId);
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);

        var leida = await e.ObtenerAsync(ruta, quien.ConGarantia);
        Assert.True(leida.Estado == HttpStatusCode.OK, leida.Texto);
        var entrega = leida.Cuerpo.GetProperty("entrega");
        Assert.Equal((entregaId, "Persona Ficticia Recibe", 1500m, "conSaldo", 750m, firma.ToString()), (entrega.GetProperty("entregaId").GetString(), entrega.GetProperty("recibioNombre").GetString(),
            entrega.GetProperty("lecturaUsoSalida").GetDecimal(), entrega.GetProperty("condicionPago").GetString(), entrega.GetProperty("saldoAlEntregar").GetDecimal(),
            entrega.GetProperty("aceptacionArchivoId").GetString()));
        Assert.False(entrega.TryGetProperty("sinAceptacionMotivo", out _));
        var momento = entrega.GetProperty("momento").GetDateTimeOffset().UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        var entrego = entrega.GetProperty("entrego");
        Assert.Equal(1, await e.ContarAsync("tal_entrega", $"id = UUID_TO_BIN('{entregaId}') AND momento = '{momento}' AND entrego_id = UUID_TO_BIN('{entrego.GetProperty("id").GetString()}')"));
        Assert.Equal(1, await e.ContarAsync("core_usuario", $"id = UUID_TO_BIN('{entrego.GetProperty("id").GetString()}') AND nombre = '{entrego.GetProperty("nombre").GetString()}'"));
        var garantia = entrega.GetProperty("garantias").EnumerateArray().Single();
        Assert.Equal((c.ManoObra, "manoObra", "No cubre mal uso"), (garantia.GetProperty("lineaId").GetString(), garantia.GetProperty("tipo").GetString(), garantia.GetProperty("condiciones").GetString()));

        // Sin tal.importe.consultar no viaja el saldo; la firma sí, con tal.orden.consultar_todas.
        var consultor = await e.UsuarioConLimitesAsync("consultor", ["tal.orden.consultar", "tal.orden.consultar_todas"]);
        var sinImportes = (await e.ObtenerAsync(ruta, consultor)).Cuerpo.GetProperty("entrega");
        Assert.False(sinImportes.TryGetProperty("saldoAlEntregar", out _));
        Assert.Equal(firma.ToString(), sinImportes.GetProperty("aceptacionArchivoId").GetString());

        // El mecánico: al cerrar ya no tiene asignación vigente y la orden no existe para él; con ella la lee, sin el archivo de la firma ni el saldo. Otra sucursal, 404.
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(ruta, x.Mecanico)).Estado);
        await e.EjecutarAsync($"UPDATE tal_asignacion SET hasta = NULL WHERE orden_id = UUID_TO_BIN('{x.Orden}') AND tecnico_id = UUID_TO_BIN('{x.TecnicoId}')");
        var delMecanico = await e.ObtenerAsync(ruta, x.Mecanico);
        Assert.True(delMecanico.Estado == HttpStatusCode.OK, delMecanico.Texto);
        var acotada = delMecanico.Cuerpo.GetProperty("entrega");
        Assert.Equal(entregaId, acotada.GetProperty("entregaId").GetString());
        Assert.False(acotada.TryGetProperty("aceptacionArchivoId", out _));
        Assert.False(acotada.TryGetProperty("saldoAlEntregar", out _));
        var norte = await e.UsuarioEnLaSegundaSucursalAsync("asesor-norte", "tal.orden.consultar", "tal.orden.consultar_todas", "tal.importe.consultar");
        Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Get, ruta, norte)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_TAL_004_12_las_fotografias_de_entrega_las_carga_quien_entrega_y_las_lee_quien_consulta_la_orden()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-tal-it573-").FullName;
        try
        {
            using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, carpetaDeArchivos: carpeta);
            var m = await EscenarioTaller.MundoAsync(e);
            var orden = (await m.AbiertaAsync()).Propiedad("id")!;
            var entrega = await e.UsuarioConLimitesAsync("entrega", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.orden.entregar"]);
            var consultor = await e.UsuarioConLimitesAsync("consultor", ["tal.orden.consultar", "tal.orden.consultar_todas"]);
            var mecanico = await e.UsuarioConLimitesAsync("mecanico", ["tal.orden.consultar"]);
            var norte = await e.UsuarioEnLaSegundaSucursalAsync("asesor-norte", "tal.orden.consultar", "tal.orden.consultar_todas");

            Assert.Equal(HttpStatusCode.Forbidden, (await SubirFotoAsync(e, consultor, orden)).Estado);
            var subida = await SubirFotoAsync(e, entrega, orden);
            Assert.True(subida.Estado == HttpStatusCode.Created, subida.Texto);
            var foto = subida.Propiedad("id");

            Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/core/archivos/{foto}", consultor)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/core/archivos/{foto}", mecanico)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.DesdeLaSegundaAsync(HttpMethod.Get, $"/api/v1/core/archivos/{foto}", norte)).Estado);
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private static async Task<RespuestaHttp> SubirFotoAsync(EscenarioDeSesion e, string token, string orden)
    {
        using var formulario = new MultipartFormDataContent();
        var archivo = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 5, 7, 3]);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        formulario.Add(archivo, "archivo", "entrega.png");
        formulario.Add(new StringContent("tal_orden_entrega"), "entidad");
        formulario.Add(new StringContent(orden), "entidadId");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/core/archivos") { Content = formulario };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, respuesta.Content.Headers.ContentType?.MediaType == "application/json" ? JsonElement.Parse(texto) : null, respuesta);
    }
}
