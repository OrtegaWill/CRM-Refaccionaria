using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Fiscal;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>SPEC-TER-001 §14.12 (IT-200, ciclo 2): casos 7, 8 con FIS, 12, 15 y 17, la huella de otra empresa, el reintento por bloqueo mutuo y la moneda de las condiciones. Datos ficticios.</summary>
public sealed partial class ImportacionDeTercerosPruebas
{
    private static async Task<RespuestaHttp> EsperarFinAsync(EscenarioDeSesion e, string token, string id)
    {
        var carga = await e.ObtenerAsync($"{Ruta}/{id}", token);
        for (var i = 0; i < 80 && carga.Propiedad("estado") == "procesando"; i++)
        {
            await Task.Delay(500);
            carga = await e.ObtenerAsync($"{Ruta}/{id}", token);
        }

        return carga;
    }

    private static async Task EsperarAsync(EscenarioDeSesion e, string tabla, string condicion)
    {
        for (var i = 0; i < 300 && await e.ContarAsync(tabla, condicion) == 0; i++)
        {
            await Task.Delay(100);
        }

        Assert.True(await e.ContarAsync(tabla, condicion) > 0, condicion);
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_3_caso_7_la_misma_clave_de_idempotencia_devuelve_lo_guardado_y_admite_un_archivo_de_mas_de_1_MB()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        var relleno = new string('x', 480);
        var archivo = Csv(["clave_externa,nombre,roles,condiciones_pago,direccion_tipo,referencias", .. Enumerable.Range(1, 1200).Select(i => $"G-{i},Ficticio {Guid.NewGuid():N},proveedor,{relleno},entrega,{relleno}")]);
        Assert.InRange(archivo.Length, 1024 * 1024 + 1, 5 * 1024 * 1024);

        var primera = await EnviarAsync(e, admin, archivo, true, clave: "k-grande");
        var repetida = await EnviarAsync(e, admin, archivo, true, clave: "k-grande");
        var distinta = await EnviarAsync(e, admin, Csv("clave_externa,nombre,roles", "G-1,Otro Cuerpo,cliente"), true, clave: "k-grande");

        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        Assert.Equal(1200, Numero(primera, "filasCorrectas"));
        Assert.Equal((HttpStatusCode.Created, primera.Texto), (repetida.Estado, repetida.Texto));
        Assert.True(repetida.Original.Headers.Contains("Idempotency-Replayed"));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto"), (distinta.Estado, distinta.Codigo));
        Assert.Equal(1, await e.ContarAsync("ter_importacion"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_4_la_huella_de_una_simulacion_de_otra_empresa_no_habilita_aplicar()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        var archivo = Csv("clave_externa,nombre,roles", "H-1,Huella Ajena,cliente");
        var huella = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(archivo));
        await e.EjecutarAsync(
            "INSERT INTO ter_importacion (id, empresa_id, sucursal_id, nombre_archivo, estado, simular, huella, total_filas, filas_correctas, filas_con_error, errores, advertencias, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}'), 'a.csv', 'simulada', 1, '{huella}', 1, 1, 0, '[]', '[]', UTC_TIMESTAMP(3))");

        var aplicada = await EnviarAsync(e, admin, archivo, false, huella);

        Assert.Equal("ter.importacion.simulacion_requerida", aplicada.Codigo);
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "clave_externa = 'H-1'"));
        // La huella sí era la del archivo: simulado en la propia empresa, aplica.
        var propia = await AplicarAsync(e, admin, archivo);
        Assert.True(propia.Estado == HttpStatusCode.Created, propia.Texto);
        Assert.Equal(huella, (await EnviarAsync(e, admin, archivo, true)).Propiedad("huella"), ignoreCase: true);
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_1_IMP_2_caso_8_el_generico_de_FIS_no_resuelve_ni_se_repite_y_caso_12_el_publico_en_general_no_cambia()
    {
        using var f = await EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await f.E.TiendaAsync();
        var e = f.E;
        var importa = await e.UsuarioAsync("importa", Permisos);
        var previo = await e.PublicarAsync("/api/v1/ter/terceros", t.Admin, new { tipoPersona = "moral", nombre = "Mostrador Inventado", identificadorFiscal = "XAXX010101000", roles = new[] { "cliente" } });
        Assert.True(previo.Estado == HttpStatusCode.Created, previo.Texto);
        _ = await e.ObtenerAsync("/api/v1/ter/terceros", t.Admin);
        const string Publico = "es_publico_general = 1 AND empresa_id = UUID_TO_BIN('";
        var delPublico = Publico + EscenarioDeSesion.EmpresaId + "')";
        var nombre = await e.ConsultarEscalarAsync<string>("SELECT nombre FROM ter_tercero WHERE " + delPublico);
        var antes = await e.ConsultarEscalarAsync<string>("SELECT CONCAT_WS('|', nombre, IFNULL(identificador_fiscal, ''), IFNULL(clave_externa, ''), version) FROM ter_tercero WHERE " + delPublico);

        var aplicada = await AplicarAsync(e, importa, Csv(
            "clave_externa,nombre,roles,identificador_fiscal,telefono",
            $"PG-1,{nombre},cliente,,5550000009",
            "PG-2,Taller Ficticio,cliente,XAXX010101000,",
            "PG-3,Distribuidora Supuesta,cliente,xaxx010101000,"));

        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        Assert.Equal((3, 0), (Numero(aplicada, "tercerosCreados"), Numero(aplicada, "tercerosActualizados")));
        Assert.Equal(antes, await e.ConsultarEscalarAsync<string>("SELECT CONCAT_WS('|', nombre, IFNULL(identificador_fiscal, ''), IFNULL(clave_externa, ''), version) FROM ter_tercero WHERE " + delPublico));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "nombre = 'Mostrador Inventado' AND clave_externa IS NULL AND version = 1"));

        // Ni aunque tuviera clave externa: la fila que resolvería a él se rechaza.
        await e.EjecutarAsync("UPDATE ter_tercero SET clave_externa = 'PG-0' WHERE " + delPublico);
        var directa = await EnviarAsync(e, importa, Csv("clave_externa,nombre,roles", "PG-0,Cambiado,cliente"), true);
        Assert.Contains((2, "ter.tercero.publico_general_no_editable"), Filas(directa, "errores"));
    }

    private const string ArchivoDelChoque = "clave_externa,nombre,roles,identificador_fiscal";

    private static byte[] FilasDelChoque() => Csv(
        ArchivoDelChoque, "M-1,Primera Fila Ficticia,cliente,", "M-2,Segunda Supuesta,cliente,", "M-3,Tercera Imaginaria,cliente,TIM010101AA1");

    /// <summary>Un alta «en pantalla» del mismo identificador que aún no confirma: la planificación no la ve y la inserción de la importación la espera.</summary>
    private static async Task<(MySqlConnection Conexion, MySqlTransaction Transaccion)> AltaEnVueloAsync(EscenarioDeSesion e)
    {
        var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var transaccion = await conexion.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await using var orden = new MySqlCommand(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, identificador_fiscal, identificador_fiscal_clave, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'moral', 'Alta en pantalla', 'activo', 'alta en pantalla', 'TIM010101AA1', 'TIM010101AA1', UTC_TIMESTAMP(3))",
            conexion, transaccion);
        _ = await orden.ExecuteNonQueryAsync();
        return (conexion, transaccion);
    }

    [Theory(Timeout = 180_000)]
    [InlineData("5000")]
    [InlineData("2")]
    public async Task IMP_1_IMP_6_caso_15_el_identificador_tomado_a_media_aplicacion_hace_fallar_la_carga_completa(string filasInmediatas)
    {
        using var e = await EscenarioAsync(filasInmediatas);
        var admin = await e.UsuarioAsync("admin", Permisos);
        var archivo = FilasDelChoque();
        var simulada = await EnviarAsync(e, admin, archivo, true);
        var eventos = await Eventos(e);
        var (conexion, transaccion) = await AltaEnVueloAsync(e);
        await using var _1 = conexion;
        await using var _2 = transaccion;

        var envio = EnviarAsync(e, admin, archivo, false, simulada.Propiedad("huella"));
        // La carga ya planificó: la inmediata registró «procesando»; la de la cola ya publicó avance.
        await EsperarAsync(e, "ter_importacion", filasInmediatas == "2" ? "simular = 0 AND avance > 0" : "simular = 0");
        await transaccion.CommitAsync();
        var respuesta = await envio;
        var id = filasInmediatas == "2" ? respuesta.Propiedad("id") : respuesta.Propiedad("importacionId");
        Assert.True(id is not null, respuesta.Texto);
        var carga = await EsperarFinAsync(e, admin, id!);

        Assert.True(carga.Propiedad("estado") == "fallida", carga.Texto);
        Assert.Contains((4, "ter.tercero.identificador_fiscal_repetido"), Filas(carga, "errores"));
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "clave_externa IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "identificador_fiscal_clave = 'TIM010101AA1'"));
        Assert.Equal(eventos, await Eventos(e));
        Assert.Equal(0, await e.ContarAsync("ter_importacion", "contenido IS NOT NULL"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_6_caso_17_tras_un_paro_la_inmediata_queda_fallida_y_la_de_la_cola_se_retoma()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        var archivo = Csv("clave_externa,nombre,roles", "Z-1,Retomada Ficticia,cliente");
        var enCola = (await EnviarAsync(e, admin, archivo, true)).Propiedad("id")!;
        var inmediata = (await EnviarAsync(e, admin, archivo, true)).Propiedad("id")!;

        // Así quedan en la base al detenerse el servidor: la inmediata sin archivo, la de la cola con él y un intento gastado.
        await e.EjecutarAsync($"UPDATE ter_importacion SET estado = 'procesando', simular = 0, avance = 0, creado_en = '2020-01-01' WHERE id = UUID_TO_BIN('{inmediata}')");
        var interrumpida = await EsperarFinAsync(e, admin, inmediata);
        Assert.True(interrumpida.Propiedad("estado") == "fallida", interrumpida.Texto);
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "clave_externa = 'Z-1'"));

        await e.EjecutarAsync($"UPDATE ter_importacion SET estado = 'procesando', simular = 0, avance = 0, intentos = 1, contenido = UNHEX('{Convert.ToHexString(archivo)}') WHERE id = UUID_TO_BIN('{enCola}')");
        var retomada = await EsperarFinAsync(e, admin, enCola);
        Assert.True(retomada.Propiedad("estado") == "aplicada", retomada.Texto);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "clave_externa = 'Z-1'"));
        Assert.Equal(0, await e.ContarAsync("ter_importacion", "contenido IS NOT NULL"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_6_caso_17_tras_tres_fallos_inesperados_queda_fallida_sin_nada_a_medias()
    {
        using var e = await EscenarioAsync("2");
        var admin = await e.UsuarioAsync("admin", Permisos);
        await e.EjecutarAsync("CREATE TRIGGER prueba_falla_ter BEFORE INSERT ON ter_tercero FOR EACH ROW IF NEW.clave_externa = 'M-3' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla inyectada'; END IF");
        var eventos = await Eventos(e);

        var enCola = await AplicarAsync(e, admin, FilasDelChoque());
        Assert.True(enCola.Estado == HttpStatusCode.Accepted, enCola.Texto);
        var final = await EsperarFinAsync(e, admin, enCola.Propiedad("id")!);

        Assert.True(final.Propiedad("estado") == "fallida", final.Texto);
        Assert.Equal(1, await e.ContarAsync("ter_importacion", "intentos = 3 AND contenido IS NULL"));
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "clave_externa IS NOT NULL"));
        Assert.Equal(eventos, await Eventos(e));
    }

    private const string Choque = "SIGNAL SQLSTATE '40001' SET MYSQL_ERRNO = 1213, MESSAGE_TEXT = 'bloqueo mutuo inyectado'";

    [Fact(Timeout = 180_000)]
    public async Task IMP_2_un_bloqueo_mutuo_en_la_aplicacion_inmediata_se_reintenta_con_el_mismo_id()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        var archivo = FilasDelChoque();
        var huella = (await EnviarAsync(e, admin, archivo, true)).Propiedad("huella");
        // La variable de sesión sobrevive a la reversión y el reintento usa la misma conexión: choca una sola vez.
        await using (var conexion = new MySqlConnection(new MySqlConnectionStringBuilder(e.Cadena) { AllowUserVariables = true }.ConnectionString))
        {
            await conexion.OpenAsync();
            await using var orden = new MySqlCommand($"CREATE TRIGGER prueba_choque_ter BEFORE INSERT ON ter_tercero FOR EACH ROW IF @prueba_choque IS NULL THEN SET @prueba_choque = 1; {Choque}; END IF", conexion);
            _ = await orden.ExecuteNonQueryAsync();
        }

        var id = Guid.NewGuid();

        var aplicada = await EnviarAsync(e, admin, archivo, false, huella, id: id);

        Assert.True(aplicada.Estado == HttpStatusCode.Created, aplicada.Texto);
        Assert.Equal((id.ToString(), "aplicada"), (aplicada.Propiedad("id"), aplicada.Propiedad("estado")));
        Assert.Equal(3, await e.ContarAsync("ter_tercero", "clave_externa IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("ter_importacion", "simular = 0"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IMP_2_agotados_los_reintentos_se_puede_reenviar_con_la_misma_clave_y_el_mismo_id()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        var archivo = FilasDelChoque();
        var huella = (await EnviarAsync(e, admin, archivo, true)).Propiedad("huella");
        await e.EjecutarAsync($"CREATE TRIGGER prueba_choque_ter BEFORE INSERT ON ter_tercero FOR EACH ROW {Choque}");
        var id = Guid.NewGuid();

        var agotada = await EnviarAsync(e, admin, archivo, false, huella, clave: "k-choque", id: id);
        var consultada = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        await e.EjecutarAsync("DROP TRIGGER prueba_choque_ter");
        var ajeno = await EnviarAsync(e, admin, Csv("clave_externa,nombre,roles", "M-9,Otro Archivo,cliente"), true);
        var conOtroArchivo = await EnviarAsync(e, admin, Csv("clave_externa,nombre,roles", "M-9,Otro Archivo,cliente"), false, ajeno.Propiedad("huella"), id: id);
        var reenviada = await EnviarAsync(e, admin, archivo, false, huella, clave: "k-choque", id: id);
        var otraVez = await EnviarAsync(e, admin, archivo, false, huella, id: id);

        Assert.Equal((HttpStatusCode.Conflict, "core.operacion.reintentable"), (agotada.Estado, agotada.Codigo));
        Assert.Equal("fallida", consultada.Propiedad("estado"));
        Assert.Equal("core.datos_invalidos", conOtroArchivo.Codigo);
        Assert.True(reenviada.Estado == HttpStatusCode.Created, reenviada.Texto);
        Assert.Equal("aplicada", reenviada.Propiedad("estado"));
        Assert.Equal("core.datos_invalidos", otraVez.Codigo);
        Assert.Equal(3, await e.ContarAsync("ter_tercero", "clave_externa IS NOT NULL"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_001_las_condiciones_de_proveedor_solo_admiten_una_moneda_activa_general_o_de_la_empresa()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin", Permisos);
        var id = await e.TerceroOkAsync(admin, "Proveedora con moneda", roles: ["proveedor"]);
        async Task<Guid> MonedaAsync(string clave, Guid? empresa, int activa)
        {
            var moneda = Guid.NewGuid();
            var duenia = empresa is null ? "NULL" : $"UUID_TO_BIN('{empresa}')";
            await e.EjecutarAsync($"INSERT INTO core_moneda (id, empresa_id, clave, descripcion, activo, creado_en) VALUES (UUID_TO_BIN('{moneda}'), {duenia}, '{clave}', 'Moneda de prueba', {activa}, UTC_TIMESTAMP(3))");
            return moneda;
        }

        var propia = await MonedaAsync("XPR", EscenarioDeSesion.EmpresaId, 1);
        var general = await MonedaAsync("XGE", null, 1);
        var ajena = await MonedaAsync("XAJ", EscenarioDeSesion.OtraEmpresaId, 1);
        var inactiva = await MonedaAsync("XIN", EscenarioDeSesion.EmpresaId, 0);
        Task<RespuestaHttp> Poner(Guid moneda, int version) =>
            e.ReemplazarAsync($"/api/v1/ter/terceros/{id}/condiciones", admin, new { proveedor = new { monedaId = moneda, version }, motivo = "Acuerdo comercial de prueba" });

        foreach (var mala in new[] { ajena, inactiva, Guid.NewGuid() })
        {
            var r = await Poner(mala, 0);
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Codigo == "ter.condicion.moneda_no_valida", r.Texto);
        }

        Assert.Equal(0, await e.ContarAsync("ter_condicion_proveedor"));
        var alta = await Poner(propia, 0);
        var cambio = await Poner(general, 1);
        var cambioMalo = await Poner(ajena, 2);

        Assert.True(alta.Estado == HttpStatusCode.OK, alta.Texto);
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);
        Assert.Equal("ter.condicion.moneda_no_valida", cambioMalo.Codigo);
        Assert.Equal(1, await e.ContarAsync("ter_condicion_proveedor", $"moneda_id = UUID_TO_BIN('{general}') AND version = 2"));
    }
}
