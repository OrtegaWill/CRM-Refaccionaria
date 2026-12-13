using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Aplicacion.Sincronizacion;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// SPEC-CAT-003 (IT-545): alta urgente en mostrador con el central activo, CP-1 a CP-7, CP-11 y CP-12. Rutas, códigos y permisos con literales propios (L4).
/// Datos ficticios.
/// </summary>
public sealed class AltaUrgentePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/cat/conceptos/alta-urgente";
    private const string Permiso = "cat.producto.alta_urgente";
    private const string Parametro = "/api/v1/core/parametros/ven.lista_precio_por_omision";

    private sealed record Escena(EscenarioDeSesion E, string Admin, string Vendedor, string Unidad, string Categoria, string Impuesto, string Lista) : IDisposable
    {
        public void Dispose() => E.Dispose();

        public Dictionary<string, object?> Cuerpo(string codigo, decimal importe = 185.50m, params (string Campo, object? Valor)[] cambios)
        {
            var cuerpo = new Dictionary<string, object?>
            {
                ["codigo"] = codigo,
                ["nombre"] = "Pieza urgente ficticia " + codigo,
                ["unidadMedidaId"] = Unidad,
                ["categoriaId"] = Categoria,
                ["impuestoIds"] = new[] { Impuesto },
                ["precio"] = new { listaPrecioId = Lista, importe },
                ["nota"] = "Llegó en la mañana, de proveedor ficticio",
            };
            foreach (var (campo, valor) in cambios)
            {
                cuerpo[campo] = valor;
            }

            return cuerpo;
        }

        public Task<RespuestaHttp> AltaAsync(object cuerpo, string? token = null) => E.PublicarAsync(Ruta, token ?? Vendedor, cuerpo);

        public async Task<long[]> CuentasAsync() =>
        [
            await E.ContarAsync("cat_concepto"), await E.ContarAsync("cat_codigo"), await E.ContarAsync("cat_precio"),
            await E.ContarAsync("syn_bandeja_salida"), await E.ContarAsync("core_bitacora", "entidad = 'cat_concepto'"),
        ];
    }

    /// <summary>Catálogo mínimo creado antes de enlazar (después ya es del central).</summary>
    private async Task<Escena> EscenaAsync(bool enlazada = true)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, "core.parametro.editar"]);
        var vendedor = await e.UsuarioAsync("vendedor", Permiso, "cat.producto.consultar", "cat.precio.consultar");
        var unidad = await e.UnidadAsync(admin);
        var categoria = await CrearAsync(e, admin, "/api/v1/cat/categorias", new { clave = "URG", nombre = "Categoría ficticia" });
        var impuesto = await CrearAsync(e, admin, "/api/v1/cat/impuestos", new { clave = "IMP", nombre = "Impuesto ficticio", tasa = 16 });
        var lista = await e.ListaAsync(admin);
        if (enlazada)
        {
            await EnlazarAsync(e);
        }

        return new Escena(e, admin, vendedor, unidad, categoria, impuesto, lista);
    }

    private static async Task<string> CrearAsync(EscenarioDeSesion e, string token, string ruta, object cuerpo)
    {
        var r = await e.PublicarAsync(ruta, token, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static Task EnlazarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), 'https://central.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'adoptar', UNHEX(SHA2('prueba-545', 256)), 1, 'enlazado', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");

    private static async Task<JsonElement> EventoAsync(EscenarioDeSesion e, string tipo) =>
        JsonElement.Parse(await e.ConsultarEscalarAsync<string>($"SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{tipo}'"));

    [Fact(Timeout = 180_000)]
    public async Task CP_1_un_vendedor_da_de_alta_la_pieza_con_su_precio_y_queda_por_revisar_y_vigente()
    {
        using var s = await EscenaAsync();

        var r = await s.AltaAsync(s.Cuerpo("URG-1", cambios: ("codigos", new[] { new { codigo = "7500000000017", tipo = "barras" } })));

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("por_revisar", r.Propiedad("revisionEstado"));
        Assert.Equal(185.50m, r.Cuerpo.GetProperty("precio").GetProperty("importe").GetDecimal());
        Assert.False(r.Cuerpo.TryGetProperty("costoReferencia", out _));
        Assert.Equal(1, await s.E.ContarAsync("cat_concepto", $"revision_estado = 'por_revisar' AND alta_sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND tipo = 'producto' AND maneja_existencias = 1"));
        Assert.Equal(1, await s.E.ContarAsync("cat_precio", "abierto = 1 AND importe = 185.50"));

        var precios = await s.E.ObtenerAsync($"/api/v1/cat/precios?conceptoId={r.Propiedad("id")}", s.Vendedor);
        Assert.True(precios.Estado == HttpStatusCode.OK && precios.Texto.Contains("185.5", StringComparison.Ordinal), precios.Texto);
        var pendientes = await s.E.ObtenerAsync("/api/v1/cat/conceptos?revision=por_revisar", s.Vendedor);
        Assert.Equal(1, pendientes.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await s.E.ObtenerAsync("/api/v1/cat/conceptos?revision=adoptado", s.Vendedor)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_7_los_dos_eventos_van_en_una_operacion_con_el_registro_completo_y_la_nota_queda_en_la_bitacora()
    {
        using var s = await EscenaAsync();
        var antes = await s.E.ContarAsync("syn_bandeja_salida");

        var r = await s.AltaAsync(s.Cuerpo("URG-7", cambios: ("codigos", new[] { new { codigo = "7500000000079", tipo = "barras" } })));
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);

        Assert.Equal(antes + 2, await s.E.ContarAsync("syn_bandeja_salida"));
        Assert.Equal(1, await s.E.ConsultarEscalarAsync<long>(
            "SELECT COUNT(DISTINCT operacion_id) FROM syn_bandeja_salida WHERE tipo IN ('cat.concepto.creado', 'cat.precio.cambiado')"));

        var concepto = await EventoAsync(s.E, "cat.concepto.creado");
        Assert.Equal(r.Propiedad("id"), concepto.GetProperty("id").GetString());
        Assert.Equal("por_revisar", concepto.GetProperty("revisionEstado").GetString());
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), concepto.GetProperty("sucursalId").GetString());
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), concepto.GetProperty("altaSucursalId").GetString());
        Assert.Equal(EscenarioDeSesion.EmpresaId.ToString(), concepto.GetProperty("empresaId").GetString());
        Assert.Equal(1, concepto.GetProperty("version").GetInt32());
        Assert.Equal(s.Categoria, concepto.GetProperty("categoriaId").GetString());
        Assert.Equal(s.Unidad, concepto.GetProperty("unidadMedidaId").GetString());
        Assert.Equal("7500000000079", concepto.GetProperty("codigos")[0].GetProperty("codigo").GetString());
        Assert.Equal(s.Impuesto, concepto.GetProperty("impuestos")[0].GetProperty("impuestoId").GetString());
        Assert.True(concepto.GetProperty("impuestos")[0].TryGetProperty("id", out _));

        var precio = await EventoAsync(s.E, "cat.precio.cambiado");
        Assert.Equal(r.Propiedad("id"), precio.GetProperty("conceptoId").GetString());
        Assert.Equal(s.Lista, precio.GetProperty("listaPrecioId").GetString());
        Assert.Equal(185.50m, precio.GetProperty("importe").GetDecimal());
        Assert.Equal("activo", precio.GetProperty("estado").GetString());
        Assert.Equal("por_revisar", precio.GetProperty("revisionEstado").GetString());
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), precio.GetProperty("sucursalId").GetString());
        Assert.Equal(1, precio.GetProperty("version").GetInt32());
        Assert.Contains("proveedor ficticio", precio.GetProperty("motivo").GetString(), StringComparison.Ordinal);

        Assert.Equal(1, await s.E.ContarAsync("core_bitacora", "entidad = 'cat_concepto' AND accion = 'alta' AND CAST(valores_nuevos AS CHAR) LIKE '%proveedor ficticio%'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_2_repetir_la_peticion_con_la_misma_clave_da_lo_mismo_y_crea_una_sola_vez()
    {
        using var s = await EscenaAsync();
        var cuerpo = s.Cuerpo("URG-2");
        var clave = Guid.NewGuid().ToString();

        var primera = await s.E.ConClaveAsync(HttpMethod.Post, Ruta, s.Vendedor, cuerpo, clave);
        var cuentas = await s.CuentasAsync();
        var repetida = await s.E.ConClaveAsync(HttpMethod.Post, Ruta, s.Vendedor, cuerpo, clave);

        Assert.True(primera.Estado == HttpStatusCode.Created && repetida.Estado == HttpStatusCode.Created, primera.Texto + repetida.Texto);
        Assert.Equal(primera.Propiedad("id"), repetida.Propiedad("id"));
        Assert.Equal(cuentas, await s.CuentasAsync());
        Assert.Equal(1, await s.E.ContarAsync("cat_concepto"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_3_un_codigo_que_ya_existe_responde_409_con_el_id_existente_y_no_escribe_nada()
    {
        using var s = await EscenaAsync();
        var barras = new[] { new { codigo = "7500000000031", tipo = "barras" } };
        var primero = await s.AltaAsync(s.Cuerpo("URG-3", cambios: ("codigos", barras)));
        Assert.True(primero.Estado == HttpStatusCode.Created, primero.Texto);
        var id = primero.Propiedad("id");
        var cuentas = await s.CuentasAsync();

        (string Caso, Dictionary<string, object?> Cuerpo, string Codigo)[] casos =
        [
            ("código interno", s.Cuerpo("urg-3"), "cat.concepto.codigo_repetido"),
            ("código de barras", s.Cuerpo("URG-3B", cambios: ("codigos", barras)), "cat.codigo.repetido"),
            ("código interno igual a un código de barras", s.Cuerpo("7500000000031"), "cat.codigo.repetido"),
            ("código de barras igual a un código interno", s.Cuerpo("URG-3C", cambios: ("codigos", new[] { new { codigo = "URG-3", tipo = "secundario" } })), "cat.codigo.repetido"),
        ];
        foreach (var (caso, cuerpo, codigo) in casos)
        {
            var r = await s.AltaAsync(cuerpo);
            Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo == codigo, $"{caso}: {r.Numero} {r.Texto}");
            Assert.Equal(id, r.Cuerpo.GetProperty("existente").GetProperty("id").GetString());
        }

        Assert.Equal(cuentas, await s.CuentasAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_3_dos_cajas_con_el_mismo_codigo_a_la_vez_solo_pasa_una_y_la_otra_recibe_el_id()
    {
        using var s = await EscenaAsync();

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => s.AltaAsync(s.Cuerpo("URG-CARRERA"))));

        var ganadora = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Created);
        Assert.All(respuestas.Where(r => r != ganadora), r =>
        {
            Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo == "cat.concepto.codigo_repetido", r.Texto);
            Assert.Equal(ganadora.Propiedad("id"), r.Cuerpo.GetProperty("existente").GetProperty("id").GetString());
        });
        Assert.Equal(1, await s.E.ContarAsync("cat_concepto"));
        Assert.Equal(1, await s.E.ContarAsync("cat_precio"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_4_sin_el_permiso_403_y_con_el_la_pieza_urgente_no_se_edita_en_la_sucursal()
    {
        using var s = await EscenaAsync();
        var sin = await s.E.UsuarioAsync("sin-permiso", "cat.producto.consultar", "cat.precio.consultar");

        var negado = await s.AltaAsync(s.Cuerpo("URG-4"), sin);
        Assert.True(negado.Estado == HttpStatusCode.Forbidden && negado.Codigo == "core.permiso.denegado", negado.Texto);
        Assert.Equal(0, await s.E.ContarAsync("cat_concepto"));

        var alta = await s.AltaAsync(s.Cuerpo("URG-4"));
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        // El permiso nuevo no administra el catálogo; y quien sí lo administra tampoco lo edita con el central.
        var vendedor = await s.E.ReemplazarAsync($"/api/v1/cat/conceptos/{alta.Propiedad("id")}", s.Vendedor, new { nombre = "Otro", version = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, vendedor.Estado);
        var editado = await s.E.ReemplazarAsync($"/api/v1/cat/conceptos/{alta.Propiedad("id")}", s.Admin, new { nombre = "Otro", version = 1 });
        Assert.True(editado.Estado == HttpStatusCode.Conflict && editado.Codigo == "syn.dato.lo_administra_el_central", editado.Texto);
    }

    [Fact(Timeout = 180_000)]
    public async Task SPEC_CAT_003_9_los_roles_de_la_sucursal_traen_el_permiso_y_direccion_no()
    {
        using var s = await EscenaAsync(enlazada: false);

        string[] con = ["Administrador de empresa", "Administrativo", "Almacenista", "Asesor de servicio", "Cajero", "Comprador", "Gerente de sucursal", "Jefe de taller", "Mecánico", "Supervisor", "Vendedor"];
        var reales = await s.E.ConsultarEscalarAsync<string>(
            "SELECT GROUP_CONCAT(r.nombre ORDER BY r.nombre SEPARATOR '|') FROM core_rol r JOIN core_rol_permiso rp ON rp.rol_id = r.id JOIN core_permiso p ON p.id = rp.permiso_id "
            + $"WHERE r.es_semilla = 1 AND p.codigo = '{Permiso}'");

        Assert.Equal(con.Order(StringComparer.Ordinal), reales.Split('|').Order(StringComparer.Ordinal));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_5_un_precio_bajo_el_costo_pide_autorizacion_y_con_ella_se_da_de_alta()
    {
        using var s = await EscenaAsync();
        var conCosto = await s.E.UsuarioAsync("con-costo", Permiso, "cat.costo.consultar");
        var sup = await s.E.UsuarioAsync("sup", "cat.precio.autorizar");
        var cuerpo = s.Cuerpo("URG-5", 70m, ("costoReferencia", 80m));

        var sinPermisoDeCosto = await s.AltaAsync(cuerpo);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermisoDeCosto.Estado);

        var pide = await s.AltaAsync(cuerpo, conCosto);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal(0, await s.E.ContarAsync("cat_concepto"));
        Assert.Equal(0, await s.E.ContarAsync("syn_bandeja_salida", "tipo = 'cat.concepto.creado'"));
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await s.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", sup, new { motivo = "Liquidación ficticia" })).Estado);

        // La autorización es para ese importe: otro pide otra.
        var otro = s.Cuerpo("URG-5", 69m, ("costoReferencia", 80m), ("autorizacionId", solicitud));
        Assert.Equal("core.autorizacion.no_valida", (await s.AltaAsync(otro, conCosto)).Codigo);

        cuerpo["autorizacionId"] = solicitud;
        var alta = await s.AltaAsync(cuerpo, conCosto);
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        Assert.Equal(80m, alta.Cuerpo.GetProperty("costoReferencia").GetDecimal());
        Assert.Equal(80m, (await EventoAsync(s.E, "cat.concepto.creado")).GetProperty("costoReferencia").GetDecimal());
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_6_sin_enlace_responde_409_y_no_escribe_nada()
    {
        using var s = await EscenaAsync(enlazada: false);
        var cuentas = await s.CuentasAsync();

        var r = await s.AltaAsync(s.Cuerpo("URG-6"));

        Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo == "cat.alta_urgente.sin_central", r.Texto);
        Assert.Equal(cuentas, await s.CuentasAsync());
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_CAT_003_7_faltan_minimos_o_no_es_producto_422_y_nada_se_escribe()
    {
        using var s = await EscenaAsync();
        var cuentas = await s.CuentasAsync();

        (string Campo, object? Valor)[] malos =
        [
            ("categoriaId", null), ("nota", " "), ("impuestoIds", Array.Empty<string>()), ("unidadMedidaId", null), ("nombre", ""), ("codigo", null),
            ("precio", null), ("precio", new { listaPrecioId = s.Lista, importe = 1.005m }), ("tipo", "servicio"), ("tipo", "concepto"),
        ];
        foreach (var (campo, valor) in malos)
        {
            var r = await s.AltaAsync(s.Cuerpo("URG-V", cambios: (campo, valor)));
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity && r.Codigo == "core.datos_invalidos", $"{campo}: {r.Numero} {r.Texto}");
        }

        var negativo = await s.AltaAsync(s.Cuerpo("URG-V", -1m));
        Assert.True(negativo.Estado == HttpStatusCode.UnprocessableEntity && negativo.Codigo == "cat.precio.negativo", negativo.Texto);
        Assert.Equal(cuentas, await s.CuentasAsync());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_lo_de_otra_empresa_no_se_usa_ni_estorba()
    {
        using var s = await EscenaAsync();
        var otra = EscenarioDeSesion.OtraEmpresaId;
        var categoria = Guid.CreateVersion7();
        var lista = Guid.CreateVersion7();
        var ajeno = Guid.CreateVersion7();
        await s.E.EjecutarAsync($"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, activo, creado_en) VALUES (UUID_TO_BIN('{categoria}'), UUID_TO_BIN('{otra}'), 'AJ', 'Ajena', 1, UTC_TIMESTAMP(3))");
        await s.E.EjecutarAsync(
            "INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, incluye_impuesto, activa, creado_en) "
            + $"SELECT UUID_TO_BIN('{lista}'), UUID_TO_BIN('{otra}'), 'AJ', 'Ajena', moneda_id, 1, 1, UTC_TIMESTAMP(3) FROM cat_lista_precio LIMIT 1");
        // El mismo código, interno y de barras, en otra empresa.
        await s.E.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{otra}'), 'producto', 'URG-A', 'Ajeno', UUID_TO_BIN('{s.Unidad}'), 1, 'activo', UTC_TIMESTAMP(3))");
        await s.E.EjecutarAsync(
            "INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{otra}'), UUID_TO_BIN('{ajeno}'), 'URG-B', 'barras', UTC_TIMESTAMP(3))");

        var conCategoria = await s.AltaAsync(s.Cuerpo("URG-C", cambios: ("categoriaId", categoria)));
        Assert.True(conCategoria.Estado == HttpStatusCode.UnprocessableEntity && conCategoria.Codigo == "cat.concepto.referencia_no_valida", conCategoria.Texto);
        var conLista = await s.AltaAsync(s.Cuerpo("URG-C", cambios: ("precio", new { listaPrecioId = lista, importe = 10m })));
        Assert.True(conLista.Estado == HttpStatusCode.UnprocessableEntity && conLista.Codigo == "cat.lista.inactiva", conLista.Texto);

        // El código interno de otra empresa como código secundario nuevo: el cruce solo mira la propia (IT-546, mutación que sobrevivió en IT-545).
        var cruzado = await s.AltaAsync(s.Cuerpo("URG-S", cambios: ("codigos", new[] { new { codigo = "URG-A", tipo = "secundario" } })));
        Assert.True(cruzado.Estado == HttpStatusCode.Created, cruzado.Texto);

        // Fuera esa pieza, que ahora ocupa «URG-A» como secundario en la empresa propia.
        await s.E.EjecutarAsync($"DELETE FROM cat_codigo WHERE empresa_id <> UUID_TO_BIN('{otra}') AND valor = 'URG-A'");

        foreach (var codigo in new[] { "URG-A", "URG-B" })
        {
            var r = await s.AltaAsync(s.Cuerpo(codigo));
            Assert.True(r.Estado == HttpStatusCode.Created, codigo + ": " + r.Texto);
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_268_sin_lista_usa_la_de_omision_de_mostrador_y_si_no_hay_422()
    {
        using var s = await EscenaAsync(enlazada: false);
        await EnlazarAsync(s.E);
        var sinLista = s.Cuerpo("URG-L", cambios: ("precio", new { importe = 25m }));

        var sinOmision = await s.AltaAsync(sinLista);
        Assert.True(sinOmision.Estado == HttpStatusCode.UnprocessableEntity && sinOmision.Texto.Contains("precio.listaPrecioId", StringComparison.Ordinal), sinOmision.Texto);
        Assert.Equal(0, await s.E.ContarAsync("cat_concepto"));

        var fijado = await s.E.ReemplazarAsync(Parametro, s.Admin, new { nivel = "sucursal", valor = s.Lista });
        Assert.True(fijado.Estado == HttpStatusCode.OK, fijado.Texto);
        var alta = await s.AltaAsync(sinLista);
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        Assert.Equal(s.Lista, alta.Cuerpo.GetProperty("precio").GetProperty("listaPrecioId").GetString());
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_11_la_marca_viaja_en_la_version_y_en_la_linea_base_y_al_activar_se_escribe()
    {
        using var s = await EscenaAsync(enlazada: false);
        _ = await s.E.ConceptoOkAsync(s.Admin, s.Unidad, "NORMAL-1");
        await EnlazarAsync(s.E);
        var alta = await s.AltaAsync(s.Cuerpo("URG-11"));
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var marca = $"\"revisionEstado\":\"por_revisar\",\"altaSucursalId\":\"{EscenarioDeSesion.SucursalId}\"";

        var version = await s.E.EnOperacionAsync(p => Seccion(p).ExportarAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));
        var lineaBase = await s.E.EnOperacionAsync(async p =>
        {
            var bloques = new List<string>();
            await foreach (var b in p.GetServices<IExportadorDeLineaBase>().Single(x => x.Modulo == "cat")
                .ExportarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, CancellationToken.None))
            {
                bloques.Add(b.Contenido);
            }

            return string.Concat(bloques);
        });

        foreach (var contenido in new[] { version.Contenido, lineaBase })
        {
            Assert.Contains(marca, contenido, StringComparison.Ordinal);
            // La fila normal sigue con los mismos bytes de antes: sin los campos opcionales.
            Assert.Equal(2, contenido.Split("\"revisionEstado\"").Length);
        }

        await s.E.EjecutarAsync("UPDATE cat_concepto SET revision_estado = NULL, alta_sucursal_id = NULL");
        _ = await s.E.EnOperacionAsync(async p =>
        {
            _ = await p.GetRequiredService<IConexionOperacion>().EjecutarAsync(async ct =>
            {
                await Seccion(p).ActivarAsync(version, ct);
                return Resultado.Correcto();
            }, CancellationToken.None);
            return 0;
        });
        Assert.Equal(1, await s.E.ContarAsync("cat_concepto", "revision_estado = 'por_revisar' AND codigo = 'URG-11' AND alta_sucursal_id IS NOT NULL"));
    }

    private static SeccionDeVersionDeCatalogo Seccion(IServiceProvider p) => p.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCatalogo>().Single();
}
