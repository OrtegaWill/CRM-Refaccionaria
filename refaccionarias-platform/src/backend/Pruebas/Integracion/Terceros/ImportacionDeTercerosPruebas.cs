using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>SPEC-TER-001 §14 (DEC-207; IT-200): importación de clientes y proveedores. Criterios IMP-1 a IMP-7 y casos de §14.12. Datos ficticios.</summary>
public sealed partial class ImportacionDeTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/ter/importaciones";

    private static readonly string[] Permisos = [.. EscenarioTerceros.Todos, "ter.tercero.importar"];

    private Task<EscenarioDeSesion> EscenarioAsync(string filasInmediatas = "5000") => EscenarioDeSesion.CrearAsync(
        MySql, RutaDeMigracionesDelProducto,
        new Dictionary<string, string?>
        {
            ["Plataforma:Sesion:VidaAccesoMinutos"] = "600",
            ["Plataforma:Terceros:FilasInmediatas"] = filasInmediatas,
            ["Plataforma:Terceros:SegundosEntreImportaciones"] = "1",
        });

    private static byte[] Csv(params string[] renglones) => Encoding.UTF8.GetBytes(string.Join("\r\n", renglones) + "\r\n");

    private static async Task<RespuestaHttp> EnviarAsync(EscenarioDeSesion e, string token, byte[] bytes, bool simular, string? huella = null, string nombre = "terceros.csv", string? clave = null, Guid? id = null)
    {
        using var contenido = new MultipartFormDataContent();
        contenido.Add(new ByteArrayContent(bytes), "archivo", nombre);
        contenido.Add(new StringContent(simular ? "true" : "false"), "simular");
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
        }

        if (id is not null)
        {
            contenido.Add(new StringContent(id.Value.ToString()), "id");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, Ruta) { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", clave ?? Guid.NewGuid().ToString("N"));
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }

    private static async Task<RespuestaHttp> AplicarAsync(EscenarioDeSesion e, string token, byte[] bytes)
    {
        var simulada = await EnviarAsync(e, token, bytes, true);
        Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);
        return await EnviarAsync(e, token, bytes, false, simulada.Propiedad("huella"));
    }

    private static int Numero(RespuestaHttp r, string campo) => r.Cuerpo.GetProperty(campo).GetInt32();

    private static List<(int Fila, string Codigo)> Filas(RespuestaHttp r, string lista) =>
        [.. r.Cuerpo.GetProperty(lista).EnumerateArray().Select(x => (x.GetProperty("fila").GetInt32(), x.GetProperty("codigo").GetString()!))];

    private static Task<long> Eventos(EscenarioDeSesion e) => e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'ter.%'");

    private static async Task MonedaYListaAsync(EscenarioDeSesion e)
    {
        var moneda = Guid.NewGuid();
        await e.EjecutarAsync($"INSERT INTO core_moneda (id, empresa_id, clave, descripcion, creado_en) VALUES (UUID_TO_BIN('{moneda}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'XTS', 'Moneda de prueba', UTC_TIMESTAMP(3))");
        foreach (var (clave, activa) in new[] { ("L1", 1), ("L0", 0) })
        {
            await e.EjecutarAsync(
                "INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, activa, creado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{clave}', 'Lista {clave}', UUID_TO_BIN('{moneda}'), {activa}, UTC_TIMESTAMP(3))");
        }
    }

    private const string Completo =
        "clave_externa,nombre,tipo_persona,identificador_fiscal,roles,contacto_nombre,telefono,direccion_tipo,calle,codigo_postal,lista_precio,descuento_porcentaje,descuento_desde,descuento_hasta,condiciones_pago,plazo_entrega_dias,moneda";

    private static byte[] ArchivoCompleto() => Csv(
        Completo,
        "C-1,Transportes Ficticios,moral,TFI010101AA1,cliente,Persona Uno,5550000001,entrega,Calle Uno,01000,L1,5.5,2026-01-01,2026-12-31,,,",
        "P-1,Proveedora Imaginaria,moral,,proveedor,,,,,,,,,,Contado,3,XTS",
        "A-1,Ambos Inventados,,,cliente|proveedor,,,,,,,,,,,,");

    [Fact(Timeout = 180_000)]
    public async Task IMP_2_IMP_3_IMP_4_simular_no_escribe_aplicar_crea_completo_y_repetir_no_cambia_nada()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        await MonedaYListaAsync(e);
        var archivo = ArchivoCompleto();
        var eventos = await Eventos(e);

        var sinSimular = await EnviarAsync(e, admin, archivo, false);
        var otra = await EnviarAsync(e, admin, archivo, false, new string('a', 64));
        var simulada = await EnviarAsync(e, admin, archivo, true);
        Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);
        Assert.Equal("ter.importacion.simulacion_requerida", sinSimular.Codigo);
        Assert.Equal("ter.importacion.simulacion_obsoleta", otra.Codigo);
        Assert.Equal(3, Numero(simulada, "tercerosCreados"));
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "clave_externa IS NOT NULL"));
        Assert.Equal(eventos, await Eventos(e));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'ter_tercero'"));

        var aplicada = await EnviarAsync(e, admin, archivo, false, simulada.Propiedad("huella"));

        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        Assert.Equal("aplicada", aplicada.Propiedad("estado"));
        Assert.Equal(3, Numero(aplicada, "tercerosCreados"));
        Assert.Contains((4, "ter.importacion.ficha_incompleta"), Filas(aplicada, "advertencias"));
        Assert.Equal(3, await e.ContarAsync("ter_tercero", "clave_externa IS NOT NULL"));
        Assert.Equal(4, await e.ContarAsync("ter_tercero_rol", "tercero_id IN (SELECT id FROM ter_tercero WHERE clave_externa IS NOT NULL)"));
        Assert.Equal(1, await e.ContarAsync("ter_contacto", "telefono = '5550000001' AND es_principal = 1 AND consentimiento_comunicaciones = 0"));
        Assert.Equal(1, await e.ContarAsync("ter_direccion", "calle = 'Calle Uno' AND codigo_postal = '01000'"));
        Assert.Equal(1, await e.ContarAsync("ter_condicion_cliente", "descuento_porcentaje = 5.5 AND lista_precio_id IS NOT NULL AND descuento_hasta > descuento_desde"));
        Assert.Equal(1, await e.ContarAsync("ter_condicion_proveedor", "plazo_entrega_dias = 3 AND moneda_id IS NOT NULL"));
        var tipos = await e.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(tipo ORDER BY secuencia) FROM syn_bandeja_salida WHERE tipo LIKE 'ter.%'");
        Assert.True(await Eventos(e) == eventos + 3, tipos);
        Assert.Equal(3, await e.ContarAsync("core_bitacora", "entidad = 'ter_tercero' AND accion = 'alta'"));
        var lista = await e.ObtenerAsync("/api/v1/ter/terceros?q=Transportes", admin);
        Assert.Equal("C-1", lista.Cuerpo.GetProperty("datos")[0].GetProperty("claveExterna").GetString());

        // Listar crea el público en general la primera vez, con su evento: se vuelve a contar.
        var despuesDeListar = await Eventos(e);

        var repetida = await AplicarAsync(e, admin, archivo);

        Assert.True(repetida.Estado == HttpStatusCode.Created, repetida.Texto);
        Assert.Equal((0, 0, 3), (Numero(repetida, "tercerosCreados"), Numero(repetida, "tercerosActualizados"), Numero(repetida, "filasSinCambio")));
        Assert.Equal(despuesDeListar, await Eventos(e));
        Assert.Equal(3, await e.ContarAsync("ter_tercero", "clave_externa IS NOT NULL AND version = 1"));

        var contratos = await e.EnOperacionAsync(p => p.GetRequiredService<ITerceros>()
            .BuscarPorClavesExternasAsync(EscenarioDeSesion.EmpresaId, ["c-1", "P-1", "P-1", "no-existe"], CancellationToken.None));
        Assert.Equal(["P-1", "c-1"], contratos.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["cliente"], contratos["C-1"].Roles);
        Assert.Empty(await e.EnOperacionAsync(p => p.GetRequiredService<ITerceros>()
            .BuscarPorClavesExternasAsync(EscenarioDeSesion.OtraEmpresaId, ["C-1"], CancellationToken.None)));
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_1_con_un_error_no_se_escribe_nada_y_se_reportan_todas_las_filas()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        await MonedaYListaAsync(e);
        var archivo = Csv(
            "clave_externa,nombre,roles,descuento_porcentaje,descuento_tope,descuento_desde,descuento_hasta,lista_precio,moneda,plazo_entrega_dias",
            "B-1,Correcto Ficticio,cliente,,,,,,,",
            "R-1,Repetido Uno,cliente,,,,,,,",
            "r-1,Repetido Dos,cliente,,,,,,,",
            "E-1,Sin rol,proveedor,5,,,,,,",
            "E-2,Rangos,cliente,101,0,,,,,",
            "E-3,Vigencia,cliente,5,,2026-02-02,2026-02-01,,,",
            "E-4,Lista inactiva,cliente,,,,,L0,,",
            "E-5,Moneda,proveedor,,,,,,ZZZ,",
            "E-6,Prospecto,prospecto,,,,,,,");
        var eventos = await Eventos(e);

        var simulada = await EnviarAsync(e, admin, archivo, true);
        var aplicada = await EnviarAsync(e, admin, archivo, false, simulada.Propiedad("huella"));

        var errores = Filas(simulada, "errores");
        Assert.Contains((3, "ter.importacion.fila_repetida"), errores);
        Assert.Contains((4, "ter.importacion.fila_repetida"), errores);
        Assert.Contains((5, "ter.condicion.rol_no_asignado"), errores);
        Assert.Contains((6, "ter.condicion.porcentaje_fuera_de_rango"), errores);
        Assert.Contains((6, "ter.condicion.tope_fuera_de_rango"), errores);
        Assert.Contains((7, "ter.condicion.vigencia_incoherente"), errores);
        Assert.Contains((8, "ter.condicion.lista_no_existe"), errores);
        Assert.Contains((9, "ter.condicion.moneda_no_valida"), errores);
        Assert.Contains((10, "ter.tercero.rol_no_valido"), errores);
        Assert.DoesNotContain(errores, x => x.Fila == 2);
        Assert.Equal("ter.importacion.con_errores", aplicada.Codigo);
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "clave_externa IS NOT NULL"));
        Assert.Equal(eventos, await Eventos(e));
        var guardada = await e.ObtenerAsync($"{Ruta}/{aplicada.Propiedad("importacionId")}?pagina=1&tamano=2", admin);
        Assert.Equal("fallida", guardada.Propiedad("estado"));
        Assert.Equal(2, guardada.Cuerpo.GetProperty("errores").GetArrayLength());
        var cargas = await e.ObtenerAsync(Ruta, admin);
        Assert.DoesNotContain("\"errores\"", cargas.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_2_resuelve_por_identificador_agrega_rol_y_la_celda_vacia_no_borra()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        var sinClave = await e.TerceroOkAsync(admin, "Refacciones Supuestas", "RSU010101AA1", ["cliente"]);
        await e.EjecutarAsync($"UPDATE ter_tercero SET nombre_comercial = 'Comercial' WHERE id = UUID_TO_BIN('{sinClave}')");

        var aplicada = await AplicarAsync(e, admin, Csv(
            "clave_externa;nombre;roles;identificador_fiscal;nombre_comercial;telefono",
            "S-1;Refacciones Supuestas;proveedor;rsu010101aa1;;5550000002",
            "N-1;Refacciones Supuesta;cliente;;;5550000002"));

        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        Assert.Equal((1, 1), (Numero(aplicada, "tercerosCreados"), Numero(aplicada, "tercerosActualizados")));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{sinClave}') AND clave_externa = 'S-1' AND nombre_comercial = 'Comercial' AND version = 2 AND incompleto = 0"));
        Assert.Equal(2, await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{sinClave}')"));
        Assert.Contains((3, "ter.importacion.posible_duplicado"), Filas(aplicada, "advertencias"));

        var ambigua = await EnviarAsync(e, admin, Csv("clave_externa,nombre,roles,identificador_fiscal", "OTRA,Otra,cliente,RSU010101AA1", "N-1,Cambio,cliente,RSU010101AA1"), true);

        Assert.Contains((2, "ter.importacion.coincidencia_ambigua"), Filas(ambigua, "errores"));
        Assert.Contains((3, "ter.tercero.identificador_fiscal_repetido"), Filas(ambigua, "errores"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_5_sin_los_permisos_responde_403_y_no_registra_nada()
    {
        using var e = await EscenarioAsync();
        var sinImportar = await e.UsuarioAsync("sin", EscenarioTerceros.Todos);
        var sinCondiciones = await e.UsuarioAsync("parcial", [.. Permisos.Where(p => p != PermisosDeTerceros.TerceroCondiciones)]);
        var sinEditar = await e.UsuarioAsync("noedita", [.. Permisos.Where(p => p != PermisosDeTerceros.TerceroEditar)]);
        var simple = Csv("clave_externa,nombre,roles", "X-1,Equis,cliente");
        var conCondiciones = Csv("clave_externa,nombre,roles,descuento_porcentaje", "X-1,Equis,cliente,5");

        foreach (var r in new[]
        {
            await EnviarAsync(e, sinImportar, simple, true),
            await EnviarAsync(e, sinCondiciones, conCondiciones, true),
            await EnviarAsync(e, sinEditar, simple, true),
        })
        {
            Assert.True(r.Estado == HttpStatusCode.Forbidden && r.Codigo == "core.permiso.denegado", r.Texto);
        }

        Assert.Equal(0, await e.ContarAsync("ter_importacion"));
        var permitida = await EnviarAsync(e, sinCondiciones, simple, true);
        Assert.True(permitida.Estado == HttpStatusCode.Created, permitida.Texto);
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_7_la_misma_clave_convive_entre_empresas_y_una_carga_ajena_no_existe()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        var ajeno = Guid.NewGuid();
        var carga = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, clave_externa, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Ajeno', 'activo', 'ajeno', 'K-1', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO ter_importacion (id, empresa_id, sucursal_id, nombre_archivo, estado, simular, huella, total_filas, filas_correctas, filas_con_error, errores, advertencias, creado_en) "
            + $"VALUES (UUID_TO_BIN('{carga}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}'), 'a.csv', 'simulada', 1, REPEAT('a', 64), 1, 1, 0, '[]', '[]', UTC_TIMESTAMP(3))");

        var aplicada = await AplicarAsync(e, admin, Csv("clave_externa,nombre,roles", "K-1,Propio Ficticio,cliente"));
        var otra = await e.ObtenerAsync($"{Ruta}/{carga}", admin);

        Assert.Equal(1, Numero(aplicada, "tercerosCreados"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{ajeno}') AND nombre = 'Ajeno' AND version = 1"));
        Assert.Equal(2, await e.ContarAsync("ter_tercero", "clave_externa = 'K-1'"));
        Assert.Equal(HttpStatusCode.NotFound, otra.Estado);
        Assert.Equal(2, (await e.ObtenerAsync(Ruta, admin)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_6_sobre_el_maximo_inmediato_corre_en_segundo_plano_y_borra_el_archivo()
    {
        using var e = await EscenarioAsync("2");
        var admin = await e.UsuarioAsync("admin", Permisos);

        var enCola = await AplicarAsync(e, admin, Csv("clave_externa,nombre,roles", "Q-1,Uno Cola,cliente", "Q-2,Segundo En Cola,cliente", "Q-3,Tercera Fila Distinta,cliente"));

        Assert.True(enCola.Estado == HttpStatusCode.Accepted, enCola.Texto);
        Assert.Equal("procesando", enCola.Propiedad("estado"));
        var final = enCola;
        for (var i = 0; i < 60 && final.Propiedad("estado") == "procesando"; i++)
        {
            await Task.Delay(500);
            final = await e.ObtenerAsync($"{Ruta}/{enCola.Propiedad("id")}", admin);
        }

        Assert.True(final.Propiedad("estado") == "aplicada", final.Texto);
        Assert.Equal(3, Numero(final, "tercerosCreados"));
        Assert.Equal(100, Numero(final, "avance"));
        Assert.Equal(0, await e.ContarAsync("ter_importacion", "contenido IS NOT NULL"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_1_los_archivos_no_validos_se_rechazan_y_windows_1252_se_lee()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        using var plantilla = new HttpRequestMessage(HttpMethod.Get, Ruta + "/plantilla");
        plantilla.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        plantilla.Headers.TryAddWithoutValidation("Authorization", "Bearer " + admin);
        var bytes = await (await e.Cliente.SendAsync(plantilla)).Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes.Take(3).Select(b => (int)b));
        Assert.StartsWith("clave_externa,nombre,tipo_persona,nombre_comercial,identificador_fiscal,roles,clasificacion,contacto_nombre", Encoding.UTF8.GetString(bytes[3..]), StringComparison.Ordinal);

        var excel = await EnviarAsync(e, admin, [0x50, 0x4B, 3, 4, 0], true, nombre: "a.xlsx");
        var desconocida = await EnviarAsync(e, admin, Csv("clave_externa,nombre,roles,sorpresa", "1,a,cliente,x"), true);
        var grande = await EnviarAsync(e, admin, Csv(["clave_externa,nombre,roles", .. Enumerable.Repeat("1,a,cliente", 50_001)]), true);
        var latino = await EnviarAsync(e, admin, Encoding.Latin1.GetBytes("clave_externa;nombre;roles\r\nW-1;Peña Ficticia;cliente\r\n"), true);

        Assert.Equal("ter.importacion.archivo_no_valido", excel.Codigo);
        Assert.Equal("ter.importacion.archivo_no_valido", desconocida.Codigo);
        Assert.Equal("ter.importacion.archivo_demasiado_grande", grande.Codigo);
        var aplicada = await EnviarAsync(e, admin, Encoding.Latin1.GetBytes("clave_externa;nombre;roles\r\nW-1;Peña Ficticia;cliente\r\n"), false, latino.Propiedad("huella"));
        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "nombre = 'Peña Ficticia'"));
    }
}
