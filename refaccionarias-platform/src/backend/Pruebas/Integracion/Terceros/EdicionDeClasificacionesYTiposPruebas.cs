using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>
/// IT-792 (SPEC-TER-001 §5.1 y FR-TER-011; BR-TER-003, BR-CORE-001, BR-CORE-003): <c>PUT /api/v1/ter/clasificaciones/{id}</c> y <c>PUT /api/v1/ter/tipos-unidad/{id}</c>.
/// Versión optimista, aislamiento por empresa, clave repetida, validación, permisos de escritura, idempotencia y bitácora. Rutas, códigos y tablas son literales propios (L4).
/// Datos ficticios.
/// </summary>
public sealed class EdicionDeClasificacionesYTiposPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Clasificaciones = "clasificaciones";
    private const string Tipos = "tipos-unidad";

    private static string Ruta(string recurso) => "/api/v1/ter/" + recurso;

    private static string Tabla(string recurso) => recurso == Clasificaciones ? "ter_clasificacion" : "ter_tipo_unidad";

    private static string ColumnaActivo(string recurso) => recurso == Clasificaciones ? "activa" : "activo";

    private static string CodigoDeClaveRepetida(string recurso) => recurso == Clasificaciones ? "ter.clasificacion.clave_repetida" : "ter.tipo_unidad.clave_repetida";

    private static string Foto(string recurso) => recurso == Clasificaciones
        ? "CONCAT_WS('|', clave, nombre, activa, version)"
        : "CONCAT_WS('|', clave, nombre, medida_uso, activo, version)";

    private static Task<string> FilaAsync(EscenarioDeSesion e, string recurso, string id) =>
        e.ConsultarEscalarAsync<string>($"SELECT {Foto(recurso)} FROM {Tabla(recurso)} WHERE id = UUID_TO_BIN('{id}')");

    private static Task<long> CambiosAsync(EscenarioDeSesion e, string recurso) =>
        e.ContarAsync("core_bitacora", $"entidad = '{Tabla(recurso)}' AND accion = 'cambio'");

    private static async Task<string> CrearAsync(EscenarioDeSesion e, string token, string recurso, string clave, string nombre)
    {
        var r = await e.PublicarAsync(Ruta(recurso), token, new { clave, nombre, medidaUso = "kilometros" });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static async Task<bool> EstaActivoAsync(EscenarioDeSesion e, string token, string recurso, string id)
    {
        var r = await e.ObtenerAsync(Ruta(recurso), token);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return r.Cuerpo.GetProperty("datos").EnumerateArray().Single(f => f.GetProperty("id").GetString() == id).GetProperty(ColumnaActivo(recurso)).GetBoolean();
    }

    [Theory(Timeout = 120_000)]
    [InlineData(Clasificaciones)]
    [InlineData(Tipos)]
    public async Task IT792_1_editar_cambia_solo_lo_enviado_sube_la_version_y_deja_bitacora(string recurso)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await CrearAsync(e, admin, recurso, "IT792-A", "Nombre anterior ficticio");

        var primera = await e.ReemplazarAsync($"{Ruta(recurso)}/{id}", admin, new { nombre = "Nombre nuevo ficticio", version = 1 });

        Assert.Equal(HttpStatusCode.OK, primera.Estado);
        Assert.Equal("Nombre nuevo ficticio", primera.Propiedad("nombre"));
        Assert.Equal("IT792-A", primera.Propiedad("clave"));
        Assert.Equal(2, primera.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(1, await CambiosAsync(e, recurso));
        Assert.Equal(
            1,
            await e.ContarAsync(
                "core_bitacora",
                $"entidad = '{Tabla(recurso)}' AND accion = 'cambio' AND valores_anteriores LIKE '%Nombre anterior ficticio%' AND valores_nuevos LIKE '%Nombre nuevo ficticio%' "
                + "AND valores_anteriores NOT LIKE '%IT792-A%' AND valores_nuevos NOT LIKE '%IT792-A%'"));

        var segunda = await e.ReemplazarAsync($"{Ruta(recurso)}/{id}", admin, new { activo = false, version = 2 });

        Assert.Equal(HttpStatusCode.OK, segunda.Estado);
        Assert.Equal(3, segunda.Cuerpo.GetProperty("version").GetInt32());
        Assert.False(segunda.Cuerpo.GetProperty(ColumnaActivo(recurso)).GetBoolean());
        Assert.False(await EstaActivoAsync(e, admin, recurso, id));
        Assert.Equal(2, await CambiosAsync(e, recurso));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(Clasificaciones)]
    [InlineData(Tipos)]
    public async Task IT792_2_sin_version_es_422_y_con_version_vieja_es_409_sin_cambio_ni_bitacora(string recurso)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await CrearAsync(e, admin, recurso, "IT792-B", "Original ficticio");
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"{Ruta(recurso)}/{id}", admin, new { nombre = "Segunda ficticia", version = 1 })).Estado);
        var antes = await FilaAsync(e, recurso, id);
        var cambiosAntes = await CambiosAsync(e, recurso);

        var sinVersion = await e.ReemplazarAsync($"{Ruta(recurso)}/{id}", admin, new { nombre = "Sin version" });
        var vieja = await e.ReemplazarAsync($"{Ruta(recurso)}/{id}", admin, new { nombre = "Con version vieja", version = 1 });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (sinVersion.Estado, sinVersion.Codigo));
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));
        Assert.Equal(antes, await FilaAsync(e, recurso, id));
        Assert.Equal(cambiosAntes, await CambiosAsync(e, recurso));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(Clasificaciones)]
    [InlineData(Tipos)]
    public async Task IT792_3_un_id_inexistente_o_de_otra_empresa_es_404_y_no_se_toca(string recurso)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var ajena = Guid.NewGuid().ToString();
        var columnas = recurso == Clasificaciones ? "clave, nombre, activa" : "clave, nombre, medida_uso, activo";
        var valores = recurso == Clasificaciones ? "'IT792-AJENA', 'Ajena ficticia', 1" : "'IT792-AJENA', 'Ajena ficticia', 'horas', 1";
        await e.EjecutarAsync(
            $"INSERT INTO {Tabla(recurso)} (id, empresa_id, {columnas}, creado_en) VALUES (UUID_TO_BIN('{ajena}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), {valores}, UTC_TIMESTAMP(3))");
        var antes = await FilaAsync(e, recurso, ajena);

        var inexistente = await e.ReemplazarAsync($"{Ruta(recurso)}/{Guid.NewGuid()}", admin, new { nombre = "Nada", version = 1 });
        var deOtra = await e.ReemplazarAsync($"{Ruta(recurso)}/{ajena}", admin, new { nombre = "Intruso", version = 1 });

        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (inexistente.Estado, inexistente.Codigo));
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (deOtra.Estado, deOtra.Codigo));
        Assert.Equal(antes, await FilaAsync(e, recurso, ajena));
        Assert.Equal(0, await CambiosAsync(e, recurso));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT792_4_una_clasificacion_con_clave_repetida_es_422_ter_clasificacion_clave_repetida_y_no_cambia_nada()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        _ = await CrearAsync(e, admin, Clasificaciones, "IT792-A", "Primera ficticia");
        var b = await CrearAsync(e, admin, Clasificaciones, "IT792-B", "Segunda ficticia");
        var antes = await FilaAsync(e, Clasificaciones, b);

        var r = await e.ReemplazarAsync($"{Ruta(Clasificaciones)}/{b}", admin, new { clave = "IT792-A", version = 1 });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ter.clasificacion.clave_repetida"), (r.Estado, r.Codigo));
        Assert.Equal(antes, await FilaAsync(e, Clasificaciones, b));
        Assert.Equal(0, await CambiosAsync(e, Clasificaciones));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT792_4_un_tipo_de_unidad_con_clave_repetida_es_422_ter_tipo_unidad_clave_repetida_y_no_cambia_nada()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        _ = await CrearAsync(e, admin, Tipos, "IT792-A", "Primero ficticio");
        var b = await CrearAsync(e, admin, Tipos, "IT792-B", "Segundo ficticio");
        var antes = await FilaAsync(e, Tipos, b);

        var r = await e.ReemplazarAsync($"{Ruta(Tipos)}/{b}", admin, new { clave = "IT792-A", version = 1 });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ter.tipo_unidad.clave_repetida"), (r.Estado, r.Codigo));
        Assert.Equal(antes, await FilaAsync(e, Tipos, b));
        Assert.Equal(0, await CambiosAsync(e, Tipos));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(Clasificaciones, "nombre", "")]
    [InlineData(Clasificaciones, "nombre", "N201")]
    [InlineData(Clasificaciones, "clave", "K51")]
    [InlineData(Tipos, "nombre", "")]
    [InlineData(Tipos, "nombre", "N201")]
    [InlineData(Tipos, "clave", "K51")]
    [InlineData(Tipos, "medidaUso", "metros")]
    public async Task IT792_5_datos_invalidos_son_422_sin_efecto(string recurso, string campo, string valor)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await CrearAsync(e, admin, recurso, "IT792-C", "Valida ficticia");
        var antes = await FilaAsync(e, recurso, id);
        var texto = valor switch
        {
            "N201" => new string('n', 201),
            "K51" => new string('k', 51),
            _ => valor,
        };
        object cuerpo = campo switch
        {
            "nombre" => new { nombre = texto, version = 1 },
            "clave" => new { clave = texto, version = 1 },
            _ => new { medidaUso = texto, version = 1 },
        };

        var r = await e.ReemplazarAsync($"{Ruta(recurso)}/{id}", admin, cuerpo);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (r.Estado, r.Codigo));
        Assert.Equal(antes, await FilaAsync(e, recurso, id));
        Assert.Equal(0, await CambiosAsync(e, recurso));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT792_6_los_permisos_de_escritura_son_los_del_contrato()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var clasificacion = await CrearAsync(e, admin, Clasificaciones, "IT792-P", "Clasificacion ficticia");
        var tipo = await CrearAsync(e, admin, Tipos, "IT792-P", "Tipo ficticio");
        var editor = await e.UsuarioAsync("editor", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroEditar);
        var administrador = await e.UsuarioAsync("administrador", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.UnidadAdministrar);
        var lector = await e.UsuarioAsync("lector", PermisosDeTerceros.TerceroConsultar);

        var editorClasificacion = await e.ReemplazarAsync($"{Ruta(Clasificaciones)}/{clasificacion}", editor, new { nombre = "Editada por editor", version = 1 });
        var editorTipo = await e.ReemplazarAsync($"{Ruta(Tipos)}/{tipo}", editor, new { nombre = "Editado por editor", version = 1 });
        var administradorTipo = await e.ReemplazarAsync($"{Ruta(Tipos)}/{tipo}", administrador, new { nombre = "Editado por administrador", version = 1 });
        var administradorClasificacion = await e.ReemplazarAsync($"{Ruta(Clasificaciones)}/{clasificacion}", administrador, new { nombre = "Editada por administrador", version = 2 });
        var lectorClasificacion = await e.ReemplazarAsync($"{Ruta(Clasificaciones)}/{clasificacion}", lector, new { nombre = "Editada por lector", version = 2 });
        var lectorTipo = await e.ReemplazarAsync($"{Ruta(Tipos)}/{tipo}", lector, new { nombre = "Editado por lector", version = 2 });

        Assert.Equal(HttpStatusCode.OK, editorClasificacion.Estado);
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (editorTipo.Estado, editorTipo.Codigo));
        Assert.Equal(HttpStatusCode.OK, administradorTipo.Estado);
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (administradorClasificacion.Estado, administradorClasificacion.Codigo));
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (lectorClasificacion.Estado, lectorClasificacion.Codigo));
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (lectorTipo.Estado, lectorTipo.Codigo));
        Assert.Equal("IT792-P|Editada por editor|1|2", await FilaAsync(e, Clasificaciones, clasificacion));
        Assert.Equal("IT792-P|Editado por administrador|kilometros|1|2", await FilaAsync(e, Tipos, tipo));
        Assert.Equal(1, await CambiosAsync(e, Clasificaciones));
        Assert.Equal(1, await CambiosAsync(e, Tipos));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(Clasificaciones)]
    [InlineData(Tipos)]
    public async Task IT792_7_la_misma_clave_de_idempotencia_repite_la_respuesta_sin_editar_dos_veces(string recurso)
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin");
        var id = await CrearAsync(e, admin, recurso, "IT792-I", "Antes ficticio");
        var clave = ("Idempotency-Key", "it792-" + recurso);
        var cuerpo = new { nombre = "Despues ficticio", version = 1 };

        var primera = await e.EnviarAsync(HttpMethod.Put, $"{Ruta(recurso)}/{id}", admin, cuerpo, cabeceras: clave);
        var repetida = await e.EnviarAsync(HttpMethod.Put, $"{Ruta(recurso)}/{id}", admin, cuerpo, cabeceras: clave);

        Assert.Equal(HttpStatusCode.OK, primera.Estado);
        Assert.Equal((primera.Estado, primera.Texto), (repetida.Estado, repetida.Texto));
        Assert.Equal(2, primera.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(1, await CambiosAsync(e, recurso));
        Assert.Equal(1, await e.ContarAsync(Tabla(recurso), $"id = UUID_TO_BIN('{id}') AND version = 2"));
    }
}
