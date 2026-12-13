using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress;

/// <summary>
/// Clasificador de respuestas (SPEC-FIS-002 §6.3 y §6.7), una fila por caso con literales propios (L4): códigos HTTP y cuerpos escritos aquí. Puro, sin red. Lo desconocido es «no se sabe».
/// </summary>
public sealed class ClasificadorDeRespuestasPruebas
{
    private static ResultadoDeTimbrado Alta(int codigo, string? cuerpo, TimeSpan? plazo = null) =>
        Assert.IsType<Clasificacion.Final>(ClasificadorDeRespuestas.Clasificar(new RespuestaDelProveedor(codigo, cuerpo, plazo), esAlta: true, null)).Resultado;

    private static string Error(string codigo, string? subcodigo = null, string? detalle = null) =>
        "{\"code\":\"" + codigo + "\"" + (subcodigo is null ? string.Empty : ",\"subcode\":\"" + subcodigo + "\"") + (detalle is null ? string.Empty : ",\"detail\":\"" + detalle + "\"") + "}";

    [Theory]
    [InlineData(401, "unauthorized")]
    [InlineData(402, "insufficient_credits")]
    [InlineData(402, "monthly_limit_reached")]
    [InlineData(403, "forbidden")]
    public void Credencial_saldo_o_cuenta_ajena_detienen_la_cuenta(int codigo, string error) =>
        Assert.IsType<ResultadoDeTimbrado.CuentaDetenida>(Alta(codigo, Error(error)));

    [Fact]
    public void El_429_es_no_disponible_con_su_plazo() =>
        Assert.Equal(TimeSpan.FromSeconds(12), Assert.IsType<ResultadoDeTimbrado.NoDisponible>(Alta(429, Error("rate_limited"), TimeSpan.FromSeconds(12))).ReintentarDespues);

    [Theory]
    [InlineData(500, "internal_error")]
    [InlineData(503, "pac_unavailable")]
    [InlineData(503, "billing_unavailable")]
    [InlineData(409, "request_in_flight")]
    [InlineData(418, "teapot")]
    [InlineData(400, "otro_codigo")]
    [InlineData(422, "otro_codigo")]
    [InlineData(404, "not_found")]
    [InlineData(301, "moved")]
    public void Lo_que_no_esta_en_la_tabla_y_los_5xx_son_no_se_sabe_sin_atencion(int codigo, string error)
    {
        var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(Alta(codigo, Error(error)));
        Assert.False(r.RequiereAtencion);
    }

    [Theory]
    [InlineData(200, "")]
    [InlineData(201, "no es json")]
    [InlineData(201, "{\"status\":\"stamped\"}")]
    [InlineData(500, null)]
    public void Cuerpo_ilegible_o_sin_recurso_es_no_se_sabe(int codigo, string? cuerpo) => Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(Alta(codigo, cuerpo));

    [Fact]
    public void Validacion_es_rechazo_y_con_fecha_fuera_de_rango_categoria_fecha()
    {
        var fecha = Assert.IsType<ResultadoDeTimbrado.Rechazado>(Alta(400, Error("validation_error", "fecha_out_of_range")));
        Assert.Equal(("fecha_out_of_range", CategoriaDeRechazo.Fecha), (fecha.Codigo, fecha.Categoria));
        var otra = Assert.IsType<ResultadoDeTimbrado.Rechazado>(Alta(400, Error("validation_error")));
        Assert.Equal(("validation_error", CategoriaDeRechazo.Otra), (otra.Codigo, otra.Categoria));
    }

    [Fact]
    public void IT592_el_sobre_real_es_problem_json_en_la_raiz_y_sin_detail_el_detalle_son_los_campos()
    {
        const string cuerpo = "{\"type\":\"https://x.invalid/e\",\"title\":\"Validation error\",\"status\":400,\"code\":\"validation_error\",\"detail\":\"\"," +
            "\"errors\":[{\"path\":\"campo.uno\",\"message\":\"Falta\"},{\"path\":\"campo.dos\",\"message\":\"Inválido\"}]}";

        var r = Assert.IsType<ResultadoDeTimbrado.Rechazado>(Alta(400, cuerpo));

        Assert.Equal("validation_error", r.Codigo);
        Assert.Equal("campo.uno: Falta; campo.dos: Inválido", r.Mensaje);
    }

    [Fact]
    public void Rechazo_del_sat_lleva_su_codigo_y_el_reuso_de_clave_pide_atencion()
    {
        var sat = Assert.IsType<ResultadoDeTimbrado.Rechazado>(Alta(422, Error("sat_rejected", detalle: "CFDI40147: El RFC no existe.")));
        Assert.Equal(("CFDI40147", "CFDI40147: El RFC no existe.", CategoriaDeRechazo.Otra), (sat.Codigo, sat.Mensaje, sat.Categoria));
        Assert.Equal("sat_rejected", Assert.IsType<ResultadoDeTimbrado.Rechazado>(Alta(422, Error("sat_rejected", detalle: "sin código"))).Codigo);
        Assert.True(Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(Alta(422, Error("idempotency_key_reuse"))).RequiereAtencion);
    }

