using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Core.Aplicacion.Licencias;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>El contador monotónico de las pruebas: lo mueve la prueba.</summary>
public sealed class MonotonicoDePrueba : IRelojMonotonico
{
    public Guid Arranque { get; set; } = Guid.NewGuid();

    public TimeSpan Transcurrido { get; set; } = TimeSpan.FromMinutes(1);
}

/// <summary>
/// IT-599 (SPEC-SYN-004 §5.3, §5.4, §8, §9.1 a §9.3; CP-SYN-103, CP-SYN-104, CP-SYN-108): instalar por archivo, comprobar, consultar y el reloj persistido.
/// Las llaves se generan al correr (ninguna en el repositorio); literales propios (L4); datos ficticios.
/// </summary>
public sealed class LicenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string Ruta = "/api/v1/core/licencia";
    private static readonly Guid Org = EscenarioDeSesion.OrganizacionId;
    private static readonly DateTimeOffset Emision = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);

    private readonly ECDsa _raiz = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa _reserva = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa _emisora = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly MonotonicoDePrueba _monotonico = new();

    // IT-627: carpeta de archivos propia de cada prueba, para la copia de la licencia en disco.
    private readonly string _archivos = Directory.CreateTempSubdirectory("it627-").FullName;

    public void Dispose()
    {
        _raiz.Dispose();
        _reserva.Dispose();
        _emisora.Dispose();
        try
        {
            Directory.Delete(_archivos, recursive: true);
        }
        catch (IOException)
        {
            // Carpeta temporal: si queda, la limpia el sistema.
        }
        catch (UnauthorizedAccessException)
        {
            // Ídem.
        }
    }

    private string Copia => Path.Combine(_archivos, "licencia", Org.ToString("N") + ".lic");

    private Dictionary<string, string?> Raices() => new()
    {
        ["Plataforma:Licencias:RaicesPublicas:0"] = Convert.ToBase64String(_raiz.ExportSubjectPublicKeyInfo()),
        ["Plataforma:Licencias:RaicesPublicas:1"] = Convert.ToBase64String(_reserva.ExportSubjectPublicKeyInfo()),
        ["Plataforma:Archivos:Ruta"] = _archivos,
    };

    private async Task<(EscenarioDeSesion E, string Admin, string Nadie)> EscenarioAsync(bool conRaices = true)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, conRaices ? Raices() : null, servicios: s =>
        {
            s.AddSingleton<IRelojMonotonico>(_monotonico);
            s.AddScoped<IConteoDePcs, ConteoDePcs>();
        });
        _ = await e.CrearUsuarioConRolAsync("admin", [PermisosDeCore.ParametroEditar, PermisosDeCore.ModuloHabilitar]);
        _ = await e.CrearUsuarioConRolAsync("nadie", []);
        return (e, await e.TokenDeAsync("admin"), await e.TokenDeAsync("nadie"));
    }

    // ---- emisión de prueba (SPEC-SYN-004 §6) ----

    private static string Derechos(int pcs = 3, string desde = "2026-11-30", string hasta = "2026-12-29") =>
        "[{\"tipo\":\"limite\",\"codigo\":\"pcs\",\"valor\":" + pcs + ",\"alcance\":{\"nivel\":\"organizacion\",\"id\":\"" + Org + "\"},\"modalidad\":\"renta\",\"desde\":\""
        + desde + "\",\"hasta\":\"" + hasta + "\",\"graciaDias\":0},"
        + "{\"tipo\":\"limite\",\"codigo\":\"pcs\",\"valor\":2,\"alcance\":{\"nivel\":\"sucursal\",\"id\":\"" + EscenarioDeSesion.SucursalId + "\"},\"modalidad\":\"renta\",\"desde\":\""
        + desde + "\",\"hasta\":\"" + hasta + "\",\"graciaDias\":0},"
        + "{\"tipo\":\"limite\",\"codigo\":\"usuarios\",\"valor\":10,\"alcance\":{\"nivel\":\"organizacion\",\"id\":\"" + Org + "\"},\"modalidad\":\"renta\",\"desde\":\""
        + desde + "\",\"hasta\":\"" + hasta + "\",\"graciaDias\":0},"
        + "{\"tipo\":\"limite\",\"codigo\":\"sucursales\",\"valor\":null,\"alcance\":{\"nivel\":\"organizacion\",\"id\":\"" + Org + "\"},\"modalidad\":\"pagoUnico\",\"desde\":\""
        + desde + "\",\"graciaDias\":0},"
        + "{\"tipo\":\"modulo\",\"codigo\":\"ven\",\"alcance\":{\"nivel\":\"organizacion\",\"id\":\"" + Org + "\"},\"modalidad\":\"renta\",\"desde\":\""
        + desde + "\",\"hasta\":\"" + hasta + "\",\"graciaDias\":0}]";

    private static string Documento(long numero, Guid? organizacion = null, string? derechos = null, string contacto = "Llame a soporte ficticio") =>
        "{\"formato\":1,\"licenciaId\":\"" + Guid.NewGuid() + "\",\"numero\":" + numero + ",\"organizacionId\":\"" + (organizacion ?? Org)
        + "\",\"emitidaEn\":\"2026-11-30T00:00:00Z\",\"horaDeEmision\":\"2026-11-30T00:00:00Z\",\"derechos\":" + (derechos ?? Derechos()) + ",\"contacto\":\"" + contacto + "\"}";

    private static string Firmado(byte[] datos, ECDsa llave) =>
        "{\"documento\":\"" + Base64Url.EncodeToString(datos) + "\",\"firma\":\""
        + Base64Url.EncodeToString(llave.SignData(datos, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) + "\"}";

    private string Archivo(string documento)
    {
        var llave = Firmado(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            formato = 1,
            llaveId = "emision-it599",
            publica = Convert.ToBase64String(_emisora.ExportSubjectPublicKeyInfo()),
            desde = Emision.AddDays(-30).ToString("O"),
            hasta = Emision.AddDays(365).ToString("O"),
        })), _raiz);
        return Firmado(Encoding.UTF8.GetBytes(documento), _emisora)[..^1] + ",\"emision\":" + llave + "}";
    }

    /// <summary>Cambia un carácter del documento firmado (CP-SYN-103).</summary>
    private static string Alterado(string archivo)
    {
        var i = archivo.IndexOf("\"documento\":\"", StringComparison.Ordinal) + 30;
        return archivo[..i] + (archivo[i] == 'A' ? 'B' : 'A') + archivo[(i + 1)..];
    }

    /// <summary>El mismo archivo con otro documento y la firma original: lo que haría quien edita la base.</summary>
    private static string ConOtroDocumento(string archivo, string documento)
    {
        const string Marca = "\"documento\":\"";
        var inicio = archivo.IndexOf(Marca, StringComparison.Ordinal) + Marca.Length;
        var fin = archivo.IndexOf('"', inicio);
        return archivo[..inicio] + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(documento)) + archivo[fin..];
    }

    private static async Task<RespuestaHttp> EnviarArchivoAsync(EscenarioDeSesion e, string ruta, string? token, string archivo)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = new StringContent(archivo, Encoding.UTF8, "application/json") };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        if (token is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        }

        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        JsonElement? json = respuesta.Content.Headers.ContentType?.MediaType is "application/json" or "application/problem+json" && texto.Length > 0 ? JsonElement.Parse(texto) : null;
        return new RespuestaHttp(respuesta.StatusCode, texto, json, respuesta);
    }

    private static JsonElement Cuerpo(RespuestaHttp r) => r.Json ?? throw new InvalidOperationException(r.Texto);

    private static JsonElement Derecho(JsonElement licencia, string codigo, string nivel) =>
        licencia.GetProperty("derechos").EnumerateArray().Single(d => d.GetProperty("codigo").GetString() == codigo && d.GetProperty("alcance").GetProperty("nivel").GetString() == nivel);

    private static string[] Avisos(JsonElement licencia) => [.. licencia.GetProperty("avisos").EnumerateArray().Select(a => a.GetProperty("codigo").GetString()!)];

    [Fact(Timeout = 180_000)]
    public async Task AC_IT599_01_sin_licencia_no_hay_limites_y_las_tres_rutas_exigen_su_permiso()
    {
        var (e, admin, nadie) = await EscenarioAsync();
        using var _ = e;

        var consulta = await e.ObtenerAsync(Ruta, admin);
        var sinPermiso = await e.ObtenerAsync(Ruta, nadie);
        var instalarSinPermiso = await EnviarArchivoAsync(e, Ruta, nadie, Archivo(Documento(7)));
        var comprobarSinPermiso = await EnviarArchivoAsync(e, Ruta + "/comprobar", nadie, Archivo(Documento(7)));

        Assert.Equal(HttpStatusCode.OK, consulta.Estado);
        Assert.Equal("sin_licencia", consulta.Propiedad("estado"));
        Assert.Equal(Org.ToString(), consulta.Propiedad("organizacion"));
        Assert.Empty(Cuerpo(consulta).GetProperty("derechos").EnumerateArray());
        Assert.Empty(Avisos(Cuerpo(consulta)));
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, instalarSinPermiso.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, comprobarSinPermiso.Estado);
        Assert.Equal(0, await e.ContarAsync("core_licencia"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT599_02_instalar_guarda_el_archivo_toma_la_hora_de_emision_como_confiable_deja_bitacora_y_cuenta_el_uso()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var __ = e;
        await e.EjecutarAsync(
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN(x.e), UUID_TO_BIN(x.s), x.n, "
            + "(SELECT codigo FROM syn_tipo_dispositivo ORDER BY codigo LIMIT 1), x.st, UTC_TIMESTAMP(3) FROM ("
            + $"SELECT '{EscenarioDeSesion.EmpresaId}' e, '{EscenarioDeSesion.SucursalId}' s, 'pc-a' n, 'pendiente' st UNION ALL "
            + $"SELECT '{EscenarioDeSesion.EmpresaId}', '{EscenarioDeSesion.SucursalId}', 'pc-b', 'pendiente' UNION ALL "
            + $"SELECT '{EscenarioDeSesion.EmpresaId}', '{EscenarioDeSesion.SucursalId}', 'pc-c', 'revocada' UNION ALL "
            + $"SELECT '{EscenarioDeSesion.OtraEmpresaId}', '{EscenarioDeSesion.SucursalDeOtraEmpresaId}', 'pc-d', 'pendiente') x");

        var instalada = await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7)));

        Assert.True(instalada.Estado == HttpStatusCode.OK, instalada.Texto);
        var licencia = Cuerpo(instalada);
        Assert.Equal("activa", licencia.GetProperty("estado").GetString());
        Assert.Equal(7, licencia.GetProperty("numero").GetInt64());
        Assert.Equal("Llame a soporte ficticio", licencia.GetProperty("contacto").GetString());
        Assert.Equal(3, Derecho(licencia, "pcs", "organizacion").GetProperty("usado").GetInt32());
        Assert.Equal(2, Derecho(licencia, "pcs", "sucursal").GetProperty("usado").GetInt32());
        Assert.Equal(2, Derecho(licencia, "usuarios", "organizacion").GetProperty("usado").GetInt32());
        Assert.Equal(3, Derecho(licencia, "sucursales", "organizacion").GetProperty("usado").GetInt32());
        Assert.Equal(JsonValueKind.Null, Derecho(licencia, "ven", "organizacion").GetProperty("usado").ValueKind);
        Assert.Equal("vigente", Derecho(licencia, "pcs", "organizacion").GetProperty("estado").GetString());
        Assert.Equal("2026-11-30", licencia.GetProperty("reloj").GetProperty("fechaEfectiva").GetString());
        Assert.Equal(1, await e.ContarAsync("core_licencia", "estado = 'activa' AND numero = 7 AND recibida_por = 'archivo' AND instalada_por IS NOT NULL"));
        Assert.Equal("2026-11-30 00:00:00.000", await e.ConsultarEscalarAsync<string>(
            $"SELECT DATE_FORMAT(ultima_hora_confiable, '%Y-%m-%d %H:%i:%s.%f') FROM core_licencia_tiempo WHERE organizacion_id = UUID_TO_BIN('{Org}')") is { } h ? h[..23] : null);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'licencia' AND accion = 'instalar' AND JSON_EXTRACT(valores_nuevos, '$.numero') = 7 AND usuario_id IS NOT NULL"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_SYN_103_104_108_una_licencia_rechazada_no_toca_la_instalada()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var _e = e;
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7)))).Estado);

        var alterada = await EnviarArchivoAsync(e, Ruta, admin, Alterado(Archivo(Documento(8, derechos: Derechos(pcs: 50)))));
        var anterior = await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(6)));
        var otraOrganizacion = await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(9, organizacion: Guid.Parse("0e000000-0000-0000-0000-000000000599"))));
        var basura = await EnviarArchivoAsync(e, Ruta, admin, "no es una licencia");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, alterada.Estado);
        Assert.Equal("core.licencia.no_valida", alterada.Codigo);
        Assert.Equal(HttpStatusCode.Conflict, anterior.Estado);
        Assert.Equal("core.licencia.numero_anterior", anterior.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, otraOrganizacion.Estado);
        Assert.Equal("core.licencia.no_valida", otraOrganizacion.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, basura.Estado);
        Assert.Equal(1, await e.ContarAsync("core_licencia"));
        Assert.Equal(1, await e.ContarAsync("core_licencia", "numero = 7 AND estado = 'activa' AND version = 1"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'licencia'"));
        Assert.Equal(7, Cuerpo(await e.ObtenerAsync(Ruta, admin)).GetProperty("numero").GetInt64());
    }

    // En cada sistema, una de las dos identidades no la resuelve el sistema sin ICU (la IANA en Windows, la de Windows en Linux) y el resultado debe ser el mismo.
    [Theory(Timeout = 180_000)]
    [InlineData("America/Mexico_City")]
    [InlineData("Central Standard Time (Mexico)")]
    public async Task NFR_COM_02_la_fecha_de_la_licencia_usa_la_zona_de_la_empresa_aunque_el_sistema_no_la_conozca(string zona)
    {
        var (e, _, _) = await EscenarioAsync();
        using var _e = e;
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = '{zona}'");
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero); // 30 de noviembre local, último día de los derechos
        var admin = await e.TokenDeAsync("admin");

        var instalada = await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7, derechos: Derechos(hasta: "2026-11-30"))));

        Assert.True(instalada.Estado == HttpStatusCode.OK, instalada.Texto);
        var licencia = Cuerpo(await e.ObtenerAsync(Ruta, admin));
        Assert.Equal("2026-11-30", licencia.GetProperty("reloj").GetProperty("fechaEfectiva").GetString());
        Assert.Equal("por_vencer", Derecho(licencia, "pcs", "organizacion").GetProperty("estado").GetString());
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT599_D5_el_mismo_archivo_no_cambia_nada_y_el_mismo_numero_con_otro_contenido_es_409()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var _e = e;
        var archivo = Archivo(Documento(7));
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, archivo)).Estado);

        var repetida = await EnviarArchivoAsync(e, Ruta, admin, archivo);
        var otroContenido = await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7, derechos: Derechos(pcs: 40))));
        var comprobada = await EnviarArchivoAsync(e, Ruta + "/comprobar", admin, Archivo(Documento(7, derechos: Derechos(pcs: 40))));

        Assert.Equal(HttpStatusCode.OK, repetida.Estado);
        Assert.Equal(7, Cuerpo(repetida).GetProperty("numero").GetInt64());
        Assert.Equal(HttpStatusCode.Conflict, otroContenido.Estado);
        Assert.Equal("core.licencia.numero_anterior", otroContenido.Codigo);
        Assert.Equal(HttpStatusCode.Conflict, comprobada.Estado);
        Assert.Equal(1, await e.ContarAsync("core_licencia"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'licencia'"));
        Assert.Equal(3, Derecho(Cuerpo(await e.ObtenerAsync(Ruta, admin)), "pcs", "organizacion").GetProperty("valor").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT599_04_renovar_sustituye_y_editar_la_base_no_cambia_la_licencia_rige_la_anterior_valida_o_sin_licencia_con_aviso()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var _e = e;
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7)))).Estado);
        var renovada = await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(8, derechos: Derechos(pcs: 5))));
        Assert.True(renovada.Estado == HttpStatusCode.OK, renovada.Texto);
        Assert.Equal(1, await e.ContarAsync("core_licencia", "numero = 7 AND estado = 'sustituida'"));
        Assert.Equal(1, await e.ContarAsync("core_licencia", "numero = 8 AND estado = 'activa'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'licencia' AND JSON_EXTRACT(valores_anteriores, '$.numero') = 7 AND JSON_EXTRACT(valores_nuevos, '$.numero') = 8"));

        // Sin copia en disco (instalada antes de IT-627, D3), alguien edita el archivo guardado de la 8 para darse más PCs (otro documento, misma firma):
        // ya no verifica y rige la 7.
        File.Delete(Copia);
        var guardado = await e.ConsultarEscalarAsync<string>("SELECT archivo FROM core_licencia WHERE numero = 8");
        await e.EjecutarAsync($"UPDATE core_licencia SET archivo = '{ConOtroDocumento(guardado, Documento(8, derechos: Derechos(pcs: 99)))}' WHERE numero = 8");
        var conLaAnterior = Cuerpo(await e.ObtenerAsync(Ruta, admin));
        Assert.Equal(7, conLaAnterior.GetProperty("numero").GetInt64());
        Assert.Equal(3, Derecho(conLaAnterior, "pcs", "organizacion").GetProperty("valor").GetInt32());
        Assert.Contains("licencia.no_verifica", Avisos(conLaAnterior));

        await e.EjecutarAsync("UPDATE core_licencia SET archivo = REPLACE(archivo, SUBSTRING(archivo, 31, 1), IF(SUBSTRING(archivo, 31, 1) = 'A', 'B', 'A')) WHERE numero = 7");
        var sinNinguna = Cuerpo(await e.ObtenerAsync(Ruta, admin));
        Assert.Equal("sin_licencia", sinNinguna.GetProperty("estado").GetString());
        Assert.Empty(sinNinguna.GetProperty("derechos").EnumerateArray());
        Assert.Contains("licencia.no_verifica", Avisos(sinNinguna));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT599_D1_sin_llaves_raiz_configuradas_ninguna_licencia_se_instala()
    {
        var (e, admin, _) = await EscenarioAsync(conRaices: false);
        using var _e = e;

        var instalada = await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7)));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, instalada.Estado);
        Assert.Equal("core.licencia.no_valida", instalada.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_licencia"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT599_05_comprobar_muestra_lo_que_traeria_sin_escribir_nada()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var _e = e;

        var comprobada = await EnviarArchivoAsync(e, Ruta + "/comprobar", admin, Archivo(Documento(7)));

        Assert.True(comprobada.Estado == HttpStatusCode.OK, comprobada.Texto);
        Assert.Equal(7, Cuerpo(comprobada).GetProperty("numero").GetInt64());
        Assert.Equal(5, Cuerpo(comprobada).GetProperty("derechos").GetArrayLength());
        Assert.Equal(0, await e.ContarAsync("core_licencia"));
        Assert.Equal(0, await e.ContarAsync("core_licencia_tiempo"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'licencia'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT599_06_con_el_reloj_fijado_en_el_mismo_dia_los_dias_operados_avanzan_y_el_reloj_atrasado_avisa()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var _e = e;
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7)))).Estado);

        _monotonico.Transcurrido += TimeSpan.FromHours(49);
        var fijo = Cuerpo(await e.ObtenerAsync(Ruta, admin)).GetProperty("reloj");
        Assert.Equal(2, fijo.GetProperty("diasOperados").GetInt32());
        Assert.Equal("2026-12-02", fijo.GetProperty("fechaEfectiva").GetString());

        // Un reinicio (otro arranque) no suma el tiempo apagado.
        _monotonico.Arranque = Guid.NewGuid();
        _monotonico.Transcurrido += TimeSpan.FromHours(100);
        Assert.Equal(2, Cuerpo(await e.ObtenerAsync(Ruta, admin)).GetProperty("reloj").GetProperty("diasOperados").GetInt32());

        e.Reloj.Avanzar(TimeSpan.FromDays(-3));
        var atrasado = Cuerpo(await e.ObtenerAsync(Ruta, admin));
        Assert.Equal("atrasado", atrasado.GetProperty("reloj").GetProperty("lectura").GetString());
        Assert.Contains("licencia.reloj_atrasado", Avisos(atrasado));

        var tarea = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultarLicencia>().LeerRelojDeTodasAsync(CancellationToken.None));
        Assert.Equal(1, tarea);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT599_07_el_comando_instalar_licencia_usa_el_mismo_caso_de_uso()
    {
        var (e, _, _) = await EscenarioAsync();
        using var _e = e;
        var carpeta = Directory.CreateTempSubdirectory("it599-");
        try
        {
            var ruta = Path.Combine(carpeta.FullName, "licencia.json");
            var alterada = Path.Combine(carpeta.FullName, "alterada.json");
            await File.WriteAllTextAsync(ruta, Archivo(Documento(7)));
            await File.WriteAllTextAsync(alterada, Alterado(Archivo(Documento(8))));

            var primera = await ComandoAsync(e.Cadena, ComandoDeLicencia.Nombre, ruta);
            var repetida = await ComandoAsync(e.Cadena, ComandoDeLicencia.Nombre, ruta);
            var rechazada = await ComandoAsync(e.Cadena, ComandoDeLicencia.Nombre, alterada);
            var sinArchivo = await ComandoAsync(e.Cadena, ComandoDeLicencia.Nombre);

            Assert.True(primera.Codigo == 0, primera.Texto);
            Assert.Contains("Licencia instalada: 7", primera.Texto, StringComparison.Ordinal);
            Assert.Equal(0, repetida.Codigo);
            Assert.Contains("ya estaba instalada: 7", repetida.Texto, StringComparison.Ordinal);
            Assert.Equal(1, rechazada.Codigo);
            Assert.Contains("core.licencia.no_valida", rechazada.Texto, StringComparison.Ordinal);
            Assert.Equal(2, sinArchivo.Codigo);
            Assert.Equal(1, await e.ContarAsync("core_licencia", "numero = 7 AND estado = 'activa' AND instalada_por IS NULL"));
            Assert.Equal(await File.ReadAllBytesAsync(ruta), await File.ReadAllBytesAsync(Copia));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    // ---- IT-627: copia buena en disco (SPEC-SYN-004 §10, fila 1) ----

    /// <summary>Daña el archivo guardado de una fila (cambia un carácter del documento firmado), como en AC_IT599_04.</summary>
    private static Task DanarFilaAsync(EscenarioDeSesion e, long numero) =>
        e.EjecutarAsync($"UPDATE core_licencia SET archivo = REPLACE(archivo, SUBSTRING(archivo, 31, 1), IF(SUBSTRING(archivo, 31, 1) = 'A', 'B', 'A')) WHERE numero = {numero}");

    [Fact(Timeout = 180_000)]
    public async Task AC_IT627_01_instalar_deja_los_bytes_exactos_el_mismo_archivo_la_reescribe_y_rechazar_o_comprobar_no_la_tocan()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var _e = e;
        var archivo = Archivo(Documento(7));

        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, archivo)).Estado);
        Assert.Equal(Encoding.UTF8.GetBytes(archivo), await File.ReadAllBytesAsync(Copia));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(Copia)!, "*.tmp"));

        File.Delete(Copia);
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, archivo)).Estado);
        Assert.Equal(Encoding.UTF8.GetBytes(archivo), await File.ReadAllBytesAsync(Copia));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await EnviarArchivoAsync(e, Ruta, admin, Alterado(Archivo(Documento(8))))).Estado);
        Assert.Equal(HttpStatusCode.Conflict, (await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7, derechos: Derechos(pcs: 40))))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta + "/comprobar", admin, Archivo(Documento(9)))).Estado);
        Assert.Equal(Encoding.UTF8.GetBytes(archivo), await File.ReadAllBytesAsync(Copia));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT627_03_con_la_activa_danada_rige_la_copia_buena_con_aviso_y_no_se_instala_un_numero_menor_que_el_suyo()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var _e = e;
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7)))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(9, derechos: Derechos(pcs: 5))))).Estado);
        await DanarFilaAsync(e, 9);

        var conLaCopia = Cuerpo(await e.ObtenerAsync(Ruta, admin));
        Assert.Equal(9, conLaCopia.GetProperty("numero").GetInt64());
        Assert.Equal(5, Derecho(conLaCopia, "pcs", "organizacion").GetProperty("valor").GetInt32());
        Assert.Contains("licencia.no_verifica", Avisos(conLaCopia));

        var menor = await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(8)));
        Assert.Equal(HttpStatusCode.Conflict, menor.Estado);
        Assert.Equal("core.licencia.numero_anterior", menor.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_licencia", "numero = 8"));

        // Sin copia, el orden de IT-599: rige la sustituida.
        File.Delete(Copia);
        var sinCopia = Cuerpo(await e.ObtenerAsync(Ruta, admin));
        Assert.Equal(7, sinCopia.GetProperty("numero").GetInt64());
        Assert.Contains("licencia.no_verifica", Avisos(sinCopia));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT627_04_una_copia_alterada_de_otra_organizacion_o_no_mas_nueva_no_rige()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var _e = e;
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7)))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(8)))).Estado);
        await DanarFilaAsync(e, 8);

        foreach (var copia in new[]
        {
            Alterado(Archivo(Documento(9, derechos: Derechos(pcs: 60)))),
            Archivo(Documento(9, organizacion: Guid.Parse("0e000000-0000-0000-0000-000000000627"), derechos: Derechos(pcs: 60))),
            Archivo(Documento(6, derechos: Derechos(pcs: 60))),
        })
        {
            await File.WriteAllTextAsync(Copia, copia);
            var licencia = Cuerpo(await e.ObtenerAsync(Ruta, admin));
            Assert.Equal(7, licencia.GetProperty("numero").GetInt64());
            Assert.Equal(3, Derecho(licencia, "pcs", "organizacion").GetProperty("valor").GetInt32());
            Assert.Contains("licencia.no_verifica", Avisos(licencia));
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT627_05_si_la_copia_no_se_puede_escribir_la_instalacion_sigue()
    {
        var (e, admin, _) = await EscenarioAsync();
        using var _e = e;
        // «licencia» es un archivo, no una carpeta: no se puede crear la copia (portátil, sin depender de permisos del sistema).
        await File.WriteAllTextAsync(Path.Combine(_archivos, "licencia"), "ocupado");

        var instalada = await EnviarArchivoAsync(e, Ruta, admin, Archivo(Documento(7)));
        var consulta = await e.ObtenerAsync(Ruta, admin);

        Assert.True(instalada.Estado == HttpStatusCode.OK, instalada.Texto);
        Assert.Equal(1, await e.ContarAsync("core_licencia", "numero = 7 AND estado = 'activa'"));
        Assert.Equal(7, Cuerpo(consulta).GetProperty("numero").GetInt64());
        Assert.False(File.Exists(Copia));
    }

    private async Task<(int Codigo, string Texto)> ComandoAsync(string cadena, params string[] args)
    {
        var texto = new StringWriter();
        var codigo = await ComandoDeLicencia.EjecutarAsync(args, texto, texto, (WebApplicationBuilder c) =>
        {
            c.Environment.EnvironmentName = "Production";
            var configuracion = Raices();
            configuracion["Plataforma:BaseDatos:CadenaConexion"] = cadena;
            configuracion["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto;
            configuracion["Plataforma:Migraciones:EjecutarAlArrancar"] = "false";
            _ = c.Configuration.AddInMemoryCollection(configuracion);
        });
        return (codigo, texto.ToString());
    }
}
