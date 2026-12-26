using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-549 (SPEC-CAT-003 §6 paso 2 y §8, CP-10; BR-CORE-001, BR-CAT-002, BR-VEN-007): la oficina adopta y une altas urgentes en el central, y la sucursal recibe la
/// versión. Códigos de error y valores con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class RevisionDeAltasUrgentesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly SesionDeRevision Oficina = new(EscenarioDeSesion.EmpresaId, EscenarioCentral.AdministradorId);

    private sealed record Mundo(EscenarioDeSesion Sucursal, EscenarioCentral Central, string Categoria, string Unidad, string Lista) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Sucursal.Dispose();
            await Central.DisposeAsync();
        }
    }

    private static async Task<string> UrgenteAsync(EscenarioDeSesion e, string token, string unidad, string categoria, string impuesto, string lista, string codigo, string barras, decimal? costo = null)
    {
        var alta = await e.PublicarAsync("/api/v1/cat/conceptos/alta-urgente", token, new
        {
            codigo,
            nombre = "Pieza urgente " + codigo,
            unidadMedidaId = unidad,
            categoriaId = categoria,
            impuestoIds = new[] { impuesto },
            codigos = new[] { new { codigo = barras, tipo = "barras" } },
            precio = new { listaPrecioId = lista, importe = 231.47m },
            costoReferencia = costo,
            nota = "Llegó de proveedor ficticio",
        });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        return alta.Propiedad("id")!;
    }

    /// <summary>Una transacción del central, como la abre quien llama a un contrato.</summary>
    private static async Task<T> EnCentralAsync<T>(EscenarioCentral c, Func<IServiceProvider, CancellationToken, Task<Resultado<T>>> trabajo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        T? valor = default;
        var r = await alcance.ServiceProvider.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var hecho = await trabajo(alcance.ServiceProvider, ct);
                if (!hecho.EsCorrecto)
                {
                    return Resultado.Fallo(hecho.Error!);
                }

                valor = hecho.Valor;
                return Resultado.Correcto();
            },
            CancellationToken.None);
        Assert.True(r.EsCorrecto, r.Error?.Codigo + " " + r.Error?.Mensaje);
        return valor!;
    }

    private static async Task<Resultado<ConceptoDto>> RevisarAsync(EscenarioCentral c, Func<RevisarAltasUrgentes, Task<Resultado<ConceptoDto>>> trabajo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        return await trabajo(alcance.ServiceProvider.GetRequiredService<RevisarAltasUrgentes>());
    }

    private static Task<Resultado<ConceptoDto>> AdoptarAsync(EscenarioCentral c, string id, PeticionDeAdopcion datos, SesionDeRevision? sesion = null) =>
        RevisarAsync(c, r => r.AdoptarAsync(sesion ?? Oficina, Guid.Parse(id), datos, CancellationToken.None));

    private static Task<Resultado<ConceptoDto>> UnirAsync(EscenarioCentral c, string id, PeticionDeUnion datos, SesionDeRevision? sesion = null) =>
        RevisarAsync(c, r => r.UnirAsync(sesion ?? Oficina, Guid.Parse(id), datos, CancellationToken.None));

    private static string Codigo<T>(Resultado<T> r) => r.EsCorrecto ? "correcto" : r.Error!.Codigo;

    private static Task<T> SeccionAsync<T>(IServiceProvider s, Func<ISeccionDeVersion, Task<T>> trabajo) =>
        trabajo(s.GetServices<ISeccionDeVersion>().Single(x => x.GetType().Name == "SeccionDeVersionDeCatalogo"));

    private static Task<BloqueDeVersion> ExportarSucursalAsync(EscenarioDeSesion e) =>
        e.EnOperacionAsync(s => SeccionAsync(s, x => x.ExportarAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None)));

    private static Task<BloqueDeVersion> ExportarCentralAsync(EscenarioCentral c) =>
        EnCentralAsync(c, async (s, ct) => Resultado.Correcto(await SeccionAsync(s, x => x.ExportarAsync(EscenarioDeSesion.EmpresaId, ct))));

    private static async Task ActivarEnLaSucursalAsync(EscenarioDeSesion e, BloqueDeVersion bloque)
    {
        var motivos = await e.EnOperacionAsync(s => SeccionAsync(s, x => x.ValidarAsync(bloque, CancellationToken.None)));
        Assert.Empty(motivos);
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                _ = await SeccionAsync(s, async x =>
                {
                    await x.ActivarAsync(bloque, ct);
                    return true;
                });
                return Resultado.Correcto();
            },
            CancellationToken.None));
    }

    /// <summary>Lo que la sucursal subió (el alta urgente y su precio), aplicado en el central como lo hace SYN.</summary>
    private static async Task AplicarEnCentralAsync(Mundo m)
    {
        var sobres = new List<SobreDeEvento>();
        await using (var conexion = new MySqlConnection(m.Sucursal.Cadena + ";GuidFormat=Binary16"))
        {
            await conexion.OpenAsync();
            await using var lector = await new MySqlCommand(
                "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida "
                + "WHERE tipo IN ('cat.concepto.creado', 'cat.precio.cambiado') AND sucursal_id IS NOT NULL ORDER BY secuencia", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                sobres.Add(new SobreDeEvento(
                    lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4), null, null, Guid.NewGuid(), 1, lector.GetInt64(5),
                    new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(6), DateTimeKind.Utc)), lector.GetString(7)));
            }
        }

        // Solo lo urgente: el catálogo previo ya llegó con la carga inicial del central.
        foreach (var sobre in sobres.Where(s => JsonNode.Parse(s.Datos)!["revisionEstado"]?.GetValue<string>() == "por_revisar"))
        {
            // El central de la prueba no tiene los usuarios de la sucursal: se aplica por el cuerpo, sin filas.
            var cuerpo = JsonNode.Parse(sobre.Datos)!;
            _ = cuerpo.AsObject().Remove("filas");
            var sinFilas = sobre with { Datos = cuerpo.ToJsonString() };
            _ = await EnCentralAsync(m.Central, async (s, ct) =>
            {
                var r = await s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).AplicarAsync(sinFilas, ct);
                Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
                return Resultado.Correcto(true);
            });
        }
    }

    private static async Task<long> CuentaCentralAsync(Mundo m, string desde) => Convert.ToInt64(await m.Central.EscalarAsync("SELECT COUNT(*) FROM " + desde), CultureInfo.InvariantCulture);

    private static string Bin(string guid) => $"UUID_TO_BIN('{guid}')";

    private async Task<(Mundo M, string Admin, string Mostrador, string Impuesto, string Base)> CrearAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin");
        var mostrador = await e.UsuarioAsync("mostrador", "cat.producto.alta_urgente", "cat.costo.consultar");
        var unidad = await e.UnidadAsync(admin);
        var categoria = (await e.PublicarAsync("/api/v1/cat/categorias", admin, new { clave = "URG", nombre = "Categoría ficticia" })).Propiedad("id")!;
        var impuesto = (await e.PublicarAsync("/api/v1/cat/impuestos", admin, new { clave = "IMP", nombre = "Impuesto ficticio", tasa = 16 })).Propiedad("id")!;
        var lista = await e.ListaAsync(admin);
        var previo = await e.ConceptoAsync(admin, unidad, "OF-549");
        Assert.True(previo.Estado == HttpStatusCode.Created, previo.Texto);

        // El central arranca con el catálogo que ya tiene la sucursal.
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, new RelojAjustable(new DateTimeOffset(2027, 6, 1, 12, 0, 0, TimeSpan.Zero)));
        var inicial = await ExportarSucursalAsync(e);
        _ = await EnCentralAsync(c, async (s, ct) => Resultado.Correcto(await SeccionAsync(s, async x =>
        {
            await x.ActivarAsync(inicial, ct);
            return true;
        })));
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) "
            + $"VALUES ({Bin(EscenarioCentral.AdministradorId.ToString())}, {Bin(EscenarioDeSesion.OrganizacionId.ToString())}, 'oficina', 'Oficina ficticia', 'x', UTC_TIMESTAMP(3))");

        await e.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), 'https://central.prueba.invalid', {Bin(EscenarioDeSesion.OrganizacionId.ToString())}, {Bin(EscenarioDeSesion.EmpresaId.ToString())}, "
            + $"{Bin(EscenarioDeSesion.SucursalId.ToString())}, 'adoptar', UNHEX(SHA2('prueba-549', 256)), 1, 'enlazado', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        return (new Mundo(e, c, categoria, unidad, lista), admin, mostrador, impuesto, previo.Propiedad("id")!);
    }

    /// <summary>La oficina ya tenía en el central una pieza con ese código y ese código de barras: la urgente llega marcada.</summary>
    private static async Task<string> PiezaDeOficinaAsync(Mundo m, string codigo, string barras)
    {
        var id = Guid.CreateVersion7().ToString();
        _ = await m.Central.EjecutarSqlAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, categoria_id, unidad_medida_id, maneja_existencias, estado, creado_en) VALUES "
            + $"({Bin(id)}, {Bin(EscenarioDeSesion.EmpresaId.ToString())}, 'producto', '{codigo}', 'Pieza de oficina {codigo}', {Bin(m.Categoria)}, {Bin(m.Unidad)}, 1, 'activo', UTC_TIMESTAMP(3))");
        _ = await m.Central.EjecutarSqlAsync(
            $"INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(EscenarioDeSesion.EmpresaId.ToString())}, {Bin(id)}, '{barras}', 'barras', UTC_TIMESTAMP(3))");
        return id;
    }

    private static async Task<string> VentaAsync(EscenarioDeSesion e, string concepto)
    {
        var id = Guid.CreateVersion7().ToString();
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO ven_documento_linea (id, empresa_id, sucursal_id, documento_id, numero, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, "
            + "unidad_nombre, cantidad, lista_precio_id, precio_lista, precio_aplicado, base, importe, creado_en) VALUES "
            + $"({Bin(id)}, {Bin(EscenarioDeSesion.EmpresaId.ToString())}, {Bin(EscenarioDeSesion.SucursalId.ToString())}, UUID_TO_BIN(UUID()), 1, {Bin(concepto)}, 'producto', 'URG-549', "
            + "'Vendida de urgencia', 'PZA', 'Pieza', 2, UUID_TO_BIN(UUID()), 231.47, 231.47, 399.0862, 462.94, UTC_TIMESTAMP(3)); SET FOREIGN_KEY_CHECKS = 1;");
        return id;
    }

    private static async Task<List<string>> VentasAsync(EscenarioDeSesion e)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand("SELECT * FROM ven_documento_linea ORDER BY id", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                ? "NULL"
                : lector.GetValue(i) is byte[] b ? Convert.ToHexString(b) : Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture))));
        }

        return filas;
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_10_adoptar_y_unir_llegan_en_la_version_sin_tocar_ventas_ni_borrar_en_la_sucursal()
    {
        var (m, _, mostrador, impuesto, _) = await CrearAsync();
        await using var __ = m;
        var e = m.Sucursal;
        var unida = await UrgenteAsync(e, mostrador, m.Unidad, m.Categoria, impuesto, m.Lista, "URG-549", "7500000005492");
        var adoptada = await UrgenteAsync(e, mostrador, m.Unidad, m.Categoria, impuesto, m.Lista, "URG-550", "7500000005508");
        var renombrada = await UrgenteAsync(e, mostrador, m.Unidad, m.Categoria, impuesto, m.Lista, "URG-551", "7500000005515", 100m);
        var deOficina = await PiezaDeOficinaAsync(m, "URG-549", "7500000005492");
        var otraDeOficina = await PiezaDeOficinaAsync(m, "URG-551", "7500000009999");
        await AplicarEnCentralAsync(m);
        Assert.Equal(2, await CuentaCentralAsync(m, "cat_concepto WHERE revision_motivo = 'codigo_repetido'"));
        _ = await VentaAsync(e, unida);
        var ventas = await VentasAsync(e);
        var conceptosAntes = await e.ContarAsync("cat_concepto");
        var preciosAntes = await e.ContarAsync("cat_precio");

        // Unir: el código repetido de la urgente cambia, se le quita el código de barras que ya es de la otra y nada se marca.
        var r = await UnirAsync(m.Central, unida, new PeticionDeUnion(Guid.Parse(deOficina), "Es la misma pieza"));
        Assert.Equal("correcto", Codigo(r));
        Assert.Equal(("sustituido", "unido", deOficina), (r.Valor.Estado, r.Valor.RevisionEstado, r.Valor.SustitutoId!.Value.ToString()));
        Assert.StartsWith("URG-549~", r.Valor.Codigo, StringComparison.Ordinal);
        Assert.Empty(r.Valor.Codigos);
        Assert.Equal("cat.concepto.transicion_invalida", Codigo(await UnirAsync(m.Central, unida, new PeticionDeUnion(Guid.Parse(deOficina), "Otra vez"))));

        // Adoptar corrigiendo nombre y precio: un precio nuevo, el anterior se cierra y no se edita.
        r = await AdoptarAsync(m.Central, adoptada, new PeticionDeAdopcion(Nombre: "Nombre corregido", Precio: new PrecioDeAltaUrgente(null, 260.10m)));
        Assert.Equal("correcto", Codigo(r));
        Assert.Equal(("adoptado", "Nombre corregido", "URG-550"), (r.Valor.RevisionEstado, r.Valor.Nombre, r.Valor.Codigo));
        Assert.Equal(1, await CuentaCentralAsync(m, $"cat_precio WHERE concepto_id = {Bin(adoptada)} AND abierto = 1 AND importe = 260.10"));
        Assert.Equal(1, await CuentaCentralAsync(m, $"cat_precio WHERE concepto_id = {Bin(adoptada)} AND vigente_hasta IS NOT NULL AND importe = 231.47"));
        Assert.Equal(1, await CuentaCentralAsync(m, $"cat_concepto WHERE id = {Bin(adoptada)} AND revisado_por IS NOT NULL AND revisado_en IS NOT NULL"));

        // Adoptar la que choca: sin código definitivo 409 y nada cambia; con él, se aplica y el motivo se limpia.
        r = await AdoptarAsync(m.Central, renombrada, new PeticionDeAdopcion(Nombre: "No debe quedar"));
        Assert.Equal("cat.concepto.codigo_repetido", Codigo(r));
        Assert.Equal(0, await CuentaCentralAsync(m, "cat_concepto WHERE nombre = 'No debe quedar'"));
        Assert.Equal("cat.concepto.codigo_repetido", Codigo(await AdoptarAsync(m.Central, renombrada, new PeticionDeAdopcion(Codigo: "of-549"))));
        r = await AdoptarAsync(m.Central, renombrada, new PeticionDeAdopcion(Codigo: "URG-551-B"));
        Assert.Equal("correcto", Codigo(r));
        Assert.Equal(("adoptado", "URG-551-B"), (r.Valor.RevisionEstado, r.Valor.Codigo));
        Assert.Equal(0, await CuentaCentralAsync(m, "cat_concepto WHERE revision_motivo IS NOT NULL"));
        Assert.Equal(0, await CuentaCentralAsync(m, "cat_codigo WHERE revision_motivo IS NOT NULL"));
        Assert.Equal(3, await CuentaCentralAsync(m, "core_bitacora WHERE accion IN ('adoptar', 'unir') AND entidad = 'cat_concepto'"));

        // La versión se publica, se activa en la sucursal y no borra conceptos ni precios ni toca ventas.
        var version = await ExportarCentralAsync(m.Central);
        await ActivarEnLaSucursalAsync(e, version);
        Assert.Equal(conceptosAntes + 2, await e.ContarAsync("cat_concepto"));
        Assert.Equal(preciosAntes + 1, await e.ContarAsync("cat_precio"));
        Assert.Equal(1, await e.ContarAsync("cat_concepto", $"id = {Bin(unida)} AND estado = 'sustituido' AND revision_estado = 'unido' AND sustituto_id = {Bin(deOficina)}"));
        Assert.Equal(1, await e.ContarAsync("cat_concepto", $"id = {Bin(deOficina)} AND codigo = 'URG-549'"));
        Assert.Equal(1, await e.ContarAsync("cat_concepto", $"id = {Bin(otraDeOficina)} AND codigo = 'URG-551'"));
        Assert.Equal(1, await e.ContarAsync("cat_concepto", $"id = {Bin(renombrada)} AND codigo = 'URG-551-B' AND revision_estado = 'adoptado'"));
        Assert.Equal(1, await e.ContarAsync("cat_codigo", $"valor = '7500000005492' AND concepto_id = {Bin(deOficina)}"));
        Assert.Equal(1, await e.ContarAsync("cat_precio", $"concepto_id = {Bin(adoptada)} AND abierto = 1 AND importe = 260.10"));
        Assert.Equal(ventas, await VentasAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_y_reglas_de_la_revision_nada_cambia_cuando_se_rechaza()
    {
        var (m, _, mostrador, impuesto, previo) = await CrearAsync();
        await using var __ = m;
        var e = m.Sucursal;
        var urgente = await UrgenteAsync(e, mostrador, m.Unidad, m.Categoria, impuesto, m.Lista, "URG-552", "7500000005522", 100m);
        var deOficina = await PiezaDeOficinaAsync(m, "OF-552", "7500000005522");
        await AplicarEnCentralAsync(m);
        var estado = $"SELECT CONCAT_WS('|', codigo, nombre, estado, revision_estado, version, revision_motivo) FROM cat_concepto WHERE id = {Bin(urgente)}";
        var antes = await m.Central.EscalarAsync(estado);
        var ajena = Oficina with { EmpresaId = EscenarioDeSesion.OtraEmpresaId };

        Assert.Equal("core.no_existe", Codigo(await AdoptarAsync(m.Central, urgente, new PeticionDeAdopcion(), ajena)));
        Assert.Equal("core.no_existe", Codigo(await UnirAsync(m.Central, urgente, new PeticionDeUnion(Guid.Parse(previo), "x"), ajena)));
        Assert.Equal("cat.concepto.transicion_invalida", Codigo(await AdoptarAsync(m.Central, previo, new PeticionDeAdopcion())));
        Assert.Equal("cat.concepto.referencia_no_valida", Codigo(await AdoptarAsync(m.Central, urgente, new PeticionDeAdopcion(CategoriaId: Guid.NewGuid()))));
        Assert.Equal("cat.concepto.sustituto_requerido", Codigo(await UnirAsync(m.Central, urgente, new PeticionDeUnion(null, "x"))));
        Assert.Equal("cat.concepto.sustituto_no_valido", Codigo(await UnirAsync(m.Central, urgente, new PeticionDeUnion(Guid.Parse(urgente), "x"))));
        Assert.Equal("core.datos_invalidos", Codigo(await UnirAsync(m.Central, urgente, new PeticionDeUnion(Guid.Parse(previo), " "))));
        _ = await m.Central.EjecutarSqlAsync($"UPDATE cat_concepto SET estado = 'inactivo' WHERE id = {Bin(previo)}");
        Assert.Equal("cat.concepto.sustituto_no_valido", Codigo(await UnirAsync(m.Central, urgente, new PeticionDeUnion(Guid.Parse(previo), "x"))));

        // El código de barras repetido no deja adoptar (es la misma pieza: se une), y nada de lo anterior cambió la urgente.
        Assert.Equal("cat.codigo.repetido", Codigo(await AdoptarAsync(m.Central, urgente, new PeticionDeAdopcion())));
        Assert.Equal(antes, await m.Central.EscalarAsync(estado));
        Assert.Equal("correcto", Codigo(await UnirAsync(m.Central, urgente, new PeticionDeUnion(Guid.Parse(deOficina), "x", "URG-552-U"))));
        Assert.Equal(1, await CuentaCentralAsync(m, $"cat_concepto WHERE id = {Bin(urgente)} AND codigo = 'URG-552-U'"));

        // Bajo el costo el precio no cambia: exige autorización (DEC-116).
        var segunda = await UrgenteAsync(e, mostrador, m.Unidad, m.Categoria, impuesto, m.Lista, "URG-553", "7500000005539", 100m);
        await AplicarEnCentralAsync(m);
        Assert.Equal("core.datos_invalidos", Codigo(await AdoptarAsync(m.Central, segunda, new PeticionDeAdopcion(Precio: new PrecioDeAltaUrgente(null, 90m)))));
        Assert.Equal("cat.precio.sin_cambio", Codigo(await AdoptarAsync(m.Central, segunda, new PeticionDeAdopcion(Precio: new PrecioDeAltaUrgente(null, 231.47m)))));
        Assert.Equal(1, await CuentaCentralAsync(m, $"cat_precio WHERE concepto_id = {Bin(segunda)}"));
        Assert.Equal(1, await CuentaCentralAsync(m, $"cat_concepto WHERE id = {Bin(segunda)} AND revision_estado = 'por_revisar'"));
    }
}