    [Fact]
    public void En_una_consulta_un_400_o_422_no_es_rechazo_y_el_404_pide_atencion()
    {
        static ResultadoDeTimbrado Consulta(int codigo, string cuerpo) =>
            Assert.IsType<Clasificacion.Final>(ClasificadorDeRespuestas.Clasificar(new RespuestaDelProveedor(codigo, cuerpo), esAlta: false, null)).Resultado;

        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(Consulta(400, Error("validation_error")));
        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(Consulta(422, Error("sat_rejected")));
        Assert.True(Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(Consulta(404, Error("not_found"))).RequiereAtencion);
    }

    [Theory]
    [InlineData("stamping", false, "nosesabe")]
    [InlineData("stamped", true, "nosesabe")]
    [InlineData("stamping", true, "nosesabe")]
    [InlineData("stamped", false, "descargar")]
    [InlineData("stamp_failed", false, "rechazado")]
    [InlineData("algo_nuevo", false, "nosesabe")]
    public void El_estado_del_recurso_se_traduce_y_needs_reconciliation_manda(string estado, bool conciliacion, string esperado)
    {
        var cuerpo = "{\"id\":\"inv_9\",\"status\":\"" + estado + "\",\"livemode\":false,\"needsReconciliation\":" + (conciliacion ? "true" : "false")
            + ",\"failure\":{\"code\":\"E1\",\"detail\":\"Falló.\"}}";
        var c = ClasificadorDeRespuestas.Clasificar(new RespuestaDelProveedor(201, cuerpo), esAlta: true, null);

        var obtenido = c switch
        {
            Clasificacion.Descargar => "descargar",
            Clasificacion.Final { Resultado: ResultadoDeTimbrado.Rechazado { Codigo: "E1" } } => "rechazado",
            Clasificacion.Final { Resultado: ResultadoDeTimbrado.NoSeSabe { RequiereAtencion: false, ProveedorDocumentoId: "inv_9" } } => "nosesabe",
            _ => c.ToString(),
        };
        Assert.Equal(esperado, obtenido);
    }

    [Theory]
    [InlineData(202, "{\"id\":\"inv_9\",\"status\":\"cancel_pending\",\"livemode\":false}", "EnProceso")]
    [InlineData(202, "{\"id\":\"inv_9\",\"status\":\"cancelled\",\"livemode\":true}", "NoSeSabe")]
    [InlineData(422, "{\"code\":\"sat_rejected\",\"satStatus\":\"NoCancelable\"}", "Rechazada")]
    [InlineData(429, "{\"code\":\"rate_limited\"}", "NoDisponible")]
    [InlineData(402, "{\"code\":\"insufficient_credits\"}", "CuentaDetenida")]
    [InlineData(500, "{\"code\":\"internal_error\"}", "NoSeSabe")]
    [InlineData(503, "{\"code\":\"pac_unavailable\"}", "NoSeSabe")]
    [InlineData(409, "{\"code\":\"request_in_flight\"}", "NoSeSabe")]
    [InlineData(400, "{\"code\":\"validation_error\"}", "NoSeSabe")]
    public void Cancelacion_se_traduce_por_codigo_y_estado(int codigo, string cuerpo, string esperado)
    {
        Assert.Equal(esperado, ClasificadorDeRespuestas.Cancelacion(new RespuestaDelProveedor(codigo, cuerpo))!.GetType().Name);
        Assert.Null(ClasificadorDeRespuestas.Cancelacion(new RespuestaDelProveedor(202, "{\"id\":\"inv_9\",\"status\":\"cancelled\",\"livemode\":false}")));
    }
    // Revisión fiscal de IT-592: path y message del proveedor van a la bitácora y a la pantalla sin los valores del receptor.
    [Fact]
    public void IT592_el_detalle_del_proveedor_no_lleva_rfc_correo_ni_valores_del_receptor()
    {
        const string cuerpo = "{\"code\":\"validation_error\",\"detail\":\"\",\"errors\":[" +
            "{\"path\":\"receiver.rfc\",\"message\":\"El RFC XEXX010101000 no existe\"}," +
            "{\"path\":\"receiver.name\",\"message\":\"No coincide con 'Ficticio Pruebas SA'\"}," +
            "{\"path\":\"receiver.email\",\"message\":\"Correo nadie@ejemplo.invalid inválido\"}," +
            "{\"path\":\"receiver.zip\",\"message\":\"CP 99999 no corresponde\"}]}";

        var detalle = ErrorDelProveedor.Leer(cuerpo).Detalle!;

        Assert.Equal("receiver.rfc: El RFC … no existe; receiver.name: No coincide con …; receiver.email: Correo … inválido; receiver.zip: CP … no corresponde", detalle);
        Assert.Equal("Falló con …", ErrorDelProveedor.Leer("{\"code\":\"x\",\"detail\":\"Falló con \\\"XAXX010101000\\\"\"}").Detalle);
    }
}
