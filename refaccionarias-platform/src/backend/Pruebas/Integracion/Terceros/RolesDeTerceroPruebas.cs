using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>IT-412 (TR1 de V1-c): <see cref="IRolesDeTercero"/> para CRM (SPEC-CRM-002 §5 y §6.1; BR-TER-001, BR-CRM-001, BR-CORE-001; T-05). Datos ficticios.</summary>
public sealed class RolesDeTerceroPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly Guid E1 = EscenarioDeSesion.EmpresaId;
    private static readonly Guid E2 = EscenarioDeSesion.OtraEmpresaId;

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task BR_CRM_001_el_prospecto_nace_como_tercero_con_solo_el_rol_prospecto_su_contacto_bitacora_y_evento()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var r = await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111");

        Assert.True(r.EsCorrecto, r.Error?.Mensaje);
        Assert.False(r.Valor!.EsDuplicado);
        var id = r.Valor.TerceroId;
        Assert.Equal(["prospecto"], await RolesAsync(e, admin, E1, id));
        Assert.Equal(1, await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{id}') AND rol = 'prospecto'"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", $"id = UUID_TO_BIN('{id}') AND nombre = 'Prospecto Uno' AND incompleto = 1"));
        Assert.Equal(1, await e.ContarAsync("ter_contacto", $"tercero_id = UUID_TO_BIN('{id}') AND telefono = '5550001111' AND es_principal = 1"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'ter_tercero' AND accion = 'alta' AND entidad_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.tercero.creado' AND cuerpo LIKE '%Prospecto Uno%'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_TER_001_el_mismo_telefono_escrito_de_otra_forma_es_duplicado_y_no_crea_otro_tercero()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var primero = (await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111")).Valor!;

        var conEspacios = await RegistrarAsync(e, admin, "Otro Nombre", "555 000 1111");
        var conSignos = await RegistrarAsync(e, admin, "Tercer Nombre", "(555) 000-1111");

        Assert.Equal([(primero.TerceroId, true), (primero.TerceroId, true)], [(conEspacios.Valor!.TerceroId, conEspacios.Valor.EsDuplicado), (conSignos.Valor!.TerceroId, conSignos.Valor.EsDuplicado)]);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "es_publico_general = 0"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.tercero.creado' AND cuerpo LIKE '%Prospecto Uno%'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_TER_001_el_telefono_alterno_de_un_contacto_activo_cuenta_y_el_de_un_contacto_inactivo_no()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var primero = (await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111")).Valor!;
        await e.EjecutarAsync($"UPDATE ter_contacto SET telefono = '5550002222', telefono_alterno = '55 5000 3333' WHERE tercero_id = UUID_TO_BIN('{primero.TerceroId}')");

        var porAlterno = await RegistrarAsync(e, admin, "Otro", "5550003333");
        await e.EjecutarAsync($"UPDATE ter_contacto SET activo = 0 WHERE tercero_id = UUID_TO_BIN('{primero.TerceroId}')");
        var trasInactivar = await RegistrarAsync(e, admin, "Otro Mas", "5550003333");

        Assert.Equal((primero.TerceroId, true), (porAlterno.Valor!.TerceroId, porAlterno.Valor.EsDuplicado));
        Assert.False(trasInactivar.Valor!.EsDuplicado);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_el_telefono_de_otra_empresa_no_es_duplicado_y_otra_empresa_no_existe_para_la_sesion()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{E2}'), 'fisica', 'Ajeno', 'ajeno', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, telefono, es_principal, activo, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{E2}'), UUID_TO_BIN('{ajeno}'), 'Ajeno', '5550001111', 1, 1, UTC_TIMESTAMP(3))");

        var propio = await RegistrarAsync(e, admin, "Prospecto Uno", "555 000 1111");
        var enOtra = await RegistrarAsync(e, admin, "Intruso", "5559998888", E2);

        Assert.False(propio.Valor!.EsDuplicado);
        Assert.NotEqual(ajeno, propio.Valor.TerceroId);
        Assert.Equal("core.no_existe", enOtra.Error!.Codigo);
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "nombre = 'Intruso'"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(null, null, null)]
    [InlineData("  ", "5550001111", null)]
    [InlineData("Sin Medio", null, null)]
    [InlineData("Sin Digitos", "abc", null)]
    public async Task BR_CRM_001_datos_minimos_nombre_y_un_medio_de_contacto(string? nombre, string? telefono, string? correo)
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var r = await ComoAsync(e, admin, s => s.GetRequiredService<IRolesDeTercero>().RegistrarProspectoAsync(E1, new DatosMinimosDeProspecto(nombre, telefono, correo), default));

        Assert.Equal("core.datos_invalidos", r.Error!.Codigo);
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "es_publico_general = 0"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CRM_001_un_prospecto_con_solo_correo_se_registra_sin_buscar_duplicado()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var uno = await ComoAsync(e, admin, s => s.GetRequiredService<IRolesDeTercero>().RegistrarProspectoAsync(E1, new DatosMinimosDeProspecto("Solo Correo", null, "uno@ejemplo.invalid"), default));
        var dos = await ComoAsync(e, admin, s => s.GetRequiredService<IRolesDeTercero>().RegistrarProspectoAsync(E1, new DatosMinimosDeProspecto("Solo Correo Dos", null, "dos@ejemplo.invalid"), default));

        Assert.True(uno.EsCorrecto && dos.EsCorrecto);
        Assert.NotEqual(uno.Valor!.TerceroId, dos.Valor!.TerceroId);
        Assert.Equal(1, await e.ContarAsync("ter_contacto", $"tercero_id = UUID_TO_BIN('{uno.Valor.TerceroId}') AND correo = 'uno@ejemplo.invalid' AND telefono IS NULL"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CRM_001_agregar_el_rol_cliente_dos_veces_deja_una_fila_conserva_prospecto_y_una_sola_bitacora()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var id = (await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111")).Valor!.TerceroId;

        var primera = await AgregarRolAsync(e, admin, id, "cliente");
        var segunda = await AgregarRolAsync(e, admin, id, "cliente");

        Assert.Equal(["cliente", "prospecto"], primera.Valor!.Order());
        Assert.Equal(["cliente", "prospecto"], segunda.Valor!.Order());
        Assert.Equal(1, await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{id}') AND rol = 'cliente'"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{id}') AND rol = 'prospecto'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'ter_tercero' AND accion = 'rol_alta' AND entidad_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>($"SELECT version FROM ter_tercero WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.tercero.actualizado'"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("proveedor")]
    [InlineData("dueño")]
    [InlineData(null)]
    public async Task BR_CRM_001_solo_se_agregan_los_roles_cliente_y_prospecto(string? rol)
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var id = (await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111")).Valor!.TerceroId;

        var r = await AgregarRolAsync(e, admin, id, rol);

        Assert.Equal("ter.tercero.rol_no_valido", r.Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{id}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_agregar_rol_a_un_tercero_de_otra_empresa_o_inexistente_no_existe_y_no_escribe()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{E2}'), 'fisica', 'Ajeno', 'ajeno', UTC_TIMESTAMP(3))");

        var deOtra = await AgregarRolAsync(e, admin, ajeno, "cliente");
        var inexistente = await AgregarRolAsync(e, admin, Guid.NewGuid(), "cliente");
        var conEmpresaAjena = await ComoAsync(e, admin, s => s.GetRequiredService<IRolesDeTercero>().AgregarRolAsync(E2, ajeno, "cliente", default));
        var roles = await RolesAsync(e, admin, E1, ajeno);
        var rolesConEmpresaAjena = await RolesAsync(e, admin, E2, ajeno);

        Assert.Equal(["core.no_existe", "core.no_existe", "core.no_existe"], [deOtra.Error!.Codigo, inexistente.Error!.Codigo, conEmpresaAjena.Error!.Codigo]);
        Assert.Null(roles);
        Assert.Null(rolesConEmpresaAjena); // core.no_existe: la empresa se compara con la de la sesión
        Assert.Equal(0, await e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{ajeno}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_007_va_en_la_transaccion_de_quien_llama_y_si_esta_falla_no_queda_ni_tercero_ni_rol_ni_bitacora_ni_evento()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var existente = (await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111")).Valor!.TerceroId;
        var bitacoraAntes = await e.ContarAsync("core_bitacora");
        var eventosAntes = await e.ContarAsync("syn_bandeja_salida");

        var r = await ComoAsync(e, admin, async s =>
        {
            var roles = s.GetRequiredService<IRolesDeTercero>();
            var nuevo = await roles.RegistrarProspectoAsync(E1, new DatosMinimosDeProspecto("Prospecto Dos", "5550004444", null), default);
            Assert.True(nuevo.EsCorrecto);
            Assert.True((await roles.AgregarRolAsync(E1, existente, "cliente", default)).EsCorrecto);
            return Resultado.Fallo<int>(new ErrorRegla("prueba.falla", "Falla de prueba.", []));
        });

        Assert.False(r.EsCorrecto);
        Assert.Equal(0, await e.ContarAsync("ter_tercero", "nombre = 'Prospecto Dos'"));
        Assert.Equal(0, await e.ContarAsync("ter_tercero_rol", "rol = 'cliente' AND tercero_id IN (SELECT id FROM ter_tercero WHERE es_publico_general = 0)"));
        Assert.Equal(1, await e.ContarAsync("ter_tercero_rol", "rol = 'prospecto'"));
        Assert.Equal([bitacoraAntes, eventosAntes], [await e.ContarAsync("core_bitacora"), await e.ContarAsync("syn_bandeja_salida")]);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_TER_001_dos_altas_del_mismo_telefono_a_la_vez_dejan_un_solo_tercero_y_la_segunda_es_duplicado()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        Task<Resultado<ResultadoDeProspecto>>? segundo = null;

        var primero = await ComoAsync(e, admin, async s =>
        {
            var r = await s.GetRequiredService<IRolesDeTercero>().RegistrarProspectoAsync(E1, new DatosMinimosDeProspecto("Prospecto Uno", "5550001111", null), default);
            // La segunda alta arranca con la primera sin confirmar: debe quedar esperando.
            segundo = Task.Run(() => RegistrarAsync(e, admin, "Prospecto Dos", "555 000 1111"));
            // Espera a que MySQL muestre esperando un bloqueo a una conexión de ESTA base (el MySQL de pruebas es compartido): así no depende de cuánto tarde en arrancar con el servidor cargado.
            Assert.True(await EsperarBloqueoAsync(e, segundo), "La segunda alta no quedó esperando un bloqueo.");
            return r;
        });

        var dos = await segundo!;
        Assert.False(primero.Valor!.EsDuplicado);
        Assert.True(dos.EsCorrecto, dos.Error?.Mensaje);
        Assert.Equal((primero.Valor.TerceroId, true), (dos.Valor!.TerceroId, dos.Valor.EsDuplicado));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "es_publico_general = 0"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_TER_001_la_alta_con_telefono_pide_el_bloqueo_exclusivo_de_la_ficha_por_empresa_aunque_nadie_haya_insertado()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        Task<Resultado<ResultadoDeProspecto>>? alta = null;
        // La ficha ya confirmada: si la creara el retenedor sin confirmar, la espera vendría de su llave única y no del FOR UPDATE.
        _ = await ComoAsync(e, admin, async s => Resultado.Correcto((await s.GetRequiredService<ITerceros>().PublicoEnGeneralAsync(E1, default)).Id));

        var retenedor = await ComoAsync(e, admin, async s =>
        {
            // Quien retiene la ficha «público en general» con FOR SHARE, sin haber insertado nada. La lectura del duplicado (FOR SHARE) es compatible
            // con ese bloqueo en cualquier plan; solo el FOR UPDATE explícito de la alta choca con él: sin ese bloqueo la alta no espera (determinista).
            var ficha = (await s.GetRequiredService<ITerceros>().PublicoEnGeneralAsync(E1, default)).Id;
            _ = await s.GetRequiredService<ComandosSql>().ContarAsync("SELECT COUNT(*) FROM ter_tercero WHERE id = @i FOR SHARE", default, ("@i", ficha));
            alta = Task.Run(() => RegistrarAsync(e, admin, "Prospecto Uno", "5550001111"));
            // Espera a que MySQL muestre esperando un bloqueo a una conexión de ESTA base (el MySQL de pruebas es compartido): así no depende de cuánto tarde en arrancar con el servidor cargado.
            Assert.True(await EsperarBloqueoAsync(e, alta), "La segunda alta no quedó esperando un bloqueo.");
            return Resultado.Correcto(0);
        });

        var r = await alta!;
        Assert.True(retenedor.EsCorrecto);
        Assert.False(r.Valor!.EsDuplicado);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "nombre = 'Prospecto Uno'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_solo_con_consultar_agregar_proveedor_o_cliente_da_403_y_no_revela_si_el_tercero_existe()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var id = (await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111")).Valor!.TerceroId;
        var consulta = await e.UsuarioAsync("consulta", PermisosDeTerceros.TerceroConsultar);

        var proveedor = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", consulta, new { rol = "proveedor", version = 1 });
        var cliente = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", consulta, new { rol = "cliente", version = 1 });
        var inexistente = await e.PublicarAsync($"/api/v1/ter/terceros/{Guid.NewGuid()}/roles", consulta, new { rol = "proveedor", version = 1 });

        Assert.All([proveedor, cliente, inexistente], r => Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, r.Codigo)));
        Assert.Equal(["prospecto"], await RolesAsync(e, admin, E1, id));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'ter_tercero' AND accion = 'rol_alta'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_con_editar_sin_crear_agrega_proveedor_y_no_cliente()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var id = (await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111")).Valor!.TerceroId;
        var editor = await e.UsuarioAsync("editor", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroEditar);

        var cliente = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", editor, new { rol = "cliente", version = 1 });
        var proveedor = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", editor, new { rol = "proveedor", version = 1 });

        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (cliente.Estado, cliente.Codigo));
        Assert.True(proveedor.Estado == HttpStatusCode.OK, proveedor.Texto);
        Assert.Equal(["proveedor", "prospecto"], (await RolesAsync(e, admin, E1, id))!.Order(StringComparer.Ordinal).Reverse());
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_con_crear_sin_editar_agrega_cliente_y_no_proveedor()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var id = (await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111")).Valor!.TerceroId;
        var alta = await e.UsuarioAsync("alta", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroCrear);

        var proveedor = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", alta, new { rol = "proveedor", version = 1 });
        var cliente = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", alta, new { rol = "cliente", version = 1 });

        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (proveedor.Estado, proveedor.Codigo));
        Assert.True(cliente.Estado == HttpStatusCode.OK, cliente.Texto);
        Assert.Equal(["cliente", "prospecto"], (await RolesAsync(e, admin, E1, id))!.Order(StringComparer.Ordinal));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_la_baja_de_rol_exige_editar_y_un_tercero_inexistente_da_el_mismo_403()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var id = (await RegistrarAsync(e, admin, "Prospecto Uno", "5550001111")).Valor!.TerceroId;
        Assert.True((await AgregarRolAsync(e, admin, id, "cliente")).EsCorrecto);
        var consulta = await e.UsuarioAsync("consulta", PermisosDeTerceros.TerceroConsultar);
        var alta = await e.UsuarioAsync("alta", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroCrear);
        var editor = await e.UsuarioAsync("editor", PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroEditar);

        var deConsulta = await e.EliminarAsync($"/api/v1/ter/terceros/{id}/roles/cliente?version=2", consulta);
        var deAlta = await e.EliminarAsync($"/api/v1/ter/terceros/{id}/roles/cliente?version=2", alta);
        var inexistente = await e.EliminarAsync($"/api/v1/ter/terceros/{Guid.NewGuid()}/roles/cliente?version=1", consulta);

        Assert.All([deConsulta, deAlta, inexistente], r => Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (r.Estado, r.Codigo)));
        Assert.Equal(["cliente", "prospecto"], (await RolesAsync(e, admin, E1, id))!.Order(StringComparer.Ordinal));

        var conEditar = await e.EliminarAsync($"/api/v1/ter/terceros/{id}/roles/cliente?version=2", editor);
        Assert.True(conEditar.Estado == HttpStatusCode.OK, conEditar.Texto);
        Assert.Equal(["prospecto"], await RolesAsync(e, admin, E1, id));
    }

    private static async Task<IReadOnlyList<string>?> RolesAsync(EscenarioDeSesion e, string token, Guid empresa, Guid tercero) =>
        (await ComoAsync(e, token, async s => Resultado.Correcto(await s.GetRequiredService<IRolesDeTercero>().RolesAsync(empresa, tercero, default)))).Valor;

    private static async Task<bool> EsperarBloqueoAsync(EscenarioDeSesion e, Task espera)
    {
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < limite && !espera.IsCompleted)
        {
            if (await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.INNODB_TRX t JOIN information_schema.PROCESSLIST p ON p.id = t.trx_mysql_thread_id "
                + "WHERE t.trx_state = 'LOCK WAIT' AND p.db = DATABASE()") > 0)
            {
                return !espera.IsCompleted;
            }

            await Task.Delay(100);
        }

        return false;
    }

    private static Task<Resultado<ResultadoDeProspecto>> RegistrarAsync(EscenarioDeSesion e, string token, string nombre, string? telefono, Guid? empresa = null) =>
        ComoAsync(e, token, s => s.GetRequiredService<IRolesDeTercero>().RegistrarProspectoAsync(empresa ?? E1, new DatosMinimosDeProspecto(nombre, telefono, null), default));

    private static Task<Resultado<IReadOnlyList<string>>> AgregarRolAsync(EscenarioDeSesion e, string token, Guid tercero, string? rol) =>
        ComoAsync(e, token, s => s.GetRequiredService<IRolesDeTercero>().AgregarRolAsync(E1, tercero, rol, default));

    private static Task<Resultado<T>> ComoAsync<T>(EscenarioDeSesion e, string token, Func<IServiceProvider, Task<Resultado<T>>> trabajo) =>
        e.EnOperacionAsync(async s =>
        {
            var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(token, CancellationToken.None);
            Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
            return await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(_ => trabajo(s), CancellationToken.None);
        });
}
