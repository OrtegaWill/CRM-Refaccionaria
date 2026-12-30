using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-834 (DEC-305 P8; SPEC-SYN-002 §9.1): dos terceros con el mismo identificador fiscal entran al central, el segundo con la marca de revisión. Solo se marca el que llega después:
/// una versión nueva del primero no lo marca ni le quita la llave. Y las operaciones de FIN y COM de ambos se aplican (no quedan en <c>Falta(ter.tercero)</c>). Datos ficticios; literales propios (L4).
/// </summary>
public sealed class DuplicadoPorRfcConOperacionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly string[] TablasDeTerceros =
    [
        "ter_unidad_propietario", "ter_unidad", "ter_condicion_cliente", "ter_condicion_proveedor", "ter_direccion", "ter_contacto", "ter_tercero_rol", "ter_tercero",
    ];

    private static async Task<SobreDeEvento> UltimoDeTercerosAsync(EscenarioDeSesion e)
    {
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'ter.tercero.%' ORDER BY secuencia DESC LIMIT 1",
            conexion).ExecuteReaderAsync();
        Assert.True(await lector.ReadAsync());
        return new SobreDeEvento(
            lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4),
            await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), await lector.IsDBNullAsync(6) ? null : lector.GetGuid(6), Guid.NewGuid(), 1, lector.GetInt64(7),
            new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(8), DateTimeKind.Utc)), lector.GetString(9));
    }

    /// <summary>Como SYN: el evento corre en una transacción que solo se confirma si quedó aplicado.</summary>
    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var aplicador = s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo));
                resultado = await aplicador.AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    [Fact(Timeout = 300_000)]
    public async Task DEC_305_P8_solo_se_marca_el_que_llega_despues_y_las_operaciones_de_FIN_y_COM_de_ambos_se_aplican()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        var creado = await e.PublicarAsync(
            "/api/v1/ter/terceros", admin,
            new { tipoPersona = "moral", nombre = "Transportes Ficticios 834", identificadorFiscal = "TFI010101AB7", telefono = "5550008341", roles = new[] { "proveedor" }, confirmaDistinto = true });
        Assert.Equal(HttpStatusCode.Created, creado.Estado);
        var primero = Guid.Parse(creado.Propiedad("id")!);
        var evento = await UltimoDeTercerosAsync(e);

        // El central parte sin el tercero: llegan primero el uno y después el otro, con el mismo RFC.
        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(TablasDeTerceros.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");
        var segundo = Guid.CreateVersion7();
        var delSegundo = Con(evento, c =>
        {
            c["terceroId"] = segundo.ToString();
            c["contactos"] = new JsonArray();
            c["direcciones"] = new JsonArray();
            c["condicionesCliente"] = null;
            c["condicionesProveedor"] = null;
        });
        await AplicadoAsync(e, evento);
        await AplicadoAsync(e, delSegundo);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = {Gu(primero)} AND posible_duplicado = 0 AND clave_fiscal_unica = 'TFI010101AB7'"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = {Gu(segundo)} AND posible_duplicado = 1 AND clave_fiscal_unica IS NULL"));

        // Una versión nueva del PRIMERO no lo marca ni le quita la llave (IT-834: solo se marca el que llega después).
        await AplicadoAsync(e, Con(evento, c => c["version"] = c["version"]!.GetValue<int>() + 1));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = {Gu(primero)} AND posible_duplicado = 0 AND clave_fiscal_unica = 'TFI010101AB7'"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "identificador_fiscal_clave = 'TFI010101AB7' AND posible_duplicado = 0"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "identificador_fiscal_clave = 'TFI010101AB7' AND posible_duplicado = 1"));

        // FIN y COM: las operaciones de cada uno de los dos se aplican, ninguna espera a un tercero.
        var sucursal = evento.SucursalId;
        foreach (var (proveedor, folio) in new[] { (primero, "F-8341"), (segundo, "F-8342") })
        {
            var pagar = new JsonObject
            {
                ["filas"] = new JsonObject
                {
                    ["fin_documento_pagar"] = new JsonArray(new JsonObject
                    {
                        ["id"] = Guid.CreateVersion7().ToString(),
                        ["sucursal_id"] = sucursal.ToString(),
                        ["proveedor_id"] = proveedor.ToString(),
                        ["origen_tipo"] = "com.documento_proveedor",
                        ["origen_id"] = Guid.CreateVersion7().ToString(),
                        ["folio_proveedor"] = folio,
                        ["fecha_documento"] = "2026-11-30",
                        ["vence"] = "2026-12-30",
                        ["fecha_programada"] = null,
                        ["importe"] = 100.00m,
                        ["saldo"] = 100.00m,
                        ["estado"] = "abierto",
                        ["moneda"] = "MXN",
                        ["creado_en"] = "2026-11-30T10:00:00.000Z",
                        ["creado_por"] = null,
                        ["dispositivo_id"] = null,
                        ["actualizado_en"] = null,
                        ["actualizado_por"] = null,
                        ["version"] = 1,
                    }),
                },
            };
            await AplicadoAsync(e, evento with { Id = Guid.NewGuid(), Tipo = "fin.documento_pagar.registrado", Version = 1, Datos = pagar.ToJsonString() });

            var cotizacion = new JsonObject
            {
                ["filas"] = new JsonObject
                {
                    ["com_cotizacion_proveedor"] = new JsonArray(new JsonObject
                    {
                        ["id"] = Guid.CreateVersion7().ToString(),
                        ["sucursal_id"] = sucursal.ToString(),
                        ["proveedor_id"] = proveedor.ToString(),
                        ["requisicion_id"] = null,
                        ["referencia_proveedor"] = "COT-" + folio,
                        ["fecha"] = "2026-11-30",
                        ["vigente_hasta"] = null,
                        ["plazo_entrega_dias"] = null,
                        ["moneda"] = "MXN",
                        ["descartada"] = 0,
                        ["huella"] = new string('a', 64),
                        ["creado_en"] = "2026-11-30T10:00:00.000Z",
                        ["creado_por"] = null,
                        ["dispositivo_id"] = null,
                        ["actualizado_en"] = null,
                        ["actualizado_por"] = null,
                        ["version"] = 1,
                    }),
                },
            };
            await AplicadoAsync(e, evento with { Id = Guid.NewGuid(), Tipo = "com.cotizacion_proveedor.registrada", Version = 1, Datos = cotizacion.ToJsonString() });
        }

        Assert.Equal(2, await e.ContarAsync("fin_documento_pagar", $"proveedor_id IN ({Gu(primero)}, {Gu(segundo)})"));
        Assert.Equal(2, await e.ContarAsync("com_cotizacion_proveedor", $"proveedor_id IN ({Gu(primero)}, {Gu(segundo)})"));
    }
}
