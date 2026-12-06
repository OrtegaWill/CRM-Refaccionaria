using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>SPEC-AUT-001 §5.1 «Versiones del catálogo» (IT-048, parte 2): BR-AUT-005, AC-AUT-04, DEC-123 y DEC-156. Todo dato es inventado.</summary>
public sealed class VersionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };
    private const string Ruta = "/api/v1/aut/versiones";
    private const string Cabecera = "numeroParte,marca,modelo,anio,motor,region,posicion,lado,fuente,nota\n";

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static byte[] Zip(params (string Nombre, byte[] Contenido)[] entradas)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, true))
        {
            foreach (var (nombre, contenido) in entradas)
            {
                using var flujo = zip.CreateEntry(nombre).Open();
                flujo.Write(contenido);
            }
        }

        return memoria.ToArray();
    }

    private static (string, byte[]) Csv(string nombre, string texto) => (nombre, Encoding.UTF8.GetBytes(texto));

    private static string Fila(string parte, string posicion = "delantera", string nota = "Nota de prueba", string fuente = "Fuente de prueba") =>
        $"{parte},MARCA-PRUEBA,MODELO-PRUEBA,2020,Motor de prueba A,MX,{posicion},ambos,{fuente},{nota}\n";

    private static byte[] Paquete(string aplicaciones, string referencias = "PRB-0001,PRB-0002,equivalente,Fuente de prueba,\n", params (string Nombre, byte[] Contenido)[] extras) =>
        Zip([
            .. extras,
            Csv("marcas.csv", "clave,nombre\nMARCA-PRUEBA,Marca de prueba\n"),
            Csv("modelos.csv", "marca,clave,nombre\nMARCA-PRUEBA,MODELO-PRUEBA,Modelo de prueba\n"),
            Csv("configuraciones.csv", "marca,modelo,anio,motor,region\nMARCA-PRUEBA,MODELO-PRUEBA,2020,Motor de prueba A,MX\n"),
            Csv("tiposParte.csv", "clave,nombre,nivel,padre,dependeDeMotor\nTIPO-PRUEBA,Tipo de prueba,tipo,,true\n"),
            Csv("partes.csv", "numero,tipoParte,marcaParte,descripcion\nPRB-0001,TIPO-PRUEBA,,Parte uno\nPRB-0002,TIPO-PRUEBA,,Parte dos\nPRB-0003,TIPO-PRUEBA,,Parte tres\n"),
            Csv("aplicaciones.csv", Cabecera + aplicaciones),
            Csv("referenciasCruzadas.csv", "numeroOrigen,numeroDestino,tipo,fuente,nota\n" + referencias)]);

    private static async Task<RespuestaHttp> CargarAsync(EscenarioDeSesion e, string token, int numero, byte[] zip, string? clave = null, string? separador = null, string nombreDeArchivo = "paquete-de-prueba.zip")
    {
        using var contenido = separador is null ? new MultipartFormDataContent() : new MultipartFormDataContent(separador);
        contenido.Add(new ByteArrayContent(zip), "archivo", nombreDeArchivo);
        contenido.Add(new StringContent(numero.ToString(System.Globalization.CultureInfo.InvariantCulture)), "numero");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, Ruta) { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", clave ?? Guid.NewGuid().ToString("N"));
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }

    /// <summary>Como lo envía un navegador: separador sin comillas en el encabezado y el cuerpo armado a mano.</summary>
    private static async Task<RespuestaHttp> CargarComoNavegadorAsync(EscenarioDeSesion e, string token, int numero, byte[] zip, string clave, string separador)
    {
        var cabeza = Encoding.ASCII.GetBytes($"--{separador}\r\nContent-Disposition: form-data; name=\"archivo\"; filename=\"paquete-de-prueba.zip\"\r\nContent-Type: application/zip\r\n\r\n");
        var medio = Encoding.ASCII.GetBytes($"\r\n--{separador}\r\nContent-Disposition: form-data; name=\"numero\"\r\n\r\n{numero}\r\n--{separador}--\r\n");
        using var contenido = new ByteArrayContent([.. cabeza, .. zip, .. medio]);
        _ = contenido.Headers.TryAddWithoutValidation("Content-Type", $"multipart/form-data; boundary={separador}");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, Ruta) { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", clave);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }

    private static Task<RespuestaHttp> AccionAsync(EscenarioDeSesion e, string token, string id, string accion, object cuerpo) =>
        e.ConClaveAsync(HttpMethod.Post, $"{Ruta}/{id}/{accion}", token, cuerpo, Guid.NewGuid().ToString("N"));

    private static string Id(RespuestaHttp r) => r.Cuerpo.GetProperty("id").GetString()!;

    private static string EfectivasSql() =>
        "SELECT COALESCE(GROUP_CONCAT(CONCAT(p.numero_normalizado, '/', a.posicion) ORDER BY p.numero_normalizado, a.posicion SEPARATOR ';'), '') FROM aut_aplicacion a JOIN aut_parte_referencia p ON p.id = a.parte_referencia_id "
        + $"LEFT JOIN aut_version_catalogo v ON v.empresa_id = a.empresa_id AND v.estado = 'activa' WHERE a.empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND a.estado = 'vigente' "
        + "AND (a.version_desde IS NULL OR (v.numero IS NOT NULL AND a.version_desde <= v.numero AND (a.version_hasta IS NULL OR a.version_hasta > v.numero)))";

    private static Task<string> EfectivasAsync(EscenarioDeSesion e) => e.ConsultarEscalarAsync<string>(EfectivasSql());

    private static async Task<string> IdDeAplicacionAsync(EscenarioDeSesion e, string normalizado, string posicion = "delantera") =>
        await e.ConsultarEscalarAsync<string>(
            $"SELECT BIN_TO_UUID(a.id) FROM aut_aplicacion a JOIN aut_parte_referencia p ON p.id = a.parte_referencia_id WHERE p.numero_normalizado = '{normalizado}' AND a.posicion = '{posicion}'");

    [Fact(Timeout = 240_000)]
    public async Task AC_AUT_04_cargar_no_cambia_lo_que_se_ve_activar_si_y_una_version_nueva_conserva_lo_revisado_y_lo_manual()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();

        var v1 = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001") + Fila("PRB-0002")));
        v1.Es(HttpStatusCode.Created);
        Assert.Equal("validada", v1.Propiedad("estado"));
        Assert.Equal(2, v1.Cuerpo.GetProperty("resumen").GetProperty("aplicaciones").GetProperty("creados").GetInt32());
        Assert.Equal(string.Empty, await EfectivasAsync(e));
        (await AccionAsync(e, admin, Id(v1), "activar", new { version = v1.Cuerpo.GetProperty("version").GetInt32() })).Es(HttpStatusCode.OK);
        Assert.Equal("PRB0001/delantera;PRB0002/delantera", await EfectivasAsync(e));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.version.activada'"));

        // Una captura manual (sin versión) y una revisión de la aplicación que seguirá igual.
        var configuracion = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM aut_configuracion LIMIT 1");
        var parte = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM aut_parte_referencia WHERE numero_normalizado = 'PRB0003'");
        (await e.PublicarAsync("/api/v1/aut/aplicaciones", admin, new { parteReferenciaId = parte, configuracionId = configuracion, posicion = "trasera", lado = "ambos", fuente = "Captura manual de prueba" })).Es(HttpStatusCode.Created);
        var uno = await IdDeAplicacionAsync(e, "PRB0001");
        (await e.PublicarAsync($"/api/v1/aut/aplicaciones/{uno}/revisar", admin, new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal("PRB0001/delantera;PRB0002/delantera;PRB0003/trasera", await EfectivasAsync(e));

        // v2: PRB-0001 igual, PRB-0002 ya no viene, PRB-0003 delantera nueva. Hasta activarla se ve lo mismo.
        var v2 = await CargarAsync(e, admin, 2, Paquete(Fila("PRB-0001") + Fila("PRB-0003")));
        v2.Es(HttpStatusCode.Created);
        Assert.Equal(1, v2.Cuerpo.GetProperty("resumen").GetProperty("aplicaciones").GetProperty("retirados").GetInt32());
        Assert.Equal("PRB0001/delantera;PRB0002/delantera;PRB0003/trasera", await EfectivasAsync(e));
        (await AccionAsync(e, admin, Id(v2), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal("PRB0001/delantera;PRB0003/delantera;PRB0003/trasera", await EfectivasAsync(e));
        Assert.Equal("reemplazada", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM aut_version_catalogo WHERE id = UUID_TO_BIN('{Id(v1)}')"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>($"SELECT revisada FROM aut_aplicacion WHERE id = UUID_TO_BIN('{uno}')"));
        Assert.Equal(1, await e.ContarAsync("aut_aplicacion", "posicion = 'trasera' AND version_desde IS NULL AND revisada = 0"));

        // v3: PRB-0001 cambia de contenido estando revisada: el cambio se ve al activar y pierde la revisión; antes, nada cambia.
        var v3 = await CargarAsync(e, admin, 3, Paquete(Fila("PRB-0001", nota: "Nota cambiada de prueba") + Fila("PRB-0003")));
        v3.Es(HttpStatusCode.Created);
        Assert.Equal(1, await e.ContarAsync("aut_aplicacion", "revisada = 1 AND nota = 'Nota de prueba'"));
        (await AccionAsync(e, admin, Id(v3), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal(1, await e.ContarAsync("aut_aplicacion", "revisada = 0 AND nota = 'Nota cambiada de prueba' AND revisada_por IS NULL"));
        Assert.Equal(0, await e.ContarAsync("aut_aplicacion", "revisada = 1"));
        Assert.Equal(3, await e.ContarAsync("aut_version_catalogo", "estado IN ('activa', 'reemplazada')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_IDEMPOTENCIA_el_reintento_de_la_carga_con_otro_separador_devuelve_lo_guardado_y_un_cuerpo_distinto_da_422()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var paquete = Paquete(Fila("PRB-0001"));
        var primera = await CargarAsync(e, admin, 1, paquete, "clave-mp-1", "separador-uno-A1");
        primera.Es(HttpStatusCode.Created);

        // Mismo archivo y campos, otro separador (y de otra longitud): la respuesta guardada, un solo efecto.
        var reintento = await CargarAsync(e, admin, 1, paquete, "clave-mp-1", "otro-separador-B22");
        reintento.Es(HttpStatusCode.Created);
        Assert.Equal(primera.Texto, reintento.Texto);
        Assert.Equal("true", reintento.Original.Headers.GetValues("Idempotency-Replayed").Single());
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo"));

        var otroByte = (byte[])paquete.Clone();
        otroByte[^30] ^= 0x01;
        (await CargarAsync(e, admin, 1, otroByte, "clave-mp-1", "tercer-separador-C")).Es(HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");
        (await CargarAsync(e, admin, 2, paquete, "clave-mp-1", "tercer-separador-C")).Es(HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");
        (await CargarAsync(e, admin, 1, paquete, "clave-mp-1", "tercer-separador-C", "otro-nombre.zip")).Es(HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto");
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_IDEMPOTENCIA_un_envio_de_navegador_con_separador_sin_comillas_se_reintenta_con_otro_separador()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var paquete = Paquete(Fila("PRB-0001"));
        var primera = await CargarComoNavegadorAsync(e, admin, 1, paquete, "clave-nav-1", "----WebKitFormBoundaryAbCdEfGhIjKlMnOp");
        primera.Es(HttpStatusCode.Created);

        var reintento = await CargarComoNavegadorAsync(e, admin, 1, paquete, "clave-nav-1", "----WebKitFormBoundaryZyXwVuTsRqPoNmLk");
        reintento.Es(HttpStatusCode.Created);
        Assert.Equal(primera.Texto, reintento.Texto);
        Assert.Equal("true", reintento.Original.Headers.GetValues("Idempotency-Replayed").Single());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_005_el_mismo_paquete_no_duplica_otro_contenido_o_un_numero_viejo_o_una_segunda_pendiente_se_rechazan()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var paquete = Paquete(Fila("PRB-0001"));
        var primera = await CargarAsync(e, admin, 1, paquete);
        primera.Es(HttpStatusCode.Created);
        var filas = await e.ContarAsync("aut_aplicacion");

        var otra = await CargarAsync(e, admin, 1, paquete);
        otra.Es(HttpStatusCode.OK);
        Assert.Equal(Id(primera), Id(otra));
        Assert.Equal(filas, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo"));
        (await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0002")))).Es(HttpStatusCode.UnprocessableEntity, "aut.version.numero_con_otro_contenido");
        (await CargarAsync(e, admin, 2, Paquete(Fila("PRB-0002")))).Es(HttpStatusCode.Conflict, "aut.version.pendiente");
        (await AccionAsync(e, admin, Id(primera), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        (await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0002")))).Es(HttpStatusCode.UnprocessableEntity, "aut.version.numero_con_otro_contenido");
        (await CargarAsync(e, admin, 2, paquete)).Es(HttpStatusCode.Created);
        (await CargarAsync(e, admin, 1, paquete)).Es(HttpStatusCode.OK);
        (await AccionAsync(e, admin, Id(primera), "activar", new { version = 2 })).Es(HttpStatusCode.Conflict, "aut.version.transicion_invalida");
        (await e.EnviarAsync(HttpMethod.Delete, $"{Ruta}/{Id(primera)}", admin)).Es(HttpStatusCode.MethodNotAllowed);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_005_un_paquete_con_errores_los_lista_por_fila_no_deja_nada_y_no_se_activa()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var malo = Paquete(
            Fila("PRB-0001") + Fila("PRB-0001") + Fila("NO-EXISTE-9") + Fila("PRB-0002", "diagonal") + "PRB-0002,MARCA-PRUEBA,MODELO-PRUEBA,2020,,MX,trasera,ambos,Fuente de prueba,\n",
            "PRB-0001,PRB-0001,equivalente,Fuente de prueba,\nPRB-0001,PRB-0002,sustitucion,Fuente de prueba,\nPRB-0002,PRB-0001,sustitucion,Fuente de prueba,\n");

        var r = await CargarAsync(e, admin, 1, malo);

        r.Es(HttpStatusCode.Created);
        Assert.Equal("conErrores", r.Propiedad("estado"));
        var codigos = r.Cuerpo.GetProperty("errores").EnumerateArray().Select(x => x.GetProperty("codigo").GetString()).ToHashSet();
        Assert.Superset(new HashSet<string?> { "aut.paquete.fila_repetida", "aut.paquete.referencia_no_valida", "aut.paquete.valor_no_valido", "aut.configuracion.motor_requerido", "aut.referencia.ciclo_de_sustitucion" }, codigos);
        Assert.Equal(0, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(0, await e.ContarAsync("aut_marca_vehiculo"));
        Assert.Equal(0, await e.ContarAsync("aut_referencia_cruzada"));
        (await AccionAsync(e, admin, Id(r), "activar", new { version = 1 })).Es(HttpStatusCode.UnprocessableEntity, "aut.version.con_errores");
        var detalle = await e.ObtenerAsync($"{Ruta}/{Id(r)}?pagina=1&tamano=2", admin);
        detalle.Es(HttpStatusCode.OK);
        Assert.Equal(2, detalle.Cuerpo.GetProperty("errores").GetArrayLength());
        Assert.True(detalle.Cuerpo.GetProperty("totalErrores").GetInt32() > 2);
        (await AccionAsync(e, admin, Id(r), "descartar", new { motivo = "", version = 1 })).Es(HttpStatusCode.UnprocessableEntity, "aut.version.motivo_requerido");
        (await AccionAsync(e, admin, Id(r), "descartar", new { motivo = "Archivo de prueba corregido", version = 1 })).Es(HttpStatusCode.OK);
        (await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001")))).Es(HttpStatusCode.Created);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_005_un_archivo_hostil_se_rechaza_sin_dejar_nada()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        byte[] Marcas(string texto = "clave,nombre\nMARCA-PRUEBA,Marca de prueba\n") => Encoding.UTF8.GetBytes(texto);
        var enorme = new byte[31_000_000];
        Array.Fill(enorme, (byte)'a');
        var casos = new (string Nombre, byte[] Archivo, string Codigo)[]
        {
            ("no es un zip", Encoding.UTF8.GetBytes("esto no es un zip"), "aut.version.archivo_no_valido"),
            ("ruta en el nombre", Zip(("../marcas.csv", Marcas())), "aut.version.archivo_no_valido"),
            ("carpeta", Zip(("datos/marcas.csv", Marcas())), "aut.version.archivo_no_valido"),
            ("sección desconocida", Zip(("marcas.csv", Marcas()), ("intrusa.csv", Marcas())), "aut.version.archivo_no_valido"),
            ("sección repetida", Zip(("marcas.csv", Marcas()), ("marcas.csv", Marcas())), "aut.version.archivo_no_valido"),
            ("sin extensión", Zip(("marcas", Marcas())), "aut.version.archivo_no_valido"),
            ("bytes que no son UTF-8", Zip(("marcas.csv", [.. "clave,nombre\nM,"u8, 0xFF, 0xFE, (byte)'\n'])), "aut.version.archivo_no_valido"),
            ("comillas sin cerrar", Zip(("marcas.csv", Marcas("clave,nombre\nM,\"sin cierre\n"))), "aut.version.archivo_no_valido"),
            ("celda enorme", Zip(("marcas.csv", Marcas("clave,nombre\nM," + new string('x', 5000) + "\n"))), "aut.version.archivo_demasiado_grande"),
            ("descomprimido excesivo", Zip(("marcas.csv", enorme)), "aut.version.archivo_demasiado_grande"),
        };
        foreach (var (nombre, archivo, codigo) in casos)
        {
            var r = await CargarAsync(e, admin, 1, archivo);
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Codigo == codigo, $"{nombre}: {r.Estado} {r.Texto}");
        }

        Assert.Equal(0, await e.ContarAsync("aut_version_catalogo"));
        Assert.Equal(0, await e.ContarAsync("aut_marca_vehiculo"));
        var sinNumero = await e.PublicarAsync(Ruta, admin, new { numero = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, sinNumero.Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_005_descartar_deshace_sus_marcas_sin_borrar_y_una_carga_posterior_no_resucita_lo_descartado()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var v1 = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001") + Fila("PRB-0002")));
        (await AccionAsync(e, admin, Id(v1), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        var antes = await e.ContarAsync("aut_aplicacion");

        var v2 = await CargarAsync(e, admin, 2, Paquete(Fila("PRB-0001") + Fila("PRB-0003")));
        v2.Es(HttpStatusCode.Created);
        Assert.Equal(1, await e.ContarAsync("aut_aplicacion", "version_hasta = 2"));
        (await AccionAsync(e, admin, Id(v2), "descartar", new { motivo = "Paquete de prueba equivocado", version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal("PRB0001/delantera;PRB0002/delantera", await EfectivasAsync(e));
        Assert.Equal(0, await e.ContarAsync("aut_aplicacion", "version_hasta IS NOT NULL"));
        Assert.Equal(antes + 1, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(1, await e.ContarAsync("aut_aplicacion", "estado = 'retirada'"));
        (await AccionAsync(e, admin, Id(v2), "activar", new { version = 2 })).Es(HttpStatusCode.Conflict, "aut.version.transicion_invalida");
        (await AccionAsync(e, admin, Id(v1), "descartar", new { motivo = "No debe poder", version = 2 })).Es(HttpStatusCode.Conflict, "aut.version.transicion_invalida");

        // El mismo número otra vez, sin la parte 3: lo descartado no vuelve.
        var otra = await CargarAsync(e, admin, 2, Paquete(Fila("PRB-0001") + Fila("PRB-0002")));
        otra.Es(HttpStatusCode.Created);
        (await AccionAsync(e, admin, Id(otra), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal("PRB0001/delantera;PRB0002/delantera", await EfectivasAsync(e));

        // Y una versión que sí trae lo descartado lo reabre.
        var v3 = await CargarAsync(e, admin, 3, Paquete(Fila("PRB-0003")));
        (await AccionAsync(e, admin, Id(v3), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal("PRB0003/delantera", await EfectivasAsync(e));
        Assert.Equal(antes + 1, await e.ContarAsync("aut_aplicacion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AUT_04_quien_busca_durante_la_activacion_ve_la_version_anterior_completa_o_la_nueva_completa_nunca_una_mezcla()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var v1 = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001") + Fila("PRB-0002")));
        (await AccionAsync(e, admin, Id(v1), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        var v2 = await CargarAsync(e, admin, 2, Paquete(Fila("PRB-0003", "delantera") + Fila("PRB-0003", "trasera")));
        v2.Es(HttpStatusCode.Created);
        string[] permitidas = ["PRB0001/delantera;PRB0002/delantera", "PRB0003/delantera;PRB0003/trasera"];

        var vistas = new List<string>();
        using var parar = new CancellationTokenSource();
        var primeraLectura = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lector = Task.Run(
            async () =>
            {
                while (!parar.IsCancellationRequested)
                {
                    vistas.Add(await EfectivasAsync(e));
                    primeraLectura.TrySetResult();
                }
            });

        // Sin esperas fijas (F-4): se activa cuando el lector ya leyó una vez (si falla antes, su error sale aquí) y la lectura
        // que prueba la versión nueva empieza después de responder la activación, tarde lo que tarde la que estaba en vuelo.
        await await Task.WhenAny(primeraLectura.Task, lector);
        (await AccionAsync(e, admin, Id(v2), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        await parar.CancelAsync();
        await lector;
        vistas.Add(await EfectivasAsync(e));

        Assert.Equal(permitidas[0], vistas[0]);
        Assert.All(vistas, v => Assert.Contains(v, permitidas));
        Assert.Equal(permitidas[1], vistas[^1]);
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo", "estado = 'activa'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_005_dos_activaciones_o_dos_cargas_a_la_vez_dejan_una_sola_ganadora()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var cargas = await Task.WhenAll(
            CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001"))), CargarAsync(e, admin, 2, Paquete(Fila("PRB-0002"))), CargarAsync(e, admin, 3, Paquete(Fila("PRB-0003"))));
        Assert.Single(cargas, r => r.Estado == HttpStatusCode.Created);
        Assert.All(cargas.Where(r => r.Estado != HttpStatusCode.Created), r => r.Es(HttpStatusCode.Conflict, "aut.version.pendiente"));
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo"));
        var id = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM aut_version_catalogo");

        var activaciones = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => AccionAsync(e, admin, id, "activar", new { version = 1 })));

        Assert.Single(activaciones, r => r.Estado == HttpStatusCode.OK);
        Assert.All(activaciones.Where(r => r.Estado != HttpStatusCode.OK), r => Assert.True(r.Estado == HttpStatusCode.Conflict, r.Texto));
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo", "estado = 'activa'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.version.activada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_005_una_falla_a_media_carga_no_deja_nada()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        await e.EjecutarAsync("CREATE TRIGGER aut_falla_de_prueba BEFORE INSERT ON aut_referencia_cruzada FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla de prueba'");

        var r = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001")));

        Assert.True((int)r.Estado >= 500, r.Texto);
        foreach (var tabla in new[] { "aut_version_catalogo", "aut_version_marca", "aut_marca_vehiculo", "aut_parte_referencia", "aut_aplicacion" })
        {
            Assert.Equal(0, await e.ContarAsync(tabla));
        }

        await e.EjecutarAsync("DROP TRIGGER aut_falla_de_prueba");
        (await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001")))).Es(HttpStatusCode.Created);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_las_versiones_son_de_su_empresa_lo_de_la_plataforma_se_lee_pero_no_se_activa_y_sin_permiso_es_403()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var lector = await e.AdminAutAsync("lector", EscenarioAutomotriz.ConsultarNavegacion);
        var ajena = await e.VersionAsync(1, "validada", EscenarioDeSesion.OtraEmpresaId);
        var deLaPlataforma = await e.VersionAsync(7, "activa", null);

        (await e.ObtenerAsync($"{Ruta}/{ajena}", admin)).Es(HttpStatusCode.NotFound);
        (await AccionAsync(e, admin, ajena.ToString(), "activar", new { version = 1 })).Es(HttpStatusCode.NotFound);
        (await AccionAsync(e, admin, ajena.ToString(), "descartar", new { motivo = "x", version = 1 })).Es(HttpStatusCode.NotFound);
        (await e.ObtenerAsync($"{Ruta}/{deLaPlataforma}", admin)).Es(HttpStatusCode.OK);
        Assert.Equal("plataforma", (await e.ObtenerAsync($"{Ruta}/{deLaPlataforma}", admin)).Propiedad("origen"));
        (await AccionAsync(e, admin, deLaPlataforma.ToString(), "activar", new { version = 1 })).Es(HttpStatusCode.NotFound);
        var lista = await e.ObtenerAsync(Ruta, admin);
        Assert.Equal(1, lista.Cuerpo.GetProperty("datos").GetArrayLength());

        // La carga de la empresa no depende del número de la plataforma ni de la ajena, y no toca lo suyo.
        (await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001")))).Es(HttpStatusCode.Created);
        Assert.Equal(0, await e.ContarAsync("aut_aplicacion", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')"));
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Ruta, lector)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await CargarAsync(e, lector, 2, Paquete(Fila("PRB-0001")))).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_AUT_04_una_fila_revisada_que_se_reabre_conserva_la_revision_solo_si_su_contenido_es_el_mismo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var v1 = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001") + Fila("PRB-0002")));
        (await AccionAsync(e, admin, Id(v1), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        foreach (var n in new[] { "PRB0001", "PRB0002" })
        {
            (await e.PublicarAsync($"/api/v1/aut/aplicaciones/{await IdDeAplicacionAsync(e, n)}/revisar", admin, new { version = 1 })).Es(HttpStatusCode.OK);
        }

        // v2 ya no trae ninguna de las dos: se cierran. v3 las trae de nuevo, una igual y otra con otra nota.
        var v2 = await CargarAsync(e, admin, 2, Paquete(Fila("PRB-0003")));
        (await AccionAsync(e, admin, Id(v2), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal(2, await e.ContarAsync("aut_aplicacion", "version_hasta = 2 AND revisada = 1"));
        (await CargarAsync(e, admin, 3, Paquete(Fila("PRB-0001") + Fila("PRB-0002", nota: "Nota distinta de prueba") + Fila("PRB-0003")))).Es(HttpStatusCode.Created);

        Assert.Equal(1, await e.ConsultarEscalarAsync<long>($"SELECT revisada FROM aut_aplicacion WHERE id = UUID_TO_BIN('{await IdDeAplicacionAsync(e, "PRB0001")}')"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>($"SELECT revisada FROM aut_aplicacion WHERE id = UUID_TO_BIN('{await IdDeAplicacionAsync(e, "PRB0002")}')"));
        Assert.Equal(1, await e.ContarAsync("aut_aplicacion", "nota = 'Nota distinta de prueba' AND revisada = 0 AND revisada_por IS NULL AND revisada_en IS NULL"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_007_revisar_espera_al_cerrojo_de_versiones_y_se_aplica_cuando_la_carga_lo_suelta()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var v1 = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001")));
        (await AccionAsync(e, admin, Id(v1), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        var id = await IdDeAplicacionAsync(e, "PRB0001");

        // Quien carga, activa o descarta tiene el cerrojo de la empresa: aquí, una conexión que lo sostiene.
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        _ = await new MySqlCommand($"SELECT COUNT(*) FROM aut_cerrojo WHERE empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND nombre = 'version' FOR UPDATE", conexion, transaccion).ExecuteScalarAsync();
        var revision = e.PublicarAsync($"/api/v1/aut/aplicaciones/{id}/revisar", admin, new { version = 1 });

        await Task.Delay(2500);
        Assert.False(revision.IsCompleted, "revisar no esperó al cerrojo de versiones");
        Assert.Equal(0, await e.ContarAsync("aut_aplicacion", "revisada = 1"));

        await transaccion.CommitAsync();
        (await revision.WaitAsync(TimeSpan.FromSeconds(60))).Es(HttpStatusCode.OK);
        Assert.Equal(1, await e.ContarAsync("aut_aplicacion", "revisada = 1"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_004_un_ciclo_de_sustitucion_con_lo_ya_guardado_se_rechaza_al_cargar_y_al_activar()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        object Cruce(string origen, string destino) => new { numeroOrigen = origen, numeroDestino = destino, tipo = "sustitucion", fuente = "Fuente de prueba" };

        // Lo guardado a mano: PRB-0002 sustituida por PRB-0001. Un paquete que diga lo contrario cierra el ciclo, aunque dentro del archivo no haya ninguno.
        (await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0002", "PRB-0001"))).Es(HttpStatusCode.Created);
        var malo = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001"), "PRB-0001,PRB-0002,sustitucion,Fuente de prueba,\n"));
        Assert.Equal("conErrores", malo.Propiedad("estado"));
        Assert.Contains(malo.Cuerpo.GetProperty("errores").EnumerateArray(), x => x.GetProperty("codigo").GetString() == "aut.referencia.ciclo_de_sustitucion");
        (await AccionAsync(e, admin, Id(malo), "activar", new { version = 1 })).Es(HttpStatusCode.UnprocessableEntity, "aut.version.con_errores");
        Assert.Equal(1, await e.ContarAsync("aut_referencia_cruzada"));
        (await AccionAsync(e, admin, Id(malo), "descartar", new { version = 1, motivo = "Paquete de prueba con ciclo" })).Es(HttpStatusCode.OK);
        await e.EjecutarAsync("DELETE FROM aut_referencia_cruzada");

        // Un paquete limpio queda validado; después alguien agrega a mano la sustitución contraria (la validada aún no es efectiva). Activar lo detecta.
        var limpio = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001"), "PRB-0001,PRB-0002,sustitucion,Fuente de prueba,\n"));
        Assert.Equal("validada", limpio.Propiedad("estado"));
        (await e.PublicarAsync("/api/v1/aut/referencias-cruzadas", admin, Cruce("PRB-0002", "PRB-0001"))).Es(HttpStatusCode.Created);
        (await AccionAsync(e, admin, Id(limpio), "activar", new { version = 1 })).Es(HttpStatusCode.UnprocessableEntity, "aut.referencia.ciclo_de_sustitucion");
        Assert.Equal("validada", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM aut_version_catalogo WHERE id = UUID_TO_BIN('{Id(limpio)}')"));
        Assert.Equal(0, await e.ContarAsync("aut_version_catalogo", "estado = 'activa'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_005_sinonimos_vinculos_y_numeros_alternos_del_paquete_se_validan_se_crean_sin_duplicar_y_no_se_retiran()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        _ = await e.ConceptoOkAsync(admin, unidad, "CON-1");
        _ = await e.ConceptoOkAsync(admin, unidad, "SRV-1", tipo: "servicio");

        var malo = await CargarAsync(e, admin, 1, Paquete(
            Fila("PRB-0001"), extras:
            [
                Csv("sinonimos.csv", "termino,tipoParte,numeroParte\nTermino de prueba,TIPO-PRUEBA,\nOtro de prueba,,PRB-0001\nDos destinos,TIPO-PRUEBA,PRB-0001\n"),
                Csv("vinculos.csv", "codigoConcepto,numeroParte,tipoOpcion\nCON-1,PRB-0001,original\nSRV-1,PRB-0001,original\nNO-HAY,PRB-0001,original\nCON-1,PRB-9999,original\nCON-1,PRB-0002,rara\n"),
                Csv("numerosAlternos.csv", "codigoConcepto,numero\nCON-1,ALT-0001\nNO-HAY,ALT-2\n"),
            ]));
        Assert.Equal("conErrores", malo.Propiedad("estado"));
        var errores = malo.Cuerpo.GetProperty("errores").EnumerateArray().Select(x => (x.GetProperty("seccion").GetString(), x.GetProperty("codigo").GetString())).ToList();
        Assert.Equal(2, errores.Count(x => x is ("vinculos", "aut.paquete.concepto_no_existe")));
        Assert.Contains(("numerosAlternos", "aut.paquete.concepto_no_existe"), errores);
        Assert.Contains(("vinculos", "aut.paquete.referencia_no_valida"), errores);
        Assert.Contains(("vinculos", "aut.paquete.valor_no_valido"), errores);
        Assert.Contains(("sinonimos", "aut.paquete.valor_no_valido"), errores);
        Assert.Equal(0, await e.ContarAsync("aut_sinonimo") + await e.ContarAsync("aut_vinculo_concepto") + await e.ContarAsync("aut_numero_alterno"));
        (await AccionAsync(e, admin, Id(malo), "descartar", new { version = 1, motivo = "Paquete de prueba con errores" })).Es(HttpStatusCode.OK);

        (string, byte[])[] Extras(string tipoDelPrimero, bool conAlterno) =>
        [
            Csv("sinonimos.csv", "termino,tipoParte,numeroParte\nTermino de prueba,TIPO-PRUEBA,\nOtro de prueba,,PRB-0001\n"),
            Csv("vinculos.csv", $"codigoConcepto,numeroParte,tipoOpcion\nCON-1,PRB-0001,{tipoDelPrimero}\nCON-1,PRB-0002,equivalente\n"),
            Csv("numerosAlternos.csv", "codigoConcepto,numero\n" + (conAlterno ? "CON-1,alt 0001\n" : string.Empty)),
        ];

        var v1 = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001"), extras: Extras("original", true)));
        Assert.Equal("validada", v1.Propiedad("estado"));
        Assert.Equal((0, 0, 0), (await e.ContarAsync("aut_sinonimo"), await e.ContarAsync("aut_vinculo_concepto"), await e.ContarAsync("aut_numero_alterno")));
        (await AccionAsync(e, admin, Id(v1), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal((2, 2, 1), (await e.ContarAsync("aut_sinonimo"), await e.ContarAsync("aut_vinculo_concepto"), await e.ContarAsync("aut_numero_alterno")));
        Assert.Equal(1, await e.ContarAsync("aut_numero_alterno", "numero_normalizado = 'ALT0001' AND numero = 'alt 0001'"));

        // Otra versión: el vínculo cambia de opción; los sinónimos y el alterno que ya no vienen no se retiran ni se duplican.
        var v2 = await CargarAsync(e, admin, 2, Paquete(Fila("PRB-0001"), extras: Extras("generica", false)));
        Assert.Equal("validada", v2.Propiedad("estado"));
        (await AccionAsync(e, admin, Id(v2), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal((2, 2, 1), (await e.ContarAsync("aut_sinonimo"), await e.ContarAsync("aut_vinculo_concepto"), await e.ContarAsync("aut_numero_alterno")));
        Assert.Equal(1, await e.ContarAsync("aut_vinculo_concepto", "tipo_opcion = 'generica'"));
        Assert.Equal(1, await e.ContarAsync("aut_numero_alterno", "activo = 1"));
    }
    private static byte[] PaqueteC01(string marca, string modelo, string tipo, string dependeDeMotor, string descripcionUno, string descripcionDos, params (string Nombre, byte[] Contenido)[] extras) =>
        Zip([
            .. extras,
            Csv("marcas.csv", $"clave,nombre\nMARCA-PRUEBA,{marca}\n"),
            Csv("modelos.csv", $"marca,clave,nombre\nMARCA-PRUEBA,MODELO-PRUEBA,{modelo}\n"),
            Csv("configuraciones.csv", "marca,modelo,anio,motor,region\nMARCA-PRUEBA,MODELO-PRUEBA,2020,Motor de prueba A,MX\n"),
            Csv("tiposParte.csv", $"clave,nombre,nivel,padre,dependeDeMotor\nTIPO-PADRE,Tipo padre de prueba,categoria,,true\nTIPO-PRUEBA,{tipo},tipo,{(tipo == "Tipo de prueba" ? string.Empty : "TIPO-PADRE")},{dependeDeMotor}\n"),
            Csv("partes.csv", $"numero,tipoParte,marcaParte,descripcion\nPRB-0001,TIPO-PRUEBA,,{descripcionUno}\nPRB-0002,TIPO-PRUEBA,,{descripcionDos}\n"),
            Csv("aplicaciones.csv", Cabecera + Fila("PRB-0001")),
            Csv("referenciasCruzadas.csv", "numeroOrigen,numeroDestino,tipo,fuente,nota\nPRB-0001,PRB-0002,equivalente,Fuente de prueba,\n")]);

    /// <summary>Lo que se ve de lo no versionado: nombres, tipo (con su padre y si depende del motor), descripciones, vínculos, alternos y sinónimos.</summary>
    private static async Task<string> NoVersionadoAsync(EscenarioDeSesion e) =>
        string.Join(
            " | ",
            await e.ConsultarEscalarAsync<string>("SELECT CONCAT(m.nombre, '/', o.nombre) FROM aut_marca_vehiculo m JOIN aut_modelo_vehiculo o ON o.marca_id = m.id"),
            await e.ConsultarEscalarAsync<string>("SELECT CONCAT(t.nombre, '/', t.depende_de_motor, '/', IFNULL(p.clave, '-')) FROM aut_tipo_parte t LEFT JOIN aut_tipo_parte p ON p.id = t.padre_id WHERE t.clave = 'TIPO-PRUEBA'"),
            await e.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(CONCAT(numero_normalizado, '=', IFNULL(descripcion, '-')) ORDER BY numero_normalizado SEPARATOR ',') FROM aut_parte_referencia"),
            await e.ConsultarEscalarAsync<string>("SELECT IFNULL(GROUP_CONCAT(CONCAT(tipo_opcion, ':', activo) ORDER BY tipo_opcion SEPARATOR ','), '') FROM aut_vinculo_concepto"),
            await e.ConsultarEscalarAsync<string>("SELECT IFNULL(GROUP_CONCAT(CONCAT(numero_normalizado, ':', activo) ORDER BY numero_normalizado SEPARATOR ','), '') FROM aut_numero_alterno"),
            await e.ConsultarEscalarAsync<string>("SELECT IFNULL(GROUP_CONCAT(termino_normalizado ORDER BY termino_normalizado SEPARATOR ','), '') FROM aut_sinonimo"));

    [Fact(Timeout = 240_000)]
    public async Task DEC_213_C_01_lo_no_versionado_se_aplica_solo_al_activar_descartar_no_deja_rastro_y_un_campo_vacio_no_borra()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        _ = await e.ConceptoOkAsync(admin, unidad, "CON-1");
        _ = await e.ConceptoOkAsync(admin, unidad, "CON-2");
        (string, byte[])[] Extras(bool cambios) =>
        [
            Csv("sinonimos.csv", "termino,tipoParte,numeroParte\nTermino de prueba,TIPO-PRUEBA,\n" + (cambios ? "Otro de prueba,,PRB-0002\n" : string.Empty)),
            Csv("vinculos.csv", "codigoConcepto,numeroParte,tipoOpcion\n" + (cambios ? "CON-1,PRB-0001,generica\nCON-2,PRB-0001,equivalente\n" : "CON-1,PRB-0001,original\n")),
            Csv("numerosAlternos.csv", "codigoConcepto,numero\nCON-1,ALT-0001\n" + (cambios ? "CON-2,ALT-0002\n" : string.Empty)),
        ];

        var v1 = await CargarAsync(e, admin, 1, PaqueteC01("Marca de prueba", "Modelo de prueba", "Tipo de prueba", "true", "Parte uno", "Parte dos", Extras(false)));
        Assert.Equal("validada", v1.Propiedad("estado"));
        (await AccionAsync(e, admin, Id(v1), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        await e.EjecutarAsync("UPDATE aut_numero_alterno SET activo = 0");
        const string Antes = "Marca de prueba/Modelo de prueba | Tipo de prueba/1/- | PRB0001=Parte uno,PRB0002=Parte dos | original:1 | ALT0001:0 | TERMINODEPRUEBA";
        Assert.Equal(Antes, await NoVersionadoAsync(e));

        // Cargar no cambia nada visible; descartar tampoco deja rastro. La descripción vacía de PRB-0001 no se toma como un cambio.
        var cambios = PaqueteC01("Marca renombrada", "Modelo renombrado", "Tipo renombrado", "false", string.Empty, "Parte dos corregida", Extras(true));
        var v2 = await CargarAsync(e, admin, 2, cambios);
        Assert.Equal("validada", v2.Propiedad("estado"));
        Assert.Equal(Antes, await NoVersionadoAsync(e));
        (await AccionAsync(e, admin, Id(v2), "descartar", new { version = 1, motivo = "Paquete de prueba descartado" })).Es(HttpStatusCode.OK);
        Assert.Equal(Antes, await NoVersionadoAsync(e));

        // Activar aplica todo junto: renombra, cambia el tipo y su padre, reactiva el alterno, crea el vínculo, el alterno y el sinónimo nuevos y cambia la opción del que ya estaba.
        var v3 = await CargarAsync(e, admin, 2, cambios);
        Assert.Equal(Antes, await NoVersionadoAsync(e));
        (await AccionAsync(e, admin, Id(v3), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        const string Despues = "Marca renombrada/Modelo renombrado | Tipo renombrado/0/TIPO-PADRE | PRB0001=Parte uno,PRB0002=Parte dos corregida | equivalente:1,generica:1 | ALT0001:1,ALT0002:1 | OTRODEPRUEBA,TERMINODEPRUEBA";
        Assert.Equal(Despues, await NoVersionadoAsync(e));

        // Un «dependeDeMotor» vacío tampoco cambia lo guardado (sigue en falso), ni una descripción vacía.
        var v4 = await CargarAsync(e, admin, 3, PaqueteC01("Marca renombrada", "Modelo renombrado", "Tipo renombrado", string.Empty, string.Empty, string.Empty, Extras(true)));
        Assert.Equal("validada", v4.Propiedad("estado"));
        (await AccionAsync(e, admin, Id(v4), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal(Despues, await NoVersionadoAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_213_C_01_un_tipo_propio_puede_pasar_a_un_padre_nuevo_que_viene_despues_en_el_archivo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var v1 = await CargarAsync(e, admin, 1, PaqueteC01("Marca de prueba", "Modelo de prueba", "Tipo de prueba", "true", "Parte uno", "Parte dos"));
        (await AccionAsync(e, admin, Id(v1), "activar", new { version = 1 })).Es(HttpStatusCode.OK);

        // TIPO-PRUEBA ya existe y va antes que TIPO-NUEVO, su padre, que se crea en esta misma carga.
        var v2 = await CargarAsync(e, admin, 2, Zip([
            Csv("marcas.csv", "clave,nombre\nMARCA-PRUEBA,Marca de prueba\nmarca-prueba,Otra marca de prueba\n"),
            Csv("modelos.csv", "marca,clave,nombre\nMARCA-PRUEBA,MODELO-PRUEBA,Modelo de prueba\n"),
            Csv("configuraciones.csv", "marca,modelo,anio,motor,region\nMARCA-PRUEBA,MODELO-PRUEBA,2020,Motor de prueba A,MX\n"),
            Csv("tiposParte.csv", "clave,nombre,nivel,padre,dependeDeMotor\ntipo-prueba,Otro tipo de prueba,tipo,,true\nTIPO-PRUEBA,Tipo de prueba,tipo,TIPO-NUEVO,true\nTIPO-NUEVO,Tipo nuevo de prueba,categoria,,true\n"),
            Csv("partes.csv", "numero,tipoParte,marcaParte,descripcion\nPRB-0001,TIPO-PRUEBA,,Parte uno\nPRB-0002,TIPO-PRUEBA,,Parte dos\n"),
            Csv("aplicaciones.csv", Cabecera + Fila("PRB-0001")),
            Csv("referenciasCruzadas.csv", "numeroOrigen,numeroDestino,tipo,fuente,nota\nPRB-0001,PRB-0002,equivalente,Fuente de prueba,\n")]));
        Assert.Equal("validada", v2.Propiedad("estado"));
        const string Padre = "SELECT IFNULL(p.clave, '-') FROM aut_tipo_parte t LEFT JOIN aut_tipo_parte p ON p.id = t.padre_id WHERE t.clave = 'TIPO-PRUEBA'";
        Assert.Equal("-", await e.ConsultarEscalarAsync<string>(Padre));
        (await AccionAsync(e, admin, Id(v2), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        Assert.Equal("TIPO-NUEVO", await e.ConsultarEscalarAsync<string>(Padre));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_005_el_mismo_concepto_con_otras_mayusculas_o_con_otro_de_sus_codigos_es_una_fila_repetida()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var unidad = await e.UnidadAsync(admin);
        (await e.ConceptoAsync(admin, unidad, "CON-1", extra: new { codigos = new[] { new { codigo = "SEC-PRUEBA", tipo = "secundario" }, new { codigo = "BAR-PRUEBA", tipo = "barras" } } })).Es(HttpStatusCode.Created);

        var r = await CargarAsync(e, admin, 1, Paquete(
            Fila("PRB-0001"), extras:
            [
                Csv("vinculos.csv", "codigoConcepto,numeroParte,tipoOpcion\nCON-1,PRB-0001,original\ncon-1,PRB-0001,original\nSEC-PRUEBA,PRB-0001,generica\nBAR-PRUEBA,PRB-0001,equivalente\n"),
                Csv("numerosAlternos.csv", "codigoConcepto,numero\nCON-1,ALT-0001\ncon-1,alt 0001\nSEC-PRUEBA,ALT0001\nBAR-PRUEBA,Alt-0001\n"),
            ]));

        Assert.Equal("conErrores", r.Propiedad("estado"));
        var errores = r.Cuerpo.GetProperty("errores").EnumerateArray().Select(x => (x.GetProperty("seccion").GetString(), x.GetProperty("codigo").GetString())).ToList();
        Assert.Equal(3, errores.Count(x => x is ("vinculos", "aut.paquete.fila_repetida")));
        Assert.Equal(3, errores.Count(x => x is ("numerosAlternos", "aut.paquete.fila_repetida")));
        Assert.Equal(6, errores.Count);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_AUT_002_el_paquete_no_deja_aplicaciones_sin_motor_en_partes_cuyo_tipo_guardado_depende_del_motor()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        // Un tipo de la plataforma que depende del motor, con una parte de la plataforma y otra de la empresa.
        var plataforma = await e.TipoParteAsync("TIPO-PLATAFORMA", "tipo", true);
        _ = await e.ParteAsync("PRB-0900", "PRB0900", plataforma);
        var v1 = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001")));
        (await AccionAsync(e, admin, Id(v1), "activar", new { version = 1 })).Es(HttpStatusCode.OK);
        static string SinMotor(string parte) => $"{parte},MARCA-PRUEBA,MODELO-PRUEBA,2020,,MX,trasera,ambos,Fuente de prueba,\n";
        static byte[] SinMotorCon(string tipos, string partes, string aplicaciones) =>
            Zip(
                Csv("configuraciones.csv", "marca,modelo,anio,motor,region\nMARCA-PRUEBA,MODELO-PRUEBA,2020,,MX\n"),
                Csv("tiposParte.csv", "clave,nombre,nivel,padre,dependeDeMotor\n" + tipos),
                Csv("partes.csv", "numero,tipoParte,marcaParte,descripcion\n" + partes),
                Csv("aplicaciones.csv", Cabecera + aplicaciones));
        static List<(string?, string?)> Errores(RespuestaHttp r) =>
            [.. r.Cuerpo.GetProperty("errores").EnumerateArray().Select(x => (x.GetProperty("seccion").GetString(), x.GetProperty("codigo").GetString())).OrderBy(x => x.Item1, StringComparer.Ordinal)];
        async Task<List<(string?, string?)>> RechazadoAsync(byte[] zip)
        {
            var r = await CargarAsync(e, admin, 2, zip);
            Assert.Equal("conErrores", r.Propiedad("estado"));
            (await AccionAsync(e, admin, Id(r), "descartar", new { version = 1, motivo = "Paquete de prueba descartado" })).Es(HttpStatusCode.OK);
            return Errores(r);
        }

        // La parte ya existe y el paquete la declara con otro tipo que no depende del motor.
        var cambiaTipo = await RechazadoAsync(SinMotorCon("TIPO-LIBRE,Tipo libre de prueba,tipo,,false\n", "PRB-0001,TIPO-LIBRE,,Parte uno\n", SinMotor("PRB-0001")));
        // El paquete dice que el tipo de la plataforma no depende del motor: se ignora, así que no vale para validar (parte existente y parte nueva).
        var dePlataforma = await RechazadoAsync(SinMotorCon(
            "TIPO-PLATAFORMA,Tipo de la plataforma,tipo,,false\n", "PRB-0900,TIPO-PLATAFORMA,,\nPRB-0901,TIPO-PLATAFORMA,,Parte nueva\n", SinMotor("PRB-0900") + SinMotor("PRB-0901")));
        // El tipo propio pasa a depender del motor en el mismo paquete que trae la aplicación sin motor de una parte ya guardada.
        var libre = await e.TipoParteAsync("TIPO-PROPIO", "tipo", false, empresa: EscenarioDeSesion.EmpresaId);
        _ = await e.ParteAsync("PRB-0902", "PRB0902", libre, EscenarioDeSesion.EmpresaId);
        var pasaADepender = await RechazadoAsync(SinMotorCon("TIPO-PROPIO,Tipo propio de prueba,tipo,,true\n", string.Empty, SinMotor("PRB-0902")));

        Assert.Equal([("aplicaciones", "aut.configuracion.motor_requerido"), ("partes", "aut.paquete.valor_no_valido")], cambiaTipo);
        Assert.Equal([("aplicaciones", "aut.configuracion.motor_requerido"), ("aplicaciones", "aut.configuracion.motor_requerido")], dePlataforma);
        Assert.Equal([("aplicaciones", "aut.configuracion.motor_requerido")], pasaADepender);

        // Un tipo propio que deja de depender del motor se aplica junto con su aplicación sin motor: se admite.
        var dejaDeDepender = await CargarAsync(e, admin, 2, SinMotorCon("TIPO-PRUEBA,Tipo de prueba,tipo,,false\n", "PRB-0001,TIPO-PRUEBA,,Parte uno\n", SinMotor("PRB-0001")));
        Assert.Equal("validada", dejaDeDepender.Propiedad("estado"));
    }
}
