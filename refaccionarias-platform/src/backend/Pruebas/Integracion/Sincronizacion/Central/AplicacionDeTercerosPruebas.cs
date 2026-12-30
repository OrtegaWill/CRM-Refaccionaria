using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-657 (SPEC-SYN-002 §7.3, §8.3 y §13.3; BR-CORE-001): el central aplica los eventos <c>ter.*</c>. Hace de central la misma base, vaciadas las tablas de TER: usuarios y empresas ya
/// están, como en el central cuando llega una sucursal. Nombres de eventos y campos, literales propios (L4). Datos ficticios.
/// </summary>
public sealed class AplicacionDeTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly string[] Tablas =
    [
        "ter_unidad_propietario", "ter_unidad", "ter_tipo_unidad", "ter_condicion_cliente", "ter_condicion_proveedor", "ter_direccion", "ter_contacto", "ter_tercero_rol", "ter_tercero",
        "ter_clasificacion",
    ];

    private static readonly string[] TiposDeTerceros = ["ter.tercero.creado", "ter.tercero.actualizado", "ter.unidad.creada", "ter.unidad.actualizada", "ter.unidad.propietario_cambiado"];

    private const string SinPublico = "tercero_id IN (SELECT id FROM ter_tercero WHERE es_publico_general = 0)";

    /// <summary>Lo que los eventos deben reconstruir, sin «público en general» (nace solo en cada base). De los roles, sin su identificador ni su fecha: los pone el central.</summary>
    private static readonly Dictionary<string, string> Consultas = new()
    {
        ["clasificaciones"] = "SELECT * FROM ter_clasificacion ORDER BY id",
        ["terceros"] = "SELECT * FROM ter_tercero WHERE es_publico_general = 0 ORDER BY id",
        ["roles"] = $"SELECT empresa_id, tercero_id, rol FROM ter_tercero_rol WHERE {SinPublico} ORDER BY tercero_id, rol",
        ["contactos"] = $"SELECT * FROM ter_contacto WHERE {SinPublico} ORDER BY id",
        ["direcciones"] = "SELECT * FROM ter_direccion ORDER BY id",
        ["condicionesCliente"] = "SELECT * FROM ter_condicion_cliente ORDER BY id",
        ["condicionesProveedor"] = "SELECT * FROM ter_condicion_proveedor ORDER BY id",
        ["tipos"] = "SELECT * FROM ter_tipo_unidad ORDER BY id",
        ["unidades"] = "SELECT * FROM ter_unidad ORDER BY id",
        ["propietarios"] = "SELECT * FROM ter_unidad_propietario ORDER BY id",
    };

    private static async Task<List<string>> LeerAsync(EscenarioDeSesion e, string consulta)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                ? "NULL"
                : lector.GetValue(i) switch
                {
                    byte[] b => Convert.ToHexString(b),
                    DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                    var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                })));
        }

        return filas;
    }

    private static async Task<Dictionary<string, List<string>>> FotoAsync(EscenarioDeSesion e)
    {
        var foto = new Dictionary<string, List<string>>();
        foreach (var (nombre, consulta) in Consultas)
        {
            foto[nombre] = await LeerAsync(e, consulta);
        }

        return foto;
    }

    private static void AssertIguales(Dictionary<string, List<string>> esperada, Dictionary<string, List<string>> real)
    {
        foreach (var (nombre, filas) in esperada)
        {
            Assert.True(filas.SequenceEqual(real[nombre]), $"{nombre}:\nesperado\n{string.Join('\n', filas)}\nreal\n{string.Join('\n', real[nombre])}");
        }
    }

    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; " + string.Concat(Tablas.Select(t => $"DELETE FROM {t}; ")) + "SET FOREIGN_KEY_CHECKS = 1;");

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, dispositivo_id, creado_por, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo LIKE 'ter.%' ORDER BY secuencia",
            conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            sobres.Add(new SobreDeEvento(
                lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4),
                await lector.IsDBNullAsync(5) ? null : lector.GetGuid(5), await lector.IsDBNullAsync(6) ? null : lector.GetGuid(6), Guid.NewGuid(), 1, lector.GetInt64(7),
                new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(8), DateTimeKind.Utc)), lector.GetString(9)));
        }

        return sobres;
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

    private static Task<IReadOnlyList<ReferenciaDeEvento>> ClavesAsync(EscenarioDeSesion e, SobreDeEvento sobre) =>
        e.EnOperacionAsync(s => Task.FromResult(s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).Claves(sobre)));

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static Guid Campo(SobreDeEvento s, string nombre) => Guid.Parse((string)JsonNode.Parse(s.Datos)![nombre]!);

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static (TipoDeAplicacion, ReferenciaDeEvento) Par(ResultadoDeAplicacion r) => (r.Tipo, r.Referencia!);

    private sealed record Operado(EscenarioDeSesion E, string Ana, string Beto, string Clasificacion, string Unidad, string Contacto) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    private static async Task<int> VersionAsync(EscenarioDeSesion e, string tabla, string id) =>
        await e.ConsultarEscalarAsync<int>($"SELECT version FROM {tabla} WHERE id = UUID_TO_BIN('{id}')");

    private static void Ok(RespuestaHttp r, HttpStatusCode esperado = HttpStatusCode.OK) => Assert.True(r.Estado == esperado, r.Texto);

    /// <summary>
    /// Una sucursal con: una clasificación, Ana (cliente con clasificación, un contacto que pasa a principal, una dirección, condiciones de cliente y de proveedor, el rol de
    /// proveedor agregado), Beto (cliente; el rol de prospecto agregado y quitado), un tipo de unidad y una unidad de Ana que pasa a Beto.
    /// </summary>
    private async Task<Operado> OperarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin");
        var clasificacion = await e.PublicarAsync("/api/v1/ter/clasificaciones", admin, new { clave = "C657", nombre = "Mayoreo ficticio" });
        Ok(clasificacion, HttpStatusCode.Created);
        var creado = await e.PublicarAsync(
            "/api/v1/ter/terceros", admin,
            new { tipoPersona = "moral", nombre = "Transportes Ficticios 657", identificadorFiscal = "TFI010101AB7", telefono = "5550006571", roles = new[] { "cliente" }, clasificacionId = clasificacion.Propiedad("id"), confirmaDistinto = true });
        Ok(creado, HttpStatusCode.Created);
        var ana = creado.Propiedad("id")!;
        var beto = await e.TerceroOkAsync(admin, "Beto Ficticio 657", roles: ["cliente", "prospecto"]);

        var contacto = await e.PublicarAsync($"/api/v1/ter/terceros/{ana}/contactos", admin, new { nombre = "Contacto Ficticio", telefono = "5550006572", correo = "c657@ejemplo.invalid" });
        Ok(contacto, HttpStatusCode.Created);
        var contactoId = contacto.Propiedad("id")!;
        Ok(await e.ReemplazarAsync($"/api/v1/ter/terceros/{ana}/contactos/{contactoId}", admin, new { esPrincipal = true, version = await VersionAsync(e, "ter_contacto", contactoId) }));
        Ok(await e.PublicarAsync($"/api/v1/ter/terceros/{ana}/direcciones", admin, new { tipo = "fiscal", calle = "Calle Ficticia 1", codigoPostal = "68000", municipio = "Oaxaca" }), HttpStatusCode.Created);
        Ok(await e.PublicarAsync($"/api/v1/ter/terceros/{ana}/roles", admin, new { rol = "proveedor", version = await VersionAsync(e, "ter_tercero", ana) }));
        Ok(await e.ReemplazarAsync(
            $"/api/v1/ter/terceros/{ana}/condiciones", admin,
            new { cliente = new { descuentoPorcentaje = 5.25m, descuentoTope = 15m, version = 0 }, proveedor = new { condicionesPago = "30 días", plazoEntregaDias = 7, version = 0 }, motivo = "Acuerdo ficticio" }));
        Ok(await e.EliminarAsync($"/api/v1/ter/terceros/{beto}/roles/prospecto?version={await VersionAsync(e, "ter_tercero", beto)}", admin));

        var (_, unidad) = await e.TipoYUnidadAsync(admin, ana, "U-657");
        Ok(await e.ReemplazarAsync($"/api/v1/ter/unidades/{unidad}", admin, new { descripcion = "Unidad ficticia editada", version = await VersionAsync(e, "ter_unidad", unidad) }));
        e.Reloj.Avanzar(TimeSpan.FromHours(2));
        Ok(await e.PublicarAsync($"/api/v1/ter/unidades/{unidad}/cambiar-propietario", admin, new { nuevoPropietarioId = beto, motivo = "Venta ficticia", version = await VersionAsync(e, "ter_unidad", unidad) }));
        return new Operado(e, ana, beto, clasificacion.Propiedad("id")!, unidad, contactoId);
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_el_central_reconstruye_terceros_y_unidades_con_los_eventos_y_aplicarlos_dos_veces_no_cambia_nada()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var foto = await FotoAsync(e);
        Assert.Equal((1, 2, 1, 1, 1, 2), (foto["clasificaciones"].Count, foto["terceros"].Count, foto["direcciones"].Count, foto["tipos"].Count, foto["unidades"].Count, foto["propietarios"].Count));
        var sobres = await BandejaAsync(e);
        Assert.Equal(TiposDeTerceros.Order(StringComparer.Ordinal), sobres.Select(s => s.Tipo).Distinct().Order(StringComparer.Ordinal));

        await VaciarAsync(e);
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));

        // Mutación 2: aplicar todo otra vez (y en orden inverso: las fotos viejas llegan después) no duplica un contacto ni una vigencia, ni regresa nada.
        foreach (var sobre in sobres.Concat(Enumerable.Reverse(sobres)))
        {
            await AplicadoAsync(e, sobre);
        }

        AssertIguales(foto, await FotoAsync(e));
        Assert.Equal((2, 1), (await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{o.Ana}')"), await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{o.Beto}')")));
        Assert.Equal(1, await e.ContarAsync("ter_unidad_propietario", $"unidad_id = UUID_TO_BIN('{o.Unidad}') AND hasta IS NULL AND tercero_id = UUID_TO_BIN('{o.Beto}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_lo_que_no_ha_llegado_espera_la_version_vieja_no_pisa_y_otra_empresa_no_se_toca()
    {
        using var o = await OperarAsync();
        var e = o.E;
        var sobres = await BandejaAsync(e);
        var deAna = sobres.Where(s => s.Tipo.StartsWith("ter.tercero.", StringComparison.Ordinal) && Campo(s, "terceroId") == Guid.Parse(o.Ana)).ToList();
        var altaDeBeto = sobres.Single(s => s.Tipo == "ter.tercero.creado" && Campo(s, "terceroId") == Guid.Parse(o.Beto));
        var unidad = sobres.Where(s => s.Tipo is "ter.unidad.creada" or "ter.unidad.actualizada").ToList();
        var cambiado = sobres.Last(s => s.Tipo == "ter.unidad.propietario_cambiado");
        await VaciarAsync(e);

        // Sin la clasificación en la foto (un cuerpo anterior a D2), el tercero espera; con ella, la escribe.
        Assert.Equal(
            (TipoDeAplicacion.Falta, new ReferenciaDeEvento("ter.clasificacion", Guid.Parse(o.Clasificacion))),
            Par(await AplicarAsync(e, Con(deAna[0], c => c.AsObject().Remove("clasificacion")))));
        Assert.Equal(0, await e.ContarAsync("ter_tercero"));

        // La última foto de Ana llega primero; después las viejas no la regresan (gana la versión mayor).
        await AplicadoAsync(e, deAna[^1]);
        var ultima = await FotoAsync(e);
        foreach (var vieja in deAna)
        {
            await AplicadoAsync(e, vieja);
        }

        AssertIguales(ultima, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("ter_clasificacion", $"id = UUID_TO_BIN('{o.Clasificacion}')"));

        // La unidad espera al propietario que aún no llega (Beto) y, sin el tipo en la foto, al tipo.
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("ter.tercero", Guid.Parse(o.Beto))), Par(await AplicarAsync(e, unidad[^1])));
        Assert.Equal(TipoDeAplicacion.Falta, (await AplicarAsync(e, Con(unidad[0], c => c.AsObject().Remove("tipoUnidad")))).Tipo);
        Assert.Equal((TipoDeAplicacion.Falta, new ReferenciaDeEvento("ter.unidad", Guid.Parse(o.Unidad))), Par(await AplicarAsync(e, cambiado)));
        Assert.Equal(0, await e.ContarAsync("ter_unidad") + await e.ContarAsync("ter_tipo_unidad"));
        await AplicadoAsync(e, altaDeBeto);
        await AplicadoAsync(e, unidad[^1]);
        await AplicadoAsync(e, unidad[0]);
        await AplicadoAsync(e, cambiado);
        Assert.Equal(2, await e.ContarAsync("ter_unidad_propietario", $"unidad_id = UUID_TO_BIN('{o.Unidad}')"));
        Assert.Equal(1, await e.ContarAsync("ter_unidad_propietario", $"unidad_id = UUID_TO_BIN('{o.Unidad}') AND hasta IS NULL AND tercero_id = UUID_TO_BIN('{o.Beto}')"));

        // Mutación 1: con otra empresa nada se toca ni se escribe, ni siquiera un tercero que el central no tiene.
        var foto = await FotoAsync(e);
        foreach (var sobre in sobres)
        {
            var r = await AplicarAsync(e, sobre with { EmpresaId = EscenarioDeSesion.OtraEmpresaId });
            Assert.True(r.Tipo == TipoDeAplicacion.OtraEmpresa, $"{sobre.Tipo}: {r.Tipo} {r.Detalle}");
        }

        var nuevo = Con(altaDeBeto, c =>
        {
            c["terceroId"] = Guid.CreateVersion7().ToString();
            c["contactos"] = new JsonArray();
            c["roles"] = new JsonArray();
            c["identificadorFiscal"] = null;
        });
        var otroContacto = Con(deAna[^1], c => c["terceroId"] = Guid.CreateVersion7().ToString());
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarAsync(e, otroContacto with { EmpresaId = EscenarioDeSesion.OtraEmpresaId })).Tipo);
        Assert.Equal(TipoDeAplicacion.Aplicado, (await AplicarAsync(e, nuevo with { EmpresaId = EscenarioDeSesion.OtraEmpresaId })).Tipo);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') AND id = UUID_TO_BIN('{Campo(nuevo, "terceroId")}')"));
        await e.EjecutarAsync($"DELETE FROM ter_tercero WHERE empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') AND es_publico_general = 0");
        AssertIguales(foto, await FotoAsync(e));

        // DEC-305 P8 (IT-834): el mismo identificador fiscal con otro identificador de tercero se acepta con la marca de revisión, sin unir ni cambiar al primero.
        var repetido = Con(deAna[^1], c =>
        {
            c["terceroId"] = Guid.CreateVersion7().ToString();
            c["contactos"] = new JsonArray();
            c["direcciones"] = new JsonArray();
            c["condicionesCliente"] = null;
            c["condicionesProveedor"] = null;
        });
        var segundo = Campo(repetido, "terceroId");
        await AplicadoAsync(e, repetido);
        await AplicadoAsync(e, repetido);
        Assert.Equal(2, await e.ContarAsync("ter_tercero", "identificador_fiscal_clave = 'TFI010101AB7'"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{segundo}') AND posible_duplicado = 1 AND clave_fiscal_unica IS NULL AND estado = 'activo'"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "identificador_fiscal_clave = 'TFI010101AB7' AND posible_duplicado = 0 AND clave_fiscal_unica = 'TFI010101AB7' AND estado = 'activo'"));

        // Una versión posterior del marcado sigue marcada y el primero no se marca; ninguno se une ni cambia de estado.
        await AplicadoAsync(e, Con(repetido, c => c["version"] = Version(c) + 1));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "identificador_fiscal_clave = 'TFI010101AB7' AND posible_duplicado = 1"));
        Assert.Equal(2, await e.ContarAsync("ter_tercero", "identificador_fiscal_clave = 'TFI010101AB7' AND estado = 'activo'"));
        await e.EjecutarAsync($"DELETE FROM ter_tercero_rol WHERE tercero_id = UUID_TO_BIN('{segundo}'); DELETE FROM ter_tercero WHERE id = UUID_TO_BIN('{segundo}')");
        AssertIguales(foto, await FotoAsync(e));
    }

    private static int Version(JsonNode c) => c["version"]!.GetValue<int>();

    [Fact(Timeout = 300_000)]
    public async Task DEC_265_dos_sucursales_de_la_empresa_por_eventos_conservan_su_publico_y_su_clasificacion_con_su_id()
    {
        using var o = await OperarAsync();
        var e = o.E;

        // Listar crea «público en general» en la sucursal, con su evento.
        var admin = await e.UsuarioAsync("admin2");
        Ok(await e.ObtenerAsync("/api/v1/ter/terceros", admin));
        var sobres = await BandejaAsync(e);
        var publicoA = sobres.Single(s => s.Tipo == "ter.tercero.creado" && JsonNode.Parse(s.Datos)!["esPublicoGeneral"]!.GetValue<bool>());
        var altaDeAna = sobres.First(s => s.Tipo == "ter.tercero.creado" && Campo(s, "terceroId") == Guid.Parse(o.Ana));
        await VaciarAsync(e);
        await e.EjecutarAsync("DELETE FROM ter_tercero_rol WHERE empresa_id = UUID_TO_BIN('" + EscenarioDeSesion.EmpresaId + "'); DELETE FROM ter_tercero WHERE es_publico_general = 1");
        foreach (var sobre in sobres)
        {
            await AplicadoAsync(e, sobre);
        }

        // La otra sucursal de la empresa: su propio «público en general» y una clasificación con la misma clave, cada uno con su identificador.
        var (publicoB, terceroB, clasificacionB) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var deB = Con(publicoA, c => c["terceroId"] = publicoB.ToString()) with { SucursalId = EscenarioDeSesion.OtraSucursalId };
        var conClasificacion = Con(altaDeAna, c =>
        {
            c["terceroId"] = terceroB.ToString();
            c["identificadorFiscal"] = null;
            c["contactos"] = new JsonArray();
            c["clasificacionId"] = clasificacionB.ToString();
            c["clasificacion"]!["clasificacionId"] = clasificacionB.ToString();
        }) with
        { SucursalId = EscenarioDeSesion.OtraSucursalId };
        await AplicadoAsync(e, deB);
        await AplicadoAsync(e, conClasificacion);

        // Los eventos posteriores de esas filas conservan lo mismo.
        await AplicadoAsync(e, Con(deB, c => c["version"] = 2));
        await AplicadoAsync(e, Con(conClasificacion, c =>
        {
            c["version"] = 2;
            c["clasificacion"]!["version"] = 9;
            c["clasificacion"]!["nombre"] = "Nombre posterior";
        }));
        await AplicadoAsync(e, deB);

        var sufijo = "C657~" + clasificacionB.ToString("N")[^12..];
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{Campo(publicoA, "terceroId")}') AND es_publico_general = 1"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{publicoB}') AND es_publico_general = 0 AND version = 2"));
        Assert.Equal(1, await e.ContarAsync("ter_clasificacion", $"id = UUID_TO_BIN('{o.Clasificacion}') AND clave = 'C657'"));
        Assert.Equal(1, await e.ContarAsync("ter_clasificacion", $"id = UUID_TO_BIN('{clasificacionB}') AND clave = '{sufijo}' AND nombre = 'Nombre posterior' AND version = 9"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{terceroB}') AND clasificacion_id = UUID_TO_BIN('{clasificacionB}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_8_3_claves_tercero_y_unidad_con_sus_propietarios()
    {
        using var o = await OperarAsync();
        var sobres = await BandejaAsync(o.E);
        foreach (var s in sobres.Where(s => s.Tipo.StartsWith("ter.tercero.", StringComparison.Ordinal)))
        {
            Assert.Equal([new ReferenciaDeEvento("ter.tercero", Campo(s, "terceroId"))], await ClavesAsync(o.E, s));
        }

        var unidad = new ReferenciaDeEvento("ter.unidad", Guid.Parse(o.Unidad));
        var (ana, beto) = (new ReferenciaDeEvento("ter.tercero", Guid.Parse(o.Ana)), new ReferenciaDeEvento("ter.tercero", Guid.Parse(o.Beto)));
        var cambio = sobres.Last(s => s.Tipo == "ter.unidad.propietario_cambiado");
        Assert.Equal([unidad, ana, beto], await ClavesAsync(o.E, cambio));
        Assert.Equal([unidad, ana], await ClavesAsync(o.E, sobres.First(s => s.Tipo == "ter.unidad.propietario_cambiado")));
        Assert.Equal([unidad, ana], await ClavesAsync(o.E, sobres.Single(s => s.Tipo == "ter.unidad.creada")));
        Assert.Equal([unidad, ana, beto], await ClavesAsync(o.E, sobres.Last(s => s.Tipo == "ter.unidad.actualizada")));
        Assert.Empty(await ClavesAsync(o.E, cambio with { Datos = "no es json" }));
    }

    [Fact(Timeout = 180_000)]
    public async Task SYN_002_8_3_el_anfitrion_central_real_registra_el_aplicador_y_la_linea_base_de_terceros()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var alcance = c.Servicios.CreateAsyncScope();
        var aplicadores = alcance.ServiceProvider.GetServices<IAplicadorDeEvento>().ToList();
        var sinAplicador = TiposDeTerceros.Where(t => !aplicadores.Any(a => a.Tipos.Contains(t, StringComparer.Ordinal))).ToList();
        Assert.Empty(sinAplicador);
        Assert.Single(alcance.ServiceProvider.GetServices<IExportadorDeLineaBase>(), x => x.Modulo == "ter");
    }
}
