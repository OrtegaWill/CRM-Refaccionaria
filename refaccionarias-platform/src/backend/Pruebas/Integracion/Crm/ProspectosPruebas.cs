using System.Net;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Crm.EscenarioProspectos;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>
/// SPEC-CRM-002 §4, §6.1 y §6.2, AC-CRM-04 (IT-425): prospectos. Alta con detección de duplicado de TER (BR-TER-001), conversión en una transacción que conserva la historia y no crea otra
/// ficha (BR-CRM-001), corrección con versión, idempotencia y visibilidad por quien registró o tiene a cargo. Rutas, códigos y estados con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class ProspectosPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_04_el_alta_crea_el_tercero_con_rol_prospecto_su_dato_comercial_bitacora_y_evento_sin_el_interes_en_la_bitacora()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");

        var r = await e.ProspectoAsync(ana, "Prospecto Uno Ficticio", "55 0000 0001");

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal("Prospecto Uno Ficticio", r.Cuerpo.GetProperty("tercero").GetProperty("nombre").GetString());
        Assert.Equal("Mostrador", r.Cuerpo.GetProperty("origen").GetString());
        Assert.Equal("Balatas", r.Cuerpo.GetProperty("interes").GetString());
        Assert.Equal(["prospecto"], r.Cuerpo.GetProperty("roles").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(JsonValueKindNulo, r.Cuerpo.GetProperty("convertidoEn").ValueKind);
        Assert.Equal(1, r.Cuerpo.GetProperty("version").GetInt32());
        var id = r.Cuerpo.GetProperty("tercero").GetProperty("id").GetString()!;
        Assert.Equal(1, await e.RolesAsync(id, "prospecto"));
        Assert.Equal(1, await e.ContarAsync("crm_prospecto_dato", $"tercero_id = UUID_TO_BIN('{id}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_prospecto_dato' AND accion = 'alta'"));
        Assert.Equal(1, await e.EventosAsync("crm.prospecto.registrado"));
        Assert.DoesNotContain("Balatas", await e.VolcarAsync("core_bitacora"));
    }

    private const System.Text.Json.JsonValueKind JsonValueKindNulo = System.Text.Json.JsonValueKind.Null;

    [Fact(Timeout = 120_000)]
    public async Task BR_TER_001_el_mismo_telefono_en_otro_formato_es_409_con_el_tercero_existente_y_no_crea_nada()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        var primero = await e.ProspectoOkAsync(ana, "Prospecto Uno Ficticio", "55 0000 0001");
        var terceros = await e.ContarAsync("ter_tercero");
        var eventos = await e.EventosAsync("crm.prospecto.registrado");

        var repetido = await e.ProspectoAsync(ana, "Otro Nombre Ficticio", "(55) 0000-0001");

        Assert.Equal(HttpStatusCode.Conflict, repetido.Estado);
        Assert.Equal("crm.prospecto.posible_duplicado", repetido.Codigo);
        Assert.Equal(primero, repetido.Propiedad("existente"));
        Assert.Equal(terceros, await e.ContarAsync("ter_tercero"));
        Assert.Equal(1, await e.ContarAsync("crm_prospecto_dato"));
        Assert.Equal(eventos, await e.EventosAsync("crm.prospecto.registrado"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_prospecto_dato' AND accion = 'alta'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_04_los_datos_minimos_son_obligatorios_y_el_cuerpo_no_acepta_empresa_ni_sucursal()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");

        var sinNombre = await e.PublicarAsync(Rutas, ana.Token, new { nombre = "  ", telefono = "55 0000 0002" });
        var sinContacto = await e.PublicarAsync(Rutas, ana.Token, new { nombre = "Prospecto Dos Ficticio" });
        var sinDigitos = await e.PublicarAsync(Rutas, ana.Token, new { nombre = "Prospecto Dos Ficticio", telefono = "abc" });
        var origenLargo = await e.PublicarAsync(Rutas, ana.Token, new { nombre = "Prospecto Dos Ficticio", telefono = "55 0000 0002", origen = new string('x', 81) });
        var conEmpresa = await e.PublicarAsync(Rutas, ana.Token, new { nombre = "Prospecto Dos Ficticio", telefono = "55 0000 0002", empresaId = EscenarioDeSesion.OtraEmpresaId });
        var conSucursal = await e.PublicarAsync(Rutas, ana.Token, new { nombre = "Prospecto Dos Ficticio", telefono = "55 0000 0002", sucursalId = EscenarioDeSesion.OtraSucursalId });
        var soloCorreo = await e.PublicarAsync(Rutas, ana.Token, new { nombre = "Prospecto Tres Ficticio", correo = "tres@ejemplo.invalid" });

        foreach (var r in new[] { sinNombre, sinContacto, sinDigitos, origenLargo })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("core.datos_invalidos", r.Codigo);
        }

        Assert.Equal(HttpStatusCode.BadRequest, conEmpresa.Estado);
        Assert.Equal(HttpStatusCode.BadRequest, conSucursal.Estado);
        Assert.Equal(HttpStatusCode.Created, soloCorreo.Estado);
        Assert.Equal(1, await e.ContarAsync("crm_prospecto_dato"));
        Assert.Equal(1, await e.EventosAsync("crm.prospecto.registrado"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_04_convertir_agrega_el_rol_cliente_conserva_prospecto_no_crea_otra_ficha_y_deja_bitacora_y_evento()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        var id = await e.ProspectoOkAsync(ana, "Prospecto Uno Ficticio", "55 0000 0001");
        var terceros = await e.ContarAsync("ter_tercero");

        var r = await e.PublicarAsync(Ruta(id, "convertir"), ana.Token, new { });

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(["cliente", "prospecto"], r.Cuerpo.GetProperty("roles").EnumerateArray().Select(x => x.GetString()).Order(StringComparer.Ordinal));
        Assert.NotNull(r.Cuerpo.GetProperty("convertidoEn").GetString());
        Assert.Equal(ana.Id.ToString(), r.Cuerpo.GetProperty("convertidoPor").GetProperty("id").GetString());
        Assert.Equal(2, r.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(terceros, await e.ContarAsync("ter_tercero"));
        Assert.Equal(1, await e.RolesAsync(id, "cliente"));
        Assert.Equal(1, await e.RolesAsync(id, "prospecto"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_prospecto_dato' AND accion = 'conversion'"));
        Assert.Equal(1, await e.EventosAsync("crm.prospecto.convertido"));
        var leido = await e.ObtenerAsync(Ruta(id), ana.Token);
        Assert.Equal(HttpStatusCode.OK, leido.Estado);
        Assert.NotNull(leido.Cuerpo.GetProperty("convertidoEn").GetString());
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CRM_001_convertir_otra_vez_o_a_quien_ya_es_cliente_es_422_sin_cambios_bitacora_ni_evento()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        var id = await e.ProspectoOkAsync(ana, "Prospecto Uno Ficticio", "55 0000 0001");
        var yaCliente = await e.ProspectoOkAsync(ana, "Prospecto Dos Ficticio", "55 0000 0002");
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en, version) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{yaCliente}'), 'cliente', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), 1)");
        _ = await e.PublicarAsync(Ruta(id, "convertir"), ana.Token, new { });
        var rolesAntes = await e.ContarAsync("ter_tercero_rol");

        var otraVez = await e.PublicarAsync(Ruta(id, "convertir"), ana.Token, new { });
        var delCliente = await e.PublicarAsync(Ruta(yaCliente, "convertir"), ana.Token, new { });

        foreach (var r in new[] { otraVez, delCliente })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("crm.prospecto.ya_es_cliente", r.Codigo);
        }

        Assert.Equal(rolesAntes, await e.ContarAsync("ter_tercero_rol"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_prospecto_dato' AND accion = 'conversion'"));
        Assert.Equal(1, await e.EventosAsync("crm.prospecto.convertido"));
        Assert.Equal(0, await e.ContarAsync("crm_prospecto_dato", $"tercero_id = UUID_TO_BIN('{yaCliente}') AND convertido_en IS NOT NULL"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_04_la_misma_clave_de_idempotencia_devuelve_lo_mismo_y_publica_una_sola_vez_en_alta_y_conversion()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        var cuerpo = new { nombre = "Prospecto Uno Ficticio", telefono = "55 0000 0001" };

        var primera = await e.ConClaveAsync(HttpMethod.Post, Rutas, ana.Token, cuerpo, "clave-prospecto-1");
        var repetida = await e.ConClaveAsync(HttpMethod.Post, Rutas, ana.Token, cuerpo, "clave-prospecto-1");
        var id = primera.Cuerpo.GetProperty("tercero").GetProperty("id").GetString()!;
        var conv1 = await e.ConClaveAsync(HttpMethod.Post, Ruta(id, "convertir"), ana.Token, new { }, "clave-conversion-1");
        var conv2 = await e.ConClaveAsync(HttpMethod.Post, Ruta(id, "convertir"), ana.Token, new { }, "clave-conversion-1");

        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        Assert.Equal(primera.Texto, repetida.Texto);
        Assert.Equal(HttpStatusCode.OK, conv1.Estado);
        Assert.Equal(conv1.Texto, conv2.Texto);
        Assert.Equal(1, await e.ContarAsync("crm_prospecto_dato"));
        Assert.Equal(1, await e.EventosAsync("crm.prospecto.registrado"));
        Assert.Equal(1, await e.EventosAsync("crm.prospecto.convertido"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_04_corregir_con_version_vigente_guarda_sube_la_version_y_publica_pero_con_version_vieja_es_409()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        var id = await e.ProspectoOkAsync(ana, "Prospecto Uno Ficticio", "55 0000 0001");

        var bien = await e.ReemplazarAsync(Ruta(id), ana.Token, new { origen = "Recomendación", interes = "Discos y balatas", calificacion = "Alta", version = 1 });
        var vieja = await e.ReemplazarAsync(Ruta(id), ana.Token, new { origen = "Otro", version = 1 });
        var sinVersion = await e.ReemplazarAsync(Ruta(id), ana.Token, new { origen = "Otro" });
        var soloOrigen = await e.ReemplazarAsync(Ruta(id), ana.Token, new { origen = "Mostrador", version = 2 });

        Assert.Equal(HttpStatusCode.OK, bien.Estado);
        Assert.Equal("Recomendación", bien.Cuerpo.GetProperty("origen").GetString());
        Assert.Equal("Alta", bien.Cuerpo.GetProperty("calificacion").GetString());
        Assert.Equal(2, bien.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinVersion.Estado);
        Assert.Equal(HttpStatusCode.OK, soloOrigen.Estado);
        Assert.Equal("Discos y balatas", soloOrigen.Cuerpo.GetProperty("interes").GetString());
        Assert.Equal(2, await e.EventosAsync("crm.prospecto.actualizado"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'crm_prospecto_dato' AND accion = 'correccion'"));
        Assert.DoesNotContain("Discos", await e.VolcarAsync("core_bitacora"));
    }

    [Fact(Timeout = 180_000)]
    public async Task T_09_el_vendedor_ve_lo_que_registro_o_tiene_a_cargo_y_no_lo_ajeno_y_el_gerente_ve_la_sucursal_pero_no_otra_sucursal_ni_otra_empresa()
    {
        using var e = await EscenarioAsync();
        var config = await e.UsuarioAsync("config", PermisosDeCrm_EtapaAdministrar);
        _ = await e.EtapasAsync(config);
        var ana = await e.VendedorPrAsync("ana");
        var beto = await e.VendedorPrAsync("beto");
        var carla = await e.VendedorPrAsync("carla");
        var dani = await e.VendedorPrAsync("dani");
        var gerente = await e.GerentePrAsync("gerente");
        var deAna = await e.ProspectoOkAsync(ana, "Prospecto De Ana Ficticio", "55 0000 0001");
        var conOportunidadDeBeto = await e.ProspectoOkAsync(ana, "Prospecto Con Oportunidad Ficticio", "55 0000 0002");
        var conTareaDeCarla = await e.ProspectoOkAsync(ana, "Prospecto Con Tarea Ficticio", "55 0000 0003");
        var deOtraSucursal = await e.ProspectoOkAsync(ana, "Prospecto Otra Sucursal Ficticio", "55 0000 0004");
        var deOtraEmpresa = await e.ProspectoOkAsync(ana, "Prospecto Otra Empresa Ficticio", "55 0000 0005");
        _ = await e.OportunidadOkAsync(beto, conOportunidadDeBeto);
        _ = await e.TareaOkAsync(ana, conTareaDeCarla, "Llamar al prospecto", 1, carla.Id);
        await e.MoverProspectoAAsync(deOtraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await e.MoverProspectoAAsync(deOtraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);

        var listaAna = await e.ObtenerAsync(Rutas, ana.Token);
        var listaBeto = await e.ObtenerAsync(Rutas, beto.Token);
        var listaCarla = await e.ObtenerAsync(Rutas, carla.Token);
        var listaDani = await e.ObtenerAsync(Rutas, dani.Token);
        var listaGerente = await e.ObtenerAsync(Rutas, gerente.Token);

        Assert.Equal(3, listaAna.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal([conOportunidadDeBeto], Ids(listaBeto));
        Assert.Equal([conTareaDeCarla], Ids(listaCarla));
        Assert.Empty(Ids(listaDani));
        Assert.Equal(3, listaGerente.Cuerpo.GetProperty("total").GetInt32());
        Assert.DoesNotContain(deOtraSucursal, listaGerente.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(deOtraEmpresa, listaGerente.Texto, StringComparison.Ordinal);
        foreach (var (quien, ajeno) in new[] { (dani, deAna), (beto, deAna), (carla, conOportunidadDeBeto), (gerente, deOtraSucursal), (gerente, deOtraEmpresa), (ana, deOtraSucursal) })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(Ruta(ajeno), quien.Token)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync(Ruta(ajeno), quien.Token, new { origen = "X", version = 1 })).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync(Ruta(ajeno, "convertir"), quien.Token, new { })).Estado);
        }

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Ruta(deAna), gerente.Token)).Estado);
        Assert.Equal(0, await e.RolesAsync(deAna, "cliente"));
        var convertidos = await e.ObtenerAsync(Rutas + "?convertido=true", gerente.Token);
        Assert.Equal(0, convertidos.Cuerpo.GetProperty("total").GetInt32());
        _ = await e.PublicarAsync(Ruta(deAna, "convertir"), gerente.Token, new { });
        Assert.Equal(1, (await e.ObtenerAsync(Rutas + "?convertido=true", gerente.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, (await e.ObtenerAsync(Rutas + "?convertido=false", gerente.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, (await e.ObtenerAsync(Rutas + "?tamano=1&pagina=1", gerente.Token)).Cuerpo.GetProperty("datos").GetArrayLength() + 1);
    }

    private const string PermisosDeCrm_EtapaAdministrar = Plataforma.Crm.Contratos.PermisosDeCrm.EtapaAdministrar;

    private static IReadOnlyList<string> Ids(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("tercero").GetProperty("id").GetString()!)];

    [Fact(Timeout = 120_000)]
    public async Task T_09_escribir_exige_administrar_aun_con_consultar_todas_y_leer_pide_uno_de_los_permisos_de_crm()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        var id = await e.ProspectoOkAsync(ana, "Prospecto Uno Ficticio", "55 0000 0001");
        var soloTodas = await e.UsuarioAsync("todas", Todas);
        var soloRegistrar = await e.UsuarioAsync("registra", Plataforma.Crm.Contratos.PermisosDeCrm.ActividadRegistrar);
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await e.ProspectoAsync(soloTodas, "Prospecto Dos Ficticio", "55 0000 0002")).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync(Ruta(id), soloTodas.Token, new { origen = "X", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync(Ruta(id, "convertir"), soloTodas.Token, new { })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Rutas, soloTodas.Token)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Rutas, soloRegistrar.Token)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Rutas, sinPermisos)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Ruta(id), sinPermisos)).Estado);
        Assert.Equal(1, await e.ContarAsync("crm_prospecto_dato"));
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_212_con_CRM_apagado_todas_las_rutas_de_prospectos_estan_negadas()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorPrAsync("ana");
        var id = await e.ProspectoOkAsync(ana, "Prospecto Uno Ficticio", "55 0000 0001");

        await ModulosApagados.DeshabilitarAsync(e, "crm");

        var respuestas = new[]
        {
            await e.ProspectoAsync(ana, "Prospecto Dos Ficticio", "55 0000 0002"), await e.ObtenerAsync(Rutas, ana.Token), await e.ObtenerAsync(Ruta(id), ana.Token),
            await e.ReemplazarAsync(Ruta(id), ana.Token, new { origen = "X", version = 1 }), await e.PublicarAsync(Ruta(id, "convertir"), ana.Token, new { }),
        };
        foreach (var r in respuestas)
        {
            Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
            Assert.Equal("core.modulo.deshabilitado", r.Codigo);
        }

        Assert.Equal(1, await e.ContarAsync("crm_prospecto_dato"));
    }
}

/// <summary>SPEC-CRM-002 §4 (IT-425): con la cuenta de base de datos limitada de verdad, <c>crm_prospecto_dato</c> no se borra y sí se lee y se actualiza.</summary>
public sealed class ProspectosCuentaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Modulos = [.. MigracionesDelProducto.DeclaracionesDelProducto.Select(d => d.Codigo)];

    private static async Task<MySqlErrorCode?> CodigoAsync(string cadena, string sql)
    {
        // Sin grupo de conexiones: una conexión reutilizada conserva los privilegios con que entró.
        await using var conexion = new MySqlConnection(new MySqlConnectionStringBuilder(cadena) { Pooling = false }.ConnectionString);
        await conexion.OpenAsync();
        try
        {
            await using var comando = new MySqlCommand(sql, conexion);
            _ = await comando.ExecuteNonQueryAsync();
            return null;
        }
        catch (MySqlException ex)
        {
            return ex.ErrorCode;
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CRM_001_la_cuenta_de_operar_no_borra_prospectos_pero_si_los_lee_y_actualiza()
    {
        var admin = await MySql.CrearBaseVaciaAsync();
        var cuentas = MySql.CuentasDe(admin) ?? throw new InvalidOperationException("Sin dos cuentas (PLATAFORMA_PRUEBAS_UNA_CUENTA): esta prueba no aplica.");
        _ = await new EjecutorMigraciones(cuentas.Migrar, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(MigracionesDelProducto.DeclaracionesDelProducto);
        await using (var migrar = new MySqlConnection(cuentas.Migrar))
        await using (var operar = new MySqlConnection(new MySqlConnectionStringBuilder(cuentas.Operar) { Database = string.Empty }.ConnectionString))
        {
            await migrar.OpenAsync();
            await operar.OpenAsync();
            _ = await ConcesionDePrivilegios.ConcederAsync(migrar, operar, new MySqlConnectionStringBuilder(admin).Database, CuentasDeBaseDeDatos.Declaraciones, Modulos, CancellationToken.None);
        }

        Assert.Equal(MySqlErrorCode.TableAccessDenied, await CodigoAsync(cuentas.Operar, "DELETE FROM crm_prospecto_dato WHERE 1 = 0"));
        Assert.Null(await CodigoAsync(cuentas.Operar, "SELECT COUNT(*) FROM crm_prospecto_dato"));
        Assert.Null(await CodigoAsync(cuentas.Operar, "UPDATE crm_prospecto_dato SET origen = origen WHERE 1 = 0"));
    }
}
