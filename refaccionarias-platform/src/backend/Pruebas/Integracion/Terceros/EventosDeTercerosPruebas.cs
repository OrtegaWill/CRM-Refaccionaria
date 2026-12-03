using System.Net;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-036, SPEC-SYN-002 §13.3 y DEC-139: los eventos de terceros llevan el registro completo (con contactos, direcciones y condiciones, y la versión anterior) y las
/// unidades publican su alta, cada cambio, su baja y el cambio de propietario con sus vigencias. Los nombres de los eventos y de sus campos son literales de la prueba.
/// </summary>
public sealed class EventosDeTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static async Task<List<JsonElement>> EventosAsync(EscenarioDeSesion e, string tipo)
    {
        var cuerpos = new List<JsonElement>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = @t ORDER BY secuencia", conexion);
        _ = comando.Parameters.AddWithValue("@t", tipo);
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            using var json = JsonDocument.Parse(lector.GetString(0));
            cuerpos.Add(json.RootElement.Clone());
        }

        return cuerpos;
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_IT036_5_los_eventos_de_tercero_llevan_el_registro_completo_con_contactos_direcciones_condiciones_y_version_anterior()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        var creado = await e.TerceroAsync(admin, "Transportes del Norte", "TNO010101AB1", "5550001111", ["cliente"]);
        Assert.Equal(HttpStatusCode.Created, creado.Estado);
        var id = creado.Propiedad("id")!;

        // Alta: el evento ya lleva roles y el contacto principal; no hay versión anterior.
        var alta = Assert.Single(await EventosAsync(e, "ter.tercero.creado"));
        Assert.Equal($"{id}|Transportes del Norte|TNO010101AB1|1", $"{alta.GetProperty("terceroId")}|{alta.GetProperty("nombre")}|{alta.GetProperty("identificadorFiscal")}|{alta.GetProperty("version")}");
        Assert.Equal(JsonValueKind.Null, alta.GetProperty("versionAnterior").ValueKind);
        Assert.Equal(["cliente"], alta.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal("5550001111", Assert.Single(alta.GetProperty("contactos").EnumerateArray()).GetProperty("telefono").GetString());

        // Un contacto, una dirección y las condiciones: cada cambio publica el tercero completo.
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync($"/api/v1/ter/terceros/{id}/contactos", admin, new { nombre = "Ana Pérez", puesto = "Compras", telefono = "5552223333", correo = "ana@ejemplo.invalid" })).Estado);
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync($"/api/v1/ter/terceros/{id}/direcciones", admin, new { tipo = "fiscal", calle = "Calle 1", codigoPostal = "68000", municipio = "Oaxaca" })).Estado);
        var condiciones = await e.ReemplazarAsync($"/api/v1/ter/terceros/{id}/condiciones", admin, new { cliente = new { descuentoPorcentaje = 5m, descuentoTope = 15m, version = 0 }, motivo = "Acuerdo comercial" });
        Assert.Equal(HttpStatusCode.OK, condiciones.Estado);

        var versionDeLaBase = await e.ConsultarEscalarAsync<long>($"SELECT version FROM ter_tercero WHERE id = UUID_TO_BIN('{id}')");
        var cambios = await EventosAsync(e, "ter.tercero.actualizado");
        Assert.Equal(3, cambios.Count);
        var ultimo = cambios[^1];
        Assert.Equal(versionDeLaBase, ultimo.GetProperty("version").GetInt64());
        Assert.Equal(versionDeLaBase - 1, ultimo.GetProperty("versionAnterior").GetInt64());
        Assert.Equal(["Ana Pérez", "Transportes del Norte"], ultimo.GetProperty("contactos").EnumerateArray().Select(c => c.GetProperty("nombre").GetString()!).Order(StringComparer.Ordinal));
        Assert.Equal(2, ultimo.GetProperty("contactos").GetArrayLength());
        var direccion = Assert.Single(ultimo.GetProperty("direcciones").EnumerateArray());
        Assert.Equal("fiscal|Calle 1|68000|Oaxaca", $"{direccion.GetProperty("tipo")}|{direccion.GetProperty("calle")}|{direccion.GetProperty("codigoPostal")}|{direccion.GetProperty("municipio")}");
        var cliente = ultimo.GetProperty("condicionesCliente");
        Assert.Equal("5|15", $"{cliente.GetProperty("descuentoPorcentaje").GetDecimal():0.####}|{cliente.GetProperty("descuentoTope").GetDecimal():0.####}");
        Assert.Equal(JsonValueKind.Null, ultimo.GetProperty("condicionesProveedor").ValueKind);

        // El evento anterior (solo el contacto) todavía no tiene dirección: cada uno es la foto del momento.
        Assert.Equal(0, cambios[0].GetProperty("direcciones").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, cambios[1].GetProperty("condicionesCliente").ValueKind);

        // Editar el tercero publica el registro completo con la versión que tenía.
        var antes = Convert.ToInt32(versionDeLaBase, System.Globalization.CultureInfo.InvariantCulture);
        var editado = await e.ReemplazarAsync($"/api/v1/ter/terceros/{id}", admin, new { nombreComercial = "Norte", version = antes });
        Assert.Equal(HttpStatusCode.OK, editado.Estado);
        var trasEditar = (await EventosAsync(e, "ter.tercero.actualizado"))[^1];
        Assert.Equal($"Norte|{antes}", $"{trasEditar.GetProperty("nombreComercial")}|{trasEditar.GetProperty("versionAnterior")}");
        Assert.Equal(1, trasEditar.GetProperty("direcciones").GetArrayLength());

        // Sin secretos ni datos de acceso.
        Assert.All(await EventosAsync(e, "ter.%"), c => Assert.DoesNotMatch("(?i)contrasena|password|secreto|token", c.GetRawText()));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_IT036_5_las_unidades_publican_alta_edicion_baja_y_cambio_de_propietario_con_sus_vigencias()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.TerceroOkAsync(admin, "Ana");
        var beto = await e.TerceroOkAsync(admin, "Beto");
        var (tipo, unidad) = await e.TipoYUnidadAsync(admin, ana, "UNI-1");

        var creada = Assert.Single(await EventosAsync(e, "ter.unidad.creada"));
        Assert.Equal($"{unidad}|{tipo}|UNI-1|activa|1", $"{creada.GetProperty("unidadId")}|{creada.GetProperty("tipoUnidadId")}|{creada.GetProperty("identificador")}|{creada.GetProperty("estado")}|{creada.GetProperty("version")}");
        var vigencia = Assert.Single(creada.GetProperty("propietarios").EnumerateArray());
        Assert.Equal(ana, vigencia.GetProperty("terceroId").GetString());
        Assert.Equal(JsonValueKind.Null, vigencia.GetProperty("hasta").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/ter/unidades/{unidad}", admin, new { descripcion = "Tractocamión", lecturaUso = 1200.5m, version = 1 })).Estado);
        var editada = Assert.Single(await EventosAsync(e, "ter.unidad.actualizada"));
        Assert.Equal("Tractocamión|1200.5|2", $"{editada.GetProperty("descripcion")}|{editada.GetProperty("lecturaUso")}|{editada.GetProperty("version")}");

        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/ter/unidades/{unidad}/cambiar-propietario", admin, new { nuevoPropietarioId = beto, motivo = "Venta", version = 2 })).Estado);
        var cambiada = (await EventosAsync(e, "ter.unidad.actualizada"))[^1];
        var propietarios = cambiada.GetProperty("propietarios").EnumerateArray().ToList();
        Assert.Equal([ana, beto], propietarios.Select(p => p.GetProperty("terceroId").GetString()));
        Assert.NotEqual(JsonValueKind.Null, propietarios[0].GetProperty("hasta").ValueKind);
        Assert.Equal(JsonValueKind.Null, propietarios[1].GetProperty("hasta").ValueKind);
        Assert.Equal("Venta", propietarios[1].GetProperty("motivo").GetString());
        Assert.Single(await EventosAsync(e, "ter.unidad.propietario_cambiado"), c => c.GetProperty("propietarioNuevoId").GetString() == beto);

        var baja = await e.ReemplazarAsync($"/api/v1/ter/unidades/{unidad}", admin, new { estado = "baja", version = 3 });
        Assert.Equal(HttpStatusCode.OK, baja.Estado);
        Assert.Equal("baja", (await EventosAsync(e, "ter.unidad.actualizada"))[^1].GetProperty("estado").GetString());
    }
}
